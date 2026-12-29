using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Esgoto e serviço, um atrás do outro. Pelo caminho mais curto, o de trás passa pela prumada do da frente.</summary>
    public sealed class VoltaNoOutroTuboTests
    {
        private static readonly Ponto DeTras = new Ponto(1375, 2490, 0), DaFrente = new Ponto(1375, 2330, 0);
        private static readonly Prisma Cruza = Elemento(CategoriaDoPrisma.ParedeLeve, 22, 1100, 1000, 1453.2, 1150, 0, 2850);
        private static readonly Prisma Serve = Elemento(CategoriaDoPrisma.ParedeLeve, 23, 3300, 3300, 3653.2, 3450, 0, 2850);

        private static PredioEmTorre Torre(params Prisma[] paredes) => Padrao().So(Tipo2, paredes.Append(Laje()).ToArray());

        private static OpcaoDeTransicao Planejar(PredioEmTorre torre)
        {
            var origem = OrigemParada.De(torre.Caminho(Tipo2), 1, DeTras, 1, new TuboDaDescida(RedeDaPrumada.Servico, 100, 101.6, DaFrente));
            return OrigemParada.Planejar(new[] { origem }).Para(origem);
        }

        [Fact]
        public void QuandoOsTubosSeCruzamEmTodosOsLugaresUmDaAVoltaNoOutro()
        {
            var proposta = Planejar(Torre(Cruza));
            Assert.NotNull(proposta);
            Assert.False(proposta.Simulacao.TemInterferenciaInterna);
            var eixos = proposta.Simulacao.Eixos;
            Assert.Equal(2, eixos.Count);
            foreach (var eixo in eixos)
                Assert.True(eixo.QuedaMm >= eixo.PercursoMm * eixo.Prumada.DeclividadePercentual / 100 - 1);
            var doDeTras = eixos.Single(e => e.Prumada.Rede == RedeDaPrumada.Esgoto);
            Assert.Contains(doDeTras.Pontos, p => Math.Abs(p.X - DaFrente.X) > 101.6 && p.Y > DaFrente.Y - 101.6);
        }

        [Fact]
        public void OEstudoDoAndarRepeteAVoltaDoPlano()
        {
            var proposta = Planejar(Torre(Cruza));
            var caminho = proposta.Local.Descida.Caminho;
            var estudo = TubosDaTransicao.DoPlano(proposta).Analisar(new PedidoDeAnalise(caminho.Analisado.Pavimento, null,
                new AlturasInformadas(2500, null, false, false), null, proposta.Prumadas, DimensoesDoShaft.Sugerir(proposta.Prumadas), 80,
                Array.Empty<RegiaoEmPlanta>(), Array.Empty<RegiaoEmPlanta>(), Array.Empty<RegiaoEmPlanta>(), Array.Empty<ShaftExistente>(),
                Array.Empty<Ponto>(), Array.Empty<string>(), descida: caminho), null, default);
            Assert.False(estudo.Locais.First().Simulacao.TemInterferenciaInterna);
            Assert.StartsWith("Posição planejada na primeira linha.", estudo.Avisos.First());
        }

        /// <summary>O contorno levaria a um lugar mais perto. Ele só vale quando nenhum lugar serve sem isso.</summary>
        [Fact]
        public void ComUmLugarEmQueNaoSeCruzamNinguemDaAVolta()
        {
            var sozinho = Planejar(Torre(Serve));
            var comOutro = Planejar(Torre(Cruza, Serve));
            Assert.True(Planejar(Torre(Cruza)).Local.ComprimentoMm < sozinho.Local.ComprimentoMm);
            Assert.Equal(sozinho.Local.Local.Centro, comOutro.Local.Local.Centro);
            Assert.Equal(sozinho.Simulacao.Eixos.SelectMany(e => e.Pontos), comOutro.Simulacao.Eixos.SelectMany(e => e.Pontos));
        }
    }
}
