using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class RumoDeSaidaSanitarioTests
    {
        private static Ponto P(double x,double y,double z=0) => new Ponto(x,y,z);
        private static Ponto Eixo(double graus) => P(Math.Cos(graus*Math.PI/180),Math.Sin(graus*Math.PI/180));

        [Theory]
        [InlineData(0)]
        [InlineData(180)]
        [InlineData(225)]
        public void SaidaLivreMantemOBocalMaiorEmLinhaNaJuncaoQuandoCouber(double graus)
        {
            var pecas = new[] {
                new PecaSanitaria(1,TipoPecaSanitaria.Bacia,P(0,0,0),100){DirecaoSaida=P(0,0,-1)},
                new PecaSanitaria(2,TipoPecaSanitaria.CaixaSifonada,P(-38.855,332.477,-437.328),50){DirecaoSaida=P(-1,0)}
            };
            var opcoes = GeradorImplantacoes.Gerar(pecas, new ContextoImplantacao { DirecaoSaidaPreferida = Eixo(graus) });
            Assert.Equal(2, opcoes.Count);
            foreach (var op in opcoes)
            {
                var n = Assert.Single(TopologiaConexoesSanitarias.Analisar(op.Rede.Trechos).Nos,
                    p => p.Portas.Count == 3 && !p.Ventilacao);
                Assert.Equal(new[] {100d, 100d, 50d}, n.Portas.Select(p => p.DnMm).ToArray());
                ConferirRumo(Ponta(op.Rede,TipoTrechoSanitario.Esgoto), Eixo(graus));
            }
        }
        private static void ConferirVetor(Ponto esperado, Ponto obtido)
        {
            Assert.Equal(esperado.X, obtido.X, 12);
            Assert.Equal(esperado.Y, obtido.Y, 12);
            Assert.Equal(0, obtido.Z);
        }

        [Theory]
        [InlineData(0,197,180)]
        [InlineData(31,224,211)]
        [InlineData(-100,-167.5,-145)]
        [InlineData(179,-3,-1)]
        public void RumoDeMontagemUsaGradeLocalInclusiveRotacaoEBissetriz(double baseAngular,double pedido,double efetivo)
        {
            var boca=Eixo(baseAngular);
            var pecas=Banheiro();
            pecas[1].DirecaoSaida=P(boca.X,boca.Y,-.02);
            var escolhido=PlanejadorSanitario.RumoDeMontagem(pecas,Eixo(pedido));
            ConferirVetor(Eixo(efetivo),escolhido);
            ConferirVetor(escolhido,PlanejadorSanitario.RumoDeMontagem(pecas.Reverse().ToArray(),escolhido));
        }

        [Fact]
        public void SemBocaHorizontalORumoPermaneceLivre()
        {
            var pecas=Banheiro();
            pecas[1].DirecaoSaida=null;
            var pedido=Eixo(17.3);
            ConferirVetor(pedido,PlanejadorSanitario.RumoDeMontagem(pecas,pedido,out bool distintas));
            Assert.False(distintas);
            var opcoes=PlanejadorSanitario.Gerar(pecas,null,pedido);
            Assert.NotEmpty(opcoes);
            foreach(var opcao in opcoes) ConferirRumo(Ponta(opcao,TipoTrechoSanitario.Esgoto),pedido);
        }

        [Fact]
        public void GradesDistintasEscolhemOMenorDesvioSemDependerDaOrdemNemDoPonto()
        {
            var a=new PecaSanitaria(51,TipoPecaSanitaria.PiaCozinha,P(500,800),50){DirecaoSaida=Eixo(0)};
            var b=new PecaSanitaria(52,TipoPecaSanitaria.Tanque,P(-80,30),50){DirecaoSaida=Eixo(20)};
            foreach(var ps in new[]{new[]{a,b},new[]{b,a}})
            {
                ConferirVetor(Eixo(20),PlanejadorSanitario.RumoDeMontagem(ps,Eixo(16),out bool distintas));
                Assert.True(distintas);
                ConferirVetor(Eixo(0),PlanejadorSanitario.RumoDeMontagem(ps,Eixo(10)));
            }
        }

        [Fact]
        public void AFonteQueEntraNaCaixaNaoDefineOAzimuteDoColetor()
        {
            var pecas=Banheiro();
            var lav=new PecaSanitaria(30,TipoPecaSanitaria.Lavatorio,P(500,0),40){DirecaoSaida=Eixo(19)};
            pecas[1].Entradas=new[]{new EntradaCaixaSanitaria(P(0,100),40){FontesLigadas=new[]{lav.Id}}};
            ConferirVetor(Eixo(0),PlanejadorSanitario.RumoDeMontagem(pecas.Concat(new[]{lav}).ToArray(),Eixo(19),out bool distintas));
            Assert.False(distintas);
        }
        private static PecaSanitaria[] Banheiro() => new[] {
            new PecaSanitaria(10,TipoPecaSanitaria.Bacia,P(0,0,350),100){DirecaoSaida=P(0,0,-1)},
            new PecaSanitaria(20,TipoPecaSanitaria.CaixaSifonada,P(640,350,0),50){DirecaoSaida=P(0,-1)}
        };
        private static PecaSanitaria[] CozinhaServico() => new[] {
            new PecaSanitaria(10,TipoPecaSanitaria.PiaCozinha,P(0,0,700),50){DirecaoSaida=P(1,0)},
            new PecaSanitaria(20,TipoPecaSanitaria.Tanque,P(4200,1600,700),50){DirecaoSaida=P(0,1)}
        };
        private static TrechoSanitario Ponta(AlternativaSanitaria rede,TipoTrechoSanitario tipo)
        {
            var tubos=rede.Trechos.Where(t=>t.Tipo==tipo).ToArray();
            return Assert.Single(tubos,t=>tubos.All(outro=>!outro.InicioMm.Equals(t.FimMm)));
        }
        private static void ConferirRumo(TrechoSanitario ponta,Ponto rumo)
        {
            double x=ponta.FimMm.X-ponta.InicioMm.X, y=ponta.FimMm.Y-ponta.InicioMm.Y;
            double produto=(x*rumo.X+y*rumo.Y)/Math.Sqrt((x*x+y*y)*(rumo.X*rumo.X+rumo.Y*rumo.Y));
            Assert.InRange(produto,1-1e-9,1+1e-9);
            Assert.True(ponta.InicioMm.Z>ponta.FimMm.Z);
            Assert.True(ponta.DeclividadePercentual>=DeclividadeRamal.MinimoUsual(ponta.DnMm)-1e-6);
        }

        [Fact]
        public void DiametroParaAEntradaDaColunaReutilizaAsCargasDeCadaRede()
        {
            var fontes=CozinhaServico().Concat(Banheiro()).Concat(new[]{new PecaSanitaria(50,TipoPecaSanitaria.Tanque,P(900,500),50){UhcInformada=8}}).ToArray();
            Assert.Equal(100,PlanejadorSanitario.DiametroColetorMinimo(fontes,TipoTrechoSanitario.Esgoto));
            Assert.Equal(50,PlanejadorSanitario.DiametroColetorMinimo(fontes,TipoTrechoSanitario.Gordura));
            Assert.Equal(75,PlanejadorSanitario.DiametroColetorMinimo(fontes,TipoTrechoSanitario.Servico));
            Assert.Null(PlanejadorSanitario.DiametroColetorMinimo(fontes,TipoTrechoSanitario.Ventilacao));
            Assert.Equal(75,PlanejadorSanitario.DiametroColetorMinimo(new[]{new PecaSanitaria(90,TipoPecaSanitaria.MictorioValvula,P(0,0),40)},TipoTrechoSanitario.Esgoto));
        }

        [Theory]
        [InlineData(1,0)]
        [InlineData(0,1)]
        [InlineData(-1,0)]
        [InlineData(0,-1)]
        [InlineData(-3,2)]
        public void TodasAsAlternativasMantemRumoSemReceptorEOComprimentoDoVetorNaoMudaAProposta(double x,double y)
        {
            var perto=GeradorImplantacoes.Gerar(Banheiro(),new ContextoImplantacao{DirecaoSaidaPreferida=P(x,y)});
            var longe=GeradorImplantacoes.Gerar(Banheiro(),new ContextoImplantacao{DirecaoSaidaPreferida=P(x*10000,y*10000)});
            Assert.NotEmpty(perto);
            Assert.Equal(perto.Select(a=>a.Nome),longe.Select(a=>a.Nome));
            for(int i=0;i<perto.Count;i++)
            {
                var rede=perto[i].Rede;
                Assert.Empty(rede.DestinosAtendidos);
                Assert.Empty(TopologiaConexoesSanitarias.Analisar(rede.Trechos).Pendencias);
                Assert.Equal(rede.Trechos.Select(t=>t.FimMm),longe[i].Rede.Trechos.Select(t=>t.FimMm));
                ConferirRumo(Ponta(rede,TipoTrechoSanitario.Esgoto),PlanejadorSanitario.RumoDeMontagem(Banheiro(),P(x,y)));
            }
        }

        [Fact]
        public void ComPecasFixasAPrimeiraOpcaoUsaMenosJoelhosDeEsgotoEDesempataPeloComprimento()
        {
            var opcoes=GeradorImplantacoes.Gerar(Banheiro(),new ContextoImplantacao{DirecaoSaidaPreferida=P(3,2)});
            Assert.True(opcoes.Count>=2);
            var custos=opcoes.Select(o=>
            {
                var tubos=o.Rede.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto).ToArray();
                var nos=TopologiaConexoesSanitarias.Analisar(tubos);
                return (nos.Nos.Count(n=>n.Tipo==TipoConexaoSanitaria.Joelho),Math.Round(o.ComprimentoEsgotoMm,1));
            }).ToArray();
            Assert.Equal(custos.OrderBy(c=>c),custos);
        }

        [Theory]
        [InlineData(-1,-0.3)]
        [InlineData(1,0.3)]
        public void SaidaLivreDepoisDaConfluenciaMantemQuedaContinuaSemRetorno(double x,double y)
        {
            var bacia = new PecaSanitaria(1,TipoPecaSanitaria.Bacia,P(0,0,437),100){DirecaoSaida=P(0,0,-1)};
            var caixa = new PecaSanitaria(2,TipoPecaSanitaria.CaixaSifonada,P(-39,332),50){DirecaoSaida=P(-1,0)};
            var opcoes=PlanejadorSanitario.Gerar(new[]{bacia,caixa},null,P(x,y));
            Assert.NotEmpty(opcoes);
            foreach(var op in opcoes)
            {
                var tubos=op.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto).ToArray();
                var ponta=Ponta(op,TipoTrechoSanitario.Esgoto);
                double ex=ponta.FimMm.X-ponta.InicioMm.X, ey=ponta.FimMm.Y-ponta.InicioMm.Y;
                for(var t=ponta; ;)
                {
                    double dx=t.FimMm.X-t.InicioMm.X,dy=t.FimMm.Y-t.InicioMm.Y;
                    Assert.True(dx*dx+dy*dy>1);
                    Assert.True(dx*ex+dy*ey>=-0.001);
                    Assert.True(t.DeclividadePercentual>=DeclividadeRamal.MinimoUsual(t.DnMm)-1e-6);
                    var entradas=tubos.Where(a=>a.FimMm.Equals(t.InicioMm)).ToArray();
                    if(entradas.Length!=1 || entradas[0].PecaId.HasValue) break;
                    t=entradas[0];
                }
            }
        }

        [Theory]
        [InlineData(0,1)]
        [InlineData(-1,-1)]
        [InlineData(3,2)]
        public void CozinhaEServicoContinuamIndependentesNoMesmoRumo(double x,double y)
        {
            var rumo=P(x,y);
            var opcoes=PlanejadorSanitario.Gerar(CozinhaServico(),null,rumo);
            Assert.NotEmpty(opcoes);
            foreach(var op in opcoes)
            {
                Assert.Empty(op.DestinosAtendidos);
                var efetivo=PlanejadorSanitario.RumoDeMontagem(CozinhaServico(),rumo);
                ConferirRumo(Ponta(op,TipoTrechoSanitario.Gordura),efetivo);
                ConferirRumo(Ponta(op,TipoTrechoSanitario.Servico),efetivo);
            }
        }

        [Fact]
        public void BocaFisicaDaGorduraPrevaleceESomenteASaidaLivreDeServicoSegueORumo()
        {
            var pecas=CozinhaServico();
            var gordura=TipoTrechoSanitario.Gordura;
            var d=new DestinoSanitario(123,1,gordura,P(1800,0,664),P(-1,0),50);
            var rumo=P(0,-1);
            foreach(var op in PlanejadorSanitario.Gerar(pecas,new[]{d},rumo))
            {
                Assert.Same(d,Assert.Single(op.DestinosAtendidos));
                Assert.Equal(d.PontoMm,Ponta(op,gordura).FimMm);
                ConferirRumo(Ponta(op,TipoTrechoSanitario.Servico),rumo);
            }
        }

        [Fact]
        public void RedeComReceptorNaoParticipaDaGradeDaRedeQueTemPontaLivre()
        {
            var pecas=CozinhaServico();
            var gordura=TipoTrechoSanitario.Gordura;
            var d=new DestinoSanitario(123,1,gordura,P(1800,0,664),P(-1,0),50);
            pecas[1].DirecaoSaida=Eixo(12);
            var pedido=Eixo(1);
            var direto=PlanejadorSanitario.Gerar(pecas,new[]{d},pedido);
            var opcoes=GeradorImplantacoes.Gerar(pecas,new ContextoImplantacao{Destinos=new[]{d},DirecaoSaidaPreferida=pedido});
            Assert.NotEmpty(direto);
            Assert.NotEmpty(opcoes);
            foreach(var rede in direto.Concat(opcoes.Select(o=>o.Rede)))
            {
                Assert.Equal(d.PontoMm,Ponta(rede,gordura).FimMm);
                ConferirRumo(Ponta(rede,TipoTrechoSanitario.Servico),Eixo(12));
            }
        }

        [Theory]
        [InlineData(0,0,0)]
        [InlineData(0,0,1)]
        [InlineData(double.NaN,1,0)]
        public void RumoInvalidoExplicaARecusa(double x,double y,double z)
        {
            Assert.Contains("horizontal",Assert.Throws<ArgumentException>(()=>
                PlanejadorSanitario.Gerar(Banheiro(),null,P(x,y,z))).Message);
        }
    }
}
