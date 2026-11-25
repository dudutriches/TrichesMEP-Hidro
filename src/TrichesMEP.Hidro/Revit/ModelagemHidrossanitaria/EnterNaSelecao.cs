using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Durante um PickObject, o Enter na vista vira um Esc marcado: a seleção termina e o comando sabe que foi
    /// pedida a troca de lado. O Esc do teclado continua encerrando. Mesma técnica de <c>IndicacaoSaida.CliqueNaVista</c>.</summary>
    internal sealed class EnterNaSelecao : IDisposable
    {
        private const uint KeyDown = 0x100, KeyUp = 0x101;
        // Espaço também vira o lado: é a tecla que o One Click usa para trocar de opção (pedido do usuário, 25/11).
        private const int Enter = 0x0D, Espaco = 0x20, Esc = 0x1B;
        // Se o desregistro falhar, o Windows ainda pode chamar o delegate: manter a instância viva.
        private static readonly List<EnterNaSelecao> Retidos = new List<EnterNaSelecao>();
        private readonly IntPtr _vista, _raiz;
        private readonly Hook _callback;
        private IntPtr _hook;
        private bool _ativo = true;

        internal bool PediuTroca { get; private set; }
        internal void Rearmar() => PediuTroca = false;

        internal EnterNaSelecao(IntPtr janelaRevit, AreaViewportRamal area)
        {
            _vista = EntradaViewportRamal.LocalizarVista(janelaRevit, area);
            if (_vista == IntPtr.Zero)
            {
                var ponto = new Pixel { X = (area.Esquerda + area.Direita) / 2, Y = (area.Topo + area.Base) / 2 };
                for (var j = WindowFromPoint(ponto); j != IntPtr.Zero && GetWindowThreadProcessId(j, out _) == GetCurrentThreadId(); j = GetParent(j))
                    if (JanelaNativa.Area(j, out var encontrada) && area.MesmaArea(encontrada)) { _vista = j; break; }
            }
            if (_vista == IntPtr.Zero) throw new InvalidOperationException("A janela gráfica do Revit não está disponível para a seleção.");
            _raiz = GetAncestor(_vista, 2);
            _callback = Observar;
            _hook = SetWindowsHookEx(3, _callback, IntPtr.Zero, GetCurrentThreadId()); // WH_GETMESSAGE local; nunca global.
            if (_hook == IntPtr.Zero) throw new InvalidOperationException("Não foi possível ler o Enter durante a seleção.");
        }

        private IntPtr Observar(int codigo, IntPtr retirada, IntPtr endereco)
        {
            if (_ativo && codigo >= 0 && retirada == new IntPtr(1))
            {
                var m = Marshal.PtrToStructure<Mensagem>(endereco);
                // Só a vista, uma filha dela ou a janela principal com o foco: o Enter de uma caixa de texto segue para ela.
                bool naVista = m.Janela == _vista || IsChild(_vista, m.Janela) || m.Janela == _raiz;
                long tecla = m.Tecla.ToInt64();
                if (m.Tipo == KeyDown && (tecla == Enter || tecla == Espaco) && naVista)
                {
                    PediuTroca = true;
                    m.Tecla = new IntPtr(Esc); m.Parametro = new IntPtr(0x10001);
                    Marshal.StructureToPtr(m, endereco, false);
                    PostMessage(m.Janela, KeyUp, new IntPtr(Esc), new IntPtr(unchecked((int)0xc0010001)));
                }
            }
            return CallNextHookEx(_hook, codigo, retirada, endereco);
        }

        public void Dispose()
        {
            _ativo = false;
            if (_hook == IntPtr.Zero) return;
            if (UnhookWindowsHookEx(_hook)) _hook = IntPtr.Zero;
            else Retidos.Add(this);
        }

        [StructLayout(LayoutKind.Sequential)] private struct Pixel { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct Mensagem {
            public IntPtr Janela; public uint Tipo; public IntPtr Tecla, Parametro; public uint Tempo; public Pixel Pos; public uint Privado;
        }
        private delegate IntPtr Hook(int codigo, IntPtr removida, IntPtr endereco);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int tipo, Hook callback, IntPtr modulo, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int codigo, IntPtr removida, IntPtr endereco);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr janela, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool IsChild(IntPtr pai, IntPtr janela);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Pixel pos);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr janela);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr janela, uint tipo);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr janela, out uint processo);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    }
}
