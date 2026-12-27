using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Compara, para cada parada, os entreforros que a prumada ainda consegue alcançar.</summary>
    public static class AnaliseDasTransicoes
    {
        public static ResultadoDaAnalise Executar(PedidoPorAparelho pedido,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? declividade, double curvaMm,
            IProgress<double> progresso, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            var etapas = new Etapas(progresso);
            var tipo = AnalisePorAparelho.Executar(pedido, etapas, cancelar);
            etapas.Transicoes = true;
            tipo.Plano = Planejar(tipo.Locais, existentes, pedido.Alturas?.PeDireitoMm, declividade,
                curvaMm, etapas, cancelar);
            return tipo;
        }

        public static PlanoDeTransicoes Planejar(IReadOnlyList<LocalAnalisado> linhas,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? peDireitoMm, double? declividade,
            double curvaMm, IProgress<double> progresso, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            var origens = linhas.Where(TubosDaTransicao.DoTipo).ToList();
            var opcoes = new List<OpcaoDeTransicao>();
            var avisos = new List<string>();
            int andares = origens.Select(o => o.Descida.Vencidos).DefaultIfEmpty().Max();
            if (andares > 0 && (existentes.Count != origens[0].Descida.Caminho.Pavimentos.Count ||
                origens.Any(o => o.Descida.Caminho != origens[0].Descida.Caminho)))
                throw new ArgumentException("Confira os níveis e os shafts existentes da mesma leitura.");
            var alturas = new AlturasInformadas(peDireitoMm, null, false, false);
            if (peDireitoMm.HasValue && andares > 0)
                avisos.Add($"Onde faltou forro na leitura foi usado o pé-direito de {Numero(peDireitoMm.Value / 1000, "0.00")} m.");
            int passos = origens.Sum(o => o.Descida.Vencidos), feitos = 0;
            for (int i = andares - 1; i >= 0; i--)
            {
                cancelar.ThrowIfCancellationRequested();
                var caminho = origens[0].Descida.Caminho;
                var aqui = caminho.Pavimentos[i];
                var restante = new CaminhoDaDescida(aqui, caminho.Pavimentos.Skip(i + 1).ToList(),
                    caminho.Saida, caminho.AreasSemTubo);
                var grades = new GradesDaTransicao(restante, alturas, curvaMm);
                var neste = origens.Where(o => o.Descida.Vencidos > i).ToList();
                var primeiras = new Dictionary<LocalAnalisado, OpcaoDeTransicao>();
                foreach (var origem in neste)
                {
                    var individual = Calcular(new[] { origem });
                    if (individual.Count > 0) primeiras.Add(origem, individual[0]);
                    opcoes.AddRange(individual);
                    progresso?.Report(0.95 * ++feitos / passos);
                }
                // Só recalcula pares onde as primeiras reservas ou rotas disputam espaço na parada.
                var paradas = neste.Where(o => o.Descida.Vencidos == i + 1).ToList();
                for (int n = 0; n < paradas.Count; n++)
                foreach (var outra in TubosDaTransicao.Parceiras(paradas[n], paradas.Skip(n + 1).ToList()))
                    if (!primeiras.TryGetValue(paradas[n], out var um) || !primeiras.TryGetValue(outra, out var dois) ||
                        um.IncompativelCom(dois))
                        opcoes.AddRange(Calcular(new[] { paradas[n], outra }));

                List<OpcaoDeTransicao> Calcular(LocalAnalisado[] grupo)
                {
                    cancelar.ThrowIfCancellationRequested();
                    var entradas = grupo.SelectMany(o => TubosDaTransicao.NoAndar(o.Descida, i))
                        .Select((t, pos) => new PrumadaDeEntrada($"{TextoDeShafts.DaRede(t.Rede)}, ponto {pos + 1}",
                            t.Rede, t.Centro, t.DnMm, t.ExternoMm, declividade)).ToList();
                    var analise = new PedidoDeAnalise(aqui.Pavimento, null, alturas, null, entradas,
                        DimensoesDoShaft.Sugerir(entradas), curvaMm, aqui.AreasSemShaft.Concat(aqui.Vagas).ToList(),
                        caminho.AreasSemTubo, Array.Empty<RegiaoEmPlanta>(), existentes[i], Array.Empty<Ponto>(),
                        Array.Empty<string>(), descida: restante);
                    ResultadoDaAnalise resultado;
                    try
                    {
                        resultado = AnaliseDeShafts.Executar(analise, null, cancelar,
                            grupo.Length == 1 ? null : TransicaoCompartilhada.Eixos(grupo), grades);
                    }
                    catch (InvalidOperationException recusa)
                    {
                        avisos.Add($"{aqui.Nome} · {recusa.Message}");
                        return new List<OpcaoDeTransicao>();
                    }
                    avisos.AddRange(resultado.Pendencias.Select(p => $"{aqui.Nome} · {p}"));
                    return resultado.Locais.Where(l => l.Viavel && l.Descida?.ChegaAoFim == true &&
                        l.Descida.DeFora.Count == 0 && l.Verificacao.JaInserido == null &&
                        !existentes.Skip(i + 1).SelectMany(e => e).Any(s => s.Situacao == SituacaoDoShaft.Aprovado &&
                            l.Local.Sobrepoe(s.Retangulo)))
                        .Select(l => new OpcaoDeTransicao(grupo, i, l, entradas, curvaMm)).ToList();
                }
            }
            var plano = PlanejamentoDeShafts.Escolher(linhas, opcoes, cancelar);
            progresso?.Report(1);
            return new PlanoDeTransicoes(origens, plano.Escolhidas, avisos);
        }

        private sealed class Etapas : IProgress<double>
        {
            private readonly IProgress<double> _destino;
            internal Etapas(IProgress<double> destino) { _destino = destino; }
            internal bool Transicoes { get; set; }
            public void Report(double valor) => _destino?.Report(Transicoes ? 0.1 + 0.9 * valor : valor / 10);
        }
    }
}
