using System;
using System.Windows.Media;
using Autodesk.Windows;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>
    /// Fundo azul claro (#DCEBFA) na barra de título dos painéis da aba, pela API Autodesk.Windows (AdWindows).
    /// Qualquer falha fica no log e o painel mantém a cor padrão.
    /// </summary>
    public static class CoresPainel
    {
        public static readonly Color FundoTitulo = Color.FromRgb(0xDC, 0xEB, 0xFA);

        public static void Aplicar(FaixaDef def)
        {
            try
            {
                var ribbon = ComponentManager.Ribbon;
                if (ribbon == null)
                {
                    RegistroLoader.Erro("Cor dos painéis não aplicada: ComponentManager.Ribbon indisponível.");
                    return;
                }

                RibbonTab aba = null;
                foreach (RibbonTab tab in ribbon.Tabs)
                {
                    if (tab != null && (tab.Id == def.Aba || tab.Title == def.Aba))
                    {
                        aba = tab;
                        break;
                    }
                }
                if (aba == null)
                {
                    RegistroLoader.Erro("Cor dos painéis não aplicada: aba " + def.Aba + " não encontrada.");
                    return;
                }

                var pincel = new SolidColorBrush(FundoTitulo);
                pincel.Freeze();
                var aplicados = 0;
                foreach (RibbonPanel painel in aba.Panels)
                {
                    if (painel == null || painel.Source == null || !def.Paineis.Contains(painel.Source.Title)) continue;
                    painel.CustomPanelTitleBarBackground = pincel;
                    aplicados++;
                }
                if (aplicados != def.Paineis.Count)
                    RegistroLoader.Erro("Cor aplicada em " + aplicados + " de " + def.Paineis.Count + " painéis da aba " + def.Aba + ".");
            }
            catch (Exception ex)
            {
                RegistroLoader.Erro("Cor dos painéis não aplicada.", ex);
            }
        }
    }
}
