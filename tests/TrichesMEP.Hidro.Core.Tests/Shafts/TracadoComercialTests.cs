using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using static TrichesMEP.Hidro.Core.Shafts.TracadoComercial;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class TracadoComercialTests
    {
        private static readonly Ponto Face = new Ponto(0, 1, 0);
        private const double Cota = 11700;

        private static EixoDoDesvio Original(double percentual = 1, params Ponto[] pontos)
        {
            var rede = RedeDaPrumada.Esgoto;
            if (pontos.Length == 0) pontos = new[] { new Ponto(0, 0, Cota), new Ponto(1500, 0, Cota - 18 * percentual),
                new Ponto(2200, 700, Cota - 30 * percentual) };
            var entrada = new PrumadaDeEntrada("Tubo", rede, pontos[0], 100, 101.6, percentual);
            var rota = new Rota(pontos, pontos.Zip(pontos.Skip(1), Distancia).Sum(), 10, Array.Empty<string>(), Array.Empty<string>());
            var shaft = new LocalDeShaft(pontos.Last(), Face, new DimensoesDoShaft(750, 120), "Parede", 0, false);
            var tubo = new TuboDaDescida(rede, 100, 101.6, shaft.Centro);
            var descida = new DescidaReta(PredioEmTorre.Padrao().Caminho(), SituacaoDaDescida.ChegaAoFim, 4,
                null, null, Array.Empty<ObstaculoDaDescida>(), new[] { tubo }, -1, Array.Empty<TuboPedido>(), 750);
            var local = new LocalAnalisado(shaft, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                new[] { rota }, null, Array.Empty<string>(), 1, descida);
            return Assert.Single(SimulacaoDoDesvio.De(local, new[] { entrada }).Eixos);
        }

        private static double Distancia(Ponto a, Ponto b) =>
            Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

        private static void Conferir(IReadOnlyList<Ponto> p, double minima)
        {
            for (int i = 1; i < p.Count; i++)
            {
                var a = p[i - 1];
                var b = p[i];
                double d = Distancia(a, b);
                Assert.True(d > 0 && a.Z - b.Z >= minima * d / 100 - 1e-8);
                if (i == p.Count - 1) continue;
                var c = p[i + 1];
                double produto = (b.X - a.X) * (c.X - b.X) + (b.Y - a.Y) * (c.Y - b.Y) + (b.Z - a.Z) * (c.Z - b.Z);
                double ab = Math.Sqrt(d * d + Math.Pow(b.Z - a.Z, 2));
                double bc = Math.Sqrt(Math.Pow(Distancia(b, c), 2) + Math.Pow(c.Z - b.Z, 2));
                Assert.InRange(Math.Acos(produto / (ab * bc)) * 180 / Math.PI, 44.99999, 45.00001);
            }
        }

        // A chegada fica 100 mm abaixo em 2,2 m. Conservar essa cota pediria uma queda de mais de 4%, e a de um grau é de 1,75%.
        [Theory]
        [InlineData(0)]
        [InlineData(500)]
        public void AQuedaNaoPassaDeUmGrauParaAlcancarACotaDaChegada(int recuo)
        {
            Ponto inicio = new Ponto(0, 0, Cota), fim = new Ponto(2200, 700, Cota - 100);
            var opcoes = Opcoes(Original(1, inicio, new Ponto(1500, 0, Cota - 60), fim), inicio, fim, Face, Cota, recuo).ToList();
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes, p => Assert.All(p.Zip(p.Skip(1), (a, b) => (a.Z - b.Z) / Distancia(a, b)),
                queda => Assert.InRange(queda, 0.01 - 1e-9, Math.Tan(Math.PI / 180))));
        }

        [Fact]
        public void ContornaObstaculoComMultiplasCurvasDeQuarentaECincoExatosNoEspaco()
        {
            var inicio = new Ponto(0, 0, Cota);
            var fim = new Ponto(4200, 0, Cota - 60);
            var eixo = Original(1, inicio, new Ponto(1000, 1000, Cota - 16), new Ponto(2700, 1000, Cota - 38),
                new Ponto(3700, 0, Cota - 54), fim);
            var pilar = PredioEmTorre.Regiao(1400, -300, 2300, 700);
            foreach (int recuo in new[] { 0, 500 })
            {
                var opcoes = Opcoes(eixo, inicio, fim, Face, Cota, recuo)
                    .Where(p => p.Count >= 5 && p.Zip(p.Skip(1), (a, b) => !pilar.Cobre(a, b, 60)).All(livre => livre)).ToList();
                Assert.NotEmpty(opcoes);
                Assert.Contains(opcoes, p => Math.Abs(p.Last().Z - fim.Z) < 1e-6);
                Assert.All(opcoes, p =>
                {
                    Conferir(p, 1);
                    Assert.Equal(inicio, p.First());
                    Assert.Equal(fim.X, p.Last().X, 7);
                    Assert.Equal(fim.Y, p.Last().Y, 7);
                    Assert.All(p.Zip(p.Skip(1), Distancia), d => Assert.True(d >= 120 - 1e-6));
                    if (recuo == 0) return;
                    Assert.Equal(fim.X - recuo, p[p.Count - 2].X, 7);
                    Assert.Equal(fim.Y, p[p.Count - 2].Y, 7);
                });
            }
        }

        [Fact]
        public void ContornaObstaculoComRecuoMesmoQuandoChegadaOriginalJaSegueANormal()
        {
            var obstaculo = PredioEmTorre.Regiao(400, -700, 1400, 750);
            var grade = new[] { new Ponto(0, 1000, Cota), new Ponto(50, 1050, Cota - 1),
                new Ponto(1250, 1050, Cota - 13), new Ponto(2550, -250, Cota - 32),
                new Ponto(2550, -550, Cota - 35), new Ponto(2539, -600, Cota - 36) };
            var separadas = ConferirContornos(grade, obstaculo, 400);
            Assert.All(separadas, p => Assert.Equal(400, UltimaPerna(p), 6));

            var fundidas = ConferirContornos(grade, obstaculo, 300);
            Assert.Contains(fundidas, p => UltimaPerna(p) > 300 + 1e-6);

            // Com mais 50 mm de espaço, a chegada de 312,21 mm também passa na conferência de obstáculos.
            var mistas = ConferirContornos(grade, PredioEmTorre.Regiao(400, -700, 1400, 700), 300);
            Assert.Contains(mistas, p => Math.Abs(UltimaPerna(p) - 300) < 1e-6);
            var curta = mistas.First(p => Math.Abs(UltimaPerna(p) - 312.21) < 0.01);
            Assert.Null(ConferenciaComercial(Transicao(grade, obstaculo))(curta));
        }

        [Fact]
        public void ContornoEmUFundeRecuoSemInserirVerticeColinear()
        {
            var grade = new[] { new Ponto(0, 0, Cota), new Ponto(0, 1200, Cota - 12),
                new Ponto(3600, 1200, Cota - 48), new Ponto(3600, 0, Cota - 60) };
            var livres = ConferirContornos(grade, PredioEmTorre.Regiao(300, -300, 3300, 950), 400);
            Assert.All(livres, p => Assert.Equal(6, p.Count));
            Assert.Contains(livres, p => UltimaPerna(p) > 400);
        }

        [Fact]
        public void BolsaDaCurvaAtingeParedeMesmoComOEixoETuboLivres()
        {
            var reta = new[] { new Ponto(0, 1000, Cota), new Ponto(2000, 1000, Cota - 20) };
            var parede = PredioEmTorre.Regiao(40, 1055, 65, 1100);
            var opcao = Transicao(reta, parede);
            Assert.False(parede.Cobre(reta[0], reta[1], 101.6 / 2));
            Assert.Equal(1, TravessiasDoDesvio.Conferir(opcao).CurvasEmParede);
            Assert.Null(ConferenciaComercial(opcao)(reta));
        }

        // Joelhos DN 100 do centro à face da bolsa: 82,7 mm no de 45° e 109,8 mm no de 90°, que fica nas pontas.
        [Theory]
        [InlineData(1, 192, false)]
        [InlineData(1, 193, true)]
        [InlineData(2, 165, false)]
        [InlineData(2, 166, true)]
        [InlineData(3, 192, false)]
        [InlineData(3, 193, true)]
        public void CadaPernaPrecisaCaberAsDuasPecasInteiras(int curta, double mm, bool cabe)
        {
            var pontos = new List<Ponto> { new Ponto(0, 1000, Cota) };
            for (int i = 1; i <= 3; i++)
            {
                double perna = i == curta ? mm : 900, lado = i == 2 ? Math.Sqrt(0.5) : 0;
                var a = pontos.Last();
                pontos.Add(new Ponto(a.X + perna * (i == 2 ? lado : 1), a.Y + perna * lado, a.Z - perna / 100));
            }
            var rota = ConferenciaComercial(Transicao(pontos, PredioEmTorre.Regiao(4000, -1000, 4200, -800)))(pontos);
            Assert.Equal(cabe, rota != null);
        }

        [Theory]
        [InlineData(219, false)]
        [InlineData(220, true)]
        public void UmaRetaUnicaPrecisaCaberOsDoisJoelhosDasPrumadas(double mm, bool cabe)
        {
            var pontos = new[] { new Ponto(0, 1000, Cota), new Ponto(mm, 1000, Cota - mm / 100) };
            var rota = ConferenciaComercial(Transicao(pontos, PredioEmTorre.Regiao(4000, -1000, 4200, -800)))(pontos);
            Assert.Equal(cabe, rota != null);
        }

        private static double UltimaPerna(IReadOnlyList<Ponto> p) => Distancia(p[p.Count - 2], p.Last());

        private static List<IReadOnlyList<Ponto>> ConferirContornos(Ponto[] grade, RegiaoEmPlanta obstaculo, double recuo)
        {
            var inicial = Transicao(grade, obstaculo);
            var conferir = ConferenciaComercial(inicial);
            var origem = grade.First();
            var destino = grade.Last();
            var eixo = Assert.Single(inicial.Simulacao.Eixos);
            var face = inicial.Local.Local.Direcao;
            var livres = new List<IReadOnlyList<Ponto>>();
            var geradas = Opcoes(eixo, origem, destino, face, Cota, recuo).ToList();
            foreach (var p in geradas)
            {
                var rota = conferir(p);
                if (rota == null) continue;
                Conferir(p, 1);
                Assert.Equal(origem, p.First());
                Assert.Equal(destino.X, p.Last().X, 7);
                Assert.Equal(destino.Y, p.Last().Y, 7);
                Assert.Equal(destino.X, p[p.Count - 2].X, 7);
                Assert.True(p[p.Count - 2].Y >= destino.Y + recuo - 1e-6);
                // Só a primeira e a última perna têm o joelho de 90° da prumada, com 27,1 mm a mais que o de 45°.
                for (int i = 1; i < p.Count; i++)
                    Assert.True(Distancia(p[i - 1], p[i]) >= 165.4 + (i == 1 ? 27.1 : 0) + (i == p.Count - 1 ? 27.1 : 0) - 1e-6);
                var montada = Transicao(rota.Pontos, obstaculo);
                Assert.False(montada.Simulacao.ComConflito);
                Assert.Equal(0, TravessiasDoDesvio.Conferir(montada).Travessias);
                livres.Add(p);
            }
            Assert.NotEmpty(livres);
            for (int i = 0; i < geradas.Count; i++)
                Assert.DoesNotContain(geradas.Take(i), outra => outra.Count == geradas[i].Count &&
                    outra.Zip(geradas[i], (a, b) => Distancia(a, b) < 1e-6 && Math.Abs(a.Z - b.Z) < 1e-6).All(igual => igual));
            return livres;
        }

        // A região bloqueia a passagem. A parede coincidente permite ainda medir as bolsas nas curvas em 3D.
        private static OpcaoDeTransicao Transicao(IReadOnlyList<Ponto> pontos, RegiaoEmPlanta obstaculo)
        {
            var laje = PredioEmTorre.Elemento(CategoriaDoPrisma.Laje, 1, -1000, -1500, 5000, 3000, -150, 0);
            var parede = new Prisma("Parede 2", CategoriaDoPrisma.ParedeLeve, obstaculo, 0, 2850);
            var caminho = PredioEmTorre.Padrao().So(PredioEmTorre.Tipo3, laje, parede).So("Cobertura", laje)
                .ComAreaSemTubo(obstaculo).Caminho();
            var acima = new PavimentoDaDescida("Cobertura", new PavimentoLido(12000, 15000, Array.Empty<Prisma>()),
                Array.Empty<RegiaoEmPlanta>(), Array.Empty<RegiaoEmPlanta>(), Array.Empty<PecaLida>());
            var torre = new CaminhoDaDescida(acima, new[] { caminho.Analisado }.Concat(caminho.Pavimentos).ToArray(),
                caminho.Saida, caminho.AreasSemTubo);
            var entrada = new PrumadaDeEntrada("Tubo", RedeDaPrumada.Esgoto, pontos[0], 100, 101.6, 1);
            var aparelho = new Aparelho(TipoDeAparelho.Chuveiro, 1, new[] { pontos[0] }, 1, false);
            var lugar = new LugarNoTipo(aparelho.Nome, new[] { aparelho }, 0, false, false, null);
            var rota = new Rota(pontos, pontos.Zip(pontos.Skip(1), Distancia).Sum(), 10, Array.Empty<string>(), Array.Empty<string>());
            return new OpcaoDeTransicao(new[] { Local(pontos[0], true) }, 0, Local(pontos.Last(), false), new[] { entrada }, 80);

            LocalAnalisado Local(Ponto centro, bool partida)
            {
                var shaft = new LocalDeShaft(centro, new Ponto(1, 0, 0), new DimensoesDoShaft(450, 120), "Parede", 0, false);
                var tubo = new TuboDaDescida(entrada.Rede, 100, 101.6, centro);
                var descida = new DescidaReta(partida ? torre : caminho, partida ? SituacaoDaDescida.Para : SituacaoDaDescida.ChegaAoFim,
                    partida ? 1 : 4, partida ? PredioEmTorre.Tipo3 : null, null, Array.Empty<ObstaculoDaDescida>(),
                    new[] { tubo }, -1, Array.Empty<TuboPedido>(), 450);
                return new LocalAnalisado(shaft, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                    partida ? Array.Empty<Rota>() : new[] { rota }, null, Array.Empty<string>(), 1, descida, partida ? lugar : null);
            }
        }

        // O verificador usado pela montagem é interno ao Core.
        private static Func<IReadOnlyList<Ponto>, Rota> ConferenciaComercial(OpcaoDeTransicao opcao)
        {
            var caminho = opcao.Local.Descida.Caminho;
            var piso = caminho.Analisado.Pavimento;
            var alturas = new AlturasDoPavimento(piso, new AlturasInformadas(2500, null, false, false));
            var core = typeof(TracadoComercial);
            Type Tipo(string nome) => core.Assembly.GetType(core.Namespace + "." + nome, true);
            var dados = Activator.CreateInstance(Tipo("ObstaculosDoTubo"), piso, alturas, caminho.AreasSemTubo, 101.6, 80d, 0d);
            const BindingFlags internos = BindingFlags.NonPublic | BindingFlags.Instance;
            var tipo = Tipo("PassagemComercial");
            var teste = Activator.CreateInstance(tipo, internos, null, new[] { opcao, 0, dados }, null);
            return (Func<IReadOnlyList<Ponto>, Rota>)tipo.GetMethod("Conferir", internos)
                .CreateDelegate(typeof(Func<IReadOnlyList<Ponto>, Rota>), teste);
        }

        [Fact]
        public void ApenasDuasPernasLivresNaoRepetemTentativasPorDesvioOuReferenciaAngular()
        {
            var a = new Ponto(0, 1000, Cota);
            var b = new Ponto(2539, -600, Cota - 36);
            var eixo = Original(1, a, new Ponto(1250, 1050, Cota - 13), new Ponto(2550, -550, Cota - 35), b);
            var opcoes = Opcoes(eixo, a, b, new Ponto(1, 0, 0), Cota, 400).ToList();
            Assert.Equal(2, opcoes.Count);
            Assert.All(opcoes, p => Assert.Equal(400, UltimaPerna(p), 6));
            Assert.NotEqual(opcoes[0].Last().Z, opcoes[1].Last().Z, 6);
        }

        [Fact]
        public void RecuoSegueOLadoDoContornoQuandoACordaEParalelaAFace()
        {
            var a = new Ponto(0, 0, Cota);
            var b = new Ponto(0, 4200, Cota - 65);
            foreach (int lado in new[] { -1, 1 })
            {
                var eixo = Original(1, a, new Ponto(lado * 1500, 1500, Cota - 23), new Ponto(lado * 1500, 3200, Cota - 42),
                    new Ponto(lado * 500, 4200, Cota - 58), b);
                var opcoes = Opcoes(eixo, a, b, Face, Cota, 500).ToList();
                Assert.NotEmpty(opcoes);
                Assert.All(opcoes, p =>
                {
                    Conferir(p, 1);
                    Assert.Equal(lado * 500, p[p.Count - 2].X, 7);
                    Assert.Equal(b.Y, p[p.Count - 2].Y, 7);
                });
            }
        }

        [Fact]
        public void FundePontasCurtasEChanfraAsDuasQuinasDoContorno()
        {
            var a = new Ponto(0, 0, Cota);
            var b = new Ponto(3600, 0, Cota - 76);
            var eixo = Original(1, a, new Ponto(40, -40, Cota - 1), new Ponto(0, 1200, Cota - 17),
                new Ponto(3600, 1200, Cota - 58), new Ponto(3600, 80, Cota - 74), b);
            var desvios = Opcoes(eixo, a, b, Face, Cota, 0).Where(p => p.Count == 6).ToList();
            Assert.NotEmpty(desvios);
            Assert.All(desvios, p => Conferir(p, 1));
            Assert.Empty(Opcoes(eixo, a, b, Face, Cota, 110));
        }

        [Fact]
        public void OfereceRetaNaSaidaQuaseAlinhadaESemCurvaFalsaNaPonta()
        {
            var fim = new Ponto(1000, 100, 0);
            var p = Opcoes(Original(), default, fim, Face, Cota - 100, 0).First();
            Assert.Equal(2, p.Count);
            Assert.Equal(new Ponto(0, 0, Cota - 100), p.First());
            Assert.Equal(Cota - 100 - Distancia(default, fim) / 100, p.Last().Z, 7);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2.5)]
        public void GiraQuarentaECincoNoEspacoMesmoComDeclividade(double percentual)
        {
            var opcoes = Opcoes(Original(percentual), default, new Ponto(2100, 750, 0), Face, Cota, 0).ToArray();
            Assert.Equal(0, opcoes.First()[1].Y, 6);
            Assert.Contains(opcoes, p => Math.Abs(Math.Atan2(p[1].Y, p[1].X) * 180 / Math.PI - 3) < 1e-6);
            Assert.Contains(opcoes, p => Math.Abs(p[1].Y - p[1].X) < 1e-6);
            Assert.All(opcoes, p => Conferir(p, percentual));
        }

        [Theory]
        [InlineData(1, 350)]
        [InlineData(-1, 450)]
        public void DuasCurvasEmEsquadroRespeitamORecuoEACotaQuandoHaFolga(int lado, double recuo)
        {
            var eixo = Original();
            var inicio = new Ponto(10, -30, 0);
            var fim = new Ponto(inicio.X + lado * 2500, 770, 0);
            var opcoes = Opcoes(eixo, inicio, fim, Face, Cota, recuo).ToArray();
            Assert.Equal(2, opcoes.Length);
            Assert.Equal(eixo.Pontos.Last().Z, opcoes.Last().Last().Z, 6);
            Assert.All(opcoes, p =>
            {
                Assert.Equal(4, p.Count);
                Assert.Equal(inicio.Y, p[1].Y, 6);
                Assert.Equal(fim.Y, p[2].Y, 6);
                Assert.Equal(fim.X - lado * recuo, p[2].X, 6);
                Assert.Equal(fim.X, p[3].X, 6);
                Conferir(p, 1);
            });
        }

        [Fact]
        public void SegueANormalDaFaceInclinadaSemExigirVetorUnitario()
        {
            var p = Opcoes(Original(), default, new Ponto(1000, 3000, 0), new Ponto(-4, 3, 0), Cota, 400).First();
            Assert.Equal(760, p[2].X, 6);
            Assert.Equal(2680, p[2].Y, 6);
            Conferir(p, 1);
        }

        [Fact]
        public void RecusaTrechosNulosOuSemEspacoParaVoltarAoEsquadro()
        {
            var eixo = Original();
            Assert.Empty(Opcoes(eixo, default, default, Face, Cota, 0));
            Assert.Empty(Opcoes(eixo, default, new Ponto(1000, 900, 0), Face, Cota, 300));
            Assert.Empty(Opcoes(eixo, default, new Ponto(1000, 0, 0), Face, Cota, 300));
        }
    }
}
