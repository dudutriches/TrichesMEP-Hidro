using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Operações das Ferramentas MEP sobre o modelo. Rodam dentro da transação do comando, que reverte tudo na falha.</summary>
    internal static class OperacoesMep
    {
        /// <summary>Giro menor que isto não é aplicado.</summary>
        internal const double GiroMinimoRadianos = 1e-9;

        /// <summary>Roda <paramref name="corpo"/> numa transação só: exceção ou falha do Revit revertem tudo. Quando
        /// <paramref name="falhas"/> é criado com <c>dialogoDoRevit</c>, o erro do Revit vai para o diálogo nativo, como no
        /// plugin de referência: a solução escolhida ali (por exemplo, Desconectar) é aplicada, e Cancelar reverte.</summary>
        internal static void EmTransacao(Document d, string nome, Action corpo, ErrosMontagem falhas = null)
        {
            using (var tx = new Transaction(d, nome))
            {
                if (tx.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não abriu a transação.");
                falhas = falhas ?? new ErrosMontagem();
                falhas.Configurar(tx);
                corpo(); // uma exceção aqui sai sem Commit, e o Dispose reverte
                if (tx.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException(falhas.Mensagem ?? "O Revit reverteu a operação.");
            }
        }

        internal static void Posicionar(Document d, ICollection<ElementId> grupo, ParDeConectores par, bool alinhar)
        {
            if (alinhar)
            {
                var giro = MovimentoMep.ParaOpor(par);
                if (Math.Abs(giro.Radianos) > GiroMinimoRadianos) Girar(d, grupo, giro.PivoMm, giro.Eixo, giro.Radianos);
            }
            Mover(d, grupo, MovimentoMep.Translacao(par));
        }

        internal static void Mover(Document d, ICollection<ElementId> ids, Ponto vetorMm)
        {
            RecusarFixados(d, ids);
            ElementTransformUtils.MoveElements(d, ids, vetorMm.EmPes());
        }

        /// <summary>Os trechos e conexões novos pertencem à fase em que o usuário está modelando.</summary>
        internal static void AplicarFaseDaVista(Document d, Element novo)
        {
            if (!AplicarFase(novo, d.ActiveView?.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId()))
                throw new InvalidOperationException("Não foi possível criar o elemento na fase da vista ativa.");
        }

        /// <summary>Falso quando o elemento não aceita a fase. Sem fase a aplicar, ou no elemento que não tem fase, não muda
        /// nada.</summary>
        internal static bool AplicarFase(Element novo, ElementId fase)
        {
            if (fase == null || fase == ElementId.InvalidElementId || !novo.HasPhases() || novo.CreatedPhaseId == fase) return true;
            if (!novo.ArePhasesModifiable() || !novo.IsPhaseCreatedValid(fase)) return false;
            novo.CreatedPhaseId = fase;
            return true;
        }

        /// <summary>Gira em torno do eixo que passa pelo pivô; positivo é anti-horário visto da ponta do eixo.</summary>
        internal static void Girar(Document d, ElementId id, Ponto pivoMm, Ponto eixo, double radianos) =>
            Girar(d, new[] { id }, pivoMm, eixo, radianos);

        /// <summary>Gira o conjunto de uma vez, como um corpo só.</summary>
        internal static void Girar(Document d, ICollection<ElementId> ids, Ponto pivoMm, Ponto eixo, double radianos)
        {
            RecusarFixados(d, ids);
            ElementTransformUtils.RotateElements(d, ids, Line.CreateUnbound(pivoMm.EmPes(), new XYZ(eixo.X, eixo.Y, eixo.Z)), radianos);
        }

        /// <summary>Mesmo DN liga direto; DN diferente insere a redução pela regra do tipo. Falta de tubo ou de regra vira
        /// recusa, para o comando avisar e reverter.</summary>
        internal static ElementId Ligar(Document d, Connector a, Connector b)
        {
            double dnA = Unidades.DnMm(a), dnB = Unidades.DnMm(b);
            if (Math.Abs(dnA - dnB) <= TracadoRamal.ToleranciaDeDnMm)
            {
                if (!a.IsConnectedTo(b)) a.ConnectTo(b);
                return ElementId.InvalidElementId;
            }
            // O Revit exige que o primeiro conector da redução seja de um tubo.
            if (!(a.Owner is MEPCurve)) (a, b) = (b, a);
            if (!(a.Owner is MEPCurve)) throw new InvalidOperationException(
                $"As portas dos acessórios medem {dnA:0.##} e {dnB:0.##} mm. Confira as bitolas nominais das famílias ou selecione um adaptador compatível.");
            try { return d.Create.NewTransitionFitting(a, b).Id; }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex) when (ex is Autodesk.Revit.Exceptions.InvalidOperationException
                || ex is Autodesk.Revit.Exceptions.ArgumentException)
            {
                throw new InvalidOperationException("O tipo do tubo não tem regra de redução para ligar esses diâmetros.");
            }
        }

        internal static void ConferirLigacao(Document d, Element fixo, int portaFixa, Element movel, int portaMovel,
            ElementId reducao, bool exigirDiretaAlinhada)
        {
            Connector a = ConectoresRevit.DoRevit(fixo, portaFixa);
            Connector b = ConectoresRevit.DoRevit(movel, portaMovel);
            if (a != null && b != null && a.IsConnected && b.IsConnected)
            {
                if (exigirDiretaAlinhada)
                {
                    if (a.IsConnectedTo(b) && ConectoresRevit.AlinhadosParaLigacao(a, b)) return;
                }
                else if (reducao != ElementId.InvalidElementId)
                {
                    if (Atravessa(d.GetElement(reducao), a, b)) return;
                }
                else
                {
                    if (a.IsConnectedTo(b)) return;
                    // ConnectTo pode criar automaticamente uma conexão entre as pontas que antes estavam livres.
                    foreach (Connector vizinha in a.AllRefs)
                        if (vizinha.ConnectorType == ConnectorType.End &&
                            vizinha.Owner.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_PipeFitting &&
                            Atravessa(vizinha.Owner, a, b)) return;
                }
            }
            throw new InvalidOperationException("O Revit não confirmou a ligação física das duas portas. A operação foi revertida.");
        }

        private static bool Atravessa(Element peca, Connector a, Connector b)
        {
            var pontas = ConectoresRevit.Pontas(peca).ToList();
            return pontas.Any(x => x.IsConnectedTo(a)) && pontas.Any(x => x.IsConnectedTo(b));
        }

        internal static void Desligar(Connector a, Connector b)
        {
            if (a.IsConnectedTo(b)) a.DisconnectFrom(b);
        }

        internal static void RecusarFixados(Document d, IEnumerable<ElementId> ids)
        {
            var fixados = ids.Where(id => d.GetElement(id)?.Pinned == true).Select(id => id.ToString()).ToList();
            if (fixados.Count > 0)
                throw new InvalidOperationException(fixados.Count == 1 ? $"O elemento {fixados[0]} está fixado. Desafixe e tente de novo."
                    : $"Os elementos {Enumeracao.Texto(fixados)} estão fixados. Desafixe-os e tente de novo.");
        }
    }
}
