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
        // Onde cada parte termina na barra. As duas últimas só existem quando alguma origem fica sem proposta.
        private const double FimDoTipo = 0.1, FimDaBusca = 0.8, FimDaRevisao = 0.85;

        public static ResultadoDaAnalise Executar(PedidoPorAparelho pedido,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? declividade, double curvaMm,
            IProgress<double> progresso, CancellationToken cancelar) =>
            new SessaoDeTransicoes().Executar(pedido, existentes, declividade, curvaMm, progresso, cancelar);

        internal static ResultadoDaAnalise Calcular(PedidoPorAparelho pedido,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? declividade, double curvaMm,
            IProgress<double> progresso, CancellationToken cancelar, RodadaDeTransicoes rodada, bool emEtapas)
        {
            cancelar.ThrowIfCancellationRequested();
            var tipo = AnalisePorAparelho.Executar(pedido, new Faixa(progresso, 0, FimDoTipo), cancelar, out var lugares, out var planta);
            var aparelhos = lugares.Select(l => l.Aparelho).ToArray();
            var linhas = tipo.Locais.ToList();
            var prontas = new ReservasProntas(linhas, aparelhos, pedido.Caminho, existentes, pedido.Alturas.PeDireitoMm,
                declividade, curvaMm, rodada, cancelar, (linha, partida, indice) =>
                    RevisaoDoTipo.Retomar(linha, partida, indice, linhas, lugares, pedido, planta.Gerador));
            var avisos = prontas.Avisos;
            avisos.AddRange(ShaftsInseridos.DeOutroPavimento(pedido.Existentes.Concat(existentes.SelectMany(e => e)), aparelhos,
                pedido.Caminho));
            var retas = PlanejamentoDeShafts.DescidasRetas(linhas);
            var opcoes = Gerar(prontas.Faltam, retas, existentes, pedido.Alturas.PeDireitoMm, declividade, curvaMm,
                new Faixa(progresso, FimDoTipo, FimDaBusca), cancelar, avisos, rodada);
            var calculadas = opcoes.ToList();
            opcoes.AddRange(prontas.Opcoes);
            var plano = PlanejamentoDeShafts.Escolher(linhas, opcoes, cancelar);
            int paradas = linhas.Count(TubosDaTransicao.DoTipo);
            if (linhas.Any(l => TubosDaTransicao.DoTipo(l) && !plano.Atende(l)))
            {
                progresso?.Report(FimDaBusca);
                cancelar.ThrowIfCancellationRequested();
                plano = RevisaoDoTipo.Tentar(linhas, lugares, pedido, existentes, plano, opcoes, avisos,
                    (nova, notas) =>
                    {
                        var novas = Gerar(new[] { nova }, PlanejamentoDeShafts.DescidasRetas(linhas), existentes,
                            pedido.Alturas.PeDireitoMm, declividade, curvaMm, null, cancelar, notas, rodada);
                        calculadas.AddRange(novas);
                        return novas;
                    }, cancelar);
                int daPrimeira = opcoes.Count;
                retas = PlanejamentoDeShafts.DescidasRetas(linhas);
                plano = new BuscaDasPendentes(linhas, opcoes, prontas, (origens, ocupadas, avanco) => Gerar(origens, retas, existentes,
                    pedido.Alturas.PeDireitoMm, declividade, curvaMm, avanco, cancelar, new List<string>(), rodada, ocupadas: ocupadas),
                    new Faixa(progresso, FimDaRevisao, 1), cancelar).Completar(plano);
                calculadas.AddRange(opcoes.Skip(daPrimeira));
            }
            plano = prontas.Concluir(plano, linhas, cancelar);
            CausaSemProposta.Ocupadas(rodada.Causas, linhas, plano, opcoes.Concat(VoltasSemAsOutras(linhas, plano, existentes,
                pedido.Alturas.PeDireitoMm, declividade, curvaMm, rodada, cancelar)).ToList());
            var revisao = new ReservaNaLaje(pedido, planta.Gerador, planta.Ambientes, existentes, declividade, curvaMm, planta.SemLugar,
                aparelhos);
            var montadas = emEtapas ? plano.Escolhidas : MontagemDasTransicoes.Refinar(plano.Escolhidas, linhas,
                pedido.Alturas.PeDireitoMm, curvaMm, rodada, avisos, cancelar, revisao: revisao, opcoes: calculadas);
            if (!linhas.SequenceEqual(tipo.Locais))
                tipo = new ResultadoDaAnalise(linhas, tipo.Descartados, tipo.Pendencias, tipo.Avisos,
                    tipo.AlturasDoAnalisado, tipo.AlturasDoAbaixo, tipo.Resumo);
            tipo.SemDono = ShaftsInseridos.SemDono(existentes, linhas, pedido.Caminho.Analisado.Pavimento.NivelMm);
            avisos.AddRange(TextoDosInseridos.SemDado(tipo.SemDono, pedido.Caminho));
            int diretas = paradas - linhas.Count(TubosDaTransicao.DoTipo);
            var notasDoPlano = avisos.Concat(rodada.AvisosDosAndares(montadas)).ToList();
            bool comEstudo = emEtapas && linhas.Any(ClassificacaoDeShaft.Principal);
            if (comEstudo)
            {
                foreach (var opcao in montadas) opcao.PlanoInicial = true;
                MontagemDasTransicoes.AvisarPassagens(montadas, notasDoPlano);
                tipo.Comparar = (avanco, token) => new RefinamentoDeShafts(tipo, avisos, diretas,
                    pedido.Alturas.PeDireitoMm, curvaMm, rodada, calculadas, revisao, avanco, token);
            }
            tipo.Plano = new PlanoDeTransicoes(linhas, montadas, notasDoPlano, diretas, rodada.Causas, emEtapas);
            if (comEstudo) Classificar(tipo, new ClassesConferidas(tipo.Conferido, rodada, pedido.Alturas.PeDireitoMm));
            progresso?.Report(1);
            return tipo;
        }

        // Nenhum traçado do plano inicial foi montado ainda.
        private static void Classificar(ResultadoDaAnalise tipo, ClassesConferidas classes)
        {
            foreach (var opcao in tipo.Plano.Escolhidas) classes.Conferir(opcao, MontagemDoDesvio.Pendente);
            foreach (var linha in tipo.Locais.Where(l => ClassificacaoDeShaft.Principal(l) && tipo.Plano.Para(l) == null))
                classes.Conferir(linha, tipo.Plano.CausaDe(linha));
            tipo.Classes = classes;
            tipo.Quadro = classes.Quadro(tipo.Locais, tipo.Plano);
        }

        /// <summary>Mantém as origens fornecidas. Para comparar também os cantos do tipo, use Executar com o pedido dos aparelhos.</summary>
        public static PlanoDeTransicoes Planejar(IReadOnlyList<LocalAnalisado> linhas,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? peDireitoMm, double? declividade,
            double curvaMm, IProgress<double> progresso, CancellationToken cancelar)
        {
            var rodada = new RodadaDeTransicoes(Array.Empty<DesviosCalculados>());
            var prontas = new ReservasProntas(linhas, linhas.SelectMany(l => l.Lugar?.Aparelhos ?? Array.Empty<Aparelho>()).Distinct().ToArray(),
                linhas.FirstOrDefault(l => l.Descida != null)?.Descida.Caminho, existentes, peDireitoMm, declividade, curvaMm, rodada, cancelar);
            var avisos = prontas.Avisos;
            var retas = PlanejamentoDeShafts.DescidasRetas(linhas);
            var opcoes = Gerar(prontas.Faltam, retas, existentes, peDireitoMm, declividade, curvaMm, new Faixa(progresso, 0, FimDaRevisao),
                cancelar, avisos, rodada);
            opcoes.AddRange(prontas.Opcoes);
            var plano = new BuscaDasPendentes(linhas.ToList(), opcoes, prontas, (origens, ocupadas, avanco) => Gerar(origens, retas, existentes,
                peDireitoMm, declividade, curvaMm, avanco, cancelar, new List<string>(), rodada, ocupadas: ocupadas),
                new Faixa(progresso, FimDaRevisao, 1), cancelar).Completar(PlanejamentoDeShafts.Escolher(linhas, opcoes, cancelar));
            plano = prontas.Concluir(plano, linhas.ToList(), cancelar);
            CausaSemProposta.Ocupadas(rodada.Causas, linhas, plano, opcoes.Concat(VoltasSemAsOutras(linhas, plano, existentes, peDireitoMm,
                declividade, curvaMm, rodada, cancelar)).ToList());
            var montadas = MontagemDasTransicoes.Refinar(plano.Escolhidas, linhas.ToList(), peDireitoMm,
                curvaMm, rodada, avisos, cancelar, fixarPartida: true, opcoes: opcoes);
            avisos.AddRange(rodada.AvisosDosAndares(montadas));
            progresso?.Report(1);
            return new PlanoDeTransicoes(linhas, montadas, avisos, causas: rodada.Causas);
        }

        /// <param name="individuais">Lugares novos no tipo: uma conta por lugar e por andar, sem formar pares.</param>
        /// <param name="ocupadas">O que o plano já escolheu, na busca de quem ficou sem proposta. Os avisos e as causas do andar já saíram
        /// na primeira.</param>
        internal static List<OpcaoDeTransicao> Gerar(IReadOnlyList<LocalAnalisado> linhas, IReadOnlyList<LocalAnalisado> retas,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? peDireitoMm, double? declividade,
            double curvaMm, IProgress<double> progresso, CancellationToken cancelar, List<string> avisos, RodadaDeTransicoes rodada,
            bool individuais = false, IReadOnlyList<OpcaoDeTransicao> ocupadas = null)
        {
            cancelar.ThrowIfCancellationRequested();
            var origens = linhas.Where(TubosDaTransicao.DoTipo).ToList();
            var opcoes = new List<OpcaoDeTransicao>();
            int andares = origens.Select(o => o.Descida.Vencidos).DefaultIfEmpty().Max();
            if (andares > 0 && (existentes.Count != origens[0].Descida.Caminho.Pavimentos.Count ||
                origens.Any(o => o.Descida.Caminho != origens[0].Descida.Caminho)))
                throw new ArgumentException("Confira os níveis e os shafts existentes da mesma leitura.");
            var alturas = new AlturasInformadas(peDireitoMm, null, false, false);
            if (peDireitoMm.HasValue && andares > 0)
                avisos.Add($"Onde faltou forro na leitura foi usado o pé-direito de {Numero(peDireitoMm.Value / 1000, "0.00")} m.");
            bool TinhaLugar(LocalAnalisado o, int i) => ocupadas == null || rodada.ComLugar.Contains((o, i));
            bool Procurar(LocalAnalisado o, int i) => o.Descida.Vencidos > i &&
                (individuais || TinhaLugar(o, i) || rodada.Cruzados.ContainsKey((o, i)));
            int passos = origens.Sum(o => Enumerable.Range(0, andares).Count(i => Procurar(o, i))), feitos = 0;
            for (int i = andares - 1; i >= 0; i--)
            {
                cancelar.ThrowIfCancellationRequested();
                var neste = origens.Where(o => Procurar(o, i)).ToList();
                if (neste.Count == 0) continue;
                var restante = Restante(origens[0].Descida.Caminho, i).ComExistentes(existentes[i]);
                var grades = rodada.NoNivel(i, restante, alturas, curvaMm);
                var emVolta = ocupadas == null ? null : grades.EmVolta(BuscaDasPendentes.TubosNoAndar(i, ocupadas, retas));
                var primeiras = Lote(i, neste.Select(o => new[] { o }).ToList(), Calcular,
                    () => progresso?.Report(0.95 * ++feitos / passos), cancelar, ocupadas == null ? rodada : null, opcoes, avisos);
                if (individuais) continue;
                // Só recalcula pares onde as primeiras reservas ou rotas disputam espaço na parada.
                var paradas = neste.Where(o => o.Descida.Vencidos == i + 1 && TinhaLugar(o, i)).ToList();
                var pares = new List<LocalAnalisado[]>();
                for (int n = 0; n < paradas.Count; n++)
                foreach (var outra in TubosDaTransicao.Parceiras(paradas[n], paradas.Skip(n + 1).ToList()))
                    if (!primeiras.TryGetValue(paradas[n], out var um) || !primeiras.TryGetValue(outra, out var dois) ||
                        um.IncompativelCom(dois))
                        pares.Add(new[] { paradas[n], outra });
                Lote(i, pares, Calcular, null, cancelar, ocupadas == null ? rodada : null, opcoes, avisos);

                ResultadoDoGrupo Calcular(LocalAnalisado[] grupo)
                {
                    cancelar.ThrowIfCancellationRequested();
                    var analise = Pedido(grupo, i, restante, alturas, declividade, curvaMm, existentes[i]);
                    ResultadoDoGrupo Com(GradesDaTransicao estas, IReadOnlyList<LocalAnalisado> cruzados) =>
                        DoGrupo(grupo, i, analise, estas, existentes, retas, rodada, ocupadas, cruzados, cancelar);
                    if (individuais || emVolta == null) return Com(emVolta ?? grades, null);
                    return DaPendente(grupo, i, grades, emVolta, rodada, Com);
                }
            }
            return opcoes;
        }

        /// <summary>Em volta dos tubos das outras e, sem passagem com a folga, pelo caminho que não bate em nenhum deles. Só quando nada
        /// disso serve, um tubo da origem dá a volta no outro, também primeiro com a folga.</summary>
        private static ResultadoDoGrupo DaPendente(LocalAnalisado[] grupo, int i, GradesDaTransicao grades, GradesDaTransicao emVolta,
            RodadaDeTransicoes rodada, Func<GradesDaTransicao, IReadOnlyList<LocalAnalisado>, ResultadoDoGrupo> com)
        {
            var cruzados = grupo.Length == 1 && rodada.Cruzados.TryGetValue((grupo[0], i), out var calculo) ? calculo.Cruzados : null;
            if (cruzados == null)
            {
                var comFolga = com(emVolta, null);
                if (comFolga.Opcoes.Count > 0) return comFolga;
                var semFolga = com(grades, null);
                if (semFolga.Opcoes.Count > 0 || grupo.Length > 1 || comFolga.Calculo?.Cruzados == null) return semFolga;
                cruzados = comFolga.Calculo.Cruzados;
            }
            var volta = com(emVolta, cruzados);
            return volta.Opcoes.Count > 0 ? volta : com(grades, cruzados);
        }

        /// <summary>De quem ficou sem proposta porque os tubos se cruzam, a volta que caberia se as outras origens não estivessem no andar.
        /// Com ela, o que falta é o lugar ou o caminho que as outras ocupam.</summary>
        private static List<OpcaoDeTransicao> VoltasSemAsOutras(IEnumerable<LocalAnalisado> linhas, PlanoDeTransicoes plano,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? peDireitoMm, double? declividade, double curvaMm,
            RodadaDeTransicoes rodada, CancellationToken cancelar)
        {
            var alturas = new AlturasInformadas(peDireitoMm, null, false, false);
            var faltam = linhas.Where(l => TubosDaTransicao.DoTipo(l) && plano.Para(l) == null).ToList();
            var voltas = new List<OpcaoDeTransicao>();
            foreach (var noAndar in rodada.Cruzados.Where(c => faltam.Contains(c.Key.Origem)).GroupBy(c => c.Key.Indice).ToList())
            {
                int i = noAndar.Key;
                var cruzados = noAndar.ToList();
                var restante = Restante(faltam[0].Descida.Caminho, i).ComExistentes(existentes[i]);
                var grades = rodada.NoNivel(i, restante, alturas, curvaMm);
                var aprovados = AprovadosAbaixo(existentes, i);
                var achadas = new OpcaoDeTransicao[cruzados.Count];
                CalculoEmParalelo.Para(achadas.Length, cancelar, n =>
                {
                    var grupo = new[] { cruzados[n].Key.Origem };
                    var analise = Pedido(grupo, i, restante, alturas, declividade, curvaMm, existentes[i]);
                    var vagos = cruzados[n].Value.Cruzados.Where(l => !aprovados.Any(s => l.Local.Sobrepoe(s.Retangulo))).ToList();
                    var volta = cruzados[n].Value.VoltaGuardada(vagos, () => VoltaNoOutroTubo.Tracar(vagos, analise, grades, _ => true, cancelar));
                    if (volta != null) achadas[n] = new OpcaoDeTransicao(grupo, i, volta, analise.Prumadas, curvaMm);
                });
                voltas.AddRange(achadas.Where(a => a != null));
            }
            foreach (var volta in voltas) rodada.Causas.Remove((volta.Origens[0], volta.Indice));
            return voltas;
        }

        // Podem ter mudado desde a última análise, e o cálculo guardado não sabe deles.
        private static IReadOnlyList<ShaftExistente> AprovadosAbaixo(IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, int i) =>
            existentes.Skip(i + 1).SelectMany(e => e).Where(s => s.Situacao == SituacaoDoShaft.Aprovado).ToList();

        internal static CaminhoDaDescida Restante(CaminhoDaDescida caminho, int i) =>
            new CaminhoDaDescida(caminho.Pavimentos[i], caminho.Pavimentos.Skip(i + 1).ToList(), caminho.Saida, caminho.AreasSemTubo);

        /// <summary>A análise do desvio das origens no pavimento de índice i.</summary>
        /// <param name="noLugar">O tamanho do shaft que já está no modelo. Sem um, vale o que os tubos pedem.</param>
        internal static PedidoDeAnalise Pedido(IEnumerable<LocalAnalisado> grupo, int i, CaminhoDaDescida restante, AlturasInformadas alturas,
            double? declividade, double curvaMm, IReadOnlyList<ShaftExistente> existentes, DimensoesDoShaft noLugar = null)
        {
            var aqui = restante.Analisado;
            var entradas = grupo.SelectMany(o => TubosDaTransicao.NoAndar(o.Descida, i))
                .Select((t, pos) => new PrumadaDeEntrada($"{TextoDeShafts.DaRede(t.Rede)}, ponto {pos + 1}",
                    t.Rede, t.Centro, t.DnMm, t.ExternoMm, declividade)).ToList();
            return new PedidoDeAnalise(aqui.Pavimento, null, alturas, null, entradas,
                noLugar ?? DimensoesDoShaft.Sugerir(entradas), curvaMm, aqui.AreasSemShaft.Concat(aqui.Vagas).ToList(),
                restante.AreasSemTubo, Array.Empty<RegiaoEmPlanta>(), existentes, Array.Empty<Ponto>(),
                Array.Empty<string>(), descida: restante);
        }

        private sealed class ResultadoDoGrupo
        {
            internal DesviosCalculados Calculo;
            internal string Causa;
            internal readonly List<string> Avisos = new();
            internal readonly List<OpcaoDeTransicao> Opcoes = new();
        }

        /// <param name="cruzados">Nas que sobraram, só falta um tubo dar a volta no outro.</param>
        private static ResultadoDoGrupo DoGrupo(LocalAnalisado[] grupo, int i, PedidoDeAnalise analise,
            GradesDaTransicao grades, IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes,
            IReadOnlyList<LocalAnalisado> retas, RodadaDeTransicoes rodada, IReadOnlyList<OpcaoDeTransicao> ocupadas,
            IReadOnlyList<LocalAnalisado> cruzados, CancellationToken cancelar)
        {
            var retorno = new ResultadoDoGrupo();
            var eixos = grupo.Length == 1 ? Array.Empty<Ponto>() : TransicaoCompartilhada.Eixos(grupo);
            var nome = analise.Descida.Analisado.Nome;
            var aprovados = AprovadosAbaixo(existentes, i);
            OpcaoDeTransicao Opcao(LocalAnalisado local) =>
                new OpcaoDeTransicao(grupo, i, local, analise.Prumadas, analise.DescidaDaCurvaMm);
            bool Livre(LocalAnalisado local)
            {
                if (aprovados.Any(s => local.Local.Sobrepoe(s.Retangulo))) return false;
                var opcao = Opcao(local);
                return !retas.Any(opcao.AtingeVertical) && !ocupadas.Any(opcao.IncompativelCom);
            }
            if (cruzados != null)
            {
                var vagos = cruzados.Where(l => !aprovados.Select(s => s.Retangulo).Concat(retas.Select(r => r.Local.Retangulo))
                    .Concat(ocupadas.Select(o => o.Local.Local.Retangulo)).Any(l.Local.Sobrepoe));
                if (VoltaNoOutroTubo.Tracar(vagos, analise, grades, Livre, cancelar) is LocalAnalisado local) retorno.Opcoes.Add(Opcao(local));
                return retorno;
            }
            try
            {
                retorno.Calculo = ocupadas == null ? new DesviosCalculados(analise, eixos, grades, rodada.Anteriores, cancelar)
                    : new DesviosCalculados(analise, eixos, grades, rodada.Concluidos, cancelar, Livre);
            }
            catch (InvalidOperationException recusa)
            {
                retorno.Causa = recusa.Message;
                if (AnaliseDeShafts.RecusaDoAndar(recusa.Message, analise.Analisado, grades.Alturas))
                    retorno.Avisos.Add($"{nome} · {recusa.Message}");
                return retorno;
            }
            retorno.Avisos.AddRange(retorno.Calculo.Pendencias.Select(p => $"{nome} · {p}"));
            var livres = retorno.Calculo.Locais.Where(l => l.Viavel && l.Descida?.ChegaAoFim == true &&
                    l.Descida.DeFora.Count == 0 && l.Verificacao.JaInserido == null &&
                    !aprovados.Any(s => l.Local.Sobrepoe(s.Retangulo)))
                .Select(Opcao).ToList();
            retorno.Opcoes.AddRange(livres.Where(o => !retas.Any(o.AtingeVertical)));
            if (retorno.Opcoes.Count > 0) return retorno;
            // O código pode estar repetido ou vazio: a dona é a reserva que está no lugar.
            var dona = retorno.Calculo.Inserido == null ? null
                : rodada.Prontas.FirstOrDefault(o => o.Indice == i && o.Local.Local.Coincide(retorno.Calculo.Inserido.Retangulo));
            retorno.Causa = dona != null ? CausaSemProposta.DoChoque(dona, true, nome)
                : retorno.Calculo.Causa ?? CausaSemProposta.DosVizinhos(retorno.Calculo.Locais, aprovados, livres, retas);
            return retorno;
        }

        /// <param name="rodada">Guarda o cálculo e a causa de cada origem. Nula na busca das pendentes.</param>
        private static Dictionary<LocalAnalisado, OpcaoDeTransicao> Lote(int i, List<LocalAnalisado[]> grupos,
            Func<LocalAnalisado[], ResultadoDoGrupo> calcular, Action avancar, CancellationToken cancelar,
            RodadaDeTransicoes rodada, List<OpcaoDeTransicao> opcoes, List<string> avisos)
        {
            var resultados = new ResultadoDoGrupo[grupos.Count];
            CalculoEmParalelo.Para(grupos.Count, cancelar, n =>
            {
                resultados[n] = calcular(grupos[n]);
                if (avancar != null) lock (resultados) avancar();
            });
            // A ordem dos empates, avisos e pares deve ser a da planta, mesmo se uma origem terminar antes das outras.
            var primeiras = new Dictionary<LocalAnalisado, OpcaoDeTransicao>();
            for (int n = 0; n < resultados.Length; n++)
            {
                var r = resultados[n];
                if (r.Calculo != null) rodada?.Guardar(r.Calculo);
                if (grupos[n].Length == 1 && r.Opcoes.Count > 0) primeiras.Add(grupos[n][0], r.Opcoes[0]);
                if (grupos[n].Length == 1 && r.Calculo?.Locais.Count > 0) rodada?.ComLugar.Add((grupos[n][0], i));
                if (grupos[n].Length == 1 && r.Calculo?.Cruzados != null && rodada != null)
                    rodada.Cruzados[(grupos[n][0], i)] = r.Calculo;
                if (grupos[n].Length == 1 && r.Causa != null && rodada != null)
                    rodada.Causas[(grupos[n][0], i)] = (grupos[n][0].Descida.Caminho.Pavimentos[i].Nome, r.Causa);
                opcoes.AddRange(r.Opcoes);
                avisos.AddRange(r.Avisos);
            }
            return primeiras;
        }
    }
}
