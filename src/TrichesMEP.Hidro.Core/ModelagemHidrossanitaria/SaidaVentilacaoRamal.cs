using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Saída de ventilação num ramal existente: tê com a boca girada, joelho de 45° e tubo final em aclive de 1%,
    /// perpendicular ao ramal em planta. O 1% vem do giro da boca, para servir a curva de 45° de ângulo fixo.</summary>
    public sealed class SaidaVentilacaoRamal
    {
        public const double AclivePercentual = 1, TuboFinalMm = 150, AnguloJoelhoGraus = 45;

        public Ponto TeMm { get; }
        public Ponto Boca { get; }
        public Ponto JoelhoMm { get; }
        public Ponto Final { get; }
        public Ponto PontaMm { get; }
        /// <summary>Ângulo da boca a partir do "para cima" perpendicular ao ramal.</summary>
        public double GiroGraus { get; }

        private SaidaVentilacaoRamal(Ponto te, Ponto boca, Ponto joelho, Ponto final, Ponto ponta, double giro)
        {
            TeMm = te; Boca = boca; JoelhoMm = joelho; Final = final; PontaMm = ponta; GiroGraus = giro;
        }

        public static double? DnVentilacao(double dnRamalMm)
        {
            bool Perto(double dn) => Math.Abs(dnRamalMm - dn) <= 0.5;
            if (Perto(75) || Perto(100)) return 50;
            if (Perto(40)) return 40;
            if (Perto(50)) return 50;
            return null;
        }

        /// <summary>Família de junção Y que não é um tê. O Revit pode forçar uma junção paramétrica a 90°, e aí a geometria
        /// não a distingue de um tê: só o nome distingue. "Te_Juncao" é tê.</summary>
        public static bool EhJuncaoY(string familia)
        {
            string nome = (familia ?? "").ToLowerInvariant();
            bool juncao = nome.Contains("jun") || nome.Contains("wye");
            bool te = nome.Contains("tê") || nome.Contains("tee") ||
                System.Text.RegularExpressions.Regex.IsMatch(nome, @"(^|[_\s-])te([_\s-]|$)");
            return juncao && !te;
        }

        public static SaidaVentilacaoRamal Tracar(Ponto eixoRamal, Ponto teMm, int lado, double inclinadoMm)
        {
            if (lado != 1 && lado != -1) throw new ArgumentException("O lado da saída deve ser 1 ou -1.", nameof(lado));
            if (!Medida.Positivo(inclinadoMm)) throw new ArgumentException("O trecho inclinado precisa ter comprimento.", nameof(inclinadoMm));
            double m = Math.Sqrt(eixoRamal.X*eixoRamal.X + eixoRamal.Y*eixoRamal.Y + eixoRamal.Z*eixoRamal.Z);
            if (!Medida.Positivo(m)) throw new ArgumentException("O eixo do ramal não tem direção.", nameof(eixoRamal));
            var t = new Ponto(eixoRamal.X/m, eixoRamal.Y/m, eixoRamal.Z/m);
            // Mesma condição de SaidasDaAlca: a 45° ou mais da horizontal o tubo já é uma descida.
            if (Math.Abs(t.Z) >= 1/Math.Sqrt(2) - 1e-8)
                throw new ArgumentException("O tubo está inclinado demais para receber a ventilação lateral.", nameof(eixoRamal));

            double c = Math.Sqrt(1 - t.Z*t.Z);
            var u = new Ponto(-t.Z*t.X/c, -t.Z*t.Y/c, (1 - t.Z*t.Z)/c);   // para cima, perpendicular ao ramal
            var s = new Ponto(-t.Y/c, t.X/c, 0);                            // Z × t: horizontal, à esquerda
            double g = Math.Atan(AclivePercentual/100);
            var d = new Ponto(lado*Math.Cos(g)*s.X, lado*Math.Cos(g)*s.Y, Math.Sin(g));
            // θ resolve b·d = cos 45°, com b = cosθ·u + lado·sinθ·s.
            double a = c*Math.Sin(g), b = Math.Cos(g), r = Math.Sqrt(a*a + b*b);
            double teta = Math.Asin(Math.Cos(AnguloJoelhoGraus*Math.PI/180)/r) - Math.Atan2(a, b);
            var boca = new Ponto(Math.Cos(teta)*u.X + lado*Math.Sin(teta)*s.X,
                Math.Cos(teta)*u.Y + lado*Math.Sin(teta)*s.Y, Math.Cos(teta)*u.Z);
            var joelho = new Ponto(teMm.X + boca.X*inclinadoMm, teMm.Y + boca.Y*inclinadoMm, teMm.Z + boca.Z*inclinadoMm);
            var ponta = new Ponto(joelho.X + d.X*TuboFinalMm, joelho.Y + d.Y*TuboFinalMm, joelho.Z + d.Z*TuboFinalMm);
            return new SaidaVentilacaoRamal(teMm, boca, joelho, d, ponta, teta*180/Math.PI);
        }
    }
}
