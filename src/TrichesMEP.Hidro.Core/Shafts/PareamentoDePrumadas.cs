using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    internal static class PareamentoDePrumadas
    {
        internal static Ponto AlvoNoShaft(LocalDeShaft shaft, IReadOnlyList<PrumadaDeEntrada> prumadas, PrumadaDeEntrada atual)
        {
            if (prumadas.Count <= 1) return shaft.Centro;
            // Basta contar quantas origens vêm antes da atual na ordenação estável das projeções.
            var chave = (Lateral(shaft, atual.Ponto), Transversal(shaft, atual.Ponto));
            int quantidade = 0, ordem = 0;
            bool antes = true;
            foreach (var p in prumadas)
            {
                if (!p.TemRota) continue;
                quantidade++;
                if (p == atual) antes = false;
                int comparacao = (Lateral(shaft, p.Ponto), Transversal(shaft, p.Ponto)).CompareTo(chave);
                if (comparacao < 0 || (comparacao == 0 && antes)) ordem++;
            }
            if (quantidade <= 1) return shaft.Centro;
            var lugares = shaft.Lugares(atual.DiametroExternoDoDesvioMm, prumadas);
            return Somar(lugares.Primeiro, Vetor(lugares.Primeiro, lugares.Ultimo), (double)ordem / (quantidade - 1));
        }

        internal static DescidaReta AlinharChegadas(LocalDeShaft shaft, DescidaReta descida,
            IReadOnlyList<PrumadaDeEntrada> prumadas, IReadOnlyList<Rota> rotas)
        {
            if (descida == null || descida.Tubos.Count < 2 || rotas.Count < 2) return descida;
            var entradas = prumadas.Where(p => p.TemRota).ToList();
            var tubos = descida.Tubos;
            var indices = Enumerable.Range(0, tubos.Count).Where(i => TemRota(tubos[i])).ToList();
            if (indices.Count != rotas.Count || entradas.Count != rotas.Count) return descida;

            // Só os centros de tubos equivalentes podem trocar de lugar sem alterar a conferência da descida.
            TuboDaDescida[] novos = null;
            var grupos = Enumerable.Range(0, rotas.Count).GroupBy(i =>
            {
                var t = tubos[indices[i]];
                return (t.Rede, Math.Round(t.DnMm, 3), Math.Round(t.ExternoMm, 3));
            });
            foreach (var grupo in grupos.Where(g => g.Count() > 1))
            {
                var chegadas = grupo.OrderBy(i => Lateral(shaft, PontoDeAproximacao(shaft, entradas[i].Ponto, rotas[i])))
                    .ThenBy(i => Lateral(shaft, entradas[i].Ponto)).ThenBy(i => Transversal(shaft, entradas[i].Ponto));
                var centros = grupo.Select(i => tubos[indices[i]].Centro).OrderBy(c => Lateral(shaft, c)).ToList();
                int posicao = 0;
                foreach (int i in chegadas)
                {
                    var t = tubos[indices[i]];
                    var centro = centros[posicao++];
                    if (t.Centro.Equals(centro)) continue;
                    if (novos == null) novos = tubos.ToArray();
                    novos[indices[i]] = new TuboDaDescida(t.Rede, t.DnMm, t.ExternoMm, centro);
                }
            }
            return novos == null ? descida : new DescidaReta(descida.Caminho, descida.Situacao, descida.Vencidos,
                descida.Pavimento, descida.Obstaculo, descida.Avisos, novos, descida.VentilacaoAte, descida.DeFora,
                descida.ComprimentoParaTodosMm);
        }

        private static bool TemRota(TuboDaDescida t) =>
            t.Rede != RedeDaPrumada.Pluvial && t.Rede != RedeDaPrumada.Ventilacao;

        private static Ponto PontoDeAproximacao(LocalDeShaft shaft, Ponto origem, Rota rota)
        {
            var regiao = new RegiaoEmPlanta(shaft.Retangulo);
            for (int i = rota.Pontos.Count - 1; i >= 0; i--)
                if (!regiao.Contem(rota.Pontos[i])) return rota.Pontos[i];
            return rota.Pontos.Count == 0 ? origem : rota.Pontos[0];
        }

        private static double Lateral(LocalDeShaft shaft, Ponto ponto) =>
            Medida.SemRuido(Dot(Vetor(shaft.Centro, ponto), shaft.Direcao));

        private static double Transversal(LocalDeShaft shaft, Ponto ponto) =>
            Medida.SemRuido(Cross(Vetor(shaft.Centro, ponto), shaft.Direcao));
    }
}
