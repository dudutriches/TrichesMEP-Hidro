using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class FluxoApagarSistema
    {
        internal static void Executar(UIDocument ui)
        {
            var filtro = new FiltroDeSistema(ui.Document);
            IReadOnlyList<Element> selecao = ui.Selection.GetElementIds().Select(ui.Document.GetElement).Where(filtro.AllowElement).ToList();
            if (selecao.Count == 0)
                selecao = SelecaoMep.PedirVarios(ui, filtro, "Selecione os elementos dos sistemas de tubulação que deseja apagar");
            int quantidade = Apagar(ui.Document, selecao);
            Dialogos.Aviso(quantidade == 0 ? "A seleção não contém sistemas de tubulação." :
                quantidade == 1 ? "1 sistema de tubulação apagado." : $"{quantidade} sistemas de tubulação apagados.");
        }

        internal static int Apagar(Document doc, IEnumerable<Element> selecionados)
        {
            var sistemas = new HashSet<ElementId>();
            foreach (var e in selecionados)
            {
                if (e == null || !e.IsValidObject || !doc.Equals(e.Document) || e is ElementType) continue;
                if (e is PipingSystem sistema) sistemas.Add(sistema.Id);
                if (e is MEPCurve curva && curva.MEPSystem is PipingSystem rede) sistemas.Add(rede.Id);
                foreach (var boca in Bocas(e).Where(c => c.Domain == Domain.DomainPiping))
                    if (boca.MEPSystem is PipingSystem daBoca) sistemas.Add(daBoca.Id);
            }
            if (sistemas.Count == 0) return 0;

            OperacoesMep.EmTransacao(doc, "Apagar sistema", () =>
            {
                var membros = new HashSet<ElementId>();
                var dependentes = new List<ElementId>();
                foreach (var id in sistemas)
                {
                    var sistema = (PipingSystem)doc.GetElement(id);
                    dependentes.AddRange(sistema.GetDependentElements(null));
                    foreach (Element e in sistema.PipingNetwork) membros.Add(e.Id);
                    foreach (Element e in sistema.Elements) membros.Add(e.Id);
                    if (sistema.BaseEquipment != null) membros.Add(sistema.BaseEquipment.Id);
                }
                var antes = membros.ToDictionary(id => id, id => new EstadoFisico(doc.GetElement(id), sistemas));
                var permitidos = new HashSet<ElementId>(sistemas);
                foreach (var grupo in dependentes.GroupBy(id => id))
                    if (grupo.Count() == 1 && !membros.Contains(grupo.Key) && RegistroInterno(doc.GetElement(grupo.Key)))
                        permitidos.Add(grupo.Key);
                var apagados = doc.Delete(sistemas);
                if (!sistemas.IsSubsetOf(apagados) || !permitidos.IsSupersetOf(apagados))
                    throw new InvalidOperationException("O Revit incluiria outros elementos na exclusão dos sistemas. A operação foi desfeita.");
                doc.Regenerate();
                if (sistemas.Any(id => doc.GetElement(id) != null))
                    throw new InvalidOperationException("O Revit manteve um dos sistemas selecionados. A operação foi desfeita.");
                foreach (var par in antes)
                    if (!par.Value.Confere(doc.GetElement(par.Key), sistemas))
                        throw new InvalidOperationException("A exclusão alteraria uma peça ou uma ligação física da rede. A operação foi desfeita.");
            });
            return sistemas.Count;
        }

        // No Revit 2023, a exclusão de uma PipingSystem remove também seu registro interno,
        // exposto como Element sem categoria, nome, tipo ou vista. Só autorizamos esse perfil
        // quando ele já figurava entre os dependentes de um único alvo antes de chamar Delete.
        private static bool RegistroInterno(Element e) => e != null && e.GetType() == typeof(Element) &&
            e.Category == null && string.IsNullOrEmpty(e.Name) && e.GetTypeId() == ElementId.InvalidElementId &&
            e.OwnerViewId == ElementId.InvalidElementId && e.GroupId == ElementId.InvalidElementId &&
            e.AssemblyInstanceId == ElementId.InvalidElementId && e.GetEntitySchemaGuids().Count == 0;

        private static IEnumerable<Connector> Bocas(Element e)
        {
            var gerente = (e as MEPCurve)?.ConnectorManager ?? (e as FamilyInstance)?.MEPModel?.ConnectorManager ??
                (e as FabricationPart)?.ConnectorManager;
            return gerente?.Connectors.Cast<Connector>().Where(c => c.ConnectorType != ConnectorType.Logical &&
                c.ConnectorType != ConnectorType.Reference && c.ConnectorType != ConnectorType.NodeReference) ?? Enumerable.Empty<Connector>();
        }

        private sealed class FiltroDeSistema : ISelectionFilter
        {
            private readonly Document _doc;
            internal FiltroDeSistema(Document doc) { _doc = doc; }
            public bool AllowElement(Element e) => e != null && e.IsValidObject && _doc.Equals(e.Document) &&
                !(e is ElementType) && (e is PipingSystem || Bocas(e).Any(c => c.Domain == Domain.DomainPiping));
            public bool AllowReference(Reference referencia, XYZ ponto) => false;
        }

        private sealed class EstadoFisico
        {
            private readonly ElementId _tipo;
            private readonly Dictionary<int, (XYZ Centro, double Raio)> _bocas;
            private readonly Dictionary<int, ElementId> _outrosSistemas;
            private readonly HashSet<(int Porta, int Dono, int Vizinha)> _ligacoes;

            internal EstadoFisico(Element e, HashSet<ElementId> sistemasApagados)
            {
                _tipo = e.GetTypeId();
                _bocas = new Dictionary<int, (XYZ, double)>();
                _outrosSistemas = new Dictionary<int, ElementId>();
                _ligacoes = new HashSet<(int, int, int)>();
                foreach (var c in Bocas(e))
                {
                    bool redonda = c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End &&
                        c.Shape == ConnectorProfileType.Round;
                    _bocas.Add(c.Id, (c.Origin, redonda ? c.Radius : 0));
                    // Um equipamento do sistema excluído também pode pertencer a outra rede por outra porta.
                    if (c.Domain == Domain.DomainPiping && c.MEPSystem is PipingSystem outro && !sistemasApagados.Contains(outro.Id))
                        _outrosSistemas.Add(c.Id, outro.Id);
                    foreach (Connector vizinha in c.AllRefs)
                        if (vizinha.Owner.Id != e.Id && !(vizinha.Owner is MEPSystem) &&
                            vizinha.ConnectorType != ConnectorType.Logical && c.IsConnectedTo(vizinha))
                            _ligacoes.Add((c.Id, vizinha.Owner.Id.IntegerValue, vizinha.Id));
                }
            }

            internal bool Confere(Element e, HashSet<ElementId> sistemasApagados)
            {
                if (e == null || e.GetTypeId() != _tipo) return false;
                var atual = new EstadoFisico(e, sistemasApagados);
                return _bocas.Count == atual._bocas.Count && _ligacoes.SetEquals(atual._ligacoes) &&
                    _outrosSistemas.All(p => atual._outrosSistemas.TryGetValue(p.Key, out var id) && id == p.Value) &&
                    _bocas.All(p => atual._bocas.TryGetValue(p.Key, out var boca) &&
                        p.Value.Centro.DistanceTo(boca.Centro) < 1e-6 && Math.Abs(p.Value.Raio - boca.Raio) < 1e-6);
            }
        }
    }
}
