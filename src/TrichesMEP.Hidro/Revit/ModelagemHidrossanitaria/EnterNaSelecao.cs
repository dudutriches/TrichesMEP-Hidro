using System;
using System.Runtime.InteropServices;
using static TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.JanelaNativa;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Durante um PickObject, o Enter na vista vira um Esc marcado: a seleção termina e o comando sabe que foi
    /// pedida a troca de lado. O Esc do teclado continua encerrando. Mesma técnica de <c>IndicacaoSaida.CliqueNaVista</c>.</summary>
    internal sealed class EnterNaSelecao : IDisposable
    {
        // Espaço também vira o lado: é a tecla que o One Click usa para trocar de opção (pedido do usuário, 25/11).
        private const int Enter = 0x0D, Espaco = 0x20;
        private readonly IntPtr _vista, _raiz;
        private readonly Hook _callback;
        private IntPtr _hook;
        private bool _ativo = true;

        internal bool PediuTroca { get; private set; }
        internal void Rearmar() => PediuTroca = false;

        internal EnterNaSelecao(IntPtr janelaRevit, AreaViewportRamal area)
        {
            _vista = VistaDaSelecao(janelaRevit, area);
            if (_vista == IntPtr.Zero) throw new InvalidOperationException("A janela gráfica do Revit não está disponível para a seleção.");
            _raiz = GetAncestor(_vista, 2);
            _callback = Observar;
            _hook = ObservarMensagens(_callback);
            if (_hook == IntPtr.Zero) throw new InvalidOperationException("Não foi possível ler o Enter durante a seleção.");
        }

        private IntPtr Observar(int codigo, IntPtr retirada, IntPtr endereco)
        {
            if (_ativo && codigo >= 0 && retirada == new IntPtr(1))
            {
                var m = Marshal.PtrToStructure<Mensagem>(endereco);
                // Só a vista, uma filha dela ou a janela principal com o foco: o Enter de uma caixa de texto segue para ela.
                bool naVista = m.Janela == _vista || IsChild(_vista, m.Janela) || m.Janela == _raiz;
                long tecla = m.WParam.ToInt64();
                if (m.Tipo == KeyDown && (tecla == Enter || tecla == Espaco) && naVista)
                {
                    PediuTroca = true;
                    m.ConverterEmEsc(endereco, m.Janela);
                }
            }
            return CallNextHookEx(_hook, codigo, retirada, endereco);
        }

        public void Dispose()
        {
            _ativo = false;
            RemoverOuReter(ref _hook, _callback);
        }
    }
}
