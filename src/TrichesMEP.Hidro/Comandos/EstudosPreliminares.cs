using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.EstudosPreliminares;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Servicos;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit;

namespace TrichesMEP.Hidro.Comandos
{
    /// <summary>Leitura dos vínculos apenas no contexto do comando; estudo e PDFs são arquivos externos.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class EstudosPreliminares : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                if (!JanelaWeb.VerificarAmbiente()) return Result.Cancelled;
                Document documento = commandData.Application.ActiveUIDocument?.Document;
                var servico = new ServicoEstudosPreliminares(new JObject
                {
                    ["fontes"] = ColetorEstudosPreliminares.Fontes(documento),
                    ["versao"] = VersaoPlugin.Texto(), ["aba"] = "origem"
                });
                var configuracao = new RepositorioPreferencias(Caminhos.Padrao());
                while (true)
                {
                    Mostrar(commandData.Application.MainWindowHandle, servico, configuracao);
                    JObject pedido = servico.PedidoColeta;
                    if (pedido == null) return Result.Succeeded;
                    try
                    {
                        // O diálogo já fechou. Nenhum callback do navegador lê ou altera documentos.
                        servico.ReceberPrevia(ColetorEstudosPreliminares.Coletar(documento, (JArray)pedido["selecoes"]));
                    }
                    catch (Exception ex)
                    {
                        Log.Erro("Não foi possível ler a arquitetura para Estudos Preliminares.", ex);
                        Dialogos.Aviso(ex.Message + " O estudo anterior foi preservado; confira os vínculos e tente novamente.");
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Erro("Erro nos Estudos Preliminares hidrossanitários.", ex);
                message = ex.Message;
                Dialogos.Erro(Dialogos.TituloPadrao, "Não foi possível abrir os Estudos Preliminares: " + ex.Message);
                return Result.Failed;
            }
        }

        private static void Mostrar(IntPtr dono, ServicoEstudosPreliminares servico, RepositorioPreferencias configuracao)
        {
            bool escuro = configuracao.LerTemaEscuro();
            bool exportando = false;
            JanelaWeb janela = null;
            var roteador = new RoteadorMensagens();
            foreach (string nome in new[] { "salvar", "abrir", "coletar", "fechar" })
                roteador.Registrar(nome, pedido => exportando
                    ? ResultadoOperacao.Falha("Aguarde a conclusão da exportação.")
                    : servico.Executar(pedido, EscolherSalvar, EscolherAbrir));
            roteador.Registrar("tema", pedido =>
            {
                if (exportando) return ResultadoOperacao.Falha("Aguarde a conclusão da exportação.");
                ResultadoOperacao resultado = configuracao.GravarTema(pedido["escuro"]);
                if (resultado.Ok) janela?.AplicarTemaBarra((bool)pedido["escuro"]);
                return resultado;
            });
            roteador.RegistrarAsync("exportarPdf", async pedido =>
            {
                if (exportando) return ResultadoOperacao.Falha("Uma exportação já está em andamento.");
                exportando = true;
                try { return await Exportar(servico, pedido, janela); }
                finally { exportando = false; }
            });
            // Reduz o tamanho já limitado à tela, inclusive com escala de exibição alta.
            var area = System.Windows.SystemParameters.WorkArea;
            double largura = Math.Min(1280, area.Width) * 0.85;
            double altura = Math.Min(860, area.Height) * 0.85;
            janela = new JanelaWeb("TrichesMEP Hidro — Estudos Preliminares", "estudos-preliminares/index.html", largura, altura, roteador, servico.Carregar(escuro))
            {
                MinWidth = Math.Min(780, largura),
                MinHeight = Math.Min(520, altura),
                DeveFechar = () => servico.Fechar,
                ImprimirPdfEmRetrato = true,
                ShowInTaskbar = false
            };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            janela.Closing += (s, e) => { if (exportando) e.Cancel = true; };
            janela.ShowDialog();
        }

        private static string EscolherSalvar(string nome) => Dialogos.EscolherSalvar(nome,
            "Salvar Estudos Preliminares", ".json", "Estudos Preliminares (*.json)|*.json");

        private static string EscolherAbrir()
        {
            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Abrir Estudos Preliminares", CheckFileExists = true, Multiselect = false,
                Filter = "Estudos Preliminares (*.json)|*.json"
            };
            return dialogo.ShowDialog() == true ? dialogo.FileName : null;
        }

        private static async Task<ResultadoOperacao> Exportar(ServicoEstudosPreliminares servico, JObject pedido, JanelaWeb janela)
        {
            if (!(pedido["estudo"] is JObject estudo)) return ResultadoOperacao.Falha("Informe o estudo atual para emitir o memorial.");
            string tipo = (string)pedido["memorial"] ?? "integrado";
            JObject payload = servico.PrepararMemorial(estudo, tipo);
            string nome = (string)payload.SelectToken("estudo.identificacao.obra");
            if (string.IsNullOrWhiteSpace(nome)) nome = (string)payload.SelectToken("estudo.nome");
            if (string.IsNullOrWhiteSpace(nome)) nome = "Estudos Preliminares";
            nome = string.Concat(nome.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            string destino = Dialogos.EscolherSalvar(nome + (tipo == "residuos" ? "_residuos.pdf" : "_estudos_preliminares.pdf"),
                "Exportar memorial de Estudos Preliminares", ".pdf", "PDF (*.pdf)|*.pdf");
            if (destino == null) return ResultadoOperacao.Sucesso("Exportação cancelada.", new JObject { ["cancelado"] = true });
            await ArquivoExportado.GravarAsync(destino, File.Exists(destino), async temporario =>
            {
                try
                {
                    await janela.PrepararImpressaoAsync(payload);
                    if (!await janela.ImprimirPdfFundoBrancoAsync(temporario)) throw new IOException("A impressão do memorial não foi concluída.");
                }
                finally { await janela.LimparImpressaoAsync(); }
            });
            return ResultadoOperacao.Sucesso("Memorial exportado: " + destino, new JObject { ["caminho"] = destino });
        }
    }
}
