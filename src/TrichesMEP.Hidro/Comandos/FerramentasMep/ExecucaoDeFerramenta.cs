using System;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.FerramentasMep;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.Shafts;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Moldura comum das Ferramentas MEP: log, Esc e recusas com aviso. As linhas "inicio" e "fim" sincronizam a
    /// bancada de testes; não mude o formato delas.</summary>
    internal static class ExecucaoDeFerramenta
    {
        internal static Result Ramal(ExternalCommandData dados, OperacaoDeRamal operacao, bool comDeclividade) =>
            Executar(dados, FluxoRamal.Titulo(operacao, comDeclividade), ui => FluxoRamal.Executar(ui, operacao, comDeclividade));

        internal static Result Conexao(ExternalCommandData dados, OperacaoDeConexao operacao) =>
            Executar(dados, FluxoConectar.Titulo(operacao), ui => FluxoConectar.Executar(ui, operacao));

        internal static Result Executar(ExternalCommandData dados, string titulo, Action<UIDocument> corpo)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            Log.Info("inicio " + titulo);
            Result resultado = Result.Failed;
            try
            {
                UIDocument ui = dados.Application.ActiveUIDocument;
                if (ui == null)
                {
                    Dialogos.Aviso("Abra um projeto para usar esta ferramenta.");
                    return resultado = Result.Cancelled;
                }
                // O hook de uma sessão aberta tomaria o Esc da seleção da ferramenta.
                SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false);
                SessaoTracadoRamal.EncerrarSeAtiva();
                SessaoShafts.EncerrarSeAtiva();
                corpo(ui);
                return resultado = Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return resultado = Result.Cancelled; }
            catch (OperationCanceledException) { return resultado = Result.Cancelled; }
            catch (InvalidOperationException ex)
            {
                Log.Info(titulo + ": recusado: " + ex.Message);
                Dialogos.Aviso(ex.Message);
                return resultado = Result.Cancelled;
            }
            catch (Exception ex)
            {
                Log.Erro(titulo + ": o comando falhou.", ex);
                Dialogos.Erro(titulo, "O comando falhou e o modelo não foi alterado: " + ex.Message);
                return resultado;
            }
            finally
            {
                Log.Info("fim " + titulo + " " + resultado);
            }
        }
    }
}
