using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class AparelhosDaUltimaPrevia
    {
        private static AparelhosDaUltimaPrevia _ultima;
        private static bool _observando;
        private readonly Document _doc;
        private readonly int _vista, _escala, _largura, _altura;
        private readonly DisplayStyle _estilo;
        private readonly ViewDetailLevel _detalhe;
        private readonly int[] _aparelhos, _selecao;
        private readonly XYZ[] _camera;
        private IReadOnlyDictionary<int,GeometriaVisualFamilia> _geometrias;

        private AparelhosDaUltimaPrevia(View vista,UIView janela,int[] aparelhos,int[] selecionados)
        {
            _doc = vista.Document;
            _vista = vista.Id.IntegerValue;
            _escala = vista.Scale;
            _detalhe = vista.DetailLevel;
            _estilo = vista.DisplayStyle;
            var area = janela.GetWindowRectangle();
            _largura = area.Right-area.Left;
            _altura = area.Bottom-area.Top;
            _camera = janela.GetZoomCorners().Concat(new[]{vista.Origin,vista.ViewDirection,vista.UpDirection}).ToArray();
            _aparelhos = aparelhos;
            _selecao = selecionados;
        }

        private bool MesmaCena(AparelhosDaUltimaPrevia outra) => outra != null && _doc.Equals(outra._doc) &&
            _vista == outra._vista && _escala == outra._escala && _detalhe == outra._detalhe && _estilo == outra._estilo &&
            _largura == outra._largura && _altura == outra._altura && _aparelhos.SequenceEqual(outra._aparelhos) &&
            _selecao.SequenceEqual(outra._selecao) && _camera.Length == outra._camera.Length &&
            _camera.Zip(outra._camera,(a,b) => a.DistanceTo(b)).All(distancia => distancia <= 1e-10);

        private static AparelhosDaUltimaPrevia Cena(UIDocument ui,View vista,int[] aparelhos,IEnumerable<int> destinos)
        {
            if (ui.Document.IsModifiable) return null;
            var janela = ui.GetOpenUIViews().FirstOrDefault(v => v.ViewId == vista.Id);
            var modos = vista.TemporaryViewModes;
            // O exportador respeita os estados temporários de visibilidade e a câmera em perspectiva.
            // Nesses casos, a representação depende de estado interativo adicional da vista.
            if (janela == null || modos == null || vista is View3D v3 && v3.IsPerspective ||
                Enum.GetValues(typeof(TemporaryViewMode)).Cast<TemporaryViewMode>().Any(m => modos.IsModeAvailable(m) && modos.IsModeActive(m)) ||
                !string.IsNullOrEmpty(modos.CustomTitle))
                return null;
            int[] selecionados = ui.Selection.GetElementIds().Select(id => id.IntegerValue).Concat(destinos).Distinct().OrderBy(id => id).ToArray();
            return new AparelhosDaUltimaPrevia(vista,janela,aparelhos,selecionados);
        }

        internal static IReadOnlyDictionary<int,GeometriaVisualFamilia> Capturar(UIApplication app,View vista,IEnumerable<int> ids,IEnumerable<int> destinos)
        {
            var aparelhos = ids.Distinct().OrderBy(id => id).ToArray();
            AparelhosDaUltimaPrevia nova;
            try { nova = Cena(app.ActiveUIDocument,vista,aparelhos,destinos); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { nova = null; }
            if (nova == null)
            {
                _ultima = null;
                return GeometriaVisualFamilia.Capturar(vista.Document,vista,aparelhos);
            }
            if (nova.MesmaCena(_ultima)) return _ultima._geometrias;
            if (!_observando)
            {
                app.Application.DocumentChanged += (s,e) => {
                    if (!SessaoImplantacao.Ensaiando(e.GetDocument())) _ultima = null;
                };
                app.Application.DocumentClosing += (s,e) => _ultima = null;
                app.ViewActivated += (s,e) => _ultima = null;
                _observando = true;
            }
            _ultima = null;
            nova._geometrias = GeometriaVisualFamilia.Capturar(vista.Document,vista,aparelhos);
            _ultima = nova;
            return nova._geometrias;
        }
    }
}
