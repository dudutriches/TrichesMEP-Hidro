using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    internal sealed partial class ReservaNaLaje
    {
        private const double AlcanceDoRamalMm = 3000;
        // Cada lugar refaz as rotas dos andares por onde a prumada passa. Entram os dois primeiros de cada origem e, depois deles, só até
        // somar 24 contas ou metade das do plano: a espera fica abaixo de um terço da dele, que ainda monta as grades e compara os pares.
        private const int LugaresGarantidos = 2, ContasGarantidas = 24, ParteDoPlano = 2;
        private readonly double? _declividade;
        private readonly double _curva;
        private readonly IReadOnlyList<Aparelho> _aparelhos;
        private readonly Dictionary<Aparelho, (string Aviso, bool Contar)> _semLugar;

        internal static bool Bloqueada(LocalAnalisado l) => ClassificacaoDeShaft.Principal(l) &&
            l.Verificacao.JaInserido == null && l.Lugar.Aparelhos.Count > 0 && l.Descida?.Situacao == SituacaoDaDescida.NaoDesce;

        /// <summary>A que não passa da primeira laje e a que o plano deixou sem desvio.</summary>
        internal static bool SemSaida(LocalAnalisado l, PlanoDeTransicoes plano) => Bloqueada(l) ||
            TubosDaTransicao.DoTipo(l) && l.Verificacao.JaInserido == null && plano.Para(l) == null;

        internal (IReadOnlyList<string>, string) Atualizar(ResultadoDaAnalise original, List<AlteracaoDeShafts> recuperadas)
        {
            if (recuperadas.Count == 0) return (original.Avisos, original.Resumo);
            var atendidos = recuperadas.SelectMany(a => a.SemSaida.Lugar.Aparelhos).ToList();
            var retirar = _semLugar.Where(p => atendidos.Contains(p.Key)).Select(p => p.Value.Aviso);
            int faltam = _semLugar.Count(p => p.Value.Contar && !atendidos.Contains(p.Key));
            return (original.Avisos.Except(retirar).ToList(), AnalisePorAparelho.Resumo(_aparelhos, faltam));
        }

        // A mesma proposta precisa caber com qualquer seleção das etapas anteriores, inclusive a vazia.
        internal List<AlteracaoDeShafts> Buscar(ResultadoDaAnalise original, List<OpcaoDeTransicao> desvios, RodadaDeTransicoes doPlano,
            List<string> notas, IProgress<double> progresso, CancellationToken cancelar)
        {
            var semSaida = original.Locais.Where(l => SemSaida(l, original.Plano)).ToList();
            var ocupadas = original.Locais.Concat(desvios.SelectMany(o => o.Origens)).Distinct().ToList();
            var novas = new List<AlteracaoDeShafts>();
            var candidatas = new List<LocalAnalisado>[semSaida.Count];
            int feitas = 0;
            CalculoEmParalelo.Para(semSaida.Count, cancelar, i =>
            {
                var antes = semSaida[i];
                candidatas[i] = Reservas(antes.Lugar.Aparelhos, antes, ocupadas, cancelar);
                lock (candidatas) progresso?.Report(0.2 * ++feitas / semSaida.Count);
            });

            IEnumerable<LocalAnalisado> DestaBusca() => novas.SelectMany(a => a.Substitutas);
            // Sobrepoe recua quem pergunta: a mesma ordem da busca de lugares, ou um toque de quina os faria divergir para sempre.
            bool Livre(LocalAnalisado l) => !DestaBusca().Any(n => l.Local.Sobrepoe(n.Local.Retangulo));
            bool Reta(LocalAnalisado l) => l.Descida.ChegaAoFim && Livre(l) && !desvios.Any(o => o.AtingeVertical(l));
            bool RetaLivre(LocalAnalisado l) => !EncostaEmPeca(l.Descida) && Reta(l);
            void Aceitar(AlteracaoDeShafts proposta)
            {
                novas.Add(proposta);
                ocupadas.AddRange(proposta.Substitutas);
                if (proposta.Desvio != null) desvios.Add(proposta.Desvio);
            }

            // Quem perdeu um lugar para outra proposta desta busca procura de novo, agora ao lado da reserva dela.
            bool Perdeu(int i) => candidatas[i].Any(l => !Livre(l));
            void Atualizar(int i)
            {
                if (Perdeu(i)) candidatas[i] = Reservas(semSaida[i].Lugar.Aparelhos, semSaida[i], ocupadas, cancelar, DestaBusca());
            }

            var pendentes = new List<int>();
            for (int i = 0; i < semSaida.Count; i++)
            {
                cancelar.ThrowIfCancellationRequested();
                var antes = semSaida[i];
                Atualizar(i);
                var direta = candidatas[i].FirstOrDefault(RetaLivre);
                var proposta = direta != null ? new AlteracaoDeShafts(antes, new[] { direta }, null) :
                    Separar(antes, ocupadas, RetaLivre, cancelar);
                if (proposta != null) Aceitar(proposta);
                else pendentes.Add(i);
            }

            // Ninguém sabe quantas voltas virão: a primeira vai até 90% da barra, e cada uma das outras anda metade do que falta.
            double feito = 0.2, ate = 0.9;
            for (var daVez = pendentes.ToList(); daVez.Count > 0; daVez = pendentes.Where(Perdeu).ToList())
            {
                int aceitas = novas.Count;
                daVez.ForEach(Atualizar);
                var lote = LugaresParaDesviar(daVez, i => candidatas[i].Where(l => TubosDaTransicao.DoTipo(l)).ToList(),
                    Math.Max(ContasGarantidas, doPlano.Concluidos.Count / ParteDoPlano));
                if (lote.Count == 0) break;

                var rodada = doPlano.OutraNosMesmosAndares();
                var retas = PlanejamentoDeShafts.DescidasRetas(ocupadas);
                var ressalvas = new List<string>();
                var opcoes = AnaliseDasTransicoes.Gerar(lote.Select(p => p.Origem).ToList(), retas, _existentes,
                    _pedido.Alturas.PeDireitoMm, _declividade, _curva, new Faixa(progresso, feito, ate), cancelar, ressalvas, rodada,
                    individuais: true, ocupadas: desvios).ToLookup(o => o.Origens[0]);
                (feito, ate) = (ate, (1 + ate) / 2);
                notas.AddRange(ressalvas.Except(notas).ToArray());
                foreach (var (i, origem) in lote)
                {
                    cancelar.ThrowIfCancellationRequested();
                    if (!pendentes.Contains(i) || !Livre(origem)) continue;
                    var desvio = Desviar(opcoes[origem], retas, desvios, rodada, cancelar);
                    if (desvio == null) continue;
                    Aceitar(new AlteracaoDeShafts(semSaida[i], desvio.Origens, desvio,
                        ressalvas.Concat(rodada.AvisosDosAndares(new[] { desvio })).ToList()));
                    pendentes.Remove(i);
                }
                // Só uma proposta nova tira o lugar de alguém. Sem ela, outra volta repetiria esta, e a busca não pode ficar presa.
                if (novas.Count == aceitas) break;
            }

            // Só depois de tudo falhar: a descida reta que pede uma conferência a mais com a arquitetura.
            foreach (int i in pendentes.ToArray())
            {
                Atualizar(i);
                if (candidatas[i].FirstOrDefault(Reta) is LocalAnalisado reta)
                {
                    Aceitar(new AlteracaoDeShafts(semSaida[i], new[] { reta }, null));
                    pendentes.Remove(i);
                }
            }
            notas.Insert(0, $"Sem saída · {semSaida.Count}. Com alternativa até a saída · {novas.Count}.");
            foreach (int i in pendentes)
            {
                var antes = semSaida[i];
                string motivo = candidatas[i].Count > 0 ? "Nenhuma das rotas testadas chegou à saída sem conflito com o plano." :
                    antes.Lugar.Aparelhos.Count == 1 ? "Sem outra reserva livre ao alcance com espaço para as bolsas." :
                    "Nenhuma reserva livre atende os aparelhos juntos, e não há uma descida reta separada para cada um. Confira os outros cantos da lista.";
                notas.Add($"{antes.Lugar.Nome} · {TextoDaDescida.Observacao(antes.Descida)} {motivo}");
            }
            progresso?.Report(1);
            return novas;
        }

        /// <summary>Um lugar de cada origem por vez, do melhor ao pior: antes os de outra face, depois os que ficam longe deles na mesma.
        /// </summary>
        /// <param name="contas">Quantas contas de andar cabem. Os lugares garantidos entram mesmo que passem disso.</param>
        private static List<(int Indice, LocalAnalisado Origem)> LugaresParaDesviar(List<int> pendentes,
            Func<int, List<LocalAnalisado>> livres, int contas)
        {
            var lote = new List<(int Indice, LocalAnalisado Origem)>();
            var faltam = pendentes.ToDictionary(i => i, livres);
            for (int vez = 0; faltam.Values.Any(l => l.Count > 0); vez++)
            foreach (int i in pendentes.Where(i => faltam[i].Count > 0))
            {
                if (vez >= LugaresGarantidos && contas <= 0) return lote;
                int NaFace(LocalAnalisado l) => lote.Count(t => t.Indice == i &&
                    t.Origem.Local.Apoio == l.Local.Apoio && t.Origem.Local.Face == l.Local.Face);
                var proxima = faltam[i].OrderBy(NaFace).First();
                faltam[i].RemoveAll(l => l == proxima || l.Local.Apoio == proxima.Local.Apoio && l.Local.Face == proxima.Local.Face &&
                    l.Local.Sobrepoe(proxima.Local.Retangulo));
                contas -= proxima.Descida.Vencidos;
                lote.Add((i, proxima));
            }
            return lote;
        }

        // Uma divisão só é oferecida em conjunto: uma descida reta para cada aparelho do grupo, com as redes completas.
        private AlteracaoDeShafts Separar(LocalAnalisado antes, List<LocalAnalisado> ocupadas,
            Func<LocalAnalisado, bool> reta, CancellationToken cancelar)
        {
            var grupo = antes.Lugar.Aparelhos;
            if (grupo.Count < 2) return null;
            var retas = new List<List<LocalAnalisado>>();
            foreach (var aparelho in grupo)
            {
                retas.Add(Reservas(new[] { aparelho }, antes, ocupadas, cancelar).Where(reta).ToList());
                if (retas.Last().Count == 0) return null;
            }
            var escolhidas = new List<LocalAnalisado>();
            return Completar() ? new AlteracaoDeShafts(antes, escolhidas, null) : null;

            bool Completar()
            {
                if (escolhidas.Count == grupo.Count) return true;
                foreach (var linha in retas[escolhidas.Count])
                {
                    cancelar.ThrowIfCancellationRequested();
                    if (escolhidas.Any(e => e.Local.Sobrepoe(linha.Local.Retangulo))) continue;
                    escolhidas.Add(linha);
                    if (Completar()) return true;
                    escolhidas.RemoveAt(escolhidas.Count - 1);
                }
                return false;
            }
        }

        private OpcaoDeTransicao Desviar(IEnumerable<OpcaoDeTransicao> opcoes, List<LocalAnalisado> retas,
            List<OpcaoDeTransicao> desvios, RodadaDeTransicoes rodada, CancellationToken cancelar)
        {
            var informadas = new AlturasInformadas(_pedido.Alturas.PeDireitoMm, null, false, false);
            bool Compativel(OpcaoDeTransicao o) => !o.Simulacao.ComConflito && !o.Simulacao.TemInterferenciaInterna &&
                !retas.Any(o.AtingeVertical) && !desvios.Any(o.EncostaEmOuPassaPeloPluvial) &&
                BolsasLivres(o.Origens[0].Descida, o.Indice + 1) && BolsasLivres(o.Local.Descida, o.Local.Descida.Vencidos);
            OpcaoDeTransicao melhor = null;
            CompatibilidadeDaTransicao referencia = null;
            AlturasDoPavimento nivel = null;
            int restantes = 2;
            var contornos = new List<Func<OpcaoDeTransicao>>();
            foreach (var opcao in opcoes.OrderBy(o => o.RebaixoMm).ThenByDescending(Compativel)
                .ThenBy(o => o.Alertas).ThenBy(o => o.Antecipada).ThenBy(o => o.PercursoMm).Take(8))
            {
                cancelar.ThrowIfCancellationRequested();
                var alturas = rodada.NoNivel(opcao.Indice, opcao.Local.Descida.Caminho, informadas, _curva).Alturas;
                var nova = MontagemDasTransicoes.Tentar(opcao, alturas, _curva, cancelar, Compativel,
                    fixarPartida: false, adiarContornos: contornos);
                if (nova != null && (melhor == null || nova.RebaixoMm <= melhor.RebaixoMm))
                {
                    var proposta = new CompatibilidadeDaTransicao(nova);
                    if (melhor == null || proposta.Melhora(referencia))
                        (melhor, referencia, nivel) = (nova, proposta, alturas);
                }
                if (melhor != null && (--restantes == 0 || referencia.CurvasEmParede == 0)) break;
            }
            if (melhor == null)
            {
                melhor = contornos.Select(tentar => tentar()).FirstOrDefault(o => o != null);
                if (melhor == null) return null;
                referencia = new CompatibilidadeDaTransicao(melhor);
                nivel = rodada.NoNivel(melhor.Indice, melhor.Local.Descida.Caminho, informadas, _curva).Alturas;
            }
            if (referencia.CurvasEmParede == 0) return melhor;
            // Reaproveite a rota vencedora e mantenha a partida já liberada na primeira laje.
            return MontagemDasTransicoes.Tentar(melhor, nivel, _curva, cancelar,
                n => MelhoraMontagem(melhor, n, referencia, liberarCurva: true) && Compativel(n),
                fixarPartida: true, compatibilizar: true) ?? melhor;
        }

        private static bool BolsasLivres(DescidaReta descida, int pisos)
        {
            // A conferência da descida usa o diâmetro externo do tubo. A bolsa pode ser mais larga.
            for (int i = 0; i < pisos; i++)
            foreach (var tubo in TubosDaTransicao.NoAndar(descida, i - 1))
            {
                double raio = PosicoesNaLaje.RaioDaBolsaMm(tubo);
                foreach (var (obstaculo, regiao) in descida.Caminho.Barreiras[i].PertoDe(tubo.Centro, raio))
                    if (obstaculo.Motivo is MotivoDaDescida.Estrutura or MotivoDaDescida.VigaNoSolo &&
                        regiao.Cobre(tubo.Centro, raio - Medida.Epsilon)) return false;
            }
            return true;
        }

        private List<LocalAnalisado> Reservas(IReadOnlyList<Aparelho> grupo, LocalAnalisado antes,
            List<LocalAnalisado> ocupadas, CancellationToken cancelar, IEnumerable<LocalAnalisado> vizinhas = null)
        {
            var andar = _pedido.Caminho.Analisado;
            var piso = andar.Pavimento;
            var aceitas = new List<LocalAnalisado>();
            if (!piso.EstruturaLida) return aceitas;
            var apoios = CantosDoTipo.Apoios(piso);
            var barreiras = MalhaDePlanta.BarreirasDe(piso).ToList();
            var pontos = grupo.SelectMany(a => a.Pontos).ToArray();
            foreach (var local in Posicoes(antes, grupo, pontos, vizinhas))
            {
                var linha = Conferir(local, false);
                if (linha == null) continue;
                if (BolsasLivres(linha.Descida, linha.Descida.Vencidos))
                {
                    aceitas.Add(linha);
                    continue;
                }
                foreach (var ajuste in AfastarDaEstrutura(local, piso))
                {
                    var movida = Conferir(ajuste, true);
                    if (movida != null && BolsasLivres(movida.Descida, movida.Descida.Vencidos)) aceitas.Add(movida);
                }
            }

            LocalAnalisado Conferir(LocalDeShaft local, bool deslocada)
            {
                cancelar.ThrowIfCancellationRequested();
                if (!Bloqueada(antes) && local.Coincide(antes.Local.Retangulo)) return null; // daqui o plano não achou desvio
                int ambiente = _ambientes.De(local.Centro);
                if (ambiente == AmbientesDoPavimento.Nenhum || ambiente == AmbientesDoPavimento.Fora) return null;
                bool vizinho = grupo.Any(a => a.Ambiente != ambiente);
                if (!vizinho || AlemDoBox(grupo, local.Centro, ambiente))
                {
                    if (!grupo.All(a => CantosDoTipo.AoAlcance(local, a.Pontos, apoios))) return null;
                }
                else if (!OutraFace(grupo, local, ambiente, barreiras)) return null;
                var contato = local.Recuado(GeradorDeCandidatos.RecuoDeContatoMm, GeradorDeCandidatos.RecuoDeContatoMm);
                if (andar.Pecas.Any(p => (p.EhAparelho || p.Tipo is TipoDePeca.Bancada or TipoDePeca.Box) &&
                    p.Corpo.Sobrepoe(contato))) return null;
                var verificacao = _gerador.VerificarNoTipo(local, sugerirTamanho: false);
                if (verificacao.Motivo != MotivoDeDescarte.Nenhum) return null;
                var fatos = verificacao.Fatos.ToList();
                void Avisar(string texto) => fatos.Add(new FatoDoShaft(MotivoDoFato.ReservaDeslocada, texto));
                if (deslocada) Avisar("Reserva deslocada para liberar as bolsas. Confira o acabamento na ponta da parede.");
                if (vizinho) Avisar("Reserva além da divisória. Confira o ambiente vizinho e a travessia do ramal.");
                var opcao = new OpcaoDoTipo(_pedido, grupo[0], local, local.Centro, null, fatos);
                if (opcao.ComLouca) return null;
                // A proposta aceita deve ficar visível mesmo quando a original estava recolhida junto ao banheiro.
                var linha = opcao.Linha(_pedido, grupo, null);
                var candidata = ConferirBolsas(linha, antes, cancelar);
                return candidata != null && RevisaoDoTipo.Livre(candidata, antes, ocupadas, _pedido, _existentes) ? candidata : null;
            }
            double Distancia(LocalAnalisado l)
            {
                var area = new RegiaoEmPlanta(l.Local.Retangulo);
                return grupo.Max((Aparelho a) => a.Pontos.Min(area.DistanciaMm));
            }
            return aceitas.OrderBy(l => EncostaEmPeca(l.Descida)).ThenBy(l => l.Descida.Avisos.Count + l.Avisos.Count)
                .ThenBy(l => PosicoesNaLaje.Interferencias(l.Descida.Tubos, piso, false))
                .ThenBy(l => l.Local.Enchimento == null && l.Local.Recuo == null)
                .ThenBy(l => l.Local.AvancoMm).ThenBy(Distancia)
                .ThenBy(l => Medida.Horizontal(antes.Local.Centro, l.Local.Centro)).ToList();
        }

        // Se só a bolsa não cabe, desloque uma folga ao longo da parede, pela face do acabamento.
        private static IEnumerable<LocalDeShaft> AfastarDaEstrutura(LocalDeShaft local, PavimentoLido piso)
        {
            if (local.Enchimento != null || local.Recuo != null ||
                !piso.Apoios.Any(a => a.Referencia == local.Apoio && a.Categoria == CategoriaDoPrisma.ParedeLeve)) yield break;
            var frente = LocalDeShaft.Frente(local.Direcao);
            var acabamento = piso.Apoios.Where(p => GeradorDeCandidatos.EhParedeFina(p) &&
                p.Regiao.Sobrepoe(local.Retangulo)).SelectMany(p => p.Regiao.Contorno)
                .Select(p => Dot(Vetor(local.Centro, p), frente) + local.Dimensoes.ProfundidadeMm / 2)
                .DefaultIfEmpty(0).Max();
            double avanco = acabamento > 0 && acabamento <= GeradorDeCandidatos.ParedeFinaMm + Medida.Epsilon ? acabamento : 0;
            // Uma segunda folga pode colocar a curva inteira no vazio vizinho. Limite o avanço
            // além da extremidade da parede a metade da profundidade da reserva.
            double passo = GradeDeRotas.FolgaDeObstaculoMm;
            double limite = Math.Min(2 * passo, local.Dimensoes.ProfundidadeMm / 2);
            for (double deslocamento = passo; deslocamento <= limite + Medida.Epsilon; deslocamento += passo)
            foreach (int sentido in new[] { -1, 1 })
            {
                var centro = Somar(Somar(local.Centro, frente, avanco), local.Direcao, sentido * deslocamento);
                yield return new LocalDeShaft(centro, local.Direcao, local.Dimensoes, local.Apoio, local.Face, false);
            }
        }

        private IEnumerable<LocalDeShaft> Posicoes(LocalAnalisado antes, IReadOnlyList<Aparelho> grupo, Ponto[] pontos,
            IEnumerable<LocalAnalisado> vizinhas)
        {
            var tamanho = _pedido.Dimensoes(grupo[0].Tipo);
            var tubos = OpcaoDoTipo.Tubos(_pedido, grupo.Select(a => a.Tipo), false);
            double bolsas = tubos.Sum(t => 2 * PosicoesNaLaje.RaioDaBolsaMm(t.DnMm, t.ExternoMm)) +
                (tubos.Count - 1) * ArranjoDosTubos.FolgaMm;
            double largura = _pedido.LarguraMm ?? Math.Max(tamanho.LarguraMm, bolsas);
            double minimo = _pedido.LarguraMm ?? Math.Max(400, bolsas);
            var reservas = vizinhas?.Select(l => new RegiaoEmPlanta(l.Local.Retangulo)).ToList();
            foreach (var medida in new[] { largura, minimo }.Distinct())
            {
                var dimensoes = new DimensoesDoShaft(medida, tamanho.ProfundidadeMm);
                foreach (var local in _gerador.Gerar(dimensoes, pontos, AlcanceDoRamalMm, pontos, reservas))
                    yield return local;
            }
            if (antes.Descida.Obstaculo?.Motivo == MotivoDaDescida.Estrutura && antes.Local.Face >= 0 &&
                grupo.Count == antes.Lugar.Aparelhos.Count && antes.Local.Dimensoes.LarguraMm >= minimo)
                foreach (var local in _gerador.AlinhadosNaParada(antes.Local, antes.Descida, AlcanceDoRamalMm))
                    yield return local;
        }

        private bool OutraFace(IReadOnlyList<Aparelho> grupo, LocalDeShaft local, int ambiente, List<Prisma> barreiras)
        {
            if (!_aparelhos.Any(a => a.Ambiente == ambiente)) return false;
            bool Visivel(Aparelho a, Ponto ponto)
            {
                if (Medida.Horizontal(ponto, local.Centro) > AlcanceDoRamalMm) return false;
                var cruzadas = barreiras.Where(b => b.Regiao.Cobre(ponto, local.Centro, Medida.Epsilon)).ToList();
                if (a.Ambiente == ambiente) return cruzadas.Count == 0;
                if (cruzadas.Count == 0 || cruzadas.Any(b => b.Categoria != CategoriaDoPrisma.ParedeLeve)) return false;
                if (cruzadas.Count == 1 && cruzadas[0].Referencia == local.Apoio) return true;
                // Dois ambientes do mesmo grupo podem compartilhar a reserva. Uma divisória pode ter
                // mais de uma camada modelada, mas não pode haver espaço livre entre duas paredes.
                if (!grupo.Any(outro => outro.Ambiente == ambiente)) return false;
                var trechos = cruzadas.Select(b => b.Regiao.Cruzamentos(ponto, local.Centro).OrderBy(t => t).ToList())
                    .Where(t => t.Count == 2).OrderBy(t => t[0]).ToList();
                if (trechos.Count != cruzadas.Count) return false;
                double fim = trechos[0][1];
                foreach (var trecho in trechos.Skip(1))
                {
                    if ((trecho[0] - fim) * Medida.Horizontal(ponto, local.Centro) > Medida.Epsilon) return false;
                    fim = Math.Max(fim, trecho[1]);
                }
                return true;
            }
            return grupo.All(a => a.Pontos.Any(p => Visivel(a, p)));
        }

        // É aviso, como no tipo, e fica por último. Quem não tem outra saída decide com ele à vista.
        private static bool EncostaEmPeca(DescidaReta descida) => descida.Avisos.Any(a =>
            a.Motivo is MotivoDaDescida.VidroDeBox or MotivoDaDescida.Bancada or MotivoDaDescida.DentroDaParede);

        private LocalAnalisado ConferirBolsas(LocalAnalisado linha, LocalAnalisado antes, CancellationToken cancelar)
        {
            var d = linha.Descida;
            if (d.DeFora.Count > 0 || d.VentilacaoAte < antes.Descida.VentilacaoAte) return null;
            var local = linha.Local;
            var piso = d.Caminho.Analisado.Pavimento;
            var filas = PosicoesNaLaje.Opcoes(local, d.Tubos, piso, false).Prepend(d.Tubos);
            DescidaReta melhor = null;
            foreach (var fila in filas.Where(f => PassagemComercial.CabeNaFila(local, f))
                .OrderBy(f => PosicoesNaLaje.Interferencias(f, piso, false)))
            {
                cancelar.ThrowIfCancellationRequested();
                var nova = fila == d.Tubos ? d : DescidaReta.Conferir(local, fila, d.Caminho);
                if (nova.Vencidos == 0 || nova.Avisos.Any(a => a.Motivo == MotivoDaDescida.EstruturaNaoLida) ||
                    !OpcaoDoTipo.RespeitaAreas(local, nova, cancelar)) continue;
                if (melhor == null || Ordem(nova).CompareTo(Ordem(melhor)) > 0) melhor = nova;
                if (nova.ChegaAoFim && nova.Avisos.Count == 0) break;
            }
            return melhor == null ? null : linha.ComDescida(melhor);

            (bool, int, int) Ordem(DescidaReta r) => (!EncostaEmPeca(r), r.Vencidos, -r.Avisos.Count);
        }
    }
}
