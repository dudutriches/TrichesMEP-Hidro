using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public sealed class CorrecoesAlgoritmicasSanitarioTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);

        private static T Criar<T>(params object[] valores) =>
            (T)typeof(T).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single().Invoke(valores);

        [Fact]
        public void DistanciaQuadradaETemChoqueTratamSegmentosDegeneradosSemNaN()
        {
            var tipo = typeof(TrechoSanitario);
            var geometria = tipo.Assembly.GetType(tipo.Namespace + ".InterferenciaSanitaria", true);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var distancia = geometria.GetMethod("DistanciaQuadrada", flags);
            var choque = geometria.GetMethod("TemChoque", flags);
            TrechoSanitario Trecho(Ponto a, Ponto b, int id) =>
                Criar<TrechoSanitario>(a, b, 100.0, 8.0, TipoTrechoSanitario.Esgoto, id);
            var longo = Trecho(P(0, 0), P(500, 0), 1);
            var meio = Trecho(P(250, 0), P(250, 0), 2);

            void Conferir(TrechoSanitario a, TrechoSanitario b, double esperada, bool colidem)
            {
                foreach (var (x, y) in new[] { (a, b), (b, a) })
                {
                    var pontos = new object[] { x.InicioMm, x.FimMm, y.InicioMm, y.FimMm };
                    Assert.Equal(esperada, (double)distancia.Invoke(null, pontos), 8);
                    Assert.Equal(colidem, (bool)choque.Invoke(null, new object[] { new[] { x, y }, 0 }));
                }
            }

            Conferir(longo, meio, 0, true);
            Conferir(meio, Trecho(P(250, 0), P(250, 0), 3), 0, true);
            Conferir(longo, Trecho(P(520, 0), P(520, 0), 2), 400, true);
            Conferir(longo, Trecho(P(-500, 0), P(-500, 0), 2), 250000, false);
            Conferir(longo, Trecho(P(250, 3, 4), P(250, 3, 4 + 1e-13), 2), 25, true);
        }

        [Fact]
        public void MetodosDeVentilacaoMantemRecusaDeListaNula()
        {
            Assert.Throws<ArgumentNullException>(() => PlanejadorSanitario.ConferirTomadas(null));
            Assert.Throws<ArgumentNullException>(() => PlanejadorSanitario.AoLongoDoRamal(null, 1, default, out _));
        }

        [Fact]
        public void RaloOuCaixaDn100NaoImpedeBaciaVentiladaPelaCaixaMasSegundaBaciaImpede()
        {
            TrechoSanitario Esgoto(Ponto a, Ponto b, double dn, int? id) =>
                Criar<TrechoSanitario>(a, b, dn, 8.0, TipoTrechoSanitario.Esgoto, id);
            TrechoSanitario Ar(Ponto a, int id) =>
                Criar<TrechoSanitario>(a, P(a.X, a.Y, a.Z + 300), 50.0, 8.0, TipoTrechoSanitario.Ventilacao, id);

            var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(200, 300), 50);
            var bacia = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(0, 0, 300), 100);
            var boca = P(700, -300);
            var teCaixa = P(350, 150);
            var teTerceira = P(850, -150);
            var compartilhada = Ar(teCaixa, caixa.Id);
            typeof(TrechoSanitario).GetProperty(nameof(TrechoSanitario.VentilaPecaId)).SetValue(compartilhada, bacia.Id);
            var rede = new List<TrechoSanitario>
            {
                Esgoto(bacia.SaidaMm, P(0, 0), 100, 2), Esgoto(P(0, 0), P(500, 0), 100, 2),
                Esgoto(caixa.SaidaMm, teCaixa, 50, 1), Esgoto(teCaixa, P(500, 0), 50, 1), compartilhada,
                Esgoto(P(500, 0), P(1000, 0), 100, null),
                Esgoto(boca, teTerceira, 100, 3), Esgoto(teTerceira, P(1000, 0), 100, 3), Ar(teTerceira, 3),
                Esgoto(P(1000, 0), P(1500, 0), 100, null)
            };
            var alternativa = Criar<AlternativaSanitaria>("Tê compartilhado", rede, new List<string>());
            string Conferir(TipoPecaSanitaria tipo) => new RetratoAlternativaSanitaria(alternativa,
                new[] { caixa, bacia, new PecaSanitaria(3, tipo, boca, 100) }).ConferenciaDasTomadas;

            Assert.Null(Conferir(TipoPecaSanitaria.RaloSifonado));
            Assert.Null(Conferir(TipoPecaSanitaria.CaixaSifonada));
            string recusa = PlanejadorSanitario.ConferirTomadas(rede);
            Assert.Contains("4.3.19", recusa);
            Assert.Equal(recusa, Conferir(TipoPecaSanitaria.Bacia));
            Assert.Equal(recusa, new RetratoAlternativaSanitaria(alternativa, new[] { caixa, bacia }).ConferenciaDasTomadas);
        }

        private static (PecaSanitaria Pia, DestinoSanitario Gordura) Cozinha()
        {
            var pia = new PecaSanitaria(4, TipoPecaSanitaria.PiaCozinha, P(10000, 10000, 600), 50)
                { DirecaoSaida = P(0, -1) };
            double n = Math.Sqrt(1.0004);
            return (pia, new DestinoSanitario(5, 0, TipoTrechoSanitario.Gordura, P(10000, 9000, 580), P(0, 1 / n, .02 / n), 50));
        }

        // Mesma convenção de ângulos e cotas de tests/regressao/Comparar.cs.
        internal static (PecaSanitaria Caixa, PecaSanitaria Bacia, DestinoSanitario Esgoto) Banheiro(
            double grausCaixa, double bx, double by, double bz, double dx, double dy, double dz, double grausDestino)
        {
            double ac = grausCaixa * Math.PI / 180, ad = grausDestino * Math.PI / 180;
            var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(0, 0), 50)
                { DirecaoSaida = P(Math.Cos(ac), Math.Sin(ac)) };
            var bacia = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(bx, by, bz), 100) { DirecaoSaida = P(0, 0, -1) };
            var esgoto = new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, P(dx, dy, dz),
                P(Math.Cos(ad) * .99995, Math.Sin(ad) * .99995, .0099995), 100);
            return (caixa, bacia, esgoto);
        }

        [Theory]
        [InlineData(135, -527.179, 715.12, 367.559, 921.057, 1410.513, -47.903, 225)]
        [InlineData(270, 183.609, -857.945, 316.05, -424.792, 291.042, -142.611, 270)]
        [InlineData(180, -498.219, -509.51, 312.222, -684.764, 176.926, -30.243, 270)]
        public void CozinhaIndependentePreservaTodasAsAlternativasAntecipadasEDaBocaDoBanheiro(
            double grausCaixa, double bx, double by, double bz, double dx, double dy, double dz, double grausDestino)
        {
            var (caixa, bacia, esgoto) = Banheiro(grausCaixa, bx, by, bz, dx, dy, dz, grausDestino);
            var (pia, gordura) = Cozinha();
            var isoladas = PlanejadorSanitario.Gerar(new[] { caixa, bacia }, new[] { esgoto });
            Assert.NotEmpty(isoladas);
            var pecas = new[] { caixa, bacia, pia };
            var destinos = new[] { esgoto, gordura };
            var combinadas = PlanejadorSanitario.Gerar(pecas, destinos);
            Assert.Equal(isoladas.Select(o => o.Nome), combinadas.Select(o => o.Nome));
            for (int i = 0; i < combinadas.Count; i++)
            {
                var opcao = combinadas[i];
                var banheiro = opcao.Trechos.Where(t => t.Tipo != TipoTrechoSanitario.Gordura && t.PecaId != pia.Id);
                Assert.Equal(isoladas[i].Trechos.Select(Geometria), banheiro.Select(Geometria));
                Assert.Equal(destinos, opcao.DestinosAtendidos);
                var retrato = new RetratoAlternativaSanitaria(opcao, pecas);
                Assert.Empty(retrato.PendenciasDaTopologia);
                Assert.Null(retrato.ConferenciaDasTomadas);
            }
        }

        private static (Ponto, Ponto, TipoTrechoSanitario, int?, double, int?) Geometria(TrechoSanitario t) =>
            (t.InicioMm, t.FimMm, t.Tipo, t.PecaId, t.DnMm, t.VentilaPecaId);

        [Fact]
        public void CozinhaELavanderiaIndependentesMantemAsDezoitoOpcoesDoBanheiro()
        {
            var (caixa, bacia, esgoto) = Banheiro(180, -498.219, -509.51, 312.222, -684.764, 176.926, -30.243, 270);
            var (pia, gordura) = Cozinha();
            var tanque = new PecaSanitaria(6, TipoPecaSanitaria.Tanque, P(5000, 10000, 600), 50)
                { DirecaoSaida = P(0, -1) };
            var servico = new DestinoSanitario(7, 0, TipoTrechoSanitario.Servico, P(5000, 9000, 580), gordura.DirecaoExterna, 50);
            var pecas = new[] { tanque, bacia, pia, caixa };
            var opcoes = PlanejadorSanitario.Gerar(pecas, new[] { servico, gordura, esgoto });
            Assert.Equal(18, opcoes.Count);
            foreach (var opcao in opcoes)
            {
                Assert.Equal(new[] { esgoto, gordura, servico }, opcao.DestinosAtendidos);
                foreach (var d in opcao.DestinosAtendidos)
                    Assert.Contains(opcao.Trechos, t => t.Tipo == d.Rede && t.FimMm.Equals(d.PontoMm));
                Assert.Equal(opcao.Pendencias.Distinct().Count(), opcao.Pendencias.Count);
                var retrato = new RetratoAlternativaSanitaria(opcao, pecas);
                Assert.Empty(retrato.PendenciasDaTopologia);
                Assert.Null(retrato.ConferenciaDasTomadas);
            }
        }

        [Fact]
        public void DesenhoDoProjetistaSemQuedaComCozinhaAtendidaPreservaDestinosSelecionadosEAtendidos()
        {
            double d = 336 * Math.Sqrt(.5), n = Math.Sqrt(1.0001);
            double queda = (130 + 336 - 98.3) * .02 + 98.3 * .01 * Math.Sqrt(.5) + .625 - 2.65;
            var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(-62.5 - d, 130 + d), 50)
                { DirecaoSaida = P(0, -1) };
            var bacia = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(-509.5, 0, 350), 100) { DirecaoSaida = P(0, 0, -1) };
            var esgoto = new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, P(0, 0, -queda), P(-1 / n, 0, .01 / n), 100);
            var (pia, gordura) = Cozinha();
            var opcoes = PlanejadorSanitario.Gerar(new[] { bacia, caixa, pia }, new[] { gordura, esgoto });
            var desenho = Assert.Single(opcoes, o => o.DestinoSemQueda != null);
            Assert.Same(esgoto, desenho.DestinoSemQueda);
            Assert.Equal(2.65, desenho.QuedaFaltanteMm, 6);
            Assert.Equal(new[] { gordura }, desenho.DestinosAtendidos);
            Assert.Equal(new[] { esgoto, gordura }, desenho.DestinosSelecionados);
            Assert.Equal(desenho.AvisoDeQueda, desenho.Pendencias[0]);
        }
    }

    // Medido depois dos outros testes, sozinho: ao lado deles, o relógio conta também a fila do processador.
    [Collection(ImplantacoesEmParaleloTests.Sozinho)]
    public sealed class TempoDoRoteamentoObliquoTests
    {
        [Fact]
        public void RoteamentoObliquoComJuncaoAntecipadaMantemAlternativasEOrcamentoDeTempo()
        {
            // varredura3d-1:108.880331152mm/45
            var (caixa, bacia, esgoto) = CorrecoesAlgoritmicasSanitarioTests.Banheiro(180, -498.219, -509.51, 312.222, -684.764, 176.926, -30.243, 270);
            var pecas = new[] { caixa, bacia };
            var destinos = new[] { esgoto };
            PlanejadorSanitario.Gerar(pecas, destinos);
            var tempo = Stopwatch.StartNew();
            var opcoes = PlanejadorSanitario.Gerar(pecas, destinos);
            tempo.Stop();

            Assert.Equal(18, opcoes.Count);
            Assert.All(opcoes, o => Assert.Empty(TopologiaConexoesSanitarias.Analisar(o.Trechos).Pendencias));
            Assert.True(tempo.ElapsedMilliseconds < 4000, $"Roteamento oblíquo em {tempo.ElapsedMilliseconds} ms.");
        }
    }
}
