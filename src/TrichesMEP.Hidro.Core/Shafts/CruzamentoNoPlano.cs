using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Dois tubos do plano no mesmo lugar, ditos pelo nome. A escolha não propõe nenhum assim: sobra o que já está no modelo e não
    /// tem outra rota.</summary>
    internal sealed class CruzamentoNoPlano
    {
        private readonly (IReadOnlyList<LocalAnalisado> Origens, string Texto)[] _linhas;
        private readonly string _acao;

        /// <param name="inseridos">Os códigos do que está no modelo e pode sair do lugar.</param>
        private CruzamentoNoPlano(string texto, IEnumerable<string> inseridos, params (IReadOnlyList<LocalAnalisado>, string)[] linhas)
        {
            var mover = inseridos.Where(c => c != null).Select(TextoDosInseridos.Codigo).Distinct().ToList();
            _acao = mover.Count == 0 ? "Estude outro desvio." : $"Mova {string.Join(" ou ", mover)}.";
            Frase = $"{texto} {_acao}";
            _linhas = linhas;
        }

        /// <summary>O que o alto da lista diz: "O desvio de X cruza o de Y em Tipo 2. Mova TR-1 ou TR-2."</summary>
        internal string Frase { get; }

        /// <summary>O mesmo, na linha de cada um, com o nome do outro.</summary>
        internal IEnumerable<FatoDoShaft> Fatos(LocalAnalisado linha) => _linhas.Where(l => l.Origens.Any(o => o.Lugar == linha.Lugar))
            .Select(l => new FatoDoShaft(MotivoDoFato.CruzaComOutro, l.Texto, _acao));

        /// <param name="principais">As linhas do tipo, com as que descem retas.</param>
        internal static IReadOnlyList<CruzamentoNoPlano> De(IReadOnlyList<LocalAnalisado> principais, IReadOnlyList<OpcaoDeTransicao> desvios)
        {
            var retas = PlanejamentoDeShafts.DescidasRetas(principais);
            return desvios.SelectMany((a, i) => Dele(a).Concat(desvios.Skip(i + 1).SelectMany(b => a.Indice > b.Indice ? Entre(b, a) : Entre(a, b)))
                .Concat(retas.SelectMany(reta => NaPrumada(a, reta)))).ToList();
        }

        private static IEnumerable<CruzamentoNoPlano> Dele(OpcaoDeTransicao desvio)
        {
            if (desvio.NoModelo && desvio.Simulacao.TemInterferenciaInterna)
                yield return new CruzamentoNoPlano($"Os tubos de {Nomes(desvio)} se cruzam no desvio em {Andar(desvio)}.", new[] { Codigo(desvio) });
        }

        /// <param name="a">O do andar de cima, ou do mesmo.</param>
        private static IEnumerable<CruzamentoNoPlano> Entre(OpcaoDeTransicao a, OpcaoDeTransicao b)
        {
            string x = Nomes(a), y = Nomes(b), andar = Andar(b);
            var codigos = new[] { Codigo(a), Codigo(b) };
            if (a.Indice == b.Indice && a.Simulacao.InterfereCom(b.Simulacao))
                yield return new CruzamentoNoPlano($"O desvio de {x} cruza o de {y} em {andar}.", codigos,
                    (a.Origens, $"O desvio cruza o de {y} em {andar}."), (b.Origens, $"O desvio cruza o de {x} em {andar}."));
            else if (a.Local.Local.Sobrepoe(b.Local.Local.Retangulo))
                yield return new CruzamentoNoPlano($"As reservas de {x} e de {y} ocupam o mesmo lugar em {andar}.", codigos,
                    (a.Origens, $"A reserva ocupa o lugar da de {y} em {andar}."), (b.Origens, $"A reserva ocupa o lugar da de {x} em {andar}."));
            if (a.Indice == b.Indice) yield break;
            // Até o andar do desvio dela, b desce pelo shaft do tipo. Abaixo do seu, a desce pela reserva.
            foreach (var naPrumada in b.Origens.SelectMany(origem => NaPrumada(a, origem))) yield return naPrumada;
            if (b.Atravessa(TubosDaTransicao.NoAndar(a.Local.Descida, b.Indice - a.Indice - 1)))
                yield return NaPrumada(b, "O desvio", "passa pela prumada", x, a.Origens, codigos);
        }

        private static IEnumerable<CruzamentoNoPlano> NaPrumada(OpcaoDeTransicao desvio, LocalAnalisado reta)
        {
            if (!desvio.AtingeVertical(reta)) yield break;
            var (oQue, faz) = desvio.Local.Local.Sobrepoe(reta.Local.Retangulo) ? ("A reserva", "ocupa o lugar da prumada")
                : ("O desvio", "passa pela prumada");
            yield return NaPrumada(desvio, oQue, faz, reta.Lugar.Nome, new[] { reta }, new[] { Codigo(desvio), reta.Verificacao.JaInserido });
        }

        private static CruzamentoNoPlano NaPrumada(OpcaoDeTransicao desvio, string oQue, string faz, string dona,
            IReadOnlyList<LocalAnalisado> donas, IEnumerable<string> codigos)
        {
            string x = Nomes(desvio), andar = Andar(desvio);
            return new CruzamentoNoPlano($"{oQue} de {x} {faz} de {dona} em {andar}.", codigos,
                (desvio.Origens, $"{oQue} {faz} de {dona} em {andar}."), (donas, $"{oQue} de {x} {faz} em {andar}."));
        }

        private static string Nomes(OpcaoDeTransicao desvio) => AlteracaoDeShafts.Nomes(desvio);
        private static string Andar(OpcaoDeTransicao desvio) => desvio.Local.Descida.Caminho.Analisado.Nome;
        private static string Codigo(OpcaoDeTransicao desvio) => desvio.Local.Verificacao.JaInserido;
    }
}
