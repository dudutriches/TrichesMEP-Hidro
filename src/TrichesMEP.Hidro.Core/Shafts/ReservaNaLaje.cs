using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // A montagem já tentou reorganizar os tubos dentro da reserva. Mudar o apoio é a última opção.
    internal sealed partial class ReservaNaLaje
    {
        private const double AlcanceMm = 2000;
        private readonly PedidoPorAparelho _pedido;
        private readonly GeradorDeCandidatos _gerador;
        private readonly AmbientesDoPavimento _ambientes;
        private readonly IReadOnlyList<IReadOnlyList<ShaftExistente>> _existentes;

        internal ReservaNaLaje(PedidoPorAparelho pedido, GeradorDeCandidatos gerador, AmbientesDoPavimento ambientes,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? declividade, double curva,
            Dictionary<Aparelho, (string Aviso, bool Contar)> semLugar, IReadOnlyList<Aparelho> aparelhos)
        {
            _declividade = declividade;
            _curva = curva;
            _semLugar = semLugar;
            _aparelhos = aparelhos;
            _pedido = pedido;
            _gerador = gerador;
            _ambientes = ambientes;
            _existentes = existentes;
        }

        internal void Rever(OpcaoDeTransicao[] plano, AlturasDoPavimento[] niveis, List<LocalAnalisado> linhas,
            List<LocalAnalisado> retas, double curva, List<string> avisos, CancellationToken cancelar,
            Action<int, int> vincular, IProgress<double> progresso)
        {
            for (int i = 0; i < plano.Length; i++)
            {
                cancelar.ThrowIfCancellationRequested();
                progresso?.Report(0.5 + 0.45 * i / plano.Length);
                if (niveis[i] == null) continue;
                var atual = plano[i];
                var alternativas = new Dictionary<(int, int), OpcaoDeTransicao>();
                bool Compativel(OpcaoDeTransicao nova)
                {
                    if (retas.Any(nova.AtingeVertical)) return false;
                    var conflitos = plano.Where(o => o != atual && Conflito(nova, o)).Take(2).ToArray();
                    if (conflitos.Length == 0) return true;
                    if (conflitos.Length != 1 || conflitos[0].Indice != atual.Indice) return false;
                    int j = Array.IndexOf(plano, conflitos[0]);
                    var vizinha = plano[j];
                    if (niveis[j] == null || vizinha.Simulacao.Eixos.Count < 2 ||
                        vizinha.Simulacao.Eixos.Any(e => e.Pontos.Count < 4)) return false;
                    // Deslize os pares de curvas a 45° sem mover as pontas ou alongar os tubos da vizinha.
                    for (int passo = 2; passo <= 12; passo += 2)
                    {
                        if (!alternativas.TryGetValue((j, passo), out var ajuste))
                            alternativas[(j, passo)] = ajuste = MontagemDasTransicoes.Tentar(vizinha, niveis[j], curva,
                                cancelar, v => PreservaEixos(vizinha, v) && !retas.Any(v.AtingeVertical) &&
                                !plano.Any(o => o != vizinha && o != atual && Conflito(v, o)), true, recuoExtraEmDn: passo);
                        if (ajuste == null || Conflito(nova, ajuste)) continue;
                        plano[j] = ajuste;
                        vincular?.Invoke(i, j);
                        avisos.Add("Curvas ajustadas dentro das reservas de " +
                            TextoDaDescida.Lista(vizinha.Origens.Select(o => o.Lugar.Nome)) + ".");
                        return true;
                    }
                    return false;
                }
                var melhor = Melhorar(atual, linhas, niveis[i], curva, Compativel, cancelar);
                if (melhor == atual) continue;
                RevisaoDoTipo.Trocar(linhas, atual.Origens[0], melhor.Origens[0]);
                avisos.Add(RevisaoDoTipo.Descrever(atual.Origens[0], melhor.Origens[0], "aproveitar um vazio da laje"));
                plano[i] = melhor;
            }
        }

        // Segunda passagem. A montagem comercial e o encaixe nas nervuras já foram resolvidos em conjunto.
        internal void Compatibilizar(OpcaoDeTransicao[] plano, AlturasDoPavimento[] niveis, List<LocalAnalisado> linhas,
            List<LocalAnalisado> retas, double curva, CancellationToken cancelar, IReadOnlyList<OpcaoDeTransicao> iniciais)
        {
            for (int i = 0; i < plano.Length; i++)
            {
                cancelar.ThrowIfCancellationRequested();
                var atual = plano[i];
                if (niveis[i] == null) continue;
                int recuo = atual.Local.RecuoExtraEmDn;
                var antes = atual.Origens[0];
                var referencia = new CompatibilidadeDaTransicao(atual);
                if (!referencia.ReverFila) continue;
                bool Melhora(OpcaoDeTransicao nova)
                {
                    if (!MelhoraMontagem(atual, nova, referencia)) return false;
                    var origem = nova.Origens[0];
                    return PreservaPassagens(antes.Descida, origem.Descida, atual.Indice) &&
                        OpcaoDoTipo.PodeSubstituir(origem.Local, origem.Descida, antes.Descida, cancelar) &&
                        !retas.Any(nova.AtingeVertical) && !plano.Any(o => o != atual && Conflito(nova, o));
                }

                var melhor = MontagemDasTransicoes.Tentar(atual, niveis[i], curva, cancelar, Melhora,
                    fixarPartida: recuo > 0, recuoExtraEmDn: recuo, compatibilizar: true);
                if (melhor != null) referencia = new CompatibilidadeDaTransicao(melhor);
                if (recuo == 0 && referencia.ReverReserva && antes.Local == iniciais[i].Origens[0].Local)
                    melhor = OutraReserva(atual, linhas, niveis[i], curva, Melhora, cancelar) ?? melhor;
                if (melhor == null) continue;
                var nova = melhor.Origens[0];
                if (antes.Local != nova.Local) RevisaoDoTipo.Trocar(linhas, antes, nova);
                else if (antes != nova) linhas[linhas.IndexOf(antes)] = nova;
                plano[i] = melhor;
            }
        }

        private static bool MelhoraMontagem(OpcaoDeTransicao atual, OpcaoDeTransicao nova,
            CompatibilidadeDaTransicao referencia, bool liberarCurva = false)
        {
            // Uma curva fora da parede pode exigir até um diâmetro a mais de tubo por eixo.
            if (nova.PercursoMm > atual.PercursoMm + atual.Simulacao.Eixos.Sum(e => e.Prumada.DnDoDesvioMm) ||
                MontagemDasTransicoes.MesmoTracado(atual.Local, nova.Local)) return false;
            var proposta = new CompatibilidadeDaTransicao(nova);
            return (!liberarCurva || proposta.CurvasEmParede < referencia.CurvasEmParede) &&
                proposta.Melhora(referencia) &&
                PreservaPassagens(atual.Local.Descida, nova.Local.Descida, atual.Local.Descida.Caminho.Pavimentos.Count);
        }

        private OpcaoDeTransicao OutraReserva(OpcaoDeTransicao atual, List<LocalAnalisado> linhas,
            AlturasDoPavimento alturas, double curva, Func<OpcaoDeTransicao, bool> melhora, CancellationToken cancelar)
        {
            var antes = atual.Origens[0];
            var piso = atual.Local.Descida.Caminho.Analisado.Pavimento;
            if (!PodeMover(atual, piso)) return null;
            // A laje atingida pode ser maciça. Procure também as aberturas das lajes vizinhas.
            var lajes = piso.LajesDoTeto.Where(l => l.Categoria == CategoriaDoPrisma.Laje && l.Regiao.Furos.Count > 0).ToList();
            var vazios = lajes.SelectMany(l => l.Regiao.VaziosProximos(antes.Local.Centro, AlcanceMm)).ToArray();
            foreach (var candidata in Candidatas(antes, vazios, piso, lajes, atual.Indice, cancelar, exigirVazio: false)
                .Where(n => !n.Local.Coincide(antes.Local.Retangulo) &&
                    RevisaoDoTipo.Livre(n, antes, linhas, _pedido, _existentes))
                .OrderBy(n => ContatosDaArquitetura.Contar(n, atual.Indice).Tubos)
                .ThenBy(n => n.Avisos.Count).ThenByDescending(n => n.Local.Enchimento != null)
                .ThenBy(n => Horizontal(n.Local.Centro, antes.Local.Centro)).Take(4))
            {
                var nova = MontagemDasTransicoes.Tentar(atual, alturas, curva, cancelar, melhora, false, candidata,
                    compatibilizar: true);
                if (nova != null) return nova;
            }
            return null;
        }

        private bool PodeMover(OpcaoDeTransicao atual, PavimentoLido piso)
        {
            var antes = atual.Origens[0];
            return atual.Origens.Count == 1 && !antes.Local.DoUsuario && antes.Verificacao.JaInserido == null &&
                piso.EstruturaLida && _pedido.Caminho.Analisado.Pavimento.EstruturaLida &&
                !_pedido.Existentes.Any(e => e.Situacao != SituacaoDoShaft.Descartado && antes.Local.Sobrepoe(e.Retangulo));
        }

        private static bool PreservaEixos(OpcaoDeTransicao antes, OpcaoDeTransicao depois) =>
            antes.Simulacao.Eixos.Zip(depois.Simulacao.Eixos, (a, b) =>
                Math.Abs(a.Pontos.First().Z - b.Pontos.First().Z) <= Epsilon &&
                Math.Abs(a.Pontos.Last().Z - b.Pontos.Last().Z) <= Epsilon &&
                b.PercursoMm <= a.PercursoMm + Epsilon).All(ok => ok);

        internal static bool Conflito(OpcaoDeTransicao a, OpcaoDeTransicao b)
        {
            if (a.IncompativelCom(b)) return true;
            if (a.Indice != b.Indice) return false;
            bool Atinge(OpcaoDeTransicao rota, OpcaoDeTransicao outra) => rota.Simulacao.Eixos.Any(e =>
                outra.Origens.Any(o => PassagemComercial.InterceptaVertical(e, TubosDaTransicao.NoAndar(o.Descida, outra.Indice), true)) ||
                PassagemComercial.InterceptaVertical(e, outra.Local.Descida.Tubos, false));
            return a.Simulacao.Eixos.Any(x => b.Simulacao.Eixos.Any(y => x.InterfereCom(y, true))) || Atinge(a, b) || Atinge(b, a);
        }

        private OpcaoDeTransicao Melhorar(OpcaoDeTransicao atual, List<LocalAnalisado> linhas, AlturasDoPavimento alturas,
            double curva, Func<OpcaoDeTransicao, bool> compativel, CancellationToken cancelar)
        {
            var antes = atual.Origens[0];
            var piso = atual.Local.Descida.Caminho.Analisado.Pavimento;
            if (!PodeMover(atual, piso)) return atual;

            var ativos = TubosDaTransicao.NoAndar(antes.Descida, atual.Indice).ToArray();
            var lajes = piso.LajesDoTeto.Where(l => l.Categoria == CategoriaDoPrisma.Laje && l.Regiao.Furos.Count > 0 &&
                ativos.Any(t => l.Regiao.Cobre(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t)))).ToList();
            var vazios = lajes.SelectMany(l => l.Regiao.VaziosProximos(antes.Local.Centro, AlcanceMm)).ToArray();
            if (vazios.Length == 0) return atual;
            int custo = PosicoesNaLaje.Interferencias(ativos, piso, true);
            bool Melhora(OpcaoDeTransicao nova)
            {
                var origem = nova.Origens[0];
                var tubos = TubosDaTransicao.NoAndar(origem.Descida, atual.Indice).ToArray();
                return PosicoesNaLaje.Interferencias(tubos, piso, true) < custo &&
                    lajes.Any(l => tubos.All(t => l.Regiao.ContemNoContorno(t.Centro) &&
                        !l.Regiao.Cobre(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t)))) &&
                    PreservaPassagens(antes.Descida, origem.Descida, atual.Indice) &&
                    OpcaoDoTipo.PodeSubstituir(origem.Local, origem.Descida, antes.Descida, cancelar) && compativel(nova);
            }

            foreach (var candidata in Candidatas(antes, vazios, piso, lajes, atual.Indice, cancelar)
                .Where(n => RevisaoDoTipo.Livre(n, antes, linhas, _pedido, _existentes))
                .OrderBy(n => ContatosDaArquitetura.Contar(n, atual.Indice).Tubos)
                .ThenByDescending(n => n.Local.Enchimento != null).ThenBy(n => n.Avisos.Count)
                .ThenBy(n => n.Local.AvancoMm)
                .ThenBy(n => Horizontal(n.Local.Centro, antes.Local.Centro) + n.Lugar.DistanciaMm).Take(8))
            {
                var nova = MontagemDasTransicoes.Tentar(atual, alturas, curva, cancelar, Melhora, false, candidata);
                if (nova != null) return nova;
            }
            return atual;
        }

        private static bool PreservaPassagens(DescidaReta antes, DescidaReta depois, int ate)
        {
            if (antes == depois) return true;
            for (int i = 0; i < ate; i++)
            {
                var piso = antes.Caminho.Pavimentos[i].Pavimento;
                if (!piso.EstruturaLida) return false;
                var antigos = TubosDaTransicao.NoAndar(antes, i).ToArray();
                var novos = TubosDaTransicao.NoAndar(depois, i).ToArray();
                foreach (var laje in piso.LajesDoTeto.Where(l => l.Categoria == CategoriaDoPrisma.Laje))
                {
                    bool Atinge(TuboDaDescida t) => laje.Regiao.Cobre(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t));
                    if (novos.Count(Atinge) > antigos.Count(Atinge)) return false;
                }
            }
            return true;
        }

        private IEnumerable<LocalAnalisado> Candidatas(LocalAnalisado antes, RegiaoEmPlanta[] vazios, PavimentoLido piso,
            List<Prisma> lajes, int indice, CancellationToken cancelar, bool exigirVazio = true)
        {
            var pav = _pedido.Caminho.Analisado;
            var apoios = pav.Pavimento.Apoios.Where(a => !GeradorDeCandidatos.EhParedeFina(a)).Select(a => a.Regiao).ToList();
            var pontos = vazios.Select(v => new Ponto(v.Contorno.Average(p => p.X), v.Contorno.Average(p => p.Y), 0))
                .Concat(vazios.Where(v => !v.Contorno.Any(p => Horizontal(p, antes.Local.Centro) <= AlcanceMm))
                    .Select(v => v.MaisProximo(antes.Local.Centro))).ToArray();
            var grupo = antes.Lugar.Aparelhos;
            var bancadas = pav.Pecas.Where(p => p.Tipo == TipoDePeca.Bancada).ToList();
            var anterior = antes.Local.Recuado(GeradorDeCandidatos.RecuoDeContatoMm, GeradorDeCandidatos.RecuoDeContatoMm);
            bool emBancada = bancadas.Any(b => b.Corpo.Sobrepoe(anterior));
            double raio = antes.Descida.Tubos.Min(PosicoesNaLaje.RaioDaBolsaMm);
            var tamanho = _pedido.Dimensoes(grupo[0].Tipo);
            double minimo = _pedido.LarguraMm ?? _pedido.MinimoMm;
            double limite = _pedido.ProfundidadeMm ?? 2 * tamanho.ProfundidadeMm;
            for (double fundo = tamanho.ProfundidadeMm; fundo <= limite + Epsilon; fundo += 40)
            foreach (var local in _gerador.JuntoAosVazios(antes.Local.Centro, AlcanceMm, pontos,
                new DimensoesDoShaft(tamanho.LarguraMm, fundo), minimo))
            {
                cancelar.ThrowIfCancellationRequested();
                if (Horizontal(local.Centro, antes.Local.Centro) > AlcanceMm ||
                    exigirVazio && !vazios.Any(v => Alcanca(local, v, raio))) continue;
                int ambiente = _ambientes.De(local.Centro);
                bool divisoria = !grupo.All(a => a.Ambiente == ambiente);
                if (divisoria && !AlemDoBox(grupo, local.Centro, ambiente)) continue;
                var contato = local.Recuado(GeradorDeCandidatos.RecuoDeContatoMm, GeradorDeCandidatos.RecuoDeContatoMm);
                if (pav.Pecas.Any(p => p.EhAparelho && p.Corpo.Sobrepoe(contato)) ||
                    !emBancada && bancadas.Any(b => b.Corpo.Sobrepoe(contato))) continue;
                if (!grupo.All(a => CantosDoTipo.AoAlcance(local, a.Pontos, apoios))) continue;
                var verificacao = _gerador.VerificarNoTipo(local, sugerirTamanho: false);
                if (verificacao.Motivo != MotivoDeDescarte.Nenhum ||
                    verificacao.Fatos.Except(antes.Fatos).Any(f => f.Motivo != MotivoDoFato.AberturaExistente)) continue;
                // Não gaste uma das tentativas com uma face atraente onde as bolsas continuam sobre concreto.
                if (exigirVazio && !LiberaLaje(local, antes.Descida, piso, lajes, indice)) continue;
                var fatos = verificacao.Fatos.ToList();
                if (divisoria)
                    fatos.Add(new FatoDoShaft(MotivoDoFato.ReservaDeslocada,
                        "Reserva além da divisória fina do banho. Confira o box e o ramal dos chuveiros."));
                var opcao = new OpcaoDoTipo(_pedido, grupo[0], local, local.Centro, null, fatos);
                if (opcao.ComLouca || opcao.DistanciaMm > antes.Lugar.DistanciaMm + 500) continue;
                var nova = opcao.Linha(_pedido, grupo, antes.Lugar.PertoDe);
                if (!TubosDaTransicao.DoTipo(nova) || nova.Descida.Vencidos != antes.Descida.Vencidos ||
                    nova.Descida.VentilacaoAte != antes.Descida.VentilacaoAte ||
                    !nova.Descida.Tubos.Select(t => t.Rede).SequenceEqual(antes.Descida.Tubos.Select(t => t.Rede))) continue;
                yield return nova;
            }
        }

        private static bool LiberaLaje(LocalDeShaft local, DescidaReta antes, PavimentoLido piso, List<Prisma> lajes, int indice) =>
            PosicoesNaLaje.Opcoes(local, antes.Tubos, piso, true).Any(f =>
                f != antes.Tubos && PassagemComercial.CabeNaFila(local, f) &&
                lajes.Any(l => f.Where(t => t.Rede != RedeDaPrumada.Ventilacao || indice < antes.VentilacaoAte)
                    .All(t => l.Regiao.ContemNoContorno(t.Centro) &&
                        !l.Regiao.Cobre(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t)))));

        // Primeiro a projeção na direção da face. A passagem exata usa o polígono e o raio de cada bolsa.
        private static bool Alcanca(LocalDeShaft local, RegiaoEmPlanta vazio, double raio)
        {
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            double lado = double.PositiveInfinity, outro = double.NegativeInfinity;
            foreach (var canto in vazio.Contorno)
            {
                var d = Vetor(local.Centro, canto);
                double x = Dot(d, local.Direcao), y = Cross(d, local.Direcao);
                min = Math.Min(min, x);
                max = Math.Max(max, x);
                lado = Math.Min(lado, y);
                outro = Math.Max(outro, y);
            }
            double faixa = local.Dimensoes.LarguraMm / 2 - 2 * raio + Epsilon;
            return min <= faixa && max >= -faixa && lado <= -raio + Epsilon && outro >= raio - Epsilon;
        }

        private bool AlemDoBox(IReadOnlyList<Aparelho> aparelhos, Ponto centro, int ambiente)
        {
            var andar = _pedido.Caminho.Analisado;
            if (ambiente == AmbientesDoPavimento.Nenhum || ambiente == AmbientesDoPavimento.Fora ||
                !aparelhos.All(a => a.Tipo == TipoDeAparelho.Chuveiro) ||
                !andar.Pecas.Any(p => p.Tipo == TipoDePeca.Bacia && _ambientes.De(AparelhosDoPavimento.Centro(p)) == ambiente))
                return false;
            var piso = andar.Pavimento;
            var barreiras = MalhaDePlanta.BarreirasDe(piso);
            var teto = piso.LajesDoTeto.Concat(piso.VigasDoTeto).ToList();
            // O box termina antes do teto. A divisória que encosta na laje ou na viga separa dois ambientes.
            bool AteOTeto(Prisma divisoria) => divisoria.TopoMm >= piso.NivelAcimaMm - Epsilon ||
                teto.Any(e => e.FundoMm <= divisoria.TopoMm + Epsilon && e.Regiao.Sobrepoe(divisoria.Regiao.Contorno));
            bool PelaDivisoria(Ponto p)
            {
                var cruzadas = barreiras.Where(b => b.Regiao.Cobre(p, centro, Epsilon)).Take(2).ToList();
                return cruzadas.Count == 1 && cruzadas[0].Categoria == CategoriaDoPrisma.ParedeLeve &&
                    GeradorDeCandidatos.EhParedeFina(cruzadas[0]) && !AteOTeto(cruzadas[0]);
            }
            return aparelhos.All(a => a.Pontos.Any(PelaDivisoria));
        }
    }
}
