using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Conferência após o processamento de restrições e falhas do Revit no Commit.</summary>
    internal sealed class EstadoDoFixo
    {
        private readonly Element _fixo;
        private readonly Dictionary<int, Transform> _bocas = new Dictionary<int, Transform>();
        private readonly Dictionary<(int Local, ElementId Dono, int Porta), Transform> _vizinhos =
            new Dictionary<(int, ElementId, int), Transform>();

        internal EstadoDoFixo(Element fixo)
        {
            _fixo = fixo;
            foreach (var boca in ConectoresRevit.Pontas(fixo))
            {
                _bocas.Add(boca.Id, boca.CoordinateSystem);
                foreach (Connector vizinha in boca.AllRefs)
                {
                    if (vizinha.Owner.Id == fixo.Id || vizinha.Owner is MEPSystem || vizinha.ConnectorType == ConnectorType.Logical ||
                        vizinha.Domain != Domain.DomainPiping || !boca.IsConnectedTo(vizinha)) continue;
                    _vizinhos[(boca.Id, vizinha.Owner.Id, vizinha.Id)] = vizinha.CoordinateSystem;
                }
            }
        }

        /// <summary>Peça ligada ao fixo não acompanha o móvel: arrastaria o fixo ou se soltaria dele.</summary>
        internal void RecusarAcompanhantes(IEnumerable<ElementId> acompanhantes)
        {
            var ligada = _vizinhos.Keys.Select(p => MangueiraAdaptativa.IdDaPeca(_fixo.Document.GetElement(p.Dono)))
                .Intersect(acompanhantes).FirstOrDefault();
            if (ligada != null)
                throw new InvalidOperationException($"A peça {ligada} está ligada ao elemento fixo e não pode acompanhar o móvel. " +
                    "Repita o comando e mova só o elemento escolhido, ou desconecte essa peça do fixo.");
        }

        internal void Conferir()
        {
            if (!_fixo.IsValidObject || _bocas.Any(p => !MesmoQuadro(ConectoresRevit.DoRevit(_fixo, p.Key), p.Value)))
                throw new InvalidOperationException("O movimento alteraria a posição ou a orientação do elemento fixo.");
            foreach (var p in _vizinhos)
            {
                Connector boca = ConectoresRevit.DoRevit(_fixo, p.Key.Local);
                Connector vizinha = ConectoresRevit.DoRevit(_fixo.Document.GetElement(p.Key.Dono), p.Key.Porta);
                if (!MesmoQuadro(vizinha, p.Value) || !boca.IsConnectedTo(vizinha))
                    throw new InvalidOperationException("O movimento alteraria uma ligação existente do elemento fixo.");
            }
        }

        private static bool MesmoQuadro(Connector c, Transform antes) => c != null &&
            c.Origin.DistanceTo(antes.Origin) <= 0.01 / Medida.MmPorPe &&
            c.CoordinateSystem.BasisZ.AngleTo(antes.BasisZ) <= ToleranciaMep.OrientacaoRad &&
            c.CoordinateSystem.BasisX.AngleTo(antes.BasisX) <= ToleranciaMep.OrientacaoRad;
    }
}
