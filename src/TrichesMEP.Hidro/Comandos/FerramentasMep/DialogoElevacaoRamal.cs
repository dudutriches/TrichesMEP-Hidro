using System;
using System.Globalization;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    internal static class DialogoElevacaoRamal
    {
        internal static bool Confirmar(string titulo, int idColetor, int idRamal, double subidaMm, string alcance,
            Func<double, string, TaskDialog> criarDialogo)
        {
            string proposta = FormattableString.Invariant($"coletor {idColetor}, ramal {idRamal}, subida {subidaMm / 10.0:R} cm");
            Log.Info($"pedido: {titulo}, {proposta}. {alcance}");
            using (var dialogo = criarDialogo(subidaMm, alcance))
            {
                var escolha = dialogo.Show();
                string decisao = escolha == TaskDialogResult.CommandLink1 ? "subir" :
                    escolha == TaskDialogResult.CommandLink2 ? "manter a cota" : "cancelar";
                Log.Info($"{titulo}, {proposta}, escolha: {decisao}.");
                return escolha == TaskDialogResult.CommandLink1;
            }
        }

        internal static TaskDialog Criar(double subidaMm, string alcance, bool inspecaoHorizontal)
        {
            string medida = (subidaMm / 10.0).ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")) + " cm";
            string montagem = inspecaoHorizontal ? "a inspeção horizontal" : "a junção";
            var dialogo = new TaskDialog(inspecaoHorizontal ? "Criar Inspeção Horizontal" : "Junção Ortogonal a 45°")
            {
                Id = inspecaoHorizontal ? "TrichesMEPHidro_InspecaoHorizontal_ElevarRamal" : "TrichesMEPHidro_JuncaoOrtogonal45_ElevarRamal",
                TitleAutoPrefix = false,
                MainInstruction = inspecaoHorizontal
                    ? $"Subir o ramal em {medida} para criar a inspeção horizontal?"
                    : $"Subir o tubo de chegada em {medida} para encaixá-lo no subcoletor?",
                MainContent = alcance,
                CommonButtons = TaskDialogCommonButtons.Cancel,
                AllowCancellation = true
            };
            dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, $"Subir e criar {montagem}");
            dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Manter a cota atual", $"Encerra o comando sem criar {montagem}.");
            // O Revit só aceita um botão padrão que já tenha sido adicionado.
            dialogo.DefaultButton = TaskDialogResult.CommandLink2;
            return dialogo;
        }
    }
}
