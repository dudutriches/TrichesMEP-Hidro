using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Os textos da descida, com o resultado montado aqui. O shaft vai de 1000 a 1750 em X, com a frente para o sul.</summary>
    public sealed class TextoDaDescidaTests
    {
        private static readonly CaminhoDaDescida AteOTeto = Padrao().Caminho(), AteOSolo = Padrao().Caminho(Subsolo, noSolo: true);
        private static readonly LocalDeShaft Shaft = new LocalDeShaft(new Ponto(1375, 2490, 0), new Ponto(1, 0, 0),
            new DimensoesDoShaft(750, 120), null, -1, doUsuario: false);

        private static TuboDaDescida Tubo(RedeDaPrumada rede, double x) => new TuboDaDescida(rede, 100, 101.6, new Ponto(x, 2490, 0));
        private static TuboPedido[] DeFora(params RedeDaPrumada[] redes) =>
            redes.Select(r => new TuboPedido(r, 100, 101.6, soSeCouber: true)).ToArray();
        private static ObstaculoDaDescida Aviso(MotivoDaDescida motivo, string peca, double? medidaMm, string pavimento) =>
            new ObstaculoDaDescida(motivo, peca, medidaMm, pavimento);

        /// <summary>O mesmo aviso em vários pavimentos, com uma peça e uma medida em cada um.</summary>
        private static ObstaculoDaDescida[] EmVarios(int pavimentos, MotivoDaDescida motivo, string peca = null, double? medidaMm = null) =>
            Enumerable.Range(1, pavimentos).Select(i => Aviso(motivo, peca == null ? null : $"{peca} {i} (ARQ)", medidaMm + i, $"Tipo {i}"))
                .ToArray();

        private static DescidaReta Descida(SituacaoDaDescida situacao, string pavimento = null, ObstaculoDaDescida obstaculo = null,
            ObstaculoDaDescida[] avisos = null, TuboDaDescida[] tubos = null, int ventilacaoAte = 0, TuboPedido[] deFora = null,
            CaminhoDaDescida caminho = null, double comprimentoParaTodosMm = 344.8) => new DescidaReta(caminho ?? AteOTeto, situacao,
                3, pavimento, obstaculo, avisos ?? new ObstaculoDaDescida[0], tubos ?? new[] { Tubo(RedeDaPrumada.Esgoto, 1689.2) },
                ventilacaoAte, deFora ?? new TuboPedido[0], comprimentoParaTodosMm);

        private static DescidaReta Para(MotivoDaDescida motivo, string peca, TuboPedido[] deFora = null) =>
            Descida(SituacaoDaDescida.Para, Terreo, Aviso(motivo, peca, null, Terreo), deFora: deFora);
        private static DescidaReta NaoDesce(MotivoDaDescida motivo, string peca) =>
            Descida(SituacaoDaDescida.NaoDesce, null, Aviso(motivo, peca, null, Tipo3));
        private static DescidaReta NaoConferida(TuboPedido[] deFora = null) =>
            Descida(SituacaoDaDescida.NaoConferida, Primeiro, deFora: deFora);
        private static DescidaReta Chega(params ObstaculoDaDescida[] avisos) => Descida(SituacaoDaDescida.ChegaAoFim, avisos: avisos);

        [Fact]
        public void SaidaNaListaDeOpcoes()
        {
            Assert.Equal("teto: Subsolo", TextoDaDescida.DaSaida(AteOTeto.Saida));
            Assert.Equal("solo, sob Subsolo", TextoDaDescida.DaSaida(AteOSolo.Saida));
        }

        [Fact]
        public void ValorDeCadaSituacao()
        {
            Assert.Equal("teto: Térreo", TextoDaDescida.Valor(Para(MotivoDaDescida.Porta, "porta 30 (ARQ)")));
            Assert.Equal("não desce", TextoDaDescida.Valor(NaoDesce(MotivoDaDescida.Estrutura, "viga 7 (EST)")));
            Assert.Equal("não conferida", TextoDaDescida.Valor(NaoConferida()));
            Assert.Equal("saída: teto Subsolo", TextoDaDescida.Valor(Chega()));
            Assert.Equal("saída: solo", TextoDaDescida.Valor(Descida(SituacaoDaDescida.ChegaAoFim, caminho: AteOSolo)));
        }

        [Theory]
        [InlineData(MotivoDaDescida.Porta, "porta 30 (ARQ)", "porta 30 na frente")]
        [InlineData(MotivoDaDescida.Janela, "janela 31 (ARQ)", "janela 31 na frente")]
        [InlineData(MotivoDaDescida.Vaga, null, "vaga")]
        [InlineData(MotivoDaDescida.AreaMarcada, null, "área marcada")]
        [InlineData(MotivoDaDescida.Escada, "escada 5 (ARQ)", "escada 5")]
        [InlineData(MotivoDaDescida.Louca, "bacia 88 (ARQ)", "bacia 88")]
        [InlineData(MotivoDaDescida.Louca, "pia 4 (ARQ)", "pia 4")]
        [InlineData(MotivoDaDescida.Louca, "lavatório 6 (ARQ)", "lavatório 6")]
        [InlineData(MotivoDaDescida.Louca, "tanque 8 (ARQ)", "tanque 8")]
        [InlineData(MotivoDaDescida.Louca, "banheira 2 (ARQ)", "banheira 2")]
        [InlineData(MotivoDaDescida.Estrutura, "viga 7 (EST)", "viga 7")]
        [InlineData(MotivoDaDescida.Estrutura, "pilar 3 (EST)", "pilar 3")]
        [InlineData(MotivoDaDescida.Estrutura, "parede estrutural 9 (EST)", "parede estrutural 9")]
        [InlineData(MotivoDaDescida.Estrutura, "elemento 5 (EST)", "elemento 5")]
        [InlineData(MotivoDaDescida.Estrutura, "pilar 12, parte 2 (EST (revisão 2))", "pilar 12, parte 2")] // fonte com parênteses
        [InlineData(MotivoDaDescida.LongeDaParede, null, "longe de parede")]
        [InlineData(MotivoDaDescida.Porta, "", "porta na frente")] // sem peça, o nome do motivo
        [InlineData(MotivoDaDescida.Janela, null, "janela na frente")]
        [InlineData(MotivoDaDescida.Escada, "", "escada")]
        [InlineData(MotivoDaDescida.Louca, null, "louça")]
        [InlineData(MotivoDaDescida.Estrutura, "", "estrutura")]
        public void OQueParaSaiSemAFonte(MotivoDaDescida motivo, string peca, string esperado)
        {
            Assert.Equal(esperado, TextoDaDescida.Motivo(Para(motivo, peca)));
            Assert.Equal(esperado, TextoDaDescida.Motivo(NaoDesce(motivo, peca)));
        }

        [Fact]
        public void NaoConferidaDizOPavimento() =>
            Assert.Equal("arquitetura não lida em Primeiro", TextoDaDescida.Motivo(NaoConferida()));

        [Fact]
        public void QuemChegaDizOAvisoDoLugarOPrimeiroAvisoOuQueChegaReto()
        {
            DescidaReta comAvisos = Chega(Aviso(MotivoDaDescida.Bancada, "bancada 31 (ARQ)", null, Tipo2),
                Aviso(MotivoDaDescida.ForaDaLaje, null, null, Terreo));
            Assert.Equal("chega reto", TextoDaDescida.Motivo(Chega()));
            Assert.Equal("confira: bancada 31 (Tipo 2)", TextoDaDescida.Motivo(comAvisos));
            Assert.Equal("em cima de bacia 88: confira", TextoDaDescida.Motivo(comAvisos, "em cima de bacia 88: confira"));
            // o que para vale mais que o lugar
            Assert.Equal("viga 7", TextoDaDescida.Motivo(Para(MotivoDaDescida.Estrutura, "viga 7 (EST)"), "em cima de bacia 88: confira"));
        }

        [Fact]
        public void TuboDeForaVemAntesDoResto()
        {
            TuboPedido[] oPluvial = DeFora(RedeDaPrumada.Pluvial);
            const string cabeUm = "confira: cabe 1 de 2 tubos; ficou de fora o pluvial";
            Assert.Equal(cabeUm, TextoDaDescida.Motivo(Descida(SituacaoDaDescida.ChegaAoFim, deFora: oPluvial)));
            Assert.Equal(cabeUm + "; fora da laje (Térreo)", TextoDaDescida.Motivo(Descida(SituacaoDaDescida.ChegaAoFim,
                avisos: new[] { Aviso(MotivoDaDescida.ForaDaLaje, null, null, Terreo) }, deFora: oPluvial)));
            Assert.Equal(cabeUm + "; porta 30 na frente", TextoDaDescida.Motivo(Para(MotivoDaDescida.Porta, "porta 30 (ARQ)", oPluvial)));
            Assert.Equal(cabeUm + "; arquitetura não lida em Primeiro", TextoDaDescida.Motivo(NaoConferida(oPluvial)));
            Assert.Equal(cabeUm + "; em cima de bacia 88: confira", TextoDaDescida.Motivo(
                Descida(SituacaoDaDescida.ChegaAoFim, deFora: oPluvial), "em cima de bacia 88: confira"));
        }

        [Theory]
        [InlineData(1, "confira: cabe 1 de 2 tubos; ficou de fora o esgoto", RedeDaPrumada.Esgoto)]
        [InlineData(1, "confira: cabe 1 de 2 tubos; ficou de fora a gordura", RedeDaPrumada.Gordura)]
        [InlineData(1, "confira: cabe 1 de 2 tubos; ficou de fora o serviço", RedeDaPrumada.Servico)]
        [InlineData(1, "confira: cabe 1 de 3 tubos; ficaram de fora a ventilação e o pluvial", RedeDaPrumada.Ventilacao,
            RedeDaPrumada.Pluvial)]
        [InlineData(2, "confira: cabem 2 de 4 tubos; ficaram de fora 2 de esgoto", RedeDaPrumada.Esgoto, RedeDaPrumada.Esgoto)]
        [InlineData(1, "confira: cabe 1 de 5 tubos; ficaram de fora 2 de esgoto, a ventilação e o pluvial", RedeDaPrumada.Esgoto,
            RedeDaPrumada.Ventilacao, RedeDaPrumada.Esgoto, RedeDaPrumada.Pluvial)]
        public void NomesDosTubosDeFora(int cabem, string esperado, params RedeDaPrumada[] deFora) =>
            Assert.Equal(esperado, TextoDaDescida.Motivo(Descida(SituacaoDaDescida.ChegaAoFim,
                tubos: Enumerable.Repeat(Tubo(RedeDaPrumada.Esgoto, 1100), cabem).ToArray(), deFora: DeFora(deFora))));

        [Theory]
        [InlineData(MotivoDaDescida.PoucaFolga, "viga 7 (EST)", 12.0, "folga de 1,2 cm até viga 7 (Térreo)")]
        [InlineData(MotivoDaDescida.PoucaFolga, "viga 7 (EST)", 12.96, "folga de 1,2 cm até viga 7 (Térreo)")] // para baixo
        [InlineData(MotivoDaDescida.PoucaFolga, "viga 7 (EST)", 11.9999999999, "folga de 1,2 cm até viga 7 (Térreo)")] // ruído
        [InlineData(MotivoDaDescida.PoucaFolga, "viga 7 (EST)", 0.0, "folga de 0 cm até viga 7 (Térreo)")]
        [InlineData(MotivoDaDescida.PoucaFolga, "viga 7 (EST)", 0.21, "folga de 0,2 mm até viga 7 (Térreo)")]
        [InlineData(MotivoDaDescida.PoucaFolga, "viga 7 (EST)", 0.08, "folga de menos de 0,1 mm até viga 7 (Térreo)")]
        [InlineData(MotivoDaDescida.DentroDaParede, "parede 12 (ARQ)", 50.0, "5 cm em parede 12 (Térreo)")]
        [InlineData(MotivoDaDescida.DentroDaParede, "parede 12 (ARQ)", 50.04, "5,1 cm em parede 12 (Térreo)")] // para cima
        [InlineData(MotivoDaDescida.DentroDaParede, "parede 12 (ARQ)", 50.0000000001, "5 cm em parede 12 (Térreo)")] // ruído
        [InlineData(MotivoDaDescida.VidroDeBox, "vidro de box 9 (ARQ)", null, "vidro de box 9 (Térreo)")]
        [InlineData(MotivoDaDescida.Bancada, "bancada 31 (ARQ)", null, "bancada 31 (Térreo)")]
        [InlineData(MotivoDaDescida.ForaDaLaje, null, null, "fora da laje (Térreo)")]
        [InlineData(MotivoDaDescida.VigaNoSolo, "viga 7 (EST)", 30.8, "viga 7 no piso de Térreo: o tubo entra 3,1 cm nela")]
        [InlineData(MotivoDaDescida.EstruturaNaoLida, null, null, "estrutura não lida em Térreo")]
        [InlineData(MotivoDaDescida.PoucaFolga, "", 12.0, "folga de 1,2 cm até estrutura (Térreo)")] // sem peça, o nome do motivo
        [InlineData(MotivoDaDescida.DentroDaParede, null, 50.0, "5 cm em parede (Térreo)")]
        [InlineData(MotivoDaDescida.VidroDeBox, "", null, "vidro de box (Térreo)")]
        [InlineData(MotivoDaDescida.Bancada, null, null, "bancada (Térreo)")]
        [InlineData(MotivoDaDescida.VigaNoSolo, "", 30.8, "viga no piso de Térreo: o tubo entra 3,1 cm nela")]
        public void AvisoNumPavimento(MotivoDaDescida motivo, string peca, double? medidaMm, string esperado) =>
            Assert.Equal("confira: " + esperado, TextoDaDescida.Motivo(Chega(Aviso(motivo, peca, medidaMm, Terreo))));

        [Fact]
        public void AvisoEmVariosPavimentosSaiUmaVez()
        {
            void Confere(string esperado, ObstaculoDaDescida[] avisos) =>
                Assert.Equal("confira: " + esperado, TextoDaDescida.Motivo(Chega(avisos)));
            Confere("folga de 1,2 cm ou mais até a estrutura (3 pavimentos)", EmVarios(3, MotivoDaDescida.PoucaFolga, "viga", 11));
            Confere("até 5 cm em parede (9 pavimentos)", EmVarios(9, MotivoDaDescida.DentroDaParede, "parede", 41));
            Confere("vidro de box (4 pavimentos)", EmVarios(4, MotivoDaDescida.VidroDeBox, "vidro de box"));
            Confere("bancada (4 pavimentos)", EmVarios(4, MotivoDaDescida.Bancada, "bancada"));
            Confere("fora da laje (2 pavimentos)", EmVarios(2, MotivoDaDescida.ForaDaLaje));
            Confere("estrutura não lida em 3 pavimentos", EmVarios(3, MotivoDaDescida.EstruturaNaoLida));
        }

        [Fact]
        public void DoisTubosNoMesmoPavimentoSaoUmAvisoComAPiorMedida()
        {
            Assert.Equal("confira: folga de 0,5 cm até pilar 3 (Térreo)", TextoDaDescida.Motivo(Chega(
                Aviso(MotivoDaDescida.PoucaFolga, "viga 7 (EST)", 12, Terreo),
                Aviso(MotivoDaDescida.PoucaFolga, "pilar 3 (EST)", 5, Terreo))));
            Assert.Equal("confira: 8 cm em parede 13 (Térreo)", TextoDaDescida.Motivo(Chega(
                Aviso(MotivoDaDescida.DentroDaParede, "parede 12 (ARQ)", 50, Terreo),
                Aviso(MotivoDaDescida.DentroDaParede, "parede 13 (ARQ)", 80, Terreo))));
        }

        [Fact]
        public void ObservacaoDeCadaSituacao()
        {
            Assert.Equal("Reto até o teto: Térreo (porta 30 na frente).",
                TextoDaDescida.Observacao(Para(MotivoDaDescida.Porta, "porta 30 (ARQ)")));
            Assert.Equal("Reto até a saída: teto Subsolo.", TextoDaDescida.Observacao(Chega()));
            Assert.Equal("Reto até a saída: solo.", TextoDaDescida.Observacao(Descida(SituacaoDaDescida.ChegaAoFim, caminho: AteOSolo)));
            Assert.Equal("Não desce: viga 7.", TextoDaDescida.Observacao(NaoDesce(MotivoDaDescida.Estrutura, "viga 7 (EST)")));
            Assert.Equal("Descida não conferida: arquitetura não lida em Primeiro.", TextoDaDescida.Observacao(NaoConferida()));
            Assert.Equal("Reto até a saída: teto Subsolo. Cabe 1 de 2 tubos; ficou de fora o pluvial.",
                TextoDaDescida.Observacao(Descida(SituacaoDaDescida.ChegaAoFim, deFora: DeFora(RedeDaPrumada.Pluvial))));
        }

        [Fact]
        public void SemTuboNaContaDizPorQue()
        {
            DescidaReta SemTubo(int ventilacaoAte, params RedeDaPrumada[] deFora) => Descida(SituacaoDaDescida.NaoConferida,
                tubos: new TuboDaDescida[0], ventilacaoAte: ventilacaoAte, deFora: DeFora(deFora));

            DescidaReta soVentilacao = SemTubo(ventilacaoAte: 0);
            Assert.Equal("não conferida", TextoDaDescida.Valor(soVentilacao));
            Assert.Equal("ventilação sem aparelho embaixo", TextoDaDescida.Motivo(soVentilacao));
            Assert.Equal(new[]
            {
                "Descida não conferida: ventilação sem aparelho embaixo.",
                "Ventilação fora da conta: nenhum aparelho a até 3 m embaixo. Reserve o lugar dela no shaft.",
            }, TextoDaDescida.Detalhes(soVentilacao, Shaft));

            DescidaReta nenhumCabe = SemTubo(ventilacaoAte: 2, RedeDaPrumada.Esgoto, RedeDaPrumada.Pluvial);
            Assert.Equal("confira: cabe 0 de 2 tubos; ficaram de fora o esgoto e o pluvial", TextoDaDescida.Motivo(nenhumCabe));
            Assert.Equal(new[]
            {
                "Descida não conferida. Cabe 0 de 2 tubos; ficaram de fora o esgoto e o pluvial.",
                "Com 0,35 m de comprimento, cabem todos.",
            }, TextoDaDescida.Detalhes(nenhumCabe, Shaft));
            Assert.Equal("confira: cabe 0 de 1 tubo; ficou de fora o esgoto", TextoDaDescida.Motivo(SemTubo(2, RedeDaPrumada.Esgoto)));
        }

        private static readonly TuboDaDescida[] PluvialAEsquerda =
            { Tubo(RedeDaPrumada.Esgoto, 1689.2), Tubo(RedeDaPrumada.Pluvial, 1577.6) };

        [Fact]
        public void DetalhesTrazemAPecaInteiraETodosOsPavimentos()
        {
            ObstaculoDaDescida porta = Aviso(MotivoDaDescida.Porta, "porta 30 (ARQ)", null, Terreo);
            DescidaReta descida = Descida(SituacaoDaDescida.Para, Terreo, porta, new[]
            {
                Aviso(MotivoDaDescida.PoucaFolga, "viga 7 (EST)", 12, Primeiro),
                Aviso(MotivoDaDescida.DentroDaParede, "parede 12 (ARQ)", 42, "Tipo 9"),
                Aviso(MotivoDaDescida.DentroDaParede, "parede 12 (ARQ)", 50, Tipo2),
                Aviso(MotivoDaDescida.DentroDaParede, "parede 13 (ARQ)", 30, Primeiro),
            }, PluvialAEsquerda.Append(Tubo(RedeDaPrumada.Ventilacao, 1466)).ToArray(), ventilacaoAte: 2);
            Assert.Equal(new[]
            {
                "Reto até o teto: Térreo (porta 30 (ARQ) na frente).",
                "Folga de 1,2 cm até viga 7 (EST) (Primeiro).",
                "Até 5 cm em parede (Tipo 9, Tipo 2 e Primeiro).",
                "Tubos, da esquerda de quem olha para a parede: ventilação a 0,47 m, pluvial a 0,58 m e esgoto a 0,69 m da ponta.",
                "Ventilação até Primeiro.",
            }, TextoDaDescida.Detalhes(descida, Shaft));
        }

        [Fact]
        public void DetalhesDaEstruturaNaoLidaDizemOsPavimentos()
        {
            IReadOnlyList<string> detalhes = TextoDaDescida.Detalhes(Chega(EmVarios(3, MotivoDaDescida.EstruturaNaoLida)), Shaft);
            Assert.Equal("Estrutura não lida em Tipo 1, Tipo 2 e Tipo 3.", detalhes[1]);
        }

        [Fact]
        public void DetalhesSemAparelhoEmbaixo()
        {
            Assert.Equal(new[]
            {
                "Reto até a saída: teto Subsolo.",
                "Tubos, da esquerda de quem olha para a parede: pluvial a 0,58 m e esgoto a 0,69 m da ponta.",
                "Ventilação fora da conta: nenhum aparelho a até 3 m embaixo. Reserve o lugar dela no shaft.",
            }, TextoDaDescida.Detalhes(Descida(SituacaoDaDescida.ChegaAoFim, tubos: PluvialAEsquerda), Shaft));
        }

        [Fact]
        public void DetalhesDizemOComprimentoEmQueCabemTodos()
        {
            // 344,8 mm, para cima; a ventilação que ficou de fora não desce com os outros
            ObstaculoDaDescida viga = Aviso(MotivoDaDescida.Estrutura, "viga 7 (EST)", null, Tipo3);
            Assert.Equal(new[]
            {
                "Não desce: viga 7 (EST). Cabe 1 de 3 tubos; ficaram de fora a ventilação e o pluvial.",
                "Tubo: esgoto a 0,69 m da ponta esquerda de quem olha para a parede.",
                "Com 0,35 m de comprimento, cabem todos.",
            }, TextoDaDescida.Detalhes(Descida(SituacaoDaDescida.NaoDesce, null, viga, ventilacaoAte: 2,
                deFora: DeFora(RedeDaPrumada.Ventilacao, RedeDaPrumada.Pluvial)), Shaft));
            // o ruído da soma não sobe um centímetro
            Assert.Contains("Com 0,34 m de comprimento, cabem todos.", TextoDaDescida.Detalhes(Descida(SituacaoDaDescida.ChegaAoFim,
                deFora: DeFora(RedeDaPrumada.Pluvial), comprimentoParaTodosMm: 340.0000000001), Shaft));
        }

        [Fact]
        public void DetalhesDizemQuandoAFilaSaiDoMeioDaProfundidade()
        {
            var vao = new LocalDeShaft(Shaft.Centro, Shaft.Direcao, new DimensoesDoShaft(700, 450), null, -1, doUsuario: false);
            // A parede do fundo fica ao norte.
            IReadOnlyList<string> Com(double paraOSulMm)
            {
                var tubo = new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, new Ponto(vao.Centro.X, vao.Centro.Y - paraOSulMm, 0));
                return TextoDaDescida.Detalhes(Descida(SituacaoDaDescida.ChegaAoFim, tubos: new[] { tubo }), vao);
            }
            Assert.DoesNotContain(Com(0), d => d.Contains("profundidade"));
            Assert.Contains("Eixo a 0,06 m da parede do fundo, fora do meio da profundidade.", Com(-164.2));
            Assert.Contains("Eixo a 0,39 m da parede do fundo, fora do meio da profundidade.", Com(164.2));
        }

        [Fact]
        public void AEsquerdaEADeQuemOlhaParaAParede()
        {
            // o mesmo shaft com a frente para o norte: quem olha para a parede tem o leste à esquerda
            var virado = new LocalDeShaft(Shaft.Centro, new Ponto(-1, 0, 0), Shaft.Dimensoes, null, -1, doUsuario: false);
            Assert.Contains("Tubos, da esquerda de quem olha para a parede: esgoto a 0,06 m e pluvial a 0,17 m da ponta.",
                TextoDaDescida.Detalhes(Descida(SituacaoDaDescida.ChegaAoFim, tubos: PluvialAEsquerda), virado));
        }
    }
}
