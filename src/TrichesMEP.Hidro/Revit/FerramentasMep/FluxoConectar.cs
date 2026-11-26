using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Fluxos do Conectar (simples, alinhar e cadeias) e do Alinhar 3D. Recusas saem como InvalidOperationException,
    /// que a <c>ExecucaoDeFerramenta</c> transforma em aviso; tudo que altera o modelo roda numa transação só.</summary>
    internal static class FluxoConectar
    {
        /// <summary>Fixo e móvel pedidos um a um. Os pré-selecionados acompanham o móvel. Sem <paramref name="ligar"/>
        /// (Alinhar 3D) só leva o conector do móvel até o do fixo.</summary>
        internal static void Executar(UIDocument ui, bool alinhar, bool ligar)
        {
            Document d = ui.Document;
            string nome = !ligar ? "Alinhar 3D" : alinhar ? "Conectar e alinhar" : "Conectar";
            var juntos = SelecaoMep.PreSelecao(ui);
            Element fixo = SelecaoMep.Pedir(ui, "Escolha o elemento fixo");
            Element movel = SelecaoMep.Pedir(ui, "Escolha o elemento que vai se mover");
            string recusa = ValidacaoDeEscolha.DoisElementos(fixo.Id.IntegerValue, movel.Id.IntegerValue);
            if (recusa != null) throw new InvalidOperationException(recusa);

            var resultado = EscolhaDePar.Escolher(ConectoresRevit.Ler(fixo), ConectoresRevit.Ler(movel), ToleranciaMep.Graus(d),
                exigirOpostos: !alinhar && ligar);
            ParDeConectores par = resultado.Par ?? throw new InvalidOperationException(Texto(resultado.Motivo));
            Log.Info(nome + ": par " + fixo.Id.IntegerValue + "/" + par.Fixo.Id + " e " + movel.Id.IntegerValue + "/" + par.Movel.Id +
                ", distância " + par.DistanciaMm.ToString("0.#", CultureInfo.InvariantCulture) + " mm.");

            // O fixo nunca anda, mesmo pré-selecionado.
            var grupo = new HashSet<ElementId>(juntos.Select(e => e.Id)) { movel.Id };
            grupo.Remove(fixo.Id);
            EmTransacao(d, nome, () =>
            {
                if (alinhar) Girar(d, grupo, MovimentoMep.ParaOpor(par));
                OperacoesMep.Mover(d, grupo, MovimentoMep.Translacao(par));
                if (ligar) Ligar(d, fixo, par.Fixo.Id, movel, par.Movel.Id);
            });
        }

        /// <summary>Usa a pré-seleção com dois ou mais elementos, ou pede a seleção; depois o fixo, entre eles. Liga os
        /// demais pela ordem de <see cref="CadeiaMep.Planejar"/>; quem fica sem par válido não se move.</summary>
        internal static void Cadeia(UIDocument ui, bool alinhar)
        {
            Document d = ui.Document;
            string nome = alinhar ? "Conectar e alinhar em cadeia" : "Conectar em cadeia";
            var selecionados = SelecaoMep.PreSelecao(ui);
            if (selecionados.Count < 2) selecionados = SelecaoMep.PedirVarios(ui, "Selecione os elementos da cadeia e clique em Concluir");
            if (selecionados.Count < 2) throw new InvalidOperationException("Selecione dois ou mais elementos para ligar em cadeia.");
            ui.Selection.SetElementIds(selecionados.Select(e => e.Id).ToList());
            var ids = new HashSet<int>(selecionados.Select(e => e.Id.IntegerValue));
            Element fixo = d.GetElement(ui.Selection.PickObject(ObjectType.Element, new FiltroEntre(ids),
                "Escolha, entre os selecionados, o elemento fixo"));

            var outros = selecionados.Where(e => e.Id != fixo.Id).Select(e => new ElementoMep(e.Id.IntegerValue, ConectoresRevit.Ler(e))).ToList();
            var passos = CadeiaMep.Planejar(new ElementoMep(fixo.Id.IntegerValue, ConectoresRevit.Ler(fixo)), outros,
                ToleranciaMep.Graus(d), alinhar);
            if (passos.Count == 0) throw new InvalidOperationException("Nenhum elemento tem par de conectores livre para ligar à cadeia.");
            Log.Info(nome + ": " + passos.Count + " de " + outros.Count + " elementos ligados; ordem " +
                string.Join(", ", passos.Select(p => p.IdElemento)) + ".");

            EmTransacao(d, nome, () =>
            {
                foreach (var passo in passos)
                {
                    var id = new ElementId(passo.IdElemento);
                    if (passo.Rotacao != null) Girar(d, new[] { id }, passo.Rotacao);
                    OperacoesMep.Mover(d, new[] { id }, passo.TranslacaoMm);
                    Ligar(d, d.GetElement(new ElementId(passo.IdElementoFixo)), passo.Par.Fixo.Id, d.GetElement(id), passo.Par.Movel.Id);
                }
            });
        }

        private static string Texto(MotivoSemPar motivo) =>
            motivo == MotivoSemPar.MauAlinhamento ? "Os conectores não estão alinhados. Use Conectar e alinhar." :
            motivo == MotivoSemPar.DominioOuFormaDiferente ? "Os elementos têm conectores de tipos diferentes." :
            "Não há conectores livres para ligar.";

        private static void Girar(Document d, ICollection<ElementId> ids, Rotacao r)
        {
            if (Math.Abs(r.Radianos) > 1e-9) OperacoesMep.Girar(d, ids, r.PivoMm, r.Eixo, r.Radianos);
        }

        /// <summary>Regenera antes, para os conectores já estarem na posição nova.</summary>
        private static void Ligar(Document d, Element fixo, int conectorFixo, Element movel, int conectorMovel)
        {
            d.Regenerate();
            OperacoesMep.Ligar(d, ConectoresRevit.DoRevit(fixo, conectorFixo), ConectoresRevit.DoRevit(movel, conectorMovel));
        }

        private static void EmTransacao(Document d, string nome, Action corpo)
        {
            using (var tx = new Transaction(d, nome))
            {
                if (tx.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não abriu a transação.");
                var falhas = new MontadorRamal.ErrosMontagem();
                tx.SetFailureHandlingOptions(tx.GetFailureHandlingOptions().SetClearAfterRollback(true)
                    .SetFailuresPreprocessor(falhas).SetForcedModalHandling(true));
                corpo(); // uma exceção aqui sai sem Commit, e o Dispose reverte
                if (tx.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException(falhas.Mensagem ?? "O Revit reverteu a operação.");
            }
        }

        /// <summary>Restringe o pedido do fixo aos elementos da cadeia.</summary>
        private sealed class FiltroEntre : ISelectionFilter
        {
            private readonly HashSet<int> _ids;

            internal FiltroEntre(HashSet<int> ids) { _ids = ids; }

            public bool AllowElement(Element elemento) => elemento != null && _ids.Contains(elemento.Id.IntegerValue);

            public bool AllowReference(Reference referencia, XYZ ponto) => false;
        }
    }
}
