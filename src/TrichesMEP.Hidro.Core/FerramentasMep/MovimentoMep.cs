using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    /// <summary>Giro em torno de um eixo unitário que passa pelo pivô, no sentido de <see cref="Vetor.Girar"/>.</summary>
    public sealed class Rotacao
    {
        public Rotacao(Ponto pivoMm, Ponto eixo, double radianos)
        {
            PivoMm = pivoMm; Eixo = eixo; Radianos = radianos;
        }

        public Ponto PivoMm { get; }
        public Ponto Eixo { get; }
        public double Radianos { get; }

        public Ponto AplicarEmPonto(Ponto p) => Vetor.Somar(PivoMm, Vetor.Girar(Vetor.Subtrair(p, PivoMm), Eixo, Radianos));
    }

    public static class MovimentoMep
    {
        private static readonly Ponto Z = new Ponto(0, 0, 1);
        // Abaixo disto a distância entre os conectores é arredondamento do Revit.
        private const double DistanciaMinimaMm = 0.01;

        /// <summary>Falso quando os conectores já se encontram e, ao alinhar, já estão opostos: a ligação não move peça nenhuma.</summary>
        public static bool SaiDoLugar(ParDeConectores par, bool alinhar) =>
            par.DistanciaMm > DistanciaMinimaMm || alinhar && ParaOpor(par).Radianos != 0;

        /// <summary>Quanto o móvel anda para a origem do seu conector cair na do fixo.</summary>
        public static Ponto Translacao(ParDeConectores par) => Vetor.Subtrair(par.Fixo.OrigemMm, par.Movel.OrigemMm);

        /// <summary>Giro do móvel em torno da origem do seu conector até a direção dele ficar oposta à do fixo.
        /// O eixo sai com Z não negativo; no mesmo sentido, meia volta num eixo perpendicular, de preferência Z.</summary>
        public static Rotacao ParaOpor(ParDeConectores par)
        {
            var atual = Vetor.Unitario(par.Movel.Direcao);
            var alvo = Vetor.Escalar(Vetor.Unitario(par.Fixo.Direcao), -1);
            var cruz = Vetor.Vetorial(atual, alvo);
            double seno = Vetor.Norma(cruz), cosseno = Vetor.Produto(atual, alvo);
            var pivo = par.Movel.OrigemMm;

            if (seno < 1e-9)
            {
                if (cosseno > 0) return new Rotacao(pivo, Z, 0);
                // Z projetado no plano perpendicular à direção; com a direção vertical, X.
                var eixoMeiaVolta = Vetor.Unitario(Vetor.Subtrair(Z, Vetor.Escalar(atual, Vetor.Produto(Z, atual))));
                if (Vetor.Norma(eixoMeiaVolta) < 0.5) eixoMeiaVolta = new Ponto(1, 0, 0);
                return new Rotacao(pivo, eixoMeiaVolta, Math.PI);
            }

            var eixo = Vetor.Escalar(cruz, 1 / seno);
            double radianos = Math.Atan2(seno, cosseno);
            return eixo.Z < 0 ? new Rotacao(pivo, Vetor.Escalar(eixo, -1), -radianos) : new Rotacao(pivo, eixo, radianos);
        }
    }
}
