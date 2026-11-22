using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class PlanejadorSanitarioTests
    {
        private static PecaSanitaria Peca(int id, TipoPecaSanitaria tipo, int x, int y, int z, int dn) =>
            new PecaSanitaria(id, tipo, new Ponto(x, y, z), dn);

        private static double Horizontal(Ponto a, Ponto b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
        private static double Distancia(Ponto a, Ponto b) => Math.Sqrt(Math.Pow(Horizontal(a, b), 2) + Math.Pow(a.Z - b.Z, 2));

        [Fact]
        public void BaciaECaixaTemDoisTracadosContinuosComVentilacaoCaimentoEJuncao()
        {
            var bacia = Peca(10, TipoPecaSanitaria.Bacia, 0, 0, 800, 100);
            bacia.DirecaoSaida = new Ponto(0, 0, -1);
            var caixa = Peca(20, TipoPecaSanitaria.CaixaSifonada, 1200, 1000, 0, 50);
            caixa.DirecaoSaida = new Ponto(0, -1, 0);
            var pecas = new[] { bacia, caixa };
            var rotas = PlanejadorSanitario.Gerar(pecas);
            Assert.Equal(2, rotas.Count);
            Assert.NotEqual(rotas[0].Trechos.Last().FimMm, rotas[1].Trechos.Last().FimMm);
            foreach (var a in rotas)
            {
                Assert.Contains(a.Pendencias, x => x.Contains("jusante"));
                foreach (var p in pecas)
                {
                    var ramal = a.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId == p.Id).ToArray();
                    var vent = a.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao && t.PecaId == p.Id).ToArray();
                    Assert.Equal(p.SaidaMm, ramal.First().InicioMm);
                    for (int i = 0; i < ramal.Length - 1; i++) Assert.Equal(ramal[i].FimMm, ramal[i + 1].InicioMm);
                    Assert.Contains(a.Trechos, t => t.PecaId == null && t.InicioMm.Equals(ramal.Last().FimMm));
                    Assert.All(ramal, t => Assert.True(t.FimMm.Z < t.InicioMm.Z));
                    Assert.All(ramal.Where(t => t.DeclividadePercentual.HasValue),
                        t => Assert.True(t.DeclividadePercentual.Value + 1e-7 >= DeclividadeRamal.MinimoUsual(t.DnMm)));
                    var juncao = ramal.Last();
                    var comum = a.Trechos.First(t => t.PecaId == null && t.InicioMm.Equals(juncao.FimMm));
                    double cosseno = ((juncao.FimMm.X - juncao.InicioMm.X) * (comum.FimMm.X - comum.InicioMm.X)
                        + (juncao.FimMm.Y - juncao.InicioMm.Y) * (comum.FimMm.Y - comum.InicioMm.Y))
                        / (Horizontal(juncao.InicioMm, juncao.FimMm) * Horizontal(comum.InicioMm, comum.FimMm));
                    Assert.Equal(Math.Sqrt(0.5), cosseno, 7);
                    int indiceTomada = Array.FindIndex(ramal, t => t.FimMm.Equals(vent.First().InicioMm));
                    Assert.True(indiceTomada >= 0);
                    double ateTomada = ramal.Take(indiceTomada + 1).Sum(t => Distancia(t.InicioMm, t.FimMm));
                    Assert.InRange(ateTomada, 2 * p.DnMm, p == bacia ? 2400 : 1200);
                    Assert.All(vent, t => Assert.True(t.FimMm.Z > t.InicioMm.Z));
                    Assert.Equal(vent[0].FimMm, vent[1].InicioMm);
                }
                var comuns = a.Trechos.Where(t => t.PecaId == null).ToArray();
                Assert.Equal(comuns[0].FimMm, comuns[1].InicioMm);
                Assert.Equal(8, comuns.Last().Uhc);
                Assert.Equal(100, comuns.Last().DnMm);
            }
        }

        [Fact]
        public void ReservaEntradasReaisSemMisturarBaciaComCaixa()
        {
            var bacia = Peca(1, TipoPecaSanitaria.Bacia, 3000, 1000, 0, 100);
            var caixa = Peca(2, TipoPecaSanitaria.CaixaSifonada, 1000, 1000, 0, 50);
            var ralo = Peca(3, TipoPecaSanitaria.RaloSeco, 100, 100, 50, 40);
            var lav = Peca(4, TipoPecaSanitaria.Lavatorio, 2000, 800, 650, 40);
            caixa.Entradas = new[] { new EntradaCaixaSanitaria(new Ponto(900, 950, 10), 40),
                new EntradaCaixaSanitaria(new Ponto(1050, 1000, 100), 40) };
            var a = PlanejadorSanitario.Gerar(new[] { bacia, caixa, lav, ralo })[0];
            foreach (var entrada in caixa.Entradas)
                Assert.Single(a.Trechos, t => t.FimMm.Equals(entrada.PontoMm));
            Assert.Equal(caixa.Entradas[0].PontoMm, a.Trechos.Last(t => t.PecaId == ralo.Id).FimMm);
            Assert.DoesNotContain(a.Trechos.Where(t => t.PecaId == bacia.Id),
                t => caixa.Entradas.Any(e => e.PontoMm.Equals(t.FimMm)));
            Assert.Equal(6, a.Trechos.First(t => t.PecaId == caixa.Id).Uhc);
            Assert.Equal(12, a.Trechos.Last().Uhc);
        }

        [Fact]
        public void CozinhaEServicoSeguemIndependentesDoBanheiro()
        {
            var pia = Peca(1, TipoPecaSanitaria.PiaCozinha, 0, 600, 300, 50);
            var tanque = Peca(2, TipoPecaSanitaria.Tanque, 1000, 500, 300, 40);
            var bacia = Peca(3, TipoPecaSanitaria.Bacia, 2000, 500, 300, 100);
            var a = PlanejadorSanitario.Gerar(new[] { pia, tanque, bacia })[0];
            var comuns = a.Trechos.Where(t => t.PecaId == null).ToArray();
            Assert.Equal(3, comuns.Length);
            Assert.Single(comuns, t => t.Tipo == TipoTrechoSanitario.Gordura && t.Uhc == 3);
            Assert.Single(comuns, t => t.Tipo == TipoTrechoSanitario.Servico && t.Uhc == 3);
            Assert.Equal(3, comuns.Select(t => t.FimMm).Distinct().Count());
        }

        [Theory]
        [InlineData(2, 1)]
        [InlineData(4, 2)]
        [InlineData(8, 2)]
        [InlineData(9, 3)]
        public void VariasBaciasIncluemTomadaDeCircuitoNoRamalComum(int quantidade, int tomadas)
        {
            var bacias = Enumerable.Range(1, quantidade).Select(i => Peca(i, TipoPecaSanitaria.Bacia, i * 900, 0, 0, 100)).ToArray();
            var a = PlanejadorSanitario.Gerar(bacias)[0];
            var circuito = a.Trechos.Where(t => t.PecaId == null && t.Tipo == TipoTrechoSanitario.Ventilacao).ToArray();
            Assert.Equal(tomadas * 2, circuito.Length);
            foreach (var t in circuito.Where(t => t.DeclividadePercentual.HasValue))
                Assert.Contains(a.Trechos, esg => esg.Tipo == TipoTrechoSanitario.Esgoto && esg.PecaId == null && esg.FimMm.Equals(t.InicioMm));
            Assert.Contains(a.Pendencias, x => x.Contains("circuito"));
            Assert.Equal(6 * quantidade, a.Trechos.Last().Uhc);
        }

        [Fact]
        public void RecusaSelecaoInsuficienteDuplicadaOuSemInformacao()
        {
            var p = Peca(1, TipoPecaSanitaria.Bacia, 0, 0, 0, 100);
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { p }));
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { p, p }));
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { p, Peca(2, TipoPecaSanitaria.Desconhecido, 200, 100, 10, 40) }));
            var invalida = new PecaSanitaria(2, TipoPecaSanitaria.Lavatorio, new Ponto(double.NaN, 0, 0), 40);
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { p, invalida }));
        }

        [Theory]
        [InlineData(0, 40)]
        [InlineData(-50, 32)]
        public void RaloSecoExigeEntradaComCaimentoEDiametroCompativeis(int zEntrada, int dn)
        {
            var caixa = Peca(1, TipoPecaSanitaria.CaixaSifonada, 600, 0, -60, 50);
            caixa.Entradas = new[] { new EntradaCaixaSanitaria(new Ponto(500, 0, zEntrada), dn) };
            var ralo = Peca(2, TipoPecaSanitaria.RaloSeco, 0, 0, 0, 40);
            Assert.Contains("entrada", Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { ralo, caixa })).Message);
        }

        [Fact]
        public void ChegaNaFaceExternaDaCaixaComQuedaEEntradaTangente()
        {
            var ralo = Peca(1, TipoPecaSanitaria.RaloSeco, 0, 0, 600, 40);
            ralo.DirecaoSaida = new Ponto(1, 0, 0);
            var caixa = Peca(2, TipoPecaSanitaria.CaixaSifonada, 1500, 1200, -50, 50);
            var entrada = new EntradaCaixaSanitaria(new Ponto(1500, 1000, 0), 40) { Direcao = new Ponto(0, -1, 0) };
            caixa.Entradas = new[] { entrada };
            foreach (var a in PlanejadorSanitario.Gerar(new[] { ralo, caixa }))
            {
                var trechos = a.Trechos.Where(t => t.PecaId == ralo.Id).ToArray();
                Assert.Equal(0, trechos[0].FimMm.Y, 7);
                Assert.True(trechos[0].FimMm.X > 0);
                Assert.Equal(entrada.PontoMm, trechos.Last().FimMm);
                Assert.Equal(entrada.PontoMm.X, trechos.Last().InicioMm.X, 7);
                Assert.True(trechos.Last().InicioMm.Y < entrada.PontoMm.Y);
                Assert.Contains(trechos, t => !t.DeclividadePercentual.HasValue);
                Assert.All(trechos, t => Assert.True(t.FimMm.Z < t.InicioMm.Z));
                Assert.All(trechos.Where(t => t.DeclividadePercentual.HasValue), t => Assert.Equal(2, t.DeclividadePercentual.Value, 6));
            }
            entrada.Direcao = new Ponto(0, 1, 0);
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { ralo, caixa }));
        }

        [Fact]
        public void DuasRedesNaoPodemOcuparAMesmaSaida()
        {
            var pia = Peca(1, TipoPecaSanitaria.MaquinaLavarLouca, 0, 0, 0, 50);
            var tanque = Peca(2, TipoPecaSanitaria.MaquinaLavarRoupa, 0, 0, 0, 50);
            Assert.Contains("interferem", Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] { pia, tanque })).Message);
        }
    }
}
