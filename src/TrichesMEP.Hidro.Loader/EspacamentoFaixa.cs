using System;
using System.Linq;
using Autodesk.Windows;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>Mesma largura lógica para os botões grandes da própria aba; pilhas pequenas permanecem nativas.</summary>
    internal static class EspacamentoFaixa
    {
        internal const double LarguraGrande = 104;

        internal static void Aplicar(FaixaDef def)
        {
            try
            {
                var aba = ComponentManager.Ribbon?.Tabs.FirstOrDefault(t => t != null && (t.Id == def.Aba || t.Title == def.Aba));
                if (aba == null)
                {
                    RegistroLoader.Erro("Espaçamento da faixa não aplicado: aba " + def.Aba + " indisponível.");
                    return;
                }
                int aplicados = Aplicar(aba, def);
                int esperados = def.Botoes.Count(b => b.Formato != FaixaDef.FormatoPequeno);
                if (aplicados != esperados)
                    RegistroLoader.Erro("Espaçamento aplicado em " + aplicados + " de " + esperados + " botões grandes da aba " + def.Aba + ".");
            }
            catch (Exception ex)
            {
                // Uma falha visual não impede o uso dos comandos nem altera outras abas.
                RegistroLoader.Erro("Espaçamento da faixa não aplicado.", ex);
            }
        }

        internal static int Aplicar(RibbonTab aba, FaixaDef def)
        {
            int aplicados = 0;
            foreach (var painel in aba.Panels)
            {
                if (painel?.Source == null || !def.Paineis.Contains(painel.Source.Title)) continue;
                // A lista ocupa a largura de um botão grande.
                var nomes = def.Botoes.Where(b => b.Painel == painel.Source.Title && b.Formato != FaixaDef.FormatoPequeno)
                    .Select(b => "TrichesMEPHidro_" + b.Id).ToArray();
                foreach (var botao in painel.Source.Items.OfType<RibbonButton>())
                {
                    // O Revit prefixa os IDs nativos com o caminho da aba/painel, separado por '%'.
                    if (botao.Id == null || !nomes.Any(n => botao.Id == n || botao.Id.EndsWith("%" + n, StringComparison.Ordinal))) continue;
                    botao.Width = LarguraGrande;
                    botao.MinWidth = LarguraGrande;
                    aplicados++;
                }
            }
            return aplicados;
        }
    }
}
