using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal sealed class AtualizadorMangueiras : IUpdater
    {
        private readonly UpdaterId _id;
        private readonly ConditionalWeakTable<Document, IndiceDeApoios> _indices = new ConditionalWeakTable<Document, IndiceDeApoios>();

        internal AtualizadorMangueiras(AddInId dono)
        {
            _id = new UpdaterId(dono, new Guid("45ee87eb-2ee0-4619-b323-f193500eb1bd"));
        }

        internal void RegistrarGatilhos(Document apenasNesteProjeto = null)
        {
            var familias = new ElementCategoryFilter(BuiltInCategory.OST_GenericModel);
            void Ouvir(ElementFilter filtro, ChangeType tipo)
            {
                if (apenasNesteProjeto == null) UpdaterRegistry.AddTrigger(_id, filtro, tipo);
                else UpdaterRegistry.AddTrigger(_id, apenasNesteProjeto, filtro, tipo);
            }
            Ouvir(familias, Element.GetChangeTypeGeometry());
            Ouvir(familias, Element.GetChangeTypeElementAddition());
            // Uma desconexão pode chegar somente como alteração de um dos bocais compartilhados.
            Ouvir(new ElementCategoryFilter(BuiltInCategory.OST_PipeFitting), Element.GetChangeTypeAny());
            Ouvir(new ElementCategoryFilter(BuiltInCategory.OST_AdaptivePoints), Element.GetChangeTypeAny());
            Ouvir(new ElementCategoryFilter(BuiltInCategory.OST_ReferencePoints), Element.GetChangeTypeAny());
        }

        public void Execute(UpdaterData dados)
        {
            Document doc = dados.GetDocument();
            if (doc.IsFamilyDocument || doc.IsLinked || doc.IsReadOnly) return;
            var indice = _indices.GetValue(doc, _ => new IndiceDeApoios());
            var familias = new HashSet<int>();
            var apoios = new List<int>();
            foreach (ElementId id in dados.GetAddedElementIds().Concat(dados.GetModifiedElementIds()))
            {
                Element el = doc.GetElement(id);
                if (el is FamilyInstance fi)
                {
                    var corpo = fi.SuperComponent as FamilyInstance ?? fi;
                    if (UsaMedicao(corpo)) familias.Add(corpo.Id.IntegerValue);
                }
                else if (el is ReferencePoint) apoios.Add(id.IntegerValue);
            }
            foreach (int id in familias) indice.Indexar((FamilyInstance)doc.GetElement(new ElementId(id)));
            foreach (int ponto in apoios)
            {
                if (!indice.Pais.ContainsKey(ponto) && !indice.Carregado) indice.Carregar(doc);
                if (indice.Pais.TryGetValue(ponto, out int pai)) familias.Add(pai);
            }
            foreach (int id in familias)
                Atualizar(doc.GetElement(new ElementId(id)) as FamilyInstance);
        }

        private static bool UsaMedicao(FamilyInstance fi)
        {
            return fi?.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_GenericModel &&
                fi.Symbol.Family.FamilyPlacementType == FamilyPlacementType.Adaptive &&
                fi.Symbol.LookupParameter(DadosDaMangueira.Referencia)?.AsString()?.StartsWith("TFINOXG-3/4x", StringComparison.Ordinal) == true &&
                fi.Symbol.LookupParameter("Método de medição")?.AsString() == "Eixo da trança + projeção dos terminais";
        }

        private static void Atualizar(FamilyInstance fi)
        {
            if (!UsaMedicao(fi)) return;
            var mangueira = MangueiraAdaptativa.Identificar(fi);
            if (mangueira == null) return;
            var medida = fi.LookupParameter("Comprimento instalado");
            var projecao = fi.Symbol.LookupParameter("Projeção dos dois terminais");
            if (medida?.StorageType == StorageType.Double && !medida.IsReadOnly && projecao?.StorageType == StorageType.Double)
            {
                var pontos = AdaptiveComponentInstanceUtils.GetInstancePlacementPointElementRefIds(fi)
                    .Select(id => ((ReferencePoint)fi.Document.GetElement(id)).Position).ToList();
                // A CurveByPoints da família usa esta Hermite sem condições de tangência impostas nas pontas.
                using (var eixo = HermiteSpline.Create(pontos, false))
                {
                    double total = eixo.Length + projecao.AsDouble();
                    if (Math.Abs(total - medida.AsDouble()) > 0.00001 / Medida.MmPorPe && !medida.Set(total))
                        throw new InvalidOperationException("O Revit recusou o comprimento instalado da mangueira " + fi.Id + ".");
                }
            }
            mangueira.SincronizarFixacaoDasPontas();
        }

        private sealed class IndiceDeApoios
        {
            internal readonly Dictionary<int, int> Pais = new Dictionary<int, int>();
            internal bool Carregado;

            internal void Indexar(FamilyInstance fi)
            {
                foreach (var id in AdaptiveComponentInstanceUtils.GetInstancePlacementPointElementRefIds(fi))
                    Pais[id.IntegerValue] = fi.Id.IntegerValue;
            }

            internal void Carregar(Document doc)
            {
                foreach (var fi in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_GenericModel)
                    .OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Where(UsaMedicao))
                    Indexar(fi);
                Carregado = true;
            }
        }

        public UpdaterId GetUpdaterId() => _id;
        public string GetUpdaterName() => "Comprimento e pontas da mangueira Haenke TFINOXG";
        public string GetAdditionalInformation() => "Mede o eixo da trança e preserva a posição dos bocais conectados.";
        public ChangePriority GetChangePriority() => ChangePriority.MEPCalculations;
    }
}
