using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class TrechoPrincipalRamal
    {
        public TrechoPrincipalRamal(int tuboId, Ponto inicioMm, Ponto fimMm, double diametroMm, int sistemaId)
        {
            TuboId = tuboId; InicioMm = inicioMm; FimMm = fimMm; DiametroMm = diametroMm; SistemaId = sistemaId;
        }

        public int TuboId { get; }
        public Ponto InicioMm { get; }
        public Ponto FimMm { get; }
        public double DiametroMm { get; }
        public int SistemaId { get; }
        public double DeclividadePercentual => 100 * Math.Abs(FimMm.Z - InicioMm.Z) / RotaRamal.Horizontal(InicioMm, FimMm);

        public DerivacaoRamal Projetar(double xMm, double yMm, double margemMm)
        {
            if (!Medida.Finito(InicioMm) || !Medida.Finito(FimMm) || !Medida.Finito(xMm) || !Medida.Finito(yMm) ||
                !Medida.Finito(margemMm) || margemMm < 0 || !Medida.Positivo(DiametroMm)) return null;
            double dx = FimMm.X - InicioMm.X, dy = FimMm.Y - InicioMm.Y, dz = FimMm.Z - InicioMm.Z;
            double horizontal = RotaRamal.Horizontal(InicioMm, FimMm);
            if (!Medida.Positivo(horizontal) || horizontal / Math.Sqrt(horizontal * horizontal + dz * dz) < TracadoRamal.HorizontalMinimo) return null;
            double t = ((xMm - InicioMm.X) * dx + (yMm - InicioMm.Y) * dy) / (horizontal * horizontal);
            if (!Medida.Finito(t) || t < 0 || t > 1 || Math.Min(t, 1 - t) * horizontal < margemMm) return null;
            return new DerivacaoRamal(this, new Ponto(InicioMm.X + t * dx, InicioMm.Y + t * dy, InicioMm.Z + t * dz));
        }
    }

    public sealed class DerivacaoRamal
    {
        internal DerivacaoRamal(TrechoPrincipalRamal trecho, Ponto pontoMm) { Trecho = trecho; PontoMm = pontoMm; }
        public TrechoPrincipalRamal Trecho { get; }
        public int TuboId => Trecho.TuboId;
        public Ponto PontoMm { get; }
        public double DiametroMm => Trecho.DiametroMm;
        public int SistemaId => Trecho.SistemaId;

        public SaidaRamal SaidaPara(double xMm, double yMm, double declividadePercentual, double comprimentoMinimoMm,
            double anguloNominalGraus = 45, double? diametroRamalMm = null)
        {
            double dn = diametroRamalMm ?? DiametroMm;
            if (!Medida.Positivo(dn) || dn > DiametroMm + TracadoRamal.ToleranciaDeDnMm) return null;
            if (!Medida.Finito(xMm) || !Medida.Finito(yMm) || !Medida.Positivo(comprimentoMinimoMm) ||
                !DirecaoDoBraco(declividadePercentual, anguloNominalGraus, xMm - PontoMm.X, yMm - PontoMm.Y,
                    out Ponto eixo, out _)) return null;
            return new SaidaRamal(PontoMm, eixo.X, eixo.Y, SistemaId, dn, declividadePercentual, comprimentoMinimoMm);
        }

        // O produto escalar das duas direções no espaço fixa o ângulo da peça. A projeção horizontal escolhe
        // o lado indicado e o giro em torno da principal fornece a componente vertical restante.
        internal bool DirecaoDoBraco(double percentual, double graus, double ladoX, double ladoY, out Ponto eixo, out double giro)
        {
            eixo = default; giro = 0;
            if (!Medida.Positivo(percentual) || (graus != 45 && graus != 90) || Trecho.DeclividadePercentual < 0.1) return false;
            Ponto a = Trecho.InicioMm, b = Trecho.FimMm;
            if (a.Z < b.Z) { a = Trecho.FimMm; b = Trecho.InicioMm; }
            double horizontal = RotaRamal.Horizontal(a, b), ux = (b.X - a.X) / horizontal, uy = (b.Y - a.Y) / horizontal;
            double s = percentual / 100, t = (a.Z - b.Z) / horizontal;
            double fatorRamal = Math.Sqrt(1 + s * s), fatorPrincipal = Math.Sqrt(1 + t * t);
            double cosPeca = graus == 90 ? 0 : Math.Sqrt(0.5), sinPeca = graus == 90 ? 1 : Math.Sqrt(0.5);
            double cosPlanta = cosPeca * fatorRamal * fatorPrincipal - s * t;
            double sinGiro = (s / fatorRamal * fatorPrincipal - cosPeca * t) / sinPeca;
            if (!Medida.Finito(cosPlanta) || Math.Abs(cosPlanta) >= 1 || sinGiro < -1e-10 || sinGiro > 1) return false;
            double sinal = ux * ladoY - uy * ladoX >= 0 ? 1 : -1;
            double sinPlanta = sinal * Math.Sqrt(1 - cosPlanta * cosPlanta);
            eixo = new Ponto(ux * cosPlanta - uy * sinPlanta, uy * cosPlanta + ux * sinPlanta, -s);
            giro = Math.Asin(Math.Max(0, sinGiro)) * 180 / Math.PI;
            return true;
        }
    }
}
