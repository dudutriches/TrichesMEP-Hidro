using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Estado da intenção; não conhece documentos, transações ou coordenadas de tela.</summary>
    public sealed class EstadoTracadoRamal
    {
        private AlternativaRamal[] _alternativas = Array.Empty<AlternativaRamal>();
        public Ponto? Destino { get; private set; }
        public bool Fixado { get; private set; }
        public bool Encerrado { get; private set; }
        public int Indice { get; private set; }
        public int Quantidade => _alternativas.Length;
        public IReadOnlyList<AlternativaRamal> Alternativas => _alternativas;
        public AlternativaRamal Atual => Encerrado || Quantidade == 0 ? null : _alternativas[Indice];
        public bool PodeAlternar => Quantidade > 1;
        public bool PodeConfirmar => !Encerrado && Fixado && Atual != null;
        /// <summary>Ação aceita por <see cref="Pedir"/> e ainda não processada pela sessão.</summary>
        public AcaoTracadoRamal Pendente { get; private set; }
        /// <summary>Esc ou Encerrar chegou: a sessão encerra depois da ação pendente.</summary>
        public bool CancelamentoPedido { get; private set; }

        private OpcoesTracadoRamal _opcoesPendentes;

        private bool PodePedir(bool ocupada) => !Encerrado && !ocupada && !CancelamentoPedido &&
            Pendente == AcaoTracadoRamal.Nenhuma && _opcoesPendentes == null;

        // Compartilha a fila com a vista. Um clique não pode confirmar uma rota calculada antes da edição.
        public bool PedirOpcoes(OpcoesTracadoRamal novas, bool ocupada)
        {
            if (novas == null || !PodePedir(ocupada)) return false;
            _opcoesPendentes = novas;
            return true;
        }

        public OpcoesTracadoRamal RetirarOpcoes()
        {
            var opcoes = _opcoesPendentes;
            _opcoesPendentes = null;
            return CancelamentoPedido || Encerrado ? null : opcoes;
        }

        /// <summary>Portão das intenções que chegam pela vista e pela barra, antes de a sessão consultar o Revit.
        /// Cancelar sempre vale, também com uma ação pendente ou a sessão ocupada: a ação é processada e só então a
        /// sessão encerra. Depois dele nada mais entra (um Enter ou clique colado no Esc não cria ramal); ocupada ou
        /// com outra ação pendente, a nova é descartada. Devolve se o pedido foi aceito.</summary>
        public bool Pedir(AcaoTracadoRamal acao, bool ocupada)
        {
            if (Encerrado || acao == AcaoTracadoRamal.Nenhuma) return false;
            if (acao == AcaoTracadoRamal.Cancelar) { CancelamentoPedido = true; return true; }
            if (!PodePedir(ocupada)) return false;
            Pendente = acao;
            return true;
        }

        public AcaoTracadoRamal RetirarPendente()
        {
            AcaoTracadoRamal acao = Interpretar(Pendente);
            Pendente = AcaoTracadoRamal.Nenhuma;
            return acao;
        }

        public void AtualizarDestino(Ponto ponto, IReadOnlyList<AlternativaRamal> alternativas)
        {
            if (Encerrado || Fixado) return;
            string anterior = Atual?.Id;
            Destino = ponto;
            _alternativas = alternativas?.ToArray() ?? Array.Empty<AlternativaRamal>();
            Indice = Math.Max(0, Array.FindIndex(_alternativas, a => a.Id == anterior));
        }
        public bool Fixar()
        {
            if (Encerrado || Atual == null) return false;
            Fixado = true; return true;
        }
        /// <summary>Com o destino fixado, o clique esquerdo confirma. O direito não: no Revit ele abre o menu com Cancelar.</summary>
        public AcaoTracadoRamal Interpretar(AcaoTracadoRamal acao) =>
            PodeConfirmar && acao == AcaoTracadoRamal.FixarDestino ? AcaoTracadoRamal.Confirmar : acao;
        public void Alternar() { if (PodeAlternar) Indice = (Indice + 1) % Quantidade; }
        public void RecusarMontagemAtual()
        {
            if (Atual == null) return;
            _alternativas = _alternativas.Where((a, i) => i != Indice).ToArray();
            if (Indice >= Quantidade) Indice = 0;
            if (Quantidade == 0) Fixado = false;
        }
        public void Ajustar() { if (!Encerrado) Fixado = false; }
        public void ReiniciarDestino()
        {
            Fixado = false; Destino = null; Indice = 0;
            _alternativas = Array.Empty<AlternativaRamal>();
        }
        public void Encerrar() { Encerrado = true; Pendente = AcaoTracadoRamal.Nenhuma; ReiniciarDestino(); }
    }
}
