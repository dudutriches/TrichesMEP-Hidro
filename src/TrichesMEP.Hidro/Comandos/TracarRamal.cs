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
                Element selecionado = ids.Count == 1 ? ui.Document.GetElement(ids.First()) : null;
                Connector ponta = PreSelecionada(selecionado, out var perfil);
                return Selecionar(aplicacao, ui, selecionado, ponta, perfil);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                Log.Erro("Traçar Ramal: o comando falhou.", ex);
                message = "Traçar Ramal: " + ex.Message;
                return Result.Failed;
            }
        }

        private static Connector PreSelecionada(Element elemento, out MontadorRamal.PerfilRamal perfil)
        {
            perfil = null;
            return elemento is FamilyInstance peca ? MontadorRamal.BocaPreSelecionada(peca, out perfil)
                : MontadorRamal.PontaPreSelecionada(elemento as Pipe);
        }

        private static Result Selecionar(UIApplication app, UIDocument ui, Element selecionado, Connector ponta,
            MontadorRamal.PerfilRamal perfil)
        {
            while (true)
            {
                try
                {
                    if (ponta != null) return Partir(app, selecionado, ponta, null, perfil);
                    Reference escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroDeOrigemRamal(),
                        "Clique na boca livre de uma peça, na ponta de um tubo ou no corpo da principal para derivar. Esc sai.");
                    return Partir(app, ui.Document.GetElement(escolha), null, escolha.GlobalPoint);
                }
                catch (OrigemRecusada ex)
                {
                    ponta = null;
                    Log.Info("Traçar Ramal: origem recusada: " + ex.Message);
                    Dialogos.Aviso(ex.Message);
                }
            }
        }

        private static Result Partir(UIApplication app, Element elemento, Connector ponta, XYZ clique,
            MontadorRamal.PerfilRamal perfil = null)
        {
            if (elemento is FamilyInstance peca)
                return IniciarNaPeca(app, peca, ponta ?? MontadorRamal.EscolherBoca(peca, clique), perfil);
            if (!(elemento is Pipe tubo)) throw new OrigemRecusada("Selecione um tubo ou uma peça com boca livre.");
            return ponta == null ? Iniciar(app, tubo, clique) : IniciarNaPonta(app, tubo, ponta);
        }

        private static Result IniciarNaPeca(UIApplication app, FamilyInstance peca, Connector boca, MontadorRamal.PerfilRamal perfil)
        {
            perfil ??= MontadorRamal.ResolverOrigem(peca, boca);
            var eixo = boca.CoordinateSystem.BasisZ;
            var opcoes = PartidaDaPeca(eixo.SemUnidade(), MontadorRamal.Fluxo(boca), Unidades.DnMm(boca),
                perfil.Ventilacao, out bool perguntar);
            bool contra = opcoes.ContraEscoamento;
            double? queda = perguntar ? JanelaDeclividadeRamal.InformarNaBoca(app.MainWindowHandle, opcoes,
                (contra ? -eixo : eixo).SemUnidade()) : opcoes.DeclividadePercentual;
            if (!queda.HasValue) return Result.Cancelled;
            SessaoTracadoRamal.IniciarOrientado(app, peca.Id, boca.Id, queda.Value, contra, perfil);
            return Result.Succeeded;
        }

        private static OpcoesTracadoRamal PartidaDaPeca(Ponto eixo, DirecaoFluxoBoca fluxo, double dn, bool ventilacao,
            out bool perguntar)
        {
            var fisica = InclinacaoDaPonta(eixo);
            var padrao = OpcoesTracadoRamal.ParaTuboNivelado(dn, ventilacao);
            bool contra = fluxo == DirecaoFluxoBoca.Indefinida ? fisica?.Contra ?? padrao.ContraEscoamento
                : fluxo == DirecaoFluxoBoca.Entrada;
            // Uma boca orientada contra a queda não pode inverter o sentido declarado pelo aparelho.
            perguntar = fisica?.Contra != contra;
            return new OpcoesTracadoRamal(perguntar ? padrao.DeclividadePercentual : fisica.Value.Queda, dn, contra);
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
