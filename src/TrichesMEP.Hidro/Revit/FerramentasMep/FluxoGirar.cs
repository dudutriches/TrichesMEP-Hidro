using System;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Fluxo do Girar conexão: gira em torno da única ponta ligada, somando à posição atual.</summary>
    internal static class FluxoGirar
    {
        /// <summary>Usa a conexão pré-selecionada, se houver uma só, ou pede uma. Positivo é anti-horário na tela da vista
        /// ativa; com a vista paralela ao eixo, vale visto da ponta do conector ligado.</summary>
        internal static void Executar(UIDocument ui, double graus)
        {
            Document d = ui.Document;
            var filtro = new FiltroConexao(d);
            var pre = SelecaoMep.PreSelecao(ui).Where(filtro.AllowElement).ToList();
            Element conexao = pre.Count == 1 ? pre[0]
                : SelecaoMep.Pedir(ui, filtro, "Escolha a conexão a girar");

            EixoDeGiro eixo = GiroDeConexao.Eixo(ConectoresRevit.Ler(conexao));
            if (eixo.Motivo != MotivoSemEixo.Nenhum) throw new InvalidOperationException(GiroDeConexao.Texto(eixo.Motivo));
            XYZ vista = ui.ActiveView.ViewDirection;
            Ponto direcao = GiroDeConexao.OrientarPelaVista(eixo.Direcao, new Ponto(vista.X, vista.Y, vista.Z));
            string nome = "Girar " + graus.ToString("0.###", CultureInfo.InvariantCulture) + "°";
            Log.Info(nome + ": conexão " + conexao.Id.IntegerValue + ".");
            OperacoesMep.EmTransacao(d, nome, () => OperacoesMep.Girar(d, conexao.Id, eixo.OrigemMm, direcao, graus * Math.PI / 180));
            // Selecionada, a conexão recebe o próximo giro sem outro clique nela.
            if (pre.Count == 0) ui.Selection.SetElementIds(new[] { conexao.Id });
        }

        /// <summary>Conexões e acessórios de tubulação com conector de tubulação; aparelhos e equipamentos ficam de fora.</summary>
        private sealed class FiltroConexao : ISelectionFilter
        {
            private readonly FiltroMep _mep;

            internal FiltroConexao(Document d) { _mep = new FiltroMep(d); }

            public bool AllowElement(Element elemento) =>
                elemento.Category?.Id.IntegerValue is int c
                && (c == (int)BuiltInCategory.OST_PipeFitting || c == (int)BuiltInCategory.OST_PipeAccessory)
                && _mep.AllowElement(elemento);

            public bool AllowReference(Reference referencia, XYZ ponto) => false;
        }
    }
}
