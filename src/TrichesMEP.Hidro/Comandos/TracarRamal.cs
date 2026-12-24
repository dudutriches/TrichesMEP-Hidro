using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.Shafts;

namespace TrichesMEP.Hidro.Comandos
{
    [Transaction(TransactionMode.Manual)]
    public sealed class TracarRamal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                UIApplication aplicacao = commandData.Application;
                if (SessaoTracadoRamal.MostrarSeAtiva()) return Result.Succeeded;
                SessaoTracadoRamal.ExigirPlanta(aplicacao);
                // O hook do One Click aberto tomaria o Esc da seleção abaixo.
                SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false);
                SessaoShafts.EncerrarSeAtiva();
                UIDocument ui = aplicacao.ActiveUIDocument;
                if (!JanelaDeclividadeRamal.Escolher(aplicacao.MainWindowHandle, out OpcoesTracadoRamal opcoes))
                    return Result.Cancelled;
                while (true)
                {
                    Reference escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroDeTubos(),
                        "Selecione a ponta para prolongar o tubo ou clique no corpo para abrir uma derivação. Esc sai.");
                    try
                    {
                        var tubo = (Pipe)ui.Document.GetElement(escolha);
                        Result? resultado = Iniciar(aplicacao, tubo, escolha.GlobalPoint, opcoes);
                        if (resultado.HasValue) return resultado.Value;
                    }
                    catch (OrigemRecusada ex)
                    {
                        Log.Info("Traçar Ramal: origem recusada: " + ex.Message);
                        Dialogos.Aviso(ex.Message);
                    }
                }
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                Log.Erro("Traçar Ramal: o comando falhou.", ex);
                message = "Traçar Ramal: " + ex.Message;
                return Result.Failed;
            }
        }

        /// <summary>Nulo quando o usuário prefere selecionar outra ponta.</summary>
        private static Result? Iniciar(UIApplication app, Pipe tubo, XYZ clique, OpcoesTracadoRamal opcoes)
        {
            TrechoPrincipalRamal trecho = MontadorRamal.TrechoDeOrigem(tubo);
            if (!clique.Finito()) throw new OrigemRecusada("Selecione um ponto do tubo na planta.");
            Ponto p = clique.EmMm();
            double margem = TracadoRamal.ComprimentoMinimoMm(trecho.DiametroMm,
                tubo.Document.Application.ShortCurveTolerance * Medida.MmPorPe);
            // Onde a derivação não cabe, o clique vale como ponta: não sobra faixa do tubo sem uso.
            DerivacaoRamal origem = trecho.Projetar(p.X, p.Y, margem);
            string recusa = opcoes.ValidarDiametro(trecho.DiametroMm, origem != null);
            if (recusa != null) throw new OrigemRecusada(recusa);
            if (origem == null)
            {
                Connector ponta = MontadorRamal.EscolherOrigem(tubo, clique);
                Ponto paraFora = ponta.CoordinateSystem.BasisZ.SemUnidade(), paraDentro = (-ponta.CoordinateSystem.BasisZ).SemUnidade();
                bool contra = opcoes.ContraEscoamento;
                bool semQueda = !opcoes.DeclividadePercentual.HasValue &&
                    !DeclividadeRamal.TentarManter(contra ? paraDentro : paraFora, out _, out _);
                double? queda;
                if (semQueda && DeclividadeRamal.PodeInformarNaPonta(paraFora, trecho.DiametroMm))
                    queda = JanelaDeclividadeRamal.InformarNaPontaNivelada(app.MainWindowHandle, trecho.DiametroMm, contra ? paraDentro : paraFora);
                else
                {
                    if (semQueda && !contra && DeclividadeRamal.TentarManter(paraDentro, out _, out _))
                    {
                        if (!Dialogos.Perguntar("O tubo sobe no sentido desta ponta. Desenhar contra o escoamento, com o ramal subindo a partir dela?"))
                            return null;
                        contra = true;
                    }
                    queda = DefinirDeclividade(app.MainWindowHandle, opcoes.DeclividadePercentual, trecho.DiametroMm, contra ? paraDentro : paraFora);
                }
                if (!queda.HasValue) return Result.Cancelled;
                SessaoTracadoRamal.IniciarOrientado(app, tubo.Id, ponta.Id, queda.Value, contra);
            }
            else
            {
                XYZ eixo = (trecho.FimMm.EmPes() - trecho.InicioMm.EmPes()).Normalize();
                double dn = opcoes.DiametroMm ?? trecho.DiametroMm;
                double? queda = DefinirDeclividade(app.MainWindowHandle, opcoes.DeclividadePercentual, dn,
                    (eixo.Z > 0 ? -eixo : eixo).SemUnidade());
                if (!queda.HasValue) return Result.Cancelled;
                SessaoTracadoRamal.IniciarDerivacaoOrientada(app, origem, queda.Value, dn, opcoes.ContraEscoamento);
            }
            return Result.Succeeded;
        }

        /// <summary>Com o diâmetro conhecido, confirma a escolha manual ou lê a queda no sentido da saída.</summary>
        internal static double? DefinirDeclividade(IntPtr dono, double? informada, double dnMm, Ponto eixoDaSaida)
        {
            if (informada.HasValue)
                return informada.Value < DeclividadeRamal.MinimoUsual(dnMm)
                    ? JanelaDeclividadeRamal.ConfirmarAbaixoDoUsual(dono, dnMm, informada.Value)
                    : informada;
            if (!DeclividadeRamal.TentarManter(eixoDaSaida, out double queda, out string motivo))
                throw new OrigemRecusada(motivo);
            return queda;
        }
    }
}
