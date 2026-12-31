using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using static TrichesMEP.Hidro.Core.Tests.Shafts.MedidasPorAmostra;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Confere o que a classe de cada origem diz depois de refinar: a laje e a bancada por onde a prumada passa aparecem nos
    /// detalhes, e o desvio sem as curvas montadas fica por conferir.</summary>
    internal static class ConferenteDaClasse
    {
        // Um pouco para dentro da borda: encostar na laje ou na bancada não é passar por ela.
        private const double ParaDentroMm = 3;

        internal static IEnumerable<string> Conferir(ResultadoDaAnalise r, RefinamentoDeShafts estudo)
        {
            foreach (var (linha, classe) in ConferenteDoTipo.Principais(r).Zip(estudo.Classificacoes(r), (l, c) => (l, c)))
            {
                var desvio = r.Plano.Para(linha);
                if (desvio != null && r == estudo.Original && classe.Classe < ClasseDeShaft.FaltaConferir)
                    yield return $"{classe.Nome}: {classe.Rotulo} antes de montar as curvas";
                if (desvio != null && r != estudo.Original && estudo.SemMontagem.Length > 0 &&
                    !r.Plano.Pendencias.Contains(estudo.SemMontagem))
                    yield return "o plano não avisa quem ficou sem montagem";
                if (linha.Descida.Vencidos == 0 || desvio == null && !linha.Descida.ChegaAoFim) continue;
                var achados = NoCaminho(linha, desvio == null ? linha.Descida.Vencidos : desvio.Indice + 1);
                if (desvio != null) achados = achados.Concat(NoCaminho(desvio.Local, desvio.Local.Descida.Vencidos));
                foreach (string peca in achados.Distinct())
                    if (!classe.Detalhes.Contains(peca)) yield return $"{classe.Nome}: os detalhes não falam de {peca}";
                    else if (classe.Classe == ClasseDeShaft.Pronto) yield return $"{classe.Nome}: Pronto, com {peca} no caminho";
            }
        }

        /// <summary>Quem perdeu a classe que tinha, no mesmo prédio, depois de inserir o que o plano propôs.</summary>
        internal static IEnumerable<string> Pioraram(ResultadoDaAnalise antes, ResultadoDaAnalise depois) =>
            from linha in ConferenteDoTipo.Principais(antes)
            let era = antes.Classificacao(linha)
            let ficou = depois.Classificacao(ConferenteDoTipo.Principais(depois).Single(l => l.Lugar.Nome == linha.Lugar.Nome))
            where ficou.Classe > era.Classe
            select $"{era.Nome} era {era.Titulo} e ficou {ficou.Titulo}";

        // As lajes que a bolsa de um tubo fura e as bancadas e os boxes sob a reserva, do andar da linha para baixo.
        private static IEnumerable<string> NoCaminho(LocalAnalisado linha, int andares)
        {
            var d = linha.Descida;
            var reserva = Malha(linha.Local.Retangulo, ParaDentroMm).ToList();
            for (int i = 0; i < andares; i++)
            {
                var andar = i == 0 ? d.Caminho.Analisado : d.Caminho.Pavimentos[i - 1];
                foreach (var laje in andar.Pavimento.Elementos.Where(e => e.Categoria == CategoriaDoPrisma.Laje &&
                    Math.Abs(e.TopoMm - andar.Pavimento.NivelMm) < 1))
                    if (d.Tubos.Any(t => t.Rede != RedeDaPrumada.Ventilacao &&
                        AteMm(t.Centro, laje.Regiao) < ConferenteDoDesvio.RaioDaBolsaMm - ParaDentroMm)) yield return laje.Referencia;
                foreach (var p in andar.Pecas.Where(p => p.Tipo is TipoDePeca.Bancada or TipoDePeca.Box))
                    if (reserva.Any(q => AteMm(q, p.Corpo) == 0)) yield return $"{p.Referencia} em {andar.Nome}";
            }
        }
    }
}
