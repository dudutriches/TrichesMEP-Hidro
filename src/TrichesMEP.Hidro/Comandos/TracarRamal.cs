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
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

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
                        return Iniciar(aplicacao, tubo, escolha.GlobalPoint, opcoes);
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

        private static Result Iniciar(UIApplication app, Pipe tubo, XYZ clique, OpcoesTracadoRamal opcoes)
        {
            TrechoPrincipalRamal trecho = MontadorRamal.TrechoDeOrigem(tubo);
            if (!clique.Finito()) throw new OrigemRecusada("Selecione um ponto do tubo na planta.");
            Ponto p = clique.EmMm();
            double distanciaPonta = Math.Min(DistanciaEmPlanta(p, trecho.InicioMm), DistanciaEmPlanta(p, trecho.FimMm));
            bool corpo = distanciaPonta > trecho.DiametroMm;
            string recusa = opcoes.ValidarDiametro(trecho.DiametroMm, corpo);
            if (recusa != null) throw new OrigemRecusada(recusa);
            if (!corpo)
            {
                Connector ponta = MontadorRamal.EscolherOrigem(tubo, clique);
                XYZ paraFora = ponta.CoordinateSystem.BasisZ;
                double? queda = DefinirDeclividade(app.MainWindowHandle, opcoes.DeclividadePercentual, trecho.DiametroMm,
                    (opcoes.ContraEscoamento ? -paraFora : paraFora).SemUnidade());
                if (!queda.HasValue) return Result.Cancelled;
                SessaoTracadoRamal.IniciarOrientado(app, tubo.Id, ponta.Id, queda.Value, opcoes.ContraEscoamento);
            }
            else
            {
                double margem = TracadoRamal.ComprimentoMinimoMm(trecho.DiametroMm,
                    tubo.Document.Application.ShortCurveTolerance * Medida.MmPorPe);
                DerivacaoRamal origem = trecho.Projetar(p.X, p.Y, margem);
                if (origem == null) throw new OrigemRecusada(
                    $"Para inserir a derivação, selecione o corpo do tubo a pelo menos {Centimetros(margem)} das extremidades.");
                XYZ eixo = (trecho.FimMm.EmPes() - trecho.InicioMm.EmPes()).Normalize();
                double dn = opcoes.DiametroMm ?? trecho.DiametroMm;
                double? queda = DefinirDeclividade(app.MainWindowHandle, opcoes.DeclividadePercentual, dn,
                    (eixo.Z > 0 ? -eixo : eixo).SemUnidade());
                if (!queda.HasValue) return Result.Cancelled;
                SessaoTracadoRamal.IniciarDerivacaoOrientada(app, origem, queda.Value, dn, opcoes.ContraEscoamento);
            }
            return Result.Succeeded;
        }

        private static double DistanciaEmPlanta(Ponto a, Ponto b) =>
            Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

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
