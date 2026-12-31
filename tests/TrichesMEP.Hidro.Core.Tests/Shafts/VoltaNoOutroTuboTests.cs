using System;
using System.Linq;
using System.Reflection;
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

        private static LocalAnalisado Origem(PredioEmTorre torre) =>
            OrigemParada.De(torre.Caminho(Tipo2), 1, DeTras, 1, new TuboDaDescida(RedeDaPrumada.Servico, 100, 101.6, DaFrente));

        private static OpcaoDeTransicao Planejar(PredioEmTorre torre)
        {
            var origem = Origem(torre);
            return OrigemParada.Planejar(new[] { origem }).Para(origem);
        }

        [Fact]
        public void AFaixaComBolsasSomaABolsaDeCadaTuboQuandoOsDnsDiferem()
        {
            var pequeno = new PrumadaDeEntrada("A", RedeDaPrumada.Esgoto, DeTras, 100, 110, 1);
            var grande = new PrumadaDeEntrada("B", RedeDaPrumada.Servico, DaFrente, 150, 160, 1);
            var faixa = typeof(PrumadaDeEntrada).Assembly.GetType("TrichesMEP.Hidro.Core.Shafts.VoltaNoOutroTubo", true)
                .GetMethod("RaioDaFaixaMm", BindingFlags.NonPublic | BindingFlags.Static);
            // A grade acrescenta o raio do tubo que contorna e 30 mm de folga de obstáculo.
            double EntreEixos(PrumadaDeEntrada doEixo, PrumadaDeEntrada outro, bool comBolsas) =>
                (double)faixa.Invoke(null, new object[] { doEixo, outro, comBolsas }) + outro.DiametroExternoDoDesvioMm / 2 + 30;

            Assert.Equal(158, EntreEixos(pequeno, grande, true), 6);
            Assert.Equal(158, EntreEixos(grande, pequeno, true), 6);
            Assert.Equal(145, EntreEixos(pequeno, grande, false), 6);
            Assert.Equal(145, EntreEixos(grande, pequeno, false), 6);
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
            var origem = Origem(Torre(Cruza));
            var estudo = OrigemParada.Levar(OrigemParada.Planejar(new[] { origem }), origem);
            Assert.False(estudo.Locais.First().Simulacao.TemInterferenciaInterna);
            Assert.StartsWith("Posição planejada na primeira linha.", estudo.Avisos.First());
        }

        /// <summary>Uma área sem tubo nova fecha a volta do plano. Sozinho, cada tubo voltaria ao caminho mais curto, e os dois se cruzariam.
        /// </summary>
        [Fact]
        public void ComAVoltaDoPlanoFechadaOEstudoDoAndarAchaOutra()
        {
            var origem = Origem(Torre(Cruza));
            var estudo = OrigemParada.Levar(OrigemParada.Planejar(new[] { origem }), origem,
                Torre(Cruza).ComAreaSemTubo(Regiao(1150, 1900, 1250, 2000)).Caminho(Tipo2));
            Assert.StartsWith("O contorno planejado se repetiu, mas a montagem mudou.", estudo.Avisos.First());
            Assert.False(estudo.Locais.First().Simulacao.TemInterferenciaInterna);
        }

        /// <summary>Nas curvas a peça é mais larga que o tubo. Com só a folga da fila entre os dois, a volta até estas paredes encostava nela e
        /// era recusada.</summary>
        [Theory]
        [InlineData(1300, 1300)]
        [InlineData(2700, 1600)]
        [InlineData(3700, 1600)]
        public void AVoltaDeixaEspacoParaAsCurvasDosDoisTubos(double x, double y)
        {
            var proposta = Planejar(Torre(Elemento(CategoriaDoPrisma.ParedeLeve, 22, x, y, x + 353.2, y + 150, 0, 2850)));
            Assert.NotNull(proposta);
            Assert.False(proposta.Simulacao.TemInterferenciaInterna);
        }

        /// <summary>A passagem reta só dá para um tubo, e o outro contorna a ponta do muro. Com 3,5 m de cada lado, a volta passa de 5 m a
        /// mais até a parede de perto. Outra parede, longe, não estica o limite dela.</summary>
        [Theory]
        [InlineData(2500, false, "Parede 22 (ARQ)")]
        [InlineData(2500, true, "Parede 22 (ARQ)")]
        [InlineData(3500, false, null)]
        [InlineData(3500, true, "Parede 23 (ARQ)")]
        public void CadaTuboSomaAteCincoMetrosAoCaminhoMaisCurtoDoLugar(double muroMm, bool comOutraLonge, string onde)
        {
            Prisma perto = Elemento(CategoriaDoPrisma.ParedeLeve, 22, 4823.4, 2000, 5176.6, 2150, 0, 2850),
                longe = Elemento(CategoriaDoPrisma.ParedeLeve, 23, 9000, 200, 9353.2, 350, 0, 2850);
            var torre = (comOutraLonge ? Torre(perto, longe) : Torre(perto)).ComAreaSemTubo(Regiao(5000 - muroMm, 4250, 4910, 4400))
                .ComAreaSemTubo(Regiao(5090, 4250, 5000 + muroMm, 4400));
            var origem = OrigemParada.De(torre.Caminho(Tipo2), 1, new Ponto(5000, 4490, 0), 1,
                new TuboDaDescida(RedeDaPrumada.Servico, 100, 101.6, new Ponto(5000, 4330, 0)));
            Assert.Equal(onde, OrigemParada.Planejar(new[] { origem }).Para(origem)?.Local.Local.Apoio);
        }

        /// <summary>Até as paredes de perto a volta passa do limite de 5 m, e só a de longe serve. O cálculo a acha até o sexto lugar.
        /// </summary>
        [Theory]
        [InlineData(5, "Parede 23 (ARQ)")]
        [InlineData(6, null)]
        public void AVoltaTestaAteSeisLugares(int dePerto, string onde)
        {
            var paredes = Enumerable.Range(0, dePerto).Select(i =>
                Elemento(CategoriaDoPrisma.ParedeLeve, 30 + i, 4823.4, 3700 - 500 * i, 5176.6, 3850 - 500 * i, 0, 2850));
            var torre = Torre(paredes.Append(Elemento(CategoriaDoPrisma.ParedeLeve, 23, 9000, 200, 9353.2, 350, 0, 2850)).ToArray())
                .ComAreaSemTubo(Regiao(1000, 4250, 4910, 4400)).ComAreaSemTubo(Regiao(5090, 4250, 9000, 4400));
            // Uma face livre em cada parede de perto.
            torre = Enumerable.Range(0, dePerto).Aggregate(torre, (t, i) =>
                t.ComAreaSemShaft(Tipo2, Regiao(4000, 3600 - 500 * i, 6000, 3700 - 500 * i)));
            var origem = OrigemParada.De(torre.Caminho(Tipo2), 1, new Ponto(5000, 4490, 0), 1,
                new TuboDaDescida(RedeDaPrumada.Servico, 100, 101.6, new Ponto(5000, 4330, 0)));
            Assert.Equal(onde, OrigemParada.Planejar(new[] { origem }).Para(origem)?.Local.Local.Apoio);
        }

        // Só a face sul da parede fica livre, e ela só dá para uma reserva.
        private static PredioEmTorre SoUmaFace => Torre(Cruza).ComAreaSemShaft(Tipo2, Regiao(500, 1160, 2500, 1600));

        /// <summary>Sem as outras origens a volta caberia. O que falta é o que elas ocupam, e separar os tubos não resolveria.</summary>
        [Fact]
        public void QuemPassariaSemAsOutrasNaoCulpaOsPropriosTubos()
        {
            var origem = Origem(SoUmaFace);
            var caminho = origem.Descida.Caminho;
            Assert.NotNull(OrigemParada.Planejar(new[] { origem }).Para(origem));

            string FraseCom(LocalAnalisado outra) => Assert.Single(OrigemParada.Planejar(new[] { origem, outra }).Pendencias,
                p => p.StartsWith("Sem combinação até a saída para Chuveiro 1."));
            Assert.EndsWith("Tipo 2 · O lugar que serve foi usado na proposta de Chuveiro 2. Estude as origens juntas ou outro lugar com " +
                "Levar para a transição.", FraseCom(OrigemParada.De(caminho, 2, new Ponto(3500, 2000, 0))));
            Assert.EndsWith("Tipo 2 · O desvio passaria pela descida reta de Chuveiro 2. Teste outro lugar com Meu ponto no estudo do andar.",
                FraseCom(OrigemParada.Reta(caminho, 2, new Ponto(1075, 2275, 0))));
        }

        /// <summary>A prumada vizinha deixa passar o tubo, mas não os 30 mm de folga em volta dela.</summary>
        [Fact]
        public void SemEspacoParaAFolgaDaVizinhaAVoltaPassaMaisPerto()
        {
            var origem = Origem(SoUmaFace);
            var reta = OrigemParada.Reta(origem.Descida.Caminho, 2, new Ponto(1025, 2275, 0));
            var proposta = OrigemParada.Planejar(new[] { origem, reta }).Para(origem);
            Assert.NotNull(proposta);
            Assert.False(proposta.Simulacao.TemInterferenciaInterna);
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
