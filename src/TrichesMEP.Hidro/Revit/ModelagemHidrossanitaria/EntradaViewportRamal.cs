using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Entrada restrita à thread e à janela da vista. O callback entrega apenas intenções e pixels.</summary>
    internal sealed class EntradaViewportRamal : IDisposable
    {
        // Se o desregistro falhar, o Windows ainda pode chamar o delegate: manter sua instância viva.
        private static readonly List<EntradaViewportRamal> LimpezasPendentes = new List<EntradaViewportRamal>();
        private readonly IntPtr _dono, _barra;
        private readonly uint _thread;
        private readonly bool _somentePrevia;
        private readonly Action<AcaoTracadoRamal, int, int> _pedir;
        private readonly Hook _callback;
        private readonly EntradaTracadoRamal _entrada = new EntradaTracadoRamal();
        private IntPtr _hook, _vista;
        private AreaViewportRamal _area;
        private bool _descartada, _falhou;

        internal EntradaViewportRamal(IntPtr dono, IntPtr barra, AreaViewportRamal area,
            Action<AcaoTracadoRamal, int, int> pedir, bool somentePrevia = false)
        {
            if (dono == IntPtr.Zero) throw new ArgumentException("Janela principal do Revit não informada.", nameof(dono));
            _pedir = pedir ?? throw new ArgumentNullException(nameof(pedir));
            _somentePrevia = somentePrevia;
            _dono = dono; _barra = barra;
            _thread = GetWindowThreadProcessId(dono, out _);
            if (_thread == 0 || _thread != GetCurrentThreadId())
                throw new InvalidOperationException("A entrada do ramal precisa iniciar na thread do Revit.");
            TentarLimpezasPendentes();
            AtualizarArea(area);
            if (_vista == IntPtr.Zero && !_somentePrevia)
                throw new InvalidOperationException("Não foi possível identificar a janela da vista para o ramal.");
            _callback = Processar;
            _hook = SetWindowsHookEx(3, _callback, IntPtr.Zero, _thread); // WH_GETMESSAGE local; nunca global.
            if (_hook == IntPtr.Zero) throw new InvalidOperationException("Não foi possível iniciar a entrada do ramal.");
            // A entrada nasce suspensa: habilitada aqui, tomaria o clique da seleção que iniciou o comando.
        }

        internal void AtualizarArea(AreaViewportRamal area)
        {
            _area = area;
            IntPtr melhor = _descartada ? IntPtr.Zero : LocalizarVista(_dono, area);
            if (melhor == IntPtr.Zero && _somentePrevia && !_descartada)
            {
                // Uma aba destacada é outra janela superior. Somente uma vista pertencente à mesma thread do Revit.
                var centro = new PontoTela { X = area.Esquerda + (area.Direita - area.Esquerda) / 2,
                    Y = area.Topo + (area.Base - area.Topo) / 2 };
                for (IntPtr j = WindowFromPoint(centro); j != IntPtr.Zero && GetWindowThreadProcessId(j, out _) == _thread; j = GetParent(j))
                    if (j != _barra && JanelaNativa.Area(j, out var r) && area.MesmaArea(r)) { melhor = j; break; }
            }
            if (_vista != melhor) Suspender();
            _vista = melhor;
        }

        /// <summary>Janela da vista dentro da janela principal: a descendente mais profunda que ocupa a área.
        /// Zero quando não há, como na aba de vista destacada da janela principal.</summary>
        internal static IntPtr LocalizarVista(IntPtr dono, AreaViewportRamal area)
        {
            IntPtr melhor = IntPtr.Zero;
            int profundidade = -1;
            if (area.Direita > area.Esquerda && area.Base > area.Topo)
                EnumChildWindows(dono, (janela, dado) =>
                {
                    if (!IsWindowVisible(janela) || !JanelaNativa.Area(janela, out AreaViewportRamal r) || !area.MesmaArea(r)) return true;
                    int nivel = 0;
                    for (IntPtr pai = janela; pai != IntPtr.Zero && pai != dono; pai = GetParent(pai)) nivel++;
                    if (nivel > profundidade) { melhor = janela; profundidade = nivel; }
                    return true;
                }, IntPtr.Zero);
            return melhor;
        }

        internal AreaViewportRamal Area => _area;
        internal void Suspender() => _entrada.Suspender();

        internal void HabilitarSeDisponivel()
        {
            if (!_descartada && !_falhou && _hook != IntPtr.Zero && VistaDisponivel()) _entrada.Habilitar();
            else Suspender();
        }

        internal bool TentarCursor(out int x, out int y)
        {
            x = y = 0;
            if (_descartada || _falhou || !_entrada.Habilitada || !VistaDisponivel() || !GetCursorPos(out PontoTela ponto)
                || !_area.Contem(ponto.X, ponto.Y) || !NaVista(WindowFromPoint(ponto))) return false;
            x = ponto.X; y = ponto.Y;
            return true;
        }

        private bool NaVista(IntPtr janela) => janela != IntPtr.Zero && _vista != IntPtr.Zero
            && (janela == _vista || IsChild(_vista, janela));

        // A mesma regra vale para a entrada e para devolver o foco à vista. GetForegroundWindow só devolve janela de
        // nível superior, que nunca é filha de outra: basta comparar com a janela principal e com a barra.
        private bool RevitOuBarraNaFrente()
        {
            IntPtr frente = GetForegroundWindow();
            return frente == _dono || frente == _barra || _somentePrevia && _vista != IntPtr.Zero && frente == GetAncestor(_vista, 2);
        }

        private bool VistaDisponivel()
        {
            // Basta o Revit ou a barra em primeiro plano, sem campo em edição: a prévia e o clique na planta não
            // dependem de o foco estar na barra, em Propriedades ou no Navegador (ver FocarVista ao entrar na planta).
            return _vista != IntPtr.Zero && IsWindowVisible(_vista) && !Editavel(GetFocus()) && RevitOuBarraNaFrente()
                && SemMenuNemArraste();
        }

        // Não tomar teclas de menus/popup/menu do sistema ou durante mover/redimensionar uma janela.
        private bool SemMenuNemArraste()
        {
            var estado = new EstadoThread { Tamanho = (uint)Marshal.SizeOf<EstadoThread>() };
            return GetGUIThreadInfo(_thread, ref estado) && (estado.Flags & 0x1E) == 0 && estado.Menu == IntPtr.Zero;
        }

        private static bool Editavel(IntPtr janela)
        {
            var classe = new StringBuilder(256);
            GetClassName(janela, classe, classe.Capacity);
            string nome = classe.ToString();
            return nome.IndexOf("Edit", StringComparison.OrdinalIgnoreCase) >= 0
                || nome.IndexOf("ComboBox", StringComparison.OrdinalIgnoreCase) >= 0
                // Painel web de outro add-in (WebView2/CEF): o campo não é visível daqui; com o foco nele a sessão espera.
                || nome.StartsWith("Chrome_", StringComparison.Ordinal)
                // Caixa de texto WPF não tem janela própria: o foco Win32 fica no HwndWrapper que a hospeda.
                || nome.StartsWith("HwndWrapper", StringComparison.Ordinal)
                    && (Keyboard.FocusedElement is TextBoxBase || Keyboard.FocusedElement is PasswordBox);
        }

        private IntPtr Processar(int codigo, IntPtr removida, IntPtr ponteiro)
        {
            if (!_falhou && codigo >= 0 && removida == new IntPtr(1))
            {
                try
                {
                    Mensagem mensagem = Marshal.PtrToStructure<Mensagem>(ponteiro);
                    bool mouse = EntradaTracadoRamal.Botao(mensagem.Tipo), teclado = EntradaTracadoRamal.Teclado(mensagem.Tipo);
                    int tecla = teclado ? mensagem.WParam.ToInt32() : 0;
                    bool repetida = (mensagem.LParam.ToInt64() & (1L << 30)) != 0;
                    var decisao = default(DecisaoEntradaRamal);
                    if (_descartada)
                    {
                        // Sessão encerrada no meio de um gesto: resta consumir a repetição, a soltura e o segundo toque do clique duplo.
                        bool escoando = _entrada.Escoando;
                        decisao = _entrada.Escoar(mensagem.Tipo, tecla, repetida, Pressionada, mensagem.Tempo);
                        if (escoando && !_entrada.Escoando) Desligar();
                    }
                    else if (_somentePrevia ? teclado && (tecla == EntradaTracadoRamal.Espaco || tecla == EntradaTracadoRamal.Esc) : mouse || teclado)
                    {
                        bool escopo = NaVista(mensagem.Janela) && VistaDisponivel()
                            && (!mouse || _area.Contem(mensagem.X, mensagem.Y));
                        // Esc com o foco na barra também é da sessão: durante a montagem a barra pode nem receber a tecla.
                        // O Esc que fecha o menu do sistema da barra ou desfaz o arraste dela continua do Windows: a
                        // política encerra com Esc mesmo com a entrada suspensa.
                        escopo |= teclado && (tecla == EntradaTracadoRamal.Esc || _somentePrevia && tecla == EntradaTracadoRamal.Espaco) && _barra != IntPtr.Zero
                            && (mensagem.Janela == _barra || IsChild(_barra, mensagem.Janela)) && SemMenuNemArraste();
                        bool modificador = Pressionada(0x10) || Pressionada(0x11) || Pressionada(0x12)
                            || Pressionada(0x5B) || Pressionada(0x5C);
                        decisao = _entrada.Processar(mensagem.Tipo, tecla, repetida, modificador, escopo, Editavel(mensagem.Janela), mensagem.Tempo);
                    }
                    if (decisao.Consumir)
                    {
                        int x = mensagem.X, y = mensagem.Y;
                        mensagem.Tipo = 0; mensagem.WParam = mensagem.LParam = IntPtr.Zero; // WM_NULL
                        Marshal.StructureToPtr(mensagem, ponteiro, false);
                        if (decisao.Acao != AcaoTracadoRamal.Nenhuma) _pedir(decisao.Acao, x, y);
                    }
                }
                catch (Exception ex)
                {
                    _falhou = true;
                    Suspender();
                    Log.Erro("Traçar Ramal: entrada suspensa após falha no hook.", ex);
                    if (_descartada) Desligar();
                    else try { _pedir(AcaoTracadoRamal.Cancelar, 0, 0); } catch { /* Nunca lançar de dentro do hook nativo. */ }
                }
            }
            return CallNextHookEx(_hook, codigo, removida, ponteiro);
        }

        internal void FocarVista()
        {
            if (_descartada || _vista == IntPtr.Zero || NaVista(GetFocus()) || !RevitOuBarraNaFrente()) return;
            SetForegroundWindow(_somentePrevia ? GetAncestor(_vista, 2) : _dono);
            SetFocus(_vista);
        }

        public void Dispose()
        {
            _descartada = true;
            // A tecla ou o clique que encerrou a sessão pode continuar: o hook fica até a soltura e o prazo do clique duplo (ver Escoar).
            bool vivo = _hook != IntPtr.Zero && !_falhou;
            _entrada.Encerrar(vivo ? EntradaTracadoRamal.Identidades.Where(t => Pressionada(t) &&
                (!_somentePrevia || t == EntradaTracadoRamal.Espaco || t == EntradaTracadoRamal.Esc)) : new int[0], vivo ? (int)GetDoubleClickTime() : 0);
            if (!_entrada.Escoando) Desligar();
            else if (!LimpezasPendentes.Contains(this)) LimpezasPendentes.Add(this);
        }

        private void Desligar()
        {
            if (_hook == IntPtr.Zero) return;
            if (UnhookWindowsHookEx(_hook))
            {
                _hook = IntPtr.Zero;
                LimpezasPendentes.Remove(this);
            }
            else
            {
                if (!LimpezasPendentes.Contains(this)) LimpezasPendentes.Add(this);
                Log.Info("Traçar Ramal: Windows recusou remover o hook; entrada desativada e delegate preservado para nova tentativa.");
            }
        }

        internal static void TentarLimpezasPendentes()
        {
            foreach (EntradaViewportRamal entrada in LimpezasPendentes.ToArray()) entrada.Dispose();
        }

        private static bool Pressionada(int tecla) => (GetKeyState(tecla) & 0x8000) != 0;
        private delegate IntPtr Hook(int codigo, IntPtr wParam, IntPtr lParam);
        private delegate bool Enumerar(IntPtr janela, IntPtr dado);
        [StructLayout(LayoutKind.Sequential)] private struct Mensagem
        { internal IntPtr Janela; internal uint Tipo; internal IntPtr WParam, LParam; internal uint Tempo; internal int X, Y; internal uint Privado; }
        [StructLayout(LayoutKind.Sequential)] private struct PontoTela { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct EstadoThread
        {
            internal uint Tamanho, Flags;
            internal IntPtr Ativa, Foco, Captura, Menu, Movendo, Caret;
            internal AreaViewportRamal AreaCaret;
        }
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int tipo, Hook callback, IntPtr modulo, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int codigo, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr dono, Enumerar callback, IntPtr dado);
        [DllImport("user32.dll")] private static extern bool IsChild(IntPtr dono, IntPtr janela);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr janela);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr janela);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr janela, uint tipo);
        [DllImport("user32.dll")] private static extern IntPtr GetFocus();
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr janela);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr janela);
        [DllImport("user32.dll")] private static extern short GetKeyState(int tecla);
        [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out PontoTela ponto);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(PontoTela ponto);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref EstadoThread info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr janela, StringBuilder classe, int tamanho);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr janela, out uint processo);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    }
}
