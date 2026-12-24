using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Um pavimento no nível 12000, com o piso acabado em 12030 e o fundo da laje em 14850. A laje tem um furo de 3 m,
    /// de (1000, 1000) a (4000, 4000). Numa faixa mais estreita que o shaft, de (1900, 5000) a (2100, 8000), o piso acabado sobe
    /// a 12060.</summary>
    public sealed class ShaftAInserirTests
    {
        private static readonly string[] Nenhum = new string[0];

        private static AlturasDoPavimento Alturas(double? alturaAteALajeMm = null) => new AlturasDoPavimento(
            new PavimentoLido(12000, 15000, new[]
            {
                PredioFicticio.Bloco("Piso 1", CategoriaDoPrisma.Piso, 0, 0, 10000, 8000, 12000, 12030),
                PredioFicticio.Bloco("Piso 2", CategoriaDoPrisma.Piso, 1900, 5000, 2100, 8000, 12030, 12060),
                new Prisma("Laje 1", CategoriaDoPrisma.Laje, new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 10000, 8000),
                    new[] { PredioFicticio.Retangulo(1000, 1000, 4000, 4000) }), 14850, 15000),
            }), new AlturasInformadas(null, alturaAteALajeMm, false, false));

        private static LocalAnalisado Local(double x, double y, string apoio = "Pilar 1", double graus = 0) => Analisado(
            new LocalDeShaft(new Ponto(x, y, 0), Direcao(graus), new DimensoesDoShaft(530, 210), apoio, 0, doUsuario: false),
            MotivoDeDescarte.Nenhum, new Rota(new Ponto[0], 8000, 150, Nenhum, Nenhum));

        private static LocalAnalisado Analisado(LocalDeShaft local, MotivoDeDescarte motivo, params Rota[] rotas) =>
            new LocalAnalisado(local, new VerificacaoDoLocal(motivo, null, null, Nenhum), rotas, null, Nenhum, redes: 1);

        private static Ponto Direcao(double graus) => new Ponto(Math.Cos(graus * Math.PI / 180), Math.Sin(graus * Math.PI / 180), 0);

        private static ShaftAInserir Preparar(LocalAnalisado local) => ShaftAInserir.Preparar(new[] { local }, Nenhum, Alturas()).Single();

        [Fact]
        public void CadaLocalLevaOProximoCodigoLivreNaOrdemDaLista()
        {
            LocalAnalisado[] locais = { Local(9000, 1000), Local(6000, 7000), Local(8000, 4000) };

            IReadOnlyList<ShaftAInserir> shafts = ShaftAInserir.Preparar(locais, new[] { "SH-01", "SH-03" }, Alturas());

            Assert.Equal(locais, shafts.Select(s => s.Analisado));
            Assert.Equal(new[] { "SH-02", "SH-04", "SH-05" }, shafts.Select(s => s.Codigo));
        }

        [Fact]
        public void VaiDoPisoAcabadoAoFundoDaLajeNoCentroDoLocal()
        {
            ShaftAInserir shaft = Preparar(Local(6000, 2000));

            Assert.Equal((6000, 2000, 12030), (shaft.Base.X, shaft.Base.Y, shaft.Base.Z));
            Assert.Equal(14850 - 12030, shaft.AlturaMm);
        }

        [Fact]
        public void OPisoAcabadoEhODoCentroDoLocal()
        {
            ShaftAInserir shaft = Preparar(Local(2000, 6000));

            Assert.Equal(12060, shaft.Base.Z);
            Assert.Equal(14850 - 12060, shaft.AlturaMm);
        }

        [Fact]
        public void UmSemLajePorPertoRecusaTodosEDizQual()
        {
            var recusa = Assert.Throws<InvalidOperationException>(() => ShaftAInserir.Preparar(
                new[] { Local(6000, 2000), Local(2500, 2500, "Pilar 2"), Local(8000, 4000) }, Nenhum, Alturas()));

            Assert.Equal("O shaft fica numa abertura a mais de 1 m da laje. Informe a altura até a laje e analise de novo. " +
                "Local: Pilar 2, face sul.", recusa.Message);
        }

        [Fact]
        public void NaAberturaValeAAlturaInformada() => Assert.Equal(new[] { 2700.0, 2820 }, ShaftAInserir.Preparar(
            new[] { Local(2500, 2500), Local(6000, 2000) }, Nenhum, Alturas(alturaAteALajeMm: 2700)).Select(s => s.AlturaMm));

        [Fact]
        public void OReprovadoNaoEntra() => Assert.Throws<ArgumentException>(() =>
            Preparar(Analisado(Local(6000, 2000).Local, MotivoDeDescarte.SemRota)));

        [Theory]
        [InlineData("SH-01")]
        [InlineData("")] // família com o código vazio
        public void OJaInseridoNaoEntra(string codigo) => Assert.Throws<ArgumentException>(() => Preparar(new LocalAnalisado(
            Local(6000, 2000).Local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, codigo, Nenhum), Local(6000, 2000).Trecho1,
            null, Nenhum, redes: 1)));

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        [InlineData(180)]
        [InlineData(-135)]
        public void OGiroLevaOEixoXADirecaoDoLocal(double graus)
        {
            Ponto girado = Vetor.Girar(new Ponto(1, 0, 0), new Ponto(0, 0, 1), Preparar(Local(6000, 2000, graus: graus)).GiroRadianos);

            Assert.True(Vetor.Norma(Vetor.Subtrair(Direcao(graus), girado)) < 1e-9);
        }

        [Theory]
        [InlineData(0.9, 0, 0, true)]
        [InlineData(1.1, 0, 0, false)]
        [InlineData(0, 0, -1.1, false)] // na cota
        [InlineData(0, 0.00009, 0, true)]
        [InlineData(0, 0.00011, 0, false)]
        [InlineData(0, Math.PI, 0, false)] // o mesmo retângulo, de costas
        public void FicaNoLugarAteUmMilimetroEUmDecimoDeMilesimoNoEixo(double naPlantaMm, double noEixoRadianos, double naCotaMm,
            bool noLugar)
        {
            var origemMm = new Ponto(6000, 2000 + naPlantaMm, 12030 + naCotaMm);
            Ponto eixoX = Vetor.Girar(Direcao(30), new Ponto(0, 0, 1), noEixoRadianos);

            Assert.Equal(noLugar, Preparar(Local(6000, 2000, graus: 30)).FicouEm(origemMm, eixoX));
        }
    }
}
