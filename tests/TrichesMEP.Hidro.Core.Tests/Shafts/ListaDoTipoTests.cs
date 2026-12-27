using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class ListaDoTipoTests
    {
        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void DonoEAoLadoDividemALinha(double graus)
        {
            var torre = AoNorte(false).Com(Tipo3, Chuveiro(1300, 3000, 11));
            var resultado = Analisar(torre.Embaralhado(5), graus: graus);
            var primeira = Assert.Single(resultado.Locais, l => !l.Lugar.SegundaLinha);
            Assert.Equal("Chuveiro 1 e Chuveiro 2", primeira.Lugar.Nome);
            Assert.Contains("vão dividido com o ambiente ao lado: confira", primeira.Avisos);
            Assert.DoesNotContain("vão do ambiente ao lado: confira", primeira.Avisos);
            Assert.Single(primeira.Descida.Tubos, t => t.Rede == RedeDaPrumada.Esgoto);
        }

        [Fact]
        public void VinteECincoChuveirosSemCorteNaLista()
        {
            var torre = Padrao().So(Tipo3, Laje());
            var cliques = Enumerable.Range(0, 25).Select(i =>
            {
                int x = 1950 * (i / 5), y = 1550 * (i % 5);
                torre = torre.Com(Tipo3, Parede(100 + i * 2, x, y, x + 1500, y + 150),
                    Parede(101 + i * 2, x, y + 150, x + 150, y + 1350));
                return (TipoDeAparelho.Chuveiro, new Ponto(x + 300, y + 220, 0));
            }).ToArray();
            var linhas = Analisar(torre, clicados: cliques.Reverse().ToArray()).Locais;
            Assert.Equal(Enumerable.Range(1, 25).Select(i => "Chuveiro " + i),
                linhas.Where(l => !l.Lugar.SegundaLinha).Select(l => l.Lugar.Nome));
        }

        [Fact]
        public void MeuPontoReprovadoContinuaNaLista()
        {
            var linha = Assert.Single(Analisar(Padrao(), meus: new[] { new Ponto(16000, 17000, 0) }).Locais);
            Assert.Equal(MotivoDeDescarte.ForaDaLaje, linha.Verificacao.Motivo);
            Assert.Null(linha.Descida);
            Assert.Equal("Meu ponto 1", linha.Lugar.Nome);
        }

        [Theory]
        [InlineData(2499, false, true)]
        [InlineData(2500, false, false)]
        [InlineData(2499, true, false)]
        public void PiaSemLugarPertoDoBanheiroDizQualShaft(double mm, bool clicada, bool atendida)
        {
            var torre = Padrao().Com(Tipo3, Chuveiro()).ComAreaSemShaft(Tipo3, Regiao(1900, 0, 9900, 7600));
            double x = 1750 + mm;
            if (!clicada) torre = torre.Com(Tipo3, Peca(TipoDePeca.Pia, x, 2420, x + 100, 2520));
            var resultado = Analisar(torre, clicados: clicada ? new[] { (TipoDeAparelho.Pia, new Ponto(x, 2470, 0)) } : null);
            Assert.Contains(atendida ? "Sem lugar: 0" : "Sem lugar: 1", resultado.Resumo);
            string aviso = Assert.Single(resultado.Avisos, a => a.StartsWith("Pia 1:"));
            Assert.Equal(atendida, aviso.EndsWith("O lugar de Chuveiro 1 fica a 2,50 m."));
        }

        [Fact]
        public void PiaEServicoNoMesmoVaoDividemALinha()
        {
            var torre = Padrao().Com(Tipo3, Parede(31, 1000, 2380, 1750, 2430), Parede(32, 950, 2380, 1000, 2550))
                .Com(Tipo3, Peca(TipoDePeca.Pia, 1100, 1850, 1250, 2200), Peca(TipoDePeca.Tanque, 1300, 1850, 1500, 2200));
            var linha = Analisar(torre).Locais.First();
            Assert.Equal("Pia 1 e Serviço 1", linha.Lugar.Nome);
            Assert.Equal(new[] { RedeDaPrumada.Gordura, RedeDaPrumada.Servico, RedeDaPrumada.Pluvial },
                linha.Descida.Tubos.Select(t => t.Rede));
        }

        [Fact]
        public void CantosSobrepostosDividemALinha()
        {
            var cliques = new[] { (TipoDeAparelho.Pia, new Ponto(1300, 2400, 0)), (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0)) };
            var linhas = Analisar(Padrao(), clicados: cliques).Locais;
            var comum = Assert.Single(linhas, l => !l.Lugar.SegundaLinha);
            Assert.Equal("Pia 1 e Serviço 1", comum.Lugar.Nome);
            Assert.Contains(linhas, l => TextoDeShafts.DoLocal(l) == "outro canto de Serviço 1");
            Assert.Equal(3, comum.Descida.Tubos.Count);
        }

        [Fact]
        public void MesmoLugarNaoRepeteARede()
        {
            var cliques = new[] { (TipoDeAparelho.Pia, new Ponto(1300, 2400, 0)), (TipoDeAparelho.Pia, new Ponto(1600, 2400, 0)) };
            var linha = Analisar(Padrao(), clicados: cliques).Locais.First();
            Assert.Equal(2, linha.Lugar.Aparelhos.Count);
            Assert.Single(linha.Descida.Tubos, t => t.Rede == RedeDaPrumada.Gordura);
        }

        [Fact]
        public void MeuPontoTemADescidaENaoDuplica()
        {
            var cliques = new[] { new Ponto(1000, 1200, 0), new Ponto(1000, 2500, 0), new Ponto(1000, 2500, 0) };
            var resultado = Analisar(Padrao(), meus: cliques);
            Assert.Equal(new[] { "Meu ponto 1", "Meu ponto 2" }, resultado.Locais.Select(l => l.Lugar.Nome));
            Assert.All(resultado.Locais, l => { Assert.NotNull(l.Descida); Assert.True(l.Local.DoUsuario); });
        }

        [Theory]
        [InlineData(SituacaoDoShaft.Sugerido)]
        [InlineData(SituacaoDoShaft.Aprovado)]
        [InlineData(SituacaoDoShaft.Descartado)]
        public void JaInseridoPelaMaiorSobreposicao(SituacaoDoShaft situacao)
        {
            var torre = Padrao().Com(Tipo3, Chuveiro());
            var antes = Analisar(torre).Locais.First();
            var menor = new ShaftExistente("SH-01", situacao, PredioFicticio.Retangulo(900, 2390, 1070, 2540));
            var maior = new ShaftExistente("SH-02", situacao, PredioFicticio.Retangulo(1300, 2440, 1700, 2650));
            var depois = Analisar(torre, existentes: new[] { menor, maior }).Locais.First();
            Assert.Equal(antes.Local.Centro, depois.Local.Centro);
            Assert.Equal(situacao == SituacaoDoShaft.Descartado ? null : "SH-02", depois.Verificacao.JaInserido);
        }

        [Theory]
        [InlineData(2499, false, true)]
        [InlineData(2500, false, false)]
        [InlineData(2499, true, false)]
        public void PiaPertoDoBanheiro(double mm, bool clicada, bool recolhida)
        {
            var torre = Padrao().Com(Tipo3, Chuveiro()).Com(Tipo3, Parede(50, 3800, 150, 3950, 2550),
                Parede(51, 3800, 2550, 5500, 2700), Parede(52, 5350, 150, 5500, 2550), Parede(53, 3800, 0, 5500, 150));
            double x = 1750 + mm;
            if (!clicada) torre = torre.Com(Tipo3, Peca(TipoDePeca.Pia, x - 50, 2300, x + 50, 2550));
            var resultado = Analisar(torre, clicados: clicada ? new[] { (TipoDeAparelho.Pia, new Ponto(x, 2530, 0)) } : null);
            var pia = resultado.Locais.First(l => l.Lugar.Nome == "Pia 1");
            Assert.Equal(recolhida ? "Chuveiro 1" : null, pia.Lugar.PertoDe);
        }
    }
}
