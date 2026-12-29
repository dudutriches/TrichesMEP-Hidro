using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using static TrichesMEP.Hidro.Core.Tests.Shafts.MedidasPorAmostra;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O caminho da janela num prédio sorteado: analisar, inserir tudo e analisar de novo com os shafts no modelo.</summary>
    internal static class CicloDaInsercao
    {
        internal static ResultadoDaAnalise Planejar(PredioSorteado p, ShaftExistente[] noTipo = null,
            params (int, ShaftExistente)[] reservas)
        {
            var pedido = Pedido(p, noTipo);
            var existentes = ReservasProntasTests.Existentes(pedido, p.Existentes.Concat(reservas).ToArray());
            return PredioAnalisado.NaCena(p, () => new SessaoDeTransicoes().Planejar(pedido, existentes, null, 80, null, default));
        }

        internal static ResultadoDaAnalise SoOTipo(PredioSorteado p) =>
            PredioAnalisado.NaCena(p, () => AnalisePorAparelho.Executar(Pedido(p, null), null, default));

        private static PedidoPorAparelho Pedido(PredioSorteado p, ShaftExistente[] noTipo) => new PedidoPorAparelho(p.Torre.Caminho(),
            Array.Empty<(TipoDeAparelho, Ponto)>(), null, null, p.Esgoto, p.Pluvial, noTipo ?? Array.Empty<ShaftExistente>(),
            Array.Empty<Ponto>(), new AlturasInformadas(p.PeDireitoMm, null, false, false), Array.Empty<string>(), Array.Empty<string>());

        /// <summary>As linhas principais que descem e as reservas do plano, como a família as devolve na leitura seguinte.</summary>
        internal static (ShaftExistente[] NoTipo, (int Nivel, ShaftExistente Shaft)[] Reservas) Inserir(ResultadoDaAnalise r)
        {
            var linhas = ConferenteDoTipo.Principais(r).Where(l => l.Descida.Vencidos > 0).ToArray();
            return (ShaftsInseridosTests.Inserir(r, linhas).Select(s => ShaftsInseridosTests.NoModelo(s)).ToArray(),
                r.Plano.Escolhidas.Select((o, i) => ReservasProntasTests.NoModelo(o, $"TR-{i + 1}")).ToArray());
        }

        /// <summary>O que a segunda análise esqueceu do que está no modelo. O mesmo shaft fica no mesmo lugar, e ninguém ganha
        /// outro.</summary>
        internal static IEnumerable<string> Esquecidos(PredioSorteado antes, ResultadoDaAnalise primeira, PredioSorteado agora,
            ResultadoDaAnalise segunda, ShaftExistente[] noTipo, (int Nivel, ShaftExistente Shaft)[] reservas)
        {
            for (int i = 0; i < antes.Aparelhos.Count; i++)
            {
                string nome = $"{antes.Aparelhos[i].Tipo} {i}";
                var linha = RetratoDoResultado.LinhaDe(antes, primeira, i);
                if (linha == null || linha.Descida.Vencidos == 0) continue;
                var shaft = noTipo.Single(s => MesmoRetangulo(s, linha.Local));
                var depois = RetratoDoResultado.LinhaDe(agora, segunda, i);
                if (depois?.Verificacao.JaInserido != shaft.Codigo || !MesmoRetangulo(shaft, depois.Local))
                {
                    yield return $"{nome} tem {shaft.Codigo} e a nova análise lhe dá {depois?.Verificacao.JaInserido ?? "um shaft novo"}";
                    continue;
                }
                var desvio = primeira.Plano.Para(linha);
                if (desvio == null) continue;
                var (nivel, reserva) = reservas.Single(r => r.Nivel == desvio.Indice && MesmoRetangulo(r.Shaft, desvio.Local.Local));
                var novo = segunda.Plano.Para(depois);
                if (novo?.Local.Verificacao.JaInserido != reserva.Codigo || novo.Indice != nivel ||
                    !MesmoRetangulo(reserva, novo.Local.Local))
                    yield return $"{nome} tem a reserva {reserva.Codigo} no andar {nivel} e a nova análise propõe " +
                        (novo == null ? "nenhuma" : $"{novo.Local.Verificacao.JaInserido ?? "outra"} no andar {novo.Indice}");
            }
        }

        private static bool MesmoRetangulo(ShaftExistente shaft, LocalDeShaft local) =>
            local.Retangulo.All(p => shaft.Retangulo.Any(q => Planta(p, q) < 0.01));
    }
}
