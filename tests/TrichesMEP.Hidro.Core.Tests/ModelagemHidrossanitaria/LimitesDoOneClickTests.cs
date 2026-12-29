using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    /// <summary>Limites da NBR 8160:1999, do dono e da geometria que nenhum teste protegia: mudar o número não derrubava a suíte.</summary>
    public sealed class LimitesDoOneClickTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);

        // Tabela 3: chuveiro 2 em residência e 4 coletivo; lavatório 1 em residência e 2 de uso geral. Sem a carga informada, vale a maior.
        [Theory]
        [InlineData(TipoPecaSanitaria.Chuveiro, null, 4)]
        [InlineData(TipoPecaSanitaria.Chuveiro, 2d, 2)]
        [InlineData(TipoPecaSanitaria.Lavatorio, null, 2)]
        [InlineData(TipoPecaSanitaria.Lavatorio, 1d, 1)]
        public void SemCargaInformadaValeAMaiorDaTabela3(TipoPecaSanitaria tipo, double? informada, double esperada)
        {
            var ramais = PlanejadorSanitario.Gerar(new[]
            {
                new PecaSanitaria(1, TipoPecaSanitaria.Bacia, P(-1000, -450, 300), 100) { DirecaoSaida = P(0, 0, -1) },
                new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, P(90, -150, -100), 50)
                {
                    DirecaoSaida = P(0, -1), DiametroCorpoMm = 200, FechoHidricoMm = 50,
                    Entradas = new[] { new EntradaCaixaSanitaria(P(0, 0), 40) { Direcao = P(0, 1) } }
                },
                new PecaSanitaria(3, tipo, P(0, 1000, 30), 40) { DirecaoSaida = P(0, -1), UhcInformada = informada }
            }).SelectMany(o => o.Trechos).Where(t => t.PecaId == 3).ToArray();
            Assert.NotEmpty(ramais);
            Assert.All(ramais, t => Assert.Equal(esperada, t.Uhc, 9));
        }

        // Tabela 8, grupo com bacia: até 17 UHC em DN 50, de 18 a 60 em DN 75. Acima disso a tabela não tem DN.
        [Theory]
        [InlineData(17, 50)]
        [InlineData(18, 75)]
        [InlineData(60, 75)]
        public void VentilacaoComBaciaSegueATabela8(double uhc, int dn)
        {
            var ventilacao = ComBaciaDe(uhc).SelectMany(o => o.Trechos)
                .Where(t => t.PecaId == 1 && t.Tipo == TipoTrechoSanitario.Ventilacao).ToArray();
            Assert.NotEmpty(ventilacao);
            Assert.All(ventilacao, t => Assert.Equal(dn, t.DnMm, 9));
        }

        [Fact]
        public void BaciaAcimaDe60UhcSaiDaTabela8() =>
            Assert.Contains("fora da faixa da tabela 8", Assert.Throws<ArgumentException>(() => ComBaciaDe(61)).Message);

        private static IReadOnlyList<AlternativaSanitaria> ComBaciaDe(double uhc) => PlanejadorSanitario.Gerar(new[]
        {
            new PecaSanitaria(1, TipoPecaSanitaria.Bacia, P(0, 0), 100) { DirecaoSaida = P(0, 0, -1), UhcInformada = uhc },
            new PecaSanitaria(2, TipoPecaSanitaria.Lavatorio, P(1500, 0), 40) { DirecaoSaida = P(0, 0, -1) }
        });

        // Dois ramais DN 40 retos e paralelos até a caixa. Os tubos se encostam com os eixos a 40 mm, a soma dos dois raios.
        [Theory]
        [InlineData(41, true)]
        [InlineData(39, false)]
        public void RamaisParalelosNaoSeInterpenetram(double afastamentoMm, bool aceita)
        {
            PecaSanitaria Ralo(int id, double x) => new PecaSanitaria(id, TipoPecaSanitaria.RaloSeco, P(x, 1000, 30), 40) { DirecaoSaida = P(0, -1) };
            EntradaCaixaSanitaria Entrada(double x) => new EntradaCaixaSanitaria(P(x, 0), 40) { Direcao = P(0, 1) };
            var pecas = new[]
            {
                new PecaSanitaria(1, TipoPecaSanitaria.Bacia, P(-1000, -450, 300), 100) { DirecaoSaida = P(0, 0, -1) },
                new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, P(20, -150, -100), 50)
                {
                    DirecaoSaida = P(0, -1), DiametroCorpoMm = 200, FechoHidricoMm = 50, GiroDeCaixaBloqueado = true,
                    Entradas = new[] { Entrada(0), Entrada(afastamentoMm) }
                },
                Ralo(3, 0), Ralo(4, afastamentoMm)
            };
            if (aceita) Assert.NotEmpty(PlanejadorSanitario.Gerar(pecas));
            else Assert.Contains("sem interferir entre si", Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(pecas)).Message);
        }

        // Junção na boca do coletor: 466 mm de ramal da caixa, num caminho só. O teto de 5% é do dono: "nunca acima de 5%", em 17/11/2026.
        [Theory]
        [InlineData(4.9, true)]
        [InlineData(5.1, false)]
        public void JuncaoNaBocaAceitaACaixaAteCincoPorCento(double declividade, bool aceita)
        {
            double d = 336 * Math.Sqrt(.5), n = Math.Sqrt(1.0001), queda = .625 + declividade / 100 * (130 + 336);
            var destino = new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, P(0, 0, -queda), P(-1 / n, 0, .01 / n), 100);
            var pecas = new[]
            {
                new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(-62.5 - d, 130 + d), 50) { DirecaoSaida = P(0, -1) },
                new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(-509.5, 0, 350), 100) { DirecaoSaida = P(0, 0, -1) }
            };
            if (aceita)
                Assert.Contains(PlanejadorSanitario.Gerar(pecas, new[] { destino }), o => o.Nome.StartsWith("Junção na boca do coletor", StringComparison.Ordinal));
            else // nenhuma outra rota cabe em 466 mm com essa sobra de queda
                Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(pecas, new[] { destino }));
        }
    }
}
