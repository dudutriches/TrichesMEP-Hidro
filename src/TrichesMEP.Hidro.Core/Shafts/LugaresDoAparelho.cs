using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    internal sealed class LugaresDoAparelho
    {
        private const double AlcanceDoVaoMm = 2000, VistaMinimaMm = 100, MesmaQuinaMm = 200;
        private const double EmpateDeVaoMm = 1;
        private const double AlcanceDaAlternativaMm = 1000;
        private const double DistanciaAMaisMm = 500;
        private readonly AmbientesDoPavimento _ambientes;
        private readonly List<RegiaoEmPlanta> _apoios;

        internal LugaresDoAparelho(PedidoPorAparelho pedido, AparelhosDoPavimento andar, Aparelho aparelho,
            GeradorDeCandidatos gerador, CancellationToken cancelar)
        {
            Aparelho = aparelho;
            var pavimento = pedido.Caminho.Analisado.Pavimento;
            _ambientes = andar.Ambientes;
            _apoios = pavimento.Apoios.Where(a => !GeradorDeCandidatos.EhParedeFina(a)).Select(a => a.Regiao).ToList();
            Vao = MelhorVao(pedido, andar, gerador, cancelar);
            var posicoes = new List<OpcaoDoTipo>();
            foreach (var (quina, local, emDuasParedes, fatos) in CantosDoTipo.Gerar(gerador, pavimento, andar.Ambientes, aparelho,
                pedido.Dimensoes(aparelho.Tipo), pedido.MinimoMm, cancelar))
            {
                cancelar.ThrowIfCancellationRequested();
                posicoes.Add(new OpcaoDoTipo(pedido, aparelho, local, quina, null, fatos, emDuasParedes));
            }

            var quinas = AparelhosDoPavimento.Ligados(posicoes,
                (a, b) => Medida.SemRuido(Medida.Horizontal(a.Quina, b.Quina)) < MesmaQuinaMm, cancelar);
            var melhores = quinas.Select(grupo => grupo.OrderByDescending(o => o.Desce).ThenByDescending(o => o.CantoLivre)
                .ThenByDescending(o => o.Descida.Vencidos).ThenBy(o => o.ComLouca)
                .ThenBy(o => o.QuantosAvisos).ThenByDescending(o => Medida.SemRuido(o.Local.Dimensoes.LarguraMm))
                .ThenBy(o => o.Local.AvancoMm).ThenBy(o => o.Local.Enchimento == null).ThenBy(o => o.DistanciaMm)
                .ThenByDescending(o => Medida.SemRuido(Cross(Vetor(aparelho.Meio, o.Quina),
                    Vetor(o.Quina, o.Local.Centro)))).First()).ToList();
            // A face solta de um pilar só fica para trás quando um canto de duas paredes, sem louça, desce.
            bool temCantoLivre = melhores.Any(o => o.Desce && o.CantoLivre);
            Cantos = melhores.OrderBy(o => temCantoLivre && !o.EmDuasParedes).ThenBy(o => o.OrdemMm)
                .ThenBy(o => o, Comparer<OpcaoDoTipo>.Create(Desempatar)).ToList();
            Primeiro = Vao ?? Cantos.FirstOrDefault(c => c.Desce) ?? Cantos.FirstOrDefault();
        }

        internal Aparelho Aparelho { get; }
        internal OpcaoDoTipo Vao { get; }
        internal IReadOnlyList<OpcaoDoTipo> Cantos { get; }
        internal OpcaoDoTipo Primeiro { get; private set; }
        internal OpcaoDoTipo Evitada { get; private set; }
        /// <summary>Evita o desvio, mas encosta em uma parede só: aparece embaixo, sem tomar a vez do canto.</summary>
        internal OpcaoDoTipo Solta { get; private set; }
        /// <summary>O shaft do modelo em que o aparelho está ou, sem um dele, o que já ocupa o lugar proposto.</summary>
        internal ShaftExistente Shaft { get; private set; }
        internal bool Atendido { get; private set; }
        internal bool SemLugar => !Atendido && Vao?.Desce != true && !Cantos.Any(c => c.Desce);

        /// <summary>O shaft está onde a análise procuraria lugar para o aparelho.</summary>
        internal bool Alcanca(ShaftExistente shaft) => AoAlcance(LocalDeShaft.De(shaft.Retangulo)) ||
            Cantos.Prepend(Vao).Any(o => o?.Local.Sobrepoe(shaft.Retangulo) == true);

        private bool AoAlcance(LocalDeShaft local) => _ambientes.De(local.Centro) == Aparelho.Ambiente &&
            CantosDoTipo.AoAlcance(local, Aparelho.Pontos, _apoios);

        internal void Reconhecer(ShaftsInseridos inseridos, PedidoPorAparelho pedido, GeradorDeCandidatos gerador)
        {
            Shaft = inseridos.De(Aparelho)?[0];
            Atendido = Shaft != null;
            if (!Atendido)
            {
                Shaft = Primeiro == null ? null : inseridos.Em(Primeiro.Local);
                return;
            }
            // Vale o lugar em que o shaft está, mesmo movido, e não o que a busca escolheria de novo.
            Primeiro = Achado(Shaft.Retangulo);
            if (Primeiro != null) return;
            var local = gerador.DoModelo(Shaft.Retangulo);
            Primeiro = new OpcaoDoTipo(pedido, Aparelho, local, local.Centro, null,
                local.Apoio == null ? Array.Empty<FatoDoShaft>() : gerador.VerificarNoTipo(local, sugerirTamanho: false).Fatos);
        }

        private OpcaoDoTipo Achado(IReadOnlyList<Ponto> contorno) => Cantos.Prepend(Vao).FirstOrDefault(o => o?.Local.Coincide(contorno) == true);

        /// <summary>O lugar de onde sai uma reserva já inserida, mesmo que a busca não o ache mais, como o que o refinamento encostou num
        /// vazio da laje. Nulo quando a arquitetura de hoje o impede.</summary>
        internal OpcaoDoTipo DaPartida(IReadOnlyList<Ponto> partida, PedidoPorAparelho pedido, GeradorDeCandidatos gerador)
        {
            if (Achado(partida) is OpcaoDoTipo achado) return achado;
            var local = gerador.DoModelo(partida);
            var verificacao = gerador.VerificarNoTipo(local, sugerirTamanho: false);
            return verificacao.Motivo != MotivoDeDescarte.Nenhum || !CantosDoTipo.AoAlcance(local, Aparelho.Pontos, _apoios) ? null
                : new OpcaoDoTipo(pedido, Aparelho, local, local.Centro, null, verificacao.Fatos);
        }

        internal void Antecipar(PedidoPorAparelho pedido, AparelhosDoPavimento andar, GeradorDeCandidatos gerador,
            List<LocalDeShaft> reservas, CancellationToken cancelar)
        {
            var pavimento = pedido.Caminho.Analisado;
            if (Vao != null || Primeiro?.Descida.Situacao != SituacaoDaDescida.Para || !pavimento.Pavimento.EstruturaLida) return;
            bool Ocupado(LocalDeShaft local) => reservas.Any(r => r != Primeiro.Local && local.Sobrepoe(r.Retangulo)) ||
                pedido.Existentes.Any(e => e.Situacao != SituacaoDoShaft.Descartado && local.Sobrepoe(e.Retangulo));
            // Não desmembra o grupo nem desloca um shaft já inserido.
            if (Ocupado(Primeiro.Local)) return;
            bool Livre(OpcaoDoTipo o) => o.Descida.ChegaAoFim && !o.ComLouca && !o.Fatos.Except(Primeiro.Fatos).Any() &&
                o.DistanciaMm <= Primeiro.DistanciaMm + DistanciaAMaisMm && !Ocupado(o.Local) &&
                OpcaoDoTipo.PodeSubstituir(o.Local, o.Descida, Primeiro.Descida, cancelar);
            OpcaoDoTipo Melhor(IEnumerable<OpcaoDoTipo> opcoes) => opcoes.Where(Livre)
                .OrderBy(c => c.QuantosAvisos).ThenBy(c => c.DistanciaMm).FirstOrDefault();
            var direta = Melhor(Cantos.Where(c => c.EmDuasParedes && c.DistanciaMm <= AlcanceDaAlternativaMm &&
                c.Local.AvancoMm <= Primeiro.Local.AvancoMm && (Primeiro.Local.Enchimento == null || c.Local.Enchimento != null)));
            if (direta == null && Primeiro.Local.Enchimento == null && Primeiro.Local.Recuo == null)
            {
                var alinhados = Alinhados(pedido, gerador, cancelar).ToList();
                direta = Melhor(alinhados.Where(o => o.EmDuasParedes));
                if (direta == null && !Cantos.Any(ChegaPerto)) Solta = Melhor(alinhados);
            }
            if (direta == null) return;
            Evitada = Primeiro;
            Primeiro = direta;
            reservas.Add(direta.Local);
        }

        private IEnumerable<OpcaoDoTipo> Alinhados(PedidoPorAparelho pedido, GeradorDeCandidatos gerador, CancellationToken cancelar)
        {
            foreach (var local in gerador.AlinhadosNaParada(Primeiro.Local, Primeiro.Descida, AlcanceDaAlternativaMm))
            {
                cancelar.ThrowIfCancellationRequested();
                if (!AoAlcance(local)) continue;
                var verificacao = gerador.VerificarNoTipo(local);
                if (verificacao.Motivo == MotivoDeDescarte.Nenhum)
                    yield return new OpcaoDoTipo(pedido, Aparelho, local, local.Centro, null, verificacao.Fatos,
                        CantosDoTipo.EmDuasParedes(local, _apoios));
            }
        }

        private static bool ChegaPerto(OpcaoDoTipo c) => c.Descida.ChegaAoFim && c.DistanciaMm <= AlcanceDaAlternativaMm;

        internal IEnumerable<OpcaoDoTipo> Alternativas()
        {
            if (Atendido) yield break;
            if (Evitada != null)
            {
                yield return Evitada;
                var outro = QueDesceMais(Cantos.Where(c => c != Evitada && ChegaPerto(c) && !Primeiro.Local.Sobrepoe(c.Local.Retangulo)));
                if (outro != null) yield return outro;
                yield break;
            }
            if (SemLugar) yield break;
            var primeiro = Primeiro;
            var livre = Cantos.FirstOrDefault(c => c.Desce);
            if (livre == null) yield break;
            if (!primeiro.Desce) yield return livre;
            else if (Vao == null && !Cantos[0].Desce) yield return Cantos[0];

            if (Vao == null && Aparelho.Tipo == TipoDeAparelho.Servico)
            {
                if (Cantos[0] == primeiro && Cantos.Count > 1) yield return Cantos[1];
                if (Solta != null) yield return Solta;
                yield break;
            }
            bool Melhora(OpcaoDoTipo c) => c.Descida.Vencidos > primeiro.Descida.Vencidos ||
                (c.Descida.Vencidos == primeiro.Descida.Vencidos && primeiro.PedeAlternativa && !c.PedeAlternativa);
            var melhor = QueDesceMais(Cantos.Where(c => c.Desce && c.DistanciaMm <= AlcanceDaAlternativaMm && Melhora(c) &&
                (primeiro.Desce || c.Descida.Vencidos > livre.Descida.Vencidos)));
            if (melhor != null) yield return melhor;
            if (Solta != null) yield return Solta;
        }

        private static OpcaoDoTipo QueDesceMais(IEnumerable<OpcaoDoTipo> cantos) => cantos.OrderByDescending(c => c.Descida.Vencidos)
            .ThenBy(c => c.QuantosAvisos).ThenBy(c => c.DistanciaMm).FirstOrDefault();

        private int Desempatar(OpcaoDoTipo a, OpcaoDoTipo b)
        {
            int descida = b.Descida.Vencidos.CompareTo(a.Descida.Vencidos);
            if (descida != 0) return descida;
            int avisos = a.QuantosAvisos.CompareTo(b.QuantosAvisos);
            if (avisos != 0) return avisos;
            return Math.Sign(Medida.SemRuido(Cross(Vetor(Aparelho.Meio, a.Quina), Vetor(Aparelho.Meio, b.Quina))));
        }

        private OpcaoDoTipo MelhorVao(PedidoPorAparelho pedido, AparelhosDoPavimento andar, GeradorDeCandidatos gerador,
            CancellationToken cancelar)
        {
            var pavimento = pedido.Caminho.Analisado;
            var opcoes = new List<OpcaoDoTipo>();
            foreach (VaoFechado vao in andar.Ambientes.Vaos)
            {
                cancelar.ThrowIfCancellationRequested();
                var local = vao.Lugar;
                if (local.Dimensoes.ProfundidadeMm < TuboPedido.ExternoDoDn100Mm - Medida.Epsilon) continue;
                bool proprio = vao.Donos.Contains(Aparelho.Ambiente);
                if (!proprio && !vao.Vistas.Any(v => v.Ambiente == Aparelho.Ambiente && Medida.SemRuido(v.TrechoMm) >= VistaMinimaMm))
                    continue;
                var retangulo = new RegiaoEmPlanta(local.Retangulo);
                if (!Aparelho.Pontos.Any(p => retangulo.Cobre(p, AlcanceDoVaoMm + Medida.Epsilon))) continue;
                if (vao.Cheio && !proprio && !DonoTemAparelho(vao, retangulo, andar, pavimento)) continue;
                var contato = local.Recuado(GeradorDeCandidatos.RecuoDeContatoMm, GeradorDeCandidatos.RecuoDeContatoMm);
                if (pavimento.AreasSemShaft.Concat(pedido.Caminho.AreasSemTubo).Concat(pavimento.Vagas)
                    .Concat(pavimento.Pavimento.Da(CategoriaDoPrisma.Escada).Select(e => e.Regiao)).Any(a => a.Sobrepoe(contato))) continue;
                opcoes.Add(new OpcaoDoTipo(pedido, Aparelho, gerador.LerEnchimento(local), local.Centro, vao, Array.Empty<FatoDoShaft>()));
            }
            if (opcoes.Count == 0) return null;
            if (opcoes.Any(o => o.VaoProprio)) opcoes.RemoveAll(o => !o.VaoProprio);
            var perto = VaoMaisProximo(opcoes);
            if (opcoes.Count == 1 || Aparelho.Clicado || perto.Descida.Situacao != SituacaoDaDescida.Para ||
                TemFundoParaAsBolsas(perto) || pedido.Existentes.Any(e => perto.Local.Sobrepoe(e.Retangulo))) return perto;

            // A bolsa do desvio pode ser maior que o tubo reto. Só trocar por outro vão que desça pelo menos o mesmo tanto.
            var alternativas = opcoes.Where(o => o.Descida.Vencidos >= perto.Descida.Vencidos && !o.ComLouca &&
                (o.Descida.ChegaAoFim || o.Descida.Situacao == SituacaoDaDescida.Para && TemFundoParaAsBolsas(o)) &&
                OpcaoDoTipo.PodeSubstituir(o.Local, o.Descida, perto.Descida, cancelar)).ToList();
            return alternativas.Count == 0 ? perto : VaoMaisProximo(alternativas);
        }

        private static bool TemFundoParaAsBolsas(OpcaoDoTipo opcao) => opcao.Descida.Tubos.All(t =>
            2 * PosicoesNaLaje.RaioDaBolsaMm(t) <= opcao.Local.Dimensoes.ProfundidadeMm + Medida.Epsilon);

        private OpcaoDoTipo VaoMaisProximo(List<OpcaoDoTipo> opcoes)
        {
            double minimo = opcoes.Min(o => o.DistanciaMm);
            return opcoes.Where(o => o.DistanciaMm <= minimo + EmpateDeVaoMm)
                .OrderBy(o => o, Comparer<OpcaoDoTipo>.Create(Desempatar)).First();
        }

        private static bool DonoTemAparelho(VaoFechado vao, RegiaoEmPlanta retangulo, AparelhosDoPavimento andar, PavimentoDaDescida pavimento)
        {
            bool Perto(Ponto p) => retangulo.Cobre(p, AlcanceDoVaoMm + Medida.Epsilon);
            if (andar.Aparelhos.Any(a => a.Clicado && vao.Donos.Contains(a.Ambiente) && a.Pontos.Any(Perto))) return true;
            foreach (var peca in pavimento.Pecas)
            {
                if (!peca.EhAparelho) continue;
                Ponto centro = AparelhosDoPavimento.Centro(peca);
                var (ambiente, ponto) = andar.Ambientes.MaisProximo(centro, centro);
                if (vao.Donos.Contains(ambiente) && Perto(ponto)) return true;
            }
            return false;
        }
    }
}
