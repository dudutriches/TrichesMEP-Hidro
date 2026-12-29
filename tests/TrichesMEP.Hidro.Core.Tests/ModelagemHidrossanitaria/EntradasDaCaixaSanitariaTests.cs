using System;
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

        private static PecaSanitaria Caixa(params EntradaCaixaSanitaria[] entradas) =>
            new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, P(90, -150, -100), 50)
            {
                DirecaoSaida = P(0, -1), DiametroCorpoMm = 200, FechoHidricoMm = 50,
                GiroDeCaixaBloqueado = true, Entradas = entradas
            };

        private static PecaSanitaria Bacia() =>
            new PecaSanitaria(1, TipoPecaSanitaria.Bacia, P(-1000, -450, 300), 100) { DirecaoSaida = P(0, 0, -1) };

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
        // que aponta para longe da caixa. A saída a 45° anda 2 DN no eixo dela e desce 55,4 mm além dos 2%. A de 3% desce só 0,8 mm.
        [Theory]
        [InlineData(0, -1, 0, 12.35, "7,7", 0)]
        [InlineData(0, -1, -.03, 20, "0,8", 0)]
        [InlineData(0, 0, -1, 30, "70,0", 80)]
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
