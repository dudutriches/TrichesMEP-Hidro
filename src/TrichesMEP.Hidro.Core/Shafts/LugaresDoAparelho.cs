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

        internal LugaresDoAparelho(PedidoPorAparelho pedido, AparelhosDoPavimento andar, Aparelho aparelho,
            GeradorDeCandidatos gerador, CancellationToken cancelar)
        {
            Aparelho = aparelho;
            var pavimento = pedido.Caminho.Analisado.Pavimento;
            Vao = MelhorVao(pedido, andar, gerador, cancelar);
            var posicoes = new List<OpcaoDoTipo>();
            foreach (var (quina, local, avisos) in CantosDoTipo.Gerar(gerador, pavimento, andar.Ambientes, aparelho,
                pedido.Dimensoes(aparelho.Tipo), pedido.MinimoMm, cancelar))
            {
                cancelar.ThrowIfCancellationRequested();
                posicoes.Add(new OpcaoDoTipo(pedido, aparelho, local, quina, null, avisos));
            }

            var quinas = AparelhosDoPavimento.Ligados(posicoes,
                (a, b) => Medida.SemRuido(Medida.Horizontal(a.Quina, b.Quina)) < MesmaQuinaMm, cancelar);
            Cantos = quinas.Select(grupo => grupo.OrderByDescending(o => o.Descida.Vencidos).ThenBy(o => o.ComLouca)
                .ThenBy(o => o.QuantosAvisos).ThenByDescending(o => Medida.SemRuido(o.Local.Dimensoes.LarguraMm))
                .ThenBy(o => o.Local.AvancoMm).ThenBy(o => o.Local.Enchimento == null).ThenBy(o => o.DistanciaMm)
                .ThenByDescending(o => Medida.SemRuido(Cross(Vetor(aparelho.Meio, o.Quina),
                    Vetor(o.Quina, o.Local.Centro)))).First())
                .OrderBy(o => o.OrdemMm).ThenBy(o => o, Comparer<OpcaoDoTipo>.Create(Desempatar)).ToList();
        }

        internal Aparelho Aparelho { get; }
        internal OpcaoDoTipo Vao { get; }
        internal IReadOnlyList<OpcaoDoTipo> Cantos { get; }
        internal OpcaoDoTipo Primeiro => Vao ?? Cantos.FirstOrDefault(c => c.Desce) ?? Cantos.FirstOrDefault();
        internal bool SemLugar => Vao?.Desce != true && !Cantos.Any(c => c.Desce);

        internal IEnumerable<OpcaoDoTipo> Alternativas()
        {
            if (SemLugar) yield break;
            var primeiro = Primeiro;
            var livre = Cantos.FirstOrDefault(c => c.Desce);
            if (livre == null) yield break;
            if (!primeiro.Desce) yield return livre;
            else if (Vao == null && !Cantos[0].Desce) yield return Cantos[0];

            if (Vao == null && Aparelho.Tipo == TipoDeAparelho.Servico)
            {
                if (Cantos[0] == primeiro && Cantos.Count > 1) yield return Cantos[1];
                yield break;
            }
            bool Melhora(OpcaoDoTipo c) => c.Descida.Vencidos > primeiro.Descida.Vencidos ||
                (c.Descida.Vencidos == primeiro.Descida.Vencidos && primeiro.PedeAlternativa && !c.PedeAlternativa);
            var melhor = Cantos.Where(c => c.Desce && c.DistanciaMm <= AlcanceDaAlternativaMm && Melhora(c) &&
                (primeiro.Desce || c.Descida.Vencidos > livre.Descida.Vencidos))
                .OrderByDescending(c => c.Descida.Vencidos).ThenBy(c => c.QuantosAvisos).ThenBy(c => c.DistanciaMm).FirstOrDefault();
            if (melhor != null) yield return melhor;
        }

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
                opcoes.Add(new OpcaoDoTipo(pedido, Aparelho, gerador.LerEnchimento(local), local.Centro, vao, Array.Empty<string>()));
            }
            if (opcoes.Count == 0) return null;
            if (opcoes.Any(o => !o.DoVizinho)) opcoes.RemoveAll(o => o.DoVizinho);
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
