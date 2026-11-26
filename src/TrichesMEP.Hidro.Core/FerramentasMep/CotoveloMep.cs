using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    public enum SentidoCotovelo { Cima, Baixo, Esquerda, Direita }

    public static class CotoveloMep
    {
        /// <summary>Saída perpendicular à boca. Num tubo inclinado, cima/baixo é a direção perpendicular
        /// mais próxima da vertical. Numa prumada, esquerda/direita acompanha a horizontal da vista.</summary>
        public static Ponto Direcao(Ponto boca, SentidoCotovelo sentido, Ponto direitaDaVista, Ponto cimaDaVista)
        {
            var eixo = Vetor.Unitario(boca);
            if (!Medida.Finito(eixo) || Vetor.Norma(eixo) == 0)
                throw new InvalidOperationException("O conector não tem direção definida.");
            var vertical = new Ponto(0, 0, 1);
            var esquerda = Vetor.Vetorial(vertical, eixo);
            bool prumada = Vetor.Norma(esquerda) < 1e-8;

            switch (sentido)
            {
                case SentidoCotovelo.Cima:
                case SentidoCotovelo.Baixo:
                    if (prumada)
                        throw new InvalidOperationException("Para uma ponta vertical, escolha cotovelo para a esquerda ou para a direita.");
                    var cima = Vetor.Unitario(Vetor.Vetorial(eixo, esquerda));
                    return sentido == SentidoCotovelo.Cima ? cima : Vetor.Escalar(cima, -1);
                case SentidoCotovelo.Esquerda:
                case SentidoCotovelo.Direita:
                    if (prumada)
                    {
                        var direita = new Ponto(direitaDaVista.X, direitaDaVista.Y, 0);
                        if (Vetor.Norma(direita) < 1e-8) direita = Vetor.Vetorial(cimaDaVista, vertical);
                        if (Vetor.Norma(direita) < 1e-8)
                            throw new InvalidOperationException("A vista não define a direção lateral da prumada.");
                        esquerda = Vetor.Escalar(direita, -1);
                    }
                    esquerda = Vetor.Unitario(esquerda);
                    return sentido == SentidoCotovelo.Esquerda ? esquerda : Vetor.Escalar(esquerda, -1);
                default: throw new ArgumentOutOfRangeException(nameof(sentido));
            }
        }

        /// <summary>Escolhe entre duas pontas livres pela distância ao raio que passa pelo clique.
        /// Assim a profundidade do ponto numa planta ou vista 3D não favorece a ponta errada.</summary>
        public static int EscolherPonta(ConectorMep primeira, ConectorMep segunda, Ponto cliqueMm, Ponto raioDaVista)
        {
            var raio = Vetor.Unitario(raioDaVista);
            if (!Medida.Finito(cliqueMm) || !Medida.Finito(raio) || Vetor.Norma(raio) == 0)
                throw new InvalidOperationException("O Revit não informou o ponto do clique na vista.");
            double Distancia(Ponto p) => Vetor.Norma(Vetor.Vetorial(Vetor.Subtrair(p, cliqueMm), raio));
            double a = Distancia(primeira.OrigemMm), b = Distancia(segunda.OrigemMm);
            if (Math.Abs(a - b) <= 0.01)
                throw new InvalidOperationException("As duas pontas ficam à mesma distância do clique. Clique mais perto de uma ponta ou use outra vista.");
            return a < b ? primeira.Id : segunda.Id;
        }
    }
}
