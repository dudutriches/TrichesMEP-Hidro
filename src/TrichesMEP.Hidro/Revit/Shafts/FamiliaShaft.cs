using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>A família que marca no modelo os locais de shaft. Cada parâmetro é lido pelo GUID, nunca pelo nome.</summary>
    internal static class FamiliaShaft
    {
        internal const string Nome = "Shaft_Sugerido_TrichesMEP";
        internal const string Arquivo = @"familias\" + Nome + ".rfa";

        internal static readonly Guid
            Largura = new Guid("3ce945be-0bb1-48b5-b116-044abee57433"),
            Profundidade = new Guid("53abb28d-8080-434c-bc3e-430bec3a81fa"),
            Altura = new Guid("990c58aa-af85-4be9-adb2-a9d2fd707a5c"),
            Codigo = new Guid("092cea21-4162-41ed-abd0-a407143cae0a"),
            Prumadas = new Guid("427ae1f4-a351-4b23-8c72-a7aadd43d710"),
            ComprimentoDaRota = new Guid("ba31d362-b8e3-4432-aac4-2733b933b53d"),
            VigasNoCaminho = new Guid("ac99d5d0-fab1-42aa-a378-a4ea9fbbd091"),
            SobraDeQueda = new Guid("4e941d20-b580-4984-899c-fcd3a0555328"),
            Situacao = new Guid("36b7bf96-729a-4060-a814-00c04f555fdc"),
            Observacoes = new Guid("5d4dc8b6-6a61-4647-84ff-20e1d8991424");

        /// <summary>O tipo da família, ativo. Exige transação aberta. Carrega o arquivo da pasta da versão só quando a família
        /// falta no projeto: a que já está carregada nunca é substituída.</summary>
        internal static FamilySymbol CarregarSeFaltar(Document doc)
        {
            FamilySymbol tipo = Tipos(doc).FirstOrDefault() ?? Carregar(doc);
            if (!tipo.IsActive) { tipo.Activate(); doc.Regenerate(); }
            return tipo;
        }

        /// <summary>As do projeto inteiro, em ordem de id.</summary>
        internal static IEnumerable<FamilyInstance> Instancias(Document doc) => Tipos(doc)
            .SelectMany(t => new FilteredElementCollector(doc).WherePasses(new FamilyInstanceFilter(doc, t.Id)).Cast<FamilyInstance>())
            .OrderBy(i => i.Id.IntegerValue);

        /// <summary>Os shafts já inseridos no nível, em ordem de id.</summary>
        internal static IReadOnlyList<ShaftExistente> Existentes(Document doc, Level nivel) =>
            Instancias(doc).Where(i => i.LevelId == nivel.Id).Select(i => Ler(i, nivel)).ToList();

        /// <summary>Os de todos os níveis: a reserva de um aparelho do tipo pode estar em outro andar.</summary>
        internal static IReadOnlyList<ShaftExistente> DoModelo(Document doc) =>
            Instancias(doc).Select(i => Ler(i, doc.GetElement(i.LevelId) as Level)).ToList();

        private static IEnumerable<FamilySymbol> Tipos(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                .Where(t => t.FamilyName == Nome).OrderBy(t => t.Id.IntegerValue);

        private static FamilySymbol Carregar(Document doc)
        {
            // Sem o Loader, vale a pasta da DLL. Carregada por bytes, como nas sondas, ela não tem pasta: grave ChavePastaVersao antes.
            string arquivo = Path.Combine(Caminhos.PastaVersao ?? Path.GetDirectoryName(typeof(FamiliaShaft).Assembly.Location), Arquivo);
            if (!File.Exists(arquivo))
                throw new InvalidOperationException($"O arquivo {arquivo} não foi encontrado. Reinstale o TrichesMEP Hidro e tente de novo.");
            if (!doc.LoadFamily(arquivo, out Family familia))
                throw new InvalidOperationException($"O Revit não carregou a família {arquivo}. Carregue-a pelo Revit e tente de novo.");
            return (FamilySymbol)doc.GetElement(familia.GetFamilySymbolIds().First());
        }

        // Sem nível, a cota não se compara com a de nenhum outro: o shaft vale só pelo lugar que ocupa.
        private static ShaftExistente Ler(FamilyInstance instancia, Level nivel)
        {
            double Mm(Guid guid) => Parametro(instancia, guid).AsDouble() * Medida.MmPorPe;
            Transform posicao = instancia.GetTransform();
            var local = new LocalDeShaft(posicao.Origin.EmMm(), posicao.BasisX.SemUnidade(),
                new DimensoesDoShaft(Mm(Largura), Mm(Profundidade)), null, -1, doUsuario: false);
            string codigo = CodigoDe(instancia);
            return new ShaftExistente(codigo, TextoDeShafts.SituacaoDe(Parametro(instancia, Situacao).AsString()), local.Retangulo,
                DadosDoShaft.Ler(instancia, codigo), nivel == null ? double.NaN : ColetorDoPavimento.CotaMm(nivel),
                instancia.Id.ToString());
        }

        /// <summary>Vazio na família sem código: o nulo diria que o lugar está livre.</summary>
        internal static string CodigoDe(FamilyInstance instancia) => Parametro(instancia, Codigo).AsString() ?? "";

        /// <summary>Leitura e gravação passam por aqui: a família alheia de mesmo nome cai sempre na mesma recusa.</summary>
        internal static Parameter Parametro(FamilyInstance instancia, Guid guid) => instancia.get_Parameter(guid)
            ?? throw new InvalidOperationException($"A família {Nome} deste projeto não é a do TrichesMEP Hidro. Renomeie-a e tente de novo.");
    }
}
