using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class RotaRamal
    {
        internal RotaRamal(Ponto[] pontosMm, double diametroMm, double declividadePercentual,
            double comprimentoHorizontalMm, double quedaMm)
        {
            PontosMm = Array.AsReadOnly(pontosMm);
            DiametroMm = diametroMm;
            DeclividadePercentual = declividadePercentual;
            ComprimentoHorizontalMm = comprimentoHorizontalMm;
            QuedaMm = quedaMm;
        }

        public IReadOnlyList<Ponto> PontosMm { get; }
        public double DiametroMm { get; }
        public double DeclividadePercentual { get; }
        public double ComprimentoHorizontalMm { get; }
        public double QuedaMm { get; }
    }

    public static class TracadoRamal
    {
        /// <summary>Avança pela direção de saída e, quando preciso, vira 45° em planta para chegar ao destino.
        /// A cota parte da origem e desce na declividade informada sobre a distância horizontal.</summary>
        public static bool TentarCalcular(Ponto origemMm, double direcaoX, double direcaoY,
            double destinoXmm, double destinoYmm, double diametroMm, double declividadePercentual,
            double comprimentoMinimoMm, out RotaRamal rota, out string motivo)
        {
            rota = null;
            if (!Finito(origemMm.X) || !Finito(origemMm.Y) || !Finito(origemMm.Z) ||
                !Finito(destinoXmm) || !Finito(destinoYmm))
            {
                motivo = "A origem e o destino precisam ter coordenadas válidas.";
                return false;
            }

            double moduloDirecao = Math.Sqrt(direcaoX * direcaoX + direcaoY * direcaoY);
            if (!Finito(moduloDirecao) || moduloDirecao <= 1e-9)
            {
                motivo = "A saída precisa ter uma direção em planta.";
                return false;
            }

            if (!Positivo(diametroMm) || !Positivo(declividadePercentual) || !Positivo(comprimentoMinimoMm))
            {
                motivo = "Informe DN, declividade e comprimento mínimo positivos.";
                return false;
            }

            double eixoX = direcaoX / moduloDirecao;
            double eixoY = direcaoY / moduloDirecao;
            double deltaX = destinoXmm - origemMm.X;
            double deltaY = destinoYmm - origemMm.Y;
            double avanco = deltaX * eixoX + deltaY * eixoY;
            double desvio = Math.Abs(deltaY * eixoX - deltaX * eixoY);
            bool emLinha = desvio <= Medida.Epsilon;
            double trechoReto = emLinha ? avanco : avanco - desvio;
            double diagonal = emLinha ? 0 : desvio * Math.Sqrt(2);
            if (!Finito(trechoReto) || !Finito(diagonal) || trechoReto < comprimentoMinimoMm ||
                (!emLinha && diagonal < comprimentoMinimoMm))
            {
                motivo = "Escolha um destino à frente que permita o comprimento mínimo de cada trecho.";
                return false;
            }

            double declividade = declividadePercentual / 100;
            double comprimentoHorizontal = trechoReto + diagonal;
            double queda = comprimentoHorizontal * declividade;
            var fimDoReto = new Ponto(origemMm.X + trechoReto * eixoX, origemMm.Y + trechoReto * eixoY,
                origemMm.Z - trechoReto * declividade);
            double cotaDestino = origemMm.Z - queda;
            if (!Finito(fimDoReto.X) || !Finito(fimDoReto.Y) || !Finito(cotaDestino) ||
                !(fimDoReto.Z < origemMm.Z) || (!emLinha && !(cotaDestino < fimDoReto.Z)))
            {
                motivo = "A declividade informada não produz uma queda válida para o destino.";
                return false;
            }

            Ponto[] pontos = emLinha
                ? new[] { origemMm, fimDoReto }
                : new[] { origemMm, fimDoReto, new Ponto(destinoXmm, destinoYmm, cotaDestino) };
            rota = new RotaRamal(pontos, diametroMm, declividadePercentual, comprimentoHorizontal, queda);
            motivo = string.Empty;
            return true;
        }

        private static bool Finito(double valor) => !double.IsNaN(valor) && !double.IsInfinity(valor);
        private static bool Positivo(double valor) => Finito(valor) && valor > 0;
    }
}
