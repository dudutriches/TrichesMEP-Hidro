using System;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.FerramentasMep.Vetor;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    /// <summary>Encontro nos eixos, antes dos descontos de encaixe da família. Coordenadas em milímetros.</summary>
    public sealed class PlanoDeEncontro
    {
        internal PlanoDeEncontro(Ponto encontro, Ponto ramal0, Ponto ramal1, int indicePrincipal, int indiceRamal, Ponto principalMantido)
        {
            Encontro = encontro;
            Ramal0 = ramal0;
            Ramal1 = ramal1;
            IndiceMantidoPrincipal = indicePrincipal;
            IndiceMantidoRamal = indiceRamal;
            PontaMantidaPrincipal = principalMantido;
        }

        public Ponto Encontro { get; }
        public Ponto Ramal0 { get; }
        public Ponto Ramal1 { get; }
        public int IndiceMantidoPrincipal { get; }
        public int IndiceMantidoRamal { get; }
        public Ponto PontaMantidaPrincipal { get; }
        public Ponto PontaMantidaRamal => IndiceMantidoRamal == 0 ? Ramal0 : Ramal1;
    }

    public static class EncontroDeRamais
    {
        private const double EpsilonDirecao = 1e-8;
        private const double EpsilonOrtogonal = 1e-4;

        public static double AnguloAgudo(Ponto principal0, Ponto principal1, Ponto ramal0, Ponto ramal1)
        {
            Ponto a = Direcao(principal0, principal1), b = Direcao(ramal0, ramal1);
            if (!Vertical(a) && !Vertical(b)) { a = Unitario(Planta(a)); b = Unitario(Planta(b)); }
            return Math.Atan2(Norma(Vetorial(a, b)), Math.Abs(Produto(a, b))) * 180 / Math.PI;
        }

        public static PlanoDeEncontro Calcular(Ponto principal0, Ponto principal1, Ponto ramal0, Ponto ramal1,
            Ponto cliquePrincipal, Ponto cliqueRamal, bool comDeclividade, double? anguloAlvoGraus = null,
            double toleranciaAngularGraus = 0, bool exigirLadoPrincipal = false, bool somenteAlinhar = false)
        {
            Ponto u = Direcao(principal0, principal1), v = Direcao(ramal0, ramal1);
            if (!Medida.Finito(cliquePrincipal) || !Medida.Finito(cliqueRamal))
                throw new InvalidOperationException("O Revit não informou o ponto escolhido no tubo.");
            if (!Medida.Finito(toleranciaAngularGraus) || toleranciaAngularGraus < 0 ||
                (anguloAlvoGraus.HasValue && (!Medida.Finito(anguloAlvoGraus) || anguloAlvoGraus <= 0 || anguloAlvoGraus > 90)))
                throw new ArgumentOutOfRangeException(nameof(anguloAlvoGraus));

            bool haVertical = Vertical(u) || Vertical(v);
            if (!haVertical && Norma(Vetorial(Unitario(Planta(u)), Unitario(Planta(v)))) < EpsilonDirecao)
                throw new InvalidOperationException("Os tubos são paralelos em planta. Escolha eixos que se cruzem.");
            var antes = Parametros(principal0, u, ramal0, v);
            // Nas partes cruzadas, o clique indica o lado. Fora do segmento, conservar o extremo distante
            // do encontro prolonga o tubo sem inverter a direção original, inclusive quando o clique foi perto da ponta.
            int ladoRamal = somenteAlinhar
                ? ExtremoDistante(antes.NoRamal, Norma(Subtrair(ramal1, ramal0)))
                : LadoMantido(ramal0, ramal1, v, antes.NoRamal, cliqueRamal, true);

            Ponto avanco = Subtrair(ramal1, ramal0);
            double comprimentoXY = Norma(Planta(avanco));
            if (comDeclividade)
            {
                if (haVertical)
                    throw new InvalidOperationException("A transferência de declividade exige dois tubos com projeção horizontal.");
                // A cota cresce do encontro rumo à ponta mantida, qualquer que seja a ordem dos extremos no Revit.
                double desnivel = comprimentoXY * Math.Abs(u.Z) / Norma(Planta(u));
                if (ladoRamal == 1) ramal1 = new Ponto(ramal1.X, ramal1.Y, ramal0.Z + desnivel);
                else ramal0 = new Ponto(ramal0.X, ramal0.Y, ramal1.Z + desnivel);
            }
            if (!haVertical && anguloAlvoGraus.HasValue &&
                Math.Abs(AnguloAgudo(principal0, principal1, ramal0, ramal1) - anguloAlvoGraus.Value) > toleranciaAngularGraus + 1e-9)
                (ramal0, ramal1) = EndireitarRamal(principal0, u, ramal0, ramal1, v, antes, cliquePrincipal, cliqueRamal,
                    ladoRamal, comprimentoXY, anguloAlvoGraus.Value);

            v = Direcao(ramal0, ramal1);
            var depois = Parametros(principal0, u, ramal0, v);
            Ponto encontro = Somar(principal0, Escalar(u, depois.NoPrincipal));
            Ponto translacao = Subtrair(encontro, Somar(ramal0, Escalar(v, depois.NoRamal)));
            if (!Medida.Finito(encontro) || !Medida.Finito(translacao))
                throw new InvalidOperationException("Não foi possível determinar um encontro entre os eixos dos tubos.");
            int ladoPrincipal = LadoMantido(principal0, principal1, u, depois.NoPrincipal, cliquePrincipal, exigirLadoPrincipal);
            return new PlanoDeEncontro(encontro, Somar(ramal0, translacao), Somar(ramal1, translacao),
                ladoPrincipal, ladoRamal, ladoPrincipal == 0 ? principal0 : principal1);
        }

        private static (Ponto Ramal0, Ponto Ramal1) EndireitarRamal(Ponto principal0, Ponto u, Ponto ramal0, Ponto ramal1,
            Ponto v, (double NoPrincipal, double NoRamal) antes, Ponto cliquePrincipal, Ponto cliqueRamal,
            int ladoRamal, double comprimentoXY, double anguloAlvoGraus)
        {
            Ponto eixo = Unitario(Planta(u)), lateral = new Ponto(-eixo.Y, eixo.X, 0);
            Ponto direcaoRamal = Unitario(Planta(v));
            double projecao = Produto(direcaoRamal, eixo);
            double sentidoLongitudinal = Math.Abs(projecao) > EpsilonOrtogonal
                ? (projecao < 0 ? -1 : 1)
                : (ladoRamal == 1 ? 1 : -1) * SentidoMontante(principal0, u, eixo, antes.NoPrincipal, cliquePrincipal);
            double angulo = anguloAlvoGraus * Math.PI / 180;
            Ponto giro = Somar(Escalar(eixo, sentidoLongitudinal * Math.Cos(angulo)),
                Escalar(lateral, Math.Sign(Produto(direcaoRamal, lateral)) * Math.Sin(angulo)));
            // Como no plugin de referência, gira em torno da ponta já ligada, que chega como clique nela mesma,
            // ou, com as duas livres, da mais perto do principal.
            bool cliqueNaPonta = Norma(Planta(Subtrair(cliqueRamal, ladoRamal == 0 ? ramal0 : ramal1))) <= TracadoRamal.ToleranciaDeLigacaoMm;
            int pivo = cliqueNaPonta ? ladoRamal : 1 - ExtremoDistante(antes.NoRamal, Norma(Subtrair(ramal1, ramal0)));
            return pivo == 1
                ? (new Ponto(ramal1.X - giro.X * comprimentoXY, ramal1.Y - giro.Y * comprimentoXY, ramal0.Z), ramal1)
                : (ramal0, new Ponto(ramal0.X + giro.X * comprimentoXY, ramal0.Y + giro.Y * comprimentoXY, ramal1.Z));
        }

        private static double SentidoMontante(Ponto principal0, Ponto u, Ponto eixo, double encontroPrincipal, Ponto cliquePrincipal)
        {
            if (Math.Abs(u.Z) > EpsilonDirecao) return u.Z < 0 ? -1 : 1;
            Ponto cruzamento = Somar(principal0, Escalar(u, encontroPrincipal));
            double clique = Produto(Planta(Subtrair(cliquePrincipal, cruzamento)), eixo);
            return Math.Abs(clique) > Medida.Epsilon ? (clique < 0 ? -1 : 1) : 1;
        }

        // Par de pontos mais próximos nas retas ilimitadas. A diferença entre os dois pontos é o
        // deslocamento perpendicular comum; em tubo inclinado ela tem componentes horizontais.
        private static (double NoPrincipal, double NoRamal) Parametros(Ponto p, Ponto u, Ponto r, Ponto v)
        {
            Ponto normal = Vetorial(u, v), delta = Subtrair(r, p);
            double quadrado = Produto(normal, normal);
            // Duas prumadas pouco fora do prumo não são paralelas, mas só se encontrariam a quilômetros.
            if (quadrado < EpsilonDirecao * EpsilonDirecao || (Vertical(u) && Vertical(v)))
                throw new InvalidOperationException("Os tubos são paralelos e não definem um encontro.");
            return (Produto(Vetorial(delta, v), normal) / quadrado, Produto(Vetorial(delta, u), normal) / quadrado);
        }

        private static int LadoMantido(Ponto p0, Ponto p1, Ponto sentido, double encontro, Ponto clique, bool exigir)
        {
            double comprimento = Norma(Subtrair(p1, p0));
            if (encontro <= Medida.Epsilon) return 1;
            if (encontro >= comprimento - Medida.Epsilon) return 0;
            double lado = Produto(Subtrair(clique, p0), sentido) - encontro;
            if (Math.Abs(lado) > Medida.Epsilon) return lado > 0 ? 1 : 0;
            if (exigir) throw new InvalidOperationException("Clique na parte do tubo a manter, afastado do encontro dos eixos.");
            return ExtremoDistante(encontro, comprimento);
        }

        private static int ExtremoDistante(double encontro, double comprimento) => encontro < comprimento / 2 ? 1 : 0;
        private static Ponto Planta(Ponto p) => new Ponto(p.X, p.Y, 0);

        private static Ponto Direcao(Ponto a, Ponto b)
        {
            Ponto v = Subtrair(b, a);
            if (!Medida.Finito(v) || Norma(v) <= Medida.Epsilon)
                throw new InvalidOperationException("O eixo de um dos tubos é inválido ou tem comprimento nulo.");
            return Unitario(v);
        }
    }
}
