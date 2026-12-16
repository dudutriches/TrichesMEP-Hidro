using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public enum FormaRota { SegueEVira, ViraESegue, Reto }

    /// <summary>Um caminho da ponta do tubo de ventilação até o pé da subida que entra na prumada.</summary>
    public sealed class RotaAtePrumada
    {
        public FormaRota Forma { get; }
        /// <summary>Horizontal unitário, do eixo da prumada ao pé da subida.</summary>
        public Ponto Lado { get; }
        /// <summary>[0] é a ponta, depois vêm os cantos e por último o pé. O Z já tem o aclive.</summary>
        public IReadOnlyList<Ponto> VerticesMm { get; }
        public Ponto PeMm => VerticesMm[VerticesMm.Count - 1];
        /// <summary>O 1º trecho é o tubo clicado, esticado na própria direção.</summary>
        public bool EsticaOTubo { get; }
        /// <summary>O 1º trecho é tubo novo a 1%, ligado ao clicado por luva.</summary>
        public bool ComLuva { get; }

        internal RotaAtePrumada(FormaRota forma, Ponto lado, IReadOnlyList<Ponto> verticesMm, bool esticaOTubo, bool comLuva)
        {
            Forma = forma; Lado = lado; VerticesMm = verticesMm; EsticaOTubo = esticaOTubo; ComLuva = comLuva;
        }
    }

    /// <summary>Traçado em L, em planta, da ponta livre de um tubo de ventilação até o pé da subida junto à prumada.
    /// Todo trecho novo sobe 1% em direção à prumada.</summary>
    public static class TracadoAtePrumada
    {
        public const double AclivePercentual = 1;
        private const double Aclive = AclivePercentual/100, FolgaMm = 1e-6;
        // Ruído de ponto flutuante na direção do tubo não recusa uma ponta nivelada nem põe luva num tubo a 1%.
        private const double FolgaDeInclinacao = 1e-6;

        // shortcut: 3 DN entre vértices; medir nas peças se o ensaio recusar um L que cabe.
        public static double MinimoEntreJoelhosMm(double dnVentMm) => 3 * dnVentMm;

        /// <summary>Rotas até o pé que fica a <paramref name="recuoMm"/> do eixo da prumada. <paramref name="direcaoTubo"/>
        /// vai da ponta presa para a ponta livre; de <paramref name="eixoMm"/> só valem X e Y.</summary>
        public static IReadOnlyList<RotaAtePrumada> Rotas(Ponto pontaMm, Ponto direcaoTubo, Ponto eixoMm,
            double recuoMm, double dnPrumadaMm, double dnVentMm)
        {
            Eixos(direcaoTubo, out Ponto u, out Ponto v, out double inclinacao);
            double a = Planta(pontaMm, eixoMm, u), b = Planta(pontaMm, eixoMm, v);
            var rotas = new List<RotaAtePrumada>();
            void Tentar(FormaRota forma, Ponto pe) =>
                Juntar(rotas, Montar(forma, pontaMm, u, v, inclinacao, pe, eixoMm, dnPrumadaMm, dnVentMm));

            if (Math.Abs(b) <= recuoMm && a > 0)
                Tentar(FormaRota.Reto, Mais(pontaMm, u, a - Math.Sqrt(recuoMm*recuoMm - b*b)));
            else
            {
                Tentar(FormaRota.SegueEVira, Mais(eixoMm, v, -Math.Sign(b)*recuoMm));
                Tentar(FormaRota.ViraESegue, Mais(eixoMm, u, -Math.Sign(a)*recuoMm));
            }
            return rotas;
        }

        /// <summary>Rotas até um pé dado, como o da espera. O Z de <paramref name="peMm"/> é ignorado.</summary>
        public static IReadOnlyList<RotaAtePrumada> RotasAteOPe(Ponto pontaMm, Ponto direcaoTubo, Ponto eixoMm,
            Ponto peMm, double dnPrumadaMm, double dnVentMm)
        {
            Eixos(direcaoTubo, out Ponto u, out Ponto v, out double inclinacao);
            var rotas = new List<RotaAtePrumada>();
            void Tentar(FormaRota forma) =>
                Juntar(rotas, Montar(forma, pontaMm, u, v, inclinacao, peMm, eixoMm, dnPrumadaMm, dnVentMm));

            if (Math.Abs(Planta(pontaMm, peMm, v)) <= 0.5 && Planta(pontaMm, peMm, u) > 0)
                Tentar(FormaRota.Reto);
            else
            {
                Tentar(FormaRota.SegueEVira);
                Tentar(FormaRota.ViraESegue);
            }
            return rotas;
        }

        private static void Eixos(Ponto direcaoTubo, out Ponto u, out Ponto v, out double inclinacao)
        {
            double h = Math.Sqrt(direcaoTubo.X*direcaoTubo.X + direcaoTubo.Y*direcaoTubo.Y);
            double m = Math.Sqrt(h*h + direcaoTubo.Z*direcaoTubo.Z);
            if (m == 0 || h/m < 1e-6)
                throw new ArgumentException("O tubo de ventilação está na vertical: clique no trecho horizontal.");
            if (direcaoTubo.Z/m < -FolgaDeInclinacao)
                throw new ArgumentException("A ponta livre está abaixo da outra ponta: a ventilação desceria até a prumada.");
            u = new Ponto(direcaoTubo.X/h, direcaoTubo.Y/h, 0);
            v = new Ponto(-u.Y, u.X, 0);   // Z × u: à esquerda
            inclinacao = direcaoTubo.Z/h;
        }

        /// <summary>A rota com o pé em <paramref name="pe"/>, ou null quando ela é descartada.</summary>
        private static RotaAtePrumada Montar(FormaRota forma, Ponto ponta, Ponto u, Ponto v, double inclinacao,
            Ponto pe, Ponto eixo, double dnPrumadaMm, double dnVentMm)
        {
            bool comecaNoTubo = forma != FormaRota.ViraESegue;
            double frente = Planta(ponta, pe, u);
            // Para trás, o 1º trecho voltaria por dentro do tubo clicado.
            if (comecaNoTubo && frente <= 0) return null;

            var vertices = new List<Ponto> { ponta };
            if (forma == FormaRota.SegueEVira) vertices.Add(Mais(ponta, u, frente));
            if (forma == FormaRota.ViraESegue) vertices.Add(Mais(ponta, v, Planta(ponta, pe, v)));
            vertices.Add(pe);

            bool estica = comecaNoTubo && inclinacao >= Aclive - FolgaDeInclinacao;
            double minimo = MinimoEntreJoelhosMm(dnVentMm) - FolgaMm, livre = (dnPrumadaMm + dnVentMm)/2 - FolgaMm;
            double z = ponta.Z;
            for (int i = 1; i < vertices.Count; i++)
            {
                Ponto de = vertices[i - 1], ate = vertices[i];
                double comprimento = Math.Sqrt(Math.Pow(ate.X - de.X, 2) + Math.Pow(ate.Y - de.Y, 2));
                bool esticado = i == 1 && estica;
                if (esticado ? comprimento <= 0 : comprimento < minimo) return null;
                if (DistanciaEmPlanta(eixo, de, ate) < livre) return null;
                z += (esticado ? inclinacao : Aclive)*comprimento;
                vertices[i] = new Ponto(ate.X, ate.Y, z);
            }

            double dx = pe.X - eixo.X, dy = pe.Y - eixo.Y, d = Math.Sqrt(dx*dx + dy*dy);
            return new RotaAtePrumada(forma, new Ponto(dx/d, dy/d, 0), vertices, estica, comecaNoTubo && !estica);
        }

        private static void Juntar(List<RotaAtePrumada> rotas, RotaAtePrumada rota) { if (rota != null) rotas.Add(rota); }

        /// <summary>(ate − de)·direcao, só com X e Y.</summary>
        private static double Planta(Ponto de, Ponto ate, Ponto direcao) =>
            (ate.X - de.X)*direcao.X + (ate.Y - de.Y)*direcao.Y;

        private static Ponto Mais(Ponto p, Ponto direcao, double t) => new Ponto(p.X + direcao.X*t, p.Y + direcao.Y*t, p.Z);

        private static double DistanciaEmPlanta(Ponto p, Ponto de, Ponto ate)
        {
            double sx = ate.X - de.X, sy = ate.Y - de.Y, s2 = sx*sx + sy*sy;
            double t = s2 > 0 ? Math.Max(0, Math.Min(1, ((p.X - de.X)*sx + (p.Y - de.Y)*sy)/s2)) : 0;
            double dx = p.X - (de.X + sx*t), dy = p.Y - (de.Y + sy*t);
            return Math.Sqrt(dx*dx + dy*dy);
        }
    }
}
