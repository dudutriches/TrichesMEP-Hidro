using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria.ApoioRamal;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class CapturaRamalTests
    {
        private static CapturaRamal Avaliar(PontaLivreRamal ponta, double declividade = 1) => CapturaRamal.Avaliar(Saida(declividade), ponta);

        private static PontaLivreRamal Boca(double z, double dn, DirecaoFluxoBoca fluxo, double queda = 0)
        {
            var p = Ponta(1000, 0, z, dn: dn, quedaPercentual: queda);
            return PontaLivreRamal.DePeca(p.TuboId, p.ConectorId, p.PosicaoMm, p.Direcao, dn, Sistema, fluxo);
        }

        [Fact]
        public void PecaNiveladaRecebeRamalADoisPorCentoNaSaidaENaChegadaMasLuvaNao()
        {
            var saida = SaidaRamal.DePeca(new Ponto(0, 0, 1000), 1, 0, Sistema, 50, 2, 100);
            Assert.True(TracadoRamal.SaidaDePecaAlinhada(1, 0, 0, 2, out double queda));
            Assert.Equal(0, queda);
            Assert.False(TracadoRamal.SaidaAlinhada(1, 0, 0, 2, out _));
            var captura = CapturaRamal.Avaliar(saida, Boca(980, 50, DirecaoFluxoBoca.Entrada));
            Assert.Null(captura.Recusa);
            Assert.Contains("boca da peça", captura.Aviso);
            Assert.DoesNotContain("luva", captura.Aviso);
            Assert.Equal(20, Assert.Single(captura.Alternativas).Rota.QuedaMm, 7);
            var tubo = Ponta(1000, 0, 980, dn: 50, quedaPercentual: 0);
            Assert.Contains("luva", CapturaRamal.Avaliar(saida, tubo).Recusa);
            Assert.Contains("transição", CapturaRamal.Avaliar(saida, Boca(980, 75, DirecaoFluxoBoca.Entrada)).Recusa);
        }

        [Theory]
        [InlineData(2, true)]
        [InlineData(2.001, false)]
        public void LimiteDaBolsaEmGrausValeNosDoisExtremos(double graus, bool aceita)
        {
            double queda = 100 * Math.Tan(graus * Math.PI / 180);
            Assert.Equal(aceita, TracadoRamal.SaidaDePecaAlinhada(1, 0, 0, queda, out _));
            var captura = Avaliar(Boca(1000 - 10 * queda, 100, DirecaoFluxoBoca.Indefinida), queda);
            Assert.Equal(aceita, captura.Recusa == null);
            Assert.Contains("boca da peça", captura.Recusa ?? captura.Aviso);
        }

        [Theory]
        [InlineData(false, DirecaoFluxoBoca.Saida, true, false)]
        [InlineData(false, DirecaoFluxoBoca.Entrada, false, true)]
        [InlineData(false, DirecaoFluxoBoca.Indefinida, true, true)]
        [InlineData(true, DirecaoFluxoBoca.Saida, false, true)]
        [InlineData(true, DirecaoFluxoBoca.Entrada, true, false)]
        [InlineData(true, DirecaoFluxoBoca.Indefinida, true, true)]
        public void FluxoDaBocaRespeitaOSentidoFisicoComoOrigemEDestino(bool contra, DirecaoFluxoBoca fluxo,
            bool aceitaOrigem, bool aceitaDestino)
        {
            Assert.Equal(aceitaOrigem, TracadoRamal.RecusaDeFluxo(fluxo, true, contra) == null);
            var boca = Boca(contra ? 1020 : 980, 100, fluxo);
            var destino = contra
                ? DestinoRamal.DoContraEscoamento(TracadoContraEscoamento.DaPonta(
                    Saida(2), -2, new[] { boca }, null, boca.PosicaoMm, 50, true, null))
                : DestinoRamal.Avaliar(Saida(2), new[] { boca }, boca.PosicaoMm, 50, true, null);
            Assert.True(destino.PontaApontada.BocaDePeca);
            Assert.Equal(fluxo, destino.PontaApontada.Fluxo);
            Assert.Equal(boca.PosicaoMm.Z, destino.PontaApontada.PosicaoMm.Z);
            Assert.Equal(aceitaDestino, destino.Alternativas.Any());
            if (!aceitaDestino) Assert.Contains(contra ? "entrada" : "saída", destino.SemRota);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void BocaAceitaAmpliacaoConcentricaOuPeloFundoMasNuncaReducao(bool contra, bool peloFundo)
        {
            int dn = contra ? 100 : 50;
            var saida = new SaidaRamal(new Ponto(0, 0, 1000), 1, 0, Sistema, dn, 2, 2 * dn);
            double cota = contra ? 1020 : 980;
            DestinoRamal Apontar(int alvo)
            {
                var boca = Boca(cota + (peloFundo ? (alvo - dn) / 2.0 : 0), alvo,
                    contra ? DirecaoFluxoBoca.Saida : DirecaoFluxoBoca.Entrada, contra ? -2 : 2);
                return contra ? DestinoRamal.DoContraEscoamento(TracadoContraEscoamento.DaPonta(
                    saida, -2, new[] { boca }, null, boca.PosicaoMm, 50, true, null))
                    : DestinoRamal.Avaliar(saida, new[] { boca }, boca.PosicaoMm, 50, true, null);
            }
            var destino = Apontar(contra ? 50 : 100);
            var opcao = Assert.Single(destino.Alternativas);
            var rota = opcao.Rota;
            Assert.Equal(dn, rota.DiametroMm);
            Assert.Equal(cota, (contra ? rota.PontosMm.First() : rota.PontosMm.Last()).Z, 7);
            string aviso = destino.AvisoPara(opcao, null);
            Assert.Contains("de DN 50 para DN 100", aviso);
            Assert.Equal(peloFundo, aviso.Contains("fundos alinhados"));
            var recusada = Apontar(contra ? 150 : 40);
            Assert.Empty(recusada.Alternativas);
            Assert.Contains("O traçado não insere redução.", recusada.SemRota);
        }

        [Theory]
        [InlineData(100, 1, 2)] // perto: o diâmetro do tubo manda
        [InlineData(100, 1, 20)] // afastado: 12 px × 20 mm/px
        [InlineData(100, 1.5, 20)] // tela a 150 %
        public void AlcanceDaCapturaEDozePixelsLogicosENuncaMenosQueOTubo(double dn, double escala, double mmPorPixel)
        {
            Assert.Equal(Math.Max(dn, 12 * escala * mmPorPixel), CapturaRamal.RaioMm(dn, escala, mmPorPixel));
            Assert.Equal(dn, CapturaRamal.RaioMm(dn, escala, 0));
        }

        [Fact]
        public void EscolheAPontaMaisProximaDentroDoRaio()
        {
            var pontas = new[] { Ponta(1000, 0, 990), Ponta(1050, 30, 990), Ponta(5000, 0, 950) };
            Assert.Same(pontas[1], CapturaRamal.MaisProxima(pontas, 1040, 30, 40));
            Assert.Same(pontas[0], CapturaRamal.MaisProxima(pontas, 1000, -39, 40));
            Assert.Null(CapturaRamal.MaisProxima(pontas, 1000, -41, 40));
            Assert.Null(CapturaRamal.MaisProxima(new PontaLivreRamal[0], 0, 0, 40));
        }

        [Fact]
        public void PontaRecusadaNaoEscondeACompativelNaMesmaPosicao()
        {
            // Tubo vertical ainda solto sobre a ponta do coletor: mesma posição em planta, lido depois dela.
            var coletor = Ponta(2000, 0, 980);
            var vertical = new PontaLivreRamal(12, 0, new Ponto(2000, 0, 1500), new Ponto(0, 0, -1), 100, Sistema);
            CapturaRamal captura = CapturaRamal.NoCursor(Saida(), new[] { coletor, vertical }, 2010, 0, 40);
            Assert.Same(coletor, captura.Ponta);
            Assert.Null(captura.Recusa);
            // Sem outra ponta que sirva, fica a recusa da mais próxima; fora do raio, nada.
            Assert.Contains("direção", CapturaRamal.NoCursor(Saida(), new[] { vertical }, 2010, 0, 40).Recusa);
            Assert.Null(CapturaRamal.NoCursor(Saida(), new[] { coletor, vertical }, 2100, 0, 40));
            // Nenhuma serve: fica o motivo da que chegou mais longe na validação (a cota do coletor), não o do tubo vertical.
            Assert.Contains("2 cm acima", CapturaRamal.NoCursor(Saida(), new[] { Ponta(2000, 0, 960), vertical }, 2010, 0, 40).Recusa);
            // Ponta de frente sem avanço para o desvio em S chegou mais longe que a prumada, em qualquer ordem de leitura.
            var deFrente = Ponta(699, 300, 1000 - (399 + 300 * Math.Sqrt(2)) / 100);
            var prumada = new PontaLivreRamal(12, 0, new Ponto(699, 300, 1500), new Ponto(0, 0, -1), 100, Sistema);
            Assert.Contains("trechos mínimos", CapturaRamal.NoCursor(Saida(), new[] { prumada, deFrente }, 699, 300, 40).Recusa);
            Assert.Contains("trechos mínimos", CapturaRamal.NoCursor(Saida(), new[] { deFrente, prumada }, 699, 300, 40).Recusa);
        }

        [Fact]
        public void EntreRecusasEmpilhadasValeADaQueChegouMaisLongeNaValidacao()
        {
            // Duas pontas na mesma posição em planta, a 0,2 %: uma 0,45 mm acima da cota da declividade, que passa da
            // conferência da cota e cai na rota exata (o trecho deixaria de descer); a outra 9,6 mm abaixo, recusada na
            // cota. Vale a recusa da primeira, em qualquer ordem de leitura.
            var quaseNaCota = Ponta(200, 0, 1000 - 200 * .002 + .45, quedaPercentual: .2);
            var abaixo = Ponta(200, 0, 990, quedaPercentual: .2);
            foreach (var pontas in new[] { new[] { quaseNaCota, abaixo }, new[] { abaixo, quaseNaCota } })
            {
                CapturaRamal captura = CapturaRamal.NoCursor(Saida(.2), pontas, 200, 0, 40);
                Assert.Same(quaseNaCota, captura.Ponta);
                Assert.Contains("trechos mínimos", captura.Recusa);
            }
            Assert.Contains("acima da ponta", Avaliar(abaixo, .2).Recusa);
        }

        [Fact]
        public void PontaDeFrenteSemAvancoParaODesvioEmSNaoCulpaADirecao()
        {
            // Paralela à saída e de frente para ela, na cota do desvio no final: só faltou 1 mm de avanço para o S.
            double z = 1000 - (399 + 300 * Math.Sqrt(2)) / 100;
            string recusa = Avaliar(Ponta(699, 300, z)).Recusa;
            Assert.Contains("trechos mínimos", recusa);
            Assert.DoesNotContain("direção", recusa);
            Assert.Null(Avaliar(Ponta(700, 300, 1000 - (400 + 300 * Math.Sqrt(2)) / 100)).Recusa);
        }

        [Fact]
        public void PontaEmLinhaRecebeARetaNaCotaDaDeclividade()
        {
            var captura = Avaliar(Ponta(2000, 0, 980));
            Assert.Null(captura.Recusa);
            Assert.Null(captura.Aviso);
            Assert.Equal(new[] { "reta" }, captura.Alternativas.Select(a => a.Id));
            Ponto fim = captura.Alternativas[0].Rota.PontosMm.Last();
            Assert.Equal(2000, fim.X, 6);
            Assert.Equal(980, fim.Z, 6);
        }

        [Fact]
        public void PontaParalelaDeslocadaSoAceitaAsRotasQueChegamNoEixoDela()
        {
            double comprimento = 2500 + 500 * Math.Sqrt(2);
            var captura = Avaliar(Ponta(3000, 500, 1000 - comprimento / 100));
            Assert.Null(captura.Recusa);
            // O desvio a 45° no final chegaria atravessado: fica fora.
            Assert.Equal(new[] { "45-inicio", "45-central" }, captura.Alternativas.Select(a => a.Id));
            Assert.All(captura.Alternativas, a => Assert.Equal(500, a.Rota.PontosMm.Last().Y, 6));
        }

        [Fact]
        public void PontaA45GrausSoAceitaODesvioNoFinal()
        {
            double comprimento = 2500 + 500 * Math.Sqrt(2);
            var captura = Avaliar(Ponta(3000, 500, 1000 - comprimento / 100, 1, 1));
            Assert.Null(captura.Recusa);
            Assert.Equal(new[] { "45-final" }, captura.Alternativas.Select(a => a.Id));
        }

        [Fact]
        public void RecusaOutroSistemaEOutroDnSemOferecerRota()
        {
            // O harness nativo reconhece as duas recusas por estes trechos (tests\nativo\contrato-do-produto.txt).
            var sistema = Avaliar(Ponta(2000, 0, 980, sistema: 8));
            Assert.Contains("outro sistema", sistema.Recusa);
            Assert.Empty(sistema.Alternativas);

            var dn = Avaliar(Ponta(2000, 0, 980, dn: 50));
            Assert.Contains("DN 50", dn.Recusa);
            Assert.Contains("DN 100", dn.Recusa);
            Assert.Contains("O traçado não insere redução", dn.Recusa);
            Assert.Empty(dn.Alternativas);
        }

        [Fact]
        public void SoAPecaExcentricaDaFolgaESemContarDuasVezesADiferencaDosRaios()
        {
            var transicao = new TransicaoRamal(50, 100, false);
            Assert.Equal(0, transicao.FolgaDaBocaMm(0, false));
            Assert.Equal(10, transicao.FolgaDaBocaMm(10, false));
            Assert.Equal(25, transicao.FolgaDaBocaMm(25.5, false));
            Assert.Null(transicao.FolgaDaBocaMm(26.1, false));
            Assert.Null(transicao.FolgaDaBocaMm(0, true));
            Assert.Equal(0, transicao.FolgaDaBocaMm(25, true));
        }

        [Fact]
        public void AmpliacaoAlinhadaPeloFundoNaoInclinaORamalAteOEixoMaior()
        {
            var saida = new SaidaRamal(new Ponto(0, 0, 1000), 1, 0, Sistema, 50, 1, 100);
            var captura = CapturaRamal.Avaliar(saida, Ponta(2000, 0, 1005));
            Assert.Null(captura.Recusa);
            var fim = Assert.Single(captura.Alternativas).Rota.PontosMm.Last();
            Assert.Equal(980, fim.Z, 7);
            Assert.Equal(fim.Z - 25, captura.Ponta.PosicaoMm.Z - 50, 7);
            Assert.Contains("DN 50", captura.Aviso);
            Assert.Contains("DN 100", captura.Aviso);
            Assert.Empty(CapturaRamal.Avaliar(saida, Ponta(2000, 0, 1006)).Alternativas);
            Assert.Empty(CapturaRamal.Avaliar(saida, Ponta(2000, 0, 993)).Alternativas);
        }

        [Fact]
        public void AmpliacaoConcentricaDe75Para100MantemOCentroEODnDoRamal()
        {
            var saida = new SaidaRamal(new Ponto(0, 0, 1000), 1, 0, Sistema, 75, 1, 150);
            var captura = CapturaRamal.Avaliar(saida, Ponta(2000, 0, 980));
            var rota = Assert.Single(captura.Alternativas).Rota;
            Assert.Equal(75, rota.DiametroMm);
            Assert.Equal(980, rota.PontosMm.Last().Z, 7);
            Assert.Contains("DN 75", captura.Aviso);
            Assert.Contains("DN 100", captura.Aviso);
        }

        [Fact]
        public void EntrePontasCoincidentesPrefereALuvaNasDuasOrdens()
        {
            var mesma = Ponta(2000, 0, 980);
            var maior = Ponta(2000, 0, 980, dn: 150);
            Assert.Same(mesma, CapturaRamal.NoCursor(Saida(), new[] { maior, mesma }, 2000, 0, 40).Ponta);
            Assert.Same(mesma, CapturaRamal.NoCursor(Saida(), new[] { mesma, maior }, 2000, 0, 40).Ponta);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TransicaoConservaFundoDaPassagemNosDoisSentidos(bool contra)
        {
            var transicao = contra ? new TransicaoRamal(100, 50, true) : new TransicaoRamal(50, 100, false);
            Assert.True(transicao.Permitida);
            Assert.True(transicao.Necessaria);
            Assert.Equal(100, transicao.RecuoMaximoMm);
            Assert.Equal(25, transicao.ExcentricidadeMaximaMm);
            bool Sobe(double jusante) => contra ? transicao.FundoSobe(jusante, 1000) : transicao.FundoSobe(1000, jusante);
            Assert.False(Sobe(999));
            Assert.False(Sobe(1025));
            Assert.True(Sobe(1025.01));
        }

        [Fact]
        public void AmpliacaoComAjusteAngularAvisaOsDoisDnsEAsDuasInclinacoes()
        {
            var saida = new SaidaRamal(new Ponto(0, 0, 1000), 1, 0, Sistema, 50, 1, 100);
            var ponta = Ponta(2000, 0, 980, dn: 75, quedaPercentual: 0);
            var captura = CapturaRamal.Avaliar(saida, ponta);
            Assert.Null(captura.Recusa);
            Assert.Equal(50, Assert.Single(captura.Alternativas).Rota.DiametroMm);
            Assert.Contains("DN 50", captura.Aviso);
            Assert.Contains("DN 75", captura.Aviso);
            Assert.Contains("0%", captura.Aviso);
            Assert.Contains("1%", captura.Aviso);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(1)]
        public void DnNoLimiteDaToleranciaMantemALuvaSemAvisoDeTransicao(int sinal)
        {
            var captura = Avaliar(Ponta(2000, 0, 980, dn: 100 + sinal * TracadoRamal.ToleranciaDeDnMm));
            Assert.Null(captura.Recusa);
            Assert.Null(captura.Aviso);
            Assert.Equal(100, Assert.Single(captura.Alternativas).Rota.DiametroMm);
        }

        [Fact]
        public void RecusaCotaDiferenteEInformaADeclividadeQueEncaixaria()
        {
            // A 1 % o ramal chega em 980; a ponta está 20 mm abaixo, onde só 2 % chegariam.
            var captura = Avaliar(Ponta(2000, 0, 960));
            Assert.Contains("2 cm acima", captura.Recusa);
            Assert.Contains("2%", captura.Recusa);
            Assert.DoesNotContain("eleve", captura.Recusa);
            Assert.Empty(captura.Alternativas);

            string faltaAltura = Avaliar(Ponta(2000, 0, 985)).Recusa;
            Assert.Contains("0,5 cm abaixo", faltaAltura);
            Assert.Contains("eleve a tubulação afluente em 0,5 cm", faltaAltura);
            string acimaDaOrigem = Avaliar(Ponta(2000, 0, 1005)).Recusa;
            Assert.Contains("acima da saída", acimaDaOrigem);
            Assert.Contains("eleve a tubulação afluente em 2,5 cm", acimaDaOrigem);
            string nivelada = Avaliar(Ponta(2000, 0, 1000)).Recusa;
            Assert.Contains("mesma cota", nivelada);
            Assert.Contains("eleve a tubulação afluente em 2 cm", nivelada);
        }

        [Fact]
        public void RecusaPontaViradaParaOutroLado()
        {
            // De frente para quem chega pela lateral, não pela saída.
            Assert.Contains("direção", Avaliar(Ponta(2000, 0, 980, 0, 1)).Recusa);
            // De costas: a boca aponta para longe da origem.
            Assert.Contains("direção", Avaliar(Ponta(2000, 0, 980, -1, 0)).Recusa);
        }

        [Fact]
        public void RecusaPontaQueSobeNoSentidoDoEscoamento()
        {
            var captura = Avaliar(Ponta(2000, 0, 980, quedaPercentual: -1));
            Assert.Contains("-1%", captura.Recusa);
            Assert.Empty(captura.Alternativas);
            // Meio grau de diferença cabe na tolerância da conexão: tubo de chegada plano. O ajuste não é silencioso.
            var plano = Avaliar(Ponta(2000, 0, 980, quedaPercentual: 0));
            Assert.Null(plano.Recusa);
            Assert.Contains("0%", plano.Aviso);
            Assert.Contains("1%", plano.Aviso);
        }

        [Fact]
        public void RecusaPontaSemRotaOuForaDoEixoPorPouco()
        {
            // Atrás da origem.
            Assert.Contains("rota", Avaliar(Ponta(-2000, 0, 1020)).Recusa);
            // 10 mm fora do eixo: a rota livre seria projetada na reta e não chegaria na ponta.
            Assert.Contains("1 cm", Avaliar(Ponta(2000, 10, 980)).Recusa);
            // Até meio milímetro conta como alinhada.
            Assert.Null(Avaliar(Ponta(2000, 0.4, 980)).Recusa);
        }

        [Theory]
        [InlineData(0.4, false)]
        [InlineData(-0.4, false)]
        [InlineData(0.4, true)]
        [InlineData(-0.4, true)]
        public void LigacaoMiraACotaDaPontaComACurvaExata(double folga, bool deFrente)
        {
            // Cota da ponta a 0,4 mm da que a declividade daria. A 45° da saída chega a rota de uma curva;
            // de frente para a saída, as de duas curvas. Sem mirar a cota, o Revit inclinaria o último tubo
            // para ligar, e a curva antes dele sairia dos 45°.
            double cosseno = CossenoDaVirada(.01), seno = Math.Sqrt(1 - cosseno * cosseno);
            double comprimento = 3000 - 500 * cosseno / seno + 500 / seno;
            double cota = 1000 - comprimento * .01 + folga;
            var ponta = deFrente ? Ponta(3000, 500, cota) : Ponta(3000, 500, cota, cosseno, seno);
            CapturaRamal captura = Avaliar(ponta);
            Assert.Null(captura.Recusa);
            Assert.Equal(deFrente ? new[] { 4, 4 } : new[] { 3 }, captura.Alternativas.Select(a => a.Rota.PontosMm.Count));
            foreach (var alternativa in captura.Alternativas)
            {
                var p = alternativa.Rota.PontosMm;
                Assert.Equal(ponta.PosicaoMm.X, p.Last().X, 9);
                Assert.Equal(ponta.PosicaoMm.Y, p.Last().Y, 9);
                Assert.Equal(ponta.PosicaoMm.Z, p.Last().Z, 9);
                for (int i = 2; i < p.Count; i++)
                    Assert.Equal(45, AnguloGraus(p[i - 2], p[i - 1], p[i]), 6);
                for (int i = 1; i < p.Count - 1; i++)
                    Assert.Equal(Horizontal(p[i - 1], p[i]) * .01, p[i - 1].Z - p[i].Z, 6);
                double ultimo = Horizontal(p[p.Count - 2], p.Last());
                Assert.InRange(p[p.Count - 2].Z - p.Last().Z - ultimo * .01, -.5, .5);
                Assert.Equal(1000 - ponta.PosicaoMm.Z, alternativa.Rota.QuedaMm, 9);
            }
        }

        [Theory]
        [InlineData(0.4, false)]
        [InlineData(-0.4, true)]
        public void LigacaoNoLimiteDoTrechoRetoSoValeSeACurvaExataCouber(double folga, bool cabe)
        {
            // Trecho reto um micrômetro acima do mínimo de 200 mm. Com a ponta 0,4 mm acima, a curva exata recua
            // o vértice dois micrômetros e o reto fica abaixo do mínimo; com a ponta abaixo, ele cresce.
            double cosseno = CossenoDaVirada(.01), seno = Math.Sqrt(1 - cosseno * cosseno);
            double x = 200.001 + 500 * cosseno / seno, comprimento = 200.001 + 500 / seno;
            CapturaRamal captura = Avaliar(Ponta(x, 500, 1000 - comprimento * .01 + folga, cosseno, seno));
            Assert.Equal(cabe, captura.Recusa == null);
            if (!cabe) Assert.Contains("trechos mínimos", captura.Recusa);
        }

        [Theory]
        [InlineData(-0.4, false)]
        [InlineData(0.4, true)]
        public void LigacaoNoLimiteDoUltimoTrechoSoValeSeEleCouber(double folga, bool cabe)
        {
            // Último trecho um micrômetro acima do mínimo de 200 mm. Com a ponta 0,4 mm abaixo, a curva exata avança
            // o vértice e o último trecho fica abaixo do mínimo; com a ponta acima, ele cresce.
            double cosseno = CossenoDaVirada(.01), seno = Math.Sqrt(1 - cosseno * cosseno);
            double x = 2000 + 200.001 * cosseno, y = 200.001 * seno, comprimento = 2000 + 200.001;
            CapturaRamal captura = Avaliar(Ponta(x, y, 1000 - comprimento * .01 + folga, cosseno, seno));
            Assert.Equal(cabe, captura.Recusa == null);
            if (!cabe) Assert.Contains("trechos mínimos", captura.Recusa);
        }

        [Fact]
        public void LigacaoRetaQueDeixariaDeDescerERecusada()
        {
            // A 0,2% o ramal desce 0,4 mm em 200 mm: a ponta 0,45 mm acima da cota da declividade fica acima da saída.
            CapturaRamal captura = Avaliar(Ponta(200, 0, 1000 - 200 * .002 + .45, quedaPercentual: .2), .2);
            Assert.NotNull(captura.Recusa);
            Assert.Empty(captura.Alternativas);
        }

        [Fact]
        public void LigacaoSoOfereceAsRotasCujaChegadaALuvaUne()
        {
            // Cada rota chega com a declividade do seu último trecho. Ponta plana, de frente, a 500 mm do eixo da
            // saída e quase meio milímetro fora da cota: perto do limite da luva (0,81°), uma rota une e a outra não.
            Func<double, double, PontaLivreRamal> ponta = (declividade, folga) =>
            {
                double s = declividade / 100, cosseno = CossenoDaVirada(s), seno = Math.Sqrt(1 - cosseno * cosseno);
                return Ponta(5000, 500, 1000 - (5000 - 500 * cosseno / seno + 500 / seno) * s + folga, quedaPercentual: 0);
            };
            Assert.Equal(new[] { "45-inicio" }, Avaliar(ponta(1.4, -0.49), 1.4).Alternativas.Select(a => a.Id));
            Assert.Equal(new[] { "45-central" }, Avaliar(ponta(1.43, 0.49), 1.43).Alternativas.Select(a => a.Id));
        }

        [Fact]
        public void AvisoNoLimiteDaLuvaDeixaADiferencaNaLuvaENaoNaCurva()
        {
            // Pior caso do aviso âmbar: ponta plana, de frente e a 500 mm do eixo, ramal a 1,4 % (0,80°, logo abaixo dos
            // 0,81° que a luva une) e ponta quase meio milímetro abaixo da cota. A rota aceita chega com aviso, cada curva
            // fica com 45° exatos (a montagem confere a 0,005°) e a diferença de declividade fica toda na luva.
            double s = .014, cosseno = CossenoDaVirada(s), seno = Math.Sqrt(1 - cosseno * cosseno);
            var ponta = Ponta(5000, 500, 1000 - (5000 - 500 * cosseno / seno + 500 / seno) * s - .49, quedaPercentual: 0);
            CapturaRamal captura = Avaliar(ponta, 1.4);
            Assert.Null(captura.Recusa);
            Assert.Contains("a luva acompanha a ponta", captura.Aviso);
            Assert.NotEmpty(captura.Alternativas);
            foreach (var alternativa in captura.Alternativas)
            {
                var p = alternativa.Rota.PontosMm;
                Assert.Equal(4, p.Count);
                for (int i = 2; i < p.Count; i++)
                    Assert.Equal(45, AnguloGraus(p[i - 2], p[i - 1], p[i]), 6);
                // Ponta plana e em linha em planta: a quebra na luva é a inclinação do último trecho.
                double quebra = Math.Atan2(p[p.Count - 2].Z - p.Last().Z, Horizontal(p[p.Count - 2], p.Last())) * 180 / Math.PI;
                Assert.InRange(quebra, .79, TracadoRamal.LimiteDeAlinhamentoGraus);
            }
        }

        [Fact]
        public void AvisoDaLigacaoDizComQuantoOUltimoTrechoChega()
        {
            // Ponta em linha, a 1%, 0,4 mm abaixo da cota da declividade: o trecho de 200 mm chega a 1,2%, não a 1%.
            CapturaRamal captura = Avaliar(Ponta(200, 0, 1000 - 200 * .01 - .4));
            Assert.Null(captura.Recusa);
            Assert.Contains("o ramal chega a 1,2%", captura.Aviso);
        }
    }
}
