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
            if (!Medida.Finito(x) || !Medida.Finito(y) || !Medida.Finito(left) || !Medida.Finito(top) || !Medida.Finito(right) || !Medida.Finito(bottom) ||
                !Medida.Finito(larguraPixels) || !Medida.Finito(alturaPixels) || larguraPixels <= 0 || alturaPixels <= 0 ||
                x < left || x > right || y < top || y > bottom ||
                !Medida.Finito(canto1) || !Medida.Finito(canto2) || !Normalizar(direita, out direita) || !Normalizar(cima, out cima) ||
                Math.Abs(Produto(direita, cima)) > 1e-9) return false;

            // Diferenças locais evitam subtrair projeções absolutas grandes em modelos georreferenciados.
            var delta = new Ponto(canto2.X - canto1.X, canto2.Y - canto1.Y, canto2.Z - canto1.Z);
            double largura = Produto(delta, direita), altura = Produto(delta, cima);
            if (!Medida.Finito(largura) || !Medida.Finito(altura) || Math.Abs(largura) <= 1e-9 || Math.Abs(altura) <= 1e-9) return false;
            var residual = new Ponto(delta.X - largura * direita.X - altura * cima.X,
                delta.Y - largura * direita.Y - altura * cima.Y, delta.Z - largura * direita.Z - altura * cima.Z);
            double tolerancia = 1e-9 * Math.Max(1, Math.Max(Math.Abs(largura), Math.Abs(altura)));
            if (!Medida.Finito(residual) || Math.Abs(residual.X) > tolerancia || Math.Abs(residual.Y) > tolerancia ||
                Math.Abs(residual.Z) > tolerancia) return false;

            double horizontal = Math.Min(0, largura) + (x - left) / larguraPixels * Math.Abs(largura);
            double vertical = Math.Max(0, altura) - (y - top) / alturaPixels * Math.Abs(altura);
            var convertido = new Ponto(canto1.X + horizontal * direita.X + vertical * cima.X,
                canto1.Y + horizontal * direita.Y + vertical * cima.Y, canto1.Z + horizontal * direita.Z + vertical * cima.Z);
            if (!Medida.Finito(convertido)) return false;
            ponto = convertido;
            return true;
        }

        public static bool TentarNoNivel(Ponto tela,Ponto direcaoVista,Ponto centro,out Ponto resultado)
        {
            resultado=default;
            if(!Medida.Finito(tela) || !Medida.Finito(centro) || !Normalizar(direcaoVista,out var normal) ||
                Math.Abs(normal.Z)<1e-6) return false;
            double t=(centro.Z-tela.Z)/normal.Z;
            resultado=new Ponto(tela.X+t*normal.X,tela.Y+t*normal.Y,centro.Z);
            return Medida.Finito(resultado);
        }

        public static Ponto PontoNoEixoEmPlanta(Ponto clique,double nivel,Ponto a,Ponto b)
        {
            double dx=b.X-a.X,dy=b.Y-a.Y,dz=b.Z-a.Z,h2=dx*dx+dy*dy;
            // Em uma prumada, a posição em planta não distingue as cotas. Restringir à
            // extensão do tubo realmente selecionado e ao pavimento das louças.
            double t=h2<1e-10 || Math.Abs(dz)>Math.Sqrt(h2)*57.29 ?
                (Math.Abs(dz)<1e-9 ? 0 : (nivel-a.Z)/dz) : ((clique.X-a.X)*dx+(clique.Y-a.Y)*dy)/h2;
            t=Math.Max(0,Math.Min(1,t));
            return new Ponto(a.X+t*dx,a.Y+t*dy,a.Z+t*dz);
        }

        private static bool Normalizar(Ponto vetor, out Ponto unidade)
        {
            unidade = default;
            if (!Medida.Finito(vetor)) return false;
            double modulo = Math.Sqrt(Produto(vetor, vetor));
            if (!Medida.Finito(modulo) || modulo <= 1e-9) return false;
            unidade = new Ponto(vetor.X / modulo, vetor.Y / modulo, vetor.Z / modulo);
            return true;
        }

        private static double Produto(Ponto a, Ponto b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    }
}
