using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class JanelaDaVista
    {
        internal static UIView Obter(UIDocument ui, ElementId vistaId) =>
            ui.GetOpenUIViews().First(v => v.ViewId == vistaId);

        internal static AreaViewportRamal Area(UIDocument ui, ElementId vistaId) => Area(Obter(ui, vistaId));

        internal static AreaViewportRamal Area(UIView janela)
        {
            var r = janela.GetWindowRectangle();
            return new AreaViewportRamal { Esquerda = r.Left, Topo = r.Top, Direita = r.Right, Base = r.Bottom };
        }

        internal static QuadroCursorRamal CapturarCamera(UIView janela, View vista)
        {
            var area = Area(janela);
            var cantos = janela.GetZoomCorners();
            return new QuadroCursorRamal(area.Esquerda, area.Topo, area.Direita, area.Base,
                cantos[0].EmMm(), cantos[1].EmMm(), vista.RightDirection.SemUnidade(), vista.UpDirection.SemUnidade());
        }
    }
}
