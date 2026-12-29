using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Quem o shaft atende. Fica gravado nele e continua valendo quando ele muda de lugar, de tamanho ou de código.</summary>
    public sealed class IdentidadeDoShaft
    {
        private const string Versao = "1";

        /// <param name="transicao">Zero no tipo, 1 na primeira reserva abaixo dele, 2 na reserva que continua a primeira.</param>
        /// <param name="tipoMm">Cota do pavimento em que os aparelhos foram lidos.</param>
        /// <param name="nivelMm">Cota do nível em que o shaft entrou. É ela que denuncia a cópia em outro andar.</param>
        public IdentidadeDoShaft(int transicao, double tipoMm, double nivelMm,
            IReadOnlyList<(TipoDeAparelho Tipo, IReadOnlyList<Ponto> Pecas)> atende)
        {
            if (transicao < 0) throw new ArgumentOutOfRangeException(nameof(transicao));
            if (!Medida.Finito(tipoMm) || !Medida.Finito(nivelMm))
                throw new ArgumentException("As cotas do shaft precisam ser finitas.");
            if (atende.Count == 0 || atende.Any(a => a.Pecas.Count == 0 || !a.Pecas.All(Medida.Finito) ||
                !Enum.IsDefined(typeof(TipoDeAparelho), a.Tipo)))
                throw new ArgumentException("O shaft precisa de um ou mais aparelhos com tipo e ponto.", nameof(atende));
            Transicao = transicao; TipoMm = tipoMm; NivelMm = nivelMm;
            Atende = atende.ToList().AsReadOnly();
            Partidas = new IReadOnlyList<Ponto>[Atende.Count];
        }

        public int Transicao { get; }
        public double TipoMm { get; }
        public double NivelMm { get; }
        /// <summary>Cada aparelho com o centro das peças que ele reunia. Uma só que continue no lugar basta para reconhecê-lo.</summary>
        public IReadOnlyList<(TipoDeAparelho Tipo, IReadOnlyList<Ponto> Pecas)> Atende { get; }
        /// <summary>As do pavimento em que os aparelhos foram lidos, para não confundir dois de costas. Não vão para o modelo.</summary>
        internal IReadOnlyList<RegiaoEmPlanta> Divisorias { get; private set; } = Array.Empty<RegiaoEmPlanta>();
        /// <summary>O contorno do shaft do tipo de onde saem os tubos da reserva, um por aparelho de <see cref="Atende"/>. Ela pode entrar
        /// antes dele, e o plano pode ter escolhido outro canto. Nulo no próprio shaft do tipo.</summary>
        internal IReadOnlyList<IReadOnlyList<Ponto>> Partidas { get; private set; }

        /// <summary>A que o shaft desta linha do tipo vai guardar. Nula em Meu ponto, que não é de aparelho nenhum.</summary>
        internal static IdentidadeDoShaft DoTipo(LocalAnalisado linha)
        {
            if (linha.Descida?.Caminho == null || linha.Lugar.Aparelhos.Count == 0) return null;
            var tipo = linha.Descida.Caminho.Analisado.Pavimento;
            return De(0, tipo, tipo.NivelMm, new[] { linha });
        }

        internal static IdentidadeDoShaft De(int transicao, PavimentoLido tipo, double nivelMm, IReadOnlyList<LocalAnalisado> linhas) =>
            new IdentidadeDoShaft(transicao, tipo.NivelMm, nivelMm, linhas.SelectMany(l => l.Lugar.Aparelhos).Select(a => (a.Tipo, a.Pecas)).ToList())
            {
                Divisorias = AparelhosDoPavimento.Divisorias(tipo),
                Partidas = linhas.SelectMany(l => l.Lugar.Aparelhos.Select(_ => transicao == 0 ? null : l.Local.Retangulo)).ToList()
            };

        /// <summary>A da reserva que continua a descida desta, em outro nível.</summary>
        internal IdentidadeDoShaft Seguinte(double nivelMm) => Com(Transicao + 1, nivelMm);

        /// <summary>O usuário pode analisar a transição em outro andar: vale a cota de onde a descida parte.</summary>
        internal IdentidadeDoShaft No(DescidaReta descida) => descida == null ? this
            : Com(Transicao, descida.Caminho.Analisado.Pavimento.NivelMm);

        private IdentidadeDoShaft Com(int transicao, double nivelMm) =>
            new IdentidadeDoShaft(transicao, TipoMm, nivelMm, Atende) { Divisorias = Divisorias, Partidas = Partidas };

        /// <summary>Os dois guardam a mesma etapa da descida de um mesmo aparelho.</summary>
        internal bool Disputa(IdentidadeDoShaft outra) => outra.Transicao == Transicao && MesmoNivel(outra.TipoMm, TipoMm) &&
            Atende.Any(a => outra.Atende.Any(b => MesmoAparelho(a, b, Divisorias.Concat(outra.Divisorias))));

        internal static bool MesmoAparelho((TipoDeAparelho Tipo, IReadOnlyList<Ponto> Pecas) a,
            (TipoDeAparelho Tipo, IReadOnlyList<Ponto> Pecas) b, IEnumerable<RegiaoEmPlanta> divisorias) =>
            a.Tipo == b.Tipo && a.Pecas.Any(p => b.Pecas.Any(q => AparelhosDoPavimento.MesmaPeca(p, q, divisorias)));

        internal static bool MesmoNivel(double aMm, double bMm) => Math.Abs(aMm - bMm) < RegrasDaLeitura.EntrePavimentosMm;

        /// <summary>O texto gravado no modelo: versão, etapa, cota do tipo, cota do nível e os aparelhos, em milímetros. Na reserva, o
        /// contorno do shaft do tipo vem depois do aparelho, separado por @.</summary>
        public override string ToString()
        {
            string Mm(double valor) => valor.ToString("0.###", CultureInfo.InvariantCulture);
            string Pontos(IEnumerable<Ponto> pontos) => string.Join(";", pontos.Select(p => $"{Mm(p.X)};{Mm(p.Y)}"));
            return string.Join("|", new[] { Versao, Transicao.ToString(CultureInfo.InvariantCulture), Mm(TipoMm), Mm(NivelMm) }
                .Concat(Atende.Zip(Partidas, (a, partida) => $"{a.Tipo};{Pontos(a.Pecas)}" + (partida == null ? "" : "@" + Pontos(partida)))));
        }

        /// <summary>Nula no texto de outra versão ou estragado: o shaft segue como os que nunca tiveram o dado.</summary>
        public static IdentidadeDoShaft Ler(string texto)
        {
            var partes = (texto ?? "").Split('|');
            if (partes.Length < 5 || partes[0] != Versao || !Inteiro(partes[1], out int transicao) ||
                !Mm(partes[2], out double tipoMm) || !Mm(partes[3], out double nivelMm)) return null;
            var atende = new List<(TipoDeAparelho, IReadOnlyList<Ponto>)>();
            var partidas = new List<IReadOnlyList<Ponto>>();
            foreach (string parte in partes.Skip(4))
            {
                var lados = parte.Split('@');
                var campos = lados[0].Split(';');
                var pecas = Pontos(campos.Skip(1).ToArray());
                var partida = lados.Length == 2 ? Pontos(lados[1].Split(';')) : null;
                if (pecas == null || !Enum.GetNames(typeof(TipoDeAparelho)).Contains(campos[0]) || lados.Length > 2 ||
                    lados.Length == 2 && (partida?.Count != 4 || !ContornoImplantacao.Valido(partida))) return null;
                atende.Add(((TipoDeAparelho)Enum.Parse(typeof(TipoDeAparelho), campos[0]), pecas));
                partidas.Add(partida);
            }
            return new IdentidadeDoShaft(transicao, tipoMm, nivelMm, atende) { Partidas = partidas.AsReadOnly() };
        }

        // Pares de X e Y. Nulo quando falta um número ou algum está estragado.
        private static IReadOnlyList<Ponto> Pontos(string[] campos)
        {
            if (campos.Length == 0 || campos.Length % 2 != 0) return null;
            var pontos = new List<Ponto>();
            for (int i = 0; i < campos.Length; i += 2)
            {
                if (!Mm(campos[i], out double x) || !Mm(campos[i + 1], out double y)) return null;
                pontos.Add(new Ponto(x, y, 0));
            }
            return pontos.AsReadOnly();
        }

        private static bool Inteiro(string texto, out int valor) =>
            int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out valor);

        private static bool Mm(string texto, out double valor) =>
            double.TryParse(texto, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                out valor) && Medida.Finito(valor);
    }
}
