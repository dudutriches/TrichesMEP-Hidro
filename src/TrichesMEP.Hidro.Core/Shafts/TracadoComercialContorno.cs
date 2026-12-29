using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;
using static TrichesMEP.Hidro.Core.Shafts.TracadoComercial;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // A grade indica por onde contornar. A conferência contínua ainda verifica cada alternativa.
    internal static class TracadoComercialContorno
    {
        private const double Passo = Math.PI / 4, Grau = Math.PI / 180;
        private const double QuebraMm = 1.5 * AlturasDoPavimento.CelulaDaGradeMm;
        private static readonly int[] Ajustes = { 0, 1, -1, 2, -2 };
        private static readonly int[] DesviosMm = { 0, -100, 100, -200, 200 };
        private static readonly int[] SemDesvio = { 0 };
        private static readonly MesmaGeometria Comparador = new MesmaGeometria();

        internal static IEnumerable<IReadOnlyList<Ponto>> Opcoes(EixoDoDesvio original, Ponto a, Ponto b, Ponto face,
            double minima, double recuo)
        {
            var tubo = original.Prumada;
            // Uma reta final de várias pernas começa num joelho de 45° e termina no de 90°.
            if (recuo > 0 && recuo < EspacoEntreCurvas.MinimoMm(tubo.DnDoDesvioMm, 1, 2) - Epsilon) yield break;
            var normal = NormalDaChegada(original.Pontos, a, b, face);
            var alvo = Somar(b, normal, -recuo);
            double chanfro = Math.Max(240, 2.5 * tubo.DnDoDesvioMm);
            HashSet<IReadOnlyList<Ponto>> emitidas = null;

            foreach (var pontos in Variantes(original, a, b, alvo, normal, recuo))
            foreach (double referencia in Referencias(pontos, face))
            {
                var pernas = ExtrairPernas(pontos, referencia, chanfro, recuo > 0, out bool fundiuRecuo);
                if (pernas.Count < 3) continue;
                // Quando a reta final já contém o recuo, feche diretamente em b e reserve o comprimento na própria reta.
                double recuoLivre = fundiuRecuo ? 0 : recuo;
                int livres = pernas.Count - (recuoLivre > 0 ? 1 : 0);
                var trecho = (a, fundiuRecuo ? b : alvo, b, recuoLivre, tubo.DnDoDesvioMm, fundiuRecuo ? recuo : 0);
                var desvios = livres > 2 ? DesviosMm : SemDesvio;
                int principal = 0;
                for (int i = 1; i < livres - 2; i++)
                    if (pernas[i].Mm > pernas[principal].Mm) principal = i;

                // Com recuo o rumo é fixado pela última perna, em esquadro com a face.
                int ancora = recuo > 0 ? pernas.Count - 1 : 0;
                double rumo = recuo > 0 ? Azimute(normal) : referencia + pernas[0].Octante * Passo;
                foreach (int ajuste in Ajustes)
                {
                    foreach (int desvio in desvios)
                        foreach (var rota in FecharCadeia45(pernas, trecho, minima, ancora, rumo + ajuste * Grau,
                            principal, desvio))
                        {
                            // Referências e cortes da grade diferentes podem fechar o mesmo contorno.
                            emitidas ??= new HashSet<IReadOnlyList<Ponto>>(Comparador);
                            if (emitidas.Add(rota)) yield return rota;
                        }
                    if (recuo > 0) break;
                }
            }
        }

        private sealed class MesmaGeometria : IEqualityComparer<IReadOnlyList<Ponto>>
        {
            private static (double X, double Y, double Z) Chave(Ponto p) => (SemRuido(p.X), SemRuido(p.Y), SemRuido(p.Z));

            public bool Equals(IReadOnlyList<Ponto> a, IReadOnlyList<Ponto> b)
            {
                if (a.Count != b.Count) return false;
                for (int i = 0; i < a.Count; i++)
                    if (Chave(a[i]) != Chave(b[i])) return false;
                return true;
            }

            public int GetHashCode(IReadOnlyList<Ponto> pontos) =>
                (pontos.Count, Chave(pontos[1]), SemRuido(pontos[pontos.Count - 1].Z)).GetHashCode();
        }

        private static Ponto NormalDaChegada(IReadOnlyList<Ponto> pontos, Ponto a, Ponto b, Ponto face)
        {
            var normal = new Ponto(face.Y, -face.X, 0);
            double sentido = Dot(Vetor(a, b), normal);
            // Se a corda for paralela à face, use o último trecho que indique o lado de chegada.
            for (int i = pontos.Count - 2; i > 0 && Math.Abs(sentido) <= Epsilon; i--)
                sentido = Dot(Vetor(pontos[i], b), normal);
            return sentido < 0 ? new Ponto(-normal.X, -normal.Y, 0) : normal;
        }

        private static IEnumerable<List<Ponto>> Variantes(EixoDoDesvio eixo, Ponto a, Ponto b, Ponto alvo, Ponto normal, double recuo)
        {
            var pontos = eixo.Pontos;
            int ultimo = pontos.Count - 2;
            int inicio = Horizontal(a, pontos[1]) < QuebraMm ? 2 : 1;
            double margemFim = Math.Max(QuebraMm, 2 * eixo.RaioDaCurvaMm);
            int fim = Horizontal(b, pontos[ultimo]) < margemFim ? ultimo - 1 : ultimo;
            bool NaRetaFinal(int i) => recuo > 0 && Math.Abs(Cross(Vetor(pontos[i], b), normal)) <= QuebraMm;
            while (fim > 1 && NaRetaFinal(fim) && Dot(Vetor(pontos[fim], b), normal) < recuo + margemFim) fim--;
            if (fim > 1 && NaRetaFinal(fim)) fim--;
            for (int de = inicio; de >= 1; de--)
            for (int ate = fim; ate <= ultimo; ate++)
            {
                if (ate < de) continue;
                var baseEmPlanta = new List<Ponto> { a };
                for (int i = de; i <= ate; i++) baseEmPlanta.Add(pontos[i]);
                baseEmPlanta.Add(alvo);
                if (recuo > 0) baseEmPlanta.Add(b);
                yield return baseEmPlanta;
            }
        }

        private static double Azimute(Ponto v) => Math.Atan2(v.Y, v.X);

        private static IEnumerable<double> Referencias(List<Ponto> pontos, Ponto face)
        {
            double daFace = Azimute(face);
            for (int i = 1; i < pontos.Count; i++)
            {
                if (Horizontal(pontos[i - 1], pontos[i]) < QuebraMm) continue;
                double daGrade = Azimute(Vetor(pontos[i - 1], pontos[i]));
                if (Math.Abs(Math.IEEERemainder(daGrade - daFace, Passo)) > 1e-8) yield return daGrade;
                break;
            }
            yield return daFace;
        }

        private static List<(int Octante, double Mm)> ExtrairPernas(List<Ponto> pontos, double referencia, double chanfro,
            bool comRecuo, out bool fundiuRecuo)
        {
            fundiuRecuo = false;
            var pernas = new List<(int Octante, double Mm)>();
            for (int i = 1; i < pontos.Count; i++)
            {
                double mm = Horizontal(pontos[i - 1], pontos[i]);
                if (mm <= Epsilon) continue;
                double angulo = Azimute(Vetor(pontos[i - 1], pontos[i]));
                int octante = (int)Math.Round((angulo - referencia) / Passo);
                if (pernas.Count == 0)
                {
                    pernas.Add((octante, mm));
                    continue;
                }
                var anterior = pernas.Last();
                // Guarde os octantes sem a descontinuidade de 360° para acumular os giros com sinal.
                int delta = ((octante - anterior.Octante) % 8 + 12) % 8 - 4;
                if (Math.Abs(delta) > 2)
                {
                    pernas.Clear();
                    break;
                }
                if (delta == 0)
                {
                    if (comRecuo && i == pontos.Count - 1) fundiuRecuo = true;
                    pernas[pernas.Count - 1] = (anterior.Octante, anterior.Mm + mm);
                    continue;
                }
                if (Math.Abs(delta) == 2)
                {
                    pernas[pernas.Count - 1] = (anterior.Octante, Math.Max(0, anterior.Mm - chanfro / 2));
                    pernas.Add((anterior.Octante + Math.Sign(delta), chanfro));
                    mm = Math.Max(0, mm - chanfro / 2);
                }
                pernas.Add((anterior.Octante + delta, mm));
            }
            return pernas;
        }

        private static IEnumerable<IReadOnlyList<Ponto>> FecharCadeia45(List<(int Octante, double Mm)> pernas,
            (Ponto Inicio, Ponto Alvo, Ponto Fim, double Recuo, double DnMm, double RetaFinalMm) trecho, double minima,
            int ancora, double rumo, int principal, int desvio)
        {
            var (a, alvo, b, recuo, dn, retaFinalMm) = trecho;
            var pontos = Montar(minima, out double percurso);
            if (pontos == null) yield break;
            yield return pontos;
            if (pontos.Last().Z <= b.Z + Epsilon) yield break;

            // Ao conservar a cota, a nova queda muda também o giro em planta e o comprimento.
            for (int i = 0; i < 3; i++)
            {
                double queda = (a.Z - b.Z) / percurso;
                if (queda <= minima || queda > Math.Tan(Grau)) yield break;
                pontos = Montar(queda, out percurso);
                if (pontos == null) yield break;
            }
            yield return pontos;

            List<Ponto> Montar(double queda, out double total)
            {
                total = 0;
                double giro = GiroEmPlanta(queda);
                if (!Finito(giro) || giro >= Math.PI / 2) return null;
                Ponto Rumo(int i) => Direcao(rumo + (pernas[i].Octante - pernas[ancora].Octante) * giro);
                double Minimo(int i) => EspacoEntreCurvas.MinimoMm(dn, i, pernas.Count);
                Ponto Cotado(Ponto ponto, double mm) => new Ponto(ponto.X, ponto.Y, a.Z - mm * queda);

                var vertices = new List<Ponto>(pernas.Count + 1) { a };
                int penultima = pernas.Count - (recuo > 0 ? 3 : 2);
                var atual = a;
                for (int i = 0; i < penultima; i++)
                {
                    double mm = Math.Max(Minimo(i), pernas[i].Mm + (i == principal ? desvio : 0));
                    atual = Somar(atual, Rumo(i), mm);
                    total += mm;
                    vertices.Add(Cotado(atual, total));
                }

                // As últimas duas pernas livres diferem por um giro. Feche a cadeia sem arredondar os vértices.
                var u = Rumo(penultima);
                var v = Rumo(penultima + 1);
                var restante = Vetor(atual, alvo);
                double det = Cross(u, v);
                double primeiro = Cross(restante, v) / det;
                double segundo = Cross(u, restante) / det;
                if (primeiro < Minimo(penultima) - Epsilon ||
                    segundo < Math.Max(Minimo(penultima + 1), retaFinalMm) - Epsilon) return null;
                vertices.Add(Cotado(Somar(atual, u, primeiro), total + primeiro));
                total += primeiro + segundo;
                vertices.Add(Cotado(alvo, total));
                total += recuo;
                if (recuo > 0) vertices.Add(Cotado(b, total));
                return vertices;
            }
        }
    }
}
