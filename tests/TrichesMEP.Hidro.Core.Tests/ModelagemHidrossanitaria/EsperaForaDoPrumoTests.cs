using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    /// <summary>A boca vertical a poucos décimos de grau do prumo, na espera ou na saída da peça, dá o mesmo traçado da boca no prumo exato. O
    /// limite é o da luva do Revit, 0,81°, o mesmo das outras bocas.</summary>
    public sealed class EsperaForaDoPrumoTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);

        // Nenhum destes rumos é múltiplo de 45°. Assim, um desvio lido como rumo do ramal muda o traçado.
        private static readonly double[] Azimutes = { 20, 110, 200, 290 };

        // A direção vertical, para cima ou para baixo, girada em graus para o azimute.
        private static Ponto Prumo(int sentido, double graus, double azimute)
        {
            double r = graus * Math.PI / 180, a = azimute * Math.PI / 180;
            return P(Math.Sin(r) * Math.Cos(a), Math.Sin(r) * Math.Sin(a), sentido * Math.Cos(r));
        }

        private static string[] Opcoes(IReadOnlyList<PecaSanitaria> pecas, params DestinoSanitario[] destinos)
        {
            string T(Ponto p) => $"({p.X:0.###} {p.Y:0.###} {p.Z:0.###})";
            return PlanejadorSanitario.Gerar(pecas, destinos).Select(o => o.Nome + ": " +
                string.Join(" ", o.Trechos.Select(t => $"{t.PecaId} {t.Tipo} DN {t.DnMm} {T(t.InicioMm)}{T(t.FimMm)}"))).ToArray();
        }

        private static string[] NaEspera(double graus, double azimute) => Opcoes(new[]
        {
            new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(0, 0, -330), 50) { DirecaoSaida = P(0, -1) },
            new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(285, -1508, 0), 100) { DirecaoSaida = P(0, 0, -1) }
        }, new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, P(-640, -1720, -900), Prumo(1, graus, azimute), 100));

        // Num pedaço de tubo de 150 mm, 0,1° são 0,26 mm entre as pontas.
        [Theory]
        [InlineData(0.05)]
        [InlineData(0.1)]
        [InlineData(0.3)]
        [InlineData(0.8)]
        public void EsperaVerticalForaDoPrumoRecebeAMesmaQuedaVertical(double graus)
        {
            var noPrumo = NaEspera(0, 0);
            Assert.NotEmpty(noPrumo);
            foreach (double azimute in Azimutes) Assert.Equal(noPrumo, NaEspera(graus, azimute));
        }

        [Fact]
        public void EsperaAlemDoLimiteDaLuvaContinuaRecusada() =>
            Assert.Contains("a orientação da boca", Assert.Throws<ArgumentException>(() => NaEspera(1, 0)).Message);

        // A saída da peça para baixo: na bateria, na bateria com a sobra que desce no prumo, na rede de gordura, na entrada da caixa e na bacia
        // que divide o ramal com a caixa.
        private static string[] NaSaida(string cena, Ponto saida)
        {
            PecaSanitaria Peca(int id, TipoPecaSanitaria tipo, Ponto p, double dn) => new PecaSanitaria(id, tipo, p, dn) { DirecaoSaida = saida };
            switch (cena)
            {
                case "bateria":
                    return Opcoes(new[] { Peca(1, TipoPecaSanitaria.Bacia, P(0, 0), 100), Peca(2, TipoPecaSanitaria.Lavatorio, P(1500, 400), 40) });
                case "bateria com sobra":
                    return Opcoes(new[] { Peca(1, TipoPecaSanitaria.Bacia, P(0, 0), 100), Peca(2, TipoPecaSanitaria.Lavatorio, P(1500, 400, 90), 40) });
                case "gordura":
                    return Opcoes(new[] { Peca(1, TipoPecaSanitaria.PiaCozinha, P(0, 0), 50), Peca(2, TipoPecaSanitaria.PiaCozinha, P(1500, 400), 50) });
                case "entrada da caixa":
                    return Opcoes(new[]
                    {
                        new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(0, 0, -330), 50)
                        {
                            DirecaoSaida = P(0, -1), DiametroCorpoMm = 150, FechoHidricoMm = 50,
                            Entradas = new[] { new EntradaCaixaSanitaria(P(0, 180, -300), 40) { Direcao = P(0, 1) } }
                        },
                        new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(285, -1508, 0), 100) { DirecaoSaida = P(0, 0, -1) },
                        Peca(3, TipoPecaSanitaria.Lavatorio, P(0, 1000, -200), 40)
                    });
                case "bacia com a caixa":
                    return Opcoes(new[]
                    {
                        new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(0, 0, -330), 50) { DirecaoSaida = P(0, -1) },
                        Peca(2, TipoPecaSanitaria.Bacia, P(285, -1508, 0), 100)
                    });
                case "junção na boca do coletor":
                    double d = 336 * Math.Sqrt(.5), n = Math.Sqrt(1.0001);
                    return Opcoes(new[]
                    {
                        new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(-62.5 - d, 130 + d), 50) { DirecaoSaida = P(0, -1) },
                        Peca(2, TipoPecaSanitaria.Bacia, P(-509.5, 0, 350), 100)
                    }, new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, P(0, 0, -10), P(-1 / n, 0, .01 / n), 100));
                default: throw new ArgumentOutOfRangeException(nameof(cena));
            }
        }

        [Theory]
        [InlineData("bateria")]
        [InlineData("bateria com sobra")]
        [InlineData("gordura")]
        [InlineData("entrada da caixa")]
        [InlineData("bacia com a caixa")]
        [InlineData("junção na boca do coletor")]
        public void SaidaVerticalForaDoPrumoDaOMesmoTracado(string cena)
        {
            var noPrumo = NaSaida(cena, Prumo(-1, 0, 0));
            Assert.NotEmpty(noPrumo);
            foreach (double graus in new[] { 0.05, 0.1, 0.3, 0.8, 0.81 })
                foreach (double azimute in Azimutes) Assert.Equal(noPrumo, NaSaida(cena, Prumo(-1, graus, azimute)));
        }

        [Fact]
        public void BaciaAlemDoLimiteDaLuvaNaoTemAJuncaoNaBoca() =>
            Assert.Throws<ArgumentException>(() => NaSaida("junção na boca do coletor", Prumo(-1, 0.82, 0)));

        // A um grau, a luva não une mais os dois tubos, e a saída volta a ser inclinada: o traçado gasta um trecho para acertar o rumo dela.
        [Fact]
        public void SaidaAlemDoLimiteDaLuvaContinuaInclinada() =>
            Assert.NotEqual(NaSaida("bateria", Prumo(-1, 0, 0)), NaSaida("bateria", Prumo(-1, 1, 0)));
    }
}
