using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>
    /// Executa, a cada clique, o comando da versão indicada em current.txt. Qualquer falha vira um TaskDialog
    /// "TrichesMEP.Hidro" e Result.Failed; o Revit nunca recebe uma exceção do loader.
    /// </summary>
    public static class Encaminhador
    {
        public const string ChavePastaVersao = "TrichesMEP.Hidro.PastaVersao";

        static readonly object trava = new object();
        static VersaoAtiva versao;

        /// <summary>
        /// Versão ativa da instalação: pasta raiz = pasta acima de loader\ (onde está este DLL).
        /// No primeiro acesso registra VersaoAtiva.Resolver em AppDomain.AssemblyResolve.
        /// </summary>
        public static VersaoAtiva Versao
        {
            get
            {
                lock (trava)
                {
                    if (versao == null)
                    {
                        var pastaLoader = Path.GetDirectoryName(typeof(Encaminhador).Assembly.Location);
                        versao = new VersaoAtiva(Path.GetDirectoryName(pastaLoader));
                        AppDomain.CurrentDomain.AssemblyResolve += versao.Resolver;
                    }
                    return versao;
                }
            }
        }

        public static Result Executar(string tipoComando, ExternalCommandData dados, ref string mensagem, ElementSet elementos)
        {
            try
            {
                var assembly = Versao.Carregar();
                App.SincronizarServico(assembly, dados.Application.ActiveAddInId);
                AppDomain.CurrentDomain.SetData(ChavePastaVersao, Versao.PastaCarregada);
                RegistroLoader.Info("Executando " + tipoComando + " da versão " + Versao.NomeCarregado + ".");
                var tipo = assembly.GetType(tipoComando, false);
                if (tipo == null)
                    throw new InvalidOperationException(
                        "O comando " + tipoComando + " não existe na versão " + Versao.NomeCarregado + ".");
                var comando = Activator.CreateInstance(tipo) as IExternalCommand;
                if (comando == null)
                    throw new InvalidOperationException(tipoComando + " não implementa IExternalCommand.");
                return comando.Execute(dados, ref mensagem, elementos);
            }
            catch (VersaoNaoEncontradaException ex)
            {
                RegistroLoader.Erro(ex.Message.Replace("\n", " "));
                var quebra = ex.Message.IndexOf('\n');
                var instrucao = quebra < 0 ? ex.Message : ex.Message.Substring(0, quebra);
                var detalhe = quebra < 0 ? "" : ex.Message.Substring(quebra + 1) + "\n\n";
                Mostrar(instrucao, detalhe + "Nenhum comando foi executado. Confira o arquivo current.txt e a pasta versoes em "
                    + Versao.PastaRaiz + ".");
                return Result.Failed;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                // ESC durante uma seleção do comando: o usuário cancelou, não é erro e não abre diálogo.
                RegistroLoader.Info("Comando " + tipoComando + " cancelado pelo usuário.");
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                var real = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                RegistroLoader.Erro("Falha ao executar " + tipoComando + ".", real);
                Mostrar("Erro ao executar o comando", real.Message + "\n\nDetalhes no log: " + RegistroLoader.ArquivoDeHoje);
                return Result.Failed;
            }
        }

        static void Mostrar(string instrucao, string conteudo)
        {
            try
            {
                var dialogo = new TaskDialog("TrichesMEP Hidro")
                {
                    TitleAutoPrefix = false,
                    MainInstruction = instrucao,
                    MainContent = conteudo,
                    MainIcon = TaskDialogIcon.TaskDialogIconWarning,
                    CommonButtons = TaskDialogCommonButtons.Close,
                };
                dialogo.Show();
            }
            catch (Exception ex)
            {
                RegistroLoader.Erro("Falha ao mostrar o TaskDialog: " + instrucao, ex);
            }
        }
    }
}
