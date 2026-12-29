using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Interseções estimadas das reservas e dos tubos verticais com as partes de bancadas e vidros de box.</summary>
    public static class ContatosDaArquitetura
    {
        internal static (int Reservas, int Tubos) Contar(OpcaoDeTransicao opcao) => Contar(Contatos(opcao));

        internal static (int Reservas, int Tubos) Contar(LocalAnalisado linha, int indice = int.MaxValue) =>
            Contar(Verticais(linha, indice));

        public static IEnumerable<string> Descrever(OpcaoDeTransicao opcao) => Contatos(opcao).Select(Descricao);

        public static IEnumerable<string> Descrever(LocalAnalisado reta) => Verticais(reta).Select(Descricao);

        /// <summary>Os da descida inteira do lugar: até o andar do desvio, na posição da origem, e dali para baixo, na reserva nova.</summary>
        internal static IEnumerable<FatoDoShaft> Fatos(LocalAnalisado linha, OpcaoDeTransicao opcao = null)
        {
            var contatos = (opcao == null ? Verticais(linha) : Verticais(linha, opcao.Indice).Concat(Verticais(opcao.Local)))
                .ToLookup(c => c.Tubos > 0, Descricao);
            if (contatos[true].Any())
                yield return new FatoDoShaft(MotivoDoFato.TuboNaArquitetura, "Possível contato de tubo com bancada ou box.",
                    "Confira em corte.", string.Join(" ", contatos[true]));
            if (contatos[false].Any())
                yield return new FatoDoShaft(MotivoDoFato.ReservaNaArquitetura, "A reserva pega bancada ou box.",
                    "Confira em corte.", string.Join(" ", contatos[false]));
        }

        private static (int Reservas, int Tubos) Contar(IEnumerable<(string Nivel, PecaLida Peca, bool Reserva, int Tubos)> contatos)
        {
            int reservas = 0, tubos = 0;
            foreach (var contato in contatos)
            {
                if (contato.Reserva) reservas++;
                tubos += contato.Tubos;
            }
            return (reservas, tubos);
        }

        private static string Descricao((string Nivel, PecaLida Peca, bool Reserva, int Tubos) contato)
        {
            string tubos = contato.Tubos == 1 ? "1 tubo" : $"{contato.Tubos} tubos";
            string onde = !contato.Reserva ? tubos : contato.Tubos == 0 ? "reserva" : "reserva e " + tubos;
            string conferir = contato.Peca.Tipo == TipoDePeca.Box ? "a divisória e a abertura do box" : "o tampo e a base";
            return $"{contato.Peca.Referencia} em {contato.Nivel}. Contato estimado com {onde}. Confira {conferir} em corte.";
        }

        // Alguns vínculos trazem a divisória do banho como parede leve. A hipótese vale só na conferência.
        internal static IReadOnlyList<PecaLida> PecasDesteNivel(PavimentoDaDescida nivel)
        {
            var pecas = nivel.Pecas.Where(p => p.Tipo is TipoDePeca.Box or TipoDePeca.Bancada).ToList();
            var chuveiros = nivel.Pecas.Where(p => p.Tipo == TipoDePeca.Chuveiro).ToArray();
            if (chuveiros.Length == 0) return pecas;
            var piso = nivel.Pavimento;
            foreach (var p in piso.Elementos)
                if (p.Categoria == CategoriaDoPrisma.ParedeLeve && p.FundoMm > piso.NivelMm + Medida.Epsilon &&
                    p.TopoMm < piso.NivelAcimaMm - Medida.Epsilon && GeradorDeCandidatos.EhParedeFina(p) &&
                    chuveiros.Any(c => VidroDeBox.PertoDoChuveiro(p.Regiao, c.Corpo)))
                    pecas.Add(new PecaLida(TipoDePeca.Box, p.Regiao, p.FundoMm, p.TopoMm, p.Referencia));
            return pecas;
        }

        // A partir do nível do desvio só a reserva de chegada continua até o piso.
        private static IEnumerable<(string Nivel, PecaLida Peca, bool Reserva, int Tubos)> Contatos(OpcaoDeTransicao opcao) =>
            opcao.Origens.SelectMany(o => Verticais(o, opcao.Indice)).Concat(Verticais(opcao.Local));

        private static IEnumerable<(string Nivel, PecaLida Peca, bool Reserva, int Tubos)> Verticais(LocalAnalisado linha,
            int indice = int.MaxValue)
        {
            var descida = linha.Descida;
            if (descida?.Caminho == null) yield break;
            var caminho = descida.Caminho;
            const double recuo = GeradorDeCandidatos.RecuoDeContatoMm;
            var reserva = linha.Local.Recuado(recuo, recuo);
            for (int i = -1; i < indice && i + 1 < descida.Vencidos && i < caminho.Pavimentos.Count; i++)
            {
                var nivel = i < 0 ? caminho.Analisado : caminho.Pavimentos[i];
                foreach (var peca in nivel.PecasParaConferir)
                {
                    if (!peca.Corpo.Sobrepoe(linha.Local.Retangulo)) continue;
                    var partes = peca.Partes.Where(p => p.TopoMm > nivel.Pavimento.NivelMm + Medida.Epsilon &&
                        p.FundoMm < nivel.Pavimento.NivelAcimaMm - Medida.Epsilon && p.TopoMm > p.FundoMm + Medida.Epsilon).ToList();
                    bool ocupa = partes.Any(p => p.Corpo.Sobrepoe(reserva));
                    int tubos = TubosDaTransicao.NoAndar(descida, i).Count(t =>
                        partes.Any(p => p.Corpo.Cobre(t.Centro, t.ExternoMm / 2 - Medida.Epsilon)));
                    if (ocupa || tubos > 0) yield return (nivel.Nome, peca, ocupa, tubos);
                }
            }
        }
    }
}
