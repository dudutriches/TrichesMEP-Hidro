using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>No prédio fictício, o pilar P1 fica de (4850, 3850) a (5150, 4150).</summary>
    public sealed class TextoDeShaftsTests
    {
        private static readonly DimensoesDoShaft Lado210 = new DimensoesDoShaft(210, 210);

        private static PrumadaDeEntrada[] UmaPrumada() =>
            new[] { new PrumadaDeEntrada("A", RedeDaPrumada.Esgoto, new Ponto(1000, 4000, 0), 100, null, null) };

        private static GeradorDeCandidatos Gerador(params ShaftExistente[] existentes) =>
            new GeradorDeCandidatos(PredioFicticio.Padrao(), null, false, new RegiaoEmPlanta[0], existentes, UmaPrumada());

        /// <summary>Local cuja frente olha para este ângulo, contado do leste em sentido anti-horário.</summary>
        private static LocalDeShaft Local(string apoio = null, double frenteEmGraus = 90, bool doUsuario = false)
        {
            double angulo = frenteEmGraus * Math.PI / 180;
            return new LocalDeShaft(new Ponto(0, 0, 0), new Ponto(-Math.Sin(angulo), Math.Cos(angulo), 0), Lado210, apoio,
                apoio == null ? -1 : 0, doUsuario);
        }

        private static LocalAnalisado Analisado(VerificacaoDoLocal verificacao, params Rota[] rotas) =>
            new LocalAnalisado(Local(), verificacao, rotas, null, verificacao.Avisos, redes: 1);

        private static LocalAnalisado Viavel(double comprimentoMm = 12400, double sobraMm = 150, int vigas = 0,
            string jaInserido = null, int avisos = 0) => Analisado(
                new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, jaInserido, Enumerable.Repeat("aviso", avisos).ToArray()),
                new Rota(new Ponto[0], comprimentoMm, sobraMm, Enumerable.Range(1, vigas).Select(v => $"Viga {v}").ToArray(),
                    new string[0]));

        private static LocalAnalisado Reprovado(MotivoDeDescarte motivo, string referencia = null, string jaInserido = null) =>
            Analisado(new VerificacaoDoLocal(motivo, referencia, jaInserido, new string[0]));

        private static FaixaDeAltura Entreforro(params double[] toposDoForroMm)
        {
            double larguraMm = 10000.0 / toposDoForroMm.Length;
            return new AlturasDoPavimento(PredioFicticio.Com(toposDoForroMm.Select((topoMm, i) => PredioFicticio.Bloco($"F{i + 1}",
                CategoriaDoPrisma.Forro, i * larguraMm, 0, (i + 1) * larguraMm, 8000, topoMm - 50, topoMm)).ToArray()),
                AlturasInformadas.Nenhuma).Entreforro;
        }

        [Theory]
        [InlineData("Aprovado", SituacaoDoShaft.Aprovado)]
        [InlineData(" descartado ", SituacaoDoShaft.Descartado)]
        public void LeASituacaoPeloNome(string texto, SituacaoDoShaft esperada) =>
            Assert.Equal(esperada, TextoDeShafts.SituacaoDe(texto));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("1")] // o número de Aprovado
        [InlineData("Em obra")]
        public void SituacaoVaziaOuDesconhecidaContaComoSugerido(string texto) =>
            Assert.Equal(SituacaoDoShaft.Sugerido, TextoDeShafts.SituacaoDe(texto));

        [Theory]
        [InlineData(RedeDaPrumada.Esgoto, "Esgoto")]
        [InlineData(RedeDaPrumada.Gordura, "Gordura")]
        [InlineData(RedeDaPrumada.Servico, "Serviço")]
        [InlineData(RedeDaPrumada.Ventilacao, "Ventilação")]
        [InlineData(RedeDaPrumada.Pluvial, "Pluvial")]
        public void CadaRedeTemOSeuNome(RedeDaPrumada rede, string esperado) => Assert.Equal(esperado, TextoDeShafts.DaRede(rede));

        private static string DoTamanhoJusto(int tubos, double externoMm, double larguraMm, double profundidadeMm) =>
            TextoDeShafts.DoTamanhoJusto(new DimensoesDoShaft(larguraMm, profundidadeMm), Enumerable.Repeat(new PrumadaDeEntrada("A",
                RedeDaPrumada.Esgoto, new Ponto(1000, 4000, 0), 100, externoMm, null), tubos).ToList());

        [Theory]
        [InlineData(1, 110, 169, 210, "0,17 × 0,17")] // falta na largura
        [InlineData(1, 110, 210, 130, "0,17 × 0,17")] // e na profundidade
        [InlineData(2, 110, 370, 130, "0,31 × 0,17")]
        [InlineData(3, 114.3, 460, 210, "0,463 × 0,175")] // 462,9 × 174,3 mm: para cima, senão o tamanho escrito ainda seria justo
        public void TamanhoJustoDizOMenorQueEncostaNaEstrutura(int tubos, double externoMm, double larguraMm, double profundidadeMm,
            string menor) => Assert.Equal("Shaft justo: há tubo a menos de 0,03 m da borda, e a borda perto do tubo não encosta em viga, " +
                $"pilar nem parede estrutural. Para encostar, use {menor} m ou mais.",
                DoTamanhoJusto(tubos, externoMm, larguraMm, profundidadeMm));

        [Theory]
        [InlineData(1, 110, 210, 210)] // o sugerido
        [InlineData(1, 110, 170, 170)] // 30 mm do tubo à borda, a folga que ele guarda da estrutura
        [InlineData(3, 114.3, 462.9, 174.3)] // os mesmos 30, com o ruído da conta
        [InlineData(3, 114.3, 463, 175)]
        public void ComAFolgaDoTuboOTamanhoNaoEhJusto(int tubos, double externoMm, double larguraMm, double profundidadeMm) =>
            Assert.Null(DoTamanhoJusto(tubos, externoMm, larguraMm, profundidadeMm));

        [Fact]
        public void FaixaMostraDoMenorAoMaior() => Assert.Equal("0,30 a 0,45 m (lido)", TextoDeShafts.DaFaixa(Entreforro(2550, 2700)));

        [Theory]
        [InlineData(2550)]
        [InlineData(2546)] // 0,454 m
        public void FaixaDeUmTextoSoSaiUmaVez(double outroTopoMm) =>
            Assert.Equal("0,45 m (lido)", TextoDeShafts.DaFaixa(Entreforro(2550, outroTopoMm)));

        [Fact]
        public void FaixaInformadaDizQueFoiInformada() => Assert.Equal("2,60 m (informado)", TextoDeShafts.DaFaixa(
            new AlturasDoPavimento(PredioFicticio.SemForro(), new AlturasInformadas(2600, null, false, false)).PeDireito));

        [Fact]
        public void SemMedidaAFaixaDizQueNaoFoiLida() => Assert.Equal("não lido",
            TextoDeShafts.DaFaixa(new AlturasDoPavimento(PredioFicticio.SemForro(), AlturasInformadas.Nenhuma).PeDireito));

        [Theory]
        [InlineData(0, "leste")]
        [InlineData(45, "nordeste")]
        [InlineData(90, "norte")]
        [InlineData(135, "noroeste")]
        [InlineData(180, "oeste")]
        [InlineData(225, "sudoeste")]
        [InlineData(270, "sul")]
        [InlineData(315, "sudeste")]
        [InlineData(22, "leste")]
        [InlineData(23, "nordeste")]
        [InlineData(181, "oeste")]
        [InlineData(337, "sudeste")]
        [InlineData(338, "leste")]
        public void AFaceEUmDosOitoSetoresDaFrente(double frenteEmGraus, string esperada) =>
            Assert.Equal($"Pilar 1234, face {esperada}", TextoDeShafts.DoLocal(Local("Pilar 1234", frenteEmGraus)));

        [Fact]
        public void AFaceDeUmPilarEOLadoEmQueOShaftFica()
        {
            var lados = new HashSet<string>();
            foreach (LocalDeShaft local in Gerador().Gerar(Lado210))
            {
                string lado = local.Centro.Y > 4150 ? "norte" : local.Centro.Y < 3850 ? "sul" : local.Centro.X > 5150 ? "leste" : "oeste";
                Assert.Equal($"P1, face {lado}", TextoDeShafts.DoLocal(local));
                lados.Add(lado);
            }
            Assert.Equal(4, lados.Count);
        }

        [Fact]
        public void SemApoioOLocalESolto()
        {
            Assert.Equal("Solto no ambiente", TextoDeShafts.DoLocal(Local()));
            Assert.Equal("Meu ponto, solto", TextoDeShafts.DoLocal(Local(doUsuario: true)));
        }

        [Fact]
        public void PontoDoUsuarioDizQueEDele() =>
            Assert.Equal("Meu ponto, Pilar 1234, face norte", TextoDeShafts.DoLocal(Local("Pilar 1234", doUsuario: true)));

        [Theory]
        [InlineData(150.4, 150)]
        [InlineData(19.97, 19)]
        [InlineData(19.9999999, 20)] // 20 com o ruído da conta
        [InlineData(20.0000001, 20)]
        [InlineData(0, 0)]
        [InlineData(-135.8, -136)]
        [InlineData(-136.0000001, -136)]
        public void SobraInteiraArredondaParaBaixoSemORuido(double sobraMm, double esperada) =>
            Assert.Equal(esperada, TextoDeShafts.SobraInteiraMm(Viavel(sobraMm: sobraMm)));

        [Fact]
        public void ReprovadoNaoTemSobraInteira() => Assert.Null(TextoDeShafts.SobraInteiraMm(Reprovado(MotivoDeDescarte.ForaDaLaje)));

        [Theory]
        [InlineData(12400, 0, 150.4, "12,4 m   0 vigas   sobra 15 cm")]
        [InlineData(16760, 1, 30, "16,8 m   1 viga   sobra 3 cm")]
        [InlineData(8000, 2, 19.97, "8,0 m   2 vigas   sobra 1,9 cm")] // nunca 2 cm: este local recebe o aviso de sobra pequena
        [InlineData(8000, 0, 0, "8,0 m   0 vigas   sobra 0 cm")]
        [InlineData(8000, 1, -135.8, "8,0 m   1 viga   forro 13,6 cm mais baixo")] // os 136 mm do aviso
        public void LinhaDoViavelTrazComprimentoVigasESobra(double comprimentoMm, int vigas, double sobraMm, string esperada) =>
            Assert.Equal(esperada, TextoDeShafts.DaLinha(Viavel(comprimentoMm, sobraMm, vigas)));

        [Theory]
        [InlineData("SH-01", "12,4 m   0 vigas   sobra 15 cm   já inserido: SH-01")]
        [InlineData("", "12,4 m   0 vigas   sobra 15 cm   já inserido")] // família com o código vazio
        public void LinhaDoJaInseridoTerminaComOCodigo(string codigo, string esperada) =>
            Assert.Equal(esperada, TextoDeShafts.DaLinha(Viavel(jaInserido: codigo)));

        [Fact]
        public void LinhaDoReprovadoEOMotivo()
        {
            Assert.Equal("Ocupado por Pilar 1234.", TextoDeShafts.DaLinha(Reprovado(MotivoDeDescarte.Obstruido, "Pilar 1234")));
            Assert.Equal("Ocupado por Pilar 1234.   já inserido: SH-01",
                TextoDeShafts.DaLinha(Reprovado(MotivoDeDescarte.Obstruido, "Pilar 1234", "SH-01")));
        }

        [Fact]
        public void SituacaoJuntaTudoNaOrdem()
        {
            Assert.Null(TextoDeShafts.DaSituacao(Viavel(), conferido: true));
            Assert.Null(TextoDeShafts.DaSituacao(Viavel(sobraMm: -0.0000001), conferido: true)); // só ruído: a linha diz "sobra 0 cm"
            Assert.Equal("não conferido", TextoDeShafts.DaSituacao(Viavel(), conferido: false));
            Assert.Equal("1 aviso", TextoDeShafts.DaSituacao(Viavel(avisos: 1), conferido: true));
            Assert.Equal("já inserido: SH-01, forro mais baixo, não conferido, 2 avisos",
                TextoDeShafts.DaSituacao(Viavel(sobraMm: -135.8, jaInserido: "SH-01", avisos: 2), conferido: false));
            Assert.Equal("Ocupado por Pilar 1234.\njá inserido, não conferido",
                TextoDeShafts.DaSituacao(Reprovado(MotivoDeDescarte.Obstruido, "Pilar 1234", ""), conferido: false));
        }

        [Fact]
        public void ViavelNaoTemMotivo() => Assert.Null(TextoDeShafts.DoMotivo(Viavel()));

        [Theory]
        [InlineData(MotivoDeDescarte.ForaDaLaje, "laje do pavimento", "Fora da laje do pavimento.", "")]
        [InlineData(MotivoDeDescarte.ForaDaLaje, "laje do teto", "Fora da laje do teto.", "")]
        [InlineData(MotivoDeDescarte.ForaDaLaje, null, "Fora da laje.", "")]
        [InlineData(MotivoDeDescarte.AreaSemShaft, null, "Em área sem shaft, marcada na planta ou vaga do modelo.", "")]
        [InlineData(MotivoDeDescarte.AreaSemShaft, "Escada 77", "Sobre Escada 77.", "")]
        [InlineData(MotivoDeDescarte.Obstruido, "SH-02", "Ocupado por SH-02.", "")]
        [InlineData(MotivoDeDescarte.PortaOuJanela, "Porta 55", "Na frente de Porta 55, a menos de 60 cm.", "")]
        [InlineData(MotivoDeDescarte.VigaDoPiso, "Viga 9", "Viga 9, na laje do pavimento, impede a descida.", " Mude o shaft de lugar.")]
        [InlineData(MotivoDeDescarte.EstruturaAbaixo, "Pilar 3", "Pilar 3, no pavimento de baixo, impede a descida.",
            " Mude o shaft de lugar.")]
        [InlineData(MotivoDeDescarte.SemFolga, "Pilar 4", "Pilar 4 fica a menos de 3 cm do tubo.", "")]
        [InlineData(MotivoDeDescarte.SemRota, "Esgoto 12", "Nenhuma rota de Esgoto 12 até o shaft.", " Confira no caminho a laje, o " +
            "forro, viga, pilar, parede estrutural, modelo genérico, escada, área sem tubo e shaft aprovado.")]
        [InlineData(MotivoDeDescarte.SemRota, "destino", "Nenhuma rota do shaft até o destino.", " Confira no caminho, no pavimento de " +
            "baixo, a laje, o forro, viga, pilar, parede estrutural, modelo genérico, escada, área sem tubo e shaft aprovado.")]
        [InlineData(MotivoDeDescarte.SemQueda, "Esgoto 12", "Nenhuma rota com queda encontrada para Esgoto 12, nem com o forro 30 cm " +
            "mais baixo.", " Escolha um lugar mais perto da prumada.")]
        [InlineData(MotivoDeDescarte.SemQueda, "destino", "Nenhuma rota com queda encontrada até o destino.", " Baixe o forro do " +
            "pavimento de baixo ou tente um lugar mais perto do destino.")]
        public void CadaMotivoDizACausaEOQueFazer(MotivoDeDescarte motivo, string referencia, string causa, string acao)
        {
            LocalAnalisado local = Reprovado(motivo, referencia);
            Assert.Equal(causa + acao, TextoDeShafts.DoMotivo(local));
            Assert.Equal(causa, TextoDeShafts.DaSituacao(local, conferido: true)); // na coluna estreita da lista, só a causa
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void ShaftAprovadoSemCodigoTambemOcupaOLugar(string codigo)
        {
            var local = new LocalDeShaft(new Ponto(2000, 2000, 0), new Ponto(1, 0, 0), Lado210, null, -1, doUsuario: true);
            VerificacaoDoLocal verificacao = Gerador(new ShaftExistente(codigo, SituacaoDoShaft.Aprovado, local.Retangulo)).Verificar(local);
            Assert.Equal("Ocupado por um shaft aprovado.", TextoDeShafts.DoMotivo(Analisado(verificacao)));
        }

        /// <summary>A palavra que marca o destino é particular da análise: aqui ela vem de uma análise de verdade.</summary>
        [Fact]
        public void DestinoInalcancavelNaoViraNomeDePrumada()
        {
            RegiaoEmPlanta Area(double x0, double y0, double x1, double y1) => new RegiaoEmPlanta(PredioFicticio.Retangulo(x0, y0, x1, y1));
            var abaixo = new PavimentoLido(-3150, 0, PredioFicticio.Padrao().Elementos
                .Select(e => new Prisma(e.Referencia, e.Categoria, e.Regiao, e.FundoMm - 3150, e.TopoMm - 3150)).ToList());
            var pedido = new PedidoDeAnalise(PredioFicticio.Padrao(), abaixo, null, null, UmaPrumada(), Lado210,
                AnaliseDeShafts.DescidaPadraoMm, new RegiaoEmPlanta[0], new[] { Area(7000, 0, 7500, 8000) },
                new[] { Area(9000, 0, 10000, 8000) }, new ShaftExistente[0], new[] { new Ponto(4000, 1000, 0) }, new string[0]);

            LocalAnalisado meuPonto = AnaliseDeShafts.Executar(pedido, null, CancellationToken.None).Locais.Single();

            Assert.Equal("Nenhuma rota do shaft até o destino. Confira no caminho, no pavimento de baixo, a laje, o forro, viga, pilar, " +
                "parede estrutural, modelo genérico, escada, área sem tubo e shaft aprovado. A busca pode não ver passagem de menos de 27 cm.",
                TextoDeShafts.DoMotivo(meuPonto));
        }

        [Fact]
        public void MotivoMaisFrequenteContaPeloMotivoENaoPelaReferencia()
        {
            var descartados = Enumerable.Range(1, 41).Select(i => Reprovado(MotivoDeDescarte.PortaOuJanela, $"Porta {i}"))
                .Concat(Enumerable.Repeat(Reprovado(MotivoDeDescarte.Obstruido, "Pilar 1"), 19)).ToList();
            Assert.Equal("Nenhum local serviu. Motivo mais comum: na frente de porta ou janela (41 de 60). Veja cada um em Descartados " +
                "ou use Meu ponto.", TextoDeShafts.DoMotivoMaisFrequente(descartados));
            // as duas lajes contam juntas
            Assert.Contains("fora do contorno da laje (2 de 3)", TextoDeShafts.DoMotivoMaisFrequente(new[]
            {
                Reprovado(MotivoDeDescarte.ForaDaLaje, "laje do pavimento"), Reprovado(MotivoDeDescarte.AreaSemShaft),
                Reprovado(MotivoDeDescarte.ForaDaLaje, "laje do teto"),
            }));
        }

        [Theory]
        [InlineData(MotivoDeDescarte.ForaDaLaje, "fora do contorno da laje")]
        [InlineData(MotivoDeDescarte.AreaSemShaft, "em área sem shaft, vaga ou escada")]
        [InlineData(MotivoDeDescarte.Obstruido, "ocupado por outro elemento")]
        [InlineData(MotivoDeDescarte.PortaOuJanela, "na frente de porta ou janela")]
        [InlineData(MotivoDeDescarte.VigaDoPiso, "viga na laje do pavimento")]
        [InlineData(MotivoDeDescarte.EstruturaAbaixo, "estrutura no pavimento de baixo")]
        [InlineData(MotivoDeDescarte.SemFolga, "estrutura a menos de 3 cm do tubo")]
        [InlineData(MotivoDeDescarte.SemRota, "nenhuma rota encontrada")]
        [InlineData(MotivoDeDescarte.SemQueda, "nenhuma rota com queda encontrada")]
        public void CadaMotivoTemUmNomeCurto(MotivoDeDescarte motivo, string esperado) => Assert.Equal(
            $"Nenhum local serviu. Motivo mais comum: {esperado} (1 de 1). Veja cada um em Descartados ou use Meu ponto.",
            TextoDeShafts.DoMotivoMaisFrequente(new[] { Reprovado(motivo, "X1") }));

        [Fact]
        public void NoEmpateValeOMotivoConferidoPrimeiro() => Assert.Contains("na frente de porta ou janela (1 de 2)",
            TextoDeShafts.DoMotivoMaisFrequente(new[]
                { Reprovado(MotivoDeDescarte.SemRota, "A"), Reprovado(MotivoDeDescarte.PortaOuJanela, "Porta 1") }));

        [Fact]
        public void SemDescartadosNaoHaMotivoMaisFrequente() =>
            Assert.Equal("Nenhum local serviu.", TextoDeShafts.DoMotivoMaisFrequente(new LocalAnalisado[0]));

        [Fact]
        public void ARecusaDaInsercaoDizQueOModeloNaoMudouEPorQue() => Assert.Equal(
            "Nenhum shaft foi inserido, e o modelo não foi alterado. A planta foi apagada.",
            TextoDeShafts.DoNaoInserido(new InvalidOperationException("A planta foi apagada.")));

        [Fact]
        public void AFalhaInesperadaDaInsercaoMandaLerOLogENaoTrazONomeDoParametro() => Assert.Equal(
            "Nenhum shaft foi inserido, e o modelo não foi alterado. O ponto não serve. Os detalhes estão no log.",
            TextoDeShafts.DoNaoInserido(new ArgumentException("O ponto não serve.", "ponto")));

        [Theory]
        [InlineData("Abra a planta de Tipo 1 ou de Térreo para ver o local.", "Tipo 1", "Térreo")]
        [InlineData("Abra a planta de Subsolo para ver o local.", "Subsolo")] // sem pavimento de baixo
        [InlineData(null)] // os dois níveis foram apagados
        public void ForaDasPlantasDoLocalOTextoDizQualAbrir(string esperado, params string[] niveis) =>
            Assert.Equal(esperado, TextoDeShafts.DasPlantas(niveis));

        [Theory]
        [InlineData(null)] // o projeto aberto
        [InlineData("Estrutura")]
        [InlineData("Torre (rev 2)")]
        public void ORecusadoVaiAoLogSemONomeDoVinculo(string vinculo)
        {
            string apoio = RegrasDaLeitura.Referencia(CategoriaDoPrisma.Pilar, "1234", 2, vinculo);
            Assert.Equal("Analise de novo. Local: Pilar 1234, parte 2, face norte.",
                TextoDeShafts.ParaOLog($"Analise de novo. Local: {TextoDeShafts.DoLocal(Local(apoio))}."));
        }

        [Theory]
        [InlineData(1, "O shaft entrou no modelo, mas a lista não foi atualizada. Analise de novo. Os detalhes estão no log.")]
        [InlineData(2, "Os 2 shafts entraram no modelo, mas a lista não foi atualizada. Analise de novo. Os detalhes estão no log.")]
        public void AFalhaDepoisDaInsercaoDizQuantosEntraram(int quantidade, string esperado) =>
            Assert.Equal(esperado, TextoDeShafts.DosInseridosForaDaLista(quantidade));
    }
}
