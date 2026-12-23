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
            var principal = SelecaoMep.PedirPontoNoTrecho(ui, "Selecione o coletor. Se estiver nivelado, clique no lado da saída.", null);
            var ramal = SelecaoMep.PedirPontoNoTrecho(ui, "Selecione o ramal, no lado que deseja manter.", principal.Tubo.Id);
            int idColetor = principal.Tubo.Id.IntegerValue;
            int idRamal = ramal.Tubo.Id.IntegerValue;
            FluxoJuncaoOrtogonal.AplicarComElevacao(principal.Tubo, principal.Ponto, ramal.Tubo, ramal.Ponto,
                (ajusteMm, alcance) => ConfirmarElevacao(idColetor, idRamal, ajusteMm, alcance));
        }

        private static bool ConfirmarElevacao(int idColetor, int idRamal, double ajusteMm, string alcance)
        {
            string proposta = FormattableString.Invariant($"coletor {idColetor}, ramal {idRamal}, {(ajusteMm > 0 ? "subida" : "descida")} {Math.Abs(ajusteMm) / 10.0:R} cm");
            Log.Info($"pedido: {Titulo}, {proposta}. {alcance}");
            using (var dialogo = CriarDialogo(ajusteMm, alcance))
            {
                var escolha = dialogo.Show();
                string decisao = escolha == TaskDialogResult.CommandLink1 ? Verbo(ajusteMm).ToLowerInvariant() :
                    escolha == TaskDialogResult.CommandLink2 ? "manter a cota" : "cancelar";
                Log.Info($"{Titulo}, {proposta}, escolha: {decisao}.");
                return escolha == TaskDialogResult.CommandLink1;
            }
        }

        private static string Verbo(double ajusteMm) => ajusteMm > 0 ? "Subir" : "Descer";

        private static TaskDialog CriarDialogo(double ajusteMm, string alcance)
        {
            string medida = (Math.Abs(ajusteMm) / 10.0).ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")) + " cm";
            var dialogo = new TaskDialog("Junção Ortogonal a 45°")
            {
                Id = "TrichesMEPHidro_JuncaoOrtogonal45_ElevarRamal",
                TitleAutoPrefix = false,
                MainInstruction = $"{Verbo(ajusteMm)} o tubo de chegada em {medida} para encaixá-lo no subcoletor?",
                MainContent = alcance,
                CommonButtons = TaskDialogCommonButtons.Cancel,
                AllowCancellation = true
            };
            dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, Verbo(ajusteMm) + " e criar a junção");
            dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Manter a cota atual", "Encerra o comando sem criar a junção.");
            // O Revit só aceita um botão padrão que já tenha sido adicionado.
            dialogo.DefaultButton = TaskDialogResult.CommandLink2;
            return dialogo;
        }
    }
}
