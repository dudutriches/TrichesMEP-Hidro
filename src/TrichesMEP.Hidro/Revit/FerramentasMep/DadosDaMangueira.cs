using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class DadosDaMangueira
    {
        internal const string Referencia = "Referência Haenke";
        internal const string Femea = "Fêmea giratória";
        internal const string Macho = "Macho fixo";

        // Tipo, nível, elevação e plano são determinados pela nova hospedagem.
        private static readonly HashSet<BuiltInParameter> Colocacao = new HashSet<BuiltInParameter>
        {
            BuiltInParameter.ELEM_FAMILY_PARAM, BuiltInParameter.ELEM_TYPE_PARAM, BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM,
            BuiltInParameter.FAMILY_LEVEL_PARAM, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM,
            BuiltInParameter.INSTANCE_ELEVATION_PARAM, BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM,
            BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM, BuiltInParameter.SKETCH_PLANE_PARAM, BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM,
        };

        internal static void Copiar(FamilyInstance origem, FamilyInstance destino)
        {
            foreach (Parameter p in origem.Parameters)
            {
                if (p.GetAssociatedGlobalParameter() != ElementId.InvalidElementId)
                    throw new InvalidOperationException("O parâmetro " + p.Definition.Name + " está associado a um parâmetro global. Conserve a instância original.");
                if (p.IsReadOnly || !p.HasValue || p.StorageType == StorageType.None) continue;
                int id = p.Id.IntegerValue;
                if (id < 0 && Colocacao.Contains((BuiltInParameter)id)) continue;
                Parameter outro;
                if (id < 0) outro = destino.get_Parameter((BuiltInParameter)id);
                else if (p.IsShared) outro = destino.get_Parameter(p.GUID);
                else outro = destino.GetParameters(p.Definition.Name).SingleOrDefault(q =>
                    q.StorageType == p.StorageType && q.Definition.GetDataType() == p.Definition.GetDataType());
                if (outro == null || outro.StorageType != p.StorageType || !Transferir(p, outro))
                    throw new InvalidOperationException("O parâmetro de instância " + p.Definition.Name + " não pôde ser preservado.");
            }
            // Em famílias baseadas em plano o nível de tabela pode ser diferente do hospedeiro.
            Parameter nivel = destino.get_Parameter(BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM);
            ElementId anterior = NivelDeTabela(origem);
            if (anterior != ElementId.InvalidElementId && NivelDeTabela(destino) != anterior)
            {
                if (nivel == null || nivel.IsReadOnly || !nivel.Set(anterior) || NivelDeTabela(destino) != anterior)
                    throw new InvalidOperationException("A nova hospedagem não permite preservar o nível de tabela da mangueira.");
            }
            if (origem.CreatedPhaseId != destino.CreatedPhaseId || origem.DemolishedPhaseId != destino.DemolishedPhaseId)
                throw new InvalidOperationException("A nova hospedagem não permite preservar as fases da mangueira.");
        }

        private static ElementId NivelDeTabela(FamilyInstance f)
        {
            var nivel = f.get_Parameter(BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM)?.AsElementId();
            return nivel != null && nivel != ElementId.InvalidElementId ? nivel : f.LevelId;
        }

        internal static void CopiarExibicao(FamilyInstance origem, FamilyInstance destino)
        {
            using (var padrao = new OverrideGraphicSettings())
            foreach (View vista in new FilteredElementCollector(origem.Document).OfClass(typeof(View)))
            {
                if (vista.IsTemplate || !vista.AreGraphicsOverridesAllowed()) continue;
                using (var estilo = vista.GetElementOverrides(origem.Id))
                {
                    if (TemSobreposicao(estilo, padrao)) vista.SetElementOverrides(destino.Id, estilo);
                }
                if (origem.IsHidden(vista)) vista.HideElements(new[] { destino.Id });
            }
        }

        private static bool TemSobreposicao(OverrideGraphicSettings a, OverrideGraphicSettings padrao) =>
            a.CutLineColor.IsValid || a.ProjectionLineColor.IsValid || a.CutForegroundPatternColor.IsValid ||
            a.CutBackgroundPatternColor.IsValid || a.SurfaceForegroundPatternColor.IsValid || a.SurfaceBackgroundPatternColor.IsValid ||
            a.CutLinePatternId != padrao.CutLinePatternId || a.ProjectionLinePatternId != padrao.ProjectionLinePatternId ||
            a.CutForegroundPatternId != padrao.CutForegroundPatternId || a.CutBackgroundPatternId != padrao.CutBackgroundPatternId ||
            a.SurfaceForegroundPatternId != padrao.SurfaceForegroundPatternId || a.SurfaceBackgroundPatternId != padrao.SurfaceBackgroundPatternId ||
            a.CutLineWeight != padrao.CutLineWeight || a.ProjectionLineWeight != padrao.ProjectionLineWeight ||
            a.DetailLevel != padrao.DetailLevel || a.Halftone != padrao.Halftone || a.Transparency != padrao.Transparency ||
            a.IsCutForegroundPatternVisible != padrao.IsCutForegroundPatternVisible || a.IsCutBackgroundPatternVisible != padrao.IsCutBackgroundPatternVisible ||
            a.IsSurfaceForegroundPatternVisible != padrao.IsSurfaceForegroundPatternVisible || a.IsSurfaceBackgroundPatternVisible != padrao.IsSurfaceBackgroundPatternVisible;

        private static bool Transferir(Parameter p, Parameter q)
        {
            switch (p.StorageType)
            {
                case StorageType.Double:
                    double numero = p.AsDouble();
                    return Math.Abs(numero - q.AsDouble()) <= 1e-10 || (!q.IsReadOnly && q.Set(numero));
                case StorageType.Integer:
                    return p.AsInteger() == q.AsInteger() || (!q.IsReadOnly && q.Set(p.AsInteger()));
                case StorageType.String:
                    return p.AsString() == q.AsString() || (!q.IsReadOnly && q.Set(p.AsString() ?? ""));
                case StorageType.ElementId:
                    return p.AsElementId() == q.AsElementId() || (!q.IsReadOnly && q.Set(p.AsElementId()));
                default: return false;
            }
        }
    }
}
