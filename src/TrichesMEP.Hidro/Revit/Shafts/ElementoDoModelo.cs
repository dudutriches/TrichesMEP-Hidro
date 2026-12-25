using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>O que o elemento é para a análise, pela classe, pela categoria e pelos parâmetros dele. Não lê a geometria.
    /// </summary>
    internal static class ElementoDoModelo
    {
        /// <summary>As categorias lidas e as que só saem em aviso. O elemento de outra categoria não chega à leitura.</summary>
        internal static readonly IReadOnlyDictionary<BuiltInCategory, TipoLido> TipoPelaCategoria =
            new Dictionary<BuiltInCategory, TipoLido>
            {
                [BuiltInCategory.OST_Floors] = TipoLido.Piso, [BuiltInCategory.OST_StructuralFoundation] = TipoLido.Fundacao,
                [BuiltInCategory.OST_StructuralFraming] = TipoLido.Viga,
                [BuiltInCategory.OST_StructuralColumns] = TipoLido.PilarEstrutural,
                [BuiltInCategory.OST_Columns] = TipoLido.PilarArquitetonico, [BuiltInCategory.OST_Walls] = TipoLido.Parede,
                [BuiltInCategory.OST_Doors] = TipoLido.Vao, [BuiltInCategory.OST_Windows] = TipoLido.Vao,
                [BuiltInCategory.OST_CurtainWallPanels] = TipoLido.Vao, [BuiltInCategory.OST_CurtaSystem] = TipoLido.Vao,
                [BuiltInCategory.OST_Ceilings] = TipoLido.Forro, [BuiltInCategory.OST_Ramps] = TipoLido.Rampa,
                [BuiltInCategory.OST_Stairs] = TipoLido.Escada, [BuiltInCategory.OST_StairsRuns] = TipoLido.Escada,
                [BuiltInCategory.OST_StairsLandings] = TipoLido.Escada, [BuiltInCategory.OST_Parking] = TipoLido.Vaga,
                [BuiltInCategory.OST_GenericModel] = TipoLido.Generico, [BuiltInCategory.OST_Roofs] = TipoLido.Telhado,
                [BuiltInCategory.OST_EdgeSlab] = TipoLido.Telhado, [BuiltInCategory.OST_Mass] = TipoLido.Telhado,
            };

        private static readonly string[] ClassesSemCorpo = { "IfcStair", "IfcRamp", "IfcCurtainWall" };

        internal static Element TipoDoRevit(Element elemento) => elemento.Document.GetElement(elemento.GetTypeId());

        internal static bool EmOpcaoSecundaria(Element elemento) => elemento.DesignOption?.IsPrimary == false;

        internal static bool EhShaft(Element elemento) => (elemento as FamilyInstance)?.Symbol.FamilyName == FamiliaShaft.Nome;

        internal static bool TemNomeDeVaga(Element elemento) =>
            RegrasDaLeitura.EhVaga(elemento.LookupParameter("IfcName")?.AsString());

        /// <summary>Nulo no que não ocupa o pavimento, como o vazio do IFC.</summary>
        /// <param name="paineisDeCortina">Os de <see cref="PaineisDeCortina"/>.</param>
        internal static TipoLido? Tipo(Element elemento, ICollection<ElementId> paineisDeCortina)
        {
            // A laje de fundação também é Floor, e fica.
            TipoLido daCategoria = elemento is Floor ? TipoLido.Piso
                : EhCortina(elemento as Wall) || paineisDeCortina.Contains(elemento.Id) ? TipoLido.Vao
                : TipoPelaCategoria[Categoria(elemento)];
            return RegrasDaLeitura.Tipo(daCategoria, ClasseIfc(elemento));
        }

        /// <summary>Os painéis das paredes cortina, em qualquer altura. Uma parede no lugar de um painel é vão, e só a cortina
        /// diz que ela está ali.</summary>
        internal static ICollection<ElementId> PaineisDeCortina(Document documento)
        {
            using (var busca = new FilteredElementCollector(documento))
                return new HashSet<ElementId>(busca.OfClass(typeof(Wall)).Cast<Wall>().Where(EhCortina)
                    .SelectMany(parede => parede.CurtainGrid?.GetPanelIds() ?? Array.Empty<ElementId>()));
        }

        /// <summary>Piso ou parede com função estrutural, como diz o parâmetro do Revit ou, sem ele, o do IFC, na instância e depois
        /// no tipo. Nulo quando o modelo não diz.</summary>
        internal static bool? Estrutural(Element elemento, TipoLido tipo)
        {
            if (Categoria(elemento) == BuiltInCategory.OST_StructuralFoundation) return true; // a laje de fundação
            Parameter doRevit = elemento is Floor ? elemento.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL)
                : elemento is Wall ? elemento.get_Parameter(BuiltInParameter.WALL_STRUCTURAL_SIGNIFICANT) : null;
            Element doTipo = TipoDoRevit(elemento);
            Parameter valor = new[] { doRevit }
                .Concat(RegrasDaLeitura.ParametrosEstruturais(tipo, doTipo: false).Select(elemento.LookupParameter))
                .Concat(RegrasDaLeitura.ParametrosEstruturais(tipo, doTipo: true).Select(nome => doTipo?.LookupParameter(nome)))
                .FirstOrDefault(Preenchido);
            return valor == null ? (bool?)null : valor.AsInteger() == 1;
        }

        /// <summary>A escada, a parede cortina e a empilhada podem não ter corpo próprio: ele está nos lances, nos painéis e nas
        /// paredes de cada altura. O painel sem corpo é o vazio ou o trocado por uma parede. Nada disso é falta do modelo.
        /// </summary>
        internal static bool PodeNaoTerCorpo(Element elemento) =>
            elemento is Stairs || elemento is CurtainSystem || elemento is Panel ||
            elemento is Wall parede && (parede.IsStackedWall || EhCortina(parede)) ||
            ClassesSemCorpo.Contains(ClasseIfc(elemento), StringComparer.OrdinalIgnoreCase);

        private static BuiltInCategory Categoria(Element elemento) => (BuiltInCategory)elemento.Category.Id.IntegerValue;

        private static bool EhCortina(Wall parede) => parede?.WallType.Kind == WallKind.Curtain;

        private static bool Preenchido(Parameter valor) =>
            valor != null && valor.HasValue && valor.StorageType == StorageType.Integer;

        private static string ClasseIfc(Element elemento) => RegrasDaLeitura.Classe(
            elemento.get_Parameter(BuiltInParameter.IFC_EXPORT_ELEMENT_AS)?.AsString(),
            TipoDoRevit(elemento)?.get_Parameter(BuiltInParameter.IFC_EXPORT_ELEMENT_TYPE_AS)?.AsString());
    }
}
