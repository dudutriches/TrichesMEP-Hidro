using System;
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

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void UmaEntradaNaoAtendeDoisAparelhosMesmoIndicandoPontoOuColetor(bool coletorFixo)
        {
            var lavatorio = Aparelho(4,0,TipoPecaSanitaria.Lavatorio);
            var ralo = Aparelho(3,180);
            var caixa = Caixa(Entrada(0));
            var destinos = coletorFixo ? new[] { new DestinoSanitario(5,0,TipoTrechoSanitario.Esgoto,
                P(2000,-1000,-500),P(-1,0),100) } : null;
            string aviso = Assert.Throws<ArgumentException>(() =>
                PlanejadorSanitario.Gerar(new[] { Bacia(), caixa, ralo, lavatorio },destinos,P(1,0))).Message;
            Assert.Contains("entrada livre",aviso);
            Assert.Contains("4",aviso);
        }

        [Fact]
        public void RumoEmPlantaMantemAsDescargasNaCaixaEContaAsCargasUmaUnicaVez()
        {
            var lavatorio = Aparelho(4,0,TipoPecaSanitaria.Lavatorio);
            var ralo = Aparelho(3,180);
            var caixa = Caixa(Entrada(0),Entrada(180));
            var alternativas = PlanejadorSanitario.Gerar(new[] { Bacia(), caixa, ralo, lavatorio },null,P(0,-1));
            Assert.All(alternativas,a =>
            {
                Assert.Equal(caixa.Entradas[0].PontoMm,Assert.Single(Ramal(a,lavatorio)).FimMm);
                Assert.Equal(caixa.Entradas[1].PontoMm,Assert.Single(Ramal(a,ralo)).FimMm);
                Assert.Equal(6,Ramal(a,caixa).First().Uhc);
            });
        }

        [Theory]
        [InlineData(TipoPecaSanitaria.RaloSifonado,TipoTrechoSanitario.Esgoto)]
        [InlineData(TipoPecaSanitaria.PiaCozinha,TipoTrechoSanitario.Gordura)]
        [InlineData(TipoPecaSanitaria.Lavatorio,TipoTrechoSanitario.Esgoto)]
        public void PreservaRedePropriaSemReservarEntradaNaCaixa(TipoPecaSanitaria tipo,TipoTrechoSanitario rede)
        {
            var p = Aparelho(4,0,tipo);
            p.FechoHidricoMm = tipo == TipoPecaSanitaria.Lavatorio ? 50d : (double?)null;
            var caixa = Caixa(Entrada(0));
            var alternativas = PlanejadorSanitario.Gerar(new[] { caixa,p });
            Assert.All(alternativas,a =>
            {
                Assert.Contains(a.Trechos,t => t.PecaId == p.Id && t.Tipo == rede && t.InicioMm.Equals(p.SaidaMm));
                Assert.DoesNotContain(a.Trechos,t => t.FimMm.Equals(caixa.Entradas[0].PontoMm));
            });
        }

        [Fact]
        public void BocaFisicamenteVinculadaTemPrecedenciaSobreFechoDeclaradoDoLavatorio()
        {
            var lavatorio = Aparelho(4,0,TipoPecaSanitaria.Lavatorio);
            lavatorio.FechoHidricoMm = 50;
            var caixa = Caixa(Entrada(180,lavatorio.Id),Entrada(0));
            Assert.All(PlanejadorSanitario.Gerar(new[] { caixa,lavatorio }),a =>
                Assert.Equal(caixa.Entradas[0].PontoMm,Ramal(a,lavatorio).Last().FimMm));
        }

        [Fact]
        public void SemCaixaDaMesmaUnidadeIdentificaOLavatorioQuePrecisaConferirOSifao()
        {
            var lavatorio = Aparelho(4,0,TipoPecaSanitaria.Lavatorio);
            lavatorio.UnidadeAutonoma = "A";
            var caixa = Caixa(Entrada(0));
            caixa.UnidadeAutonoma = "B";
            Assert.All(PlanejadorSanitario.Gerar(new[] { caixa,lavatorio }),a =>
            {
                Assert.DoesNotContain(a.Trechos,t => t.FimMm.Equals(caixa.Entradas[0].PontoMm));
                Assert.Contains(a.Pendencias,s => s.Contains("Lavatório 4") && s.Contains("sifão próprio"));
            });
        }

        [Fact]
        public void MenosJoelhosNaSomaDosRamaisPrevaleceSobreAMelhorEntradaDoPrimeiroRalo()
        {
            double h=Math.Sqrt(.5);
            var a=new PecaSanitaria(3,TipoPecaSanitaria.RaloSeco,P(-390,1050,180),40) { DirecaoSaida=P(h,-h) };
            var b=new PecaSanitaria(4,TipoPecaSanitaria.RaloSeco,P(130,600,90),40) { DirecaoSaida=P(-h,-h) };
            var caixa=Caixa(Entrada(0),Entrada(180));
            foreach (var rede in PlanejadorSanitario.Gerar(new[]{a,b,caixa}))
            {
                var ramalA=Ramal(rede,a);
                var ramalB=Ramal(rede,b);
                Assert.Equal(caixa.Entradas[1].PontoMm,ramalA.Last().FimMm);
                Assert.Equal(caixa.Entradas[0].PontoMm,ramalB.Last().FimMm);
                var nos=TopologiaConexoesSanitarias.Analisar(ramalA.Concat(ramalB).ToArray()).Nos;
                Assert.Equal(3,nos.Count(n=>n.Tipo==TipoConexaoSanitaria.Joelho));
            }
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
