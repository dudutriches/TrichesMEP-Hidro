using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;
using Xunit.Abstractions;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class RotaCompactaSanitariaTests
    {
        private readonly ITestOutputHelper _saida;
        public RotaCompactaSanitariaTests(ITestOutputHelper saida) { _saida=saida; }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void DuasDescargasDePisoNaoCompartilhamUmaEntradaDaCaixa(int entradasLivres)
        {
            var caixa=new PecaSanitaria(2,TipoPecaSanitaria.CaixaSifonada,new Ponto(1200,1000,-800),50);
            if(entradasLivres==1) caixa.Entradas=new[]{new EntradaCaixaSanitaria(new Ponto(1200,1100,-730),40)};
            var ralo1=new PecaSanitaria(3,TipoPecaSanitaria.RaloSeco,new Ponto(1200,1900,-680),40);
            var ralo2=new PecaSanitaria(4,TipoPecaSanitaria.RaloSeco,new Ponto(1900,1100,-680),40);
            var erro=Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(new[]{caixa,ralo1,ralo2}));
            Assert.Contains("entrada",erro.Message,StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData(1,18271.425,18569.000)]
        [InlineData(-1,18569.000,18271.425)]
        public void CozinhaELavanderiaSemCaixaReduzemCurvasEMetrosSemMisturarEfluentes(int lado,double antesA,double antesB)
        {
            PecaSanitaria ComSaida(int id,TipoPecaSanitaria tipo,double x,double y) =>
                new PecaSanitaria(id,tipo,new Ponto(x,y,600),50) {DirecaoSaida=new Ponto(0,-1,0)};
            var pecas=new[]{ComSaida(1,TipoPecaSanitaria.PiaCozinha,0,0),ComSaida(2,TipoPecaSanitaria.MaquinaLavarLouca,1300*lado,350),
                ComSaida(3,TipoPecaSanitaria.Tanque,0,8000),ComSaida(4,TipoPecaSanitaria.MaquinaLavarRoupa,1200*lado,8500)};
            var alternativas=PlanejadorSanitario.Gerar(pecas);
            Assert.Equal(2,alternativas.Count);
            foreach(var alternativa in alternativas)
            {
                var topologia=TopologiaConexoesSanitarias.Analisar(alternativa.Trechos);
                Assert.Empty(topologia.Pendencias);
                var rede=alternativa.Trechos.Where(t=>t.Tipo!=TipoTrechoSanitario.Ventilacao).ToArray();
                foreach(var p in pecas)
                {
                    var sistema=p.Id<=2 ? TipoTrechoSanitario.Gordura : TipoTrechoSanitario.Servico;
                    var ramal=rede.Where(t=>t.PecaId==p.Id).ToArray();
                    Assert.Equal(p.SaidaMm,ramal.First().InicioMm);
                    Assert.All(ramal,t=>Assert.Equal(sistema,t.Tipo));
                    var tomada=alternativa.Trechos.First(t=>t.PecaId==p.Id && t.Tipo==TipoTrechoSanitario.Ventilacao);
                    Assert.Contains(ramal,t=>t.FimMm.Equals(tomada.InicioMm));
                }
                var juncoes=topologia.Nos.Where(n=>n.Tipo==TipoConexaoSanitaria.Juncao && !n.Ventilacao).ToArray();
                Assert.Equal(2,juncoes.Length);
                Assert.All(juncoes,n=>Assert.Single(n.Portas.Select(p=>topologia.Segmentos[p.IndiceSegmento].Trecho.Tipo).Distinct()));
                Assert.NotEqual(rede.Last(t=>t.Tipo==TipoTrechoSanitario.Gordura).FimMm,rede.Last(t=>t.Tipo==TipoTrechoSanitario.Servico).FimMm);
                int joelhos=topologia.Nos.Count(n=>n.Tipo==TipoConexaoSanitaria.Joelho);
                double comprimento=alternativa.Trechos.Sum(Comprimento);
                _saida.WriteLine($"{alternativa.Nome}: {joelhos} joelhos; {comprimento:F2} mm no total, com ventilação.");
                Assert.True(joelhos<22);
                Assert.True(comprimento<(alternativa.Nome.EndsWith(" A",StringComparison.Ordinal) ? antesA : antesB)-1);
            }
        }

        // Soma A+B dos eixos projetados pelo Core do pacote 6006, em mm. As três
        // primeiras posições foram medidas entre os conectores da Carrara e da caixa do Urbitá.
        public static IEnumerable<object[]> Casos()
        {
            var giros = new (double graus,double ramalAtual,double totalAtual,double ramalEsquerdo,double totalEsquerdo)[]
                {(0,4322.45,15747.60,3801.80,12881.15),(27,4479.13,15190.65,3387.02,12062.44),
                 (113,4555.13,15414.72,3421.34,12153.81)};
            foreach(var g in giros)
            {
                yield return new object[] {"Carrara atual",914.4,-1124.04982967341,-310.065281765081,g.graus,false,g.ramalAtual,g.totalAtual};
                yield return new object[] {"Carrara direita",-383.523,-115.069183968575,-310.065281765081,g.graus,false,3801.79,12881.15};
                yield return new object[] {"Carrara esquerda",383.524,-115.069183968575,-310.065281765081,g.graus,false,g.ramalEsquerdo,g.totalEsquerdo};
            }
            yield return new object[] {"Banheiro",1200d,1000d,-800d,0d,false,4502.12,16982.97};
            yield return new object[] {"Banheiro com ralo seco",1200d,1000d,-800d,0d,true,4502.12,18586.09};
        }

        [Theory]
        [MemberData(nameof(Casos))]
        public void EncurtaSaidaSemPerderConectoresVentilacaoOuCaimento(string caso,double x,double y,double z,
            double giro,bool comRalo,double ramalAnteriorMm,double totalAnteriorMm)
        {
            var rad=giro*Math.PI/180;
            Ponto P(double u,double v,double h) => new Ponto(u*Math.Cos(rad)-v*Math.Sin(rad),u*Math.Sin(rad)+v*Math.Cos(rad),h);
            var bacia=new PecaSanitaria(1,TipoPecaSanitaria.Bacia,P(0,0,0),100) {DirecaoSaida=P(0,0,-1)};
            var caixa=new PecaSanitaria(2,TipoPecaSanitaria.CaixaSifonada,P(x,y,z),50) {DirecaoSaida=P(0,-1,0)};
            var pecas=new List<PecaSanitaria> {bacia,caixa};
            if(comRalo)
            {
                caixa.Entradas=new[]{new EntradaCaixaSanitaria(P(1200,1100,-730),40)};
                pecas.Add(new PecaSanitaria(3,TipoPecaSanitaria.RaloSeco,P(1200,1900,-680),40) {DirecaoSaida=P(0,-1,0)});
            }
            var alternativas=PlanejadorSanitario.Gerar(pecas);
            Assert.Equal(2,alternativas.Count);
            var curvas=new List<int>();
            double somaRamal=0,somaRede=0;
            foreach(var alternativa in alternativas)
            {
                var rede=TopologiaConexoesSanitarias.Analisar(alternativa.Trechos);
                Assert.Empty(rede.Pendencias);
                var esgoto=alternativa.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto).ToArray();
                var ramal=esgoto.Where(t=>t.PecaId==caixa.Id).ToArray();
                var primeira=ramal.First();
                Assert.Equal(caixa.SaidaMm,primeira.InicioMm);
                var dx=primeira.FimMm.X-primeira.InicioMm.X;
                var dy=primeira.FimMm.Y-primeira.InicioMm.Y;
                var eixo=caixa.DirecaoSaida.Value;
                Assert.InRange((dx*eixo.X+dy*eixo.Y)/Math.Sqrt(dx*dx+dy*dy),0.999999,1.000001);
                for(int i=1;i<ramal.Length;i++) Assert.Equal(ramal[i-1].FimMm,ramal[i].InicioMm);
                Assert.All(ramal,t=>Assert.Equal(50d,t.DnMm));
                Assert.All(esgoto,t=>{
                    Assert.True(t.FimMm.Z<t.InicioMm.Z);
                    if(t.DeclividadePercentual.HasValue) Assert.True(t.DeclividadePercentual.Value+1e-7>=DeclividadeRamal.MinimoUsual(t.DnMm));
                });
                var juncao=Assert.Single(rede.Nos,n=>!n.Ventilacao && n.Tipo==TipoConexaoSanitaria.Juncao);
                Assert.Equal(ramal.Last().FimMm,juncao.PontoMm);
                Assert.Equal(new[]{50d,100d,100d},juncao.Portas.Select(p=>p.DnMm).OrderBy(v=>v));
                Assert.InRange(juncao.AnguloGraus,44.8,45.2);
                Assert.Equal(2,rede.Nos.Count(n=>n.Ventilacao));
                foreach(var id in new[]{bacia.Id,caixa.Id})
                {
                    var vent=alternativa.Trechos.Where(t=>t.PecaId==id && t.Tipo==TipoTrechoSanitario.Ventilacao).ToArray();
                    Assert.NotEmpty(vent);
                    Assert.All(vent,t=>Assert.True(t.FimMm.Z>t.InicioMm.Z));
                    Assert.Contains(esgoto,t=>t.PecaId==id && t.FimMm.Equals(vent[0].InicioMm));
                }
                if(comRalo) Assert.Equal(caixa.Entradas[0].PontoMm,esgoto.Last(t=>t.PecaId==3).FimMm);
                int cotovelos=rede.Nos.Count(n=>n.Tipo==TipoConexaoSanitaria.Joelho && n.Portas.All(p=>{
                    var trecho=rede.Segmentos[p.IndiceSegmento].Trecho;
                    return trecho.PecaId==caixa.Id && trecho.Tipo==TipoTrechoSanitario.Esgoto;
                }));
                double comprimento=ramal.Sum(Comprimento),total=alternativa.Trechos.Sum(Comprimento);
                _saida.WriteLine($"{caso} {giro}° / {alternativa.Nome}: {cotovelos} joelhos na caixa, {comprimento:F2} mm de ramal, {total:F2} mm de rede.");
                curvas.Add(cotovelos);
                somaRamal+=comprimento; somaRede+=total;
            }
            Assert.InRange(curvas.Sum(),0,1);
            // O mesmo par de posições e bocas deve ganhar comprimento de forma mensurável.
            Assert.True(somaRamal<ramalAnteriorMm-1,$"Caixa: {somaRamal} mm contra {ramalAnteriorMm} mm no 6006.");
            Assert.True(somaRede<totalAnteriorMm-1,$"Rede: {somaRede} mm contra {totalAnteriorMm} mm no 6006.");
        }

        private static double Comprimento(TrechoSanitario t) =>
            Math.Sqrt(Math.Pow(t.FimMm.X-t.InicioMm.X,2)+Math.Pow(t.FimMm.Y-t.InicioMm.Y,2)+Math.Pow(t.FimMm.Z-t.InicioMm.Z,2));
    }
}
