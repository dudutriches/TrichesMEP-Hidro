using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A origem sem proposta sai com o nome, o andar, a causa e o que mudar. Cada cena tem um impedimento só.</summary>
    public sealed class CausaSemPropostaTests
    {
        private const string Sem = "Sem combinação até a saída para ";
        private static readonly Ponto Partida = new Ponto(1375, 2490, 0);
        private static readonly RegiaoEmPlanta AndarInteiro = Regiao(-100, -100, 10100, 8100);

        private static Prisma Parede(double x0, double x1, int id = 22) =>
            Elemento(CategoriaDoPrisma.ParedeLeve, id, x0, 1000, x1, 1150, 0, 2850);

        private static PredioEmTorre Torre(params Prisma[] noTipo2) => Padrao().So(Tipo2, noTipo2.Append(Laje()).ToArray());

        internal static PlanoDeTransicoes Planejar(CaminhoDaDescida caminho, double? peDireitoMm, IReadOnlyList<ShaftExistente> noUltimo,
            params LocalAnalisado[] linhas)
        {
            var existentes = caminho.Pavimentos.Select(_ => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray();
            if (noUltimo != null) existentes[existentes.Length - 1] = noUltimo;
            return AnaliseDasTransicoes.Planejar(linhas, existentes, peDireitoMm, null, 80, null, default);
        }

        private static string FraseDe(PlanoDeTransicoes plano) => Assert.Single(plano.Pendencias, p => p.StartsWith(Sem));

        private static string Frase(PredioEmTorre torre, string ate = Tipo2, double? peDireitoMm = 2500, int vencidos = 1)
        {
            var caminho = torre.Caminho(ate);
            return FraseDe(Planejar(caminho, peDireitoMm, null, OrigemParada.De(caminho, 1, Partida, vencidos)));
        }

        [Fact]
        public void FaceCurtaDizAMedidaEOQueMudar()
        {
            string frase = Frase(Torre(Parede(3300, 3450)));
            Assert.StartsWith(Sem + "Chuveiro 1. Tipo 2 · A maior face de pilar ou parede tem 150 mm", frase);
            Assert.EndsWith("use Meu ponto no estudo do andar.", frase);
        }

        [Fact]
        public void AndarMarcadoSemShaftMandaReverAsMarcas() => Assert.Equal(Sem + "Chuveiro 1. Tipo 2 · Nenhum lugar livre para a " +
            "reserva. Motivo mais comum: em área sem shaft, vaga ou escada. Reveja as áreas marcadas e as vagas do andar.",
            Frase(Torre(Parede(3300, 4800)).ComAreaSemShaft(Tipo2, AndarInteiro)));

        /// <summary>Os dois andares caem na mesma causa: uma frase, e nenhuma repetição solta.</summary>
        [Fact]
        public void SemForroESemPeDireitoJuntaOsAndares()
        {
            var caminho = Torre(Parede(3300, 4800)).Caminho(Primeiro);
            var origem = OrigemParada.De(caminho, 1, Partida, pavimentosVencidos: 2);
            Assert.Equal(new[] { Sem + "Chuveiro 1. Tipo 2 e Primeiro · Há lugar sem forro lido no andar. Informe o pé-direito." },
                Planejar(caminho, null, null, origem).Pendencias.ToArray());
        }

        [Fact]
        public void VigaNoCaminhoDizQueFaltaRota()
        {
            string frase = Frase(Torre(Parede(3300, 4800), Elemento(CategoriaDoPrisma.Viga, 60, 2150, -100, 2350, 8100, 1700, 3000)));
            Assert.StartsWith(Sem + "Chuveiro 1. Tipo 2 · Nenhuma rota de Esgoto, ponto 1 até o shaft. Confira no caminho ", frase);
        }

        [Fact]
        public void PrumadaPresaSaiSoComAOrigemQueFicouSemProposta()
        {
            var torre = Torre(Parede(2600, 4100)).ComAreaSemTubo(Regiao(600, 1700, 2200, 3300));
            var caminho = torre.Caminho(Tipo2);
            LocalAnalisado presa = OrigemParada.De(caminho, 1, Partida), livre = OrigemParada.De(caminho, 2, new Ponto(5000, 3000, 0));
            var plano = Planejar(caminho, 2500, null, presa, livre);
            Assert.NotNull(plano.Para(livre));
            Assert.StartsWith(Sem + "Chuveiro 1. Tipo 2 · Prumada presa, sem espaço livre para o tubo por perto: Esgoto, ponto 1. Confira ali ",
                FraseDe(plano));
            Assert.Single(plano.Pendencias, p => p.Contains("Prumada presa"));

            // Presa num andar e com desvio no outro: a origem tem proposta, e a recusa não interessa mais.
            var dois = Torre(Parede(2600, 4100)).Com(Primeiro, Parede(2600, 4100), Elemento(CategoriaDoPrisma.Pilar, 5, 700, 1800, 2050, 3200, 0, 2850))
                .Caminho(Primeiro);
            var comSaida = OrigemParada.De(dois, 1, Partida, pavimentosVencidos: 2);
            var atendida = Planejar(dois, 2500, null, comSaida);
            Assert.Equal(0, atendida.Para(comSaida).Indice);
            Assert.DoesNotContain(atendida.Pendencias, p => p.Contains("Prumada presa"));
        }

        [Fact]
        public void ReservaQueParaDeNovoDizOnde() => Assert.StartsWith(Sem + "Chuveiro 1. Tipo 2 · A reserva nova para de novo no teto: " +
            "Primeiro (área marcada). ", Frase(Torre(Parede(2600, 4100)).ComAreaSemShaft(Primeiro, AndarInteiro), Primeiro));

        [Fact]
        public void TubosDaMesmaOrigemQueSeCruzamMandamSeparar()
        {
            var origem = ComServico(1100, 1000, SemLugarParaAVolta);
            Assert.Equal(Sem + "Chuveiro 1. Tipo 2 · Os tubos desta origem se cruzam em todas as posições que chegam à saída. " +
                "No estudo do andar, analise um tubo por shaft.", FraseDe(Planejar(origem.Descida.Caminho, 2500, null, origem)));
        }

        private const string Cruzam = "Os tubos desta origem se cruzam em todas as posições que chegam à saída.";

        // Esgoto e serviço, um atrás do outro. A parede só dá para uma reserva em cada face.
        internal static LocalAnalisado ComServico(double x0, double y0, params RegiaoEmPlanta[] semTubo) => OrigemParada.De(
            semTubo.Aggregate(Torre(Elemento(CategoriaDoPrisma.ParedeLeve, 22, x0, y0, x0 + 353.2, y0 + 150, 0, 2850)),
                (torre, area) => torre.ComAreaSemTubo(area)).Caminho(Tipo2), 1, Partida, 1,
            new TuboDaDescida(RedeDaPrumada.Servico, 100, 101.6, new Ponto(1375, 2330, 0)));

        // Um corredor em que só cabe um tubo.
        internal static readonly RegiaoEmPlanta[] SemLugarParaAVolta =
            { Regiao(0, 1500, 1250, 8000), Regiao(1500, 1500, 10000, 8000), Regiao(1250, 2620, 1500, 8000) };

        /// <summary>Numa face os tubos se cruzam, e a que serve já tem o shaft de uma análise anterior: falta decidir sobre ele.</summary>
        [Fact]
        public void SugeridoNoUnicoLugarQueServeDizQualE()
        {
            var origem = ComServico(3300, 3300);
            var caminho = origem.Descida.Caminho;
            var serve = Planejar(caminho, 2500, null, origem).Para(origem).Local.Local.Retangulo;
            var inserido = new ShaftExistente("SH-07", SituacaoDoShaft.Sugerido, serve);
            Assert.Equal(Sem + "Chuveiro 1. Tipo 2 · O lugar da reserva já tem o shaft sugerido SH-07. Marque-o como Descartado para o " +
                "plano usar o lugar.", FraseDe(Planejar(caminho, 2500, new[] { inserido }, origem)));
            // O conselho resolve.
            var descartado = new ShaftExistente("SH-07", SituacaoDoShaft.Descartado, serve);
            Assert.NotNull(Planejar(caminho, 2500, new[] { descartado }, origem).Para(origem));
        }

        /// <summary>Com a reserva de outra origem no único lugar que serve, a frase é a mesma de quem perde o lugar para ela no plano.</summary>
        [Fact]
        public void ReservaDeOutraOrigemNoUnicoLugarQueServeDizDeQuemE()
        {
            var origem = ComServico(3300, 3300);
            var caminho = origem.Descida.Caminho;
            var dona = OrigemParada.De(caminho, 2, new Ponto(5200, 2490, 0));
            var serve = Planejar(caminho, 2500, null, origem).Para(origem).Local.Local.Retangulo;
            var identidade = TubosDaTransicao.DoPlano(Planejar(caminho, 2500, null, dona).Para(dona)).Identidade(null);
            var plano = Planejar(caminho, 2500, new[] { new ShaftExistente("SH-07", SituacaoDoShaft.Sugerido, serve, identidade,
                identidade.NivelMm) }, origem, dona);
            Assert.Equal("SH-07", plano.Para(dona).Local.Verificacao.JaInserido);
            Assert.Equal(Sem + "Chuveiro 1. Tipo 2 · O lugar que serve já tem a reserva SH-07, de Chuveiro 2. Estude outro lugar com " +
                "Levar para a transição ou marque SH-07 como Descartado.", FraseDe(plano));
        }

        /// <summary>O shaft copiado mantém o código, e o apagado fica vazio. Quem ocupa o lugar é o que está nele, e não outro igual no
        /// nome.</summary>
        [Theory]
        [InlineData("SH-07", "o shaft sugerido SH-07")]
        [InlineData("", "um shaft sugerido")]
        public void CodigoRepetidoNaoTrocaODonoDoLugar(string codigo, string ocupante)
        {
            var origem = ComServico(3300, 3300);
            var caminho = origem.Descida.Caminho;
            var outra = OrigemParada.De(caminho, 3, new Ponto(5200, 2490, 0));
            var serve = Planejar(caminho, 2500, null, origem).Para(origem).Local.Local.Retangulo;
            var longe = Planejar(caminho, 2500, null, outra).Para(outra);
            var identidade = TubosDaTransicao.DoPlano(longe).Identidade(null);
            var reserva = new ShaftExistente(codigo, SituacaoDoShaft.Sugerido, longe.Local.Local.Retangulo, identidade, identidade.NivelMm);
            var plano = Planejar(caminho, 2500, new[] { reserva, new ShaftExistente(codigo, SituacaoDoShaft.Sugerido, serve) }, origem, outra);
            Assert.Equal(codigo, plano.Para(outra).Local.Verificacao.JaInserido);
            Assert.Equal(Sem + $"Chuveiro 1. Tipo 2 · O lugar da reserva já tem {ocupante}. Marque-o como Descartado para o plano usar o " +
                "lugar.", FraseDe(plano));
        }

        /// <summary>Descartar o shaft não adianta quando os tubos se cruzam também no lugar dele.</summary>
        [Fact]
        public void SugeridoOndeOsTubosSeCruzamNaoMandaDescartar()
        {
            var origem = ComServico(1100, 1000, SemLugarParaAVolta);
            var caminho = origem.Descida.Caminho;
            Assert.Contains(Cruzam, FraseDe(Planejar(caminho, 2500, null, origem)));

            var prumadas = origem.Descida.Tubos.Select((t, i) => new PrumadaDeEntrada("Tubo " + i, t.Rede, t.Centro, t.DnMm, t.ExternoMm, null)).ToList();
            var andar = new CaminhoDaDescida(caminho.Pavimentos[0], Array.Empty<PavimentoDaDescida>(), caminho.Saida, caminho.AreasSemTubo);
            var estudo = AnaliseDeShafts.Executar(new PedidoDeAnalise(andar.Analisado.Pavimento, null, new AlturasInformadas(2500, null, false, false),
                null, prumadas, DimensoesDoShaft.Sugerir(prumadas), 80, Array.Empty<RegiaoEmPlanta>(), Array.Empty<RegiaoEmPlanta>(),
                Array.Empty<RegiaoEmPlanta>(), Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), Array.Empty<string>(), descida: andar), null, default);
            var inseridos = estudo.Locais.Select((l, i) => new ShaftExistente("SH-0" + i, SituacaoDoShaft.Sugerido, l.Local.Retangulo)).ToArray();
            Assert.NotEmpty(inseridos);
            Assert.Contains(Cruzam, FraseDe(Planejar(caminho, 2500, inseridos, origem)));
        }

        /// <summary>A face só dá para uma reserva: a frase diz quem ficou com ela.</summary>
        [Fact]
        public void LugarUsadoPorOutraOrigemDizQual()
        {
            var caminho = Torre(Parede(3300, 3510)).ComAreaSemShaft(Tipo2, Regiao(3000, 1160, 4000, 1500)).Caminho(Tipo2);
            var plano = Planejar(caminho, 2500, null, OrigemParada.De(caminho, 1, Partida), OrigemParada.De(caminho, 2, new Ponto(5000, 3000, 0)));
            string dona = Assert.Single(plano.Escolhidas).Origens.Single().Lugar.Nome;
            Assert.Equal($"{Sem}{(dona == "Chuveiro 1" ? "Chuveiro 2" : "Chuveiro 1")}. Tipo 2 · O lugar que serve foi usado na proposta de " +
                $"{dona}. Estude as origens juntas ou outro lugar com Levar para a transição.", FraseDe(plano));
        }

        // O lugar no Primeiro está livre: é o desvio da outra, um andar acima, que passa pela prumada desta.
        private static (PlanoDeTransicoes Plano, LocalAnalisado Dona, LocalAnalisado Origem) UmaNoCaminhoDaOutra(params Prisma[] vigas)
        {
            // Só a face sul é livre, e as paredes de 210 mm só dão para o Chuveiro 1.
            var aoNorte = Regiao(3000, 1160, 6000, 1500);
            var caminho = Torre(vigas.Append(Parede(3300, 3510)).ToArray()).So(Primeiro, Laje(), Parede(3300, 3510), Parede(5000, 5400, 23))
                .ComAreaSemShaft(Tipo2, aoNorte).ComAreaSemShaft(Primeiro, aoNorte).Caminho(Primeiro);
            LocalAnalisado dona = OrigemParada.De(caminho, 1, Partida), origem = OrigemParada.De(caminho, 2, new Ponto(2400, 1900, 0), 2,
                new TuboDaDescida(RedeDaPrumada.Pluvial, 100, 101.6, new Ponto(2400, 1788, 0)));
            Assert.Equal(1, Planejar(caminho, 2500, null, origem).Para(origem).Indice);
            return (Planejar(caminho, 2500, null, dona, origem), dona, origem);
        }

        /// <summary>As vigas deixam uma passagem só, e quem está nela não tem por onde dar a volta.</summary>
        [Fact]
        public void CaminhoQueBateNaPropostaDeOutraNaoDizLugarUsado()
        {
            Prisma Viga(int id, double y0, double y1) => Elemento(CategoriaDoPrisma.Viga, id, 2300, y0, 2500, y1, 1700, 3000);
            var (plano, dona, _) = UmaNoCaminhoDaOutra(Viga(60, -100, 1650), Viga(61, 2100, 8100));
            Assert.NotNull(plano.Para(dona));
            Assert.EndsWith(" Primeiro · O caminho desta origem bate na proposta de Chuveiro 1 em Tipo 2. " +
                "Estude outro desvio para uma delas com Levar para a transição.", FraseDe(plano));
        }

        [Fact]
        public void QuemEstaNoCaminhoDaVoltaParaAsDuasTeremProposta()
        {
            var (plano, dona, origem) = UmaNoCaminhoDaOutra();
            Assert.NotNull(plano.Para(origem));
            Assert.True(plano.Para(dona).Simulacao.Eixos[0].Pontos.Count > 2);
        }

        [Fact]
        public void AprovadoAbaixoEDescidaRetaSaemComONome()
        {
            // Uma parede só, nos dois andares, livre só na face sul.
            var caminho = Torre(Parede(3300, 3510)).Com(Primeiro, Parede(3300, 3510))
                .ComAreaSemShaft(Tipo2, Regiao(3000, 1160, 4000, 1500)).Caminho(Primeiro);
            var origem = OrigemParada.De(caminho, 1, Partida);
            Assert.Single(Planejar(caminho, 2500, null, origem).Escolhidas);

            var naReserva = Regiao(3300, 850, 3510, 1000);
            var aprovado = new ShaftExistente("SH-03", SituacaoDoShaft.Aprovado, naReserva.Contorno);
            Assert.StartsWith(Sem + "Chuveiro 1. Tipo 2 · A reserva nova desceria sobre o shaft aprovado SH-03, mais abaixo. ",
                FraseDe(Planejar(caminho, 2500, new[] { aprovado }, origem)));

            var outra = OrigemParada.De(caminho, 2, new Ponto(3405, 930, 0));
            var reta = new LocalAnalisado(outra.Local, outra.Verificacao, outra.Trecho1, null, outra.Avisos, 0,
                new DescidaReta(caminho, SituacaoDaDescida.ChegaAoFim, 3, null, null, Array.Empty<ObstaculoDaDescida>(),
                    outra.Descida.Tubos, -1, Array.Empty<TuboPedido>(), 122), outra.Lugar);
            Assert.StartsWith(Sem + "Chuveiro 1. Tipo 2 · O desvio passaria pela descida reta de Chuveiro 2. ",
                FraseDe(Planejar(caminho, 2500, null, origem, reta)));
        }
    }
}
