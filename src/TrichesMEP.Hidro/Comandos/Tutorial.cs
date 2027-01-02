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
        private const string ChaveNavegar = "TrichesMEP.Hidro.Tutorial.Ir";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                return AbrirParaConsulta(commandData.Application.MainWindowHandle).Ok ? Result.Succeeded : Result.Cancelled;
            }
            catch (Exception ex)
            {
                Log.Erro("Falha ao abrir o tutorial do Hidro.", ex);
                Dialogos.Erro(Dialogos.TituloPadrao, "Não foi possível abrir o tutorial. " + ex.Message);
                return Result.Failed;
            }
        }

        internal static ResultadoOperacao AbrirParaConsulta(IntPtr dono, int? capitulo = null)
        {
            if (capitulo is < 1 or > 17) capitulo = null;
            var dominio = AppDomain.CurrentDomain;
            if (dominio.GetData(ChaveJanela) is Window aberta)
            {
                if (aberta.WindowState == WindowState.Minimized) aberta.WindowState = WindowState.Normal;
                HabilitarConsulta(aberta);
                if (capitulo.HasValue && dominio.GetData(ChaveNavegar) is Action<int> ir) ir(capitulo.Value);
                aberta.Activate();
                return ResultadoOperacao.Sucesso();
            }

            if (!JanelaWeb.VerificarAmbiente()) return ResultadoOperacao.Falha("Não foi possível abrir o tutorial.");
            var janela = CriarJanela(dono, capitulo, out var navegar);
            janela.Closed += (s, e) =>
            {
                if (ReferenceEquals(dominio.GetData(ChaveJanela), janela)) dominio.SetData(ChaveJanela, null);
                if (ReferenceEquals(dominio.GetData(ChaveNavegar), navegar)) dominio.SetData(ChaveNavegar, null);
            };
            MostrarConsulta(janela);
            dominio.SetData(ChaveJanela, janela);
            dominio.SetData(ChaveNavegar, navegar);
            Log.Info("Tutorial do Hidro aberto.");
            return ResultadoOperacao.Sucesso();
        }

        private static JanelaWeb CriarJanela(IntPtr dono, int? capitulo, out Action<int> navegar)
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
            string pagina = "tutorial/index.html" + (escuro ? "" : "?tema=claro");
            if (capitulo.HasValue)
            {
                carga["dados"]["capitulo"] = capitulo.Value;
                pagina += (escuro ? "?" : "&") + "capitulo=" + capitulo.Value;
            }
            var roteador = new RoteadorMensagens();
            bool fechar = false;
            var janela = new JanelaWeb("Tutorial — TrichesMEP Hidro", pagina, 900, 640, roteador, carga)
            {
                MinWidth = Math.Min(640, SystemParameters.WorkArea.Width),
                MinHeight = Math.Min(480, SystemParameters.WorkArea.Height),
                ShowInTaskbar = false,
                DeveFechar = () => fechar
            };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            navegar = destino =>
            {
                // Se a página ainda não enviou "pronto", o destino segue na carga inicial.
                carga["dados"]["capitulo"] = destino;
                janela.Enviar(new JObject { ["tipo"] = "ir", ["capitulo"] = destino });
            };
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

        internal static void MostrarConsulta(Window janela)
        {
            ManterConsultaDisponivel(janela);
            janela.Show();
            HabilitarConsulta(janela);
        }

        private static void HabilitarConsulta(Window janela)
        {
            IntPtr handle = new WindowInteropHelper(janela).Handle;
            if (handle != IntPtr.Zero) EnableWindow(handle, true);
        }

        // ShowDialog desabilita as janelas da mesma thread. Só a consulta pode continuar, sem acesso ao modelo.
        internal static void ManterConsultaDisponivel(Window janela)
        {
            void Reabilitar(object sender, EventArgs e) => HabilitarConsulta(janela);

            janela.SourceInitialized += (s, e) => ComponentDispatcher.EnterThreadModal += Reabilitar;
            janela.Closed += (s, e) => ComponentDispatcher.EnterThreadModal -= Reabilitar;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnableWindow(IntPtr janela, [MarshalAs(UnmanagedType.Bool)] bool habilitar);
    }
}
