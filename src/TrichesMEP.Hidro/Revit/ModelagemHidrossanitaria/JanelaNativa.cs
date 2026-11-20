using System;
using System.Runtime.InteropServices;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Onde uma janela do Windows está na tela e como movê-la, em pixels físicos.</summary>
    internal static class JanelaNativa
    {
        internal static bool Area(IntPtr janela, out AreaViewportRamal area) => GetWindowRect(janela, out area);

        internal static void MoverSemAtivar(IntPtr janela, int x, int y) =>
            SetWindowPos(janela, IntPtr.Zero, x, y, 0, 0, 0x0015); // sem redimensionar, reordenar ou ativar

        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr janela, out AreaViewportRamal area);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr janela, IntPtr depois, int x, int y, int largura, int altura, uint opcoes);
    }
}
