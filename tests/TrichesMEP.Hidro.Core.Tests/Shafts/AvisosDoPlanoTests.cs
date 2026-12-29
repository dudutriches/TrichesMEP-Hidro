using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Os avisos do plano: uma frase por assunto, e o que deixa uma origem sem saída vem primeiro.</summary>
    public sealed class AvisosDoPlanoTests
    {
        private const string SemVigaDoTeto = " · Nenhuma viga do teto lida: as rotas não foram conferidas contra vigas. Se o prédio tem vigas, " +
            "confira o vínculo da estrutura.";

        [Fact]
        public void OMesmoAvisoEmVariosPavimentosViraUmaFraseSo()
        {
            var avisos = Planejar(Pedido(Torre(Terreo))).Plano.Pendencias;
            Assert.Contains("Térreo, Primeiro e Tipo 2" + SemVigaDoTeto, avisos);
            Assert.Single(avisos, a => a.Contains("Nenhuma viga do teto"));
            Assert.StartsWith("Primeiro e Tipo 2 · ", Assert.Single(avisos, a => a.Contains("Nenhuma viga do piso")));
            // Num pavimento só, o texto é o de antes.
            Assert.Contains("Tipo 2" + SemVigaDoTeto, Planejar(Pedido(Torre())).Plano.Pendencias);
        }

        /// <summary>A conta e os nomes mudam de um pavimento para outro: a frase não se repete, e nenhum nome some.</summary>
        [Fact]
        public void OAvisoComNomesDiferentesTambemVaiNumaFraseSo()
        {
            Prisma Suposta(int id, double x0) => Elemento(CategoriaDoPrisma.LajeSuposta, id, x0, 0, 10000, 8000, -150, 0);
            var avisos = Planejar(Pedido(Torre(Terreo).Com(Primeiro, Suposta(1, 0), Suposta(2, 9000)).Com(Tipo2, Suposta(1, 0)))).Plano.Pendencias;
            Assert.Equal("Pisos que podem não ser laje, contados como laje por falta de outra no lugar: 2 (Laje 1 (EST), Laje 2 (EST)) em Térreo, " +
                "2 (Laje 1 (EST), Laje 2 (EST)) em Primeiro e 1 (Laje 1 (EST)) em Tipo 2. Confira neles o fundo da laje e o contorno. " +
                "Se são lajes de 70 mm ou mais, marque-os como estruturais no modelo de origem.",
                Assert.Single(avisos, a => a.Contains("podem não ser laje")));
        }

        [Fact]
        public void SemCombinacaoEPrumadaPresaVemAntesDosOutros()
        {
            // Cada tubo desce por uma abertura da escada, e nenhum desvio sai dela.
            var tubos = Planejar(Pedido(Torre(Terreo))).Locais.Where(l => !l.Lugar.SegundaLinha).SelectMany(l => l.Descida.Tubos);
            var escada = new Prisma("Escada 77 (EST)", CategoriaDoPrisma.Escada, new RegiaoEmPlanta(
                PredioFicticio.Retangulo(-1000, -1000, 11000, 9000), tubos.Select(t => PredioFicticio.Retangulo(
                    t.Centro.X - 80, t.Centro.Y - 80, t.Centro.X + 80, t.Centro.Y + 80)).ToArray()), -700, -150);
            var plano = Planejar(Pedido(Torre(Terreo).Com(Primeiro, escada).Com(Tipo2, escada).Com(Tipo3, escada))).Plano;
            Assert.Equal(plano.Impedimentos, plano.Pendencias.Take(plano.Impedimentos.Count));
            Assert.Equal("Sem combinação até a saída para Chuveiro 1, Chuveiro 2 e Chuveiro 3.", plano.Impedimentos[0]);
            Assert.StartsWith("Térreo, Primeiro e Tipo 2 · Prumada presa", plano.Impedimentos[1]);
            Assert.DoesNotContain(plano.Pendencias.Except(plano.Impedimentos), a => a.Contains("Prumada presa"));
            Assert.Contains(plano.Pendencias.Except(plano.Impedimentos), a => a.Contains("pé-direito de 2,50 m"));
            Assert.Empty(Planejar(Pedido(Torre())).Plano.Impedimentos);
        }
    }
}
