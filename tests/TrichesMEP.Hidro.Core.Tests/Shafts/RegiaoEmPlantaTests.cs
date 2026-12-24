using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class RegiaoEmPlantaTests
    {
        [Fact]
        public void FuroFicaForaDaRegiaoMasDentroDoContorno()
        {
            RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao; // furo de (1000,1000) a (2000,2000)
            var noFuro = new Ponto(1500, 1500, 0);
            Assert.False(laje.Contem(noFuro));
            Assert.True(laje.ContemNoContorno(noFuro));
            Assert.Equal(500, laje.DistanciaMm(noFuro), 3);
        }

        [Fact]
        public void PontoNaRegiaoFicaADistanciaZero()
        {
            RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao;
            var naLaje = new Ponto(5000, 4000, 0);
            Assert.Equal(0, laje.DistanciaMm(naLaje));
            Assert.True(laje.Cobre(naLaje, 0));
        }

        [Theory]
        [InlineData(-85, 4000)]
        [InlineData(10085, 4000)]
        [InlineData(5000, -85)]
        [InlineData(5000, 8085)]
        public void CobreContaSoAbaixoDoAlcance(double x, double y)
        {
            RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao;
            Assert.False(laje.Cobre(new Ponto(x, y, 0), 85));
            Assert.True(laje.Cobre(new Ponto(x, y, 0), 86));
        }

        [Theory]
        [InlineData(10080, 8080)] // na diagonal da quina, a 113 mm
        [InlineData(1500, 1500)] // no meio do furo
        public void CaixaEnvolventeNaoBastaParaCobrir(double x, double y)
        {
            Assert.False(PredioFicticio.LajeComFuro().Regiao.Cobre(new Ponto(x, y, 0), 85));
        }

        [Fact]
        public void PoligonoDentroDoFuroNaoSobrepoe()
        {
            RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao;
            Assert.False(laje.Sobrepoe(PredioFicticio.Retangulo(1400, 1400, 1600, 1600)));
            Assert.True(laje.Sobrepoe(PredioFicticio.Retangulo(1900, 1400, 2100, 1600)));
            Assert.True(laje.Sobrepoe(PredioFicticio.Retangulo(1800, 1400, 2000, 1600))); // encostado na borda do furo
            Assert.True(laje.Sobrepoe(PredioFicticio.Retangulo(5000, 4000, 5200, 4200)));
        }

        [Fact]
        public void CaixaEnvolventeNaoBastaParaSobrepor()
        {
            RegiaoEmPlanta emL = PredioFicticio.EmLSemLaje().Elementos.Single(e => e.Referencia == "A1").Regiao;
            Assert.False(emL.Sobrepoe(PredioFicticio.Retangulo(6000, 5000, 7000, 6000))); // no canto vazio do L
            Assert.True(emL.Sobrepoe(PredioFicticio.Retangulo(3000, 5000, 7000, 6000)));
        }

        [Fact]
        public void PoligonoEncostadoPorForaDaCaixaSobrepoe()
        {
            // as bordas se tocam até 0,1 mm: a caixa envolvente não pode recusar antes disso
            var parede = new RegiaoEmPlanta(PredioFicticio.Retangulo(3000, 0, 3090, 4000));
            Assert.True(parede.Sobrepoe(PredioFicticio.Retangulo(3090.05, 1000, 3300, 2000)));
            Assert.False(parede.Sobrepoe(PredioFicticio.Retangulo(3090.5, 1000, 3300, 2000)));
        }

        [Fact]
        public void SegmentoQueAtravessaSobrepoe()
        {
            var parede = new RegiaoEmPlanta(PredioFicticio.Retangulo(3000, 0, 3090, 4000));
            Assert.True(parede.Sobrepoe(new[] { new Ponto(2995, 2000, 0), new Ponto(3095, 2000, 0) }));
            Assert.False(parede.Sobrepoe(new[] { new Ponto(2895, 2000, 0), new Ponto(2995, 2000, 0) }));
        }

        [Fact]
        public void MudarAListaRecebidaNaoMudaARegiao()
        {
            Ponto[] retangulo = PredioFicticio.Retangulo(0, 0, 10000, 8000), abertura = PredioFicticio.Retangulo(1000, 1000, 2000, 2000);
            List<Ponto> contorno = retangulo.ToList(), furo = abertura.ToList();
            var furos = new List<IReadOnlyList<Ponto>> { furo };
            var laje = new RegiaoEmPlanta(contorno, furos);
            contorno.Clear();
            furo.Clear();
            furos.Clear();
            Assert.Equal(retangulo, laje.Contorno);
            Assert.Equal(abertura, Assert.Single(laje.Furos));
        }
    }
}
