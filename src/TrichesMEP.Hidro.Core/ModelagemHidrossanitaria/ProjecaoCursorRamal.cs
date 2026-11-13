using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static class ProjecaoCursorRamal
    {
        /// <summary>Converte pixels no retângulo da vista em coordenadas do modelo, na unidade dos cantos informados.</summary>
        public static bool TentarProjetar(double x, double y, double left, double top, double right, double bottom,
            Ponto canto1, Ponto canto2, Ponto direita, Ponto cima, out Ponto ponto)
        {
            ponto = default;
            double larguraPixels = right - left, alturaPixels = bottom - top;
            if (!Finito(x) || !Finito(y) || !Finito(left) || !Finito(top) || !Finito(right) || !Finito(bottom) ||
                !Finito(larguraPixels) || !Finito(alturaPixels) || larguraPixels <= 0 || alturaPixels <= 0 ||
                x < left || x > right || y < top || y > bottom ||
                !Valido(canto1) || !Valido(canto2) || !Normalizar(direita, out direita) || !Normalizar(cima, out cima) ||
                Math.Abs(Produto(direita, cima)) > 1e-9) return false;

            // Diferenças locais evitam subtrair projeções absolutas grandes em modelos georreferenciados.
            var delta = new Ponto(canto2.X - canto1.X, canto2.Y - canto1.Y, canto2.Z - canto1.Z);
            double largura = Produto(delta, direita), altura = Produto(delta, cima);
            if (!Finito(largura) || !Finito(altura) || Math.Abs(largura) <= 1e-9 || Math.Abs(altura) <= 1e-9) return false;
            var residual = new Ponto(delta.X - largura * direita.X - altura * cima.X,
                delta.Y - largura * direita.Y - altura * cima.Y, delta.Z - largura * direita.Z - altura * cima.Z);
            double tolerancia = 1e-9 * Math.Max(1, Math.Max(Math.Abs(largura), Math.Abs(altura)));
            if (!Valido(residual) || Math.Abs(residual.X) > tolerancia || Math.Abs(residual.Y) > tolerancia ||
                Math.Abs(residual.Z) > tolerancia) return false;

            double horizontal = Math.Min(0, largura) + (x - left) / larguraPixels * Math.Abs(largura);
            double vertical = Math.Max(0, altura) - (y - top) / alturaPixels * Math.Abs(altura);
            var convertido = new Ponto(canto1.X + horizontal * direita.X + vertical * cima.X,
                canto1.Y + horizontal * direita.Y + vertical * cima.Y, canto1.Z + horizontal * direita.Z + vertical * cima.Z);
            if (!Valido(convertido)) return false;
            ponto = convertido;
            return true;
        }

        private static bool Normalizar(Ponto vetor, out Ponto unidade)
        {
            unidade = default;
            if (!Valido(vetor)) return false;
            double modulo = Math.Sqrt(Produto(vetor, vetor));
            if (!Finito(modulo) || modulo <= 1e-9) return false;
            unidade = new Ponto(vetor.X / modulo, vetor.Y / modulo, vetor.Z / modulo);
            return true;
        }

        private static double Produto(Ponto a, Ponto b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        private static bool Finito(double valor) => !double.IsNaN(valor) && !double.IsInfinity(valor);
        private static bool Valido(Ponto ponto) => Finito(ponto.X) && Finito(ponto.Y) && Finito(ponto.Z);
    }
}
