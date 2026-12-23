using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Sobe ou desce (subida negativa) a chegada até a primeira prumada ou ponta livre, mantendo as ligações a montante.</summary>
    internal sealed class ElevacaoDaChegada
    {
        private const double ToleranciaPes = 0.5 / Medida.MmPorPe;
        private readonly Document _doc;
        private readonly ElementId _ramal;
        private readonly int _boca;
        private readonly XYZ _subida;
        private readonly HashSet<ElementId> _moveis = new HashSet<ElementId>();
        private readonly Dictionary<ElementId, EstadoDeTrechoMep> _antes = new Dictionary<ElementId, EstadoDeTrechoMep>();
        private ElementId _prumada;
        private int _portaMovel;

        private ElevacaoDaChegada(Pipe ramal, int boca, double subidaMm)
        {
            _doc = ramal.Document;
            _ramal = ramal.Id;
            _boca = boca;
            _subida = XYZ.BasisZ * (subidaMm / Medida.MmPorPe);
        }

        internal static ElevacaoDaChegada Preparar(Pipe ramal, Pipe principal, int indiceMantido, double subidaMm)
        {
            var eixo = (Line)((LocationCurve)ramal.Location).Curve;
            var boca = ConexoesDaPrevia.Ponta(ramal, eixo.GetEndPoint(1 - indiceMantido));
            var chegada = new ElevacaoDaChegada(ramal, boca.Id, subidaMm);
            chegada.SeguirAtePrumada(principal.Id);
            return chegada;
        }

        private void SeguirAtePrumada(ElementId principal)
        {
            (ElementId Elemento, int Porta) entrada = (_ramal, _boca);
            while (true)
            {
                var elemento = _doc.GetElement(entrada.Elemento);
                if (elemento.Id == principal || _antes.ContainsKey(elemento.Id))
                    throw new InvalidOperationException("A chegada já retorna à rede selecionada. A " + Sentido + " deslocaria o subcoletor ou fecharia um circuito.");
                if (!EstadoDeTrechoMep.TuboOuConexao(elemento) || elemento.Pinned || elemento.GroupId != ElementId.InvalidElementId)
                    throw new InvalidOperationException("A " + Sentido + " alcançaria um aparelho, elemento fixado ou grupo antes da prumada.");
                var estado = new EstadoDeTrechoMep(elemento);
                if (estado.Portas.Count > 2 || estado.Portas.Values.Any(p => !p.Ponta || p.Ligacoes.Count > 1))
                    throw new InvalidOperationException("A chegada tem uma derivação antes da prumada. Mover esse trecho também deslocaria outro ramal.");
                _antes.Add(elemento.Id, estado);

                if (elemento is Pipe tubo)
                {
                    if (tubo.IsPlaceholder || !((tubo.Location as LocationCurve)?.Curve is Line linha))
                        throw new InvalidOperationException("A elevação exige tubos físicos retos no trecho de chegada.");
                    // Em prumadas longas, a deriva absoluta pode exceder 0,5 mm mesmo com o eixo praticamente vertical.
                    bool prumada = PlanoInspecao.EhColuna(linha.GetEndPoint(0).EmMm(), linha.GetEndPoint(1).EmMm())
                        || linha.Direction.CrossProduct(XYZ.BasisZ).GetLength() <= 1e-4;
                    if (elemento.Id != _ramal && prumada)
                    {
                        _prumada = tubo.Id;
                        _portaMovel = entrada.Porta;
                        var fixa = estado.Portas.Single(p => p.Key != _portaMovel).Value;
                        XYZ vao = fixa.Origem - estado.Portas[_portaMovel].Origem;
                        if ((vao - _subida).DotProduct(vao.Normalize()) <= _doc.Application.ShortCurveTolerance)
                            throw new InvalidOperationException("A " + Sentido + " necessária ultrapassa o comprimento disponível da prumada.");
                        foreach (var vizinha in fixa.Ligacoes)
                        {
                            if (_antes.ContainsKey(vizinha.Elemento))
                                throw new InvalidOperationException("A prumada retorna ao trecho de chegada. A " + Sentido + " moveria sua outra extremidade.");
                            _antes.Add(vizinha.Elemento, new EstadoDeTrechoMep(_doc.GetElement(vizinha.Elemento)));
                        }
                        return;
                    }
                }
                _moveis.Add(elemento.Id);
                var vizinhos = estado.Portas.Where(p => p.Key != entrada.Porta).SelectMany(p => p.Value.Ligacoes).ToList();
                if (vizinhos.Count == 0) return;
                entrada = vizinhos.Single();
            }
        }

        private string Sentido => _subida.Z < 0 ? "descida" : "subida";

        internal string Alcance
        {
            get
            {
                int tubos = _moveis.Count(id => _antes[id].Tubo), pecas = _moveis.Count - tubos;
                string trecho = tubos == 1 ? "1 tubo" : tubos + " tubos";
                if (pecas > 0) trecho += pecas == 1 ? " e 1 conexão" : " e " + pecas + " conexões";
                return "O trecho que " + (_subida.Z < 0 ? "desce" : "sobe") + " contém " + trecho + "." + (_prumada == null ? "" :
                    " Uma ponta da prumada acompanha a " + Sentido + ". A outra permanece na cota atual.");
            }
        }

        internal void Elevar()
        {
            // Soltar apenas o encontro com a prumada impede o Revit de arrastar a rede no pavimento superior.
            var vizinha = _prumada == null ? default : _antes[_prumada].Portas[_portaMovel].Ligacoes.Single();
            Connector Porta(ElementId id, int porta) => ConectoresRevit.DoRevit(_doc.GetElement(id), porta);
            if (_prumada != null)
                Porta(_prumada, _portaMovel).DisconnectFrom(Porta(vizinha.Elemento, vizinha.Porta));
            ElementTransformUtils.MoveElements(_doc, _moveis, _subida);
            if (_prumada != null)
            {
                var local = (LocationCurve)_doc.GetElement(_prumada).Location;
                var portas = _antes[_prumada].Portas;
                XYZ movel = portas[_portaMovel].Origem, fixa = portas.Single(p => p.Key != _portaMovel).Value.Origem;
                bool moverInicio = local.Curve.GetEndPoint(0).DistanceTo(movel) < local.Curve.GetEndPoint(0).DistanceTo(fixa);
                local.Curve = moverInicio ? Line.CreateBound(movel + _subida, fixa) : Line.CreateBound(fixa, movel + _subida);
                _doc.Regenerate();
                Porta(_prumada, _portaMovel).ConnectTo(Porta(vizinha.Elemento, vizinha.Porta));
            }
            _doc.Regenerate();
            Conferir(aposUniao: false);
        }

        internal void Conferir() => Conferir(aposUniao: true);

        private void Conferir(bool aposUniao)
        {
            const string falha = "O Revit alteraria uma ligação, a posição ou a inclinação fora do ajuste previsto para a chegada.";
            foreach (var par in _antes)
            {
                var elemento = _doc.GetElement(par.Key);
                if (elemento == null) throw new InvalidOperationException(falha);
                var atual = new EstadoDeTrechoMep(elemento);
                var original = par.Value;
                if (atual.Tipo != original.Tipo || atual.Portas.Count != original.Portas.Count || atual.Diametro != original.Diametro ||
                    ((!aposUniao || par.Key != _ramal) && atual.TipoDeSistema != original.TipoDeSistema)) throw new InvalidOperationException(falha);
                foreach (var porta in original.Portas)
                {
                    // A própria montagem confere a nova boca do ramal após seu corte ou prolongamento.
                    if (aposUniao && par.Key == _ramal && porta.Key == _boca) continue;
                    bool subir = _moveis.Contains(par.Key) || (par.Key == _prumada && porta.Key == _portaMovel);
                    XYZ esperado = porta.Value.Origem + (subir ? _subida : XYZ.Zero);
                    if (!atual.Portas.TryGetValue(porta.Key, out var depois) ||
                        esperado.DistanceTo(depois.Origem) > ToleranciaPes || porta.Value.Normal.AngleTo(depois.Normal) > 1e-4 ||
                        !depois.Ligacoes.SetEquals(porta.Value.Ligacoes)) throw new InvalidOperationException(falha);
                }
            }
        }
    }
}
