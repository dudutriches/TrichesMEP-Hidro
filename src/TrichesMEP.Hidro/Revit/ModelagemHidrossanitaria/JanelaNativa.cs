using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Onde uma janela do Windows está na tela e como movê-la, em pixels físicos.</summary>
    internal static class JanelaNativa
    {
        internal static bool Area(IntPtr janela, out AreaViewportRamal area) => GetWindowRect(janela, out area);

        internal static void MoverSemAtivar(IntPtr janela, int x, int y) =>
            SetWindowPos(janela, IntPtr.Zero, x, y, 0, 0, 0x0015); // sem redimensionar, reordenar ou ativar

        /// <summary>Janela da vista dentro da janela principal: a descendente mais profunda que ocupa a área.
        /// Zero quando não há, como na aba de vista destacada da janela principal.</summary>
        internal static IntPtr LocalizarVista(IntPtr dono, AreaViewportRamal area)
        {
            IntPtr melhor = IntPtr.Zero;
            int profundidade = -1;
            if (area.Direita > area.Esquerda && area.Base > area.Topo)
                EnumChildWindows(dono, (janela, dado) =>
                {
                    if (!IsWindowVisible(janela) || !Area(janela, out AreaViewportRamal r) || !area.MesmaArea(r)) return true;
                    int nivel = 0;
                    for (IntPtr pai = janela; pai != IntPtr.Zero && pai != dono; pai = GetParent(pai)) nivel++;
                    if (nivel > profundidade) { melhor = janela; profundidade = nivel; }
                    return true;
                }, IntPtr.Zero);
            return melhor;
        }

        internal static IntPtr VistaDaSelecao(IntPtr dono, AreaViewportRamal area)
        {
            var vista = LocalizarVista(dono, area);
            if (vista != IntPtr.Zero) return vista;
            var centro = new PontoTela { X = (area.Esquerda + area.Direita) / 2, Y = (area.Topo + area.Base) / 2 };
            return VistaDestacada(area, centro, GetCurrentThreadId(), IntPtr.Zero);
        }

        internal static IntPtr VistaDestacada(AreaViewportRamal area, PontoTela centro, uint thread, IntPtr ignorar)
        {
            for (var j = WindowFromPoint(centro); j != IntPtr.Zero && GetWindowThreadProcessId(j, out _) == thread; j = GetParent(j))
                if (j != ignorar && Area(j, out var encontrada) && area.MesmaArea(encontrada)) return j;
            return IntPtr.Zero;
        }

        internal const uint KeyDown = 0x100;
        private const uint KeyUp = 0x101;
        internal const int Esc = 0x1B;
        internal delegate IntPtr Hook(int codigo, IntPtr removida, IntPtr endereco);
        private delegate bool Enumerar(IntPtr janela, IntPtr dado);

        [StructLayout(LayoutKind.Sequential)]
        internal struct PontoTela { internal int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Mensagem
        {
            internal IntPtr Janela;
            internal uint Tipo;
            internal IntPtr WParam, LParam;
            internal uint Tempo;
            internal PontoTela Pos;
            internal uint Privado;

            internal void ConverterEmEsc(IntPtr endereco, IntPtr alvo)
            {
                Janela = alvo;
                Tipo = KeyDown;
                WParam = new IntPtr(Esc);
                LParam = new IntPtr(0x10001);
                Marshal.StructureToPtr(this, endereco, false);
                PostMessage(alvo, KeyUp, new IntPtr(Esc), new IntPtr(unchecked((int)0xc0010001)));
            }
        }

        // Se o desregistro falhar, o Windows ainda pode chamar o delegate: manter a instância viva.
        private static readonly List<Hook> Retidos = new List<Hook>();

        internal static void RemoverOuReter(ref IntPtr hook, Hook callback)
        {
            if (hook == IntPtr.Zero) return;
            if (UnhookWindowsHookEx(hook)) hook = IntPtr.Zero;
            else Retidos.Add(callback);
        }

        // WH_GETMESSAGE local; nunca global.
        internal static IntPtr ObservarMensagens(Hook callback) =>
            SetWindowsHookEx(3, callback, IntPtr.Zero, GetCurrentThreadId());

        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr janela, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr janela, out AreaViewportRamal area);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr janela, IntPtr depois, int x, int y, int largura, int altura, uint opcoes);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int tipo, Hook callback, IntPtr modulo, uint thread);
        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int codigo, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr dono, Enumerar callback, IntPtr dado);
        [DllImport("user32.dll")] internal static extern bool IsChild(IntPtr dono, IntPtr janela);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr janela);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr janela);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr janela, uint tipo);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern short GetKeyState(int tecla);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(PontoTela ponto);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr janela, out uint processo);
        [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
    }
}
