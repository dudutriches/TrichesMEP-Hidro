using System;
using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    [Transaction(TransactionMode.Manual)]
    public sealed class ComandoJuncaoOrtogonal45 : IExternalCommand
    {
        private const string Titulo = "Junção ortogonal a 45°";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, Titulo, Executar);

        internal static void Executar(UIDocument ui)
        {
            var principal = FluxoRamal.Pedir(ui, "Selecione o coletor. Se estiver nivelado, clique no lado da saída.",
                null, escolherLado: false);
            var ramal = FluxoRamal.Pedir(ui, "Selecione o ramal, no lado que deseja manter.",
                principal.Tubo.Id, escolherLado: false);
            int idColetor = principal.Tubo.Id.IntegerValue;
            int idRamal = ramal.Tubo.Id.IntegerValue;
            FluxoJuncaoOrtogonal.AplicarComElevacao(principal.Tubo, principal.Ponto, ramal.Tubo, ramal.Ponto,
                (subidaMm, alcance) => ConfirmarElevacao(idColetor, idRamal, subidaMm, alcance));
        }

        private static bool ConfirmarElevacao(int idColetor, int idRamal, double subidaMm, string alcance)
        {
            string proposta = FormattableString.Invariant($"coletor {idColetor}, ramal {idRamal}, subida {subidaMm / 10.0:R} cm");
            Log.Info($"pedido: {Titulo}, {proposta}. {alcance}");
            using (var dialogo = CriarDialogo(subidaMm, alcance))
            {
                var escolha = dialogo.Show();
                string decisao = escolha == TaskDialogResult.CommandLink1 ? "subir" :
                    escolha == TaskDialogResult.CommandLink2 ? "manter a cota" : "cancelar";
                Log.Info($"{Titulo}, {proposta}, escolha: {decisao}.");
                return escolha == TaskDialogResult.CommandLink1;
            }
        }

        private static TaskDialog CriarDialogo(double subidaMm, string alcance)
        {
            string medida = (subidaMm / 10.0).ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")) + " cm";
            var dialogo = new TaskDialog("Junção Ortogonal a 45°")
            {
                Id = "TrichesMEPHidro_JuncaoOrtogonal45_ElevarRamal",
                TitleAutoPrefix = false,
                MainInstruction = $"Subir o tubo de chegada em {medida} para encaixá-lo no subcoletor?",
                MainContent = alcance,
                CommonButtons = TaskDialogCommonButtons.Cancel,
                AllowCancellation = true
            };
            dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Subir e criar a junção");
            dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Manter a cota atual", "Encerra o comando sem criar a junção.");
            // O Revit só aceita um botão padrão que já tenha sido adicionado.
            dialogo.DefaultButton = TaskDialogResult.CommandLink2;
            return dialogo;
        }
    }
}
