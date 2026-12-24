using System;
using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.Shafts;

namespace TrichesMEP.Hidro.Comandos
{
    /// <summary>Dois cliques ligam a ponta livre de um tubo de ventilação à prumada: o tubo, depois a prumada. Enter troca
    /// o L da última ligação, outro clique começa a próxima, Esc encerra. Em planta ou em 3D ortográfica.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ConectarPrumada : IExternalCommand
    {
        private const string Titulo = "Conectar prumada";
        private const string InstrucaoDoTubo = "Clique no tubo de ventilação, perto da ponta livre. " +
            "Enter troca o L da última ligação. Esc encerra.";
        private const string InstrucaoDaPrumada = "Clique na prumada de ventilação. Esc encerra.";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            // A última ligação fica num grupo aberto até o próximo clique, para o Enter poder desfazê-la e montar o outro L.
            TransactionGroup grupo = null;
            try
            {
                UIApplication aplicacao = commandData.Application;
                UIDocument ui = aplicacao.ActiveUIDocument;
                View vista = ui?.ActiveGraphicalView;
                if (!(vista is ViewPlan) && !(vista is View3D v3 && !v3.IsPerspective))
                {
                    Dialogos.Aviso("Use o Conectar Prumada em planta ou em vista 3D ortográfica.");
                    return Result.Cancelled;
                }
                // O hook de uma sessão aberta tomaria o Esc em que o EnterNaSelecao transforma o Enter.
                SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false);
                SessaoTracadoRamal.EncerrarSeAtiva();
                SessaoShafts.EncerrarSeAtiva();
                if (!JanelaAlturaJuncao.Escolher(aplicacao.MainWindowHandle, out double alturaMm)) return Result.Cancelled;
                Document doc = ui.Document;
                ConexaoMontada atual = null;
                // Retomada: o que remonta a ligação depois do RollBack.
                ElementId idTubo = null, idPrumada = null;
                XYZ clique = null;
                ConexaoMontada Montar(int forma) => MontadorConexaoPrumada.Montar(doc, (Pipe)doc.GetElement(idTubo), clique,
                    vista, (Pipe)doc.GetElement(idPrumada), alturaMm, forma);
                try
                {
                    using (var teclas = new EnterNaSelecao(aplicacao.MainWindowHandle, JanelaDaVista.Area(ui, vista.Id)))
                        while (true)
                        {
                            string instrucao = InstrucaoDoTubo;
                            if (atual != null)
                                instrucao += $" Última: junção a {Metros(atual.AlturaMm)} m de {atual.Piso}." +
                                    (atual.Subiu ? $" (subiu de {Metros(alturaMm)} m)" : "");
                            Reference escolha;
                            teclas.Rearmar();
                            try { escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroDeVentilacao(false), instrucao); }
                            catch (Autodesk.Revit.Exceptions.OperationCanceledException) when (teclas.PediuTroca)
                            {
                                // Enter antes da primeira ligação não tem o que trocar: a seleção só recomeça.
                                if (atual == null) continue;
                                if (atual.QuantasFormas < 2)
                                {
                                    Dialogos.Aviso("Só um L cabe até esta prumada.");
                                    continue;
                                }
                                Reverter(ref grupo);
                                grupo = Abrir(doc);
                                try { atual = Montar((atual.Forma + 1) % atual.QuantasFormas); }
                                catch (RecusaVentilacao outra)
                                {
                                    Log.Info("Conectar Prumada: o outro L foi recusado: " + outra.Message);
                                    string motivo = "O outro L foi recusado: " + outra.Message;
                                    try { atual = Montar(atual.Forma); }
                                    catch (RecusaVentilacao ex)
                                    {
                                        // Nem o L de antes monta mais: a ligação é esquecida, e o aviso diz por quê.
                                        Log.Info("Conectar Prumada: o L anterior não remontou: " + ex.Message);
                                        Reverter(ref grupo);
                                        atual = null;
                                        motivo += Environment.NewLine + "A ligação não pôde ser remontada e foi desfeita: " + ex.Message;
                                    }
                                    Dialogos.Aviso(motivo);
                                }
                                continue;
                            }
                            // O clique começa uma ligação nova: a anterior fica de vez no modelo.
                            Assimilar(ref grupo);
                            atual = null;
                            if (VistaMudou(ui, vista)) return Result.Succeeded;
                            idTubo = escolha.ElementId;
                            clique = escolha.GlobalPoint;

                            while (true)
                            {
                                teclas.Rearmar();
                                try { escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroDeVentilacao(true), InstrucaoDaPrumada); }
                                // Enter aqui não tem ligação a trocar: o 2º clique só recomeça.
                                catch (Autodesk.Revit.Exceptions.OperationCanceledException) when (teclas.PediuTroca) { continue; }
                                break;
                            }
                            if (VistaMudou(ui, vista)) return Result.Succeeded;
                            idPrumada = escolha.ElementId;

                            grupo = Abrir(doc);
                            try { atual = Montar(0); }
                            catch (RecusaVentilacao ex)
                            {
                                Reverter(ref grupo);
                                Log.Info("Conectar Prumada: recusado: " + ex.Message);
                                Dialogos.Aviso(ex.Message);
                                continue;
                            }
                            if (atual.Aviso != null) Dialogos.Aviso(atual.Aviso);
                        }
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    Assimilar(ref grupo);
                    return Result.Succeeded;
                }
            }
            catch (Exception ex)
            {
                bool desfeito = false;
                try
                {
                    desfeito = grupo == null || grupo.GetStatus() != TransactionStatus.Started ||
                        grupo.RollBack() == TransactionStatus.RolledBack;
                }
                catch (Exception falha) { Log.Erro("Conectar Prumada: o grupo da ligação não foi desfeito.", falha); }
                Log.Erro("Conectar Prumada: o comando falhou.", ex);
                // Result.Failed em TransactionMode.Manual desfaz o comando inteiro, com as ligações já assimiladas.
                if (desfeito)
                {
                    Dialogos.Erro(null, "O Conectar Prumada falhou e foi encerrado. As ligações já montadas ficam no modelo." +
                        Environment.NewLine + ex.Message);
                    return Result.Succeeded;
                }
                message = "Conectar Prumada: " + ex.Message;
                return Result.Failed;
            }
            finally { grupo?.Dispose(); }
        }

        private static string Metros(double mm) => (mm / 1000).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

        // O gancho do Enter e a projeção do clique valem só para a vista em que o comando abriu.
        private static bool VistaMudou(UIDocument ui, View vista)
        {
            if (ui.ActiveGraphicalView?.Id == vista.Id) return false;
            Dialogos.Aviso("A vista mudou. Abra o Conectar Prumada de novo na vista em que vai trabalhar.");
            return true;
        }

        private static TransactionGroup Abrir(Document doc)
        {
            var grupo = new TransactionGroup(doc, Titulo);
            if (grupo.Start() == TransactionStatus.Started) return grupo;
            grupo.Dispose();
            throw new InvalidOperationException("O Revit não iniciou o grupo da ligação na prumada.");
        }

        // Enquanto o grupo não fecha, a referência fica: a falha do comando ainda o desfaz.
        private static void Assimilar(ref TransactionGroup grupo)
        {
            if (grupo == null) return;
            if (grupo.Assimilate() != TransactionStatus.Committed)
                throw new InvalidOperationException("O Revit não confirmou a ligação na prumada.");
            grupo.Dispose();
            grupo = null;
        }

        private static void Reverter(ref TransactionGroup grupo)
        {
            if (grupo == null) return;
            if (grupo.RollBack() != TransactionStatus.RolledBack)
                throw new InvalidOperationException("O Revit não conseguiu desfazer a ligação na prumada.");
            grupo.Dispose();
            grupo = null;
        }

        private sealed class FiltroDeVentilacao : ISelectionFilter
        {
            private readonly bool _vertical;
            internal FiltroDeVentilacao(bool vertical) { _vertical = vertical; }
            public bool AllowElement(Element elemento) => elemento is Pipe tubo && PrumadaDeDescarga.Vertical(tubo) == _vertical &&
                LeituraDeTubo.Sistema(tubo) is PipingSystemType sistema && MontadorVentilacaoRamal.EhDeVentilacao(sistema);
            public bool AllowReference(Reference referencia, XYZ ponto) => false;
        }
    }
}
