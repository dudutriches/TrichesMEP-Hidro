using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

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
        }

        public int Transicao { get; }
        public double TipoMm { get; }
        public double NivelMm { get; }
        /// <summary>Cada aparelho com o centro das peças que ele reunia. Uma só que continue no lugar basta para reconhecê-lo.</summary>
        public IReadOnlyList<(TipoDeAparelho Tipo, IReadOnlyList<Ponto> Pecas)> Atende { get; }
        /// <summary>As do pavimento em que os aparelhos foram lidos, para não confundir dois de costas. Não vão para o modelo.</summary>
        internal IReadOnlyList<RegiaoEmPlanta> Divisorias { get; private set; } = Array.Empty<RegiaoEmPlanta>();

        /// <summary>A que o shaft desta linha do tipo vai guardar. Nula em Meu ponto, que não é de aparelho nenhum.</summary>
        internal static IdentidadeDoShaft DoTipo(LocalAnalisado linha)
        {
            if (linha.Descida?.Caminho == null || linha.Lugar.Aparelhos.Count == 0) return null;
            var tipo = linha.Descida.Caminho.Analisado.Pavimento;
            return De(0, tipo, tipo.NivelMm, linha.Lugar.Aparelhos);
        }

        internal static IdentidadeDoShaft De(int transicao, PavimentoLido tipo, double nivelMm, IEnumerable<Aparelho> aparelhos) =>
            new IdentidadeDoShaft(transicao, tipo.NivelMm, nivelMm, aparelhos.Select(a => (a.Tipo, a.Pecas)).ToList())
                { Divisorias = AparelhosDoPavimento.Divisorias(tipo) };

        /// <summary>A da reserva que continua a descida desta, em outro nível.</summary>
        internal IdentidadeDoShaft Seguinte(double nivelMm) =>
            new IdentidadeDoShaft(Transicao + 1, TipoMm, nivelMm, Atende) { Divisorias = Divisorias };

        /// <summary>O usuário pode analisar a transição em outro andar: vale a cota de onde a descida parte.</summary>
        internal IdentidadeDoShaft No(DescidaReta descida) => descida == null ? this
            : new IdentidadeDoShaft(Transicao, TipoMm, descida.Caminho.Analisado.Pavimento.NivelMm, Atende) { Divisorias = Divisorias };

        /// <summary>Os dois guardam a mesma etapa da descida de um mesmo aparelho.</summary>
        internal bool Disputa(IdentidadeDoShaft outra) => outra.Transicao == Transicao && MesmoNivel(outra.TipoMm, TipoMm) &&
            Atende.Any(a => outra.Atende.Any(b => MesmoAparelho(a, b, Divisorias.Concat(outra.Divisorias))));

        internal static bool MesmoAparelho((TipoDeAparelho Tipo, IReadOnlyList<Ponto> Pecas) a,
            (TipoDeAparelho Tipo, IReadOnlyList<Ponto> Pecas) b, IEnumerable<RegiaoEmPlanta> divisorias) =>
            a.Tipo == b.Tipo && a.Pecas.Any(p => b.Pecas.Any(q => AparelhosDoPavimento.MesmaPeca(p, q, divisorias)));

        internal static bool MesmoNivel(double aMm, double bMm) => Math.Abs(aMm - bMm) < RegrasDaLeitura.EntrePavimentosMm;

        /// <summary>O texto gravado no modelo: versão, etapa, cota do tipo, cota do nível e os aparelhos, em milímetros.</summary>
        public override string ToString()
        {
            string Mm(double valor) => valor.ToString("0.###", CultureInfo.InvariantCulture);
            return string.Join("|", new[] { Versao, Transicao.ToString(CultureInfo.InvariantCulture), Mm(TipoMm), Mm(NivelMm) }
                .Concat(Atende.Select(a => a.Tipo + string.Concat(a.Pecas.Select(p => $";{Mm(p.X)};{Mm(p.Y)}")))));
        }

        /// <summary>Nula no texto de outra versão ou estragado: o shaft segue como os que nunca tiveram o dado.</summary>
        public static IdentidadeDoShaft Ler(string texto)
        {
            var partes = (texto ?? "").Split('|');
            if (partes.Length < 5 || partes[0] != Versao || !Inteiro(partes[1], out int transicao) ||
                !Mm(partes[2], out double tipoMm) || !Mm(partes[3], out double nivelMm)) return null;
            var atende = new List<(TipoDeAparelho, IReadOnlyList<Ponto>)>();
            foreach (string parte in partes.Skip(4))
            {
                var campos = parte.Split(';');
                if (campos.Length < 3 || campos.Length % 2 == 0 || !Enum.GetNames(typeof(TipoDeAparelho)).Contains(campos[0])) return null;
                var pecas = new List<Ponto>();
                for (int i = 1; i < campos.Length; i += 2)
                {
                    if (!Mm(campos[i], out double x) || !Mm(campos[i + 1], out double y)) return null;
                    pecas.Add(new Ponto(x, y, 0));
                }
                atende.Add(((TipoDeAparelho)Enum.Parse(typeof(TipoDeAparelho), campos[0]), pecas.AsReadOnly()));
            }
            return new IdentidadeDoShaft(transicao, tipoMm, nivelMm, atende);
        }

        private static bool Inteiro(string texto, out int valor) =>
            int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out valor);

        private static bool Mm(string texto, out double valor) =>
            double.TryParse(texto, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                out valor) && Medida.Finito(valor);
    }
}
