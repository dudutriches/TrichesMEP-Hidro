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

        // Ramal DN 100 no rumo (0,8; 0,6), a 2% se nada for dito, tomada em (x, 0, 0) e espera DN 50 a 650 mm.
        // A alça inclinada sobe 250 mm à esquerda do escoamento, o lado +1 que o tê inclinado prefere.
        private static TrechoSanitario[] RamalComAlca(double x, int peca, bool inclinada, double dn = 50, double declividade = 2)
        {
            var tomada = new Ponto(x, 0, 0);
            var curva = inclinada ? new Ponto(x - 150, 200, 250) : tomada;
            var trechos = new List<TrechoSanitario> {
                Trecho(new Ponto(x - 800, -600, 10 * declividade), tomada, 100, TipoTrechoSanitario.Esgoto, peca),
                Trecho(tomada, new Ponto(x + 800, 600, -10 * declividade), 100, TipoTrechoSanitario.Esgoto, peca) };
            if (inclinada) trechos.Add(Trecho(tomada, curva, dn, TipoTrechoSanitario.Ventilacao, peca));
            trechos.Add(Trecho(curva, new Ponto(curva.X, curva.Y, 650), dn, TipoTrechoSanitario.Ventilacao, peca));
            return trechos.ToArray();
        }

        private static double Planta(Ponto p, double x, double y) => Math.Sqrt(Math.Pow(p.X - x, 2) + Math.Pow(p.Y - y, 2));

        private static double Comprimento(TrechoSanitario t) => Math.Sqrt(Math.Pow(t.FimMm.X - t.InicioMm.X, 2) +
            Math.Pow(t.FimMm.Y - t.InicioMm.Y, 2) + Math.Pow(t.FimMm.Z - t.InicioMm.Z, 2));

        // Tubos da ligação à coluna: começam acima da tomada (z = 0) e têm no máximo 45°, o trecho a 1% e a diagonal.
        private static TrechoSanitario[] Ligacao(AlternativaSanitaria alternativa) => alternativa.Trechos.Where(t =>
            t.Tipo == TipoTrechoSanitario.Ventilacao && t.InicioMm.Z > Medida.Epsilon && t.DeclividadePercentual <= 100 + 1e-6).ToArray();

        // Afastamento em planta do primeiro tubo da alça, perpendicular ao ramal: positivo à esquerda do escoamento.
        private static double Lado(AlternativaSanitaria alternativa, int peca)
        {
            var t = alternativa.Trechos.First(v => v.Tipo == TipoTrechoSanitario.Ventilacao && v.PecaId == peca);
            return 0.8 * (t.FimMm.Y - t.InicioMm.Y) - 0.6 * (t.FimMm.X - t.InicioMm.X);
        }

        // Menor distância em planta entre o eixo vertical (x, y) de uma coluna e o trecho.
        private static double AfastamentoEmPlanta(TrechoSanitario t, double x, double y)
        {
            double ux = t.FimMm.X - t.InicioMm.X, uy = t.FimMm.Y - t.InicioMm.Y, uu = ux * ux + uy * uy;
            double s = uu == 0 ? 0 : Math.Max(0, Math.Min(1, ((x - t.InicioMm.X) * ux + (y - t.InicioMm.Y) * uy) / uu));
            return Math.Sqrt(Math.Pow(t.InicioMm.X + s * ux - x, 2) + Math.Pow(t.InicioMm.Y + s * uy - y, 2));
        }

        private static IEnumerable<TrechoSanitario> Esgoto(AlternativaSanitaria alternativa) =>
            alternativa.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Esgoto);

        [Fact]
        public void TeInclinadoSaiPeloLadoOpostoQuandoOLadoPreferidoEstaOcupado()
        {
            var vazio = Array.Empty<ColunaVentilacao>();
            var livre = EncaminhamentoVentilacao.ProporComSaidas(Rede(RamalComAlca(0, 1, false)), 1000, vazio);
            Assert.True(Lado(livre[1], 1) > 200);
            // A descida de outra peça passa no prumo onde o tê inclinado faria a curva do lado +1.
            var descida = Trecho(new Ponto(-150, 200, 900), new Ponto(-150, 200, 100), 100, TipoTrechoSanitario.Esgoto, 5);
            var rede = Rede(RamalComAlca(0, 1, false).Concat(new[] { descida }).ToArray());
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, vazio);
            Assert.Equal(new[] { SaidaDeVentilacao.PeloTopo, SaidaDeVentilacao.TeInclinadoComJoelho45 },
                alternativas.Select(a => a.Trechos.First(t => t.Tipo == TipoTrechoSanitario.Ventilacao).SaidaVentilacao));
            var te = alternativas[1];
            Assert.True(Lado(te, 1) < -200);
            Assert.Equal(Esgoto(rede), Esgoto(te));
            var nos = TopologiaConexoesSanitarias.Analisar(te.Trechos).Nos;
            Assert.Equal(90, Assert.Single(nos, n => n.Ventilacao).AnguloGraus, 7);
            var curva = te.Trechos.Single(t => t.SaidaVentilacao == SaidaDeVentilacao.TeInclinadoComJoelho45).FimMm;
            Assert.Equal(45, Assert.Single(nos, n => n.PontoMm.Equals(curva)).AnguloGraus, 7);
        }

        [Fact]
        public void QuandoNenhumaSaidaPassaDevolveSoOTracadoEncaminhado()
        {
            // A alça original sai por junção a 45° voltada para montante e contorna um tubo de outra peça
            // que cruza 400 mm acima da tomada. Esse tubo barra o topo e o tê inclinado dos dois lados.
            var trechos = new[] {
                Trecho(new Ponto(-800, -600, 20), new Ponto(0, 0, 0), 100, TipoTrechoSanitario.Esgoto, 1),
                Trecho(new Ponto(0, 0, 0), new Ponto(800, 600, -20), 100, TipoTrechoSanitario.Esgoto, 1),
                Trecho(new Ponto(0, 0, 0), new Ponto(-200, -150, 250), 50, TipoTrechoSanitario.Ventilacao, 1),
                Trecho(new Ponto(-200, -150, 250), new Ponto(-200, -150, 650), 50, TipoTrechoSanitario.Ventilacao, 1) };
            var colunas = new[] { new ColunaVentilacao(42, new Ponto(2100, 1700, -1200), 4700, 100) };
            Assert.Equal(2, EncaminhamentoVentilacao.ProporComSaidas(Rede(trechos), 1000, colunas).Count);
            var travessa = Trecho(new Ponto(300, -400, 400), new Ponto(-300, 400, 400), 100, TipoTrechoSanitario.Esgoto, 8);
            var rede = Rede(trechos.Concat(new[] { travessa }).ToArray());
            var encaminhada = EncaminhamentoVentilacao.Propor(rede, 1000, colunas);
            Assert.Single(Entradas(rede, encaminhada, colunas[0]));
            var unica = Assert.Single(EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, colunas));
            Assert.Equal(rede.Nome, unica.Nome);
            Assert.Equal(encaminhada.Trechos.Select(t => (t.InicioMm, t.FimMm, t.Tipo, t.PecaId)),
                unica.Trechos.Select(t => (t.InicioMm, t.FimMm, t.Tipo, t.PecaId)));
            Assert.All(unica.Trechos, t => Assert.Equal(SaidaDeVentilacao.Original, t.SaidaVentilacao));
        }

        [Fact]
        public void TomadasComFormasDiferentesConservamTambemOArranjoMistoOriginal()
        {
            // Peça 1 com alça inclinada e, 3 m ao lado, peça 2 com alça vertical.
            var rede = Rede(RamalComAlca(0, 1, true).Concat(RamalComAlca(3000, 2, false)).ToArray());
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, Array.Empty<ColunaVentilacao>());
            Assert.Equal(3, alternativas.Count);
            var formas = new[] { SaidaDeVentilacao.PeloTopo, SaidaDeVentilacao.TeInclinadoComJoelho45 };
            for (int i = 0; i < formas.Length; i++)
                Assert.Equal(new int?[] { 1, 2 }, alternativas[i].Trechos.Where(t => t.SaidaVentilacao == formas[i])
                    .Select(t => t.PecaId).OrderBy(id => id).ToArray());
            Assert.Equal(rede.Nome, alternativas[2].Nome);
            Assert.Equal(rede.Trechos, alternativas[2].Trechos);
        }

        [Fact]
        public void EsgotoDaPropriaPecaAcimaDaTomadaDescartaASaidaPeloTopo()
        {
            var vazio = Array.Empty<ColunaVentilacao>();
            Assert.Equal(2, EncaminhamentoVentilacao.ProporComSaidas(Rede(RamalComAlca(0, 1, true)), 1000, vazio).Count);
            // Tubo do esgoto da mesma bacia 400 mm acima da tomada, ao longo do ramal: o topo o atravessaria.
            var esgoto = Trecho(new Ponto(-400, -300, 400), new Ponto(400, 300, 400), 100, TipoTrechoSanitario.Esgoto, 1);
            var rede = Rede(RamalComAlca(0, 1, true).Concat(new[] { esgoto }).ToArray());
            var unica = Assert.Single(EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, vazio));
            Assert.Contains("inclinado", unica.Nome);
            Assert.True(Lado(unica, 1) > 200);
            Assert.Equal(Esgoto(rede), Esgoto(unica));
        }

        [Fact]
        public void OutraColunaNoPrumoDaTomadaDescartaASaidaPeloTopo()
        {
            // Coluna DN 40 do modelo, pequena para receber a espera DN 50, que nasce 300 mm acima da tomada.
            var coluna = new ColunaVentilacao(88, new Ponto(0, 0, 300), 4700, 40);
            var rede = Rede(RamalComAlca(0, 1, true));
            Assert.Equal(2, EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, Array.Empty<ColunaVentilacao>()).Count);
            var unica = Assert.Single(EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, new[] { coluna }));
            Assert.Contains("inclinado", unica.Nome);
            Assert.True(Lado(unica, 1) > 200);
        }

        [Fact]
        public void ColunaProximaNaoTiraOTeInclinadoDoLadoDaAlcaOriginal()
        {
            // A coluna fica 150 mm além da espera, do lado da alça: a ligação original é uma só diagonal de 45°.
            var coluna = new ColunaVentilacao(43, new Ponto(-240, 320, -1200), 4700, 100);
            var rede = Rede(RamalComAlca(0, 1, true));
            var chegada = EncaminhamentoVentilacao.Propor(rede, 1000, new[] { coluna }).Trechos.Last().FimMm;
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, new[] { coluna });
            // As duas saídas e nenhuma espelhada: o tê do lado da alça toma o lugar do traçado original.
            Assert.Equal(new[] { SaidaDeVentilacao.PeloTopo, SaidaDeVentilacao.TeInclinadoComJoelho45 },
                alternativas.Select(a => a.Trechos.First(t => t.Tipo == TipoTrechoSanitario.Ventilacao).SaidaVentilacao));
            Assert.DoesNotContain(alternativas, a => Lado(a, 1) < -200);
            Assert.True(Lado(alternativas[1], 1) > 200);
            // Tê, tubo vertical até a inflexão em 1150 e a mesma diagonal única de 45°, que sobe 0,13 mm a mais.
            var te = alternativas[1].Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao).ToArray();
            Assert.Equal(3, te.Length);
            Assert.Equal(1150, te[2].InicioMm.Z, 6);
            Assert.Equal(100, te[2].DeclividadePercentual.Value, 6);
            Assert.Equal((chegada.X, chegada.Y), (te[2].FimMm.X, te[2].FimMm.Y));
            Assert.InRange(te[2].FimMm.Z - chegada.Z, 0, 1);
        }

        [Fact]
        public void OriginalQueAtravessaAColunaReceptoraNaoVoltaParaALista()
        {
            // O roteador não ensaia a alça contra a própria coluna receptora: aqui o tubo a 45° da alça original passa a
            // 48 mm do eixo dela. O tê do lado +1 cruzaria a coluna; o tê espelhado e o topo passam e substituem o original.
            var coluna = new ColunaVentilacao(43, new Ponto(-30, 120, -1200), 4700, 100);
            var rede = Rede(RamalComAlca(0, 1, true, 50, 2));
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, new[] { coluna });
            Assert.DoesNotContain(alternativas, a => a.Nome == rede.Nome);
            Assert.Contains(alternativas, a => a.Trechos.Any(t => t.SaidaVentilacao == SaidaDeVentilacao.TeInclinadoComJoelho45) && Lado(a, 1) < -200);
            Assert.All(alternativas, a =>
            {
                var ar = a.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao).ToArray();
                Assert.All(ar.Take(ar.Length - 1), t => Assert.True(AfastamentoEmPlanta(t, -30, 120) >= 75 - Medida.Epsilon));
            });
        }

        // A coluna passa a 48 mm da alça original, que sobe a 45° de (0, 0, 0) a (-150, 200, 250). Um tubo de outra peça 400 mm acima da tomada barra
        // as outras saídas. A espera liga à própria coluna, a outra ou, com a coluna em dois tubos no mesmo prumo, ao tubo de cima.
        [Theory]
        [InlineData("receptora")]
        [InlineData("de topo baixo")]
        [InlineData("em dois tubos")]
        public void OriginalDentroDeUmaColunaSoFicaSozinhaEComAPendencia(string caso)
        {
            ColunaVentilacao Coluna(int id, double x, double y, double de, double ate) => new ColunaVentilacao(id, new Ponto(x, y, de), ate, 100);
            var colunas = caso == "receptora" ? new[] { Coluna(43, -30, 120, -1200, 4700) }
                : caso == "de topo baixo" ? new[] { Coluna(43, -30, 120, -1200, 900), Coluna(44, 2100, 1700, -1200, 4700) }
                : new[] { Coluna(43, -30, 120, -1200, 1200), Coluna(44, -30, 120, 1300, 4700) };
            var travessa = Trecho(new Ponto(300, -400, 400), new Ponto(-300, 400, 400), 100, TipoTrechoSanitario.Esgoto, 8);
            var rede = Rede(RamalComAlca(0, 1, true).Concat(new[] { travessa }).ToArray());
            var encaminhada = EncaminhamentoVentilacao.Propor(rede, 1000, colunas);
            Assert.Single(Entradas(rede, encaminhada, colunas.Last()));
            var unica = Assert.Single(EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, colunas));
            Assert.Equal(encaminhada.Trechos, unica.Trechos, MesmoEixo);
            Assert.Equal(encaminhada.Pendencias.Concat(new[] { "Alça da peça 1: passa a 48 mm do eixo da coluna de ventilação 43, e o mínimo é 75 mm. " +
                "Afaste a peça ou monte essa ventilação à mão." }), unica.Pendencias);
            // Sem o tubo da outra peça há saída que passa, e ela fica no lugar da original.
            var outras = EncaminhamentoVentilacao.ProporComSaidas(Rede(RamalComAlca(0, 1, true)), 1000, colunas);
            Assert.NotEmpty(outras);
            Assert.All(outras, a => Assert.True(a.Nome != rede.Nome && !AvisosDeAlca(a).Any() && ForaDaColuna(a, 1, -30, 120)));
        }

        private static bool MesmoEixo(TrechoSanitario a, TrechoSanitario b) => (a.InicioMm, a.FimMm, a.Tipo, a.PecaId).Equals((b.InicioMm, b.FimMm, b.Tipo, b.PecaId));

        private static IEnumerable<string> AvisosDeAlca(AlternativaSanitaria alternativa) => alternativa.Pendencias.Where(p => p.StartsWith("Alça d"));

        // Tubos da peça a pelo menos 75 mm do eixo da coluna, menos o que chega a ela.
        private static bool ForaDaColuna(AlternativaSanitaria alternativa, int peca, double x, double y) =>
            alternativa.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao && t.PecaId == peca && !(t.FimMm.X == x && t.FimMm.Y == y))
                .All(t => AfastamentoEmPlanta(t, x, y) >= 75 - Medida.Epsilon);

        // Peça 1 com alça inclinada e, 3 m ao lado, peça 2 com alça vertical. O arranjo misto do executivo continua na lista, menos quando uma das
        // alças passa dentro da coluna.
        [Theory]
        [InlineData(-30, 120, false)]
        [InlineData(-240, 320, true)]
        public void ArranjoMistoSoFicaQuandoNaoPassaDentroDaColuna(double x, double y, bool fica)
        {
            var coluna = new ColunaVentilacao(43, new Ponto(x, y, -1200), 4700, 100);
            var rede = Rede(RamalComAlca(0, 1, true).Concat(RamalComAlca(3000, 2, false)).ToArray());
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, new[] { coluna });
            Assert.Equal(fica ? 3 : 2, alternativas.Count);
            Assert.Equal(fica, alternativas.Any(a => a.Nome == rede.Nome));
            Assert.All(alternativas, a => Assert.True(!AvisosDeAlca(a).Any() && ForaDaColuna(a, 1, x, y)));
        }

        // Duas peças com a tomada dentro de uma coluna: nenhuma saída passa. Sai uma pendência por peça e coluna, com a menor distância, sempre
        // abaixo do mínimo também no texto: 74,96 mm não vira 75.
        [Fact]
        public void ACadaAlcaDentroDeUmaColunaAPendenciaDizAMenorDistancia()
        {
            ColunaVentilacao Coluna(int id, double x, double y, double dn) => new ColunaVentilacao(id, new Ponto(x, y, -1200), 900, dn);
            string[] Avisos(double entrePecasMm, params ColunaVentilacao[] colunas) => AvisosDeAlca(Assert.Single(EncaminhamentoVentilacao
                .ProporComSaidas(Rede(RamalComAlca(0, 1, true).Concat(RamalComAlca(entrePecasMm, 2, true)).ToArray()), 1000, colunas))).ToArray();
            string Aviso(int peca, string distancia, int coluna, string minimo) => $"Alça da peça {peca}: passa a {distancia} mm do eixo da coluna de " +
                $"ventilação {coluna}, e o mínimo é {minimo} mm. Afaste a peça ou monte essa ventilação à mão.";
            Assert.Equal(new[] { Aviso(1, "0", 43, "75"), Aviso(2, "0", 44, "62,5") }, Avisos(3000, Coluna(43, 0, 0, 100), Coluna(44, 3000, 0, 75)));
            Assert.Equal(new[] { Aviso(1, "30", 43, "75"), Aviso(2, "24", 43, "75") }, Avisos(60, Coluna(43, 30, 0, 100)));
            // O tubo a 45° passa a 1 mm do eixo da coluna 45, e o vertical a 32. A 46 está a 74,96 mm do primeiro.
            Assert.Equal(new[] { Aviso(1, "0", 43, "75"), Aviso(1, "1", 45, "75"), Aviso(1, "74,9", 46, "75") },
                Avisos(3000, Coluna(43, 0, 0, 100), Coluna(45, -130, 175, 100), Coluna(46, -15.032, 144.976, 100)));
        }

        // A alça de circuito sai do ramal comum das duas bacias: não há uma peça para afastar.
        [Fact]
        public void AAlcaDoRamalComumDentroDaColunaPedeAMontagemAMao()
        {
            foreach (var rede in PlanejadorSanitario.Gerar(new[] { new PecaSanitaria(1, TipoPecaSanitaria.Bacia, new Ponto(0, 0, 0), 100),
                new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(1200, 0, 0), 100) }))
            {
                var tomada = rede.Trechos.First(t => t.Tipo == TipoTrechoSanitario.Ventilacao && t.PecaId == null).InicioMm;
                var coluna = new ColunaVentilacao(43, new Ponto(tomada.X, tomada.Y, tomada.Z - 1200), tomada.Z + 900, 100);
                var unica = Assert.Single(EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, new[] { coluna }));
                Assert.Equal("Alça do ramal comum: passa a 0 mm do eixo da coluna de ventilação 43, e o mínimo é 100 mm. Monte essa ventilação à mão.",
                    Assert.Single(AvisosDeAlca(unica)));
            }
        }

        // No ramal a 45° nenhuma saída é refeita: a alça da peça 1 fica dentro da coluna em todas as opções, e todas dizem isso. Ela não tira da
        // lista o arranjo misto das outras peças: a 2 com alça inclinada e a 3 com alça vertical.
        [Theory]
        [InlineData(0, 1, true)]
        [InlineData(1, 2, false)]
        [InlineData(2, 3, true)]
        public void AAlcaQueNenhumaSaidaRefazLevaAPendenciaATodasAsOpcoes(int outrasPecas, int opcoes, bool comOriginal)
        {
            var outras = new[] { RamalComAlca(3000, 2, true), RamalComAlca(6000, 3, false) }.Take(outrasPecas).SelectMany(ramal => ramal);
            var rede = Rede(RamalComAlca(0, 1, true, 50, 100).Concat(outras).ToArray());
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, new[] { new ColunaVentilacao(43, new Ponto(-30, 120, -1200), 4700, 100) });
            Assert.Equal(opcoes, alternativas.Count);
            Assert.Equal(comOriginal, alternativas.Any(a => a.Nome == rede.Nome));
            Assert.All(alternativas, a => Assert.StartsWith("Alça da peça 1: passa a 48 mm do eixo da coluna de ventilação 43,",
                Assert.Single(AvisosDeAlca(a))));
        }

        // Critérios do roteador para todas as opções: afastamento mínimo de max(2 DN, (DN + DN da coluna) / 2) entre o tubo
        // que sobe e o eixo da coluna, inflexão e chegada nunca abaixo das escolhidas, inflexão 150 mm acima dos aparelhos,
        // chegada 2 DN abaixo do topo da coluna, trecho a 1% e diagonal de 45°. Com a inflexão em 1150, o tê a 90° fica
        // corrida·q (5 mm a 2%) e o topo q·1150 (23 mm a 2%) fora do tubo vertical original.
        [Theory]
        [InlineData(true, -70, 260, 1000, 50, 100, 2, false)]     // coluna 2 DN a jusante da espera: o tê ficaria a 95 mm
        [InlineData(true, -269.4, 359.2, 1000, 50, 100, 2, true)] // pouco menos de 4 DN, do lado da alça: a chegada sobe 0,11 mm
        [InlineData(true, -270, 360, 1000, 50, 100, 2, true)]     // 4 DN: trecho a 1% e as mesmas cotas
        [InlineData(false, -90, 120, 1000, 50, 100, 2, true)]     // espera vertical, 3 DN à esquerda: o topo sobe a chegada 1,8 mm
        [InlineData(false, 120, 90, 1000, 50, 100, 2, true)]      // 3 DN a jusante: o topo sobe a inflexão 23 mm
        [InlineData(false, -78, 104, 1000, 50, 100, 2, true)]     // o topo sobe a chegada 2 mm; o tê do lado +1 cruzaria a coluna
        [InlineData(false, 80, 60, 1500, 50, 100, 2, false)]      // inflexão em 1650: o topo, 33 mm mais perto, ficaria a 67 mm
        [InlineData(false, -120, -90, 1000, 50, 100, 2, true)]    // 3 DN a montante: o topo se afasta 23 mm e a chegada sobe
        [InlineData(false, -120, 160, 1000, 75, 100, 2, true)]    // DN 75 a 200 mm, menos de 4 DN: a chegada sobe 1,3 mm
        [InlineData(false, 120, 90, 1000, 75, 100, 2, false)]     // DN 75 no mínimo de 150 mm a jusante: o topo ficaria a 127 mm
        [InlineData(false, 120, 90, 1000, 50, 100, 1, true)]      // ramal a 1%: a inflexão sobe 11,6 mm
        [InlineData(false, 120, 90, 1000, 50, 100, 3, true)]      // ramal a 3%: a inflexão sobe 35,6 mm
        [InlineData(true, -66, 263, 1000, 50, 100, 3, false)]     // 3%: o tê, 7,5 mm mais perto da coluna a 105 mm, ficaria a 97,5
        [InlineData(true, -240, 320, 1000, 50, 100, 1, true)]     // 1%, coluna 3 DN além da espera: a chegada sobe 0,03 mm
        [InlineData(true, -240, 320, 1000, 50, 100, 3, true)]     // 3%: a chegada sobe 0,3 mm
        [InlineData(false, -90, 120, 1000, 50, 50, 2, true)]      // coluna DN 50: a chegada sobe 1,8 mm
        [InlineData(false, 80, 60, 1000, 50, 50, 2, false)]       // coluna DN 50 a 2 DN a jusante: o topo a 77 mm passa da folga de
                                                                  // 50 mm, não do mínimo de 100 mm
        public void DesvioCurtoSobeAInflexaoOuAChegadaComAsRegrasDoRoteador(bool inclinada, double x, double y, double aparelho,
            double dn, double dnColuna, double declividade, bool variante)
        {
            var coluna = new ColunaVentilacao(43, new Ponto(x, y, -1200), 4700, dnColuna);
            var rede = Rede(RamalComAlca(0, 1, inclinada, dn, declividade));
            var roteada = EncaminhamentoVentilacao.Propor(rede, aparelho, new[] { coluna });
            var inflexao = Ligacao(roteada)[0].InicioMm;
            var chegada = roteada.Trechos.Last().FimMm;
            double minimo = Math.Max(2 * dn, (dn + dnColuna) / 2), folga = (dn + dnColuna) / 2;
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede, aparelho, new[] { coluna });
            foreach (var alt in alternativas)
            {
                var ar = alt.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao).ToArray();
                var ligacao = Ligacao(alt);
                var fim = ar.Last().FimMm;
                Assert.All(ar, t => Assert.True(t.FimMm.Z > t.InicioMm.Z));
                // Montável: nenhum tubo mais curto que o DN entre duas conexões.
                Assert.All(ar, t => Assert.True(Comprimento(t) >= dn - Medida.Epsilon));
                // Só o tubo que entra na coluna pode passar a menos de (DN + DN da coluna) / 2 do eixo dela.
                Assert.All(ar.Take(ar.Length - 1), t => Assert.True(AfastamentoEmPlanta(t, x, y) >= folga - Medida.Epsilon));
                Assert.True(Planta(ligacao[0].InicioMm, x, y) >= minimo - Medida.Epsilon);
                Assert.True(ligacao[0].InicioMm.Z >= Math.Max(inflexao.Z, aparelho + 150) - Medida.Epsilon);
                Assert.All(ligacao.Take(ligacao.Length - 1), t => Assert.Equal(1, t.DeclividadePercentual.Value, 6));
                Assert.Equal(100, ligacao.Last().DeclividadePercentual.Value, 6);
                Assert.Equal((x, y), (fim.X, fim.Y));
                Assert.InRange(fim.Z, chegada.Z - Medida.Epsilon, coluna.TopoMm - 2 * dnColuna + Medida.Epsilon);
            }
            // A variante da forma da alça original e do mesmo lado.
            var forma = inclinada ? SaidaDeVentilacao.TeInclinadoComJoelho45 : SaidaDeVentilacao.PeloTopo;
            var mesmoLado = alternativas.Where(a => a.Trechos.Any(t => t.SaidaVentilacao == forma) && (!inclinada || Lado(a, 1) > 200)).ToArray();
            if (!variante)
            {
                // Recusada essa variante, o traçado original continua entre as opções.
                Assert.Empty(mesmoLado);
                Assert.Contains(alternativas, a => a.Nome == rede.Nome);
                return;
            }
            var saida = Ligacao(Assert.Single(mesmoLado));
            var alto = saida[0].InicioMm;
            // Coluna mais perto: a chegada fica e a inflexão sobe. Mais longe: a inflexão fica e a chegada sobe menos de 1 DN.
            if (Planta(alto, x, y) < Planta(inflexao, x, y)) Assert.Equal(chegada.Z, saida.Last().FimMm.Z, 6);
            else
            {
                Assert.Equal(inflexao.Z, alto.Z, 6);
                Assert.InRange(saida.Last().FimMm.Z - chegada.Z, 0, dn);
            }
        }

        [Theory]
        [InlineData(null)]  // a coluna termina 2 DN acima da chegada do roteador: não sobra margem para subir a chegada
        [InlineData(true)]  // outra tomada chega à mesma coluna 3 DN acima: não sobra espaçamento
        [InlineData(false)] // a espera reta de outra peça chega 3 DN acima: não é tomada, mas a chegada dela conta
        public void ChegadaQueSobeRespeitaAMargemEOEspacamentoDaColuna(bool? alcaNaSegunda)
        {
            // Coluna 150 mm além da espera inclinada: a diagonal do tê do lado da alça subiria a chegada em 0,13 mm.
            bool duasEsperas = alcaNaSegunda.HasValue;
            var coluna = new ColunaVentilacao(43, new Ponto(-240, 320, -1200), duasEsperas ? 4700 : 1500, 100);
            var segunda = alcaNaSegunda == null ? Array.Empty<TrechoSanitario>()
                : alcaNaSegunda.Value ? RamalComAlca(3000, 2, true) : new[] { Espera(2, 2850, 200, 650) };
            var rede = Rede(RamalComAlca(0, 1, true).Concat(segunda).ToArray());
            var encaminhada = EncaminhamentoVentilacao.Propor(rede, 1000, new[] { coluna });
            Assert.Equal(duasEsperas ? new[] { 1300d, 1600d } : new[] { 1300d },
                Entradas(rede, encaminhada, coluna).Select(t => t.FimMm.Z).OrderBy(z => z));
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, new[] { coluna });
            Assert.DoesNotContain(alternativas, a => Lado(a, 1) > 200 &&
                a.Trechos.Any(t => t.SaidaVentilacao == SaidaDeVentilacao.TeInclinadoComJoelho45));
            Assert.Contains(alternativas, a => a.Nome == rede.Nome);
            foreach (var alt in alternativas)
            {
                var cotas = alt.Trechos.Where(t => t.FimMm.X == coluna.BaseMm.X && t.FimMm.Y == coluna.BaseMm.Y)
                    .Select(t => t.FimMm.Z).OrderBy(z => z).ToArray();
                Assert.Equal(duasEsperas ? 2 : 1, cotas.Length);
                Assert.True(cotas.Last() <= coluna.TopoMm - 2 * coluna.DnMm + Medida.Epsilon);
                for (int i = 1; i < cotas.Length; i++) Assert.True(cotas[i] - cotas[i - 1] >= 3 * coluna.DnMm - Medida.Epsilon);
            }
        }

        [Fact]
        public void ColunaEmDoisTubosNoMesmoPrumoSoConfereAsChegadasDoTuboReceptor()
        {
            // A coluna da alça que alterna as saídas, partida em dois tubos como o add-in a lê (um por tubo vertical). O de
            // baixo (41) termina em 1200, abaixo da faixa de encaixe, e o roteador liga a espera ao de cima (42) em 1500.
            // O de baixo é só obstáculo: a chegada ao 42 não conta para a margem do topo do 41.
            var colunas = new[] { new ColunaVentilacao(41, new Ponto(2100, 1700, -1200), 1200, 100),
                new ColunaVentilacao(42, new Ponto(2100, 1700, 1300), 4700, 100) };
            var rede = Rede(RamalComAlca(0, 1, true));
            var chegada = Assert.Single(Entradas(rede, EncaminhamentoVentilacao.Propor(rede, 1000, colunas), colunas[1])).FimMm;
            Assert.Equal(1500, chegada.Z, 6);
            var alternativas = EncaminhamentoVentilacao.ProporComSaidas(rede, 1000, colunas);
            // As duas saídas, com o tê do lado da alça no lugar do traçado original, e a mesma chegada ao tubo de cima.
            Assert.Equal(new[] { SaidaDeVentilacao.PeloTopo, SaidaDeVentilacao.TeInclinadoComJoelho45 },
                alternativas.Select(a => a.Trechos.First(t => t.Tipo == TipoTrechoSanitario.Ventilacao).SaidaVentilacao));
            Assert.True(Lado(alternativas[1], 1) > 200);
            Assert.All(alternativas, a => Assert.Equal(chegada, a.Trechos.Last(t => t.Tipo == TipoTrechoSanitario.Ventilacao).FimMm));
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

        // Os seis metros são os do guia (docs/ONE-CLICK-MODELLING.md) e os da pendência que a tela mostra.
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
                if (distancia < 100 || distancia > 6000)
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
