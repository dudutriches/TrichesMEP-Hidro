using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    /// <summary>Banheiro com cozinha e lavanderia por perto, em medidas sorteadas. O choque é conferido por conta própria do teste.</summary>
    public sealed class RedesVizinhasSanitariasTests
    {
        private const double ParaBaixo = double.NaN;
        private const int Pia = (int)TipoPecaSanitaria.PiaCozinha, Tanque = (int)TipoPecaSanitaria.Tanque, Maquina = (int)TipoPecaSanitaria.MaquinaLavarRoupa;

        private static Ponto Direcao(double graus, double z = 0)
        {
            if (double.IsNaN(graus)) return new Ponto(0, 0, -1);
            double a = graus * Math.PI / 180, n = Math.Sqrt(1 + z * z);
            return new Ponto(Math.Cos(a) / n, Math.Sin(a) / n, z / n);
        }

        // banheiro: saída da caixa (graus), bacia (x, y, z), boca do esgoto (x, y, z, graus). A caixa fica na origem.
        // doBanheiro: quantas opções vêm do estudo do banheiro. As demais são a rede montada junto com os vizinhos.
        // vizinhos: aparelho, saída (x, y, z, graus) e a boca da rede dele (x, y, z, graus, DN).
        public static IEnumerable<object[]> Casos() => new[]
        {
            new object[] { 32, 32, 237.706, new[] { 90, 635.3, -37, 331.6, -121.8, 1256.7, -285.9, 180 },
                new[] { new[] { Pia, -1134.8, 2277.3, 350.1, -45, -121.8, 951.1, -192.1, 135, 75 } } },
            new object[] { 26, 26, 255.383, new[] { -45, 204.5, 465.5, 380.9, -653.8, 1105.8, -227.6, -90 },
                new[] { new[] { Pia, 830.4, -612.1, -37.7, -90, -953.4, 1105.8, -309.7, -45, 50 } } },
            new object[] { 14, 14, 152.721, new[] { -90, -650, -741.7, 308.3, 1377.1, 272.1, -86.4, -90 },
                new[] { new[] { Pia, 1154.2, -940.2, 40.3, 180, 1687.8, 272.1, -115.9, -135, 50 } } },
            // A pia só deixa três das opções do banheiro.
            new object[] { 3, 5, 51.519, new[] { 90, 719.3, -889.9, 393.6, 1498.8, 1268.3, -189.4, -90 },
                new[] { new[] { Pia, 1208.9, -1230.1, 202.5, ParaBaixo, 1172.8, 1268.3, -169.6, -90, 50 } } },
            // Nenhuma opção do banheiro convive com a pia: vale a rede montada junto com ela.
            new object[] { 0, 1, 13.257, new[] { 180, -642.6, 74.2, 395.9, 1190, 441.2, -76.1, -45 },
                new[] { new[] { Pia, 3254.1, -687.3, 196.2, ParaBaixo, 1016.3, 267.4, -24, 0, 50 } } },
            // Nem a rede montada junto resolve: recusa com o motivo.
            new object[] { 0, 0, 0.0, new[] { 45, 448.4, -741.5, 357.8, 1174.1, 1259.8, -50.6, -90 },
                new[] { new[] { Pia, 1391.2, -488.3, 417.9, ParaBaixo, 1523.4, 1259.8, -112.9, -135, 75 } } },
            new object[] { 17, 17, 288.298, new[] { 45, 633.2, 4.5, 305.4, 321.7, -496.1, -181.5, 0 },
                new[] { new[] { Pia, 2033.5, 2180.9, 59.6, -45, 321.7, -335.8, -256.4, 45, 50 },
                    new[] { Tanque, 3011.1, 1211.9, 140, 45, 321.7, -88.9, -90.6, 45, 50 } } },
            new object[] { 9, 10, 127.777, new[] { 90, 483.9, -533.9, 285.8, -1306.6, 1282.1, -178, 135 },
                new[] { new[] { Pia, -2378.8, 2885.9, 440.6, 0, -1452.3, 1136.4, -210.3, 90, 50 },
                    new[] { Maquina, -3705.9, 1725.3, 26.3, ParaBaixo, -1700.7, 888, -171.7, 135, 75 } } }
        };

        [Theory, MemberData(nameof(Casos))]
        public void RedesVizinhasMantemAsOpcoesDoBanheiroSemTuboAtravessado(int doBanheiro, int opcoes, double metros, double[] banheiro, double[][] vizinhos)
        {
            var pecas = new List<PecaSanitaria>
            {
                new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, new Ponto(0, 0, 0), 50) { DirecaoSaida = Direcao(banheiro[0]) },
                new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(banheiro[1], banheiro[2], banheiro[3]), 100) { DirecaoSaida = Direcao(ParaBaixo) }
            };
            var destinos = new List<DestinoSanitario>
                { new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, new Ponto(banheiro[4], banheiro[5], banheiro[6]), Direcao(banheiro[7], .01), 100) };
            var isoladas = PlanejadorSanitario.Gerar(pecas.ToArray(), destinos.ToArray());
            foreach (var v in vizinhos)
            {
                pecas.Add(new PecaSanitaria(20 + pecas.Count, (TipoPecaSanitaria)(int)v[0], new Ponto(v[1], v[2], v[3]), 50) { DirecaoSaida = Direcao(v[4]) });
                destinos.Add(new DestinoSanitario(10 + destinos.Count, 0, v[0] == Pia ? TipoTrechoSanitario.Gordura : TipoTrechoSanitario.Servico,
                    new Ponto(v[5], v[6], v[7]), Direcao(v[8], .02), v[9]));
            }
            if (opcoes == 0)
            {
                Assert.Contains("interferem entre si", Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(pecas, destinos)).Message);
                return;
            }

            var conjuntas = PlanejadorSanitario.Gerar(pecas, destinos);

            Assert.Equal(opcoes, conjuntas.Count);
            Assert.Equal(metros, conjuntas.Sum(o => o.Trechos.Sum(t => Distancia(t.InicioMm, t.InicioMm, t.FimMm, t.FimMm))) / 1000, 2);
            Assert.All(conjuntas, o => Assert.Empty(Atravessados(o.Trechos)));
            // A cozinha e a lavanderia não têm bacia: a coluna de ar delas é DN 40.
            Assert.All(conjuntas.SelectMany(o => o.Trechos).Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao && t.PecaId > 20), t => Assert.Equal(40, t.DnMm));
            // As opções do banheiro continuam as mesmas, com a mesma falta de espaço para as bolsas.
            var originais = new HashSet<string>(isoladas.Select(DoBanheiro));
            Assert.All(conjuntas.Take(doBanheiro), o => Assert.Contains(DoBanheiro(o), originais));
            // Se os vizinhos tiraram alguma, a lista diz quantas, mesmo quando não sobra nenhuma.
            int nomes = isoladas.Select(i => i.Nome).Distinct().Count(), ficaram = conjuntas.Take(doBanheiro).Select(c => c.Nome).Distinct().Count();
            Assert.Equal(ficaram < nomes, conjuntas[0].Pendencias.Any(p =>
                p.StartsWith($"{nomes - ficaram} de {nomes} opções do banheiro ficaram fora da lista")));
        }

        [Fact]
        public void CozinhaNaoTiraOLavatorioDaCaixa()
        {
            var entradas = new[] { (-75.0, -75.0, 180.0), (-53, -128.1, 225), (0, -150, 270), (53.1, -128.1, 315), (75, -75, 0) };
            var banheiro = new[]
            {
                new PecaSanitaria(1, TipoPecaSanitaria.Bacia, new Ponto(1291.1, 59.7, 0), 100) { DirecaoSaida = Direcao(ParaBaixo) },
                new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, new Ponto(0, 0, -100), 50)
                {
                    DirecaoSaida = Direcao(90), DiametroCorpoMm = 150, FechoHidricoMm = 50, GiroDeCaixaBloqueado = true,
                    Entradas = entradas.Select(e => new EntradaCaixaSanitaria(new Ponto(e.Item1, e.Item2, -70), 40) { Direcao = Direcao(e.Item3) }).ToArray()
                },
                new PecaSanitaria(3, TipoPecaSanitaria.Lavatorio, new Ponto(-909.2, -43.8, 520), 40) { DirecaoSaida = Direcao(ParaBaixo) }
            };
            var esgoto = new DestinoSanitario(4, 0, TipoTrechoSanitario.Esgoto, new Ponto(118.9, 845.5, -347.7), Direcao(-45, .01), 100);
            var pia = new PecaSanitaria(21, TipoPecaSanitaria.PiaCozinha, new Ponto(10000, 10000, 600), 50) { DirecaoSaida = Direcao(-90) };
            var gordura = new DestinoSanitario(6, 0, TipoTrechoSanitario.Gordura, new Ponto(10000, 9000, 580), Direcao(90, .02), 50);

            var isoladas = PlanejadorSanitario.Gerar(banheiro, new[] { esgoto });
            var conjuntas = PlanejadorSanitario.Gerar(banheiro.Append(pia).ToArray(), new[] { esgoto, gordura });

            Assert.Contains(isoladas[0].Trechos, t => t.PecaId == 3);
            Assert.Equal(isoladas.Select(DoBanheiro), conjuntas.Select(DoBanheiro));
        }

        // Nome, falta de espaço para as bolsas e trechos da parte do banheiro. Os aparelhos das outras redes têm id acima de 20.
        private static string DoBanheiro(AlternativaSanitaria a) => a.Nome + "/" + new RetratoAlternativaSanitaria(a, new PecaSanitaria[0]).DeficitBolsasMm + "\n" +
            string.Join("\n", a.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Esgoto || t.Tipo == TipoTrechoSanitario.Ventilacao && !(t.PecaId > 20))
                .Select(t => $"{t.Tipo}/{t.PecaId}/{t.DnMm}/{t.InicioMm.X}/{t.InicioMm.Y}/{t.InicioMm.Z}/{t.FimMm.X}/{t.FimMm.Y}/{t.FimMm.Z}"));

        // Ponta encostada no outro trecho é junção ou tomada, já conferida pela topologia. O resto não pode ficar a menos que a soma dos raios.
        private static IEnumerable<string> Atravessados(IReadOnlyList<TrechoSanitario> trechos)
        {
            bool Encosta(Ponto p, TrechoSanitario t) => Distancia(p, p, t.InicioMm, t.FimMm) < .01;
            for (int i = 0; i < trechos.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    var a = trechos[i]; var b = trechos[j];
                    if (Encosta(a.InicioMm, b) || Encosta(a.FimMm, b) || Encosta(b.InicioMm, a) || Encosta(b.FimMm, a)) continue;
                    double folga = Distancia(a.InicioMm, a.FimMm, b.InicioMm, b.FimMm) - (a.DnMm + b.DnMm) / 2;
                    if (folga < -.01) yield return $"{a.Tipo} {a.PecaId} com {b.Tipo} {b.PecaId}: {folga:0.0} mm";
                }
        }

        private static double Distancia(Ponto a, Ponto b, Ponto c, Ponto d)
        {
            double[] V(Ponto p, Ponto q) => new[] { q.X - p.X, q.Y - p.Y, q.Z - p.Z };
            double E(double[] p, double[] q) => p[0] * q[0] + p[1] * q[1] + p[2] * q[2];
            double Limitar(double x) => Math.Max(0, Math.Min(1, x));
            double[] u = V(a, b), v = V(c, d), w = V(c, a);
            double uu = E(u, u), vv = E(v, v), uv = E(u, v), uw = E(u, w), vw = E(v, w), det = uu * vv - uv * uv;
            double Em(double s, double t) => Math.Sqrt(Enumerable.Range(0, 3).Sum(k => Math.Pow(w[k] + u[k] * s - v[k] * t, 2)));
            var candidatas = new List<double>();
            foreach (double s in new[] { 0.0, 1 }) candidatas.Add(Em(s, vv > 0 ? Limitar((vw + uv * s) / vv) : 0));
            foreach (double t in new[] { 0.0, 1 }) candidatas.Add(Em(uu > 0 ? Limitar((uv * t - uw) / uu) : 0, t));
            if (det > 1e-9 * uu * vv && uu > 0 && vv > 0)
            {
                double s = (uv * vw - vv * uw) / det, t = (uu * vw - uv * uw) / det;
                if (s >= 0 && s <= 1 && t >= 0 && t <= 1) candidatas.Add(Em(s, t));
            }
            return candidatas.Min();
        }
    }
}
