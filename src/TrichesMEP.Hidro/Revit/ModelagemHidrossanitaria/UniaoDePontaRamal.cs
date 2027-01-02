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
            internal ElementId Id { get; private set; }

            internal UniaoDePontaRamal(Pipe origem, PontaLivreRamal alvo, XYZ fimPrevisto, double dnRamal, bool contra)
            {
                _doc = origem.Document;
                _alvo = alvo;
                _tuboId = new ElementId(alvo.TuboId);
                _fimPrevisto = fimPrevisto;
                _dnRamal = dnRamal;
                _contra = contra;
                _transicao = new TransicaoRamal(dnRamal, alvo.DiametroMm, contra);
                if (!_transicao.Permitida) throw new InvalidOperationException("O traçado não insere redução.");
                Pipe tubo = Tubo();
                Connector destino = tubo.ConnectorManager.Lookup(alvo.ConectorId);
                var pontas = LeituraDeTubo.Pontas(tubo);
                if (origem.Id == tubo.Id || !Ligavel(tubo) || pontas.Length != 2 || destino == null || !Livre(destino) ||
                    !TemDn(destino, alvo.DiametroMm) ||
                    !Perto(destino.Origin, alvo.PosicaoMm.EmPes()) || SistemaId(tubo) != SistemaId(origem))
                    throw new InvalidOperationException(PontaMudou);
                _antes = destino.Origin;
                _peloFundo = !Perto(_antes, fimPrevisto);
                double desnivel = (contra ? -1 : 1) * _transicao.ExcentricidadeMaximaMm / Medida.MmPorPe;
                if (_peloFundo && !Perto(_antes, fimPrevisto + XYZ.BasisZ * desnivel))
                    throw new InvalidOperationException(PontaMudou);
                _oposta = pontas.Single(p => p.Id != alvo.ConectorId).Origin;
            }

            private Pipe Tubo() => _doc.GetElement(_tuboId) as Pipe ?? throw new InvalidOperationException(PontaMudou);

            internal void Ligar(Pipe ultimo)
            {
                Connector destino = Tubo().ConnectorManager.Lookup(_alvo.ConectorId);
                Connector fim = Ponta(ultimo, _fimPrevisto);
                var peca = _transicao.Necessaria ? CriarTransicao(fim, destino) : _doc.Create.NewUnionFitting(destino, fim);
                Id = peca.Id;
                _doc.Regenerate();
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
                Pipe tubo = Tubo();
                Connector destino = tubo.ConnectorManager.Lookup(_alvo.ConectorId);
                var portas = PortasEntre(_doc.GetElement(Id) as FamilyInstance, fim, destino, _dnRamal, _alvo.DiametroMm);
                if (portas == null)
                    throw new InvalidOperationException("A conexão de destino não manteve as duas portas ligadas aos tubos nos DNs previstos.");
                double excentricidade = _transicao.Necessaria ? ConferirPassagem(portas[0], portas[1]) : 0;
                XYZ oposta = ConferirExistente(tubo, _alvo.ConectorId, _oposta, _antes, _alvo.DiametroMm, "destino",
                    _transicao.Necessaria ? _transicao.RecuoMaximoMm : (double?)null, excentricidade);
                if (_transicao.Necessaria)
                {
                    double recuo = (_fimPrevisto - fim.Origin).DotProduct(eixo);
                    if (recuo < -ToleranciaPes || recuo > _transicao.RecuoMaximoMm / Medida.MmPorPe)
                        throw new InvalidOperationException("A transição recuou a ponta do ramal além do permitido.");
                    double sentido = _contra ? -1 : 1;
                    if ((inicio.Origin.Z - fim.Origin.Z) * sentido <= 0 ||
                        (destino.Origin.Z - oposta.Z) * sentido < -Medida.Epsilon / Medida.MmPorPe)
                        throw new InvalidOperationException("A transição deixaria um tubo sem queda ou em contrapendência.");
                }
                return excentricidade;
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
