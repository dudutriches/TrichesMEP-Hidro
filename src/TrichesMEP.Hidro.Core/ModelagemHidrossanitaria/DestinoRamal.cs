using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>O que um ponto da planta significa para o ramal: a ponta livre capturada perto dele ou o próprio
    /// ponto, as rotas até lá e o que dizer ao usuário.</summary>
    public sealed class DestinoRamal
    {
        private DestinoRamal(Ponto pontoMm, IReadOnlyList<AlternativaRamal> alternativas, CapturaRamal captura,
            string aviso, string semRota)
        {
            PontoMm = pontoMm; Alternativas = alternativas; Captura = captura; Aviso = aviso; SemRota = semRota;
        }

        /// <summary>A ponta capturada, quando há; senão o ponto avaliado.</summary>
        public Ponto PontoMm { get; }
        public IReadOnlyList<AlternativaRamal> Alternativas { get; }
        /// <summary>Nulo sem ponta livre no alcance ou com a captura desligada.</summary>
        public CapturaRamal Captura { get; }
        /// <summary>O que o usuário precisa ver junto das rotas; nulo quando não há.</summary>
        public string Aviso { get; }
        /// <summary>Por que não há rota; nulo quando há.</summary>
        public string SemRota { get; }

        /// <param name="soRetoPorque">Por que só o ramal reto está disponível (o tipo de tubo não montou a curva no
        /// ensaio); nulo quando todas as rotas valem. Com ele, as rotas com curva saem e o motivo acompanha o destino.</param>
        public static DestinoRamal Avaliar(SaidaRamal saida, IReadOnlyCollection<PontaLivreRamal> pontas, Ponto pontoMm,
            double raioMm, bool capturar, string soRetoPorque)
        {
            CapturaRamal captura = capturar ? CapturaRamal.NoCursor(saida, pontas, pontoMm.X, pontoMm.Y, raioMm) : null;
            string motivo = null;
            IReadOnlyList<AlternativaRamal> alternativas = captura?.Alternativas ?? (soRetoPorque == null
                ? TracadoRamal.CalcularAlternativas(saida, pontoMm.X, pontoMm.Y, out motivo)
                : TracadoRamal.CalcularReta(saida, pontoMm.X, pontoMm.Y, out motivo));
            if (soRetoPorque != null) alternativas = alternativas.Where(a => a.EhReta).ToArray();
            return new DestinoRamal(captura?.Ponta.PosicaoMm ?? pontoMm, alternativas, captura,
                captura?.Aviso ?? soRetoPorque,
                alternativas.Count > 0 ? null : captura?.Recusa ?? motivo ?? soRetoPorque + " Só o ramal reto fica disponível.");
        }
    }
}
