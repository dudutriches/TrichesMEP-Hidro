using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public static class TracadoComercial
    {
        private const double Grau = Math.PI / 180;
        private const double Passo = Math.PI / 4;
        private static readonly int[] Ajustes = { 0, 1, -1, 2, -2, 3, -3, 5, -5 };

        // Só os vértices do trecho inclinado. O chamador confere as bolsas, o forro e os obstáculos.
        public static IEnumerable<IReadOnlyList<Ponto>> Opcoes(EixoDoDesvio original, Ponto inicio, Ponto fim,
            Ponto direcaoDaFace, double cotaInicialMm, double afastamentoNaChegadaMm)
        {
            foreach (var contorno in Etapas(original))
                foreach (var p in Opcoes(original, inicio, fim, direcaoDaFace, cotaInicialMm, afastamentoNaChegadaMm, contorno))
                    yield return p;
        }

        internal static IEnumerable<bool> Etapas(EixoDoDesvio original, bool? somenteContorno = null)
        {
            if (original?.Pontos == null || original.Pontos.Count < 2) yield break;
            if (somenteContorno != true) yield return false;
            if (somenteContorno != false && original.Pontos.Count >= 4) yield return true;
        }

        internal static IEnumerable<IReadOnlyList<Ponto>> Opcoes(EixoDoDesvio original, Ponto inicio, Ponto fim,
            Ponto direcaoDaFace, double cotaInicialMm, double afastamentoNaChegadaMm, bool contorno)
        {
            var face = Unitario(direcaoDaFace);
            var trecho = Vetor(inicio, fim);
            var direto = Unitario(trecho);
            if (!face.HasValue || !direto.HasValue || !Finito(cotaInicialMm) ||
                !Finito(afastamentoNaChegadaMm) || afastamentoNaChegadaMm < 0)
                yield break;
            var a = new Ponto(inicio.X, inicio.Y, cotaInicialMm);
            var b = new Ponto(fim.X, fim.Y, original.Pontos[original.Pontos.Count - 1].Z);
            double minima = original.Prumada.DeclividadePercentual / 100;
            if (contorno)
            {
                foreach (var p in TracadoComercialContorno.Opcoes(original, a, b, face.Value, minima, afastamentoNaChegadaMm))
                    yield return p;
                yield break;
            }
            if (afastamentoNaChegadaMm > 0)
            {
                // Cada tubo chega em esquadro, com a última curva a uma distância própria da descida.
                var normal = new Ponto(face.Value.Y, -face.Value.X, 0);
                if (Dot(trecho, normal) < 0) normal = new Ponto(-normal.X, -normal.Y, 0);
                foreach (var opcao in Cotar(a, b, normal, minima, afastamentoNaChegadaMm)) yield return opcao;
                yield break;
            }

            double baseDaFace = Math.Atan2(face.Value.Y, face.Value.X);
            double rumo = Math.Atan2(trecho.Y, trecho.X);
            double primeiro = baseDaFace + Math.Floor((rumo - baseDaFace) / Passo) * Passo;
            double segundo = primeiro + Passo;
            if (original.Pontos.Count == 2 || Math.Min(rumo - primeiro, segundo - rumo) <= 7.5 * Grau)
                foreach (var opcao in Cotar(a, b, direto.Value, minima, 0)) yield return opcao;

            // Os dois rumos da malha que cercam a corda. Começa pelo mais próximo da saída original.
            if (original.Pontos.Count > 1)
            {
                var saida = Vetor(original.Pontos[0], original.Pontos[1]);
                if (Dot(saida, Direcao(segundo)) > Dot(saida, Direcao(primeiro)))
                    (primeiro, segundo) = (segundo, primeiro);
            }
            var rumos = new[] { primeiro, segundo };
            foreach (int ajuste in Ajustes)
            foreach (double angulo in rumos)
            {
                var u = Direcao(angulo + ajuste * Grau);
                if (Math.Abs(Cross(trecho, u)) <= Epsilon) continue;
                foreach (var opcao in Cotar(a, b, u, minima, 0)) yield return opcao;
            }
        }

        internal static Ponto Direcao(double angulo) => new Ponto(Math.Cos(angulo), Math.Sin(angulo), 0);

        // Com queda uniforme i, o cosseno em 3D é (cos em planta + i²) / (1 + i²).
        internal static double GiroEmPlanta(double i) => Math.Acos(Math.Cos(Passo) * (1 + i * i) - i * i);

        private static IEnumerable<IReadOnlyList<Ponto>> Cotar(Ponto a, Ponto b, Ponto rumo, double minima, double recuo)
        {
            var trecho = Vetor(a, b);
            double frente = Dot(trecho, rumo), lateral = Math.Abs(Cross(trecho, rumo));
            if (frente <= recuo + Epsilon || (lateral <= Epsilon && recuo > 0)) yield break;

            double queda = minima;
            for (int tentativa = 0; tentativa < 2; tentativa++)
            {
                double giro = GiroEmPlanta(queda);
                double reta = frente - recuo - lateral / Math.Tan(giro);
                if (!Finito(reta) || reta <= Epsilon || giro >= Math.PI / 2) yield break;
                var curva = Somar(a, rumo, reta);
                var entrada = Somar(b, rumo, -recuo);
                double percurso = reta + Horizontal(curva, entrada) + recuo;
                var fim = new Ponto(b.X, b.Y, a.Z - percurso * queda);
                var primeira = new Ponto(curva.X, curva.Y, a.Z - reta * queda);
                if (lateral <= Epsilon) yield return new[] { a, fim };
                else if (recuo == 0) yield return new[] { a, primeira, fim };
                else yield return new[] { a, primeira, new Ponto(entrada.X, entrada.Y, fim.Z + recuo * queda), fim };

                // Se a rota encurtou, tenta também conservar a cota de chegada sem afastar o joelho da vertical.
                if (tentativa == 1 || fim.Z <= b.Z + Epsilon) yield break;
                for (int i = 0; i < 3; i++)
                    queda = (a.Z - b.Z) / (frente + lateral * Math.Tan(GiroEmPlanta(queda) / 2));
                if (queda <= minima || queda > Math.Tan(Grau)) yield break;
            }
        }
    }
}
