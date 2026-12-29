using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Quem o shaft atende, gravado dentro dele. Não aparece nas propriedades e acompanha o elemento movido ou copiado.</summary>
    internal static class DadosDoShaft
    {
        // O esquema não muda depois de publicado. A versão do dado vai dentro do texto, que o Core escreve e lê.
        private static readonly Guid Esquema = new Guid("f8b56a26-ee26-4cec-8a25-048889a5b2df");
        private const string Campo = "QuemAtende";

        /// <summary>Exige transação aberta. Sem identidade, o shaft fica como os das versões que não gravavam nada.</summary>
        internal static void Gravar(FamilyInstance shaft, IdentidadeDoShaft identidade)
        {
            if (identidade == null) return;
            var entidade = new Entity(Schema.Lookup(Esquema) ?? Criar());
            entidade.Set(Campo, identidade.ToString());
            shaft.SetEntity(entidade);
        }

        /// <summary>Nula no shaft sem o dado e no de dado ilegível, que segue valendo pelo lugar que ocupa.</summary>
        internal static IdentidadeDoShaft Ler(FamilyInstance shaft, string codigo)
        {
            Schema esquema = Schema.Lookup(Esquema);
            Entity entidade = esquema == null ? null : shaft.GetEntity(esquema);
            if (entidade?.IsValid() != true) return null;
            IdentidadeDoShaft identidade = IdentidadeDoShaft.Ler(entidade.Get<string>(Campo));
            if (identidade == null)
                Log.Info($"Analisar Shafts: {codigo}, id {shaft.Id}: os aparelhos gravados são de outra versão ou estão estragados.");
            return identidade;
        }

        private static Schema Criar()
        {
            var criador = new SchemaBuilder(Esquema);
            criador.SetSchemaName("TrichesHidroQuemOShaftAtende");
            criador.AddSimpleField(Campo, typeof(string));
            return criador.Finish();
        }
    }
}
