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

        /// <summary>Divide a rota nas peças da prévia: tubos e, em cada curva, a peça da curva como trecho próprio.
        /// O alcance da curva de cada lado do vértice é a perna medida da conexão real, quando informada;
        /// sem ela é nominal (meia largura mais o avanço da esquadria). Fica limitado à metade do trecho vizinho.</summary>
        public static IReadOnlyList<(bool Curva, Ponto[] Contorno)> Pecas(IReadOnlyList<Ponto> eixo, double largura,
            double? alcanceCurva = null)
        {
            var pecas = new List<(bool, Ponto[])>();
            if (Contorno(eixo, largura).Length == 0) return pecas;
            var alcance = new double[eixo.Count];
            for (int i = 1; i < eixo.Count - 1; i++)
            {
                double antes = Distancia(eixo[i - 1], eixo[i]), depois = Distancia(eixo[i], eixo[i + 1]);
                double cosseno = ((eixo[i].X - eixo[i - 1].X) * (eixo[i + 1].X - eixo[i].X)
                    + (eixo[i].Y - eixo[i - 1].Y) * (eixo[i + 1].Y - eixo[i].Y)) / (antes * depois);
                double angulo = Math.Acos(Math.Max(-1, Math.Min(1, cosseno)));
                if (angulo > 1e-6)
                    alcance[i] = Math.Min(alcanceCurva ?? largura / 2 * Math.Tan(angulo / 2) + largura / 2,
                        Math.Min(antes, depois) / 2);
            }
            for (int i = 0; i < eixo.Count - 1; i++)
            {
                Ponto inicio = Avancar(eixo[i], eixo[i + 1], alcance[i]), fim = Avancar(eixo[i + 1], eixo[i], alcance[i + 1]);
                if (Distancia(inicio, fim) > 1e-9) pecas.Add((false, Contorno(new[] { inicio, fim }, largura)));
                if (alcance[i + 1] > 0)
                    pecas.Add((true, Contorno(new[] { fim, eixo[i + 1], Avancar(eixo[i + 1], eixo[i + 2], alcance[i + 1]) }, largura)));
            }
            return pecas;
        }

        private static double Distancia(Ponto a, Ponto b) =>
            Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static Ponto Avancar(Ponto de, Ponto para, double distancia)
        {
            double fracao = distancia / Distancia(de, para);
            return new Ponto(de.X + (para.X - de.X) * fracao, de.Y + (para.Y - de.Y) * fracao, de.Z);
        }
    }
}
