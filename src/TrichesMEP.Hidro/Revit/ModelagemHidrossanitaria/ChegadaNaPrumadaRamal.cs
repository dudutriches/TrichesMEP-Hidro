using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.FerramentasMep;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static partial class MontadorRamal
    {
        internal static MedidaEntradaPrumadaRamal MedirEntradaPrumada(Pipe coluna, PerfilRamal perfil, double dnRamalMm, int angulo)
        {
            var doc = coluna.Document;
            double dnColuna = coluna.Diameter * Medida.MmPorPe;
            const string nome = "Medir a entrada na prumada";
            using var grupo = new TransactionGroup(doc, nome);
            if (grupo.Start() != TransactionStatus.Started) throw new InvalidOperationException(NaoIniciou);
            try
            {
                MedidaEntradaPrumadaRamal medida = null;
                OperacoesMep.EmTransacao(doc, nome, () => medida = MedirEmColunaProvisoria(coluna, perfil, dnRamalMm, angulo));
                return medida;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException ||
                ex is Autodesk.Revit.Exceptions.ApplicationException &&
                !(ex is Autodesk.Revit.Exceptions.RegenerationFailedException) &&
                !(ex is Autodesk.Revit.Exceptions.ModificationForbiddenException))
            {
                Log.Info($"Traçar Ramal · prumada {angulo}°: {ex.Message}");
                return new MedidaEntradaPrumadaRamal($"O catálogo da prumada não montou a entrada de {angulo}° " +
                    $"para DN {Numero(dnColuna)} × {Numero(dnRamalMm)}. Confira as regras de junção e redução.");
            }
            finally
            {
                if (grupo.RollBack() != TransactionStatus.RolledBack) throw new FalhaReversaoPrevia();
            }
        }

        private static MedidaEntradaPrumadaRamal MedirEmColunaProvisoria(Pipe molde, PerfilRamal perfil, double dn, int angulo)
        {
            double livre = FluxoInspecao.FolgaDeEnsaio(molde);
            XYZ centro = ((LocationCurve)molde.Location).Curve.Evaluate(0.5, true) + 5 * livre * XYZ.BasisX;
            var coluna = FluxoInspecao.Tubo(molde, centro + livre * XYZ.BasisZ, centro - livre * XYZ.BasisZ);
            molde.Document.Regenerate();
            XYZ braco = DirecaoDaEntrada(XYZ.BasisX, angulo);
            // No tubo provisório, o Revit pode atribuir o sistema da nova metade só ao confirmar a transação.
            var corte = new PrincipalDividida(coluna, centro, braco, angulo, confirmarSistemaAposUniao: true);
            var boca = corte.AbrirBocaDaPrumada(perfil, dn, false);
            bool reduzida = ConferirEntrada(corte, boca, braco, dn, molde.Diameter * Medida.MmPorPe);
            return new MedidaEntradaPrumadaRamal(DistanciaXY(boca.Origin, centro) * Medida.MmPorPe,
                (boca.Origin.Z - centro.Z) * Medida.MmPorPe, reduzida);
        }

        private static XYZ DirecaoDaEntrada(XYZ raio, int angulo)
        {
            var horizontal = new XYZ(raio.X, raio.Y, 0).Normalize();
            return angulo == 45 ? (horizontal + XYZ.BasisZ).Normalize() : horizontal;
        }

        private static bool ConferirEntrada(PrincipalDividida corte, Connector boca, XYZ direcao, double dn, double dnColuna)
        {
            if (boca == null || !TemDn(boca, dn) || boca.CoordinateSystem.BasisZ.AngleTo(direcao) > ToleranciaDeAngulo ||
                Fluxo(boca) == DirecaoFluxoBoca.Saida)
                throw new InvalidOperationException("A boca da prumada mudou de DN, direção ou sentido de fluxo.");
            if (boca.Owner.Id == corte.Juncao.Id) return false;
            var reducao = boca.Owner as FamilyInstance;
            if (!(reducao?.MEPModel is MechanicalFitting ajuste) || ajuste.PartType != PartType.Transition)
                throw new InvalidOperationException("A entrada na prumada exige uma redução compatível.");
            var saida = Portas(reducao).Single(p => p.Id != boca.Id);
            var passagem = new TransicaoRamal(dn, dnColuna, false);
            if (!TemDn(saida, dnColuna) || !passagem.Necessaria ||
                saida.CoordinateSystem.BasisZ.AngleTo(-direcao) > ToleranciaDeAngulo ||
                DistanciaDoEixo(saida.Origin, boca.Origin, direcao) > ToleranciaPes ||
                (boca.Origin - saida.Origin).DotProduct(direcao) < -ToleranciaPes ||
                passagem.FundoSobe(boca.Origin.Z * Medida.MmPorPe, saida.Origin.Z * Medida.MmPorPe))
                throw new InvalidOperationException("A redução na prumada desalinhou a entrada ou elevou o fundo da passagem.");
            return true;
        }

        internal sealed class ChegadaNaPrumadaRamal
        {
            private readonly Document _doc;
            private readonly PlanoChegadaPrumadaRamal _plano;
            private readonly PerfilRamal _perfil;
            private readonly RotaRamal _rota;
            private readonly PrincipalDividida _corte;
            private readonly DocumentacaoDasTomadas _documentacao;
            private readonly bool _manterHospedeiro;
            private readonly XYZ _braco, _alvo;
            private ElementId _joelho, _pecaDeEntrada;
            private int _porta;

            internal ChegadaNaPrumadaRamal(Document doc, PlanoChegadaPrumadaRamal plano, PerfilRamal perfil,
                RotaRamal rota, bool confirmarSistemaAposUniao, bool manterHospedeiro = false)
            {
                _doc = doc;
                _plano = plano;
                _perfil = perfil;
                _rota = rota;
                _manterHospedeiro = manterHospedeiro;
                var coluna = doc.GetElement(new ElementId(plano.TuboId)) as Pipe;
                if (coluna == null || !PrumadaDeDescarga.Vertical(coluna) || coluna.IsPlaceholder)
                    throw new InvalidOperationException("A prumada não está mais disponível.");
                var trecho = PrumadasDoRamal.LerTrecho(coluna);
                if (!trecho.Editavel || perfil.Ventilacao || trecho.SistemaId != perfil.Sistema.IntegerValue ||
                    Math.Abs(trecho.DiametroMm - plano.DiametroColunaMm) > TracadoRamal.ToleranciaDeDnMm ||
                    rota.DiametroMm > trecho.DiametroMm + TracadoRamal.ToleranciaDeDnMm)
                    throw new InvalidOperationException("O segmento da prumada mudou. Capture a coluna novamente.");
                string recusa = trecho.ConferirCorte(plano.ZCentroCorteMm, rota.DiametroMm, out _);
                if (recusa != null) throw new InvalidOperationException(recusa);
                _alvo = plano.BocaMm.EmPes();
                XYZ centro = plano.CentroMm.EmPes();
                _braco = DirecaoDaEntrada(_alvo - centro, plano.AnguloNominalGraus);
                _corte = new PrincipalDividida(coluna, centro, _braco, plano.AnguloNominalGraus, confirmarSistemaAposUniao);
                _documentacao = new DocumentacaoDasTomadas(doc, _corte.Tomadas);
            }

            internal IEnumerable<ElementId> Pecas => _joelho == null ? _corte.Pecas : _corte.Pecas.Append(_joelho);
            internal ElementId DiagonalId { get; private set; }
            internal int PortaFinal { get; private set; }
            private Connector Boca => ConectoresDaPeca(_doc.GetElement(_pecaDeEntrada))?.Lookup(_porta);

            internal void Ligar(Pipe ultimoHorizontal)
            {
                var entrada = _corte.AbrirBocaDaPrumada(_perfil, _rota.DiametroMm, _manterHospedeiro);
                _pecaDeEntrada = entrada.Owner.Id;
                _porta = entrada.Id;
                ConferirBoca();
                var fim = _plano.VerticeMm.HasValue ? Descer(ultimoHorizontal, _plano.VerticeMm.Value.EmPes()) :
                    ApararNoTe(ultimoHorizontal, entrada.Origin);
                var boca = Boca;
                if (!Livre(fim) || !Livre(boca) || !Perto(fim.Origin, boca.Origin))
                    throw new InvalidOperationException("A ponta do ramal não alcança a entrada ensaiada na prumada.");
                PortaFinal = fim.Id;
                fim.ConnectTo(boca);
                _doc.Regenerate();
            }

            private Connector ApararNoTe(Pipe tubo, XYZ entrada)
            {
                var fim = Ponta(tubo, _alvo);
                if (!Perto(fim.Origin, entrada) || !Livre(fim))
                    throw new InvalidOperationException("O ramal não alcança a boca livre do tê na posição prevista.");
                if (fim.Origin.IsAlmostEqualTo(entrada)) return fim;
                var local = (LocationCurve)tubo.Location;
                var linha = local.Curve;
                bool crescente = linha.GetEndPoint(1).DistanceTo(entrada) < linha.GetEndPoint(0).DistanceTo(entrada);
                var fixa = linha.GetEndPoint(crescente ? 0 : 1);
                if ((entrada - fixa).AngleTo(fim.CoordinateSystem.BasisZ) > ToleranciaDeAngulo)
                    throw new InvalidOperationException("O aparo no tê da prumada alteraria a direção ou a queda do ramal.");
                local.Curve = crescente ? Line.CreateBound(fixa, entrada) : Line.CreateBound(entrada, fixa);
                _doc.Regenerate();
                return Ponta(tubo, entrada);
            }

            private Connector Descer(Pipe horizontal, XYZ vertice)
            {
                var diagonal = _perfil.Criar(_doc, vertice, _alvo, _rota.DiametroMm);
                DiagonalId = diagonal.Id;
                _doc.Regenerate();
                var joelho = _doc.Create.NewElbowFitting(Ponta(horizontal, vertice), Ponta(diagonal, vertice));
                _joelho = joelho?.Id ?? throw new InvalidOperationException("O tipo do ramal não montou o joelho da descida.");
                _doc.Regenerate();
                return Ponta((Pipe)_doc.GetElement(DiagonalId), _alvo);
            }

            internal void Conferir(Connector fimHorizontal)
            {
                if (!_documentacao.Preservada(_doc)) throw new TomadaPerdidaNoCorte();
                if (fimHorizontal.CoordinateSystem.BasisZ.Z >= 0)
                    throw new InvalidOperationException("A ligação à prumada deixou o ramal sem queda.");
                var fim = DiagonalId == null ? fimHorizontal : ConferirDescida(fimHorizontal);
                _corte.Conferir(fim, estacoesDefinitivas: !_manterHospedeiro || !_doc.IsModifiable);
                ConferirBoca();
                if (fim.Id != PortaFinal || !EncaixeDireto(fim, Boca))
                    throw new InvalidOperationException("O ramal não ficou ligado à entrada da prumada.");
            }

            private void ConferirBoca()
            {
                var boca = Boca;
                bool reduzida = ConferirEntrada(_corte, boca, _braco, _rota.DiametroMm, _plano.DiametroColunaMm);
                if (!Perto(boca.Origin, _alvo) || reduzida != _plano.UsaReducao)
                    throw new InvalidOperationException("A entrada da prumada divergiu da posição ou da redução ensaiada.");
            }

            private Connector ConferirDescida(Connector fimHorizontal)
            {
                var tubo = _doc.GetElement(DiagonalId) as Pipe;
                if (tubo == null || !_perfil.Confere(tubo))
                    throw new InvalidOperationException("A descida para a prumada mudou de perfil.");
                Connector fim = tubo.ConnectorManager.Lookup(PortaFinal);
                Connector inicio = LeituraDeTubo.Pontas(tubo).Single(c => c.Id != PortaFinal);
                if (fim == null || !MesmoDn(fim, _rota) || !MesmoDn(inicio, _rota) || inicio.Origin.Z <= fim.Origin.Z ||
                    inicio.Origin.DistanceTo(fim.Origin) <= _doc.Application.ShortCurveTolerance ||
                    inicio.Origin.Z > _plano.VerticeMm.Value.Z / Medida.MmPorPe + ToleranciaPes ||
                    !Perto(fim.Origin, _alvo) || (inicio.Origin - fim.Origin).AngleTo(_braco) > ToleranciaDeAngulo)
                    throw new InvalidOperationException("A descida não manteve os 45° e o DN até a boca da prumada.");
                var joelho = _doc.GetElement(_joelho) as FamilyInstance;
                var portas = Portas(joelho);
                if (portas == null || portas.Length != 2 || !portas.Any(p => EncaixeDireto(fimHorizontal, p)) ||
                    !portas.Any(p => EncaixeDireto(inicio, p)) || !DobraDaDescidaValida(Dobra(joelho), _rota.DeclividadePercentual))
                    throw new InvalidOperationException("O joelho não ligou o ramal à descida de 45° dentro da tolerância da bolsa.");
                return fim;
            }

            private static bool DobraDaDescidaValida(double dobra, double percentual)
            {
                double esperada = Math.PI / 4 - Math.Atan(percentual / 100);
                double limite = TracadoRamal.LimiteDeAlinhamentoEmPecaGraus * Math.PI / 180 + 1e-12;
                return Math.Abs(dobra - esperada) <= limite && Math.Abs(dobra - Math.PI / 4) <= limite;
            }
        }
    }
}
