using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class GradeSanitariaTests
    {
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void GruposRotacionadosConservamCargaCaimentoEOrdemDaSelecao(int arranjo)
        {
            // 9 quantidades x 8 orientações para cada planta, tanto em ordem direta quanto inversa.
            var tipos = new[] { TipoPecaSanitaria.Bacia, TipoPecaSanitaria.Lavatorio, TipoPecaSanitaria.PiaCozinha,
                TipoPecaSanitaria.Tanque, TipoPecaSanitaria.RaloSifonado, TipoPecaSanitaria.MaquinaLavarRoupa,
                TipoPecaSanitaria.MaquinaLavarLouca, TipoPecaSanitaria.MictorioValvula, TipoPecaSanitaria.MictorioCaixa,
                TipoPecaSanitaria.MictorioAutomatico };
            for (int n = 2; n <= tipos.Length; n++)
            for (int oitante = 0; oitante < 8; oitante++)
            {
                double angulo = oitante * Math.PI / 4, cos = Math.Cos(angulo), sen = Math.Sin(angulo);
                var pecas = Enumerable.Range(0, n).Select(i =>
                {
                    double x = i * 2500, y = arranjo == 0 ? 0 : arranjo == 1 ? i * 900 : i % 2 * 1500;
                    var tipo = arranjo == 0 ? TipoPecaSanitaria.Lavatorio : tipos[i];
                    int dn = tipo == TipoPecaSanitaria.Bacia ? 100 : 40;
                    return new PecaSanitaria(100 + i, tipo, new Ponto(12000 + cos * x - sen * y,
                        -19000 + sen * x + cos * y, (i % 3) * 175), dn)
                    {
                        DirecaoSaida = i % 3 == 0 ? new Ponto(0, 0, -1) :
                            new Ponto(Math.Cos(angulo + i * Math.PI / 4), Math.Sin(angulo + i * Math.PI / 4), 0)
                    };
                }).ToArray();
                var a = PlanejadorSanitario.Gerar(pecas);
                var b = PlanejadorSanitario.Gerar(pecas.Reverse().ToArray());
                Assert.Equal(a.Count, b.Count);
                Assert.NotEmpty(a);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Equal(a[i].Trechos.Select(t => t.InicioMm), b[i].Trechos.Select(t => t.InicioMm));
                    Assert.Equal(a[i].Trechos.Select(t => t.FimMm), b[i].Trechos.Select(t => t.FimMm));
                    ConferirGeometria(a[i], pecas);
                }
            }
        }

        private static void ConferirGeometria(AlternativaSanitaria a, PecaSanitaria[] pecas)
        {
            foreach (var t in a.Trechos)
            {
                Assert.True(Medida.Finito(t.InicioMm) && Medida.Finito(t.FimMm) && t.Uhc > 0 && t.DnMm > 0);
                Assert.NotEqual(t.InicioMm, t.FimMm);
                if (t.Tipo == TipoTrechoSanitario.Ventilacao)
                {
                    Assert.True(t.FimMm.Z > t.InicioMm.Z);
                    Assert.True(!t.DeclividadePercentual.HasValue || t.DeclividadePercentual.Value >= 1 - 1e-7);
                }
                else
                {
                    Assert.True(t.FimMm.Z < t.InicioMm.Z);
                    Assert.True(!t.DeclividadePercentual.HasValue || t.DeclividadePercentual.Value >= DeclividadeRamal.MinimoUsual(t.DnMm) - 1e-7);
                }
            }
            foreach (var grupo in a.Trechos.Where(t => t.Tipo != TipoTrechoSanitario.Ventilacao).GroupBy(t => t.Tipo))
            {
                var chegam = grupo.ToLookup(t => t.FimMm);
                var saem = grupo.ToLookup(t => t.InicioMm);
                var finais = grupo.Where(t => !saem.Contains(t.FimMm)).ToArray();
                Assert.Single(finais);
                foreach (var t in grupo)
                {
                    if (!chegam.Contains(t.InicioMm))
                    {
                        Assert.Contains(pecas, p => p.Id == t.PecaId && p.SaidaMm.Equals(t.InicioMm));
                        continue;
                    }
                    Assert.Equal(chegam[t.InicioMm].Sum(r => r.Uhc), t.Uhc, 7);
                    Assert.All(chegam[t.InicioMm], entrada => Assert.True(entrada.DnMm <= t.DnMm));
                }
            }
            foreach (var p in pecas)
            {
                var dreno = a.Trechos.Where(t => t.PecaId == p.Id && t.Tipo != TipoTrechoSanitario.Ventilacao).ToArray();
                var tomada = a.Trechos.First(t => t.PecaId == p.Id && t.Tipo == TipoTrechoSanitario.Ventilacao).InicioMm;
                double ateTomada = 0;
                int j = 0;
                for (; j < dreno.Length; j++)
                {
                    Ponto u = dreno[j].InicioMm, v = dreno[j].FimMm;
                    ateTomada += Math.Sqrt(Math.Pow(v.X - u.X, 2) + Math.Pow(v.Y - u.Y, 2) + Math.Pow(v.Z - u.Z, 2));
                    if (v.Equals(tomada)) break;
                }
                Assert.True(j < dreno.Length);
                var limites = new Dictionary<double, double> { [40] = 1000, [50] = 1200, [75] = 1800, [100] = 2400 };
                Assert.InRange(ateTomada, 2 * dreno[0].DnMm, limites[dreno[0].DnMm]);
            }
        }

        [Theory]
        [InlineData(3.0, 40)]
        [InlineData(3.01, 50)]
        [InlineData(6.0, 50)]
        [InlineData(6.01, 75)]
        [InlineData(20.0, 75)]
        [InlineData(20.01, 100)]
        public void RespeitaLimitesInclusivosDoRamalComum(double uhc, int dn)
        {
            var p1 = new PecaSanitaria(15, TipoPecaSanitaria.Lavatorio, new Ponto(0, 0, 0), 40) { UhcInformada = 1 };
            var p2 = new PecaSanitaria(20, TipoPecaSanitaria.Lavatorio, new Ponto(2000, 0, 0), 40) { UhcInformada = uhc - 1 };
            var trecho = PlanejadorSanitario.Gerar(new[] { p1, p2 })[0].Trechos.Last();
            Assert.Equal(uhc, trecho.Uhc);
            Assert.Equal(dn, trecho.DnMm);
        }

        [Theory]
        [InlineData(TipoPecaSanitaria.MictorioValvula, 75, 6)]
        [InlineData(TipoPecaSanitaria.MictorioCaixa, 50, 5)]
        [InlineData(TipoPecaSanitaria.MictorioAutomatico, 40, 2)]
        public void MictorioMantemDiametroEDescargaSemDespejarNaCaixa(TipoPecaSanitaria tipo, int dn, int uhc)
        {
            var p = new PecaSanitaria(1, tipo, new Ponto(0, 0, 800), 40);
            var caixa = new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, new Ponto(1200, 0, 0), 50);
            var entrada = new EntradaCaixaSanitaria(new Ponto(1100, 0, 40), 75);
            caixa.Entradas = new[] { entrada };
            var a = PlanejadorSanitario.Gerar(new[] { p, caixa })[0];
            var dreno = a.Trechos.Where(t => t.PecaId == 1 && t.Tipo == TipoTrechoSanitario.Esgoto).ToArray();
            Assert.NotEmpty(dreno);
            Assert.All(dreno, t => { Assert.Equal(uhc, t.Uhc); Assert.Equal(dn, t.DnMm); Assert.NotEqual(entrada.PontoMm, t.FimMm); });
        }

        [Fact]
        public void CaixaProximaSemCapacidadeNaoInvalidaOutraAlcancavel()
        {
            var ralo = new PecaSanitaria(1, TipoPecaSanitaria.RaloSeco, new Ponto(0, 0, 200), 40);
            var cheia = new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, new Ponto(1000, 0, -100), 50) { UhcInformada = 6 };
            cheia.Entradas = new[] { new EntradaCaixaSanitaria(new Ponto(950, 0, -80), 40) };
            var livre = new PecaSanitaria(3, TipoPecaSanitaria.CaixaSifonada, new Ponto(0, 2000, -100), 50);
            livre.Entradas = new[] { new EntradaCaixaSanitaria(new Ponto(0, 1920, -80), 40) };
            var pecas = new[] { ralo, cheia, livre };
            foreach (var a in PlanejadorSanitario.Gerar(pecas))
            {
                var trecho = a.Trechos.Last(t => t.PecaId == ralo.Id);
                Assert.Equal(livre.Entradas[0].PontoMm, trecho.FimMm);
                Assert.Equal(10, a.Trechos.Last().Uhc);
            }
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { ralo, cheia }));
        }

        [Theory]
        [InlineData(12, 40)]
        [InlineData(12.1, 50)]
        [InlineData(18, 50)]
        [InlineData(18.1, 75)]
        [InlineData(36, 75)]
        public void DimensionaVentilacaoSemBaciaNosLimitesDaTabela(double contribuicao, int dnVent)
        {
            var pia = new PecaSanitaria(1, TipoPecaSanitaria.PiaCozinha, new Ponto(0, 0, 0), 50) { UhcInformada = contribuicao };
            var lavabo = new PecaSanitaria(2, TipoPecaSanitaria.Lavatorio, new Ponto(3500, 250, 0), 40);
            var a = PlanejadorSanitario.Gerar(new[] { pia, lavabo })[0];
            Assert.All(a.Trechos.Where(t => t.PecaId == pia.Id && t.Tipo == TipoTrechoSanitario.Ventilacao), t => Assert.Equal(dnVent, t.DnMm));
            pia.UhcInformada = 36.1;
            Assert.Contains("tabela 8", Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { pia, lavabo })).Message);
        }

        [Fact]
        public void ProtegeLimitesNumericosEUsaSaidaInclinadaReal()
        {
            var p = new PecaSanitaria(1, TipoPecaSanitaria.Lavatorio, new Ponto(0, 0, 600), 40);
            var outra = new PecaSanitaria(2, TipoPecaSanitaria.Lavatorio, new Ponto(2000, 0, 100), 40);
            p.DirecaoSaida = new Ponto(0, 0, 0);
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { p, outra }));
            p.DirecaoSaida = new Ponto(0, 0, 1);
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { p, outra }));
            p.DirecaoSaida = new Ponto(Math.Sqrt(0.5), 0, -Math.Sqrt(0.5));
            var a = PlanejadorSanitario.Gerar(new[] { p, outra });
            foreach (var rota in a)
            {
                var inicio = rota.Trechos.First(t => t.PecaId == p.Id);
                Assert.Equal(100, inicio.DeclividadePercentual.Value, 7);
                Assert.Equal(0, inicio.FimMm.Y, 8);
            }
            var absurda = new PecaSanitaria(3, TipoPecaSanitaria.Lavatorio, new Ponto(double.MaxValue, double.MaxValue, 0), 40);
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { absurda, outra }));
        }

        [Theory]
        [InlineData(6.0, 100)]
        [InlineData(6.01, 125)]
        [InlineData(10.0, 125)]
        [InlineData(10.01, 150)]
        [InlineData(15.0, 150)]
        public void CorpoEFechoDeclaradosDevemAtingirMinimoDaCarga(double carga, int corpo)
        {
            var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, new Ponto(0, 0, 0), 75)
            { UhcInformada = carga, FechoHidricoMm = 50, DiametroCorpoMm = corpo };
            var outra = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(1500, 0, 0), 100);
            var selecao = new[] { caixa, outra };
            var a = PlanejadorSanitario.Gerar(selecao)[0];
            Assert.DoesNotContain(a.Pendencias, p => p.Contains("corpo mínimo") || p.Contains("fecho hídrico"));
            caixa.DiametroCorpoMm = corpo - 0.01;
            Assert.Contains("corpo", Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(selecao)).Message);
            caixa.DiametroCorpoMm = corpo;
            caixa.FechoHidricoMm = 49.99;
            Assert.Contains("fecho hídrico", Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(selecao)).Message);
            caixa.FechoHidricoMm = null;
            caixa.DiametroCorpoMm = null;
            a = PlanejadorSanitario.Gerar(selecao)[0];
            Assert.Contains(a.Pendencias, p => p.Contains("corpo mínimo DN " + corpo));
            Assert.Contains(a.Pendencias, p => p.Contains("fecho hídrico"));
        }

        [Fact]
        public void LavagemSoCompartilhaDesconectorDaMesmaUnidadeDeclarada()
        {
            var ralo = new PecaSanitaria(1, TipoPecaSanitaria.RaloSeco, new Ponto(0, 0, 100), 40) { UnidadeAutonoma = "A-101" };
            var caixa = new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, new Ponto(1500, 0, 0), 50) { UnidadeAutonoma = "A-102" };
            caixa.Entradas = new[] { new EntradaCaixaSanitaria(new Ponto(1420, 0, 15), 40) };
            var selecao = new[] { ralo, caixa };
            Assert.Contains("mesma unidade", Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(selecao)).Message);
            caixa.UnidadeAutonoma = "  a-101 ";
            Assert.DoesNotContain(PlanejadorSanitario.Gerar(selecao)[0].Pendencias, p => p.Contains("unidade autônoma"));
            caixa.UnidadeAutonoma = null;
            Assert.Contains(PlanejadorSanitario.Gerar(selecao)[0].Pendencias, p => p.Contains("unidade autônoma"));
        }
    }
}
