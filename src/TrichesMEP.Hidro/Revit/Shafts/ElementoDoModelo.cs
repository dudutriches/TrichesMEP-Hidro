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
        /// <summary>As categorias lidas e as que só saem em aviso.</summary>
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

        /// <summary>Onde a louça, o aparelho, a bancada e o vidro de box podem estar, além das portas, janelas e paredes. Quem diz se o
        /// elemento é peça é o nome.</summary>
        internal static readonly BuiltInCategory[] CategoriasDePeca =
        {
            BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_GenericModel, BuiltInCategory.OST_Furniture,
            BuiltInCategory.OST_FurnitureSystems, BuiltInCategory.OST_Casework, BuiltInCategory.OST_SpecialityEquipment,
            BuiltInCategory.OST_MechanicalEquipment,
        };

        private static readonly string[] ClassesSemCorpo = { "IfcStair", "IfcRamp", "IfcCurtainWall" };
        private static readonly string[] ClassesDePortaOuJanela = { "IfcDoor", "IfcWindow" };

        /// <summary>As que a busca traz de uma fonte. O elemento de outra categoria não chega à leitura. Da estrutura não sai peça, e da
        /// fonte em Ignorar, só ela.</summary>
        internal static ICollection<BuiltInCategory> Categorias(PapelDaFonte papel) => papel switch
        {
            PapelDaFonte.Est => TipoPelaCategoria.Keys.ToList(),
            PapelDaFonte.Ignorar => CategoriasDePeca,
            _ => TipoPelaCategoria.Keys.Union(CategoriasDePeca).ToList(),
        };

        internal static Element TipoDoRevit(Element elemento) => elemento.Document.GetElement(elemento.GetTypeId());

        internal static bool EmOpcaoSecundaria(Element elemento) => elemento.DesignOption?.IsPrimary == false;

        internal static bool EhShaft(Element elemento) => (elemento as FamilyInstance)?.Symbol.FamilyName == FamiliaShaft.Nome;

        internal static bool TemNomeDeVaga(Element elemento) => RegrasDaLeitura.EhVaga(NomeIfc(elemento));

        /// <summary>Os nomes que dizem que peça o elemento é: os do IFC, dele e do tipo, ou, em cada um que falta, o da família e o do
        /// tipo.</summary>
        internal static (string Nome, string Tipo) Nomes(Element elemento)
        {
            var tipo = TipoDoRevit(elemento) as ElementType;
            return (NomeIfc(elemento) ?? tipo?.FamilyName, NomeIfc(tipo) ?? tipo?.Name);
        }

        /// <summary>Nulo sem o parâmetro e com ele em branco.</summary>
        internal static string NomeIfc(Element elemento)
        {
            string nome = elemento?.LookupParameter("IfcName")?.AsString();
            return string.IsNullOrWhiteSpace(nome) ? null : nome;
        }

        /// <summary>Nulo na categoria que só traz peça, como a da louça.</summary>
        /// <param name="paineisDeCortina">Os de <see cref="PaineisDeCortina"/>.</param>
        internal static TipoLido? DaCategoria(Element elemento, ICollection<ElementId> paineisDeCortina)
        {
            if (elemento is Floor) return TipoLido.Piso; // a laje de fundação também é Floor, e fica
            if (EhCortina(elemento as Wall) || paineisDeCortina.Contains(elemento.Id)) return TipoLido.Vao;
            return TipoPelaCategoria.TryGetValue(Categoria(elemento), out TipoLido tipo) ? tipo : (TipoLido?)null;
        }

        /// <summary>Nulo na categoria que só traz peça e no que não ocupa o pavimento, como o vazio do IFC.</summary>
        internal static TipoLido? Tipo(TipoLido? daCategoria, string classe) =>
            daCategoria.HasValue ? RegrasDaLeitura.Tipo(daCategoria.Value, classe) : null;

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
            Parameter valor = new[] { doRevit }.Concat(RegrasDaLeitura.ParametrosEstruturais(tipo)
                .Select(p => (p.DoTipo ? doTipo : elemento)?.LookupParameter(p.Nome))).FirstOrDefault(Preenchido);
            return valor == null ? (bool?)null : valor.AsInteger() == 1;
        }

        /// <summary>A escada, a parede cortina e a empilhada podem não ter corpo próprio: ele está nos lances, nos painéis e nas
        /// paredes de cada altura. O painel sem corpo é o vazio ou o trocado por uma parede. Nada disso é falta do modelo.
        /// </summary>
        internal static bool PodeNaoTerCorpo(Element elemento) =>
            elemento is Stairs || elemento is CurtainSystem || elemento is Panel ||
            elemento is Wall parede && (parede.IsStackedWall || EhCortina(parede)) ||
            ClassesSemCorpo.Contains(ClasseIfc(elemento), StringComparer.OrdinalIgnoreCase);

        /// <summary>Do que é lido como vão, o painel e a parede cortina: tudo o que não é porta nem janela.</summary>
        internal static bool EhPainel(Element vao) =>
            !(Categoria(vao) is BuiltInCategory.OST_Doors or BuiltInCategory.OST_Windows) &&
            !ClassesDePortaOuJanela.Contains(ClasseIfc(vao), StringComparer.OrdinalIgnoreCase);

        private static BuiltInCategory Categoria(Element elemento) => (BuiltInCategory)elemento.Category.Id.IntegerValue;

        private static bool EhCortina(Wall parede) => parede?.WallType.Kind == WallKind.Curtain;

        private static bool Preenchido(Parameter valor) =>
            valor != null && valor.HasValue && valor.StorageType == StorageType.Integer;

        internal static string ClasseIfc(Element elemento) => RegrasDaLeitura.Classe(
            elemento.get_Parameter(BuiltInParameter.IFC_EXPORT_ELEMENT_AS)?.AsString(),
            TipoDoRevit(elemento)?.get_Parameter(BuiltInParameter.IFC_EXPORT_ELEMENT_TYPE_AS)?.AsString());
    }
}
