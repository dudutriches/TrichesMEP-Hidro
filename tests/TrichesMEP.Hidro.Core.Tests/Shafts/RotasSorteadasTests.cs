using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Um conferente que não sabe da grade: recebe o prédio e a rota e mede, a cada 5 mm do tubo, da prumada ao lugar dele no
    /// shaft, a distância de verdade a cada elemento. Os prédios saem de uma semente.</summary>
    public sealed class RotasSorteadasTests
    {
        private const int Predios = 60, ShaftsPorPredio = 8;
        private const double FolgaMm = 30, DescidaDaCurvaMm = 80;
        // A cota que a declividade soma no maior passo da grade, de 141 mm a 2%: aqui o tubo é medido onde o obstáculo começa a valer.
        private const double ToleranciaMm = 3;

        [Fact]
        public void NenhumaRotaEntraNaFolgaDeUmObstaculo()
        {
            var erros = new List<string>();
            int rotas = 0;
            for (int semente = 1; semente <= Predios; semente++) rotas += Conferir(semente, erros);
            Assert.True(rotas > 300, $"só {rotas} rotas");
            Assert.True(erros.Count == 0, $"{erros.Count} de {rotas} rotas:\n" + string.Join("\n", erros.Take(20)));
        }

        private static int Conferir(int semente, List<string> erros)
        {
            var predio = new PredioSorteado(semente);
            double externoMm = new[] { 101.6, 110, 160 }[semente % 3], declividade = 1 + semente % 2;
            var pavimento = new PavimentoLido(0, 3150, predio.Elementos);
            var grade = new GradeDeRotas(pavimento, new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma), new RegiaoEmPlanta[0],
                new[] { predio.Prumada }, externoMm, DescidaDaCurvaMm);
            BuscaDeRotas ida = BuscaDeRotas.DaPrumada(grade, predio.Prumada, declividade, CancellationToken.None);
            BuscaDeRotas volta = BuscaDeRotas.DoDestino(grade, new[] { new RegiaoEmPlanta(Quadrado(predio.Sortear(), 800)) }, declividade,
                CancellationToken.None);
            int rotas = 0;
            for (int i = 0; i < ShaftsPorPredio; i++)
            {
                Ponto shaft = predio.Sortear();
                foreach (bool daPrumada in new[] { true, false })
                {
                    Rota rota = (daPrumada ? ida : volta).Ate(Quadrado(shaft, externoMm + 100)).Rota;
                    if (rota == null) continue;
                    rotas++;
                    string erro = ErroNoForro(rota.Pontos, predio.Elementos, externoMm / 2) ??
                        ErroNoQueLimita(ComOTrechoDoShaft(rota, daPrumada, shaft, declividade), daPrumada, predio.Elementos, externoMm / 2);
                    if (erro != null)
                        erros.Add($"semente {semente}, {(daPrumada ? "até o shaft" : "do shaft")} em ({shaft.X:0}; {shaft.Y:0}): {erro}");
                }
            }
            return rotas;
        }

        private static Ponto[] Quadrado(Ponto centro, double ladoMm) => PredioFicticio.Retangulo(
            centro.X - ladoMm / 2, centro.Y - ladoMm / 2, centro.X + ladoMm / 2, centro.Y + ladoMm / 2);

        /// <summary>O tubo guarda 30 mm do forro. No trecho do shaft não há forro.</summary>
        private static string ErroNoForro(IReadOnlyList<Ponto> vertices, IReadOnlyList<Prisma> elementos, double raioMm)
        {
            double alcanceMm = raioMm + FolgaMm;
            List<Prisma> forros = elementos.Where(e => e.Categoria == CategoriaDoPrisma.Forro).ToList();
            foreach (Ponto p in Eixo(vertices))
                foreach (Prisma forro in forros.Where(f => f.Regiao.Cobre(Planta(p), alcanceMm - ToleranciaMm)))
                    if (p.Z < forro.TopoMm + alcanceMm - ToleranciaMm)
                        return $"tubo {p.Z - raioMm - forro.TopoMm:0.0} mm acima do forro em ({p.X:0}; {p.Y:0}; {p.Z:0})";
            return null;
        }

        /// <summary>E 30 mm de todo o resto que passa do forro. Do que já está a menos disso da prumada, o tubo não chega mais perto; se
        /// a prumada já entra nele, passa por baixo quando ele deixa altura.</summary>
        private static string ErroNoQueLimita(IReadOnlyList<Ponto> vertices, bool daPrumada, IReadOnlyList<Prisma> elementos,
            double raioMm)
        {
            double alcanceMm = raioMm + FolgaMm;
            List<Prisma> forros = elementos.Where(e => e.Categoria == CategoriaDoPrisma.Forro).ToList();
            List<Ponto> eixo = Eixo(vertices);
            foreach (Prisma e in elementos.Except(forros).Where(e => e.TopoMm > forros.Min(f => f.TopoMm)))
            {
                double maximoMm = e.Categoria == CategoriaDoPrisma.Escada ? double.NegativeInfinity : e.FundoMm - alcanceMm;
                bool bloqueia = maximoMm < forros.Max(f => f.TopoMm) + alcanceMm;
                double naPrumadaMm = daPrumada ? e.Regiao.DistanciaMm(Planta(eixo[0])) : double.PositiveInfinity;
                bool saindo = naPrumadaMm < alcanceMm;
                foreach (Ponto p in eixo)
                {
                    saindo = saindo && e.Regiao.Cobre(Planta(p), alcanceMm);
                    if (!e.Regiao.Cobre(Planta(p), alcanceMm - ToleranciaMm)) continue;
                    double distanciaMm = e.Regiao.DistanciaMm(Planta(p));
                    bool aoLado = saindo && (bloqueia || naPrumadaMm >= raioMm) && distanciaMm >= naPrumadaMm - ToleranciaMm;
                    if (!aoLado && p.Z > maximoMm + ToleranciaMm)
                        return $"tubo a {distanciaMm - raioMm:0.0} mm de {e.Referencia} em ({p.X:0}; {p.Y:0}; {p.Z:0})";
                }
            }
            return null;
        }

        // Entre a rota e o lugar do tubo no shaft, que é o centro dele, o tubo segue reto e com a mesma queda.
        private static List<Ponto> ComOTrechoDoShaft(Rota rota, bool daPrumada, Ponto noShaft, double declividade)
        {
            List<Ponto> vertices = rota.Pontos.ToList();
            Ponto ponta = vertices[daPrumada ? vertices.Count - 1 : 0];
            double quedaMm = DistanciaMm(ponta, noShaft) * declividade / 100;
            vertices.Insert(daPrumada ? vertices.Count : 0, new Ponto(noShaft.X, noShaft.Y, ponta.Z + (daPrumada ? -quedaMm : quedaMm)));
            return vertices;
        }

        /// <summary>O eixo do tubo a cada 5 mm.</summary>
        private static List<Ponto> Eixo(IReadOnlyList<Ponto> vertices)
        {
            var eixo = new List<Ponto> { vertices[0] };
            for (int i = 1; i < vertices.Count; i++)
            {
                Ponto de = vertices[i - 1], ate = vertices[i];
                int partes = Math.Max(1, (int)Math.Ceiling(DistanciaMm(de, ate) / 5));
                eixo.AddRange(Enumerable.Range(1, partes).Select(k => new Ponto(de.X + (ate.X - de.X) * k / partes,
                    de.Y + (ate.Y - de.Y) * k / partes, de.Z + (ate.Z - de.Z) * k / partes)));
            }
            return eixo;
        }

        private static double DistanciaMm(Ponto a, Ponto b) => Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
        private static Ponto Planta(Ponto p) => new Ponto(p.X, p.Y, 0);

        /// <summary>Prédio de 9 × 9 m, em qualquer ângulo: degrau de laje e de forro, vigas, pilares e paredes de 40 a 600 mm, elemento
        /// pendurado e escada. Metade das prumadas desce junto à face de um deles.</summary>
        private sealed class PredioSorteado
        {
            private const double LadoMm = 9000;

            private readonly Random _sorteio;
            private readonly double _giro, _desvioMm;
            private readonly List<Prisma> _elementos = new List<Prisma>();

            public PredioSorteado(int semente)
            {
                _sorteio = new Random(semente);
                _giro = semente % 3 == 0 ? 0 : Entre(0, Math.PI / 2); _desvioMm = Entre(0, 100);
                double degrauMm = Entre(2000, 7000);
                Por(CategoriaDoPrisma.Laje, 0, 0, degrauMm, LadoMm, 3000);
                Por(CategoriaDoPrisma.Laje, degrauMm, 0, LadoMm - degrauMm, LadoMm, Um(3000, 2850));
                Por(CategoriaDoPrisma.Forro, 0, 0, LadoMm, degrauMm, 2500, 2550);
                Por(CategoriaDoPrisma.Forro, 0, degrauMm, LadoMm, LadoMm - degrauMm, 2500, Um(2550, 2600));
                int lajesEForros = _elementos.Count;
                for (int i = 0; i < 3; i++) Comprido(CategoriaDoPrisma.Viga, 4000, 600, Um(2650, 2700, 2750, 2800, 2850));
                for (int i = 0; i < 5; i++) PorSolto(CategoriaDoPrisma.Pilar, Entre(40, 600), Entre(40, 600), 0);
                for (int i = 0; i < 2; i++) Comprido(CategoriaDoPrisma.ParedeEstrutural, 2500, 300, 0);
                PorSolto(CategoriaDoPrisma.NaoClassificado, Entre(40, 1200), Entre(40, 300), Um(2700, 2750, 2800, 2850));
                PorSolto(CategoriaDoPrisma.Escada, 2400, 1500, 0);
                Prumada = semente % 2 == 0 ? Sortear()
                    : JuntoA(_elementos[lajesEForros + _sorteio.Next(_elementos.Count - lajesEForros)].Regiao.Contorno);
            }

            public IReadOnlyList<Prisma> Elementos => _elementos;
            public Ponto Prumada { get; }

            public Ponto Sortear() => Em(Entre(300, LadoMm - 300), Entre(300, LadoMm - 300));

            private double Entre(double de, double ate) => de + (ate - de) * _sorteio.NextDouble();
            private double Um(params double[] valores) => valores[_sorteio.Next(valores.Length)];

            private Ponto Em(double x, double y) => new Ponto(_desvioMm + x * Math.Cos(_giro) - y * Math.Sin(_giro),
                _desvioMm + x * Math.Sin(_giro) + y * Math.Cos(_giro), 0);

            private void Por(CategoriaDoPrisma categoria, double x, double y, double larguraMm, double profundidadeMm, double fundoMm,
                double topoMm = 3150) => _elementos.Add(new Prisma($"{categoria} {_elementos.Count}", categoria, new RegiaoEmPlanta(new[]
                {
                    Em(x, y), Em(x + larguraMm, y), Em(x + larguraMm, y + profundidadeMm), Em(x, y + profundidadeMm),
                }), fundoMm, topoMm));

            private void PorSolto(CategoriaDoPrisma categoria, double larguraMm, double profundidadeMm, double fundoMm) =>
                Por(categoria, Entre(0, LadoMm - 600), Entre(0, LadoMm - 600), larguraMm, profundidadeMm, fundoMm);

            private void Comprido(CategoriaDoPrisma categoria, double comprimentoMm, double maiorEspessuraMm, double fundoMm)
            {
                double espessuraMm = Entre(40, maiorEspessuraMm);
                bool aoLongoDeX = _sorteio.Next(2) == 0;
                PorSolto(categoria, aoLongoDeX ? comprimentoMm : espessuraMm, aoLongoDeX ? espessuraMm : comprimentoMm, fundoMm);
            }

            /// <summary>A até 150 mm de uma face, do lado de fora.</summary>
            private Ponto JuntoA(IReadOnlyList<Ponto> contorno)
            {
                int face = _sorteio.Next(contorno.Count);
                Ponto de = contorno[face], ate = contorno[(face + 1) % contorno.Count];
                double naFace = _sorteio.NextDouble(), daFace = Entre(1, 150) / DistanciaMm(de, ate);
                return new Ponto(de.X + (ate.X - de.X) * naFace + (ate.Y - de.Y) * daFace,
                    de.Y + (ate.Y - de.Y) * naFace - (ate.X - de.X) * daFace, 0);
            }
        }
    }
}
