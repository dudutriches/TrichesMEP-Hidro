using System;
using System.IO;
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
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.Shafts;

namespace TrichesMEP.Hidro.Comandos
{
    /// <summary>Lê o projeto atual e seus vínculos só no contexto do comando, com a janela fechada; estudo e PDFs são arquivos externos.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class EstudosPreliminares : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                var relogio = System.Diagnostics.Stopwatch.StartNew();
                if (!JanelaWeb.VerificarAmbiente()) return Result.Cancelled;
                Log.Info("Estudos Preliminares: ambiente WebView2 conferido em " + relogio.ElapsedMilliseconds + " ms.");
                // Como em todo comando do Hidro, uma sessão aberta não continua por trás da janela.
                SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false);
                SessaoTracadoRamal.EncerrarSeAtiva();
                SessaoShafts.EncerrarSeAtiva();
                Document documento = commandData.Application.ActiveUIDocument?.Document;
                relogio.Restart();
                JArray fontes = ColetorEstudosPreliminares.Fontes(documento);
                Log.Info("Estudos Preliminares: " + fontes.Count + " origens descritas em " + relogio.ElapsedMilliseconds + " ms.");
                var servico = new ServicoEstudosPreliminares(fontes, VersaoPlugin.Texto());
                var configuracao = new RepositorioPreferencias(Caminhos.Padrao());
                while (true)
                {
                    Mostrar(commandData.Application.MainWindowHandle, servico, configuracao);
                    string descrever = servico.TomarPedidoDeDescricao();
                    if (descrever != null)
                    {
                        Descrever(documento, descrever, servico);
                        continue;
                    }
                    JArray selecoes = servico.TomarPedidoDeColeta();
                    if (selecoes == null) return Result.Succeeded;
                    try
                    {
                        // O diálogo já fechou. Nenhum callback do navegador lê ou altera documentos.
                        servico.ReceberPrevia(ColetorEstudosPreliminares.Coletar(documento, selecoes));
                    }
                    catch (Exception ex) when (ColetorEstudosPreliminares.Cancelamento(ex))
                    {
                        // Leitura interrompida pelo usuário: a janela volta com o estudo como estava, sem prévia nova.
                        Log.Info("Leitura da arquitetura para Estudos Preliminares cancelada pelo usuário.");
                    }
                    catch (Exception ex)
                    {
                        Log.Erro("Não foi possível ler a arquitetura para Estudos Preliminares.", ex);
                        Dialogos.Aviso(ex.Message + " O estudo anterior foi preservado; confira as origens de arquitetura escolhidas e tente novamente.");
                    }
                }
            }
            catch (Exception ex) when (ColetorEstudosPreliminares.Cancelamento(ex)) { return Result.Cancelled; }
            catch (Exception ex)
            {
                // Só o aviso próprio: com Result.Failed o Revit mostraria também o texto de message, num segundo aviso.
                Log.Erro("Erro nos Estudos Preliminares hidrossanitários.", ex);
                Dialogos.Erro(Dialogos.TituloPadrao, "Não foi possível abrir os Estudos Preliminares: " + ex.Message);
                return Result.Failed;
            }
        }

        // Lista os parâmetros de unidade da origem pedida, com a janela fechada; qualquer falha volta como aviso e a janela reabre.
        private static void Descrever(Document documento, string fonteId, ServicoEstudosPreliminares servico)
        {
            try
            {
                var relogio = System.Diagnostics.Stopwatch.StartNew();
                JObject fonte = ColetorEstudosPreliminares.Descrever(documento, fonteId);
                if (fonte == null)
                {
                    Dialogos.Aviso("A origem escolhida não é mais o projeto atual nem um vínculo direto. Escolha a origem novamente.");
                    return;
                }
                servico.ReceberDescricao(fonte);
                Log.Info("Estudos Preliminares: parâmetros de unidade de " + (string)fonte["nome"] + " listados em " + relogio.ElapsedMilliseconds + " ms.");
            }
            catch (Exception ex) when (ColetorEstudosPreliminares.Cancelamento(ex))
            {
                Log.Info("Lista de parâmetros de unidade cancelada pelo usuário.");
            }
            catch (Exception ex)
            {
                Log.Erro("Não foi possível listar os parâmetros de unidade para Estudos Preliminares.", ex);
                Dialogos.Aviso(ex.Message + " O estudo foi preservado; escolha a origem e tente novamente.");
            }
        }

        private static void Mostrar(IntPtr dono, ServicoEstudosPreliminares servico, RepositorioPreferencias configuracao)
        {
            bool exportando = false;
            JanelaWeb janela = null;
            var roteador = new RoteadorMensagens();
            foreach (string nome in ServicoEstudosPreliminares.Comandos)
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
            roteador.Registrar("tutorial", pedido =>
            {
                if (exportando) return ResultadoOperacao.Falha("Aguarde a conclusão da exportação.");
                var valor = pedido["capitulo"];
                int? capitulo = valor?.Type == JTokenType.Integer && int.TryParse(valor.ToString(), out int n) ? n : null;
                return Tutorial.AbrirParaConsulta(dono, capitulo);
            });
            roteador.RegistrarAsync("exportarPdf", async pedido =>
            {
                if (exportando) return ResultadoOperacao.Falha("Uma exportação já está em andamento.");
                exportando = true;
                try { return await Exportar(servico, pedido, janela); }
                finally { exportando = false; }
            });
            JObject carga = servico.Carregar();
            // A JanelaWeb (barra de título) e a página leem o tema da carga inicial, em dados.preferencias.
            carga["dados"]["preferencias"] = new JObject { [RepositorioPreferencias.ChaveDoTemaEscuro] = configuracao.LerTemaEscuro() };
            // 1280 × 860 DIP é o tamanho pedido para a janela e 780 × 520 o mínimo (docs/INTERFACE-ESTUDOS.md).
            // Reduz o tamanho já limitado à tela, inclusive com escala de exibição alta.
            var area = System.Windows.SystemParameters.WorkArea;
            double largura = Math.Min(1280, area.Width) * 0.85;
            double altura = Math.Min(860, area.Height) * 0.85;
            janela = new JanelaWeb("TrichesMEP Hidro — Estudos Preliminares", "estudos-preliminares/index.html", largura, altura, roteador, carga)
            {
                MinWidth = Math.Min(780, largura),
                MinHeight = Math.Min(520, altura),
                DeveFechar = () => servico.Fechar,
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
            string memorial;
            JObject payload;
            // Estudo ou memorial inválidos voltam à página com a mensagem do serviço, como em salvar e coletar.
            try
            {
                memorial = (string)pedido["memorial"];
                payload = servico.PrepararMemorial(pedido["estudo"] as JObject, memorial);
            }
            catch (ArgumentException ex) { return ResultadoOperacao.Falha(ex.Message); }
            string destino = Dialogos.EscolherSalvar(ServicoEstudosPreliminares.NomeDoPdf((JObject)payload["estudo"], memorial),
                "Exportar memorial de Estudos Preliminares", ".pdf", "PDF (*.pdf)|*.pdf");
            if (destino == null) return ResultadoOperacao.Sucesso("Exportação cancelada.");
            await ArquivoExportado.GravarAsync(destino, File.Exists(destino),
                temporario => janela.ImprimirMemorialAsync(payload, temporario));
            return ResultadoOperacao.Sucesso("Memorial exportado: " + destino);
        }
    }
}
