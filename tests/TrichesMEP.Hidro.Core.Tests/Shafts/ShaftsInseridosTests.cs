using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Depois de inserir, a nova análise do tipo mostra cada shaft na linha do aparelho dele.</summary>
    public sealed class ShaftsInseridosTests
    {
        internal const double NivelDoTipoMm = 9000;

        // Dois banheiros iguais, lado a lado.
        private static PredioEmTorre Banheiros => Padrao().Com(Tipo3, Parede(50, 4000, 0, 5900, 150),
            Parede(51, 4000, 2550, 5900, 2700), Parede(52, 4000, 150, 4150, 2550), Parede(53, 5750, 150, 5900, 2550));

        // No de baixo, o chuveiro para no Primeiro e a análise troca o lugar dele.
        private static PredioEmTorre Torre => Banheiros.Com(Tipo3, Chuveiro(), Chuveiro(5400, 2450, 10))
            .So(Primeiro, Laje(), Parede(71, 700, 2100, 850, 2700), Parede(72, 5000, 2550, 5900, 2700));

        internal static ShaftExistente NoModelo(ShaftAInserir shaft, SituacaoDoShaft situacao = SituacaoDoShaft.Sugerido,
            double deslocadoMm = 0, double nivelMm = NivelDoTipoMm)
        {
            var d = shaft.Analisado.Local.Direcao;
            return new ShaftExistente(shaft.Codigo, situacao, shaft.Analisado.Local.Retangulo
                .Select(p => new Ponto(p.X + d.X * deslocadoMm, p.Y + d.Y * deslocadoMm, 0)).ToList(),
                IdentidadeDoShaft.Ler(shaft.Identidade?.ToString()), nivelMm);
        }

        internal static IReadOnlyList<ShaftAInserir> Inserir(ResultadoDaAnalise resultado, params LocalAnalisado[] linhas) =>
            ShaftAInserir.Preparar(linhas, Array.Empty<string>(), Array.Empty<ShaftExistente>(), resultado.AlturasDoAnalisado);

        private static LocalAnalisado[] Principais(ResultadoDaAnalise r) => r.Locais.Where(l => !l.Lugar.SegundaLinha).ToArray();

        private static string[] Livres(ResultadoDaAnalise r) =>
            r.Locais.Where(l => l.Verificacao.JaInserido == null).Select(TextoDeShafts.DoLocal).ToArray();

        private static double Distancia(Ponto a, Ponto b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

        internal static void MesmoRetangulo(IReadOnlyList<Ponto> a, IReadOnlyList<Ponto> b) =>
            Assert.All(a, p => Assert.InRange(b.Min(q => Distancia(p, q)), 0, 0.01));

        internal static void MesmoShaft(LocalAnalisado antes, LocalAnalisado depois)
        {
            MesmoRetangulo(antes.Local.Retangulo, depois.Local.Retangulo);
            Assert.Equal(antes.Descida.Situacao, depois.Descida.Situacao);
            Assert.Equal(antes.Descida.Pavimento, depois.Descida.Pavimento);
            Assert.Equal(antes.Descida.Tubos.Select(t => t.Rede), depois.Descida.Tubos.Select(t => t.Rede));
            Assert.All(antes.Descida.Tubos.Zip(depois.Descida.Tubos, (a, b) => Distancia(a.Centro, b.Centro)),
                mm => Assert.InRange(mm, 0, 0.01));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void OInseridoContinuaNaLinhaDoAparelhoNoMesmoLugar(double graus)
        {
            var antes = Analisar(Torre, larguraMm: 400, graus: graus);
            Assert.Contains(antes.Locais, l => l.Lugar.Nome.Contains("evita desvio"));
            var shafts = Inserir(antes, Principais(antes)).Select(s => NoModelo(s)).ToArray();
            for (int vez = 0; vez < 2; vez++)
            {
                var depois = Analisar(Torre.Embaralhado(vez), larguraMm: 400, graus: graus, existentes: shafts);
                Assert.Equal(new[] { "SH-01", "SH-02" }, depois.Locais.Select(l => l.Verificacao.JaInserido));
                Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 2" }, depois.Locais.Select(l => l.Lugar.Nome));
                foreach (var (a, d) in Principais(antes).Zip(depois.Locais, (a, d) => (a, d))) MesmoShaft(a, d);
                Assert.Equal(antes.Avisos, depois.Avisos);
            }
        }

        [Fact]
        public void OEscolhidoNaSegundaLinhaPassaALinhaDoAparelho()
        {
            var clique = new[] { (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0)) };
            var antes = Analisar(Padrao(), clicados: clique);
            var segunda = antes.Locais.Single(l => l.Lugar.SegundaLinha);
            var depois = Analisar(Padrao(), clicados: clique, existentes: new[] { NoModelo(Inserir(antes, segunda).Single()) });
            var linha = Assert.Single(depois.Locais);
            Assert.Equal("SH-01", linha.Verificacao.JaInserido);
            Assert.False(linha.Lugar.SegundaLinha);
            MesmoShaft(segunda, linha);
        }

        [Theory]
        [InlineData(500, SituacaoDoShaft.Sugerido)]
        [InlineData(500, SituacaoDoShaft.Aprovado)]
        [InlineData(-1000, SituacaoDoShaft.Sugerido)]
        public void OMovidoMostraOLugarEmQueEsta(double mm, SituacaoDoShaft situacao)
        {
            var torre = Padrao().Com(Tipo3, Chuveiro());
            var antes = Analisar(torre, larguraMm: 400);
            var shaft = NoModelo(Inserir(antes, antes.Locais[0]).Single(), situacao, mm);
            var linha = Assert.Single(Analisar(torre, larguraMm: 400, existentes: new[] { shaft }).Locais);
            Assert.Equal("SH-01", linha.Verificacao.JaInserido);
            MesmoRetangulo(shaft.Retangulo, linha.Local.Retangulo);
            Assert.Equal(antes.Locais[0].Descida.Tubos.Count, linha.Descida.Tubos.Count);
        }

        [Fact]
        public void ODescartadoNaoContaEOLugarVoltaLivre()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro());
            var antes = Analisar(torre, larguraMm: 400);
            var shaft = NoModelo(Inserir(antes, antes.Locais[0]).Single(), SituacaoDoShaft.Descartado);
            var depois = Analisar(torre, larguraMm: 400, existentes: new[] { shaft });
            Assert.Equal(Livres(antes), Livres(depois));
        }

        [Fact]
        public void OShaftDeDoisAparelhosMovidoContinuaNaMesmaLinha()
        {
            var cliques = new[] { (TipoDeAparelho.Pia, new Ponto(1300, 2400, 0)), (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0)) };
            var antes = Analisar(Padrao(), clicados: cliques);
            var shaft = NoModelo(Inserir(antes, antes.Locais[0]).Single(), deslocadoMm: -900);
            var linha = Assert.Single(Analisar(Padrao(), clicados: cliques, existentes: new[] { shaft }).Locais);
            Assert.Equal("Pia 1 e Serviço 1", linha.Lugar.Nome);
            Assert.Equal("SH-01", linha.Verificacao.JaInserido);
            Assert.Equal(antes.Locais[0].Descida.Tubos.Select(t => t.Rede), linha.Descida.Tubos.Select(t => t.Rede));
            Assert.Empty(linha.Avisos);
        }

        [Fact]
        public void QuemCaiEmCimaDoShaftDeOutroDivideALinhaComAviso()
        {
            (TipoDeAparelho, Ponto) pia = (TipoDeAparelho.Pia, new Ponto(1300, 2400, 0)),
                servico = (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0));
            var antes = Analisar(Padrao(), clicados: new[] { servico });
            var shaft = NoModelo(Inserir(antes, antes.Locais[0]).Single());
            var depois = Analisar(Padrao(), clicados: new[] { pia, servico }, existentes: new[] { shaft });
            var linha = depois.Locais[0];
            Assert.Equal("Serviço 1 e Pia 1", linha.Lugar.Nome);
            Assert.Equal("SH-01", linha.Verificacao.JaInserido);
            MesmoRetangulo(shaft.Retangulo, linha.Local.Retangulo);
            Assert.Contains("SH-01 foi inserido só para Serviço 1. Confira se ele comporta também Pia 1.", linha.Avisos);
        }

        [Fact]
        public void OAparelhoSemShaftForaDoLugarDoGrupoContinuaLivre()
        {
            var antes = Analisar(Torre, larguraMm: 400);
            var shaft = NoModelo(Inserir(antes, Principais(antes)[0]).Single());
            var depois = Analisar(Torre, larguraMm: 400, existentes: new[] { shaft });
            Assert.Equal(Livres(antes).Where(n => n.Contains("Chuveiro 2")), Livres(depois));
        }

        [Theory]
        [InlineData(250, true)]
        [InlineData(400, false)]
        public void OAparelhoQueMudouNaArquiteturaNaoSomeCalado(double mm, bool achado)
        {
            var antes = Analisar(Padrao().Com(Tipo3, Chuveiro()), larguraMm: 400);
            var shaft = NoModelo(Inserir(antes, antes.Locais[0]).Single());
            var depois = Analisar(Padrao().Com(Tipo3, Chuveiro(1400 - mm)), larguraMm: 400, existentes: new[] { shaft });
            string aviso = depois.Avisos.SingleOrDefault(a => a.StartsWith("O aparelho de SH-01 (chuveiro) não foi encontrado"));
            Assert.Equal(achado, aviso == null);
            if (achado) Assert.Empty(Livres(depois));
        }

        [Theory]
        [InlineData(900, 2)]
        [InlineData(900, 5)]
        [InlineData(1000, 5)]
        public void OBoxDeCantoQueAndaPoucoContinuaComOShaft(double ladoMm, double andaMm)
        {
            var antes = Analisar(Padrao().Com(Tipo3, BoxNoCanto(ladoMm)), larguraMm: 400);
            var shaft = NoModelo(Inserir(antes, antes.Locais[0]).Single(), deslocadoMm: -600);
            var depois = Analisar(Padrao().Com(Tipo3, BoxNoCanto(ladoMm, andaMm)), larguraMm: 400, existentes: new[] { shaft });
            Assert.Equal("SH-01", Assert.Single(depois.Locais).Verificacao.JaInserido);
            Assert.DoesNotContain(depois.Avisos, a => a.Contains("SH-01"));
        }

        [Theory]
        [InlineData(TipoDePeca.Tanque)]
        [InlineData(TipoDePeca.Lavadora)]
        public void OServicoQueGanhaOuPerdeUmTanqueContinuaComOShaft(TipoDePeca primeira)
        {
            PecaLida Servico(TipoDePeca tipo, double x) => new PecaLida(tipo, Regiao(x - 250, 2050, x + 250, 2550), 0, 900, $"{tipo} (ARQ)");
            var uma = Padrao().Com(Tipo3, Servico(primeira, 1400));
            var duas = uma.Com(Tipo3, Servico(TipoDePeca.Tanque, 700));
            foreach (var (de, para) in new[] { (uma, duas), (duas, uma) })
            {
                var antes = Analisar(de, larguraMm: 400);
                var shaft = NoModelo(Inserir(antes, antes.Locais[0]).Single(), deslocadoMm: -500);
                var depois = Analisar(para, larguraMm: 400, existentes: new[] { shaft });
                Assert.Equal("SH-01", Assert.Single(depois.Locais).Verificacao.JaInserido);
                Assert.DoesNotContain(depois.Avisos, a => a.Contains("SH-01"));
            }
        }

        [Fact]
        public void OServicoQueUmaParedeDivideContinuaComOShaftNasDuasPartes()
        {
            PecaLida Tanque(double x) => new PecaLida(TipoDePeca.Tanque, Regiao(x - 200, 2150, x + 200, 2550), 0, 900, "Tanque (ARQ)");
            var tanques = Padrao().Com(Tipo3, Tanque(450), Tanque(1450));
            var antes = Analisar(tanques, larguraMm: 400);
            var shaft = NoModelo(Inserir(antes, antes.Locais[0]).Single());
            var depois = Analisar(tanques.Com(Tipo3, Parede(60, 900, 150, 1000, 2550)), larguraMm: 400, existentes: new[] { shaft });
            var linha = Assert.Single(depois.Locais);
            Assert.Equal("Serviço 1 e Serviço 2", linha.Lugar.Nome);
            Assert.Equal("SH-01", linha.Verificacao.JaInserido);
        }

        [Fact]
        public void OCliqueSobreUmaPecaValeTambemQuandoSoAPecaVolta()
        {
            var torre = Padrao().Com(Tipo3, BoxNoCanto(900, 20));
            var clique = new[] { (TipoDeAparelho.Chuveiro, new Ponto(1700, 2000, 0)) };
            var antes = Analisar(torre, larguraMm: 400, clicados: clique);
            var shaft = NoModelo(Inserir(antes, antes.Locais[0]).Single(), deslocadoMm: -600);
            foreach (var cliques in new[] { null, clique })
                Assert.Equal("SH-01", Assert.Single(Analisar(torre, larguraMm: 400, clicados: cliques, existentes: new[] { shaft })
                    .Locais).Verificacao.JaInserido);
        }

        [Fact]
        public void ACopiaEmOutroAndarNaoAtendeOsAparelhosDoOriginal()
        {
            var antes = Analisar(Padrao().Com(Tipo3, Chuveiro()), larguraMm: 400);
            var shaft = Inserir(antes, antes.Locais[0]).Single();
            Assert.Null(NoModelo(shaft, nivelMm: NivelDoTipoMm + 3000).Identidade);
            Assert.NotNull(NoModelo(shaft, nivelMm: NivelDoTipoMm + 1000).Identidade);
        }

        // A cópia leva o código e os aparelhos do original. O segundo banheiro fica 4 m ao lado do primeiro.
        [Theory]
        [InlineData(SituacaoDoShaft.Sugerido, SituacaoDoShaft.Sugerido, "SH-01", 0)]
        [InlineData(SituacaoDoShaft.Sugerido, SituacaoDoShaft.Aprovado, "SH-01", 0)]
        [InlineData(SituacaoDoShaft.Sugerido, SituacaoDoShaft.Aprovado, "SH-02", -100)]
        [InlineData(SituacaoDoShaft.Aprovado, SituacaoDoShaft.Sugerido, "SH-00", 0)]
        public void ACopiaNoBanheiroVizinhoEDoAparelhoDele(SituacaoDoShaft doOriginal, SituacaoDoShaft daCopia, string codigo,
            double originalMovidoMm)
        {
            foreach (var torre in new[] { Torre, Torre.So(Primeiro, Laje()) })
            {
                var antes = Analisar(torre, larguraMm: 400);
                var original = NoModelo(Inserir(antes, Principais(antes)[0]).Single(), doOriginal, originalMovidoMm);
                var copia = new ShaftExistente(codigo, daCopia, original.Retangulo.Select(p => new Ponto(p.X + 4000, p.Y, 0)).ToList(),
                    original.Identidade, NivelDoTipoMm);
                foreach (var existentes in new[] { new[] { original, copia }, new[] { copia, original } })
                {
                    var depois = Analisar(torre, larguraMm: 400, existentes: existentes);
                    Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 2" }, depois.Locais.Select(l => l.Lugar.Nome));
                    Assert.Equal(new[] { "SH-01", codigo }, depois.Locais.Select(l => l.Verificacao.JaInserido));
                    MesmoRetangulo(original.Retangulo, depois.Locais[0].Local.Retangulo);
                    MesmoRetangulo(copia.Retangulo, depois.Locais[1].Local.Retangulo);
                    Assert.DoesNotContain(depois.Avisos, a => a.Contains("SH-0"));
                }
            }
        }

        [Fact]
        public void ACopiaDoShaftDeDoisAparelhosAtendeOsDoisDoVizinho()
        {
            var cliques = new[] { (TipoDeAparelho.Pia, new Ponto(1300, 2400, 0)), (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0)),
                (TipoDeAparelho.Pia, new Ponto(5300, 2400, 0)), (TipoDeAparelho.Servico, new Ponto(5600, 2400, 0)) };
            var antes = Analisar(Banheiros, clicados: cliques);
            var linha = antes.Locais.Single(l => l.Lugar.Nome == "Pia 1 e Serviço 1");
            var original = NoModelo(Inserir(antes, linha).Single());
            var copia = new ShaftExistente("SH-02", SituacaoDoShaft.Aprovado,
                original.Retangulo.Select(p => new Ponto(p.X + 4000, p.Y, 0)).ToList(), original.Identidade, NivelDoTipoMm);
            var depois = Analisar(Banheiros, clicados: cliques, existentes: new[] { original, copia });
            Assert.Equal("SH-01", depois.Locais.Single(l => l.Lugar.Nome == "Pia 1 e Serviço 1").Verificacao.JaInserido);
            Assert.Equal("SH-02", depois.Locais.Single(l => l.Lugar.Nome == "Pia 2 e Serviço 2").Verificacao.JaInserido);
            Assert.DoesNotContain(depois.Avisos, a => a.Contains("SH-0"));
        }

        [Fact]
        public void OLevadoParaTrasDaParedeContinuaDoAparelhoMaisPerto()
        {
            // No cômodo do outro lado da parede há uma pia, mais longe do shaft que o chuveiro.
            var torre = Padrao().Com(Tipo3, Chuveiro()).Com(Tipo3, Parede(50, 1900, 0, 4900, 150), Parede(51, 1900, 2550, 4900, 2700),
                Parede(52, 4900, 0, 5050, 2700));
            var pia = new[] { (TipoDeAparelho.Pia, new Ponto(3800, 2000, 0)) };
            var antes = Analisar(torre, larguraMm: 400, clicados: pia);
            var shaft = NoModelo(Inserir(antes, antes.Locais.First(l => l.Lugar.Nome == "Chuveiro 1")).Single());
            var atras = new ShaftExistente("SH-02", SituacaoDoShaft.Sugerido,
                shaft.Retangulo.Select(p => new Ponto(p.X + 650, p.Y, 0)).ToList(), shaft.Identidade, NivelDoTipoMm);
            var depois = Analisar(torre, larguraMm: 400, clicados: pia, existentes: new[] { shaft, atras });
            Assert.Contains(depois.Avisos, a => a.StartsWith("Chuveiro 1 tem mais de um shaft no modelo: SH-01 e SH-02."));
        }

        [Fact]
        public void ACopiaEmCimaDoShaftDoVizinhoAvisaOVizinho()
        {
            var antes = Analisar(Torre, larguraMm: 400);
            var shafts = Inserir(antes, Principais(antes)).Select(s => NoModelo(s)).ToArray();
            var copia = new ShaftExistente("SH-03", SituacaoDoShaft.Sugerido, shafts[1].Retangulo, shafts[0].Identidade, NivelDoTipoMm);
            var depois = Analisar(Torre, larguraMm: 400, existentes: shafts.Append(copia).ToArray());
            Assert.Equal(new[] { "SH-01", "SH-02" }, depois.Locais.Select(l => l.Verificacao.JaInserido));
            Assert.Contains(depois.Avisos, a => a.StartsWith("Chuveiro 2 tem mais de um shaft no modelo: SH-02 e SH-03."));
        }

        [Fact]
        public void DoisShaftsDoMesmoAparelhoDizemOsDoisCodigos()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro());
            var antes = Analisar(torre, larguraMm: 400);
            var shaft = Inserir(antes, antes.Locais[0]).Single();
            var copia = new ShaftExistente("SH-02", SituacaoDoShaft.Aprovado, NoModelo(shaft, deslocadoMm: -900).Retangulo,
                shaft.Identidade, NivelDoTipoMm);
            var depois = Analisar(torre, larguraMm: 400, existentes: new[] { NoModelo(shaft), copia });
            Assert.Equal("SH-02", Assert.Single(depois.Locais).Verificacao.JaInserido);
            Assert.Contains("Chuveiro 1 tem mais de um shaft no modelo: SH-02 e SH-01. Fique com um só e marque o que sobra como Descartado.",
                depois.Avisos);
        }

        [Fact]
        public void ACopiaComOMesmoCodigoDizTambemOId()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro());
            var antes = Analisar(torre, larguraMm: 400);
            var shaft = Inserir(antes, antes.Locais[0]).Single();
            ShaftExistente Copia(string id, double deslocadoMm) => new ShaftExistente("SH-01", SituacaoDoShaft.Sugerido,
                NoModelo(shaft, deslocadoMm: deslocadoMm).Retangulo, shaft.Identidade, NivelDoTipoMm, id);
            var depois = Analisar(torre, larguraMm: 400, existentes: new[] { Copia("345", 0), Copia("512", -900) });
            Assert.Contains("Chuveiro 1 tem mais de um shaft no modelo: SH-01 (id 345) e SH-01 (id 512). " +
                "Fique com um só e marque o que sobra como Descartado.", depois.Avisos);
        }

        [Fact]
        public void OEstreitadoNoRevitMostraOsTubosQueNaoCabem()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro());
            var antes = Analisar(torre, larguraMm: 400);
            var shaft = Inserir(antes, antes.Locais[0]).Single();
            foreach (double larguraMm in new[] { 200.0, 60 })
            {
                var local = shaft.Analisado.Local;
                var estreito = new LocalDeShaft(local.Centro, local.Direcao, new DimensoesDoShaft(larguraMm, 120), null, -1, false);
                var linha = Assert.Single(Analisar(torre, larguraMm: 400, existentes: new[]
                    { new ShaftExistente("SH-01", SituacaoDoShaft.Sugerido, estreito.Retangulo, shaft.Identidade, NivelDoTipoMm) }).Locais);
                Assert.Equal("SH-01", linha.Verificacao.JaInserido);
                Assert.NotEmpty(linha.Descida.DeFora);
            }
        }

        [Fact]
        public void MeuPontoNaoEDeAparelhoNenhumESegueASobreposicao()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro());
            var meu = new Ponto(400, 2400, 0);
            var antes = Analisar(torre, larguraMm: 400, meus: new[] { meu });
            var shaft = Inserir(antes, antes.Locais.Single(l => l.Local.DoUsuario)).Single();
            Assert.Null(shaft.Identidade);
            var depois = Analisar(torre, larguraMm: 400, meus: new[] { meu }, existentes: new[] { NoModelo(shaft) });
            Assert.Equal("SH-01", depois.Locais.Single(l => l.Local.DoUsuario).Verificacao.JaInserido);
            Assert.Null(depois.Locais[0].Verificacao.JaInserido);
        }
    }
}
