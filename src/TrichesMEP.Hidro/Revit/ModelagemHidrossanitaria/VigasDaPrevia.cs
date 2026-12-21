using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class VigasDaPrevia
    {
        // A busca pode comprovar uma folga inferior até este valor. A aprovação não exige esta distância.
        internal const double AlcanceMm = 300;
        internal readonly HashSet<string> Interferencias = new HashSet<string>();
        internal readonly HashSet<string> Pendencias = new HashSet<string>();
        internal bool Concluida { get; private set; }
        internal bool TemVinculoDescarregado { get; private set; }
        internal double? FolgaMm { get; private set; }

        private sealed class Corpo : IDisposable
        {
            internal readonly Solid Solido;
            internal readonly XYZ Min, Max;
            internal readonly string Nome;
            internal Corpo(Solid solido, string nome)
            {
                Solido = solido;
                Nome = nome;
                using (var caixa = solido.GetBoundingBox())
                {
                    var extremos = Cantos(caixa.Min,caixa.Max).Select(caixa.Transform.OfPoint).ToArray();
                    Min = Minimo(extremos);
                    Max = Maximo(extremos);
                }
            }
            public void Dispose() => Solido.Dispose();
        }

        private static XYZ Minimo(XYZ[] p) => new XYZ(p.Min(a => a.X),p.Min(a => a.Y),p.Min(a => a.Z));
        private static XYZ Maximo(XYZ[] p) => new XYZ(p.Max(a => a.X),p.Max(a => a.Y),p.Max(a => a.Z));
        private static IEnumerable<XYZ> Cantos(XYZ min,XYZ max)
        {
            foreach (double x in new[]{ min.X,max.X })
            foreach (double y in new[]{ min.Y,max.Y })
            foreach (double z in new[]{ min.Z,max.Z })
                yield return new XYZ(x,y,z);
        }

        private static bool FalhaGeometrica(Exception e) => e is Autodesk.Revit.Exceptions.ApplicationException ||
            e is InvalidOperationException || e is ArgumentException;

        private List<Corpo> LerCorpos(Element e,Transform paraHost,string descricao, Options opcoes)
        {
            var corpos = new List<Corpo>();
            try
            {
                foreach (var par in CorpoImplantacao.Solidos(e.get_Geometry(opcoes),paraHost))
                    if (Math.Abs(par.Item1.Volume) > 1e-10)
                        corpos.Add(new Corpo(SolidUtils.CreateTransformed(par.Item1,par.Item2),descricao));
                if (corpos.Count == 0) Pendencias.Add($"{descricao} sem sólido físico para conferir a folga.");
            }
            catch (Exception ex) when (FalhaGeometrica(ex))
            { Pendencias.Add($"Geometria incompleta em {descricao}: {ex.Message}"); }
            return corpos;
        }

        internal void Conferir(Document doc,IEnumerable<Element> montados,IEnumerable<int> pecas,View vista,bool montagemCompleta)
        {
            if (!montagemCompleta) Pendencias.Add("A montagem tem tubos ou conexões pendentes. A folga abrange somente os sólidos montados.");
            var corpos = new List<Corpo>();
            using (var opcoes = new Options {DetailLevel = ViewDetailLevel.Fine})
            try
            {
                foreach (var e in montados)
                {
                    var nome = e is Pipe p ? $"Tubo DN {p.Diameter * Medida.MmPorPe:0}" : $"Conexão {((FamilyInstance)e).Symbol.FamilyName}";
                    corpos.AddRange(LerCorpos(e,Transform.Identity,nome,opcoes));
                }
                if (corpos.Count == 0) { Pendencias.Add("Sem geometria montada para conferir as vigas."); return; }
                var delta = new XYZ(1,1,1)*(AlcanceMm/Medida.MmPorPe);
                var min = Minimo(corpos.Select(c => c.Min).ToArray())-delta;
                var max = Maximo(corpos.Select(c => c.Max).ToArray())+delta;
                var opcoesPecas = pecas.Select(i => doc.GetElement(new ElementId(i))?.DesignOption).Where(o => o != null)
                    .GroupBy(o => o.get_Parameter(BuiltInParameter.OPTION_SET_ID)?.AsElementId()?.IntegerValue ?? -1)
                    .ToDictionary(g => g.Key,g => g.First().Id);
                double folga = AlcanceMm;
                bool Disponivel(Element elemento, Document fonte, ElementId fase, string caminho, out bool opcaoSecundariaVinculada)
                {
                    opcaoSecundariaVinculada = false;
                    var opcao = elemento.DesignOption;
                    if (opcao != null)
                    {
                        if (fonte == doc)
                        {
                            int conjunto = opcao.get_Parameter(BuiltInParameter.OPTION_SET_ID)?.AsElementId()?.IntegerValue ?? -1;
                            bool ativa = opcoesPecas.TryGetValue(conjunto,out var escolhida) ? opcao.Id == escolhida : opcao.IsPrimary;
                            if (!ativa) return false;
                        }
                        else opcaoSecundariaVinculada = !opcao.IsPrimary;
                    }
                    if (fase != null && fase != ElementId.InvalidElementId)
                    {
                        if (!elemento.HasPhases()) return true;
                        var estado = elemento.GetPhaseStatus(fase);
                        return estado == ElementOnPhaseStatus.Existing || estado == ElementOnPhaseStatus.New;
                    }
                    if (fonte != doc && fonte.Phases.Size > 1)
                        Pendencias.Add($"Fase da estrutura não identificada em {caminho}.");
                    return true;
                }
                void VerFonte(Document fonte,Transform t,ElementId fase,string caminho,HashSet<Document> ancestrais,bool opcaoPaiIncerta)
                {
                    var inversa = t.Inverse;
                    var extremos = Cantos(min,max).Select(inversa.OfPoint).ToArray();
                    using (var caixa = new Outline(Minimo(extremos),Maximo(extremos)))
                    using (var filtro = new BoundingBoxIntersectsFilter(caixa))
                    using (var busca = new FilteredElementCollector(fonte))
                    foreach (var viga in busca.OfCategory(BuiltInCategory.OST_StructuralFraming).WhereElementIsNotElementType().WherePasses(filtro))
                    {
                        if (!Disponivel(viga,fonte,fase,caminho,out bool secundaria)) continue;
                        if (opcaoPaiIncerta || secundaria)
                        {
                            Pendencias.Add($"Viga {viga.Id} em opção secundária de {caminho} dentro do volume de busca. Confira a opção exibida no vínculo.");
                            continue;
                        }
                        var nome = $"viga {viga.Id} ({caminho})";
                        foreach (var v in LerCorpos(viga,t,nome,opcoes))
                        using (v)
                        foreach (var c in corpos)
                        {
                            double dist = Separacao(c,v)*Medida.MmPorPe;
                            folga = Math.Min(folga,dist);
                            if (dist > 0) continue;
                            try
                            {
                                using (var comum = BooleanOperationsUtils.ExecuteBooleanOperation(v.Solido,c.Solido,BooleanOperationsType.Intersect))
                                    if (Math.Abs(comum.Volume) > 1e-9) Interferencias.Add($"{c.Nome} atravessa {nome}.");
                            }
                            catch (Exception ex) when (FalhaGeometrica(ex)) { Pendencias.Add($"Interseção não verificada entre {c.Nome} e {nome}."); }
                        }
                    }
                    using (var links = new FilteredElementCollector(fonte))
                    foreach (var link in links.OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
                    {
                        var tipo = fonte.GetElement(link.GetTypeId()) as RevitLinkType;
                        if (fonte != doc && tipo?.AttachmentType == AttachmentType.Overlay) continue;
                        if (!Disponivel(link,fonte,fase,caminho,out bool secundaria)) continue;
                        var sub = link.GetLinkDocument();
                        string local = $"{caminho} / {link.Name} [{link.Id}]";
                        if (sub == null)
                        {
                            TemVinculoDescarregado = true;
                            Pendencias.Add($"Vínculo descarregado em {local}. A estrutura desse vínculo está pendente.");
                            continue;
                        }
                        if (ancestrais.Contains(sub)) continue;
                        ElementId faseSub = null;
                        if (fase != null && fase != ElementId.InvalidElementId && tipo != null)
                            try { tipo.GetPhaseMap().TryGetValue(fase,out faseSub); }
                            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { /* Verificação conservadora das vigas locais. */ }
                        if (faseSub == null && sub.Phases.Size == 1) faseSub = sub.Phases.get_Item(0).Id;
                        VerFonte(sub,t.Multiply(link.GetTotalTransform()),faseSub,local,new HashSet<Document>(ancestrais){sub},
                            opcaoPaiIncerta || secundaria);
                    }
                }
                VerFonte(doc,Transform.Identity,vista.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId(),"modelo",new HashSet<Document>{doc},false);
                Concluida = Pendencias.Count == 0;
                if (Concluida) FolgaMm = folga;
            }
            catch (Exception ex) when (FalhaGeometrica(ex)) { Pendencias.Add($"Verificação das vigas incompleta: {ex.Message}"); }
            finally { foreach (var c in corpos) c.Dispose(); }
        }

        private static double Separacao(Corpo a,Corpo b)
        {
            double Intervalo(double ai,double af,double bi,double bf) => Math.Max(0,Math.Max(ai-bf,bi-af));
            return new XYZ(Intervalo(a.Min.X,a.Max.X,b.Min.X,b.Max.X),
                Intervalo(a.Min.Y,a.Max.Y,b.Min.Y,b.Max.Y),Intervalo(a.Min.Z,a.Max.Z,b.Min.Z,b.Max.Z)).GetLength();
        }
    }
}
