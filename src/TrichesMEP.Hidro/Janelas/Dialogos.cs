using System;
using System.Diagnostics;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>
    /// Diálogos de mensagem e escolha de arquivos. Usa a MessageBox do WPF se o TaskDialog do Revit falhar.
    /// </summary>
    public static class Dialogos
    {
        public const string TituloPadrao = "TrichesMEP Hidro";
        public const string LinkWebView2 = "https://developer.microsoft.com/microsoft-edge/webview2/";

        /// <summary>Mensagem da seção 10 da spec: botão Fechar, sem ícone; com `ignorarEsc`, só o botão a fecha.</summary>
        public static void Aviso(string texto, bool ignorarEsc = false)
        {
            Mostrar(TituloPadrao, texto, null, false, ignorarEsc);
        }

        /// <summary>Pergunta Sim/Não da seção 10 (Não é o padrão); true só com Sim.</summary>
        public static bool Perguntar(string texto) => Perguntar(texto, null);

        /// <param name="detalhes">O que se lê antes de responder, abaixo da pergunta.</param>
        internal static bool Perguntar(string texto, string detalhes)
        {
            try
            {
                var dialogo = new TaskDialog(TituloPadrao)
                {
                    TitleAutoPrefix = false,
                    MainInstruction = texto,
                    CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                    DefaultButton = TaskDialogResult.No
                };
                if (detalhes != null) dialogo.MainContent = detalhes;
                return dialogo.Show() == TaskDialogResult.Yes;
            }
            catch (Exception ex)
            {
                Log.Erro("TaskDialog indisponível; usando MessageBox.", ex);
                try
                {
                    return System.Windows.MessageBox.Show(detalhes == null ? texto : texto + "\n\n" + detalhes, TituloPadrao,
                        System.Windows.MessageBoxButton.YesNo,
                        System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes;
                }
                catch (Exception exReserva)
                {
                    // Sem como perguntar, a resposta é Não: nada é removido.
                    Log.Erro("Não foi possível mostrar a pergunta: " + texto, exReserva);
                    return false;
                }
            }
        }

        /// <summary>Mensagem de erro com o caminho do log de hoje no rodapé.</summary>
        public static void Erro(string titulo, string mensagem)
        {
            string log = Log.ArquivoDeHoje;
            Mostrar(string.IsNullOrEmpty(titulo) ? TituloPadrao : titulo, mensagem,
                log == null ? null : "Detalhes no log: " + log, true);
        }

        public static void WebView2Ausente()
        {
            const string instrucao = "Microsoft Edge WebView2 Runtime não encontrado";
            const string conteudo =
                "Os Estudos Preliminares do TrichesMEP Hidro usam o Microsoft Edge WebView2 Runtime, " +
                "que não está instalado neste computador.\n\n" +
                "Instale o Runtime (versão Evergreen) pela página oficial da Microsoft e clique de novo no botão:\n" +
                LinkWebView2;
            try
            {
                var dialogo = new TaskDialog(TituloPadrao)
                {
                    TitleAutoPrefix = false,
                    MainIcon = TaskDialogIcon.TaskDialogIconWarning,
                    MainInstruction = instrucao,
                    MainContent = conteudo,
                    CommonButtons = TaskDialogCommonButtons.Close
                };
                dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Abrir a página de download", LinkWebView2);
                if (dialogo.Show() == TaskDialogResult.CommandLink1)
                    AbrirNoNavegador(LinkWebView2);
            }
            catch (Exception ex)
            {
                Log.Erro("TaskDialog indisponível; usando MessageBox.", ex);
                Reserva(TituloPadrao, instrucao + "\n\n" + conteudo, true);
            }
        }

        public static string EscolherSalvar(string nomeSugerido, string titulo, string extensao, string filtro)
        {
            var dialogo = new Microsoft.Win32.SaveFileDialog
            {
                Title = titulo,
                FileName = nomeSugerido ?? "",
                DefaultExt = extensao,
                AddExtension = true,
                OverwritePrompt = true,
                Filter = filtro
            };
            return dialogo.ShowDialog() == true ? dialogo.FileName : null;
        }

        private static void Mostrar(string titulo, string instrucao, string rodape, bool atencao, bool ignorarEsc = false)
        {
            try
            {
                var dialogo = new TaskDialog(titulo)
                {
                    TitleAutoPrefix = false,
                    MainInstruction = instrucao,
                    CommonButtons = TaskDialogCommonButtons.Close
                };
                if (ignorarEsc) dialogo.AllowCancellation = false;
                if (atencao) dialogo.MainIcon = TaskDialogIcon.TaskDialogIconWarning;
                if (rodape != null) dialogo.FooterText = rodape;
                dialogo.Show();
            }
            catch (Exception ex)
            {
                Log.Erro("TaskDialog indisponível; usando MessageBox.", ex);
                Reserva(titulo, rodape == null ? instrucao : instrucao + "\n\n" + rodape, atencao);
            }
        }

        private static void Reserva(string titulo, string texto, bool atencao)
        {
            try
            {
                System.Windows.MessageBox.Show(texto, titulo, System.Windows.MessageBoxButton.OK,
                    atencao ? System.Windows.MessageBoxImage.Warning : System.Windows.MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Log.Erro("Não foi possível mostrar a mensagem: " + texto, ex);
            }
        }

        private static void AbrirNoNavegador(string endereco)
        {
            try
            {
                Process.Start(new ProcessStartInfo(endereco) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Erro("Não foi possível abrir " + endereco, ex);
            }
        }
    }
}
