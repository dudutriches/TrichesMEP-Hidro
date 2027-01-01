using System;
using System.Linq;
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
                var ids = ui.Selection.GetElementIds();
                var selecionado = ids.Count == 1 ? ui.Document.GetElement(ids.First()) as Pipe : null;
                Connector ponta = MontadorRamal.PontaPreSelecionada(selecionado);
                while (true)
                {
                    try
                    {
                        if (ponta != null) return IniciarNaPonta(aplicacao, selecionado, ponta);
                        Reference escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroDeTubos(),
                            "Selecione a ponta para prolongar o tubo ou clique no corpo para abrir uma derivação. Esc sai.");
                        return Iniciar(aplicacao, (Pipe)ui.Document.GetElement(escolha), escolha.GlobalPoint);
                    }
                    catch (OrigemRecusada ex)
                    {
                        ponta = null;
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

        private static Result Iniciar(UIApplication app, Pipe tubo, XYZ clique)
        {
            TrechoPrincipalRamal trecho = MontadorRamal.TrechoDeOrigem(tubo);
            if (!clique.Finito()) throw new OrigemRecusada("Selecione um ponto do tubo na planta.");
            Ponto p = clique.EmMm();
            double margem = TracadoRamal.ComprimentoMinimoMm(trecho.DiametroMm,
                tubo.Document.Application.ShortCurveTolerance * Medida.MmPorPe);
            // Onde a derivação não cabe, o clique vale como ponta: não sobra faixa do tubo sem uso.
            DerivacaoRamal origem = trecho.Projetar(p.X, p.Y, margem);
            if (origem == null) return IniciarNaPonta(app, tubo, MontadorRamal.EscolherOrigem(tubo, clique));

            if (!Medida.Positivo(trecho.DeclividadePercentual))
                throw new OrigemRecusada("O tubo é horizontal e não define o sentido da junção. Selecione uma ponta livre ou outra principal.");
            SessaoTracadoRamal.IniciarDerivacaoOrientada(app, origem, trecho.DeclividadePercentual, trecho.DiametroMm, false);
            return Result.Succeeded;
        }

        private static (double Queda, bool Contra)? InclinacaoDaPonta(Ponto eixo)
        {
            // Dentro da tolerância, o sistema define o sentido e a inclinação sugerida.
            if (DeclividadeRamal.PontaNivelada(eixo)) return null;
            bool contra = eixo.Z > 0;
            var sentido = contra ? new Ponto(-eixo.X, -eixo.Y, -eixo.Z) : eixo;
            if (DeclividadeRamal.TentarManter(sentido, out double queda, out string motivo)) return (queda, contra);
            throw new OrigemRecusada(motivo);
        }

        private static Result IniciarNaPonta(UIApplication app, Pipe tubo, Connector ponta)
        {
            XYZ eixo = ponta.CoordinateSystem.BasisZ;
            var inclinacao = InclinacaoDaPonta(eixo.SemUnidade());
            if (!inclinacao.HasValue)
            {
                bool ventilacao = LeituraDeTubo.Sistema(tubo).SystemClassification == MEPSystemClassification.Vent;
                var sugestao = OpcoesTracadoRamal.ParaTuboNivelado(Unidades.DnMm(ponta), ventilacao);
                double? informada = JanelaDeclividadeRamal.InformarNaPontaNivelada(app.MainWindowHandle, sugestao,
                    (sugestao.ContraEscoamento ? -eixo : eixo).SemUnidade());
                if (!informada.HasValue) return Result.Cancelled;
                inclinacao = (informada.Value, sugestao.ContraEscoamento);
            }

            var (queda, contra) = inclinacao.Value;
            SessaoTracadoRamal.IniciarOrientado(app, tubo.Id, ponta.Id, queda, contra);
            return Result.Succeeded;
        }
    }
}
