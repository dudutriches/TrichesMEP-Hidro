using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class TomadaDeVentilacaoTests
    {
        private const TipoTrechoSanitario Esgoto = TipoTrechoSanitario.Esgoto, Ar = TipoTrechoSanitario.Ventilacao;
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);
        private static TrechoSanitario T(Ponto a, Ponto b, double dn, TipoTrechoSanitario tipo, int? peca) =>
            (TrechoSanitario)typeof(TrechoSanitario).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)
                .Single().Invoke(new object[] { a, b, dn, 6.0, tipo, peca });

        // Pelo menos 2 DN da boca (NBR 8160, 4.3.16 b4) e no máximo a tabela 1, limite adotado, pelo DN do ramal de descarga.
        [Theory]
        [InlineData(40, 80, true)]
        [InlineData(40, 79.99, false)]
        [InlineData(40, 1000, true)]
        [InlineData(40, 1000.01, false)]
        [InlineData(50, 100, true)]
        [InlineData(50, 99.99, false)]
        [InlineData(50, 1200, true)]
        [InlineData(50, 1200.01, false)]
        [InlineData(75, 150, true)]
        [InlineData(75, 149.99, false)]
        [InlineData(75, 1800, true)]
        [InlineData(75, 1800.01, false)]
        [InlineData(100, 200, true)]
        [InlineData(100, 199.99, false)]
        [InlineData(100, 2400, true)]
        [InlineData(100, 2400.01, false)]
        public void ConfereODobroDoDnEATabela1NoLimite(int dn, double aoLongo, bool atende)
        {
            string motivo = PlanejadorSanitario.ConferirTomada(7, dn, aoLongo);
            if (atende) { Assert.Null(motivo); return; }
            int maximo = new Dictionary<int, int> { [40] = 1000, [50] = 1200, [75] = 1800, [100] = 2400 }[dn];
            Assert.StartsWith("Peça 7: a tomada de ventilação fica a", motivo);
            Assert.Contains($"No ramal DN {dn}, a NBR 8160 pede pelo menos {2 * dn} mm (2 DN), e o máximo adotado é {maximo} mm (tabela 1).", motivo);
        }

        // A mensagem final cita a recusa da tomada uma vez só; sem recusa, nada muda. Pelo planejador, ela só se repetiria
        // se uma tentativa comum caísse apenas pela regra e o destino não desse motivo.
        [Theory]
        [InlineData("Sem rota.", null, "Sem rota.")]
        [InlineData("Lado A — Peça 1: perto.", "Peça 1: perto.", "Lado A — Peça 1: perto.")]
        [InlineData("Sem rota.", "Peça 1: perto.", "Sem rota. Também foram descartadas rotas pela distância da tomada de ventilação. Peça 1: perto.")]
        public void MensagemFinalCitaARecusaDaTomadaUmaVez(string mensagem, string recusa, string esperada) =>
            Assert.Equal(esperada, (string)typeof(PlanejadorSanitario).GetMethod("ComRecusaDaTomada", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { mensagem, recusa }));

        [Theory]
        [InlineData(60)]
        [InlineData(150)]
        public void DnForaDaTabela1NaoPassa(double dn) =>
            Assert.Contains("não consta da tabela 1", PlanejadorSanitario.ConferirTomada(7, dn, 3 * dn));

        // Bacia: niple de 40 mm, joelho e tomada na diagonal; espera em dois trechos e uma tomada de circuito no coletor.
        private static List<TrechoSanitario> Bacia(double diagonal, out Ponto tomada)
        {
            double c = diagonal / Math.Sqrt(2);
            var joelho = P(0, 0, 260);
            tomada = P(c, 0, 260 - c);
            var cotovelo = P(c, 250, 510 - c);
            var circuito = P(700, 0, -3);
            return new List<TrechoSanitario>
            {
                T(P(0, 0, 300), joelho, 100, Esgoto, 1), T(joelho, tomada, 100, Esgoto, 1), T(tomada, P(400, 0, 0), 100, Esgoto, null),
                T(P(400, 0, 0), circuito, 100, Esgoto, null), T(circuito, P(1000, 0, -6), 100, Esgoto, null),
                T(tomada, cotovelo, 50, Ar, 1), T(cotovelo, P(c, 250, 900), 50, Ar, 1), T(circuito, P(700, 0, 400), 100, Ar, null)
            };
        }

        [Fact]
        public void MedeDaBocaAoNoPeloTuboEIgnoraAContinuacaoDaEsperaEOCircuito()
        {
            var rede = Bacia(160, out var tomada);
            Assert.Null(PlanejadorSanitario.ConferirTomadas(rede));
            // A ordem dos trechos não muda o início do ramal, que é a boca da peça.
            rede.Reverse();
            Assert.Null(PlanejadorSanitario.ConferirTomadas(rede));
            Assert.InRange(PlanejadorSanitario.AoLongoDoRamal(rede, 1, tomada, out double dn).Value, 199.999, 200.001);
            Assert.Equal(100, dn);
        }

        [Fact]
        public void GeometriaAntigaDaBaciaSobreOColetorRecusaOs175Milimetros()
        {
            // A rota "bacia sobre o coletor" antiga: 0,4 DN de niple e 1,35 DN de diagonal.
            string motivo = PlanejadorSanitario.ConferirTomadas(Bacia(135, out _));
            Assert.Equal("Peça 1: a tomada de ventilação fica a 175 mm da saída, ao longo do tubo. " +
                "No ramal DN 100, a NBR 8160 pede pelo menos 200 mm (2 DN), e o máximo adotado é 2400 mm (tabela 1).", motivo);
        }

        [Fact]
        public void TomadaNoMeioDeUmTrechoMedeSoAteEla()
        {
            // Caixa com a boca horizontal a 2%: um único tubo e a espera saindo do meio dele.
            var meio = P(150, 0, -3);
            var rede = new List<TrechoSanitario> { T(P(0, 0, 0), P(300, 0, -6), 50, Esgoto, 4), T(meio, P(150, 0, 400), 50, Ar, 4) };
            Assert.InRange(PlanejadorSanitario.AoLongoDoRamal(rede, 4, meio, out _).Value, 150.02, 150.04);
            Assert.Null(PlanejadorSanitario.ConferirTomadas(rede));
            var perto = P(40, 0, -.8);
            rede.Add(T(perto, P(40, 0, 400), 50, Ar, 4));
            Assert.Contains("fica a 40,01 mm da saída", PlanejadorSanitario.ConferirTomadas(rede));
        }

        [Fact]
        public void TomadaForaDoRamalDaPecaNaoPassa()
        {
            var rede = Bacia(160, out _);
            rede.Add(T(P(0, 900, 0), P(0, 900, 400), 50, Ar, 1));
            Assert.Equal("Peça 1: a tomada de ventilação não está no ramal de descarga da peça.", PlanejadorSanitario.ConferirTomadas(rede));
            Assert.Null(PlanejadorSanitario.AoLongoDoRamal(rede, 1, P(0, 900, 0), out _));
        }
    }
}
