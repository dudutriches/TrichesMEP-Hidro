using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class EntradasDaCaixaSanitariaTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);

        private static EntradaCaixaSanitaria Entrada(double x, params int[] fontes) =>
            new EntradaCaixaSanitaria(P(x, 0), 40) { Direcao = P(0, 1), FontesLigadas = fontes };

        private static PecaSanitaria Caixa(params EntradaCaixaSanitaria[] entradas) => CaixaNaCota(-100, entradas);

        private static PecaSanitaria CaixaNaCota(double cotaDaSaida, params EntradaCaixaSanitaria[] entradas) =>
            new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, P(90, -150, cotaDaSaida), 50)
            {
                DirecaoSaida = P(0, -1), DiametroCorpoMm = 200, FechoHidricoMm = 50,
                GiroDeCaixaBloqueado = true, Entradas = entradas
            };

        private static PecaSanitaria Bacia(double x = -1000, double y = -450) =>
            new PecaSanitaria(1, TipoPecaSanitaria.Bacia, P(x, y, 300), 100) { DirecaoSaida = P(0, 0, -1) };

        private static PecaSanitaria Aparelho(int id, double x, TipoPecaSanitaria tipo = TipoPecaSanitaria.RaloSeco) =>
            new PecaSanitaria(id, tipo, P(x, 1000, 30), 40) { DirecaoSaida = P(0, -1) };

        private static TrechoSanitario[] Ramal(AlternativaSanitaria rede, PecaSanitaria p) =>
            rede.Trechos.Where(t => t.PecaId == p.Id && t.Tipo == TipoTrechoSanitario.Esgoto).ToArray();

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DoisRalosChegamSemCruzarMesmoTrocandoOsIds(bool inverter)
        {
            var caixa = Caixa(Entrada(0), Entrada(180));
            var alinhado = Aparelho(inverter ? 4 : 3, 0);
            var lateral = Aparelho(inverter ? 3 : 4, 80);
            var alternativas = PlanejadorSanitario.Gerar(new[] { Bacia(), caixa, alinhado, lateral });

            Assert.Equal(2, alternativas.Count);
            foreach (var alternativa in alternativas)
            {
                var direto = Assert.Single(Ramal(alternativa, alinhado));
                Assert.Equal(alinhado.SaidaMm, direto.InicioMm);
                Assert.Equal(caixa.Entradas[0].PontoMm, direto.FimMm);
                var desvio = Ramal(alternativa, lateral);
                Assert.Equal(lateral.SaidaMm, desvio.First().InicioMm);
                Assert.Equal(caixa.Entradas[1].PontoMm, desvio.Last().FimMm);
                Assert.All(desvio.Concat(new[] {direto}), t =>
                {
                    Assert.Equal(40d, t.DnMm);
                    Assert.True(t.FimMm.Z < t.InicioMm.Z && t.DeclividadePercentual >= 2 - 1e-7);
                });
                Assert.Equal(6d, Ramal(alternativa, caixa).First().Uhc);
                Assert.Empty(TopologiaConexoesSanitarias.Analisar(alternativa.Trechos).Pendencias);
            }
        }

        [Fact]
        public void LigacaoExistentePrevaleceSobreBocaLivreAlinhadaSemDesviarOLavatorio()
        {
            var ralo = Aparelho(3, 80);
            var lavatorio = Aparelho(4, 0, TipoPecaSanitaria.Lavatorio);
            var caixa = Caixa(Entrada(0), Entrada(80), Entrada(180, ralo.Id));
            var alternativas = PlanejadorSanitario.Gerar(new[] { Bacia(), caixa, ralo, lavatorio });

            Assert.Equal(2, alternativas.Count);
            Assert.All(alternativas, a =>
            {
                Assert.Equal(caixa.Entradas[2].PontoMm, Ramal(a, ralo).Last().FimMm);
                Assert.Equal(caixa.Entradas[0].PontoMm, Assert.Single(Ramal(a, lavatorio)).FimMm);
                Assert.DoesNotContain(a.Trechos, t => t.FimMm.Equals(caixa.Entradas[1].PontoMm));
                Assert.Equal(caixa.SaidaMm, Ramal(a, caixa).First().InicioMm);
                Assert.Equal(6d, Ramal(a, caixa).First().Uhc);
            });
        }

        [Fact]
        public void LavatorioLigadoABocaInviavelNaoPodeSerDesviadoParaOEsgotoOuOutraEntrada()
        {
            var lavatorio = Aparelho(4, 0, TipoPecaSanitaria.Lavatorio);
            var alta = new EntradaCaixaSanitaria(P(0, 0, 60), 40) { FontesLigadas = new[] { lavatorio.Id } };
            var caixa = Caixa(Entrada(0), alta);
            var erro = Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(new[] {Bacia(), caixa, lavatorio}));
            Assert.Contains("4", erro.Message);
            Assert.Contains("entrada existente", erro.Message);
        }

        private static string Recusa(params PecaSanitaria[] pecas)
        {
            try { PlanejadorSanitario.Gerar(new[] { Bacia() }.Concat(pecas).ToArray()); return null; }
            catch (ArgumentException e) { return e.Message; }
        }

        private const double Seno45 = .70710678118654757;

        // A recusa diz quanto falta até a entrada mais fácil, e o número é o do motor: com o ralo mais alto nessa medida o ramal chega, e com
        // 0,1 mm a menos ainda não. Com 30 mm em 1 m o ramal já tem 3%, e o que falta é altura para a descida: 2 DN na saída para baixo, 3 DN na
        // que aponta para longe da caixa. Com 20 mm, os 2% certos, falta a descida inteira. A saída a 45° anda 2 DN no eixo dela e desce 55,4 mm
        // além dos 2%. A de 3% desce só 0,8 mm.
        [Theory]
        [InlineData(0, -1, 0, 12.35, "7,7", 0)]
        [InlineData(0, -1, -.03, 20, "0,8", 0)]
        [InlineData(0, 0, -1, 30, "70,0", 80)]
        [InlineData(0, 0, -1, 20, "80,0", 80)]
        [InlineData(0, 1, 0, 30, "114,8", 120)]
        [InlineData(0, -Seno45, -Seno45, 30, "45,5", 55)]
        [InlineData(0, Seno45, -Seno45, 30, "172,5", 175)]
        public void QuandoFaltaQuedaOuAlturaARecusaDizQuantoECompletadaElaORamalChega(double x, double y, double z, double cota, string falta, int descida)
        {
            var caixa = Caixa(Entrada(180), Entrada(0), Entrada(-180));
            PecaSanitaria Ralo(double maisAlto) =>
                new PecaSanitaria(3, TipoPecaSanitaria.RaloSeco, P(0, 1000, cota + maisAlto), 40) { DirecaoSaida = P(x, y, z) };
            string Motivo(string mm) => descida == 0 ? $"Peça 3: o ramal não tem queda até a entrada da caixa: faltam {mm} mm."
                : $"Peça 3: falta altura para o ramal descer até a entrada da caixa: faltam {mm} mm. A descida pede {descida} mm além da declividade mínima.";
            Assert.Equal(Motivo(falta), Recusa(caixa, Ralo(0)));
            double medida = double.Parse(falta, CultureInfo.GetCultureInfo("pt-BR"));
            Assert.Null(Recusa(caixa, Ralo(medida)));
            Assert.Equal(Motivo("0,1"), Recusa(caixa, Ralo(medida - .1)));
        }

        // A saída a 5% anda 2 DN no eixo dela e desce 2,4 mm além dos 2%. Isso não explica os 12,4 que faltam com 10 mm de cota em 1 m: a causa é a
        // queda. Com 20,4 mm, a queda basta e só falta parte da descida.
        [Theory]
        [InlineData(10, "Peça 3: o ramal não tem queda até a entrada da caixa: faltam 12,4 mm.")]
        [InlineData(20.4, "Peça 3: falta altura para o ramal descer até a entrada da caixa: faltam 2,0 mm. A descida pede 2 mm além da declividade mínima.")]
        [InlineData(22.4, null)]
        public void ADescidaDaSaidaInclinadaSoEACausaQuandoExplicaAFaltaInteira(double cota, string motivo) =>
            Assert.Equal(motivo, Recusa(Caixa(Entrada(0)),
                new PecaSanitaria(3, TipoPecaSanitaria.RaloSeco, P(0, 1000, cota), 40) { DirecaoSaida = P(0, -.99875, -.04994) }));

        // Lavatório de frente para a entrada da caixa, os dois com o mesmo DN.
        private static IReadOnlyList<AlternativaSanitaria> ComLavatorio(PecaSanitaria lavatorio, params EntradaCaixaSanitaria[] entradas) =>
            PlanejadorSanitario.Gerar(new[] { Bacia(), Caixa(entradas), lavatorio });

        private static PecaSanitaria Lavatorio(int dn, double plantaMm, double cotaMm, double x = 0) =>
            new PecaSanitaria(3, TipoPecaSanitaria.Lavatorio, P(x, plantaMm, cotaMm), dn) { DirecaoSaida = P(0, -1) };

        private static EntradaCaixaSanitaria Boca(int dn, double x = 0, double z = 0) =>
            new EntradaCaixaSanitaria(P(x, 0, z), dn) { Direcao = P(0, 1) };

        private static string[] AvisosDeTuboIngreme(IEnumerable<AlternativaSanitaria> redes) =>
            redes.SelectMany(a => a.Pendencias.Where(p => p.Contains("acima de 5%"))).Distinct().ToArray();

        // Com a pia na seleção e destino só para a gordura, as redes são montadas juntas. O ramal do lavatório recebe o mesmo cuidado.
        [Theory]
        [InlineData(80, 0)]
        [InlineData(50, 1)]
        public void ACozinhaNaSelecaoNaoDeixaPassarOTuboIngreme(double cota, int avisos)
        {
            var lavatorio = Lavatorio(40, 400, cota);
            var pia = new PecaSanitaria(21, TipoPecaSanitaria.PiaCozinha, P(6000, 6000, 600), 50) { DirecaoSaida = P(1, 0) };
            var gordura = new DestinoSanitario(22, 0, TipoTrechoSanitario.Gordura, P(8000, 6000, 560), P(-1, 0), 50);
            var redes = PlanejadorSanitario.Gerar(new[] { Bacia(), Caixa(Boca(40)), lavatorio, pia }, new[] { gordura });
            Assert.Equal(AvisosDeTuboIngreme(ComLavatorio(lavatorio, Boca(40))), AvisosDeTuboIngreme(redes));
            Assert.All(redes, r => Assert.Equal(avisos, r.AvisosDeTuboIngreme.Count));
            Assert.All(redes, r => Assert.Equal(avisos == 0 ? 3 : 1, Ramal(r, lavatorio).Length));
        }

        // Até 5%, a sobra vira declividade, mesmo quando a descida a 45° caberia: em 2,6 m, 5% são 78 mm além dos 2%.
        [Theory]
        [InlineData(800, 40)]
        [InlineData(2600, 130)]
        public void Ate5PorCentoOTuboSegueReto(double planta, double cota)
        {
            var redes = ComLavatorio(Lavatorio(50, planta, cota), Boca(50));
            Assert.All(redes, rede => Assert.Equal(5, Assert.Single(Ramal(rede, Lavatorio(50, planta, cota))).DeclividadePercentual.Value, 6));
            Assert.Empty(AvisosDeTuboIngreme(redes));
        }

        // Com menos de 2 DN de sobra, as duas curvas de 90° não cabem. Acima de 5%, dois joelhos de 45° no espaço, com 2 DN entre os centros e
        // de cada lado, no primeiro trecho reto em que cabem: no último caso, o de 500 mm e a diagonal servem. Os tubos ficam nos 2%.
        [Theory]
        [InlineData(50, 0, 300, 105, 0)]
        [InlineData(40, 0, 400, 80, 0)]
        [InlineData(50, 300, 600, 110, 1)]
        [InlineData(50, 400, 1000, 115, 0)]
        public void AcimaDe5PorCentoOTuboDesceComDoisJoelhosDe45(int dn, double x, double planta, double cota, int trecho)
        {
            foreach (var rede in ComLavatorio(Lavatorio(dn, planta, cota, x), Boca(dn)))
            {
                var ramal = Ramal(rede, Lavatorio(dn, planta, cota, x));
                Ponto Eixo(TrechoSanitario t) => P(t.FimMm.X - t.InicioMm.X, t.FimMm.Y - t.InicioMm.Y, t.FimMm.Z - t.InicioMm.Z);
                double Comprimento(TrechoSanitario t) => Math.Sqrt(Escalar(Eixo(t), Eixo(t)));
                double Graus(TrechoSanitario a, TrechoSanitario b) =>
                    Math.Acos(Escalar(Eixo(a), Eixo(b)) / Comprimento(a) / Comprimento(b)) * 180 / Math.PI;
                Assert.Equal(trecho + 1, Array.FindIndex(ramal, t => t.DeclividadePercentual > 100));
                var descida = ramal.Skip(trecho).Take(3).ToArray();
                Assert.All(new[] { Graus(descida[0], descida[1]), Graus(descida[1], descida[2]) }, graus => Assert.Equal(45, graus, 6));
                Assert.All(ramal, t => Assert.True(Comprimento(t) >= 2 * dn, $"{Comprimento(t):0.###} mm"));
                Assert.All(ramal.Where(t => t != descida[1]), t => Assert.Equal(2, t.DeclividadePercentual.Value, 6));
                Assert.Equal(P(0, 0), ramal.Last().FimMm);
                Assert.Empty(AvisosDeTuboIngreme(new[] { rede }));
            }
        }

        private static double Escalar(Ponto a, Ponto b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        // Sem lugar para a descida, o tubo segue como estava e a pendência diz uma mudança de cota que resolve, em milímetros inteiros. No quinto
        // e no sexto caso, baixar só até a descida a 45° caber: nos 280 mm da reta e nos 283 do trecho do meio. No último, a saída já desce 5% nos
        // primeiros 100 mm, e a conta é a do resto do ramal. A declividade sai no décimo mais próximo: 100/280 são 35,71%, e 102/482,8 são 21,12%.
        // Logo acima do teto, 50,2 mm em 1 m são 5,02%, e o texto diz 5,1%, e não 5%.
        [Theory]
        [InlineData(50, 0, 500, 60, 0, "12", 21, 35)]
        [InlineData(50, 0, 800, 60, 0, "7,5", 27, 20)]
        [InlineData(50, 0, 200, 100, 0, "50", 4, 90)]
        [InlineData(40, 0, 200, 80, 0, "40", 4, 70)]
        [InlineData(50, 0, 280, 100, 0, "35,7", 6, 13)]
        [InlineData(50, 200, 400, 102, 0, "21,1", 8, 8)]
        [InlineData(50, 0, 1000, 50.2, 0, "5,1", 41, 1)]
        [InlineData(50, 0, 500, 60.5, .05, "13,9", 24, 36)]
        public void SemLugarParaADescidaAPendenciaDizAMudancaDeCotaQueResolve(int dn, double x, double planta, double cota, double inclinacao,
            string percentual, int suba, int baixe)
        {
            IReadOnlyList<AlternativaSanitaria> Redes(double mm)
            {
                var lavatorio = Lavatorio(dn, planta, cota + mm, x);
                lavatorio.DirecaoSaida = P(0, -1 / Math.Sqrt(1 + inclinacao * inclinacao), -inclinacao / Math.Sqrt(1 + inclinacao * inclinacao));
                return ComLavatorio(lavatorio, Boca(dn));
            }
            string[] Avisos(double mm) => AvisosDeTuboIngreme(Redes(mm));
            Assert.Equal($"Lavatório 3: o tubo chega à entrada da caixa com {percentual}%, acima de 5%. " +
                $"Suba a saída da peça {suba} mm ou baixe {baixe} mm.", Assert.Single(Avisos(0)));
            Assert.DoesNotContain(Ramal(Redes(0)[0], Lavatorio(dn, planta, cota)), t => t.DeclividadePercentual > 100);
            Assert.Empty(Avisos(suba));
            Assert.Empty(Avisos(-baixe));
            Assert.Single(Avisos(suba - 1));
            Assert.Single(Avisos(1 - baixe));
        }

        // A entrada do lado fica 10 mm abaixo da saída da peça e pede 11,5 mm de queda. Com 2 mm a mais, ela recebe o ramal a 2,1%, antes dos 7 mm
        // que a descida a 45° pede na entrada da frente.
        [Fact]
        public void AMedidaDeSubirContaAEntradaQueAPecaAindaNaoAlcanca()
        {
            string[] Avisos(double mm) => AvisosDeTuboIngreme(ComLavatorio(Lavatorio(40, 500, 60 + mm), Boca(40), Boca(40, 180, 50)));
            Assert.EndsWith("acima de 5%. Suba a saída da peça 2 mm ou baixe 35 mm.", Assert.Single(Avisos(0)));
            Assert.Single(Avisos(1));
            Assert.Empty(Avisos(2));
        }

        // O ramal do ralo, já ligado à outra entrada, cruza o do lavatório a menos de 45 mm do lugar aonde a medida levaria o tubo: ela não entra
        // no texto. No terceiro caso, é a descida a 45° que encostaria nele, e o tubo a 35% fica onde estava.
        [Theory]
        [InlineData(500, 60, 350, -25, "12%, acima de 5%. Suba a saída da peça 21 mm.")]
        [InlineData(500, 60, 350, 85, "12%, acima de 5%. Baixe a saída da peça 35 mm.")]
        [InlineData(300, 105, 140, -16, "35%, acima de 5%. Nenhuma mudança de cota da peça foi confirmada. Confira o encaixe na entrada.")]
        public void AMedidaQueLevaOTuboAOutroRamalNaoEntraNoTexto(double planta, double cota, double cruzamento, double outraEntrada, string texto)
        {
            var lavatorio = Lavatorio(50, planta, cota);
            var ralo = new PecaSanitaria(4, TipoPecaSanitaria.RaloSeco, P(-400, cruzamento, outraEntrada + 20), 40) { DirecaoSaida = P(1, 0) };
            var ocupada = Boca(40, 300, outraEntrada);
            ocupada.FontesLigadas = new[] { ralo.Id };
            var redes = PlanejadorSanitario.Gerar(new[] { Bacia(), Caixa(Boca(50), ocupada), lavatorio, ralo });
            Assert.All(redes, rede => Assert.Equal(P(0, 0), Assert.Single(Ramal(rede, lavatorio)).FimMm));
            Assert.Equal("Lavatório 3: o tubo chega à entrada da caixa com " + texto, Assert.Single(AvisosDeTuboIngreme(redes)));
        }

        // O ramal da bacia passa por baixo do ramal do lavatório, a menos de 75 mm do lugar aonde uma das medidas o levaria.
        [Theory]
        [InlineData(200, 700, "Suba a saída da peça 21 mm.")]
        [InlineData(-200, 600, "Baixe a saída da peça 35 mm.")]
        public void AMedidaQueLevaOTuboAoRamalDaBaciaNaoEntraNoTexto(double x, double y, string texto) =>
            Assert.EndsWith("acima de 5%. " + texto, Assert.Single(AvisosDeTuboIngreme(
                PlanejadorSanitario.Gerar(new[] { Bacia(x, y), CaixaNaCota(-60, Boca(50)), Lavatorio(50, 500, 60) }))));

        // O lavatório sai direto para o ramal comum porque o tubo do ralo barra o caminho dele até a caixa. Com o ralo 21 mm mais alto, ele
        // passaria por baixo e entraria na caixa, e a rede seria outra.
        [Fact]
        public void AMedidaQueTrazOutraPecaParaACaixaNaoEntraNoTexto()
        {
            IReadOnlyList<AlternativaSanitaria> Redes(double sobe) => PlanejadorSanitario.Gerar(new[] { Bacia(), Caixa(Boca(50), Boca(40, 300, -5)),
                new PecaSanitaria(3, TipoPecaSanitaria.RaloSeco, P(0, 500, 60 + sobe), 50) { DirecaoSaida = P(0, -1) },
                new PecaSanitaria(4, TipoPecaSanitaria.Lavatorio, P(-400, 350, 15), 40) { DirecaoSaida = P(1, 0) } });
            bool NaCaixa(AlternativaSanitaria rede) => rede.Trechos.Any(t => t.PecaId == 4 && t.FimMm.Equals(P(300, 0, -5)));
            Assert.All(Redes(0), rede => Assert.False(NaCaixa(rede)));
            Assert.All(Redes(21), rede => Assert.True(NaCaixa(rede)));
            Assert.EndsWith("acima de 5%. Baixe a saída da peça 35 mm.", Assert.Single(AvisosDeTuboIngreme(Redes(0))));
        }

        // Cada peça tem a sua descida ou a sua pendência, e a medida de uma não depende da outra. Os trechos seguem na ordem das peças.
        [Theory]
        [InlineData(500, 60, 1, 2)]
        [InlineData(400, 90, 3, 0)]
        public void DuasPecasIngremesSaoAcertadasUmaAUma(double planta, double cota, int trechosPorPeca, int avisos)
        {
            var ralo = new PecaSanitaria(4, TipoPecaSanitaria.RaloSeco, P(180, planta, cota), 50) { DirecaoSaida = P(0, -1) };
            var redes = PlanejadorSanitario.Gerar(new[] { Bacia(), Caixa(Boca(50), Boca(50, 180)), Lavatorio(50, planta, cota), ralo });
            Assert.All(redes, rede => Assert.Equal(Enumerable.Repeat((int?)3, trechosPorPeca).Concat(Enumerable.Repeat((int?)4, trechosPorPeca)),
                rede.Trechos.Take(2 * trechosPorPeca).Select(t => t.PecaId)));
            const string texto = ": o tubo chega à entrada da caixa com 12%, acima de 5%. Suba a saída da peça 21 mm ou baixe 35 mm.";
            Assert.Equal(new[] { "Lavatório 3" + texto, "Ralo seco 4" + texto }.Take(avisos), AvisosDeTuboIngreme(redes));
        }

        // A entrada da frente pede um tubo a 12%. A do lado, 40 mm mais alta, recebe o ramal com menos de 5% e duas curvas. Ela não serve ao
        // aparelho que já está ligado à da frente, ao de DN maior que o dela nem quando outro a ocupa.
        [Theory]
        [InlineData("livre", true)]
        [InlineData("já ligado", false)]
        [InlineData("DN maior", false)]
        [InlineData("ocupada", false)]
        public void EntradaQueDispensaTuboIngremeVemAntesDaDeMenosCurvas(string caso, bool muda)
        {
            int dn = caso == "DN maior" ? 50 : 40;
            EntradaCaixaSanitaria frente = Boca(dn), lado = Boca(40, 180, 40);
            var lavatorio = Lavatorio(dn, 500, 60);
            var pecas = new List<PecaSanitaria> { Bacia(), Caixa(frente, lado), lavatorio };
            if (caso == "já ligado") frente.FontesLigadas = new[] { lavatorio.Id };
            if (caso == "ocupada") pecas.Add(new PecaSanitaria(4, TipoPecaSanitaria.RaloSeco, P(180, 1000, 65), 40) { DirecaoSaida = P(0, -1) });
            Assert.All(PlanejadorSanitario.Gerar(pecas), rede =>
            {
                Assert.Equal((muda ? lado : frente).PontoMm, Ramal(rede, lavatorio).Last().FimMm);
                Assert.Equal(muda ? 0 : 1, AvisosDeTuboIngreme(new[] { rede }).Length);
            });
        }

        // Entre as que dispensam o tubo íngreme, a ordem é a de sempre: a de menos curvas vem antes da que desce na vertical, mesmo com o ramal
        // 43 mm mais longo.
        [Fact]
        public void EntreAsEntradasSemTuboIngremeVemADeMenosCurvas() =>
            Assert.All(ComLavatorio(Lavatorio(40, 800, 60), Boca(40), Boca(40, -100, -38), Boca(40, 400, 25)), rede =>
                Assert.Equal(P(400, 0, 25), Ramal(rede, Lavatorio(40, 800, 60)).Last().FimMm));

        [Theory]
        [InlineData(TipoPecaSanitaria.Chuveiro, "Chuveiro 3: ")]
        [InlineData(TipoPecaSanitaria.RaloSeco, "Ralo seco 3: ")]
        public void APendenciaDoTuboIngremeDizQualEAPeca(TipoPecaSanitaria tipo, string comeco) =>
            Assert.StartsWith(comeco, Assert.Single(AvisosDeTuboIngreme(PlanejadorSanitario.Gerar(new[]
                { Bacia(), Caixa(Boca(40)), new PecaSanitaria(3, tipo, P(0, 500, 60), 40) { DirecaoSaida = P(0, -1) } }))));

        private const string SemEntradaQueSirva = ": selecione uma caixa sifonada da mesma unidade autônoma com capacidade e entrada livre " +
            "de diâmetro, orientação e cota compatíveis, ou mantenha a entrada existente identificada. " +
            "Os ramais precisam chegar com queda e sem interferir entre si.";

        // Cada peça sem entrada diz a sua causa. Na que já está ligada, a queda é até a entrada dela. Sem entrada que sirva ou sem combinação
        // para todas, vale a lista do que conferir.
        [Fact]
        public void CadaPecaSemEntradaDizASuaCausa()
        {
            var baixo = new PecaSanitaria(3, TipoPecaSanitaria.RaloSeco, P(0, 1000, 10), 40) { DirecaoSaida = P(0, -1) };
            var largo = new PecaSanitaria(4, TipoPecaSanitaria.RaloSeco, P(180, 1000, 30), 50) { DirecaoSaida = P(0, -1) };
            const string queda = "Peça 3: o ramal não tem queda até a entrada da caixa: faltam 10,0 mm.";
            Assert.Equal(queda, Recusa(Caixa(Entrada(0), Entrada(180)), baixo, Aparelho(4, 180)));
            Assert.Equal(queda + " Peça(s) 4" + SemEntradaQueSirva, Recusa(Caixa(Entrada(0), Entrada(180)), baixo, largo));
            Assert.Equal("Peça 3: o ramal não tem queda até a entrada existente da caixa: faltam 10,0 mm.", Recusa(Caixa(Entrada(0, 3)), baixo));
            var paraBaixo = new PecaSanitaria(3, TipoPecaSanitaria.RaloSeco, P(0, 1000, 30), 40) { DirecaoSaida = P(0, 0, -1) };
            Assert.Equal("Peça 3: falta altura para o ramal descer até a entrada existente da caixa: faltam 70,0 mm. " +
                "A descida pede 80 mm além da declividade mínima.", Recusa(Caixa(Entrada(0, 3)), paraBaixo));
            Assert.Equal("Peça(s) 3" + SemEntradaQueSirva, Recusa(Caixa(), baixo));
            Assert.Equal("Peça(s) 3, 4" + SemEntradaQueSirva, Recusa(Caixa(Entrada(0)), Aparelho(3, 0), Aparelho(4, 80)));
        }

        [Theory]
        [InlineData("compartilhada", "coletor a montante")]
        [InlineData("fora da seleção", "99")]
        [InlineData("duplicada", "mais de uma entrada")]
        public void IdentidadeAmbiguaOuExternaTemDiagnosticoExplicito(string caso, string esperado)
        {
            var primeira = caso == "compartilhada" ? Entrada(0, 3, 4) : Entrada(0, caso == "duplicada" ? 3 : 99);
            var segunda = caso == "duplicada" ? Entrada(180, 3) : Entrada(180);
            var pecas = new[] { Bacia(), Caixa(primeira, segunda), Aparelho(3, 0), Aparelho(4, 80) };
            Assert.Contains(esperado, Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(pecas)).Message);
        }

        [Fact]
        public void ReposicionamentoPreservaFonteNaMesmaBocaEImpedeOGiroDaCaixa()
        {
            var bacia = new PecaSanitaria(1, TipoPecaSanitaria.Bacia, P(0, 0), 100) { DirecaoSaida = P(0, 0, -1) };
            var ralo = new PecaSanitaria(3, TipoPecaSanitaria.RaloSeco, P(700, 1500, 50), 40);
            var boca = new EntradaCaixaSanitaria(P(700, 800, -80), 40) { FontesLigadas = new[] {ralo.Id} };
            var caixa = new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, P(700, 730, -100), 50)
                { Entradas = new[] {boca}, DirecaoSaida = P(0, -1) };
            var contorno = new[] { P(-2000, -2000), P(2000, -2000), P(2000, 2000), P(-2000, 2000) };
            var ambiente = new AmbienteImplantacao("banheiro", new[] {contorno}, Array.Empty<ParedeImplantacao>());
            var contexto = new ContextoImplantacao
            {
                Ambientes = new[] {ambiente},
                Geometrias = new[]
                {
                    new GeometriaPecaImplantacao(bacia.Id, bacia.Tipo, bacia.SaidaMm)
                        { AmbienteId = ambiente.Id, Frente = P(0, 1), RaioMm = 220 },
                    new GeometriaPecaImplantacao(caixa.Id, caixa.Tipo, caixa.SaidaMm)
                        { AmbienteId = ambiente.Id, RaioMm = 75 }
                }
            };

            var opcoes = GeradorImplantacoes.Gerar(new[] {bacia, caixa, ralo}, contexto);
            Assert.Contains(opcoes, o => o.Existente);
            Assert.Contains(opcoes, o => !o.Existente);
            Assert.All(opcoes, o =>
            {
                var pose = o.Posicoes.Single(p => p.Id == caixa.Id);
                var proposta = o.Pecas.Single(p => p.Id == caixa.Id);
                var entrada = Assert.Single(proposta.Entradas);
                Assert.Equal(0d, pose.RotacaoGraus);
                Assert.Equal(ralo.Id, Assert.Single(entrada.FontesLigadas));
                Assert.Equal(boca.PontoMm.Y - caixa.SaidaMm.Y, entrada.PontoMm.Y - proposta.SaidaMm.Y, 6);
                Assert.Equal(entrada.PontoMm, Ramal(o.Rede, ralo).Last().FimMm);
            });
            Assert.Equal(P(700, 730, -100), caixa.SaidaMm);
            Assert.Equal(P(700, 800, -80), boca.PontoMm);
        }
    }
}
