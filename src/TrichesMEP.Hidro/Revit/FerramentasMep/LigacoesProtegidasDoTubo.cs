using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Guarda a posição e a orientação dos conectores vizinhos, inclusive nas tomadas do corpo.
    /// Com <c>acompanhar</c>, como no plugin de referência, o tubo anda com a ponta ligada e o Revit leva o vizinho junto:
    /// confere-se a mesma ligação e a posição do vizinho em relação ao tubo, sem a orientação, que muda com a declividade.</summary>
    internal sealed class LigacoesProtegidasDoTubo
    {
        private readonly Pipe _tubo;
        private readonly int? _bocaDeEncaixe;
        private readonly bool _protegerSistemas;
        private readonly bool _acompanhar;
        private readonly Dictionary<(int Local, int Dono, int Porta), (XYZ Origem, XYZ Normal, XYZ EixoX, ElementId Sistema)> _antes;

        internal LigacoesProtegidasDoTubo(Pipe tubo, int? bocaDeEncaixe = null, bool protegerSistemas = false, bool acompanhar = false)
        {
            _tubo = tubo;
            _bocaDeEncaixe = bocaDeEncaixe;
            _protegerSistemas = protegerSistemas;
            _acompanhar = acompanhar;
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
                    (!_acompanhar && (atual.Normal.AngleTo(par.Value.Normal) > 1e-4 || atual.EixoX.AngleTo(par.Value.EixoX) > 1e-4)))
                    throw new InvalidOperationException("A operação alteraria a ligação, a posição ou a orientação de um conector vizinho.");
                if (par.Value.Sistema != null && atual.Sistema != par.Value.Sistema)
                    throw new InvalidOperationException("A união dos tubos alteraria o tipo de sistema de uma rede vizinha.");
            }
        }

        private Dictionary<(int, int, int), (XYZ Origem, XYZ Normal, XYZ EixoX, ElementId Sistema)> Ler()
        {
            var ligacoes = new Dictionary<(int, int, int), (XYZ, XYZ, XYZ, ElementId)>();
            XYZ mantida = _acompanhar ? ConectoresRevit.Pontas(_tubo).Where(c => c.Id != _bocaDeEncaixe).OrderBy(c => c.Id).First().Origin : null;
            foreach (Connector local in _tubo.ConnectorManager.Connectors)
            {
                if (local.Id == _bocaDeEncaixe || local.ConnectorType == ConnectorType.Logical || local.Domain != Domain.DomainPiping) continue;
                foreach (Connector outra in local.AllRefs)
                {
                    if (outra.Owner.Id == _tubo.Id || outra.Owner is MEPSystem || outra.ConnectorType == ConnectorType.Logical ||
                        outra.Domain != Domain.DomainPiping || !local.IsConnectedTo(outra)) continue;
                    Transform quadro = outra.CoordinateSystem;
                    var sistema = _protegerSistemas ? outra.MEPSystem?.GetTypeId() : null;
                    // Ao acompanhar, a posição vale em relação ao próprio tubo, que também se move. Na tomada do corpo, o conector de
                    // curva pode andar com o comprimento do tubo até o commit: vale a distância da tomada até a ponta mantida.
                    XYZ origem = !_acompanhar ? quadro.Origin :
                        local.ConnectorType == ConnectorType.Curve ? new XYZ(quadro.Origin.DistanceTo(mantida), 0, 0) :
                        quadro.Origin - local.Origin;
                    ligacoes.Add((local.Id, outra.Owner.Id.IntegerValue, outra.Id), (origem, quadro.BasisZ, quadro.BasisX, sistema));
                }
            }
            return ligacoes;
        }
    }
}
