using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class DestinosSanitariosTests
    {
        private static Ponto P(double x,double y,double z=0) => new Ponto(x,y,z);
        private static PecaSanitaria[] Banheiro() => new[] {
            new PecaSanitaria(1,TipoPecaSanitaria.Bacia,P(-47397.839,81217.421,-3550),100) { DirecaoSaida=P(0,0,-1) },
            new PecaSanitaria(2,TipoPecaSanitaria.CaixaSifonada,P(-47682.389,82725.378,-3879.585),50) { DirecaoSaida=P(0,-1,0) }
        };
        private static DestinoSanitario Coletor(double z,double dn=100) =>
            new DestinoSanitario(14130791,0,TipoTrechoSanitario.Esgoto,P(-48324.068,81002.505,z),P(0,0.999950,0.0099995),dn);
        // Urbitá #39, com a caixa na origem.
        private static PecaSanitaria Caixa39(int dn=50) =>
            new PecaSanitaria(14122226,TipoPecaSanitaria.CaixaSifonada,P(0,0,-2139.568),dn){DirecaoSaida=P(0,-1)};
        private static PecaSanitaria Bacia39() =>
            new PecaSanitaria(14207648,TipoPecaSanitaria.Bacia,P(49.160,-365.083,-1750),100){DirecaoSaida=P(0,0,-1)};
        private static DestinoSanitario Destino39() =>
            new DestinoSanitario(14076881,0,TipoTrechoSanitario.Esgoto,P(-752.136,-344.898,-2153.734),P(.7070714,-.7070714,.0099995),100){RecuoCurva45Mm=28.5};
        // As rotas que chegam à boca. O desenho do projetista sem queda suficiente tem os testes dele, em DesenhoDoProjetistaTests.
        private static AlternativaSanitaria[] QueChegam(IEnumerable<AlternativaSanitaria> opcoes) => opcoes.Where(o=>o.AvisoDeQueda==null).ToArray();
        // Queda que a porta lateral devolve ao centro da junção, porta × (2% − 1% × cos 45°): 1,27 mm no DN 50 e 1,41 no 75. Nos testes
        // de limite medidos antes dela, o coletor sobe esse tanto para o limite continuar no mesmo lugar.
        private const double Credito50=98.3*(2-.70710678)/100, Credito75=108.8*(2-.70710678)/100;
        // Entre o trecho marcado (eixo até o centro) e o anterior, a quebra fica no limite da luva: com a marca a junção não gira, e o
        // add-in orienta as peças pelas portas.
        private static void AssertQuebraAntesDaPortaNoLimite(AlternativaSanitaria op)
        {
            double Inclinacao(TrechoSanitario t) =>
                Math.Atan((t.InicioMm.Z-t.FimMm.Z)/Math.Sqrt(Math.Pow(t.FimMm.X-t.InicioMm.X,2)+Math.Pow(t.FimMm.Y-t.InicioMm.Y,2)))*180/Math.PI;
            foreach(var t in op.Trechos.Where(t=>t.EntradaLateralPelaPeca))
            {
                var anterior=Assert.Single(op.Trechos,a=>a.Tipo==TipoTrechoSanitario.Esgoto && a.PecaId==t.PecaId && a.FimMm.Equals(t.InicioMm));
                double quebra=Inclinacao(anterior)-Inclinacao(t);
                Assert.True(quebra<=TracadoRamal.LimiteDeAlinhamentoGraus+1e-6,$"{op.Nome}: quebra de {quebra:0.###}° antes da porta lateral");
            }
        }

        // Caixa DN 40 com curvas de 45° até a junção (linha 172,1 de UltimoTrecho...): o braço sai a mais de 2%, e com o crédito o eixo de
        // 172 mm até o centro quebraria 1,73° no joelho. A rota fica sem crédito e sem marca, e a junção gira como antes.
        [Fact]
        public void QuebraAcimaDaLuvaAntesDaPortaLateralFicaSemCredito()
        {
            var opcoes=CaixaNaOrigem(40,0,-286.436,-654.594,428.681,951.138,-548.422,-43.515,225);
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes,op=>Assert.DoesNotContain(op.Trechos,t=>t.EntradaLateralPelaPeca));
            Assert.Contains(opcoes,op=>op.Trechos.Any(t=>t.PecaId==1 && t.Tipo==TipoTrechoSanitario.Esgoto && t.DeclividadePercentual>2.1));
        }

        // A porta lateral da junção UnMEP segue o tronco: no DN 100 a 1%, ela desce a 1% × cos 45°, não aos 2% do DN 50. Até a face
        // da porta, o ramal da caixa segue a 2%; a porta devolve a diferença ao centro da junção.
        [Fact]
        public void PortaLateralDaJuncaoLevaAInclinacaoDaPecaNoUrbita39() => AssertPortaLateralComCredito(50,98.3);

        // O DN 40 entra pela bucha 50×40 e pela porta do DN 50: 149,6 mm com a inclinação da peça.
        [Fact]
        public void PortaLateralDoDn40UsaABuchaEAPorta() => AssertPortaLateralComCredito(40,149.6);

        [Fact]
        public void PortaLateralDoDn75LevaAInclinacaoDaPeca() => AssertPortaLateralComCredito(75,108.8);

        // Montagem original do escritório no #39: tronco DN 100 reto no eixo da bacia e um só joelho de 45° a 28,5 mm do tubo.
        private static bool EhReta39(IEnumerable<TrechoSanitario> trechos)
        {
            var esgoto=trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto && !t.PecaId.HasValue).ToList();
            var ultimo=esgoto.Where(t=>t.FimMm.Equals(Destino39().PontoMm)).ToList();
            if(ultimo.Count!=1) return false;
            var antes=esgoto.Where(t=>t.FimMm.Equals(ultimo[0].InicioMm)).ToList();
            return antes.Count==1 && Math.Abs(Math.Sqrt(Math.Pow(ultimo[0].FimMm.X-ultimo[0].InicioMm.X,2)+Math.Pow(ultimo[0].FimMm.Y-ultimo[0].InicioMm.Y,2))-28.5)<.1 &&
                Math.Abs(antes[0].InicioMm.Y-antes[0].FimMm.Y)<.01 && Math.Abs(antes[0].FimMm.Y-(-365.083))<1;
        }

        [Fact]
        public void Urbita39PropoeOTroncoRetoComUmJoelhoNoTubo()
        {
            var ops=PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39()},new[]{Destino39()});
            var reta=ops.FirstOrDefault(o=>EhReta39(o.Trechos));
            Assert.NotNull(reta);
            Assert.Null(PlanejadorSanitario.ConferirTomadas(reta.Trechos));
        }

        // A original inteira numa só opção: tronco reto, um joelho a 28,5 mm e a bacia ventilada pelo tê da caixa.
        [Fact]
        public void Urbita39TemAOriginalCompletaNumaOpcao()
        {
            var ops=PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39()},new[]{Destino39()});
            Assert.Contains(ops,o=>EhReta39(o.Trechos) && PelaCaixa(o.Nome));
        }

        // No Revit (22/12/2026), o joelho a 28,5 mm da boca foi recusado com o vértice 0,04 mm fora do eixo do coletor: o ramal chegava
        // a 1,14% e o coletor está a 1%. O vértice tem de ficar no eixo do coletor.
        // Com a boca mais baixa, a sobra vai para uma queda; com o coletor mais inclinado, o vértice sobe com ele.
        [Theory]
        [InlineData(1,0)]
        [InlineData(1,6.95)]
        [InlineData(1.14,150)]
        [InlineData(1.5,150)]
        [InlineData(2,150)]
        public void Urbita39JoelhoNaBocaFicaNoEixoDoColetor(double coletorPct,double maisBaixo)
        {
            var b=Destino39();
            double i=coletorPct/100, norma=Math.Sqrt(1+i*i), lado=Math.Sqrt(.5)/norma;
            var d=new DestinoSanitario(b.ElementoId,b.ConectorId,b.Rede,P(b.PontoMm.X,b.PontoMm.Y,b.PontoMm.Z-maisBaixo),
                P(lado,-lado,i/norma),b.DnMm){RecuoCurva45Mm=28.5};
            int naBoca=0;
            foreach(var op in QueChegam(PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39()},new[]{d})))
            {
                var ultimo=op.Trechos.Single(t=>t.FimMm.Equals(d.PontoMm));
                double h=Math.Sqrt(Math.Pow(ultimo.FimMm.X-ultimo.InicioMm.X,2)+Math.Pow(ultimo.FimMm.Y-ultimo.InicioMm.Y,2));
                if(Math.Abs(h-28.5)>.5) continue;
                naBoca++;
                Assert.InRange(ultimo.InicioMm.Z-(d.PontoMm.Z+h*i),-1e-6,1e-6);
                Assert.All(op.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto && !t.PecaId.HasValue && t.DeclividadePercentual.HasValue),
                    t=>Assert.True(t.DeclividadePercentual>=1-1e-6));
            }
            Assert.NotEqual(0,naBoca);
        }

        // O joelho UnMEP ocupa 28,5 mm até a face: um último trecho menor não tem como montar, nem na reserva.
        [Fact]
        public void Urbita39NaoTemUltimoTrechoMenorQueOJoelhoNemNaReserva()
        {
            var d=Destino39();
            var ops=GeradorImplantacoes.Gerar(new[]{Bacia39(),Caixa39()},new ContextoImplantacao{Destinos=new[]{d}});
            Assert.NotEmpty(ops);
            foreach(var op in ops.SelectMany(o=>new[]{o,o.ReservaDeMontagem}).Where(o=>o!=null && o.Rede.AvisoDeQueda==null))
            {
                var ultimo=op.Rede.Trechos.Single(t=>t.FimMm.Equals(d.PontoMm));
                double h=Math.Sqrt(Math.Pow(ultimo.FimMm.X-ultimo.InicioMm.X,2)+Math.Pow(ultimo.FimMm.Y-ultimo.InicioMm.Y,2));
                Assert.True(h>=28.5-.5,$"{op.Nome}: {h:0.###} mm");
            }
        }

        // Peças medidas no Revit em 22/12/2026: a porta lateral 100×50 tem 98,85 mm e a tolerância da montagem é de 0,001 mm.
        // O tubo aparado na face real tem de ficar acima dos 2% sem depender dela.
        [Fact]
        public void Urbita39RamalDaCaixaTemFolgaDeQuedaAteAFaceReal()
        {
            var marcados=PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39()},new[]{Destino39()}).SelectMany(o=>o.Trechos)
                .Where(t=>t.EntradaLateralPelaPeca).ToArray();
            Assert.NotEmpty(marcados);
            foreach(var t in marcados)
            {
                double h=Math.Sqrt(Math.Pow(t.FimMm.X-t.InicioMm.X,2)+Math.Pow(t.FimMm.Y-t.InicioMm.Y,2))-98.85;
                double queda=t.InicioMm.Z-t.FimMm.Z-98.85*.01*Math.Sqrt(.5);
                Assert.True(queda-.02*h>=.004,$"folga de {queda-.02*h:0.#####} mm");
            }
        }

        [Fact]
        public void Urbita39RetaVemAntesDoVNaImplantacaoAtual()
        {
            var atuais=GeradorImplantacoes.Gerar(new[]{Bacia39(),Caixa39()},new ContextoImplantacao{Destinos=new[]{Destino39()}})
                .Where(o=>o.Nome.StartsWith("Implantação atual",StringComparison.Ordinal)).ToArray();
            Assert.NotEmpty(atuais);
            Assert.True(EhReta39(atuais[0].Rede.Trechos),
                "Implantação atual: "+string.Join(" | ",atuais.Select(o=>o.Nome+(EhReta39(o.Rede.Trechos) ? " [reta]" : ""))));
        }

        // A bacia sem tê próprio, ventilada pelo tê da caixa, tem só uma espera.
        private static bool PelaCaixa(string nome) => nome.Contains("bacia ventilada pela caixa");

        // Montagem original do #39: a bacia sem tê próprio, ventilada pelo tê da caixa (NBR 8160, tabela 8). A com tê segue ao lado.
        [Fact]
        public void Urbita39MostraABaciaVentiladaPelaCaixaAoLadoDaComTe()
        {
            var ops=PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39()},new[]{Destino39()});
            var semTe=ops.Where(o=>o.Nome.Contains("bacia ventilada pela caixa")).ToArray();
            Assert.NotEmpty(semTe);
            Assert.Contains(ops,o=>!o.Nome.Contains("bacia ventilada pela caixa"));
            foreach(var o in semTe)
            {
                Assert.DoesNotContain(o.Trechos,t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==14207648);
                var ar=o.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==14122226);
                Assert.Equal(14207648,ar.VentilaPecaId);
                Assert.Equal(50,ar.DnMm,3);
                Assert.Null(PlanejadorSanitario.ConferirTomadas(o.Trechos));
                Assert.DoesNotContain(" · ",o.Nome);
            }
        }

        // A rede sem tê da bacia tem uma só tomada: as saídas da alça e a ligação à coluna só mexem na da caixa, e a rede
        // resultante continua a passar em ConferirTomadas.
        [Fact]
        public void BaciaVentiladaPelaCaixaGeraAlcaSoDaCaixa()
        {
            var semTe=PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39()},new[]{Destino39()}).First(o=>PelaCaixa(o.Nome));
            foreach(var colunas in new[]{Array.Empty<ColunaVentilacao>(),new[]{new ColunaVentilacao(42,P(400,400,-2500),2000,100)}})
            {
                var alternativas=EncaminhamentoVentilacao.ProporComSaidas(semTe,-1350,colunas);
                Assert.Contains(alternativas,a=>a.Nome.Contains("Alça"));
                foreach(var alt in alternativas)
                {
                    Assert.All(alt.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Ventilacao),t=>Assert.Equal(14122226,t.PecaId));
                    Assert.Single(TopologiaConexoesSanitarias.Analisar(alt.Trechos).Nos,n=>n.Ventilacao);
                    Assert.Null(PlanejadorSanitario.ConferirTomadas(alt.Trechos));
                }
            }
        }

        // Pelo tubo, da saída da bacia ao tê da caixa passa dos 2.400 mm da tabela 1 (DN 100): só a variante com tê.
        [Fact]
        public void BaciaLongeNaoVentilaPelaCaixa()
        {
            var b=Bacia39();
            var bacia=new PecaSanitaria(b.Id,b.Tipo,P(b.SaidaMm.X+2500,b.SaidaMm.Y,b.SaidaMm.Z),b.DnMm){DirecaoSaida=b.DirecaoSaida};
            var ops=PlanejadorSanitario.Gerar(new[]{bacia,Caixa39()},new[]{Destino39()});
            Assert.NotEmpty(ops);
            Assert.DoesNotContain(ops,o=>o.Nome.Contains("bacia ventilada pela caixa"));
        }

        // Bacia (6) e caixa DN 75 (12) passam de 17 UHC: a ventilação que serve as duas vai a DN 75 (tabela 8).
        [Fact]
        public void BaciaVentiladaPelaCaixaAcimaDe17UhcUsaDn75()
        {
            var caixa=Caixa39(75); caixa.UhcInformada=12;
            var semTe=PlanejadorSanitario.Gerar(new[]{Bacia39(),caixa},new[]{Destino39()}).Where(o=>PelaCaixa(o.Nome)).ToArray();
            Assert.NotEmpty(semTe);
            foreach(var o in semTe)
            {
                var ar=o.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==14122226);
                Assert.Equal(75,ar.DnMm,3);
                Assert.Null(PlanejadorSanitario.ConferirTomadas(o.Trechos));
            }
        }

        // Acima de 17 UHC a ventilação vai a DN 75, maior que o ramal DN 50 da caixa: esse tê não existe no catálogo, só a com tê.
        [Fact]
        public void CaixaDn50AcimaDe17UhcNaoVentilaABacia()
        {
            var bacia=Bacia39(); bacia.UhcInformada=16;
            var ops=PlanejadorSanitario.Gerar(new[]{bacia,Caixa39()},new[]{Destino39()});
            Assert.NotEmpty(ops);
            Assert.DoesNotContain(ops,o=>PelaCaixa(o.Nome));
        }

        // Rede montada à mão: bacia 2 (DN 100) desce v, segue l1 com a peça e l2 no ramal comum até a junção; a caixa 1 (DN 50) chega
        // à junção com 300 mm de ramal e o tê a "a" da boca. Percurso da bacia ao tê: v + l1 + l2 + 300 − a.
        private static TrechoSanitario Trecho(Ponto a,Ponto b,double dn,TipoTrechoSanitario tipo,int? peca,double uhc=8,int? ventila=null)
        {
            var t=(TrechoSanitario)Activator.CreateInstance(typeof(TrechoSanitario),BindingFlags.NonPublic|BindingFlags.Instance,null,
                new object[]{a,b,dn,uhc,tipo,peca},null);
            if(ventila.HasValue) typeof(TrechoSanitario).GetProperty(nameof(TrechoSanitario.VentilaPecaId)).SetValue(t,ventila);
            return t;
        }

        [Theory]
        [InlineData("aceita",null)]
        [InlineData("percurso 2401","Peça 2: a tomada de ventilação fica a 2401 mm da saída")]
        [InlineData("percurso 199","Peça 2: a tomada de ventilação fica a 199 mm da saída")]
        [InlineData("ventilação DN 40","Peça 2: a ventilação DN 40 da peça 1 serve a bacia com 8 UHC. A tabela 8 da NBR 8160 pede DN 50.")]
        [InlineData("ventilação DN 50 com 18 UHC","Peça 2: a ventilação DN 50 da peça 1 serve a bacia com 18 UHC. A tabela 8 da NBR 8160 pede DN 75.")]
        [InlineData("tomada própria","Peça 2: a bacia ventilada pelo tê da peça 1 não pode ter tomada própria.")]
        [InlineData("outra boca DN 100","Peça 2: só uma bacia no ramal pode ser ventilada pelo tê de outra peça (NBR 8160, 4.3.19).")]
        [InlineData("não chega à junção","Peça 2: o ramal da bacia não chega à junção com o ramal ventilado da peça 1.")]
        [InlineData("sem VentilaPecaId","Peça 2: a bacia não tem tomada de ventilação própria nem é ventilada pelo tê de outra peça (NBR 8160, 4.3.16).")]
        [InlineData("sem VentilaPecaId, com circuito",null)]
        [InlineData("VentilaPecaId só no 2º trecho","Peça 2: a bacia não tem tomada de ventilação própria nem é ventilada pelo tê de outra peça (NBR 8160, 4.3.16).")]
        public void ConferirTomadasDaBaciaVentiladaPelaCaixa(string caso,string motivo)
        {
            double v=300, l1=250, l2=250, a=100;
            if(caso=="percurso 2401") l2=1651;
            if(caso=="percurso 199") { v=100; l1=0; l2=89; a=290; }
            double x=l1+l2, z=-v;
            int dnVent=caso=="ventilação DN 40" ? 40 : 50;
            double uhc=caso=="ventilação DN 50 com 18 UHC" ? 18 : 8;
            int? ventila=caso.StartsWith("sem VentilaPecaId",StringComparison.Ordinal) || caso=="VentilaPecaId só no 2º trecho" ? (int?)null : 2;
            var juncao=P(x,0,z);
            var rede=new List<TrechoSanitario>{ Trecho(P(0,0,0),P(0,0,-v),100,TipoTrechoSanitario.Esgoto,2) };
            if(l1>0) rede.Add(Trecho(P(0,0,-v),P(l1,0,-v),100,TipoTrechoSanitario.Esgoto,2));
            rede.Add(Trecho(P(l1,0,-v),caso=="não chega à junção" ? P(x-10,0,z) : juncao,100,TipoTrechoSanitario.Esgoto,null));
            rede.Add(Trecho(P(x,300,z),P(x,300-a,z),50,TipoTrechoSanitario.Esgoto,1));
            rede.Add(Trecho(P(x,300-a,z),juncao,50,TipoTrechoSanitario.Esgoto,1));
            rede.Add(Trecho(juncao,P(x+600,0,z),100,TipoTrechoSanitario.Esgoto,null));
            rede.Add(Trecho(P(x,300-a,z),P(x+250,300-a,z+250),dnVent,TipoTrechoSanitario.Ventilacao,1,uhc,ventila));
            rede.Add(Trecho(P(x+250,300-a,z+250),P(x+250,300-a,z+650),dnVent,TipoTrechoSanitario.Ventilacao,1,uhc,
                caso=="VentilaPecaId só no 2º trecho" ? 2 : (int?)null));
            if(caso=="tomada própria")
                rede.Add(Trecho(P(l1,0,-v),P(l1,250,-v+250),50,TipoTrechoSanitario.Ventilacao,2));
            if(caso=="outra boca DN 100")
                rede.Add(Trecho(P(x+300,300,z),P(x+300,0,z),100,TipoTrechoSanitario.Esgoto,3));
            if(caso.EndsWith("com circuito",StringComparison.Ordinal))
                rede.Add(Trecho(P(x+300,0,z),P(x+300,0,z+400),100,TipoTrechoSanitario.Ventilacao,null));
            var recusa=PlanejadorSanitario.ConferirTomadas(rede);
            if(motivo==null) Assert.Null(recusa); else Assert.StartsWith(motivo,recusa);
        }

        private static void AssertPortaLateralComCredito(int dn,double porta)
        {
            var ops=PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39(dn)},new[]{Destino39()});
            Assert.Contains(ops.SelectMany(o=>o.Trechos),t=>t.EntradaLateralPelaPeca);
            foreach(var op in ops)
            foreach(var t in op.Trechos.Where(t=>t.EntradaLateralPelaPeca))
            {
                Assert.Equal(dn,t.DnMm,3);
                Assert.Equal(porta,t.PortaLateralMm,3);
                // Da face ao centro, 1% × cos 45°; até a face, a mesma declividade do trecho anterior, de pelo menos 2%.
                double ateAFace=t.DeclividadeAteAFace.Value;
                var anterior=Assert.Single(op.Trechos,a=>a.Tipo==TipoTrechoSanitario.Esgoto && a.PecaId==t.PecaId && a.FimMm.Equals(t.InicioMm));
                Assert.True(ateAFace>=2-1e-6,$"{op.Nome}: {ateAFace:0.###}% até a face");
                Assert.InRange(ateAFace,anterior.DeclividadePercentual.Value-.01,anterior.DeclividadePercentual.Value+.01);
                AssertQuebraAntesDaPortaNoLimite(op);
                var no=TopologiaConexoesSanitarias.Analisar(op.Trechos).Nos.Single(n=>n.PontoMm.Equals(t.FimMm));
                var lateral=no.Portas.Single(p=>p.EntradaLateralPelaPeca);
                double inclinacao=lateral.Direcao.Z/Math.Sqrt(lateral.Direcao.X*lateral.Direcao.X+lateral.Direcao.Y*lateral.Direcao.Y);
                Assert.InRange(inclinacao,.01*Math.Sqrt(.5)-1e-4,.01*Math.Sqrt(.5)+1e-4);
            }
        }

        // Com a caixa em linha, ela entra pela redução no tronco, não pela porta lateral: sem crédito. Geometria do teste do tê depois
        // do joelho no DN 40 com o coletor 0,8 mm mais baixo, em que a caixa em linha e a caixa na lateral chegam na mesma volta.
        [Fact]
        public void CaixaEmLinhaNaoRecebeCreditoDaPortaLateral()
        {
            var opcoes=CaixaNaOrigem(40,225,-276.996,342.329,446.021,-1080.057,901.936,-23.5,270);
            var emLinha=opcoes.Where(o=>o.Nome.Contains("(caixa em linha")).ToArray();
            Assert.NotEmpty(emLinha);
            Assert.All(emLinha,op=>Assert.DoesNotContain(op.Trechos,t=>t.EntradaLateralPelaPeca));
            Assert.All(opcoes.Where(o=>o.Nome.Contains("(caixa na lateral")),op=>Assert.Contains(op.Trechos,t=>t.EntradaLateralPelaPeca));
        }

        [Fact]
        public void BaciaSobreColetorEntraEmElevacaoERamalDaCaixaTemUmUnicoJoelho()
        {
            double h=Math.Sqrt(.5);
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(h,-h)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(239.678,-90.468,328.302),100){DirecaoSaida=P(0,0,-1)};
            var alvo=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(1240.177,-90.611,-17.071),
                P(-.99995,-.00008077,.0099995),100);
            // A 1ª opção passou a ser a bacia ventilada pela caixa, na lateral sem redução: este teste é da 1ª com tê.
            var melhor=GeradorImplantacoes.Gerar(new[]{bacia,caixa},new ContextoImplantacao{Destinos=new[]{alvo}}).First(o=>!PelaCaixa(o.Nome));
            var esgoto=melhor.Rede.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto).ToArray();
            Assert.Equal(1,melhor.JoelhosSaidaCaixas);
            Assert.Equal(1,esgoto.Count(t=>t.FimMm.Equals(alvo.PontoMm)));
            Assert.Equal(100,Assert.Single(esgoto,t=>t.ReducaoExcentricaMedida).DnMm);
            Assert.All(esgoto.Where(t=>t.DnMm==100),t=>Assert.InRange(Math.Abs(t.FimMm.Y-t.InicioMm.Y),0,.5));
            Assert.Contains(esgoto,t=>t.PecaId==bacia.Id && t.DeclividadePercentual>95 && t.DeclividadePercentual<110);
            Assert.All(esgoto.Where(t=>t.DeclividadePercentual.HasValue),
                t=>Assert.True(t.DeclividadeAteAFace>=DeclividadeRamal.MinimoUsual(t.DnMm)-1e-6));
            Assert.Equal(2,melhor.Rede.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Ventilacao).Select(t=>t.PecaId).Distinct().Count());
            Assert.All(melhor.Rede.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==caixa.Id),
                t=>Assert.Equal(50,t.DnMm));
            var descida=Assert.Single(esgoto,t=>t.InicioMm.Equals(bacia.SaidaMm));
            Assert.InRange(descida.InicioMm.Z-descida.FimMm.Z,39.999,40.001);
            // NBR 8160: a tomada da bacia ficava a 175 mm (0,4 + 1,35 DN). Agora fica a 2 DN: 40 mm de niple e 160 mm de diagonal.
            var tomada=melhor.Rede.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==bacia.Id).InicioMm;
            Assert.InRange(PlanejadorSanitario.AoLongoDoRamal(melhor.Rede.Trechos,bacia.Id,tomada,out _).Value,199.999,200.001);
            Assert.Null(PlanejadorSanitario.ConferirTomadas(melhor.Rede.Trechos));
        }

        // Com a tomada a 2 DN, a diagonal da bacia ainda precisa de 1,65 DN até a junção, a folga que a tomada antiga
        // a 1,35 DN deixava. Com a bacia a 260 mm a diagonal mede 321 mm e sobrariam 161 mm: a rota é descartada.
        [Theory]
        [InlineData(260,false)]
        [InlineData(265,true)]
        public void BaciaSobreColetorConservaAFolgaDoTeAteAJuncao(double cota,bool cabe)
        {
            double h=Math.Sqrt(.5);
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(h,-h)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(239.678,-90.468,cota),100){DirecaoSaida=P(0,0,-1)};
            var alvo=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(1240.177,-90.611,-17.071),
                P(-.99995,-.00008077,.0099995),100);
            if(!cabe)
            {
                Assert.Empty(QueChegam(PlanejadorSanitario.Gerar(new[]{bacia,caixa},new[]{alvo})));
                return;
            }
            var op=Assert.Single(PlanejadorSanitario.Gerar(new[]{bacia,caixa},new[]{alvo}),o=>o.Trechos.Any(t=>t.ReducaoExcentricaMedida));
            var tomada=op.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==bacia.Id).InicioMm;
            var juncao=op.Trechos.Single(t=>t.Tipo==TipoTrechoSanitario.Esgoto && t.InicioMm.Equals(tomada)).FimMm;
            Assert.InRange(PlanejadorSanitario.AoLongoDoRamal(op.Trechos,bacia.Id,tomada,out _).Value,199.999,200.001);
            Assert.True(Math.Sqrt(Math.Pow(tomada.X-juncao.X,2)+Math.Pow(tomada.Y-juncao.Y,2)+Math.Pow(tomada.Z-juncao.Z,2))>=165-1e-6);
        }

        [Fact]
        public void CurvaFinalUsaORecuoDaFamiliaParaChegarNaBocaFixa()
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(.99999994,.00033588)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(-157.778,979.232,355.867),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,0,TipoTrechoSanitario.Esgoto,P(415.637,-163.875,-7.993),
                P(0,.99995008,.00999151),100){RecuoCurva45Mm=28.53};
            var melhor=GeradorImplantacoes.Gerar(new[]{bacia,caixa},new ContextoImplantacao{Destinos=new[]{d}})[0];
            var ultimo=Assert.Single(melhor.Rede.Trechos,t=>t.FimMm.Equals(d.PontoMm));
            Assert.InRange(Math.Abs(ultimo.InicioMm.Y-ultimo.FimMm.Y),28.529,28.531);
            Assert.Equal(0,melhor.JoelhosSaidaCaixas);
            Assert.All(melhor.Rede.Trechos.Where(t=>t.Tipo==d.Rede && t.DeclividadePercentual.HasValue),
                t=>Assert.True(t.DeclividadeAteAFace>=DeclividadeRamal.MinimoUsual(t.DnMm)-1e-6));
        }

        [Fact]
        public void DeficitComCemMilimetrosDeSaidaDistingueQuedaInsuficienteDeFalhaDeEncaixe()
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(1,0)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(239,91,330),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(650,-650,-9.3),P(-.70707,.70707,.01),100);
            string aviso=Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(new[]{bacia,caixa},new[]{d})).Message;
            Assert.Contains("100 mm iniciais de DN 50",aviso);
            Assert.Contains("faltam pelo menos",aviso);
        }

        [Theory]
        [InlineData(261.109,89.383,512.324,965.351,404.211,-12.4835,true)]
        [InlineData(239.455,90.651,445.060,945.094,404.586,-10.914,false)]
        // 0,2 mm mais alto cabem de 156,65 a 158,27 mm de tubo da caixa. As sobras de amostra davam 145,8 mm, em que o corpo do tê da
        // tomada passa da face, e 158,3 mm, que erra o encaixe por 0,03 mm: a rota existia e era dada como impossível.
        [InlineData(261.109,89.383,512.324,965.351,404.211,-12.2835,true)]
        // 0,25 mm mais alto não há lugar: no menor tubo em que o tê cabe, 156,65 mm, a queda só chega a 1,99%.
        [InlineData(261.109,89.383,512.324,965.351,404.211,-12.2335,false)]
        // Bacia baixa: a junção de maior sobra põe a tomada da bacia a 196,5 mm, abaixo dos 2 DN; uma sobra menor a deixa
        // a 201,7 mm. A rota não pode sumir por causa da primeira candidata.
        [InlineData(221.109,129.383,374,965.351,404.211,-12.4835,true)]
        public void JuncaoMedidaAproveitaAFaceLateralQuandoAArticulacaoPermite(double bx,double by,double bz,
            double dx,double dy,double dz,bool cabe)
        {
            double h=Math.Sqrt(.5);
            var caixa=new PecaSanitaria(39,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(h,h)};
            var bacia=new PecaSanitaria(51,TipoPecaSanitaria.Bacia,P(bx,by,bz),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(67,0,TipoTrechoSanitario.Esgoto,P(dx,dy,dz),P(-.702705,-.711411,.0099995),100)
            {
                RecuoCurva45Mm=28.53,
                PerfilLateral=new PerfilJuncaoLateral{DnTronco=100,DnLateral=50,ComprimentoTronco=141.29,
                    ComprimentoTomada=113.3,FaceLateral=P(121.919,70.324,0),CossenoLateral=.7027675}
            };
            var pecas=new[]{bacia,caixa};
            if(!cabe)
            {
                Assert.Empty(QueChegam(PlanejadorSanitario.Gerar(pecas,new[]{d})));
                return;
            }
            var op=PlanejadorSanitario.Gerar(pecas,new[]{d})[0];
            var ramal=Assert.Single(op.Trechos,t=>t.JuncaoMedida!=null);
            var plano=ramal.JuncaoMedida;
            Assert.InRange(plano.DesvioGraus,0,1.2);
            var face=plano.FaceLateral;
            Assert.True(-face.Z>=.02*Math.Sqrt(face.X*face.X+face.Y*face.Y));
            Assert.True(face.Z-25>=plano.Saida.Z-50);
            var terminal=Assert.Single(op.Trechos,t=>t.FimMm.Equals(d.PontoMm));
            Assert.InRange(terminal.DeclividadePercentual.Value,.99999,1.001);
            // NBR 8160: o meio do tubo da caixa ficava a 86,7 mm da boca. A tomada passa a 2 DN, com o tê antes da face.
            var tomada=op.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==caixa.Id).InicioMm;
            Assert.InRange(PlanejadorSanitario.AoLongoDoRamal(op.Trechos,caixa.Id,tomada,out _).Value,99.999,100.001);
            Assert.Null(PlanejadorSanitario.ConferirTomadas(op.Trechos));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(37)]
        public void DuasChegadasAoMesmoColetorAproveitamAQuedaSemContramarcha(double graus)
        {
            double rad = graus * Math.PI / 180, c = Math.Cos(rad), s = Math.Sin(rad);
            Ponto Girar(double x, double y, double z) => P(x*c-y*s, x*s+y*c, z);
            var bacia = new PecaSanitaria(7, TipoPecaSanitaria.Bacia, P(0,0,0), 100) { DirecaoSaida=P(0,0,-1) };
            var caixa = new PecaSanitaria(19, TipoPecaSanitaria.CaixaSifonada, Girar(-38.855,332.477,-437.328), 50)
                { DirecaoSaida=Girar(-1,0,0) };
            var destino = new DestinoSanitario(37, 0, TipoTrechoSanitario.Esgoto,
                Girar(-5911.487,-3375.227,-536.364), Girar(0,0.999950152,0.009984685), 100);
            var contexto = new ContextoImplantacao { Destinos = new[] { destino } };
            // A 1ª opção passou a ser a bacia ventilada pela caixa, com o mesmo esgoto da 1ª com tê: o teste segue as com tê.
            var primeiras = GeradorImplantacoes.Gerar(new[] { bacia, caixa }, contexto).Where(o => !PelaCaixa(o.Nome)).Take(2).ToArray();
            Assert.Equal(2, primeiras.Length);
            var comprimentosFinais = primeiras.Select(op =>
            {
                Assert.Same(destino, Assert.Single(op.Rede.DestinosAtendidos));
                var trechos = op.Rede.Trechos.Where(t => t.Tipo == destino.Rede).ToArray();
                var terminal = Assert.Single(trechos, t => t.FimMm.Equals(destino.PontoMm));
                Assert.Equal(100, terminal.DnMm);
                Assert.All(trechos, t =>
                {
                    double dx = t.FimMm.X-t.InicioMm.X, dy = t.FimMm.Y-t.InicioMm.Y;
                    Assert.True(dx*c+dy*s < 0.01 && -dx*s+dy*c < 0.01);
                    Assert.True(t.InicioMm.Z > t.FimMm.Z);
                    if (t.DeclividadePercentual.HasValue)
                        Assert.True(t.DeclividadeAteAFace>=DeclividadeRamal.MinimoUsual(t.DnMm)-1e-6);
                });
                double Horizontal2(TrechoSanitario t) => Math.Pow(t.FimMm.X-t.InicioMm.X,2) + Math.Pow(t.FimMm.Y-t.InicioMm.Y,2);
                var comprimento = trechos.Sum(t => Math.Sqrt(Horizontal2(t) + Math.Pow(t.FimMm.Z-t.InicioMm.Z,2)));
                Assert.InRange(comprimento, 8300, 9000);
                var topo = TopologiaConexoesSanitarias.Analisar(trechos);
                Assert.Empty(topo.Pendencias);
                Assert.Equal(4, topo.Nos.Count(n => n.Tipo == TipoConexaoSanitaria.Joelho));
                return Math.Sqrt(Horizontal2(terminal));
            }).ToArray();
            Assert.InRange(comprimentosFinais[0], 124, 126);
            Assert.InRange(comprimentosFinais[1], 199, 201);
        }

        [Theory]
        [InlineData(-3914.635)]
        [InlineData(-3955.384)]
        [InlineData(-4100)]
        [InlineData(-4500)]
        public void ChegadaNaMesmaBocaComCotasDiferentesConfereQuedaEDn(double cota)
        {
            var d=Coletor(cota);
            var opcoes=PlanejadorSanitario.Gerar(Banheiro(),new[]{d});
            Assert.NotEmpty(opcoes);
            foreach(var op in opcoes)
            {
                Assert.Same(d,Assert.Single(op.DestinosAtendidos));
                var terminal=Assert.Single(op.Trechos,t=>t.FimMm.Equals(d.PontoMm));
                Assert.Equal(d.DnMm,terminal.DnMm);
                Assert.Equal(d.Rede,terminal.Tipo);
                Assert.All(op.Trechos.Where(t=>t.Tipo==d.Rede), t=>
                {
                    Assert.True(t.InicioMm.Z>t.FimMm.Z);
                    if(t.DeclividadePercentual.HasValue)
                        Assert.True(t.DeclividadeAteAFace>=DeclividadeRamal.MinimoUsual(t.DnMm)-1e-6);
                });
                Assert.Same(d,Assert.Single(EncaminhamentoVentilacao.Propor(op,null,Array.Empty<ColunaVentilacao>()).DestinosAtendidos));
            }
        }

        [Theory]
        [InlineData(263.270473,90.624977,402.519103,.707106781,.707106781,1072.466725,90.964608,-16.426941,-.999950004,.000002596,.009999500)]
        [InlineData(301.012956,-60.438503,425.961072,0,-1,629.798158,-856.494896,-18.127792,0,.999950003,.009999531)]
        public void JuncaoAntecipadaChegaAoColetorSemPerderAsTomadasOuAQueda(double bx,double by,double bz,
            double cx,double cy,double dx,double dy,double dz,double nx,double ny,double nz)
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(cx,cy)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(bx,by,bz),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(dx,dy,dz),P(nx,ny,nz),100);
            var opcoes=QueChegam(PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{d}));
            Assert.NotEmpty(opcoes);
            // A junção antecipada se reconhece pelo nome, que diz a montante da junção.
            Assert.Contains(opcoes,o=>new[]{"(caixa na lateral","(caixa em linha","(junção do catálogo"}.Any(o.Nome.Contains));
            foreach(var op in opcoes)
            {
                Assert.Same(d,Assert.Single(op.DestinosAtendidos));
                Assert.Null(PlanejadorSanitario.ConferirTomadas(op.Trechos));
                var rede=TopologiaConexoesSanitarias.Analisar(op.Trechos);
                Assert.Empty(rede.Pendencias);
                Assert.Single(rede.Nos,n=>n.Tipo==TipoConexaoSanitaria.Juncao && !n.Ventilacao);
                Assert.Equal(PelaCaixa(op.Nome) ? 1 : 2,rede.Nos.Count(n=>n.Ventilacao));
                var esgoto=op.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto).ToArray();
                Assert.Equal(50,Assert.Single(esgoto,t=>t.InicioMm.Equals(caixa.SaidaMm)).DnMm);
                Assert.Equal(100,Assert.Single(esgoto,t=>t.InicioMm.Equals(bacia.SaidaMm)).DnMm);
                Assert.Equal(d.PontoMm,Assert.Single(esgoto,t=>esgoto.All(s=>!s.InicioMm.Equals(t.FimMm))).FimMm);
                Assert.All(esgoto,t=>
                {
                    Assert.True(t.InicioMm.Z>t.FimMm.Z);
                    if(t.DeclividadePercentual.HasValue)
                        Assert.True(t.DeclividadeAteAFace>=DeclividadeRamal.MinimoUsual(t.DnMm)-1e-6);
                });
            }
        }

        // Nestas duas geometrias, a única junção antecipada que chegava ao coletor punha a tomada da caixa a 40 mm da boca
        // (0,4 de um 1º trecho de 100 mm), abaixo dos 2 DN = 100 mm da NBR 8160. Com o 1º trecho maior falta queda e espaço.
        // Com o tê depois do joelho também não há rota, nem com ele a 2 DN no 1º trecho: no ERC-10962403 o 1º trecho com joelho
        // tem no máximo 3 DN (sobrariam 7 mm de tubo até o joelho), e no ERC-10964058 as junções com o 1º trecho de 162,5 a
        // 187,5 mm batem no ramal da bacia ou ficam sem 1 mm de queda. As cotas sobem Credito50, a queda que a porta lateral devolve.
        [Theory]
        [InlineData(308.281994,-234.75,300.378467,0,1,644.143543,739.843794,-13.374354+Credito50,-.707071428,-.707071428,.009999500)]
        [InlineData(298.468007,66.602707,469.908057,0,1,621.036360,634.084292,-13.134416+Credito50,-.707071344,-.707071344,.010011445)]
        public void JuncaoAntecipadaComATomadaDaCaixaA40MmEDescartada(double bx,double by,double bz,
            double cx,double cy,double dx,double dy,double dz,double nx,double ny,double nz)
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(cx,cy)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(bx,by,bz),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(dx,dy,dz),P(nx,ny,nz),100);
            var opcao=Assert.Single(PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{d}));
            Assert.NotNull(opcao.AvisoDeQueda);
            string msg=string.Join(" ",opcao.Pendencias);
            // A queda que falta nas outras rotas não explica tudo: a mensagem diz que a regra da tomada também descartou rotas
            // e cita a última recusa avaliada, que pode ser de outra junção.
            Assert.Contains("Também foram descartadas rotas pela distância da tomada de ventilação. Peça 1: a tomada de ventilação fica a",msg);
            Assert.Contains("No ramal DN 50, a NBR 8160 pede pelo menos 100 mm (2 DN)",msg);
        }

        // Com o 1º trecho da caixa curto (a tomada ficaria a 57 mm da boca), sem os 3,1 DN que comportam nele o tê a 2 DN, o tê vai
        // para depois do joelho de 45°: a 2,25 DN dele e com pelo menos 2,75 DN até a junção, a reserva das bolsas da caixa, que assim
        // não falta. A tomada passa dos 2 DN e a espera sai perpendicular ao trecho do tê. Banheiros do Urbitá que ficavam sem rota
        // com a regra dos 2 DN.
        [Theory]
        [InlineData(49.668189247,-365.461605628,326.270589328,0,-1,-728.520186452,-228.213643114,-13.155296717+Credito50,.707071428,-.707071428,.0099995)] // 14207549.14126258.14077490.2
        [InlineData(49.301971779,-364.123451988,371.531055865,0,-1,-952.884673798,-67.595164453,-16.558444342+Credito50,0,-.999950004,.0099995)] // 14207785.14123914.14076931.0
        public void JuncaoAntecipadaComPrimeiroTrechoCurtoPoeOTeDaCaixaDepoisDoJoelho(double bx,double by,double bz,
            double cx,double cy,double dx,double dy,double dz,double nx,double ny,double nz)
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(cx,cy)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(bx,by,bz),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(dx,dy,dz),P(nx,ny,nz),100);
            double H(TrechoSanitario t) => Math.Sqrt(Math.Pow(t.FimMm.X-t.InicioMm.X,2)+Math.Pow(t.FimMm.Y-t.InicioMm.Y,2));
            double Cos(TrechoSanitario a,TrechoSanitario b) => ((a.FimMm.X-a.InicioMm.X)*(b.FimMm.X-b.InicioMm.X)+
                (a.FimMm.Y-a.InicioMm.Y)*(b.FimMm.Y-b.InicioMm.Y))/(H(a)*H(b));
            var opcoes=PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{d});
            Assert.All(opcoes,op=>Assert.Null(PlanejadorSanitario.ConferirTomadas(op.Trechos)));
            var laterais=opcoes.Where(o=>o.Nome.Contains("(caixa na lateral")).ToArray();
            Assert.NotEmpty(laterais);
            Assert.All(laterais,op=>
            {
                var espera=op.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==caixa.Id);
                Assert.True(PlanejadorSanitario.AoLongoDoRamal(op.Trechos,caixa.Id,espera.InicioMm,out double dn)>=100);
                Assert.Equal(50,dn);
                var ramal=op.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto && t.PecaId==caixa.Id).ToArray();
                var primeiro=Assert.Single(ramal,t=>t.InicioMm.Equals(caixa.SaidaMm));
                var ateTe=Assert.Single(ramal,t=>t.FimMm.Equals(espera.InicioMm));
                var aposTe=Assert.Single(ramal,t=>t.InicioMm.Equals(espera.InicioMm));
                Assert.True(H(primeiro)<155);
                Assert.Equal(primeiro.FimMm,ateTe.InicioMm);
                Assert.InRange(Cos(primeiro,ateTe),Math.Sqrt(.5)-1e-6,Math.Sqrt(.5)+1e-6);
                Assert.InRange(H(ateTe),112.5-1e-6,112.5+1e-6);
                Assert.True(H(aposTe)>=137.5-1e-6);
                Assert.InRange(Cos(ateTe,espera),-1e-6,1e-6);
                Assert.All(ramal,t=>Assert.True(t.InicioMm.Z>t.FimMm.Z && t.DeclividadeAteAFace>=DeclividadeRamal.MinimoUsual(t.DnMm)-1e-6));
                var rede=TopologiaConexoesSanitarias.Analisar(op.Trechos);
                Assert.Empty(rede.Pendencias);
                Assert.Single(rede.Nos,n=>n.Tipo==TipoConexaoSanitaria.Juncao && !n.Ventilacao);
                Assert.Equal(PelaCaixa(op.Nome) ? 1 : 2,rede.Nos.Count(n=>n.Ventilacao));
            });
        }

        // No Urbitá 14207648.14122226.14076887.2, que ficava sem rota, o 2º trecho de 237,5 mm não dá 2,25 DN do joelho ao tê e
        // 2,75 DN dele à junção (o lado curto do tê, 27 mm, e a porta lateral, 99 mm, já somam 126), e o tê centrado no 1º trecho de
        // 162,5 mm fica a 81 mm da boca. Com pelo menos 3,1 DN até o joelho de 45°, o tê fica no 1º trecho a 2 DN da boca: o lado
        // longo (86 mm) para a caixa deixa 14 mm de tubo, e o curto e o joelho (16 mm), 19,5 mm. No Urbitá 14207549.14126258.14077500.2
        // com a bacia 40 mm adiante em X, o 1º trecho tem 155,1 mm e sobram 12,1 mm, no limite de 1 cm.
        [Theory]
        [InlineData(49.159889233,-365.082635283,389.568246008,-703.421036511,-365.076252049,-13.595349953)]
        [InlineData(89.668189247,-365.461605628,326.270589328,-562.735807101,-365.461605628,-10.928953248+Credito50)]
        public void JuncaoAntecipadaComPrimeiroTrechoDe3DnPoeOTeDaCaixaA2DnNele(double bx,double by,double bz,double dx,double dy,double dz)
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(0,-1)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(bx,by,bz),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(dx,dy,dz),P(.999950004,0,.0099995),100);
            double H(TrechoSanitario t) => Math.Sqrt(Math.Pow(t.FimMm.X-t.InicioMm.X,2)+Math.Pow(t.FimMm.Y-t.InicioMm.Y,2));
            double Cos(TrechoSanitario a,TrechoSanitario b) => ((a.FimMm.X-a.InicioMm.X)*(b.FimMm.X-b.InicioMm.X)+
                (a.FimMm.Y-a.InicioMm.Y)*(b.FimMm.Y-b.InicioMm.Y))/(H(a)*H(b));
            var opcoes=PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{d});
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes,op=>
            {
                Assert.Null(PlanejadorSanitario.ConferirTomadas(op.Trechos));
                var espera=op.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==caixa.Id);
                Assert.InRange(PlanejadorSanitario.AoLongoDoRamal(op.Trechos,caixa.Id,espera.InicioMm,out _).Value,100-1e-6,100.1);
                var ramal=op.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto && t.PecaId==caixa.Id).ToArray();
                var ateTe=Assert.Single(ramal,t=>t.InicioMm.Equals(caixa.SaidaMm));
                Assert.Equal(espera.InicioMm,ateTe.FimMm);
                // Do tê o ramal segue no mesmo rumo até o joelho de 45°, a pelo menos 1,1 DN dele (27 + 16 mm e 1 cm de tubo).
                var aposTe=Assert.Single(ramal,t=>t.InicioMm.Equals(espera.InicioMm));
                var depoisDoJoelho=Assert.Single(ramal,t=>t.InicioMm.Equals(aposTe.FimMm));
                Assert.InRange(Cos(ateTe,aposTe),1-1e-6,1+1e-6);
                Assert.InRange(H(aposTe),55-1e-6,100);
                Assert.InRange(Cos(aposTe,depoisDoJoelho),Math.Sqrt(.5)-1e-6,Math.Sqrt(.5)+1e-6);
                Assert.InRange(Cos(ateTe,espera),-1e-6,1e-6);
                Assert.All(ramal,t=>Assert.True(t.InicioMm.Z>t.FimMm.Z && t.DeclividadeAteAFace>=DeclividadeRamal.MinimoUsual(t.DnMm)-1e-6));
                var rede=TopologiaConexoesSanitarias.Analisar(op.Trechos);
                Assert.Empty(rede.Pendencias);
                Assert.Single(rede.Nos,n=>n.Tipo==TipoConexaoSanitaria.Juncao && !n.Ventilacao);
                Assert.Equal(PelaCaixa(op.Nome) ? 1 : 2,rede.Nos.Count(n=>n.Ventilacao));
            });
        }

        // No Urbitá 14207648.14122226.14076887.2 com o coletor mais alto, a queda aproxima a junção da caixa e encurta o 2º trecho, do
        // vértice do joelho de 45° ao centro da junção. Com o tê a 2 DN no 1º trecho, ele precisa comportar o joelho (16 mm), a porta
        // lateral da junção 100×50 (98,9 mm) e 1 cm de tubo: 125 mm. Com o coletor 1,16 mm (mais Credito50) acima de −13,595, o 2º
        // trecho tem 125 mm e passa.
        [Fact]
        public void JuncaoAntecipadaComSegundoTrechoDe125MmPassa()
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(0,-1)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(49.159889233,-365.082635283,389.568246008),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(-703.421036511,-365.076252049,-12.435349953+Credito50),P(.999950004,0,.0099995),100);
            double H(TrechoSanitario t) => Math.Sqrt(Math.Pow(t.FimMm.X-t.InicioMm.X,2)+Math.Pow(t.FimMm.Y-t.InicioMm.Y,2));
            var opcoes=PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{d});
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes,op=>
            {
                Assert.Null(PlanejadorSanitario.ConferirTomadas(op.Trechos));
                var espera=op.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==caixa.Id);
                Assert.InRange(PlanejadorSanitario.AoLongoDoRamal(op.Trechos,caixa.Id,espera.InicioMm,out _).Value,100-1e-6,100.1);
                var ramal=op.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto && t.PecaId==caixa.Id).ToArray();
                var ateTe=Assert.Single(ramal,t=>t.InicioMm.Equals(caixa.SaidaMm));
                Assert.Equal(espera.InicioMm,ateTe.FimMm);
                var aposTe=Assert.Single(ramal,t=>t.InicioMm.Equals(ateTe.FimMm));
                var segundo=Assert.Single(ramal,t=>t.InicioMm.Equals(aposTe.FimMm));
                Assert.InRange(H(ateTe)+H(aposTe),162.5-1e-6,162.5+1e-6);
                Assert.InRange(H(segundo),125-1e-6,125+1e-6);
                var rede=TopologiaConexoesSanitarias.Analisar(op.Trechos);
                Assert.Empty(rede.Pendencias);
                Assert.Equal(segundo.FimMm,Assert.Single(rede.Nos,n=>n.Tipo==TipoConexaoSanitaria.Juncao && !n.Ventilacao).PontoMm);
            });
        }

        // Com o coletor 1,29 mm (mais Credito50) acima de −13,595, só a junção com o 2º trecho de 112,5 mm tem queda, e o joelho e a
        // porta lateral não cabem nele: a montagem no Revit falharia. A rota é descartada, e a mensagem cita também
        // as rotas recusadas pela tomada.
        [Fact]
        public void JuncaoAntecipadaComSegundoTrechoMenorQue125MmEDescartada()
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(0,-1)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(49.159889233,-365.082635283,389.568246008),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(-703.421036511,-365.076252049,-12.305349953+Credito50),P(.999950004,0,.0099995),100);
            string msg=Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{d})).Message;
            Assert.Contains("Também foram descartadas rotas pela distância da tomada de ventilação. Peça 1: a tomada de ventilação fica a",msg);
        }

        // Na 1ª volta da junção antecipada, com o tê centrado no 1º trecho, vale o mesmo mínimo de 125 mm no 2º trecho. No Revit, em
        // 02/12/2026, o joelho de 45° DN 50 e a porta lateral da junção 100×50 somaram 114,8 mm. No Urbitá 14207422.14127454.14078043.3
        // a opção com o 2º trecho de 112,5 mm falhou no joelho e sai; fica a de 225 mm. No 14207648.14122226.14076881.0 o 2º trecho
        // de 125 mm montou com 10,2 mm de tubo e fica. No 14207462.14127007.14078043.2, sem a única rota (112,5 mm), a 2ª volta põe
        // o tê a 2 DN no 1º trecho de 162,5 mm, e o 2º fica com 137,5 mm.
        [Theory]
        [InlineData(99.989996668,-516.623222224,376.567266992,-608.435923729,-392.07276188,-14.157674236+Credito50,.707093714,-.707058361,.009324905,225)]
        [InlineData(49.159889233,-365.082635283,389.568246008,-752.135747205,-344.897958192,-14.16607829+Credito50,.707071428,-.707071428,.0099995,125)]
        [InlineData(49.633428013,-364.117739282,351.65132797,-748.869324913,2618.12875674,-38.959678526,-.000000912,-.999947779,.010219563,137.5)]
        public void JuncaoAntecipadaComTeCentradoExigeSegundoTrechoDe125Mm(double bx,double by,double bz,
            double dx,double dy,double dz,double nx,double ny,double nz,double segundoQueFica)
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(0,-1)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(bx,by,bz),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(dx,dy,dz),P(nx,ny,nz),100);
            double H(TrechoSanitario t) => Math.Sqrt(Math.Pow(t.FimMm.X-t.InicioMm.X,2)+Math.Pow(t.FimMm.Y-t.InicioMm.Y,2));
            var segundos=PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{d}).Select(op=>
            {
                var juncao=Assert.Single(TopologiaConexoesSanitarias.Analisar(op.Trechos).Nos,n=>n.Tipo==TipoConexaoSanitaria.Juncao && !n.Ventilacao);
                return H(Assert.Single(op.Trechos,t=>t.Tipo==TipoTrechoSanitario.Esgoto && t.PecaId==caixa.Id && t.FimMm.Equals(juncao.PontoMm)));
            }).ToArray();
            Assert.All(segundos,s=>Assert.True(s>=125-1e-6,"2º trecho de "+s+" mm"));
            Assert.Contains(segundos,s=>Math.Abs(s-segundoQueFica)<1e-6);
        }

        private static IReadOnlyList<AlternativaSanitaria> CaixaNaOrigem(int dn,double grausCaixa,double bx,double by,double bz,
            double dx,double dy,double dz,double grausDestino)
        {
            double Rad(double graus) => graus*Math.PI/180;
            return PlanejadorSanitario.Gerar(new[]
            {
                new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),dn){DirecaoSaida=P(Math.Cos(Rad(grausCaixa)),Math.Sin(Rad(grausCaixa)))},
                new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(bx,by,bz),100){DirecaoSaida=P(0,0,-1)}
            },new[]{new DestinoSanitario(3,0,TipoTrechoSanitario.Esgoto,P(dx,dy,dz),
                P(Math.Cos(Rad(grausDestino))*.99995,Math.Sin(Rad(grausDestino))*.99995,.0099995),100)});
        }

        // Da última curva, em planta ou na queda, ao centro da junção com o DN 100 têm de caber o joelho, a porta lateral e 1 cm de tubo.
        // As medidas são das peças UnMEP, montadas no Revit em 02 e 08/12/2026. O DN 40 entra pela junção 100×50 com a bucha 50×40
        // de 51,3 mm. Com 2 DN no DN 50, o planejador escolhia rotas que não montam. Com 2,5 DN no DN 75, recusava rotas que cabem. As
        // geometrias vêm de uma varredura aleatória. O 1º número é o trecho livre esperado em uma das opções, e o comentário dá o de antes.
        [Theory]
        [InlineData(179.65,50,180,-498.219,-509.51,312.222,-684.764,176.926,-30.243,270)] // 108,9: um joelho
        [InlineData(158,50,0,506.547,319.497,319.652,144.416,-471.601,-23.725,0)] // 108,0: caminho de curvas de 45°
        [InlineData(125,50,0,-505.48,-296.986,323.759,355.965,657.866,-270.229,225)] // 122,0: queda em diagonal
        [InlineData(125,50,0,-130.966,721.302,326.841,-3.018,-581.832,-155.535,90)] // 123,1: queda em diagonal, a única rota
        [InlineData(230.6,50,270,-456.608,730.696,347.388,581.545,55.329,-257.049,180)] // 108,8: a diagonal não cabe, e a queda vertical sim
        [InlineData(140,50,90,480.866,132.742,405.885,-196.775,700.991,-416.766,270)] // 139,2: queda vertical
        [InlineData(140,50,270,396.178,709.404,417.815,-73.162,-489.9,-247.192,45)] // 133,4: queda vertical, a única rota
        [InlineData(140,50,90,-504.86,-675.393,373.831,-11.401,432.805,-344.865,315)] // 135,7: queda vertical no braço reto
        [InlineData(166.25,75,0,-284.035,715.775,362.333,1409.143,-117.53,-304.975,180)] // 166,2: um joelho, que 2,5 DN recusaria
        [InlineData(150.1,75,45,727.763,704.229,392.385,-260.134,559.454,-22.334,0)] // 150,1: curvas de 45°, que 2,5 DN recusaria
        [InlineData(150,75,315,-443.076,584.045,420.91,-830.288,1074.867,-35.148,45)] // nenhuma rota: 2,5 DN na junção antecipada
        [InlineData(165,75,180,-609.09,-100.414,330.796,-179.348,831.274,-437.166,270)] // 160,3: queda vertical
        [InlineData(180,40,0,241.866,-20.202,418.309,-769.313,887.403,-23.88,0)] // 110,0: junção antecipada
        [InlineData(172.1,40,0,-286.436,-654.594,428.681,951.138,-548.422,-43.515,225)] // 120,1: curvas de 45°, a única rota
        [InlineData(172,40,90,556.541,772.563,418.682,-534.708,495.161,-180.325,0)] // 152,2: queda em diagonal
        [InlineData(184,40,225,827.251,547.537,384.75,-531.665,74.82,-508.633,0)] // 132,9: queda vertical
        public void UltimoTrechoDoRamalDaCaixaComportaOJoelhoEAPortaLateral(double livreEsperado,int dn,double grausCaixa,
            double bx,double by,double bz,double dx,double dy,double dz,double grausDestino)
        {
            var livres=new List<double>();
            Assert.All(CaixaNaOrigem(dn,grausCaixa,bx,by,bz,dx,dy,dz,grausDestino),op=>
            {
                var rede=TopologiaConexoesSanitarias.Analisar(op.Trechos);
                Assert.Empty(rede.Pendencias);
                AssertQuebraAntesDaPortaNoLimite(op);
                double AoLongo(Ponto p) => PlanejadorSanitario.AoLongoDoRamal(op.Trechos,1,p,out _) ?? 0;
                var curva=rede.Nos.Where(n=>n.Tipo==TipoConexaoSanitaria.Joelho).OrderBy(n=>AoLongo(n.PontoMm)).Last();
                if(AoLongo(curva.PontoMm)==0) return; // Reto da caixa até a junção, sem curva antes dela.
                double livre=AoLongo(op.Trechos.Last(t=>t.Tipo==TipoTrechoSanitario.Esgoto && t.PecaId==1).FimMm)-AoLongo(curva.PontoMm);
                double joelho=curva.AnguloGraus<60 ? (dn==40 ? 11.5 : dn==50 ? 16 : 21.5) : dn==40 ? 23.4 : dn==50 ? 30.9 : 43.6;
                double tubo=livre-joelho-(dn==75 ? 109.4 : dn==40 ? 98.9+51.3 : 98.9);
                Assert.True(tubo>9.9,$"{op.Nome}: {tubo:0.##} mm de tubo em {livre:0.##} mm livres depois da curva de {curva.AnguloGraus:0.#}°");
                livres.Add(livre);
            });
            Assert.True(livres.Any(l=>Math.Abs(l-livreEsperado)<.2),$"Esperado {livreEsperado}; trechos livres: {string.Join(" / ",livres.Select(l=>l.ToString("0.##")))}");
        }

        // A única rota tem 225,2 mm para a queda vertical: com 140 até a junção, sobrariam 85 antes da queda, abaixo dos 2 DN.
        // Antes, ela saía com 112,6 mm até a junção, 17 a menos que as peças.
        [Fact]
        public void QuedaVerticalSemDoisDnAntesDelaERecusada() =>
            Assert.Throws<ArgumentException>(()=>CaixaNaOrigem(50,315,513.195,885.773,367.872,265.256,-374.216,-386.527,90));

        // Com o tê de ventilação da caixa como último nó antes da junção com o DN 100, entre os dois têm de caber o lado do tê, a porta
        // lateral e 1 cm de tubo. Peças UnMEP montadas no Revit em 08/12/2026: o Te_Juncao da tomada (ventilação DN 40) tem 23 mm do centro
        // a cada porta do ramal no DN 40, 21,2 no 50 e 33,4 no 75; a porta lateral tem 98,9 mm no DN 50, 109,4 no 75 e, com a bucha 50×40,
        // 150,1 no 40. No 1º trecho, o tê recua para a boca até os 2 DN da NBR 8160. Geometrias da varredura aleatória: o 1º número é a
        // distância esperada do tê ao centro da junção em uma das opções, e o comentário dá a de antes.
        [Theory]
        [InlineData(130,50,0,-543.147,461.69,403.206,847.354,-607.938,-310.814,135)] // 119,7: braço reto de 239 mm
        [InlineData(130,50,270,-729.343,198.702,420.594,1096.33,-420.883,-23.74,315)] // 125,0: junção antecipada, braço reto de 250 mm
        [InlineData(184,40,270,721.508,51.475,379.585,-316.71,-597.065,-307.252,45)] // 160,4: mesmo ramal, braço reto de 280 mm
        public void TeDaCaixaAntesDaJuncaoComportaOLadoDoTeEAPortaLateral(double teAteJuncaoEsperado,int dn,double grausCaixa,
            double bx,double by,double bz,double dx,double dy,double dz,double grausDestino)
        {
            var distancias=new List<double>();
            Assert.All(CaixaNaOrigem(dn,grausCaixa,bx,by,bz,dx,dy,dz,grausDestino),op=>
            {
                Assert.Empty(TopologiaConexoesSanitarias.Analisar(op.Trechos).Pendencias);
                Assert.Null(PlanejadorSanitario.ConferirTomadas(op.Trechos));
                AssertQuebraAntesDaPortaNoLimite(op);
                double? ate=TeAteAJuncao(op,dn);
                if(!ate.HasValue) return;
                AssertTuboAteAJuncao(op,dn,ate.Value);
                distancias.Add(ate.Value);
            });
            Assert.True(distancias.Any(x=>Math.Abs(x-teAteJuncaoEsperado)<.2),
                $"Esperado {teAteJuncaoEsperado}; do tê à junção: {string.Join(" / ",distancias.Select(x=>x.ToString("0.##")))}");
        }

        // No DN 40, o tê depois do joelho ficava a 2,75 DN (110 a 130 mm) do centro da junção, e não cabem o lado do tê, a bucha e a porta
        // lateral. Essas junções com a caixa na lateral saem, e o tê depois do joelho que fica tem o mínimo até a junção.
        [Fact]
        public void TeDepoisDoJoelhoNoDn40SemOMinimoAteAJuncaoEDescartado()
        {
            var opcoes=CaixaNaOrigem(40,225,-276.996,342.329,446.021,-1080.057,901.936,-22.703,270);
            var teDepoisDoJoelho=opcoes.Where(op=>
            {
                var te=op.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==1).InicioMm;
                return !op.Trechos.Any(t=>t.InicioMm.Equals(P(0,0)) && t.FimMm.Equals(te));
            }).ToArray();
            Assert.NotEmpty(teDepoisDoJoelho);
            Assert.All(teDepoisDoJoelho,op=>AssertTuboAteAJuncao(op,40,Assert.NotNull(TeAteAJuncao(op,40))));
        }

        // No DN 75, a junção antecipada com braço reto de 4 DN (300 mm) punha o tê a 2 DN da boca e a 150 mm da junção: 7,2 mm de tubo entre
        // o tê (33,4 mm) e a porta lateral (109,4). O tê não recua sem sair dos 2 DN, e essa era a única rota.
        [Fact]
        public void TeA150MmDaJuncaoNoDn75SemComoRecuarERecusado() =>
            Assert.Throws<ArgumentException>(()=>CaixaNaOrigem(75,0,-513.965,-144.068,376.865,1130.984,1192.621,-21.522+Credito75,270));

        // O tê a menos de 2 DN da boca chega a ConferirTomadas, que recusa a rota pela distância da tomada. O mínimo até a junção não a
        // corta antes, e a mensagem final continua a dar essa distância. Sem rota nas duas geometrias, de uma varredura aleatória.
        [Theory]
        [InlineData(50,315,465.487,-573.02,404.631,-1084.009,1580.071,-24.918+Credito50,180)]
        [InlineData(50,180,565.044,649.838,384.194,1150.449,599.866,-24.424+Credito50,45)]
        public void TeAMenosDeDoisDnDaBocaContinuaNaMensagemDeRecusa(int dn,double grausCaixa,double bx,double by,double bz,
            double dx,double dy,double dz,double grausDestino)
        {
            var erro=Assert.Throws<ArgumentException>(()=>CaixaNaOrigem(dn,grausCaixa,bx,by,bz,dx,dy,dz,grausDestino));
            // A mensagem dá a última tomada recusada; com a bacia ventilada pela caixa, no 2º caso é a de 93,77 mm, também abaixo de 2 DN.
            Assert.Matches(@"Peça 1: a tomada de ventilação fica a (50,01|93,77) mm da saída",erro.Message);
            Assert.Contains("No ramal DN 50, a NBR 8160 pede pelo menos 100 mm (2 DN)",erro.Message);
        }

        // Ao longo do ramal da caixa (peça 1), do tê de ventilação ao centro da junção, quando o tê é o último nó antes dela: sem curva
        // depois dele e com a caixa na porta lateral (o último trecho no DN da caixa, sem redução). Null nos outros casos.
        private static double? TeAteAJuncao(AlternativaSanitaria op,int dn)
        {
            double AoLongo(Ponto p) => PlanejadorSanitario.AoLongoDoRamal(op.Trechos,1,p,out _) ?? double.NaN;
            double te=AoLongo(op.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==1).InicioMm);
            var ultimo=op.Trechos.Last(t=>t.Tipo==TipoTrechoSanitario.Esgoto && t.PecaId==1);
            if(Math.Abs(ultimo.DnMm-dn)>.5 || TopologiaConexoesSanitarias.Analisar(op.Trechos).Nos.Any(n=>
                n.Tipo==TipoConexaoSanitaria.Joelho && AoLongo(n.PontoMm)>te+1e-6)) return null;
            return AoLongo(ultimo.FimMm)-te;
        }

        private static void AssertTuboAteAJuncao(AlternativaSanitaria op,int dn,double ateJuncao)
        {
            double tubo=ateJuncao-(dn==40 ? 23+150.1 : dn==50 ? 21.16+98.85 : 33.415+109.35);
            Assert.True(tubo>9.9,$"{op.Nome}: {tubo:0.##} mm de tubo em {ateJuncao:0.##} mm do tê ao centro da junção");
        }

        // Com a bacia do Urbitá 14207648.14122226.14076887.2 50 mm deslocada em -X e em -Y, a junção que chega ao coletor tem o
        // 1º trecho de 100 mm e o 2º de 237,5 mm, que não dá 2,25 DN do joelho ao tê e 2,75 DN dele à junção: o tê ficaria a 125 mm
        // do centro da junção, e o lado curto do tê (27 mm) e a porta lateral (99 mm) já somam 126. As outras, com o tê depois do
        // joelho ou a 2 DN no 1º trecho de 162,5 a 187,5 mm, não chegam ao coletor. A rota continua descartada pela tomada.
        [Fact]
        public void JuncaoAntecipadaSemLugarParaOTeDepoisDoJoelhoContinuaDescartada()
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(0,-1)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(-.840110767,-415.082635283,389.568246008),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(-703.421036511,-365.076252049,-13.595349953+Credito50),P(.999950004,0,.0099995),100);
            string msg=Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{d})).Message;
            Assert.Contains("Também foram descartadas rotas pela distância da tomada de ventilação. Peça 1: a tomada de ventilação fica a",msg);
        }

        // Com rota que já passa com o tê no 1º trecho (4 DN, tomada a 2 DN da boca), a junção com o 1º trecho curto e o tê depois do
        // joelho também sai, e a ordem das alternativas escolhe esta, com o ramal mais curto. Urbitá 14207785.14123914.14076930.2.
        [Fact]
        public void TeDaCaixaDepoisDoJoelhoCompeteComOTeNoPrimeiroTrecho()
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(0,-1)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(49.301971779,-364.123451988,371.531055865),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(-952.884673798,1653.656700652,-33.770962993+Credito50),P(0,-.999950004,.0099995),100);
            Ponto Espera(AlternativaSanitaria op) => op.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==caixa.Id).InicioMm;
            bool TeNoPrimeiroTrecho(AlternativaSanitaria op) =>
                Assert.Single(op.Trechos,t=>t.InicioMm.Equals(caixa.SaidaMm)).FimMm.Equals(Espera(op));
            var opcoes=PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{d});
            Assert.Contains(opcoes,op=>TeNoPrimeiroTrecho(op));
            Assert.All(opcoes.Where(op=>TeNoPrimeiroTrecho(op)),op=>
                Assert.InRange(PlanejadorSanitario.AoLongoDoRamal(op.Trechos,caixa.Id,Espera(op),out _).Value,100,100.1));
            // A 1ª opção passou a ser a bacia ventilada pela caixa (4 curvas em vez de 6): a escolha entre os tês é a das com tê.
            var melhor=GeradorImplantacoes.Gerar(new[]{caixa,bacia},new ContextoImplantacao{Destinos=new[]{d}}).First(o=>!PelaCaixa(o.Nome)).Rede;
            Assert.False(TeNoPrimeiroTrecho(melhor));
            AssertTuboAteAJuncao(melhor,50,Assert.NotNull(TeAteAJuncao(melhor,50)));
        }

        // Caixa de costas para o coletor: o caminho de curvas de 45° até a junção começava com 2 ou 3 DN e punha a tomada a
        // 50 ou 75 mm da boca. Com o 1º trecho de 4 DN ela vai a 100 mm e o esgoto cresce uns 30 mm, em vez de 2,9 m.
        // Essa rota, de 3,69 m, quebrava 1,19° no nó da junção, acima do que a luva monta, e a topologia deixava o nó sem arranjo.
        // Com a tolerância única, a rota que monta mede 5,22 m.
        [Fact]
        public void CaixaComCurvasDe45AteAJuncaoGanhaPrimeiroTrechoDe4Dn()
        {
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(400,0,400),100){DirecaoSaida=P(0,0,-1)};
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(300,-700,0),50){DirecaoSaida=P(-.707106781,.707106781)};
            var alvo=new DestinoSanitario(3,0,TipoTrechoSanitario.Esgoto,P(2600,0,-80),P(-.99995,0,.0099995),100);
            var op=Assert.Single(PlanejadorSanitario.Gerar(new[]{bacia,caixa},new[]{alvo}),o=>o.Nome=="Ramal comum pelo lado B");
            Assert.Empty(TopologiaConexoesSanitarias.Analisar(op.Trechos).Pendencias);
            var tomada=op.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==caixa.Id).InicioMm;
            Assert.InRange(PlanejadorSanitario.AoLongoDoRamal(op.Trechos,caixa.Id,tomada,out _).Value,100,100.1);
            Assert.InRange(op.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto).Sum(t=>Math.Sqrt(Math.Pow(t.FimMm.X-t.InicioMm.X,2)+
                Math.Pow(t.FimMm.Y-t.InicioMm.Y,2)+Math.Pow(t.FimMm.Z-t.InicioMm.Z,2))),5150,5300);
        }

        [Fact]
        public void RecusaColetorQuandoNemORamalRetoDeMaiorDiametroDispoeDeQueda()
        {
            var msg=Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(Banheiro(),new[]{Coletor(-3870)})).Message;
            Assert.Contains("14130791, boca 0",msg);
            Assert.Contains("linha reta a 1%",msg);
        }

        // Urbitá 50-C1, lado A (Revit, 08/12/2026): o coletor DN 100 chegava ao nó a 1% e saía a 2,825% até a boca a 1%.
        // A quebra de 1,045° passava na chegada (até 1,25°), mas a topologia só via o nó em linha até 1° e a luva DN 100
        // da boca não montou. Com uma só tolerância, nenhuma opção sai com pendência de montagem por essa quebra.
        [Fact]
        public void ChegadaAoConectorSoQuebraADeclividadeAteOQueALuvaMonta()
        {
            var d=new DestinoSanitario(14352478,0,TipoTrechoSanitario.Esgoto,P(-48138.236,82205.857,-4027.469),P(.99995,0,.0099995),100);
            var opcoes=PlanejadorSanitario.Gerar(Banheiro(),new[]{d});
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes,op=>
            {
                Assert.Empty(TopologiaConexoesSanitarias.Analisar(op.Trechos).Pendencias);
                Assert.InRange(QuebraNaBoca(op,d),0,TracadoRamal.LimiteDeAlinhamentoGraus);
            });
        }

        // Quebra, em graus, entre o último trecho e o eixo do destino.
        private static double QuebraNaBoca(AlternativaSanitaria op, DestinoSanitario d)
        {
            var ultimo=Assert.Single(op.Trechos,t=>t.Tipo==d.Rede && t.FimMm.Equals(d.PontoMm));
            double dx=ultimo.FimMm.X-ultimo.InicioMm.X, dy=ultimo.FimMm.Y-ultimo.InicioMm.Y, dz=ultimo.FimMm.Z-ultimo.InicioMm.Z;
            var n=d.DirecaoExterna;
            double cosseno=-(dx*n.X+dy*n.Y+dz*n.Z)/Math.Sqrt((dx*dx+dy*dy+dz*dz)*(n.X*n.X+n.Y*n.Y+n.Z*n.Z));
            return Math.Acos(Math.Min(1,cosseno))*180/Math.PI;
        }

        // Varredura 801, dn75-f40: o tronco da bacia chegava à junção 0,139° fora do eixo em planta, e a saída descia 0,808°
        // mais que ele. A chegada só media a declividade; o passante quebrava 0,82° e a topologia deixava o nó sem arranjo.
        [Fact]
        public void PassanteDaUltimaJuncaoSomaODesvioEmPlantaDoTronco()
        {
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),75){DirecaoSaida=P(-1,0)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(-565.9,199.843,441.125),100){DirecaoSaida=P(0,0,-1)};
            var alvo=new DestinoSanitario(3,0,TipoTrechoSanitario.Esgoto,P(-591.287,-792.396,-54.595),P(0,.99995,.0099995),100);
            var opcoes=PlanejadorSanitario.Gerar(new[]{caixa,bacia},new[]{alvo});
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes,op=>Assert.Empty(TopologiaConexoesSanitarias.Analisar(op.Trechos).Pendencias));
        }

        // Bacia sobre o coletor com a boca do destino a 2,8%: o tronco já desce na declividade da boca e segue em linha até ela.
        // Medir a chegada contra o mínimo de 1% recusava a rota com o destino 60 mm abaixo da caixa. Boca com caimento de tubo
        // fica no limite da luva.
        [Fact]
        public void BocaInclinadaRecebeOTroncoNaMesmaDeclividade()
        {
            double h=Math.Sqrt(.5), s=.028, m=Math.Sqrt(1+s*s);
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(h,-h)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(239.678,-90.468,328.302),100){DirecaoSaida=P(0,0,-1)};
            foreach(double z in new[]{-40d,-50,-60})
            {
                var alvo=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(1240.177,-90.611,z),P(-1/m,0,s/m),100);
                var opcoes=PlanejadorSanitario.Gerar(new[]{bacia,caixa},new[]{alvo});
                Assert.NotEmpty(opcoes);
                Assert.All(opcoes,op=>
                {
                    Assert.Empty(TopologiaConexoesSanitarias.Analisar(op.Trechos).Pendencias);
                    Assert.InRange(QuebraNaBoca(op,alvo),0,TracadoRamal.LimiteDeAlinhamentoGraus);
                });
            }
        }

        // Tanque e máquina num coletor DN 50 até um tubo DN 100 a 1%: o caimento de tubo da boca segue o mínimo do DN do destino.
        // Com o mínimo do coletor (2%), a boca a 1% passava por família, e a chegada a 2,5% quebrava 0,86° nela, acima do que a luva monta.
        [Fact]
        public void BocaDeTuboSegueOMinimoDoDnDoDestino()
        {
            var tanque=new PecaSanitaria(2,TipoPecaSanitaria.Tanque,P(0,8000,600),50){DirecaoSaida=P(0,-1)};
            var lavadora=new PecaSanitaria(3,TipoPecaSanitaria.MaquinaLavarRoupa,P(700,8000,700),50){DirecaoSaida=P(0,-1)};
            var pecas=new[]{tanque,lavadora};
            var t=PlanejadorSanitario.Gerar(pecas)[0].Trechos.Last(s=>s.Tipo==TipoTrechoSanitario.Servico && !s.PecaId.HasValue);
            double hx=t.FimMm.X-t.InicioMm.X, hy=t.FimMm.Y-t.InicioMm.Y, h=Math.Sqrt(hx*hx+hy*hy);
            var alvo=new DestinoSanitario(10,0,TipoTrechoSanitario.Servico,P(t.FimMm.X+1000*hx/h,t.FimMm.Y+1000*hy/h,t.FimMm.Z-28),
                P(-.99995*hx/h,-.99995*hy/h,.0099995),100);
            var opcoes=PlanejadorSanitario.Gerar(pecas,new[]{alvo});
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes,op=>Assert.InRange(QuebraNaBoca(op,alvo),0,TracadoRamal.LimiteDeAlinhamentoGraus));
        }

        // Caixa e tanque, cada um com o seu destino. Sozinho na rede de serviço, o braço do tanque vira num joelho antes da
        // chegada: não há passante. O joelho fica com o encaixe da base (1,25° contra o mínimo), não com o limite da luva.
        private static (PecaSanitaria[] Pecas,DestinoSanitario Esgoto) TanqueSozinhoNaRedeDeServico() => (new[]{
            new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(1,0)},
            new PecaSanitaria(2,TipoPecaSanitaria.Tanque,P(6000,3000,600),50){DirecaoSaida=P(0,-1)}},
            new DestinoSanitario(3,0,TipoTrechoSanitario.Esgoto,P(2000,0,-120),P(-.99995,0,.0099995),100));

        // Tubo DN 100 a 4%, 2 m à frente e 70 mm abaixo do tanque: a chegada desce a 3,47%, 0,84° além do mínimo de 2%.
        [Fact]
        public void ChegadaQueParteDeJoelhoNaoSegueOLimiteDaLuva()
        {
            var (pecas,esgoto)=TanqueSozinhoNaRedeDeServico();
            double s=.04, m=Math.Sqrt(1+s*s);
            var servico=new DestinoSanitario(4,0,TipoTrechoSanitario.Servico,P(6000,1000,530),P(0,1/m,s/m),100);
            var opcoes=PlanejadorSanitario.Gerar(pecas,new[]{esgoto,servico});
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes,op=>
            {
                Assert.Empty(TopologiaConexoesSanitarias.Analisar(op.Trechos).Pendencias);
                Assert.InRange(QuebraNaBoca(op,servico),0,TracadoRamal.LimiteDeAlinhamentoGraus);
            });
        }

        // Boca diagonal: a chegada encontra o trecho de 45° num joelho, e não numa luva. A 3,81%, ela fica 1,04° além do mínimo.
        [Fact]
        public void BocaDiagonalRecebeAChegadaNumJoelhoComOEncaixeDaBase()
        {
            var (pecas,esgoto)=TanqueSozinhoNaRedeDeServico();
            double r=Math.Sqrt(.5);
            var servico=new DestinoSanitario(4,0,TipoTrechoSanitario.Servico,P(6400,2000,600-1000*.05-450*r),P(0,r,r),100);
            var opcoes=PlanejadorSanitario.Gerar(pecas,new[]{esgoto,servico});
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes,op=>Assert.Empty(TopologiaConexoesSanitarias.Analisar(op.Trechos).Pendencias));
        }

        // Bacia sobre o coletor: a redução excêntrica da caixa só quebra até o limite com que a topologia vê o nó em linha.
        // Com o destino 18 mm abaixo da caixa, a redução quebrava 0,83°, acima do limite único: a topologia a leria como joelho.
        [Fact]
        public void BaciaSobreColetorSoDeixaNosEmLinhaQueATopologiaReconhece()
        {
            double h=Math.Sqrt(.5);
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(h,-h)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(239.678,-90.468,328.302),100){DirecaoSaida=P(0,0,-1)};
            int comRota=0;
            for(double z=-18;z>=-64;z-=2)
            {
                var alvo=new DestinoSanitario(3,1,TipoTrechoSanitario.Esgoto,P(1240.177,-90.611,z),P(-.99995,-.00008077,.0099995),100);
                AlternativaSanitaria[] opcoes;
                try { opcoes=PlanejadorSanitario.Gerar(new[]{bacia,caixa},new[]{alvo}).ToArray(); }
                catch(ArgumentException) { continue; }
                comRota++;
                foreach(var op in opcoes)
                {
                    var topo=TopologiaConexoesSanitarias.Analisar(op.Trechos);
                    Assert.Empty(topo.Pendencias);
                    Assert.DoesNotContain(topo.Nos,n=>n.Tipo==TipoConexaoSanitaria.Joelho && n.AnguloGraus<3);
                }
            }
            Assert.True(comRota>=10,$"só {comRota} cotas com rota");
        }

        // Na cota de antes, só a bacia ventilada pela caixa chega: junção junto da caixa, com bolsas a menos.
        [Fact]
        public void ChegadaExecutivaAltaSoChegaComABaciaVentiladaPelaCaixa()
        {
            var pecas=Banheiro();
            var ops=PlanejadorSanitario.Gerar(pecas,new[]{Coletor(-3902+Credito50)});
            Assert.NotEmpty(ops);
            Assert.All(ops,o=>
            {
                Assert.True(PelaCaixa(o.Nome),o.Nome);
                Assert.True(new RetratoAlternativaSanitaria(o,pecas).DeficitBolsasMm>0,o.Nome);
            });
        }

        // 2 mm acima da cota de antes: nela, a bacia ventilada pela caixa chega, com a junção junto da caixa e 85 mm de bolsas a menos.
        [Fact]
        public void ChegadaExecutivaAltaRecusaAsAlternativasEInformaDeficitEmCentimetros()
        {
            string msg=Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(Banheiro(),new[]{Coletor(-3900+Credito50)})).Message;
            Assert.Contains("14130791, boca 0",msg);
            Assert.Contains("faltam 2,0 cm de queda neste traçado",msg);
            var msgNaVista=Assert.Throws<ArgumentException>(()=>GeradorImplantacoes.Gerar(Banheiro(),
                new ContextoImplantacao{Destinos=new[]{Coletor(-3900+Credito50)},Motivo="Ainda faltam os contornos."})).Message;
            Assert.StartsWith("Implantação atual — Nenhuma das rotas avaliadas",msgNaVista);
        }

        [Fact]
        public void SemDestinoMantemAlternativasEDeclaraExtremidadesPropostas()
        {
            var a=PlanejadorSanitario.Gerar(Banheiro());
            var b=PlanejadorSanitario.Gerar(Banheiro(),Array.Empty<DestinoSanitario>());
            Assert.Equal(a.Select(x=>x.Nome),b.Select(x=>x.Nome));
            Assert.Equal(a.SelectMany(o=>o.Trechos.Select(t=>t.FimMm)),b.SelectMany(o=>o.Trechos.Select(t=>t.FimMm)));
            Assert.All(a,x=>Assert.Empty(x.DestinosAtendidos));
            Assert.Contains(a[0].Pendencias,x=>x.Contains("extremidades desenhadas são propostas"));
        }

        [Fact]
        public void ColetorNaoPodeReduzirDiametroAJusante()
        {
            var msg=Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(Banheiro(),new[]{Coletor(-4500,75)})).Message;
            Assert.Contains("DN 100 não pode descarregar em DN 75",msg);
        }

        [Fact]
        public void BanheiroNaoUsaDestinoDeOutraRedeNemDuasBocasParaOMesmoRamal()
        {
            var d=Coletor(-4500);
            var errado=new DestinoSanitario(4,0,TipoTrechoSanitario.Gordura,d.PontoMm,d.DirecaoExterna,d.DnMm);
            Assert.Contains("Gordura",Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(Banheiro(),new[]{errado})).Message);
            Assert.Contains("uma única boca",Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(Banheiro(),new[]{d,d})).Message);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BocaVoltadaParaCimaRecebeQuedaVerticalOuEntradaDe45ConformeOEixo(bool vertical)
        {
            var pecas=Banheiro();
            var t=PlanejadorSanitario.Gerar(pecas)[0].Trechos.Last(s=>s.Tipo==TipoTrechoSanitario.Esgoto && !s.PecaId.HasValue);
            double h=Math.Sqrt(Math.Pow(t.FimMm.X-t.InicioMm.X,2)+Math.Pow(t.FimMm.Y-t.InicioMm.Y,2));
            double ux=(t.FimMm.X-t.InicioMm.X)/h, uy=(t.FimMm.Y-t.InicioMm.Y)/h;
            double cos=Math.Sqrt(0.5);
            var eixo=vertical ? P(0,0,1) : P(-ux*cos,-uy*cos,cos);
            var fim=P(t.FimMm.X-300*eixo.X,t.FimMm.Y-300*eixo.Y,t.FimMm.Z-300*eixo.Z);
            var d=new DestinoSanitario(3,0,t.Tipo,fim,eixo,t.DnMm);
            foreach(var op in PlanejadorSanitario.Gerar(pecas,new[]{d}))
            {
                var chegada=Assert.Single(op.Trechos,s=>s.FimMm.Equals(fim));
                double dx=chegada.InicioMm.X-fim.X,dy=chegada.InicioMm.Y-fim.Y,dz=chegada.InicioMm.Z-fim.Z;
                double l=Math.Sqrt(dx*dx+dy*dy+dz*dz);
                Assert.InRange((dx*eixo.X+dy*eixo.Y+dz*eixo.Z)/l,0.9999999,1.0000001);
            }
        }

        [Fact]
        public void CozinhaEServicoChegamAConectoresDistintosComRedesEDiametrosConferidos()
        {
            var pecas=new[]{
                new PecaSanitaria(1,TipoPecaSanitaria.PiaCozinha,P(0,0,600),50){DirecaoSaida=P(0,-1)},
                new PecaSanitaria(2,TipoPecaSanitaria.Tanque,P(0,8000,600),50){DirecaoSaida=P(0,-1)}
            };
            var livre=PlanejadorSanitario.Gerar(pecas)[0];
            var alvos=new[]{TipoTrechoSanitario.Gordura,TipoTrechoSanitario.Servico}.Select((rede,i)=>
            {
                var t=livre.Trechos.Last(s=>s.Tipo==rede && !s.PecaId.HasValue);
                var a=t.InicioMm;var b=t.FimMm;
                double len=Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Y-b.Y,2)+Math.Pow(a.Z-b.Z,2));
                return new DestinoSanitario(10+i,i,rede,b,P((a.X-b.X)/len,(a.Y-b.Y)/len,(a.Z-b.Z)/len),i==0?75:t.DnMm);
            }).ToArray();
            var opcoes=GeradorImplantacoes.Gerar(pecas,new ContextoImplantacao{Destinos=alvos});
            foreach(var op in opcoes)
            {
                Assert.Equal(2,op.Rede.DestinosAtendidos.Count);
                foreach(var d in alvos)
                {
                    var t=Assert.Single(op.Rede.Trechos,s=>s.FimMm.Equals(d.PontoMm));
                    Assert.Equal(d.Rede,t.Tipo);
                    Assert.Equal(d.DnMm,t.DnMm);
                    Assert.True(op.ComprimentoDaRedeMm(d.Rede)>0);
                }
                Assert.Equal(0,op.ComprimentoEsgotoMm);
                Assert.Contains(TopologiaConexoesSanitarias.Analisar(op.Rede.Trechos).Nos,n=>n.Tipo==TipoConexaoSanitaria.Transicao);
            }
            var parcial=PlanejadorSanitario.Gerar(pecas,alvos.Take(1).ToArray());
            Assert.Contains(parcial[0].Pendencias,p=>p.Contains("Servico ainda é proposto"));
        }

        [Fact]
        public void CozinhaAoLadoDaLavanderiaContornaAEsperaSemTrocarOsDestinos()
        {
            var pia=new PecaSanitaria(1217518,TipoPecaSanitaria.PiaCozinha,P(16013.443,-66719.039,3498.982),50){DirecaoSaida=P(0,1)};
            var lavadora=new PecaSanitaria(1225606,TipoPecaSanitaria.MaquinaLavarRoupa,P(20819.887,-66094.734,3789),50){DirecaoSaida=P(0,1)};
            var gordura=new DestinoSanitario(993070,3,TipoTrechoSanitario.Gordura,P(17597.6,-65251.5,2981.3),P(-.7069654,-.7069654,.019996),50);
            var servico=new DestinoSanitario(993018,3,TipoTrechoSanitario.Servico,P(17240.8,-65205.9,3025.2),P(-.99980006,0,.019996),50);
            var pecas=new[]{pia,lavadora};
            var opcoes=PlanejadorSanitario.Gerar(pecas,new[]{gordura,servico});
            Assert.NotEmpty(opcoes);
            foreach(var op in opcoes)
                foreach(var d in new[]{gordura,servico})
                    Assert.Equal(d.Rede,Assert.Single(op.Trechos,t=>t.FimMm.Equals(d.PontoMm)).Tipo);
            var alta=new DestinoSanitario(servico.ElementoId,3,servico.Rede,
                P(servico.PontoMm.X,servico.PontoMm.Y,4000),servico.DirecaoExterna,50);
            string impedimento=Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(pecas,new[]{gordura,alta})).Message;
            Assert.Contains("Destino 993018",impedimento);
            Assert.DoesNotContain("Destino 993070",impedimento);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        [InlineData(10)]
        public void TrechoCurtoNaBolsaDaJuncaoMantemSaidaDaCaixaReta(double folga)
        {
            // Geometria executiva: boca da caixa a 45° do tronco e só 52,5 mm de eixo até a boca DN100.
            double h=Math.Sqrt(0.5), l=774.9, s=52.5;
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0),50){DirecaoSaida=P(-h,-h)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,P(207.16,357.35,405),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,0,TipoTrechoSanitario.Esgoto,P(-h*l-s,-h*l,-l*0.02-s*0.01-folga),P(0.99995,0,0.0099995),100);
            var opcoes=GeradorImplantacoes.Gerar(new[]{bacia,caixa},new ContextoImplantacao{Destinos=new[]{d}});
            Assert.Equal(0,opcoes[0].JoelhosSaidaCaixas);
            Assert.Contains(opcoes[0].Rede.Trechos,t=>t.FimMm.Equals(d.PontoMm));
        }

        [Theory]
        [InlineData(0,0)]
        [InlineData(19.3,70000)]
        [InlineData(90,-38000)]
        public void RamalExecutivoComEixosParalelosChegaNaCotaDoDestinoComUmJoelhoNaCaixa(double graus,double deslocamento)
        {
            double h=Math.Sqrt(0.5);
            double a=graus*Math.PI/180;
            Ponto Vetor(double x,double y,double z=0) => P(x*Math.Cos(a)-y*Math.Sin(a),x*Math.Sin(a)+y*Math.Cos(a),z);
            Ponto Posicao(double x,double y,double z=0) { var v=Vetor(x,y,z); return P(v.X+deslocamento,v.Y-deslocamento,z); }
            var caixa=new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,Posicao(0,0),50){DirecaoSaida=Vetor(h,-h)};
            var bacia=new PecaSanitaria(2,TipoPecaSanitaria.Bacia,Posicao(-377.350,155.735,371.616),100){DirecaoSaida=P(0,0,-1)};
            var d=new DestinoSanitario(3,0,TipoTrechoSanitario.Esgoto,Posicao(294.068,-518.188,-12.41379),
                Vetor(-0.7070907111,0.7070521454,0.0099995000),100);
            var opcoes=GeradorImplantacoes.Gerar(new[]{bacia,caixa},new ContextoImplantacao{Destinos=new[]{d}});
            Assert.Equal(1,opcoes[0].JoelhosSaidaCaixas);
            Assert.Contains(opcoes[0].Rede.Trechos,t=>t.FimMm.Equals(d.PontoMm));
        }
    }
}
