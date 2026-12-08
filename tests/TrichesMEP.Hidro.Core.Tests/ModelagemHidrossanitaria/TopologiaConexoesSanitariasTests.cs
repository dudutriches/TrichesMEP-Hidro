using System;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public sealed class TopologiaConexoesSanitariasTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);
        private static TrechoSanitario T(Ponto a, Ponto b, double dn = 50, int? id = 1,
            TipoTrechoSanitario rede = TipoTrechoSanitario.Esgoto) =>
                (TrechoSanitario)typeof(TrechoSanitario).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)
                    .Single().Invoke(new object[] { a, b, dn, 3.0, rede, id });

        [Theory]
        [InlineData(0, 50, null)]
        [InlineData(0, 75, "Transicao")]
        [InlineData(45, 50, "Joelho")]
        [InlineData(45, 75, "Joelho")]
        [InlineData(90, 50, "Joelho")]
        public void ContinuidadeDirecaoEDiametroDeterminamConexao(double graus, double dn, string tipo)
        {
            double r = graus * Math.PI / 180;
            var rede = TopologiaConexoesSanitarias.Analisar(new[]
            {
                T(P(0,0),P(80*Math.Cos(r),80*Math.Sin(r)),dn), T(P(-100,0),P(0,0))
            });
            Assert.Equal(2, rede.Segmentos.Count);
            Assert.Empty(rede.Pendencias);
            if (tipo == null)
            {
                Assert.Empty(rede.Nos);
                var emenda = Assert.Single(rede.EmendasRetas);
                Assert.Equal(1, emenda.Montante.IndiceSegmento);
                Assert.False(emenda.Montante.NoInicio);
                Assert.Equal(0, emenda.Jusante.IndiceSegmento);
                Assert.True(emenda.Jusante.NoInicio);
                return;
            }
            Assert.Empty(rede.EmendasRetas);
            var no = Assert.Single(rede.Nos);
            Assert.Equal(tipo, no.Tipo.ToString());
            Assert.Equal(graus, no.AnguloGraus, 7);
            Assert.False(no.Portas[0].NoInicio);
            Assert.True(no.Portas[1].NoInicio);
            Assert.Equal(50, no.Portas[0].DnMm);
            Assert.Equal(dn, no.Portas[1].DnMm);
        }

        // O nó em linha usa a mesma tolerância da chegada ao conector: a quebra que a luva monta no Revit.
        [Theory]
        [InlineData(-0.01, true)]
        [InlineData(0.01, false)]
        public void QuebraDeDeclividadeNaEmendaRetaSegueOLimiteDaLuva(double margem, bool reta)
        {
            double r = (TracadoRamal.LimiteDeAlinhamentoGraus + margem) * Math.PI / 180;
            var rede = TopologiaConexoesSanitarias.Analisar(new[]
            {
                T(P(0,0),P(1000*Math.Cos(r),0,-1000*Math.Sin(r)),100), T(P(-1000,0),P(0,0),100)
            });
            Assert.Empty(rede.Pendencias);
            Assert.Equal(reta ? 1 : 0, rede.EmendasRetas.Count);
            Assert.Equal(reta ? 0 : 1, rede.Nos.Count);
        }

        [Theory]
        [InlineData(-0.01, true)]
        [InlineData(0.01, false)]
        public void QuebraDeDeclividadeNoPassanteDaJuncaoSegueOLimiteDaLuva(double margem, bool juncao)
        {
            double r = (TracadoRamal.LimiteDeAlinhamentoGraus + margem) * Math.PI / 180;
            var rede = TopologiaConexoesSanitarias.Analisar(new[]
            {
                T(P(-100,-100),P(0,0),50,8), T(P(-200,0),P(0,0),100,null),
                T(P(0,0),P(200*Math.Cos(r),0,-200*Math.Sin(r)),100,null)
            });
            if (juncao)
            {
                Assert.Empty(rede.Pendencias);
                Assert.Equal(TipoConexaoSanitaria.Juncao, Assert.Single(rede.Nos).Tipo);
            }
            else Assert.Contains("sem arranjo inequívoco", Assert.Single(rede.Pendencias));
        }

        [Theory]
        [InlineData(-100, 45, TipoConexaoSanitaria.Juncao)]
        [InlineData(0, 90, TipoConexaoSanitaria.Te)]
        public void EntradaDePecaNoInteriorDoColetorMantemDirecaoCargaERastreabilidade(
            double x, double graus, TipoConexaoSanitaria tipo)
        {
            var rede = TopologiaConexoesSanitarias.Analisar(new[] { T(P(x,-100),P(0,0),50,8), T(P(-200,0),P(200,0),100,null) });
            var no = Assert.Single(rede.Nos);
            Assert.Empty(rede.Pendencias);
            Assert.Equal(tipo, no.Tipo);
            Assert.False(no.Ventilacao);
            Assert.Equal(graus, no.AnguloGraus, 7);
            Assert.Equal(new[]{0,1,1},rede.Segmentos.Select(s => s.IndiceOrigem));
            Assert.Equal(new[]{1,2,0},no.Portas.Select(q => q.IndiceSegmento));
            Assert.All(rede.Segmentos.Skip(1),s => { Assert.Equal(100,s.Trecho.DnMm); Assert.Equal(3,s.Trecho.Uhc); });
        }

        [Theory]
        [InlineData(TipoTrechoSanitario.Esgoto, 1, 1, 1)]
        [InlineData(TipoTrechoSanitario.Gordura, 1, 1, 1)]
        [InlineData(TipoTrechoSanitario.Servico, 1, 1, 1)]
        [InlineData(TipoTrechoSanitario.Esgoto, null, null, 1)]
        [InlineData(TipoTrechoSanitario.Gordura, null, null, 0)]
        [InlineData(TipoTrechoSanitario.Esgoto, 2, 1, 0)]
        public void TomadaSoSaiDoRamalCompativel(TipoTrechoSanitario tipo, int? coletor, int? origemVent, int quantidade)
        {
            var rede = TopologiaConexoesSanitarias.Analisar(new[] { T(P(-250,0),P(250,0),100,coletor,tipo),
                T(P(0,0),P(0,100,100),50,origemVent,TipoTrechoSanitario.Ventilacao) });
            Assert.Equal(2 + quantidade, rede.Segmentos.Count);
            Assert.Equal(quantidade, rede.Nos.Count);
            if (quantidade == 0) return;
            var tomada = rede.Nos.Single();
            Assert.True(tomada.Ventilacao);
            Assert.Equal(TipoConexaoSanitaria.Te,tomada.Tipo);
            Assert.True(tomada.Portas[2].NoInicio);
            Assert.Equal(1 / Math.Sqrt(2),tomada.Portas[2].Direcao.Z,8);
        }

        [Fact]
        public void TravessiasDeEixosEDeRedesIndependentesNaoGeramPecas()
        {
            var origens = new[] {
                T(P(-100,0),P(100,0),100,null), T(P(0,-100),P(0,100),50,1),
                T(P(20,-100),P(20,0,0.01),50,2), T(P(50,100),P(50,0),50,3,TipoTrechoSanitario.Gordura),
                T(P(100,0),P(100,100),50,null,TipoTrechoSanitario.Servico)
            };
            var rede = TopologiaConexoesSanitarias.Analisar(origens);
            Assert.Empty(rede.Nos);
            Assert.Equal(origens.Length,rede.Segmentos.Count);
        }

        [Fact]
        public void CotoveloDeVentilacaoAoCruzarDescargaDaMesmaPecaNaoViraTomada()
        {
            var rede = TopologiaConexoesSanitarias.Analisar(new[] { T(P(-100,0),P(100,0)),
                T(P(0,-100,-100),P(0,0),50,1,TipoTrechoSanitario.Ventilacao),
                T(P(0,0),P(0,0,100),50,1,TipoTrechoSanitario.Ventilacao) });
            Assert.Equal(3,rede.Segmentos.Count);
            Assert.False(Assert.Single(rede.Nos).Ventilacao);
            Assert.Equal(TipoConexaoSanitaria.Joelho,rede.Nos[0].Tipo);
        }

        [Fact]
        public void DerivacaoContraFluxoOuDeQuatroPortasGeraPendencia()
        {
            var cabecalho = T(P(-200,0),P(200,0),100,null);
            var retorno = TopologiaConexoesSanitarias.Analisar(new[] { cabecalho,T(P(100,100),P(0,0)) });
            Assert.Empty(retorno.Nos); Assert.NotEmpty(retorno.Pendencias);
            var cruzeta = TopologiaConexoesSanitarias.Analisar(new[] { cabecalho,
                T(P(-100,100),P(0,0),50,1),T(P(-100,-100),P(0,0),50,2) });
            Assert.Empty(cruzeta.Nos); Assert.NotEmpty(cruzeta.Pendencias);
        }

        [Fact]
        public void RedeDoPlanejadorFornecePortasNaPosicaoENaOrientacaoDosSubtrechos()
        {
            var alternativas = PlanejadorSanitario.Gerar(new[] {
                new PecaSanitaria(1, TipoPecaSanitaria.Bacia, P(0,0),100),
                new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, P(2100,0),50) });
            foreach (var alternativa in alternativas)
            {
                var rede = TopologiaConexoesSanitarias.Analisar(alternativa.Trechos);
                Assert.Empty(rede.Pendencias);
                Assert.Equal(2,rede.Nos.Count(n => n.Ventilacao));
                Assert.Contains(rede.Nos,n => n.Tipo == TipoConexaoSanitaria.Juncao && !n.Ventilacao);
                var ocupadas = rede.Nos.SelectMany(n => n.Portas.Select(p => (p.IndiceSegmento,p.NoInicio))).ToList();
                Assert.Equal(ocupadas.Count,ocupadas.Distinct().Count());
                foreach (var no in rede.Nos)
                foreach (var porta in no.Portas)
                {
                    var s = rede.Segmentos[porta.IndiceSegmento].Trecho;
                    Assert.Equal(no.PontoMm,porta.NoInicio ? s.InicioMm : s.FimMm);
                    Assert.Equal(s.DnMm,porta.DnMm);
                }
            }
        }

        [Theory]
        [InlineData(2, 1)]
        [InlineData(4, 2)]
        [InlineData(8, 2)]
        [InlineData(9, 3)]
        public void BateriaIncluiConexoesReaisParaTomadasDeCircuitoESuplementares(int bacias, int tomadasComuns)
        {
            var loucas = Enumerable.Range(1,bacias).Select(id =>
                new PecaSanitaria(id,TipoPecaSanitaria.Bacia,P(id*900,0),100)).ToArray();
            foreach (var alternativa in PlanejadorSanitario.Gerar(loucas))
            {
                var rede = TopologiaConexoesSanitarias.Analisar(alternativa.Trechos);
                Assert.Empty(rede.Pendencias);
                Assert.Equal(bacias-1,rede.Nos.Count(n => !n.Ventilacao && n.Tipo == TipoConexaoSanitaria.Juncao));
                var tomadas = rede.Nos.Where(n => n.Ventilacao).ToList();
                Assert.Equal(bacias + tomadasComuns,tomadas.Count);
                Assert.Equal(tomadasComuns,tomadas.Count(n => !rede.Segmentos[n.Portas[2].IndiceSegmento].Trecho.PecaId.HasValue));
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(17.35)]
        [InlineData(91.8)]
        [InlineData(277)]
        public void CarraraECaixaTemJoelhosNominaisETresPortasDe100Por100Por50(double graus)
        {
            double r = graus * Math.PI / 180;
            Ponto Girar(Ponto p) => P(p.X*Math.Cos(r)-p.Y*Math.Sin(r),p.X*Math.Sin(r)+p.Y*Math.Cos(r),p.Z);
            var vaso = new PecaSanitaria(10,TipoPecaSanitaria.Bacia,P(0,0,-3569.52),100) { DirecaoSaida=P(0,0,-1) };
            // Saída da bacia Carrara e saídas da caixa nas três implantações ensaiadas no Urbitá.
            foreach (var delta in new[] { P(914.400,-1124.05,-3879.585), P(-383.523,-115.069,-3879.585), P(383.523,-115.069,-3879.585) })
            {
                var caixa = new PecaSanitaria(20,TipoPecaSanitaria.CaixaSifonada,Girar(delta),50)
                { DirecaoSaida = Girar(P(-0.00000097,-0.99999999999953,0)) };
                var alternativas = PlanejadorSanitario.Gerar(new[]{vaso,caixa});
                Assert.Equal(2,alternativas.Count);
                foreach (var alternativa in alternativas)
                {
                    var rede = TopologiaConexoesSanitarias.Analisar(alternativa.Trechos);
                    Assert.Empty(rede.Pendencias);
                    var y = Assert.Single(rede.Nos,n => !n.Ventilacao && n.Tipo == TipoConexaoSanitaria.Juncao);
                    Assert.Equal(new[] { 100.0,100.0,50.0 },y.Portas.Select(p => p.DnMm));
                    Assert.InRange(y.AnguloGraus,44.8,45.2);
                    Assert.All(rede.Nos.Where(n => n.Tipo == TipoConexaoSanitaria.Joelho), n =>
                        Assert.True(Math.Min(Math.Abs(n.AnguloGraus-45),Math.Abs(n.AnguloGraus-90)) <= 1.25,
                            "Ângulo em 3D fora dos joelhos nominais, incluindo o desvio da declividade: " + n.AnguloGraus));
                }
            }
        }

        [Fact]
        public void SaidasDeDuasCaixasComEixosDistintosMudamOAzimutePelaVertical()
        {
            const double r = 17 * Math.PI / 180;
            var caixas = new[] {
                new PecaSanitaria(1,TipoPecaSanitaria.CaixaSifonada,P(0,0,0),50) { DirecaoSaida = P(1,0) },
                new PecaSanitaria(2,TipoPecaSanitaria.CaixaSifonada,P(1600,650,0),50) { DirecaoSaida = P(Math.Cos(r),Math.Sin(r)) }
            };
            foreach (var alternativa in PlanejadorSanitario.Gerar(caixas))
            {
                var trechos = alternativa.Trechos.Where(t => t.PecaId==2 && t.Tipo==TipoTrechoSanitario.Esgoto).ToList();
                Assert.Equal(caixas[1].SaidaMm,trechos[0].InicioMm);
                Assert.Contains(trechos,t => t.InicioMm.X==t.FimMm.X && t.InicioMm.Y==t.FimMm.Y && t.InicioMm.Z>t.FimMm.Z);
                Assert.All(TopologiaConexoesSanitarias.Analisar(alternativa.Trechos).Nos.Where(n => n.Tipo==TipoConexaoSanitaria.Joelho),
                    n=>Assert.True(Math.Min(Math.Abs(n.AnguloGraus-45),Math.Abs(n.AnguloGraus-90)) <= 1.25));
            }
        }

        [Theory]
        [InlineData(0, 600, true)]
        [InlineData(17, 600, true)]
        [InlineData(17, 50, false)]
        public void BocasFixasConservamQuedaTangenciasECurvasNominais(double giro, double cota, bool cabe)
        {
            double r = giro*Math.PI/180;
            var ralo = new PecaSanitaria(1, TipoPecaSanitaria.RaloSeco, P(0,0,cota),40) { DirecaoSaida=P(1,0) };
            var boca = new EntradaCaixaSanitaria(P(1350,670,0),40) { Direcao=P(-Math.Cos(r),-Math.Sin(r)) };
            var caixa = new PecaSanitaria(2,TipoPecaSanitaria.CaixaSifonada,P(1400,700,-50),50) { Entradas=new[]{boca} };
            if (!cabe)
            {
                Assert.Throws<ArgumentException>(()=>PlanejadorSanitario.Gerar(new[]{ralo,caixa}));
                return;
            }
            foreach (var opcao in PlanejadorSanitario.Gerar(new[]{ralo,caixa}))
            {
                var ligacao = opcao.Trechos.Where(t=>t.PecaId==1).ToArray();
                Assert.Equal(ralo.SaidaMm,ligacao.First().InicioMm);
                Assert.Equal(boca.PontoMm,ligacao.Last().FimMm);
                var ultimo = ligacao.Last();
                Assert.Equal(Math.Sin(r), (ultimo.FimMm.Y-ultimo.InicioMm.Y) /
                    Math.Sqrt(Math.Pow(ultimo.FimMm.X-ultimo.InicioMm.X,2)+Math.Pow(ultimo.FimMm.Y-ultimo.InicioMm.Y,2)),8);
                foreach (var no in TopologiaConexoesSanitarias.Analisar(ligacao).Nos)
                    Assert.True(Math.Min(Math.Abs(no.AnguloGraus-45),Math.Abs(no.AnguloGraus-90)) < 1.25);
            }
        }
    }
}
