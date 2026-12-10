using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Retrato dos conectores físicos e de suas ligações antes de mover um trecho.</summary>
    internal sealed class EstadoDeTrechoMep
    {
        internal readonly ElementId Tipo, Rede, TipoDeSistema;
        internal readonly double Diametro;
        internal readonly bool Tubo;
        internal readonly Dictionary<int, Porta> Portas;

        internal static bool TuboOuConexao(Element elemento) => elemento is Pipe || (elemento is FamilyInstance
            && elemento.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_PipeFitting);

        internal EstadoDeTrechoMep(Element elemento)
        {
            Tipo = elemento.GetTypeId();
            var tubo = elemento as Pipe;
            Tubo = tubo != null;
            Rede = tubo?.MEPSystem?.Id;
            TipoDeSistema = tubo == null ? null : MontadorRamal.Sistema(tubo)?.Id;
            Diametro = tubo?.Diameter ?? 0;
            var gerente = tubo?.ConnectorManager ?? (elemento as FamilyInstance)?.MEPModel?.ConnectorManager;
            Portas = gerente?.Connectors.Cast<Connector>().Where(Fisica).ToDictionary(c => c.Id, c => new Porta(c));
            if (Portas == null || Portas.Count == 0)
                throw new InvalidOperationException("A seleção contém uma peça sem conectores físicos de tubulação.");
        }

        private static bool Fisica(Connector c) => c.Domain == Domain.DomainPiping && c.ConnectorType != ConnectorType.Logical;

        internal sealed class Porta
        {
            internal readonly XYZ Origem, Normal;
            internal readonly bool Ponta;
            internal readonly HashSet<(ElementId Elemento, int Porta)> Ligacoes;

            internal Porta(Connector conector)
            {
                Origem = conector.Origin;
                Normal = conector.CoordinateSystem.BasisZ;
                Ponta = conector.ConnectorType == ConnectorType.End;
                Ligacoes = new HashSet<(ElementId, int)>();
                foreach (Connector vizinha in conector.AllRefs)
                {
                    if (!Fisica(vizinha) || vizinha.Owner.Id == conector.Owner.Id || vizinha.Owner is MEPSystem
                        || !conector.IsConnectedTo(vizinha)) continue;
                    if (!vizinha.IsConnectedTo(conector)) throw new InvalidOperationException("Há uma ligação de tubulação sem reciprocidade.");
                    Ligacoes.Add((vizinha.Owner.Id, vizinha.Id));
                }
            }
        }
    }
}
