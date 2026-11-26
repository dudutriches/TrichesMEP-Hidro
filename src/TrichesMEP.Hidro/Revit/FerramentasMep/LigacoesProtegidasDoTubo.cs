using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Guarda a posição e a orientação dos conectores vizinhos, inclusive nas tomadas do corpo.</summary>
    internal sealed class LigacoesProtegidasDoTubo
    {
        private readonly Pipe _tubo;
        private readonly int? _bocaDeEncaixe;
        private readonly Dictionary<(int Local, int Dono, int Porta), (XYZ Origem, XYZ Normal, XYZ EixoX)> _antes;

        internal LigacoesProtegidasDoTubo(Pipe tubo, int? bocaDeEncaixe = null)
        {
            _tubo = tubo;
            _bocaDeEncaixe = bocaDeEncaixe;
            _antes = Ler();
        }

        internal void Conferir(double toleranciaPes)
        {
            var depois = Ler();
            if (depois.Count != _antes.Count)
                throw new InvalidOperationException("A operação alteraria as ligações físicas existentes no tubo.");
            foreach (var par in _antes)
            {
                if (!depois.TryGetValue(par.Key, out var atual) || atual.Origem.DistanceTo(par.Value.Origem) > toleranciaPes ||
                    atual.Normal.AngleTo(par.Value.Normal) > 1e-4 || atual.EixoX.AngleTo(par.Value.EixoX) > 1e-4)
                    throw new InvalidOperationException("A operação alteraria a ligação, a posição ou a orientação de um conector vizinho.");
            }
        }

        private Dictionary<(int, int, int), (XYZ Origem, XYZ Normal, XYZ EixoX)> Ler()
        {
            var ligacoes = new Dictionary<(int, int, int), (XYZ, XYZ, XYZ)>();
            foreach (Connector local in _tubo.ConnectorManager.Connectors)
            {
                if (local.Id == _bocaDeEncaixe || local.ConnectorType == ConnectorType.Logical || local.Domain != Domain.DomainPiping) continue;
                foreach (Connector outra in local.AllRefs)
                {
                    if (outra.Owner.Id == _tubo.Id || outra.Owner is MEPSystem || outra.ConnectorType == ConnectorType.Logical ||
                        outra.Domain != Domain.DomainPiping || !local.IsConnectedTo(outra)) continue;
                    Transform quadro = outra.CoordinateSystem;
                    ligacoes.Add((local.Id, outra.Owner.Id.IntegerValue, outra.Id), (quadro.Origin, quadro.BasisZ, quadro.BasisX));
                }
            }
            return ligacoes;
        }
    }
}
