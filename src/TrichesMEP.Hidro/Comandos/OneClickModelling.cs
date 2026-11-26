using System;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Comandos
{
    [Transaction(TransactionMode.Manual)]
    public sealed class OneClickModelling : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                return Executar(commandData.Application);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (System.OperationCanceledException) { return Result.Cancelled; }
            catch (ArgumentException ex)
            {
                Dialogos.Aviso(ex.Message);
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                Log.Erro("One Click Modelling: falha ao gerar a prévia.", ex);
                message = "One Click Modelling: " + ex.Message;
                return Result.Failed;
            }
        }

        public static Result Executar(UIApplication app)
        {
            UIDocument ui = app.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument)
                throw new ArgumentException("Abra um projeto para selecionar as peças.");
            SessaoImplantacao.Atual?.Dispose();

            var selecaoAnterior = ui.Selection.GetElementIds().ToList();
            DicaTracadoRamal guia = null;
            // O tutorial é só um cartão sobre a vista: se ele falhar, o comando segue pela barra de status do Revit.
            void Passo(string texto)
            {
                try
                {
                    if (texto == null) { guia?.Ocultar(); return; }
                    if (guia == null) guia =new DicaTracadoRamal(app.MainWindowHandle);
                    guia.MostrarNoTopo(texto, SessaoTracadoRamal.AreaDaVista(ui, ui.ActiveGraphicalView.Id));
                }
                catch (Exception) { }
            }
            try { return SelecionarEIniciar(app, ui, selecaoAnterior, Passo); }
            catch
            {
                ui.Selection.SetElementIds(selecaoAnterior);
                throw;
            }
            finally { guia?.Close(); }
        }

        private static Result SelecionarEIniciar(UIApplication app, UIDocument ui,
            System.Collections.Generic.List<ElementId> selecaoAnterior, Action<string> passo)
        {
            var ids = selecaoAnterior;
            var filtro = new Filtro();
            if (ids.Select(ui.Document.GetElement).Count(e => filtro.AllowElement(e) && !DestinosDeDescarga.AceitaElemento(e)) < 2)
            {
                var iniciais = ids.Select(ui.Document.GetElement).Where(filtro.AllowElement)
                    .Select(e => new Reference(e)).ToList();
                passo("Passo 1 de 2 · Selecione os aparelhos a interligar e clique em Concluir.");
                ids =ui.Selection.PickObjects(ObjectType.Element, filtro,
                    "Selecione duas ou mais peças e clique em Concluir para indicar a saída. Você também pode incluir um destino por rede.", iniciais)
                    .Select(r => r.ElementId).ToList();
                passo(null);
            }
            var destinos = ids.Select(ui.Document.GetElement).Where(DestinosDeDescarga.AceitaElemento).ToList();
            var selecao = ColetorPecasSanitarias.LerSelecaoComBocas(ui.Document,
                ids.Where(id => filtro.AllowElement(ui.Document.GetElement(id))).Except(destinos.Select(e => e.Id)),
                (nome, opcoes) => JanelaUsoPeca.Escolher(app.MainWindowHandle, nome, opcoes),
                (nome, bocas) => JanelaUsoPeca.EscolherBoca(app.MainWindowHandle, nome, bocas));
            int EscolherBoca(string nome, string[] bocas) => JanelaUsoPeca.EscolherDestino(app.MainWindowHandle, nome, bocas);
            destinos = destinos.Where(ConfirmarDestinoSeDescargaDaBacia).ToList();
            string descricaoRumo = null;
            if (destinos.Count > 0)
                selecao.Contexto.Destinos = DestinosDeDescarga.Ler(ui.Document, destinos, selecao.Descargas, EscolherBoca);
            else
            {
                var saidas = selecao.Descargas.Select(p => p.SaidaMm.EmPes()).ToArray();
                if (saidas.Length < 2) throw new ArgumentException("Selecione pelo menos duas peças com saída identificada.");
                var centro = new XYZ(saidas.Average(p => p.X), saidas.Average(p => p.Y), saidas.Average(p => p.Z));
                string aviso = null;
                while (true)
                {
                    passo((aviso == null ? "" : aviso + "\n") +
                        "Passo 2 de 2 · Clique em um tubo de queda, em um coletor ou em um ponto da planta para indicar o sentido do fluxo.");
                    var ponto =IndicacaoSaida.Escolher(ui, centro, out var elemento, aviso);
                    if (elemento != null)
                    {
                        try { selecao.Contexto.Destinos = DestinosDeDescarga.LerIndicacao(ui.Document, elemento, ponto, selecao.Descargas, EscolherBoca); }
                        catch (ArgumentException erro) { aviso = erro.Message; continue; }
                    }
                    else
                    {
                        var rumo = new XYZ(ponto.X - centro.X, ponto.Y - centro.Y, 0);
                        if (rumo.GetLength() < 1.0 / 304.8)
                        { aviso = "Clique mais longe do centro das peças para definir o sentido."; continue; }
                        var indicado = rumo.Normalize().SemUnidade();
                        var efetivo = PlanejadorSanitario.RumoDeMontagem(selecao.Descargas, indicado, out bool gradesDiferentes);
                        selecao.Contexto.DirecaoSaidaPreferida = efetivo;
                        double angulo = Math.Atan2(efetivo.Y, efetivo.X);
                        double ajuste = Math.Abs(Math.Atan2(indicado.X * efetivo.Y - indicado.Y * efetivo.X,
                            indicado.X * efetivo.X + indicado.Y * efetivo.Y)) * 180 / Math.PI;
                        double azimute = (Math.Round(angulo * 180 / Math.PI, 1) + 360) % 360;
                        descricaoRumo = $"Saída a {azimute:0.#}° de +X · ajuste ao clique {ajuste:0.#}°";
                        if (gradesDiferentes) descricaoRumo += " · bocas com orientações distintas";
                    }
                    break;
                }
            }
            SessaoImplantacao.IniciarComRumo(app, DestinosVentilacao.NoModelo(ui.Document, selecao.Descargas, selecao.Contexto),
                selecaoAnterior, descricaoRumo);
            return Result.Succeeded;
        }

        private static bool ConfirmarDestinoSeDescargaDaBacia(Element destino)
        {
            var bacia = DestinosDeDescarga.BaciaLigadaPelaSaida(destino);
            if (bacia == null) return true;

            using (var dialogo = new TaskDialog("One Click Modelling"))
            {
                dialogo.Id = "TrichesMEP_OneClick_ConfirmarDescargaBacia";
                dialogo.TitleAutoPrefix = false;
                dialogo.MainInstruction = $"Usar o tubo {destino.Id} como destino da rede?";
                dialogo.MainContent = $"Este tubo está ligado diretamente à saída de esgoto da bacia {bacia.Id}.";
                dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Ignorar este tubo",
                    "Manter os demais destinos selecionados ou indicar a saída no próximo passo.");
                dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Usar este tubo como destino");
                dialogo.CommonButtons = TaskDialogCommonButtons.Cancel;
                dialogo.DefaultButton = TaskDialogResult.CommandLink1;
                switch (dialogo.Show())
                {
                    case TaskDialogResult.CommandLink1: return false;
                    case TaskDialogResult.CommandLink2: return true;
                    default: throw new System.OperationCanceledException();
                }
            }
        }

        private sealed class Filtro : ISelectionFilter
        {
            public bool AllowElement(Element e) => DestinosDeDescarga.AceitaElemento(e) || ColetorPecasSanitarias.AceitaCategoria(e);
            public bool AllowReference(Reference reference, XYZ position) => false;
        }
    }
}
