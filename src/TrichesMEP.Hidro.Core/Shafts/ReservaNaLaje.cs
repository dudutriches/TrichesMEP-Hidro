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
    internal sealed class ReservaNaLaje
    {
        private const double AlcanceMm = 2000;
        private readonly PedidoPorAparelho _pedido;
        private readonly GeradorDeCandidatos _gerador;
        private readonly AmbientesDoPavimento _ambientes;
        private readonly IReadOnlyList<IReadOnlyList<ShaftExistente>> _existentes;

        internal ReservaNaLaje(PedidoPorAparelho pedido, GeradorDeCandidatos gerador, AmbientesDoPavimento ambientes,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes)
        {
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
                        vizinha.Simulacao.Eixos.Any(e => e.Pontos.Count != 4)) return false;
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
                        avisos.Add("Curvas deslocadas sem mudar as pontas do desvio de " +
                            TextoDaDescida.Lista(vizinha.Origens.Select(o => o.Lugar.Nome)) + ".");
                        return true;
                    }
                    return false;
                }
                var melhor = Melhorar(atual, linhas, niveis[i], curva, Compativel, cancelar);
                if (melhor == atual) continue;
                RevisaoDoTipo.Trocar(linhas, atual.Origens[0], melhor.Origens[0]);
                avisos.Add(RevisaoDoTipo.Descrever(atual.Origens[0], melhor.Origens[0], porVazio: true));
                plano[i] = melhor;
            }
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
            if (atual.Origens.Count != 1 || antes.Local.DoUsuario || antes.Verificacao.JaInserido != null ||
                !piso.EstruturaLida || !_pedido.Caminho.Analisado.Pavimento.EstruturaLida ||
                _pedido.Existentes.Any(e => e.Situacao != SituacaoDoShaft.Descartado && antes.Local.Sobrepoe(e.Retangulo))) return atual;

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
                .OrderByDescending(n => n.Local.Enchimento != null).ThenBy(n => n.Avisos.Count)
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
            List<Prisma> lajes, int indice, CancellationToken cancelar)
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
                    !vazios.Any(v => Alcanca(local, v, raio))) continue;
                int ambiente = _ambientes.De(local.Centro);
                bool divisoria = !grupo.All(a => a.Ambiente == ambiente);
                if (divisoria && !AlemDoBox(grupo, local.Centro, ambiente)) continue;
                var contato = local.Recuado(GeradorDeCandidatos.RecuoDeContatoMm, GeradorDeCandidatos.RecuoDeContatoMm);
                if (pav.Pecas.Any(p => p.EhAparelho && p.Corpo.Sobrepoe(contato)) ||
                    !emBancada && bancadas.Any(b => b.Corpo.Sobrepoe(contato))) continue;
                if (!grupo.All(a => CantosDoTipo.AoAlcance(local, a.Pontos, apoios))) continue;
                var verificacao = _gerador.VerificarNoTipo(local, sugerirTamanho: false);
                if (verificacao.Motivo != MotivoDeDescarte.Nenhum ||
                    verificacao.Avisos.Except(antes.Avisos).Any(a => a != GeradorDeCandidatos.AvisoDeAbertura)) continue;
                // Não gaste uma das tentativas com uma face atraente onde as bolsas continuam sobre concreto.
                if (!PosicoesNaLaje.Opcoes(local, antes.Descida.Tubos, piso, true).Any(f =>
                    f != antes.Descida.Tubos && PassagemComercial.CabeNaFila(local, f) &&
                    lajes.Any(l => f.Where(t => t.Rede != RedeDaPrumada.Ventilacao || indice < antes.Descida.VentilacaoAte)
                        .All(t => l.Regiao.ContemNoContorno(t.Centro) &&
                        !l.Regiao.Cobre(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t)))))) continue;
                var notas = verificacao.Avisos.ToList();
                if (divisoria)
                    notas.Add("Reserva além da divisória fina do banho. Confira o box e o ramal dos chuveiros.");
                var opcao = new OpcaoDoTipo(_pedido, grupo[0], local, local.Centro, null, notas);
                if (opcao.ComLouca || opcao.DistanciaMm > antes.Lugar.DistanciaMm + 500) continue;
                var nova = opcao.Linha(_pedido, grupo, antes.Lugar.PertoDe);
                if (!TubosDaTransicao.DoTipo(nova) || nova.Descida.Vencidos != antes.Descida.Vencidos ||
                    nova.Descida.VentilacaoAte != antes.Descida.VentilacaoAte ||
                    !nova.Descida.Tubos.Select(t => t.Rede).SequenceEqual(antes.Descida.Tubos.Select(t => t.Rede))) continue;
                yield return nova;
            }
        }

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
            var barreiras = MalhaDePlanta.BarreirasDe(andar.Pavimento);
            bool PelaDivisoria(Ponto p)
            {
                var cruzadas = barreiras.Where(b => b.Regiao.Cobre(p, centro, Epsilon)).Take(2).ToList();
                return cruzadas.Count == 1 && cruzadas[0].Categoria == CategoriaDoPrisma.ParedeLeve &&
                    GeradorDeCandidatos.EhParedeFina(cruzadas[0]) && cruzadas[0].FundoMm > andar.Pavimento.NivelMm + Epsilon &&
                    cruzadas[0].TopoMm < andar.Pavimento.NivelAcimaMm - Epsilon;
            }
            return aparelhos.All(a => a.Pontos.Any(PelaDivisoria));
        }
    }
}
