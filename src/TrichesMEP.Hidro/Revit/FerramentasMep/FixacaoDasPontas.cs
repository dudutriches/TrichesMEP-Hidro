using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class FixacaoDasPontas
    {
        private static readonly Guid Esquema = new Guid("15ef7836-c2db-4412-88c2-7ad939a18b27");
        private const string Campo = "PontasFixadasPeloHidro";
        private const int Femea = 1;
        private const int Macho = 2;

        // Registra a autoria do pino para preservar as fixações manuais quando uma boca for desconectada.
        internal static void Sincronizar(FamilyInstance corpo, ReferencePoint femea, bool femeaLigada,
            ReferencePoint macho, bool machoLigado)
        {
            var esquema = Schema.Lookup(Esquema);
            var entidade = esquema == null ? null : corpo.GetEntity(esquema);
            int anterior = entidade != null && entidade.IsValid() ? entidade.Get<int>(Campo) : 0;
            int atual = SincronizarPonta(femea, femeaLigada, Femea, anterior);
            atual = SincronizarPonta(macho, machoLigado, Macho, atual);
            if (atual == anterior) return;
            if (atual == 0)
            {
                corpo.DeleteEntity(esquema);
                return;
            }
            if (esquema == null)
            {
                var criador = new SchemaBuilder(Esquema);
                criador.SetSchemaName("TrichesHidroFixacaoDasPontasHaenke");
                criador.AddSimpleField(Campo, typeof(int));
                esquema = criador.Finish();
            }
            var nova = new Entity(esquema);
            nova.Set(Campo, atual);
            corpo.SetEntity(nova);
        }

        private static int SincronizarPonta(ReferencePoint ponto, bool ligada, int lado, int autoria)
        {
            if (ligada)
            {
                if (ponto.Pinned) return autoria;
                ponto.Pinned = true;
                return autoria | lado;
            }
            if ((autoria & lado) == 0) return autoria;
            if (ponto.Pinned) ponto.Pinned = false;
            return autoria & ~lado;
        }
    }
}
