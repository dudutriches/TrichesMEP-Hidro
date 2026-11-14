using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Estado da intenção; não conhece documentos, transações ou coordenadas de tela.</summary>
    public sealed class EstadoTracadoRamal
    {
        private IReadOnlyList<AlternativaRamal> _alternativas = Array.Empty<AlternativaRamal>();
        public Ponto? Destino { get; private set; }
        public bool Fixado { get; private set; }
        public bool Encerrado { get; private set; }
        public int Indice { get; private set; }
        public int Quantidade => _alternativas.Count;
        public IReadOnlyList<AlternativaRamal> Alternativas => _alternativas;
        public AlternativaRamal Atual => Encerrado || Quantidade == 0 ? null : _alternativas[Indice];
        public bool PodeConfirmar => !Encerrado && Fixado && Atual != null;

        public void AtualizarDestino(Ponto ponto, IReadOnlyList<AlternativaRamal> alternativas)
        {
            if (Encerrado || Fixado) return;
            string anterior = Atual?.Id;
            Destino = ponto;
            _alternativas = alternativas?.ToArray() ?? Array.Empty<AlternativaRamal>();
            Indice = Math.Max(0, Array.FindIndex(_alternativas.ToArray(), a => a.Id == anterior));
        }
        public bool Fixar()
        {
            if (Encerrado || Atual == null) return false;
            Fixado = true; return true;
        }
        /// <summary>Com o destino fixado, o clique esquerdo confirma. O direito não: no Revit ele abre o menu com Cancelar.</summary>
        public AcaoTracadoRamal Interpretar(AcaoTracadoRamal acao) =>
            PodeConfirmar && acao == AcaoTracadoRamal.FixarDestino ? AcaoTracadoRamal.Confirmar : acao;
        public void Alternar() { if (!Encerrado && Quantidade > 1) Indice = (Indice + 1) % Quantidade; }
        public void Ajustar() { if (!Encerrado) Fixado = false; }
        public void ReiniciarDestino()
        {
            Fixado = false; Destino = null; Indice = 0;
            _alternativas = Array.Empty<AlternativaRamal>();
        }
        public void Encerrar() { Encerrado = true; ReiniciarDestino(); }
    }
}
