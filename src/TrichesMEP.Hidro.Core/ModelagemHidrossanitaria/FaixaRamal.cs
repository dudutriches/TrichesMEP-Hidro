using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static class FaixaRamal
    {
        /// <summary>Contorno em planta de uma rota com a largura do tubo, para a prévia em faixa.
        /// Devolve esquerda e direita de cada vértice, intercaladas, com junta em esquadria nas curvas;
        /// vazio quando a rota não tem extensão ou dobra sobre si mesma. A unidade é a dos pontos.</summary>
        public static Ponto[] Contorno(IReadOnlyList<Ponto> eixo, double largura)
        {
            if (eixo == null || eixo.Count < 2 || !(largura > 0) || double.IsInfinity(largura)) return new Ponto[0];
            var direcoes = new (double X, double Y)[eixo.Count - 1];
            for (int i = 0; i < direcoes.Length; i++)
            {
                double dx = eixo[i + 1].X - eixo[i].X, dy = eixo[i + 1].Y - eixo[i].Y;
                double modulo = Math.Sqrt(dx * dx + dy * dy);
                if (!(modulo > 1e-9) || double.IsInfinity(modulo)) return new Ponto[0];
                direcoes[i] = (dx / modulo, dy / modulo);
            }

            var contorno = new Ponto[eixo.Count * 2];
            for (int i = 0; i < eixo.Count; i++)
            {
                var antes = direcoes[Math.Max(i - 1, 0)];
                var depois = direcoes[Math.Min(i, direcoes.Length - 1)];
                // Normal à esquerda de cada trecho; a esquadria segue a bissetriz e alonga para manter a largura.
                double nx = -antes.Y - depois.Y, ny = antes.X + depois.X;
                double modulo = Math.Sqrt(nx * nx + ny * ny);
                if (modulo < 0.4) return new Ponto[0]; // curva acima de ~157°: a esquadria explodiria
                nx /= modulo; ny /= modulo;
                double meia = largura / 2 / (nx * -antes.Y + ny * antes.X);
                contorno[2 * i] = new Ponto(eixo[i].X + nx * meia, eixo[i].Y + ny * meia, eixo[i].Z);
                contorno[2 * i + 1] = new Ponto(eixo[i].X - nx * meia, eixo[i].Y - ny * meia, eixo[i].Z);
            }
            return contorno;
        }
    }
}
