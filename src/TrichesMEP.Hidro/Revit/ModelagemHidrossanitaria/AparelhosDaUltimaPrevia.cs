using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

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
        private readonly int[] _aparelhos, _selecao, _destinos;
        private readonly XYZ[] _camera;
        private IReadOnlyDictionary<int,GeometriaVisualFamilia> _geometrias;
        private readonly List<(ImplantacaoSanitaria Opcao, MontagemVisualDaPrevia Montagem)> _montagens =
            new List<(ImplantacaoSanitaria, MontagemVisualDaPrevia)>();

        internal static AparelhosDaUltimaPrevia DaCaptura(IReadOnlyDictionary<int,GeometriaVisualFamilia> familias) =>
            _ultima != null && ReferenceEquals(_ultima._geometrias, familias) ? _ultima : null;

        internal MontagemVisualDaPrevia MontagemAnterior(ImplantacaoSanitaria opcao)
        {
            if (this != _ultima || opcao.Rede.DestinosAtendidos.Any(d => DerivacaoNaPrumada.Consultar(d, out _))) return null;
            return _montagens.FirstOrDefault(m => MesmaMontagem(m.Opcao, opcao)).Montagem;
        }

        private static bool MesmaMontagem(ImplantacaoSanitaria a, ImplantacaoSanitaria b) =>
            a.Posicoes.Count == b.Posicoes.Count && a.Rede.Trechos.Count == b.Rede.Trechos.Count &&
            a.Rede.QuedaFaltanteMm == b.Rede.QuedaFaltanteMm && a.Rede.DestinosSelecionados.Count == b.Rede.DestinosSelecionados.Count &&
            a.Pecas.Select(p => p.Id).SequenceEqual(b.Pecas.Select(p => p.Id)) &&
            a.Posicoes.Zip(b.Posicoes,(p,q) => p.Id == q.Id && p.CentroOriginalMm.Equals(q.CentroOriginalMm) &&
                p.CentroPropostoMm.Equals(q.CentroPropostoMm) && p.RotacaoGraus == q.RotacaoGraus).All(iguais => iguais) &&
            a.Rede.DestinosSelecionados.Zip(b.Rede.DestinosSelecionados,(p,q) => p.ElementoId == q.ElementoId && p.ConectorId == q.ConectorId &&
                p.Rede == q.Rede && p.PontoMm.Equals(q.PontoMm) && p.DirecaoExterna.Equals(q.DirecaoExterna) && p.DnMm == q.DnMm).All(iguais => iguais) &&
            a.Rede.Trechos.Zip(b.Rede.Trechos,(p,q) => p.Tipo == q.Tipo && p.PecaId == q.PecaId && p.InicioMm.Equals(q.InicioMm) &&
                p.FimMm.Equals(q.FimMm) && p.DnMm == q.DnMm && p.Uhc == q.Uhc &&
                p.SaidaVentilacao == q.SaidaVentilacao).All(iguais => iguais);

        internal bool Corresponde(UIDocument ui)
        {
            try { return this == _ultima && MesmaCena(Cena(ui, ui.ActiveGraphicalView, _aparelhos, _destinos, _selecao)); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { return false; }
        }

        internal void GuardarMontagem(ImplantacaoSanitaria opcao, MontagemVisualDaPrevia montagem)
        {
            if (this != _ultima || opcao.Rede.DestinosAtendidos.Any(d => DerivacaoNaPrumada.Consultar(d, out _))) return;
            if (_montagens.Count == 4) _montagens.RemoveAt(0);
            _montagens.Add((opcao, montagem));
        }

        private AparelhosDaUltimaPrevia(View vista,UIView janela,int[] aparelhos,int[] selecionados,int[] destinos)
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
            _destinos = destinos;
        }

        private bool MesmaCena(AparelhosDaUltimaPrevia outra) => outra != null && _doc.Equals(outra._doc) &&
            _vista == outra._vista && _escala == outra._escala && _detalhe == outra._detalhe && _estilo == outra._estilo &&
            _largura == outra._largura && _altura == outra._altura && _aparelhos.SequenceEqual(outra._aparelhos) &&
            _selecao.SequenceEqual(outra._selecao) && _destinos.SequenceEqual(outra._destinos) && _camera.Length == outra._camera.Length &&
            _camera.Zip(outra._camera,(a,b) => a.DistanceTo(b)).All(distancia => distancia <= 1e-10);

        private static AparelhosDaUltimaPrevia Cena(UIDocument ui,View vista,int[] aparelhos,int[] destinos,int[] selecaoNaAbertura)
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
            var naVista = ui.Selection.GetElementIds();
            // A barra limpa sua própria seleção após o primeiro desenho para evitar o realce azul.
            var ativos = naVista.Count == 0 && selecaoNaAbertura != null ? selecaoNaAbertura : naVista.Select(id => id.IntegerValue);
            var selecionados = ativos.Concat(destinos).Distinct().OrderBy(id => id).ToArray();
            return new AparelhosDaUltimaPrevia(vista,janela,aparelhos,selecionados,destinos);
        }

        internal static IReadOnlyDictionary<int,GeometriaVisualFamilia> Capturar(UIApplication app,View vista,IEnumerable<int> ids,IEnumerable<int> destinos)
            => CapturarNaSessao(app,vista,ids,destinos,null);

        internal static IReadOnlyDictionary<int,GeometriaVisualFamilia> CapturarNaSessao(UIApplication app,View vista,IEnumerable<int> ids,IEnumerable<int> destinos,int[] selecaoNaAbertura)
        {
            var aparelhos = ids.Distinct().OrderBy(id => id).ToArray();
            AparelhosDaUltimaPrevia nova;
            try { nova = Cena(app.ActiveUIDocument,vista,aparelhos,destinos.Distinct().OrderBy(id=>id).ToArray(),selecaoNaAbertura); }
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
