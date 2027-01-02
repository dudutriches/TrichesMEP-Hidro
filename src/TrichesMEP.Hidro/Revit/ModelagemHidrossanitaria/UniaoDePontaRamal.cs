using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static partial class MontadorRamal
    {
        private sealed class UniaoDePontaRamal
        {
            private const string PontaMudou = "A ponta de destino mudou. Capture-a novamente.";
            private readonly Document _doc;
            private readonly ElementId _tuboId;
            private readonly PontaLivreRamal _alvo;
            private readonly XYZ _antes, _oposta, _fimPrevisto;
            private readonly double _dnRamal;
            private readonly bool _contra, _peloFundo;
            private readonly TransicaoRamal _transicao;
            private readonly BocaFixa _boca;
            internal ElementId Id { get; private set; }

            internal UniaoDePontaRamal(Element origem, ElementId sistema, PontaLivreRamal alvo, XYZ fimPrevisto, double dnRamal, bool contra)
            {
                _doc = origem.Document;
                _alvo = alvo;
                _tuboId = new ElementId(alvo.TuboId);
                _fimPrevisto = fimPrevisto;
                _dnRamal = dnRamal;
                _contra = contra;
                _transicao = new TransicaoRamal(dnRamal, alvo.DiametroMm, contra);
                if (!_transicao.Permitida) throw new InvalidOperationException("O traçado não insere redução.");
                if (origem.Id == _tuboId || alvo.SistemaId != sistema.IntegerValue) throw new InvalidOperationException(PontaMudou);
                Connector destino = Destino();
                if (destino == null || !Livre(destino) || !TemDn(destino, alvo.DiametroMm) ||
                    !Perto(destino.Origin, alvo.PosicaoMm.EmPes())) throw new InvalidOperationException(PontaMudou);
                if (alvo.BocaDePeca) _boca = ValidarPeca(destino);
                else _oposta = OutraPontaDoTubo(sistema);
                _antes = destino.Origin;
                _peloFundo = !Perto(_antes, fimPrevisto);
                double desnivel = (contra ? -1 : 1) * _transicao.ExcentricidadeMaximaMm / Medida.MmPorPe;
                if (_peloFundo && !Perto(_antes, fimPrevisto + XYZ.BasisZ * desnivel))
                    throw new InvalidOperationException(PontaMudou);
            }

            private Connector Destino() => ConectoresDaPeca(_doc.GetElement(_tuboId))?.Lookup(_alvo.ConectorId);

            private XYZ OutraPontaDoTubo(ElementId sistema)
            {
                var tubo = _doc.GetElement(_tuboId) as Pipe;
                if (tubo == null || !Ligavel(tubo) || SistemaId(tubo) != sistema.IntegerValue)
                    throw new InvalidOperationException(PontaMudou);
                var pontas = LeituraDeTubo.Pontas(tubo);
                if (pontas.Length != 2) throw new InvalidOperationException(PontaMudou);
                return pontas.Single(p => p.Id != _alvo.ConectorId).Origin;
            }

            private BocaFixa ValidarPeca(Connector destino)
            {
                var eixo = _alvo.Direcao;
                var peca = destino.Owner as FamilyInstance;
                var atual = BocaLivre(peca, destino);
                if (atual == null || atual.SistemaId != _alvo.SistemaId || atual.Fluxo != _alvo.Fluxo ||
                    destino.CoordinateSystem.BasisZ.AngleTo(new XYZ(eixo.X, eixo.Y, eixo.Z)) > ToleranciaDeAngulo)
                    throw new InvalidOperationException(PontaMudou);
                string recusa = TracadoRamal.RecusaDeFluxo(atual.Fluxo, false, _contra);
                if (recusa != null) throw new InvalidOperationException(recusa);
                return new BocaFixa(peca, destino.Id);
            }

            internal void Ligar(Pipe ultimo)
            {
                Id = Encaixar(Ponta(ultimo, _fimPrevisto), Destino());
                _doc.Regenerate();
                Id ??= UniaoAutomatica(Ponta(ultimo, _fimPrevisto));
            }

            private ElementId Encaixar(Connector fim, Connector destino)
            {
                if (_transicao.Necessaria) return CriarTransicao(fim, destino).Id;
                if (_boca == null) return _doc.Create.NewUnionFitting(destino, fim).Id;
                fim.ConnectTo(destino);
                return null;
            }

            private ElementId UniaoAutomatica(Connector fim)
            {
                if (fim.IsConnectedTo(Destino())) return null;
                var luva = VizinhasFisicas(fim).SingleOrDefault()?.Owner as FamilyInstance;
                if (luva == null || luva.Id == _tuboId ||
                    !(luva.MEPModel is Autodesk.Revit.DB.Mechanical.MechanicalFitting ajuste) || ajuste.PartType != PartType.Union)
                    throw new InvalidOperationException("O Revit não confirmou o encaixe na boca da peça.");
                return luva.Id;
            }

            private FamilyInstance CriarTransicao(Connector fim, Connector destino)
            {
                string motivo = $"O Revit não montou a transição entre DN {Numero(_dnRamal)} e DN {Numero(_alvo.DiametroMm)}. " +
                    "Confira a família nas preferências de roteamento do tipo de tubo e o espaço para a peça.";
                try { return _doc.Create.NewTransitionFitting(fim, destino) ?? throw new InvalidOperationException(motivo); }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex) when (ex is Autodesk.Revit.Exceptions.InvalidOperationException ||
                    ex is Autodesk.Revit.Exceptions.ArgumentException)
                {
                    throw new InvalidOperationException(motivo, ex);
                }
            }

            // Nas duas conferências, a folga adicional das bocas depende da peça que o Revit realmente criou.
            internal double ConferirLigacao(Connector inicio, Connector fim, XYZ eixo)
            {
                if (Id == null && _boca != null)
                {
                    _boca.ConferirEncaixe(fim);
                    return 0;
                }
                Connector destino = _boca?.Conferir() ?? Destino();
                var portas = PortasEntre(_doc.GetElement(Id) as FamilyInstance, fim, destino, _dnRamal, _alvo.DiametroMm);
                if (portas == null)
                    throw new InvalidOperationException("A conexão de destino não manteve as duas portas ligadas aos tubos nos DNs previstos.");
                double excentricidade = _transicao.Necessaria ? ConferirPassagem(portas[0], portas[1]) : 0;
                XYZ oposta = _boca == null ? ConferirExistente(_doc.GetElement(_tuboId) as Pipe, _alvo.ConectorId, _oposta, _antes, _alvo.DiametroMm, "destino",
                    _transicao.Necessaria ? _transicao.RecuoMaximoMm : (double?)null, excentricidade) : null;
                if (_transicao.Necessaria) ConferirRecuoEQueda(inicio, fim, eixo, destino, oposta);
                return excentricidade;
            }

            private void ConferirRecuoEQueda(Connector inicio, Connector fim, XYZ eixo, Connector destino, XYZ oposta)
            {
                double recuo = (_fimPrevisto - fim.Origin).DotProduct(eixo);
                if (recuo < -ToleranciaPes || recuo > _transicao.RecuoMaximoMm / Medida.MmPorPe)
                    throw new InvalidOperationException("A transição recuou a ponta do ramal além do permitido.");
                double sentido = _contra ? -1 : 1;
                if ((inicio.Origin.Z - fim.Origin.Z) * sentido <= 0 ||
                    oposta != null && (destino.Origin.Z - oposta.Z) * sentido < -Medida.Epsilon / Medida.MmPorPe)
                    throw new InvalidOperationException("A transição deixaria um tubo sem queda ou em contrapendência.");
            }

            private double ConferirPassagem(Connector ramal, Connector alvo)
            {
                var real = new TransicaoRamal(Unidades.DnMm(ramal), Unidades.DnMm(alvo), _contra);
                if (!real.Permitida || !real.Necessaria || real.FundoSobe(ramal.Origin.Z * Medida.MmPorPe, alvo.Origin.Z * Medida.MmPorPe))
                    throw new InvalidOperationException("A transição reduziria a passagem ou elevaria o fundo no sentido do escoamento.");
                double desvio = DistanciaDoEixo(alvo.Origin, ramal.Origin, ramal.CoordinateSystem.BasisZ);
                double folga = _transicao.FolgaDaBocaMm(desvio * Medida.MmPorPe, _peloFundo)
                    ?? throw new InvalidOperationException("A excentricidade da família não corresponde ao encaixe previsto para esses DNs.");
                return folga / Medida.MmPorPe;
            }
        }
    }
}
