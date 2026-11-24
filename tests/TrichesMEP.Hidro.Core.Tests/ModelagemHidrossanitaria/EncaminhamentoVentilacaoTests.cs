using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class EncaminhamentoVentilacaoTests
    {
        private static AlternativaSanitaria Configuracao() => PlanejadorSanitario.Gerar(new[] {
            new PecaSanitaria(1, TipoPecaSanitaria.Bacia, new Ponto(0, 0, 0), 100),
            new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, new Ponto(2000, 0, 0), 50)
        }).First();

        [Fact]
        public void ColunaRealRecebeAcliveEJuncaoA45AcimaDasPecas()
        {
            var baseProjeto = Configuracao();
            var coluna = new ColunaVentilacao(87, new Ponto(3500, 2300, -1500), 4200, 100);
            var proposta = EncaminhamentoVentilacao.Propor(baseProjeto, 1350, new[] { coluna });
            var extras = proposta.Trechos.Skip(baseProjeto.Trechos.Count).ToArray();
            Assert.NotEmpty(extras);
            Assert.All(extras, t =>
            {
                Assert.Equal(TipoTrechoSanitario.Ventilacao, t.Tipo);
                Assert.True(t.FimMm.Z > t.InicioMm.Z);
                if (t.DeclividadePercentual.HasValue)
                {
                    Assert.True(t.InicioMm.Z >= 1500 - Medida.Epsilon);
                    Assert.True(t.DeclividadePercentual >= 1 - Medida.Epsilon);
                }
            });
            var entradas = extras.Where(t => t.FimMm.X == coluna.BaseMm.X && t.FimMm.Y == coluna.BaseMm.Y)
                .OrderBy(t => t.FimMm.Z).ToList();
            Assert.Equal(2, entradas.Count);
            Assert.All(entradas, t => Assert.Equal(100, t.DeclividadePercentual.Value, 6));
            Assert.True(entradas[1].FimMm.Z - entradas[0].FimMm.Z >= 3 * coluna.DnMm - Medida.Epsilon);
            Assert.Contains(proposta.Pendencias, p => p.Contains("87"));
        }

        [Theory]
        [InlineData(3000, 10, 4200, 1350d)]  // coluna com DN insuficiente
        [InlineData(3000, 100, 1400, 1350d)] // coluna termina abaixo da ligação
        [InlineData(30000, 100, 4200, 1350d)] // fora do alcance local
        [InlineData(3000, 100, 4200, null)]  // cota incerta
        public void ColunaInviavelPreservaEsperasERegistraPendencia(double x, double dn, double topo, double? aparelho)
        {
            var original = Configuracao();
            var proposta = EncaminhamentoVentilacao.Propor(original, aparelho,
                new[] { new ColunaVentilacao(87, new Ponto(x, 2300, -1500), topo, dn) });
            Assert.Equal(original.Trechos.ToArray(), proposta.Trechos.ToArray());
            Assert.True(proposta.Pendencias.Count > original.Pendencias.Count);
            if (aparelho.HasValue)
                Assert.Contains(proposta.Pendencias, p => p.Contains("atenda ao DN, ao alcance e à altura"));
        }

        [Fact]
        public void DiferenciaPesquisaSemColunaDeColunaComEncaixeInviavel()
        {
            var original = Configuracao();
            var proposta = EncaminhamentoVentilacao.Propor(original, 1350, Array.Empty<ColunaVentilacao>());
            Assert.Equal(original.Trechos.ToArray(), proposta.Trechos.ToArray());
            Assert.Contains(proposta.Pendencias, p => p.Contains("sem coluna de ventilação identificada"));
        }

        [Fact]
        public void NomeDeSistemaClassificadoComoEsgotoForneceSomenteDiagnostico()
        {
            var original = Configuracao();
            var pendente = EncaminhamentoVentilacao.Propor(original, 1350, Array.Empty<ColunaVentilacao>(), "Ventilação");
            Assert.Equal(original.Trechos.ToArray(), pendente.Trechos.ToArray());
            Assert.Contains(pendente.Pendencias, p => p.Contains("classificado como esgoto no Revit"));
            var adequada = new ColunaVentilacao(87, new Ponto(3500, 2300, -1500), 4200, 100);
            var atendida = EncaminhamentoVentilacao.Propor(original, 1350, new[] { adequada }, "Ventilação");
            Assert.DoesNotContain(atendida.Pendencias, p => p.Contains("classificado como esgoto no Revit"));
        }

        private static TrechoSanitario Espera(int peca, double x, double y, double z, double dn = 50) =>
            Trecho(new Ponto(x, y, z - 250), new Ponto(x, y, z), dn,
                TipoTrechoSanitario.Ventilacao, peca);

        private static T Criar<T>(params object[] valores) =>
            (T)typeof(T).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single().Invoke(valores);

        private static TrechoSanitario Trecho(Ponto inicio, Ponto fim, double dn, TipoTrechoSanitario tipo, int peca) =>
            Criar<TrechoSanitario>(inicio, fim, dn, 3d, tipo, peca);

        private static AlternativaSanitaria Rede(params TrechoSanitario[] trechos) =>
            Criar<AlternativaSanitaria>("Ensaio", trechos.ToList(), new List<string>());

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AlternaAlcaMantendoOEsgotoEAColunaNaMesmaBoca(bool comColuna)
        {
            var tomada = new Ponto(0,0,0);
            var curva = new Ponto(-150,200,250);
            var rede = Rede(
                Trecho(new Ponto(-800,-600,20),tomada,100,TipoTrechoSanitario.Esgoto,1),
                Trecho(tomada,new Ponto(800,600,-20),100,TipoTrechoSanitario.Esgoto,1),
                Trecho(tomada,curva,50,TipoTrechoSanitario.Ventilacao,1),
                Trecho(curva,new Ponto(curva.X,curva.Y,650),50,TipoTrechoSanitario.Ventilacao,1));
            var colunas = comColuna ? new[] { new ColunaVentilacao(42,new Ponto(2100,1700,-1200),4700,100) }
                : Array.Empty<ColunaVentilacao>();
            var anterior = EncaminhamentoVentilacao.Propor(rede,1000,colunas);
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede,1000,colunas);
            Assert.Equal(2,alternativas.Count);
            foreach (var alt in alternativas)
            {
                Assert.Equal(rede.Trechos.Take(2),alt.Trechos.Where(t => t.Tipo==TipoTrechoSanitario.Esgoto));
                var ar = alt.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Ventilacao).ToArray();
                bool topo = ar[0].SaidaVentilacao==SaidaDeVentilacao.PeloTopo;
                Assert.Equal(topo ? SaidaDeVentilacao.PeloTopo : SaidaDeVentilacao.TeInclinadoComJoelho45,ar[0].SaidaVentilacao);
                Assert.Contains(topo ? "pelo topo" : "inclinado",alt.Nome);
                Assert.True(ar.All(t => t.FimMm.Z>t.InicioMm.Z));
                for(int i=1;i<ar.Length;i++) Assert.Equal(ar[i-1].FimMm,ar[i].InicioMm);
                var nos = TopologiaConexoesSanitarias.Analisar(alt.Trechos).Nos;
                var no = Assert.Single(nos,n=>n.Ventilacao);
                Assert.Equal(TipoConexaoSanitaria.Te,no.Tipo);
                Assert.Equal(90,no.AnguloGraus,7);
                if (!topo)
                {
                    var cotovelo = Assert.Single(nos,n=>n.PontoMm.Equals(ar[0].FimMm));
                    Assert.Equal(TipoConexaoSanitaria.Joelho,cotovelo.Tipo);
                    Assert.Equal(45,cotovelo.AnguloGraus,7);
                }
                if(comColuna) Assert.Equal(anterior.Trechos.Last().FimMm,ar.Last().FimMm);
                else Assert.Equal(650,ar.Last().FimMm.Z,7);
            }
            Assert.Equal(new[] { SaidaDeVentilacao.PeloTopo,SaidaDeVentilacao.TeInclinadoComJoelho45 },
                alternativas.Select(a=>a.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao).SaidaVentilacao));
            Assert.All(rede.Trechos, t=>Assert.Equal(SaidaDeVentilacao.Original,t.SaidaVentilacao));
        }

        [Fact]
        public void CaixaEBaciaMantemSuaRedeAoAlternarAsDuasSaidas()
        {
            var original = Configuracao();
            var opcoes = EncaminhamentoVentilacao.ProporComSaidas(original,1000,Array.Empty<ColunaVentilacao>());
            Assert.Equal(2,opcoes.Count);
            foreach(var opcao in opcoes)
            {
                Assert.Equal(original.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto),
                    opcao.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto));
                Assert.Equal(new int?[]{1,2},opcao.Trechos.Where(t=>t.SaidaVentilacao!=SaidaDeVentilacao.Original)
                    .Select(t=>t.PecaId).OrderBy(id=>id).ToArray());
            }
        }

        private static TrechoSanitario[] Entradas(AlternativaSanitaria baseProjeto, AlternativaSanitaria proposta, ColunaVentilacao coluna) =>
            proposta.Trechos.Skip(baseProjeto.Trechos.Count).Where(t =>
                t.FimMm.X == coluna.BaseMm.X && t.FimMm.Y == coluna.BaseMm.Y).ToArray();

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReservaFaixasDeCotaAcimaEAbaixoSemDependerDaOrdem(bool inverter)
        {
            var alta = Espera(1, 0, 0, 1600);
            var baixa = Espera(2, 0, 1800, 400);
            var rede = inverter ? Rede(baixa, alta) : Rede(alta, baixa);
            var coluna = new ColunaVentilacao(80, new Ponto(1800, 900, -500), 2010, 100);
            var proposta = EncaminhamentoVentilacao.Propor(rede, 1000, new[] { coluna });
            var finais = Entradas(rede, proposta, coluna).OrderBy(t => t.FimMm.Z).ToArray();
            Assert.Equal(2, finais.Length);
            Assert.Equal(baixa.PecaId, finais[0].PecaId);
            Assert.True(finais[1].FimMm.Z - finais[0].FimMm.Z >= 300 - Medida.Epsilon);
            Assert.True(finais[1].FimMm.Z <= 1810 + Medida.Epsilon);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReservaColunaComMaiorDnParaEsperaSemOutroDestino(bool inverter)
        {
            var flexivel = Espera(1, 0, 0, 400, 50);
            var restrita = Espera(2, 1650, 2700, 400, 75);
            var rede = inverter ? Rede(restrita, flexivel) : Rede(flexivel, restrita);
            var larga = new ColunaVentilacao(81, new Ponto(1800, 900, 0), 1600, 100);
            var menor = new ColunaVentilacao(82, new Ponto(-2100, 900, 0), 1470, 50);
            var proposta = EncaminhamentoVentilacao.Propor(rede, 1000, inverter ? new[] { menor, larga } : new[] { larga, menor });
            Assert.Equal(restrita.PecaId, Assert.Single(Entradas(rede, proposta, larga)).PecaId);
            Assert.Equal(flexivel.PecaId, Assert.Single(Entradas(rede, proposta, menor)).PecaId);
        }

        [Theory]
        [InlineData(1800, true)]
        [InlineData(1480, false)]
        public void CruzaTubulacaoExistenteEmCotaLivreOuPreservaEspera(double topo, bool viavel)
        {
            var obstaculo = Trecho(new Ponto(800, 0, 1160), new Ponto(800, 1000, 1160),
                100, TipoTrechoSanitario.Esgoto, 8);
            var rede = Rede(Espera(1, 0, 0, 400), obstaculo);
            var coluna = new ColunaVentilacao(80, new Ponto(2000, 1000, 0), topo, 100);
            var proposta = EncaminhamentoVentilacao.Propor(rede, 1000, new[] { coluna });
            Assert.Equal(viavel ? 1 : 0, Entradas(rede, proposta, coluna).Length);
            if (viavel)
            {
                var cruzamento = proposta.Trechos.Single(t => t.InicioMm.X < 800 && t.FimMm.X > 800);
                var z = cruzamento.InicioMm.Z + (800-cruzamento.InicioMm.X) / (cruzamento.FimMm.X-cruzamento.InicioMm.X)
                    * (cruzamento.FimMm.Z-cruzamento.InicioMm.Z);
                Assert.True(z >= 1160 + 75 - Medida.Epsilon);
            }
        }

        [Theory]
        [InlineData(90, 120, true)] // afastamento em planta 150 mm, dois DN livres
        [InlineData(60, 80, true)]  // limite de 100 mm para espera DN50
        [InlineData(59, 80, false)]
        public void DeslocamentoCurtoForaDeEixoUsaUmaDiagonalInteiraDe45Graus(double x, double y, bool viavel)
        {
            var rede = Rede(Espera(1, 0, 0, 400));
            var coluna = new ColunaVentilacao(80, new Ponto(x, y, -1500), 1800, 100);
            var proposta = EncaminhamentoVentilacao.Propor(rede, 1000, new[] { coluna });
            var ligacoes = Entradas(rede, proposta, coluna);
            Assert.Equal(viavel ? 1 : 0, ligacoes.Length);
            if (!viavel) return;
            var ligada = ligacoes.Single();
            Assert.Equal(100, ligada.DeclividadePercentual.Value, 6);
            Assert.Equal(Math.Sqrt(x*x+y*y), ligada.FimMm.Z - ligada.InicioMm.Z, 6);
            Assert.True(ligada.InicioMm.Z >= 1150 - Medida.Epsilon);
        }

        [Theory]
        [InlineData(2400, true)]
        [InlineData(1650, false)]
        public void OutraColunaDoModeloOcupaEspacoMesmoComDnMenor(double topo, bool viavel)
        {
            var rede = Rede(Espera(1, 0, 0, 400));
            var destino = new ColunaVentilacao(80, new Ponto(2000, 1000, 0), topo, 100);
            var obstaculo = new ColunaVentilacao(88, new Ponto(800, 400, 0), 1400, 40);
            var proposta = EncaminhamentoVentilacao.Propor(rede, 1000, new[] { destino, obstaculo });
            Assert.Equal(viavel ? 1 : 0, Entradas(rede, proposta, destino).Length);
            Assert.Empty(Entradas(rede, proposta, obstaculo));
            if (viavel)
                Assert.True(proposta.Trechos.Single(t => t.InicioMm.X == 0 && t.FimMm.X > 800).InicioMm.Z > 1400);
            else
                Assert.Contains(proposta.Pendencias, p => p.Contains("sem coluna com passagem livre"));
        }

        [Fact]
        public void LimitesDeAfastamentoValemEmTodosOsAzimutesDoModelo()
        {
            var rede = Rede(Espera(9, -43249.92349, 89547.36719, 400));
            var a = rede.Trechos[0].FimMm;
            foreach (double grau in new[] { 0, 11, 45, 83, 90, 140, 180, 215, 275, 350 })
            foreach (double distancia in new[] { 99.5, 100, 150, 200, 3000, 6000, 6000.5 })
            {
                double rad = grau * Math.PI / 180;
                var coluna = new ColunaVentilacao(80, new Ponto(a.X + Math.Cos(rad) * distancia,
                    a.Y + Math.Sin(rad) * distancia, 0), 2400, 100);
                var proposta = EncaminhamentoVentilacao.Propor(rede, 1000, new[] { coluna });
                var chegada = Entradas(rede, proposta, coluna);
                if (distancia < 100 || distancia > EncaminhamentoVentilacao.AlcanceMm)
                {
                    Assert.Empty(chegada);
                    Assert.Contains(proposta.Pendencias, s => s.Contains("sem coluna"));
                    continue;
                }
                Assert.Equal(100, Assert.Single(chegada).DeclividadePercentual.Value, 6);
                Assert.Equal(distancia < 200 ? 1 : 2, proposta.Trechos.Skip(1).Count(t => t.DeclividadePercentual.HasValue));
                var cursor = a;
                foreach (var t in proposta.Trechos.Skip(1))
                {
                    Assert.Equal(cursor, t.InicioMm);
                    Assert.True(t.FimMm.Z > t.InicioMm.Z);
                    if (t.DeclividadePercentual.HasValue)
                    {
                        Assert.True(t.InicioMm.Z >= 1150 - Medida.Epsilon);
                        Assert.True(t.DeclividadePercentual.Value >= 1 - Medida.Epsilon);
                    }
                    cursor = t.FimMm;
                }
            }
        }
    }
}
