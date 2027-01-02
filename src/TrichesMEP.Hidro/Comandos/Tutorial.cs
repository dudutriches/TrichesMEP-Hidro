using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Servicos;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Comandos
{
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class Tutorial : IExternalCommand
    {
        // O Loader pode carregar outra versão do add-in enquanto a janela anterior ainda está aberta.
        private const string ChaveJanela = "TrichesMEP.Hidro.Tutorial";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                var dominio = AppDomain.CurrentDomain;
                if (dominio.GetData(ChaveJanela) is Window aberta)
                {
                    if (aberta.WindowState == WindowState.Minimized) aberta.WindowState = WindowState.Normal;
                    aberta.Activate();
                    return Result.Succeeded;
                }
                if (!JanelaWeb.VerificarAmbiente()) return Result.Cancelled;
                var janela = CriarJanela(commandData.Application.MainWindowHandle);
                janela.Closed += (s, e) =>
                {
                    if (ReferenceEquals(dominio.GetData(ChaveJanela), janela)) dominio.SetData(ChaveJanela, null);
                };
                janela.Show();
                dominio.SetData(ChaveJanela, janela);
                Log.Info("Tutorial do Hidro aberto.");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Log.Erro("Falha ao abrir o tutorial do Hidro.", ex);
                Dialogos.Erro(Dialogos.TituloPadrao, "Não foi possível abrir o tutorial. " + ex.Message);
                return Result.Failed;
            }
        }

        private static JanelaWeb CriarJanela(IntPtr dono)
        {
            var preferencias = new RepositorioPreferencias(Caminhos.Padrao());
            bool escuro = preferencias.LerTemaEscuro();
            var carga = new JObject
            {
                ["tipo"] = "carregar",
                ["dados"] = new JObject
                {
                    ["versao"] = VersaoPlugin.Texto(),
                    ["preferencias"] = new JObject { [RepositorioPreferencias.ChaveDoTemaEscuro] = escuro }
                }
            };
            var roteador = new RoteadorMensagens();
            bool fechar = false;
            var janela = new JanelaWeb("Tutorial — TrichesMEP Hidro", "tutorial/index.html" + (escuro ? "" : "?tema=claro"),
                900, 640, roteador, carga)
            {
                MinWidth = Math.Min(640, SystemParameters.WorkArea.Width),
                MinHeight = Math.Min(480, SystemParameters.WorkArea.Height),
                ShowInTaskbar = false,
                DeveFechar = () => fechar
            };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            ManterConsultaDisponivel(janela);
            roteador.Registrar("tema", pedido =>
            {
                ResultadoOperacao resultado = preferencias.GravarTema(pedido["escuro"]);
                if (pedido["escuro"]?.Type == JTokenType.Boolean) janela.AplicarTemaBarra((bool)pedido["escuro"]);
                return resultado;
            });
            roteador.Registrar("maximizar", _ =>
            {
                janela.WindowState = janela.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                return ResultadoOperacao.Sucesso();
            });
            roteador.Registrar("fechar", _ =>
            {
                fechar = true;
                return ResultadoOperacao.Sucesso();
            });
            return janela;
        }

        // ShowDialog desabilita as janelas da mesma thread. Só a consulta pode continuar, sem acesso ao modelo.
        internal static void ManterConsultaDisponivel(Window janela)
        {
            void Reabilitar(object sender, EventArgs e)
            {
                IntPtr handle = new WindowInteropHelper(janela).Handle;
                if (handle != IntPtr.Zero) EnableWindow(handle, true);
            }

            janela.SourceInitialized += (s, e) => ComponentDispatcher.EnterThreadModal += Reabilitar;
            janela.Closed += (s, e) => ComponentDispatcher.EnterThreadModal -= Reabilitar;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnableWindow(IntPtr janela, [MarshalAs(UnmanagedType.Bool)] bool habilitar);
    }
}
