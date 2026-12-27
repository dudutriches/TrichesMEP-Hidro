using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Arquitetura e estrutura no mesmo vínculo. O prédio é o fictício, mas os pisos passam pela tabela do papel, com o
    /// que o modelo diz de cada um e com a espessura dele, como no leitor do Revit.</summary>
    public sealed class FonteMistaTests
    {
        private static IEnumerable<Prisma> Piso(string id, bool? estrutural, RegiaoEmPlanta regiao, double fundoMm, double topoMm) =>
            RegrasDaLeitura.Categorias(PapelDaFonte.ArqEEst, TipoLido.Piso, estrutural, topoMm - fundoMm).Select(categoria =>
                new Prisma(RegrasDaLeitura.Referencia(categoria, id, 1, null), categoria, regiao, fundoMm, topoMm));

        private static RegiaoEmPlanta Planta(double oesteMm, double lesteMm) =>
            new RegiaoEmPlanta(PredioFicticio.Retangulo(oesteMm, 0, lesteMm, 8000));

        private static PavimentoLido Com(params IEnumerable<Prisma>[] pisos) => new PavimentoLido(0, 3150,
            PredioFicticio.Padrao().Elementos.Where(e => e.Categoria == CategoriaDoPrisma.Forro || e.Categoria == CategoriaDoPrisma.Pilar)
                .Concat(pisos.SelectMany(prismas => prismas)).ToList());

        private static double FundoDaLajeMm(PavimentoLido pavimento, double x, double y) =>
            new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma).FundoDaLaje(new Ponto(x, y, 0)).ValorMm;

        /// <summary>O Revit exporta todo piso de arquitetura como não estrutural, a laje também.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(null)]
        public void VinculoSemNenhumPisoEstruturalAindaTemLaje(bool? estrutural)
        {
            PavimentoLido pavimento = Com(Piso("200", estrutural, Planta(0, 10000), -150, 0),
                Piso("201", estrutural, Planta(0, 10000), 3000, 3150));
            Assert.Equal(3000, Assert.Single(pavimento.LajesDoTeto).FundoMm);
            Assert.Equal(-150, Assert.Single(pavimento.LajesDoPiso).FundoMm);

            var prumadas = new[] { new PrumadaDeEntrada("A", RedeDaPrumada.Esgoto, new Ponto(4000, 1000, 0), 100, null, null) };
            ResultadoDaAnalise resultado = AnaliseDeShafts.Executar(new PedidoDeAnalise(pavimento, null, AlturasInformadas.Nenhuma, null,
                prumadas, DimensoesDoShaft.Sugerir(prumadas), AnaliseDeShafts.DescidaPadraoMm, new RegiaoEmPlanta[0],
                new RegiaoEmPlanta[0], new RegiaoEmPlanta[0], new ShaftExistente[0], new Ponto[0], new string[0]), null,
                CancellationToken.None);
            Assert.Contains(resultado.Locais, local => local.Viavel);
            Assert.Contains(resultado.Pendencias, p => p.Contains(": 2 (Laje 201, Laje 200)"));
        }

        /// <summary>Há vínculo que declara uma laje e nega todas as outras: sem elas, o tubo subiria à altura da vizinha.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(null)]
        public void UmaLajeDeclaradaNaoEscondeAsOutras(bool? asOutras)
        {
            PavimentoLido pavimento = Com(Piso("201", true, Planta(0, 4000), 3000, 3150),
                Piso("203", asOutras, Planta(4000, 10000), 2800, 2950));
            Assert.Equal(2800, FundoDaLajeMm(pavimento, 4900, 4000));
        }

        /// <summary>Lido como laje, o contrapiso sobre a abertura daria ao tubo mais 150 mm do que há até a laje vizinha.</summary>
        [Theory]
        [InlineData(null, 50)]
        [InlineData(null, 80)]
        [InlineData(false, 50)]
        [InlineData(false, 80)]
        public void ContrapisoSobreAAberturaNaoMudaOFundoDaLaje(bool? estrutural, double espessuraMm)
        {
            PavimentoLido pavimento = Com(Piso("201", true, PredioFicticio.LajeComFuro(1800).Regiao, 3000, 3150),
                Piso("202", estrutural, Planta(0, 10500), 3150, 3150 + espessuraMm));
            Assert.Equal(3000, FundoDaLajeMm(pavimento, 1900, 1900));
            Assert.False(pavimento.SobOTeto(new Ponto(10300, 4000, 0))); // nem aumenta o edifício
        }

        /// <summary>A capa fina que o modelo diz ser estrutural não some: sem laje no lugar, ela conta, e o usuário confere.</summary>
        [Theory]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(null, false)]
        public void PisoFinoSoContaComoLajeSeOModeloDisser(bool? estrutural, bool conta)
        {
            PavimentoLido pavimento = Com(Piso("201", estrutural, Planta(0, 10000), 3000, 3050));
            Assert.Equal(conta, pavimento.LajesDoTeto.Any());
        }
    }
}
