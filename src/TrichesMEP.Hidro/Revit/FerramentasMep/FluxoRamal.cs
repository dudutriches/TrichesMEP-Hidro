using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal enum OperacaoDeRamal { Te, Aparar, Alinhar }

    internal static class FluxoRamal
    {
        internal static void Executar(UIDocument ui, OperacaoDeRamal operacao, bool comDeclividade)
        {
            bool aparar = operacao == OperacaoDeRamal.Aparar;
            var principal = SelecaoMep.PedirTrecho(ui, aparar ? "Clique na parte do tubo principal que deseja manter" : "Escolha o tubo principal",
                null, aparar);
            bool escolherLado = operacao != OperacaoDeRamal.Alinhar;
            var ramal = SelecaoMep.PedirTrecho(ui, escolherLado ? "Clique na parte do ramal que deseja manter" : "Escolha o ramal a alinhar",
                principal.Tubo.Id, escolherLado);
            Aplicar(principal.Tubo, principal.Ponto, ramal.Tubo, ramal.Ponto, operacao, comDeclividade);
        }

        internal static void Aplicar(Pipe principal, XYZ cliquePrincipal, Pipe ramal, XYZ cliqueRamal,
            OperacaoDeRamal operacao, bool comDeclividade)
        {
            if (!principal.Document.Equals(ramal.Document) || principal.Id == ramal.Id)
                throw new InvalidOperationException("Escolha dois tubos diferentes do mesmo modelo.");
            if (ramal.Pinned || (operacao != OperacaoDeRamal.Alinhar && principal.Pinned))
                throw new InvalidOperationException("Desafixe o tubo que precisa ser alterado.");
            if (ramal.GroupId != ElementId.InvalidElementId ||
                (operacao != OperacaoDeRamal.Alinhar && principal.GroupId != ElementId.InvalidElementId))
                throw new InvalidOperationException("O tubo que precisa ser alterado pertence a um grupo.");
            string titulo = Titulo(operacao, comDeclividade);
            // Como no plugin de referência, a única ponta já ligada do ramal prevalece sobre o clique na escolha da parte a manter.
            var ligadas = ConectoresRevit.Pontas(ramal).Where(c => c.IsConnected).ToList();
            if (operacao != OperacaoDeRamal.Alinhar && ligadas.Count == 1) cliqueRamal = ligadas[0].Origin;
            // O Tê e o Aparar já recusam pela boca ocupada; o Alinhar não tem boca e arrastaria a rede dos dois lados.
            if (operacao == OperacaoDeRamal.Alinhar && ligadas.Count > 1)
                throw new InvalidOperationException("O ramal está com as duas pontas ligadas. Desconecte uma delas antes de alinhar.");
            if (operacao == OperacaoDeRamal.Te)
            {
                FluxoTe.Aplicar(principal, cliquePrincipal, ramal, cliqueRamal, comDeclividade, titulo);
                return;
            }
            OperacoesMep.EmTransacao(principal.Document, titulo, () =>
            {
                switch (operacao)
                {
                    case OperacaoDeRamal.Aparar: FluxoApararRamal.Aplicar(principal, cliquePrincipal, ramal, cliqueRamal, comDeclividade); break;
                    case OperacaoDeRamal.Alinhar: FluxoAlinharRamal.Aplicar(principal, cliquePrincipal, ramal, cliqueRamal, comDeclividade); break;
                    default: throw new ArgumentOutOfRangeException(nameof(operacao));
                }
            });
        }

        internal static string Titulo(OperacaoDeRamal operacao, bool comDeclividade)
        {
            string nome = operacao == OperacaoDeRamal.Te ? "Tê" :
                operacao == OperacaoDeRamal.Aparar ? "Aparar ramal" : "Alinhar ramal";
            return comDeclividade ? nome + " com declividade" : nome;
        }
    }
}
