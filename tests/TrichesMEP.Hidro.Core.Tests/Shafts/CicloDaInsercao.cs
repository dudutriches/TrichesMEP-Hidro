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
            return (ShaftsInseridosTests.Inserir(r, linhas).Select(s => ShaftsInseridosTests.NoModelo(s, nivelMm: s.Identidade.NivelMm)).ToArray(),
                r.Plano.Escolhidas.Select((o, i) => ReservasProntasTests.NoModelo(o, $"TR-{i + 1}")).ToArray());
        }

        /// <summary>O projetista pode inserir tudo, só uma das partes ou aos poucos. Na última, metade dos shafts entra sem a reserva dele, e
        /// metade das reservas, sem o shaft.</summary>
        internal static IEnumerable<(string Nome, ShaftExistente[] NoTipo, (int Nivel, ShaftExistente Shaft)[] Reservas)> Estados(
            ShaftExistente[] noTipo, (int Nivel, ShaftExistente Shaft)[] reservas)
        {
            T[] Metade<T>(T[] todos, int resto) => todos.Where((_, i) => i % 2 == resto).ToArray();
            yield return ("com tudo", noTipo, reservas);
            if (reservas.Length == 0) yield break;
            yield return ("só com os shafts do tipo", noTipo, new (int, ShaftExistente)[0]);
            yield return ("só com as reservas", new ShaftExistente[0], reservas);
            yield return ("com metade de cada", Metade(noTipo, 0), Metade(reservas, 0));
            yield return ("com metades trocadas", Metade(noTipo, 1), Metade(reservas, 0));
        }

        /// <summary>O que a segunda análise esqueceu do que está no modelo. O mesmo shaft fica no mesmo lugar, ninguém ganha outro, e quem
        /// tinha proposta não a perde.</summary>
        internal static IEnumerable<string> Esquecidos(PredioSorteado antes, ResultadoDaAnalise primeira, PredioSorteado agora,
            ResultadoDaAnalise segunda, ShaftExistente[] noTipo, (int Nivel, ShaftExistente Shaft)[] reservas)
        {
            for (int i = 0; i < antes.Aparelhos.Count; i++)
            {
                string nome = $"{antes.Aparelhos[i].Tipo} {i}";
                var linha = RetratoDoResultado.LinhaDe(antes, primeira, i);
                if (linha == null || linha.Descida.Vencidos == 0) continue;
                var shaft = noTipo.SingleOrDefault(s => MesmoRetangulo(s, linha.Local));
                var depois = RetratoDoResultado.LinhaDe(agora, segunda, i);
                if (shaft != null && (depois?.Verificacao.JaInserido != shaft.Codigo || !MesmoRetangulo(shaft, depois.Local)))
                {
                    yield return $"{nome} tem {shaft.Codigo} e a nova análise lhe dá {depois?.Verificacao.JaInserido ?? "um shaft novo"}";
                    continue;
                }
                var desvio = primeira.Plano.Para(linha);
                if (desvio == null) continue;
                var novo = depois == null ? null : segunda.Plano.Para(depois);
                var (nivel, reserva) = reservas.SingleOrDefault(r => r.Nivel == desvio.Indice && MesmoRetangulo(r.Shaft, desvio.Local.Local));
                if (reserva == null && novo == null) yield return $"{nome} tinha proposta e a nova análise não acha nenhuma";
                if (reserva == null) continue;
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
