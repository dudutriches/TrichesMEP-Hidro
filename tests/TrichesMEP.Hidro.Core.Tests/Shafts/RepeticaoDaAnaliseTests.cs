using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Analisar de novo na mesma janela. O Chuveiro 1 desce com o Serviço 1, um atrás do outro: até a única parede, um tubo teria
    /// de dar a volta no outro, e o Chuveiro 2 fica com o lugar. Só a resposta de quem passaria sem as outras origens diz a causa certa.
    /// </summary>
    public sealed class RepeticaoDaAnaliseTests
    {
        private const string LugarDoVizinho = "Chuveiro 1 e Serviço 1. Tipo 2 · O lugar que serve foi usado na proposta de Chuveiro 2.",
            TubosSeCruzam = "Chuveiro 1 e Serviço 1. Tipo 2 · Os tubos desta origem se cruzam em todas as posições que chegam à saída.";
        private static readonly RegiaoEmPlanta Lugar = Regiao(50, 650, 403, 770);
        private static readonly CaminhoDaDescida Caminho = Torre();

        private static CaminhoDaDescida Torre(params Prisma[] aMais)
        {
            Prisma Parede(int id, double x0, double y0, double x1, double y1) =>
                Elemento(CategoriaDoPrisma.ParedeLeve, id, x0, y0, x1, y1, 0, 2850);
            var elementos = aMais.Append(Laje()).Append(Parede(22, 50, 500, 403.2, 650)).ToArray();
            return Padrao()
                .Com(Tipo3, Parede(31, 3000, 0, 4900, 150), Parede(32, 3000, 2550, 4900, 2700), Parede(33, 3000, 150, 3150, 2550),
                    Parede(34, 4750, 150, 4900, 2550))
                .Com(Tipo3, Peca(TipoDePeca.Chuveiro, 150, 2250, 350, 2450, 90), Peca(TipoDePeca.Tanque, 150, 1900, 350, 2100, 91),
                    Peca(TipoDePeca.Chuveiro, 4300, 2350, 4500, 2550, 92))
                .So(Tipo2, elementos).Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1300, 4900, 2700, -500, 0))
                .So(Primeiro, elementos).ComAreaSemShaft(Tipo2, Regiao(-100, 300, 1000, 490)).Caminho(Primeiro);
        }

        private static ResultadoDaAnalise Planejar(SessaoDeTransicoes sessao, CaminhoDaDescida caminho = null, double peDireitoMm = 2500,
            double curvaMm = 80, double? declividade = null, int tubosDePluvial = 0, int indice = 0, ShaftExistente reserva = null,
            Ponto[] meusPontos = null, IProgress<double> progresso = null, CancellationToken cancelar = default)
        {
            caminho ??= Caminho;
            var pedido = new PedidoPorAparelho(caminho, Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, tubosDePluvial,
                Array.Empty<ShaftExistente>(), meusPontos ?? Array.Empty<Ponto>(), new AlturasInformadas(peDireitoMm, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            return sessao.Planejar(pedido, caminho.Pavimentos.Select((_, i) => (IReadOnlyList<ShaftExistente>)(i == indice && reserva != null
                ? new[] { reserva } : Array.Empty<ShaftExistente>())).ToArray(), declividade, curvaMm, progresso, cancelar);
        }

        private static ShaftExistente Aprovado(RegiaoEmPlanta lugar) => new ShaftExistente("SH-09", SituacaoDoShaft.Aprovado, lugar.Contorno);

        private static ResultadoDaAnalise Com(string mudanca, SessaoDeTransicoes sessao) => mudanca switch
        {
            "nada" => Planejar(sessao),
            "Meu ponto" => Planejar(sessao, meusPontos: new[] { new Ponto(4400, 1500, 0) }),
            "obstáculo" => Planejar(sessao, Torre(Elemento(CategoriaDoPrisma.Pilar, 70, -400, 1400, 80, 1700, 0, 2850))),
            "área sem tubo" => Planejar(sessao, new CaminhoDaDescida(Caminho.Analisado, Caminho.Pavimentos, Caminho.Saida,
                Caminho.AreasSemTubo.Append(Regiao(4200, 2900, 4400, 3000)).ToList())),
            "tubo a mais" => Planejar(sessao, tubosDePluvial: 1),
            "declividade" => Planejar(sessao, declividade: 2),
            "curva" => Planejar(sessao, curvaMm: 200),
            "pé-direito" => Planejar(sessao, peDireitoMm: 2800),
            "aprovada no andar" => Planejar(sessao, reserva: Aprovado(Lugar)),
            "aprovada abaixo" => Planejar(sessao, indice: 1, reserva: Aprovado(Lugar)),
            "aprovada longe" => Planejar(sessao, indice: 1, reserva: Aprovado(Regiao(5000, 5000, 5400, 5200))),
            _ => throw new ArgumentOutOfRangeException(nameof(mudanca))
        };

        private static string[] Textos(ResultadoDaAnalise r) => r.Plano.Pendencias.Concat(r.Plano.Escolhidas.Select(o => o.Descricao))
            .Append(r.Plano.Resumo).ToArray();

        // As grades do andar inteiro que a análise e o refinamento dela montaram: em uma torre real, são o que mais demora.
        private static object Campo(object de, string nome) => (de.GetType().GetField(nome, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(de.GetType().Name, nome)).GetValue(de);

        private static object Andar(ResultadoDaAnalise r) => Campo(Campo(r.Refinar(null, default), "_rodada"), "_grades");

        private static int GradesDoAndar(ResultadoDaAnalise r) => ((ICollection)Campo(Andar(r), "_grades")).Count;

        // A busca das alternativas pede as grades inteiras do plano para recortar em torno dos desvios escolhidos.
        [Theory]
        [InlineData("nada", true)]
        [InlineData("obstáculo", false)]
        [InlineData("área sem tubo", false)]
        [InlineData("pé-direito", false)]
        [InlineData("curva", false)]
        [InlineData("aprovada no andar", false)]
        public void SoOAndarInalteradoReaproveitaAsGradesNaBuscaSeguinte(string mudanca, bool mesma)
        {
            var sessao = new SessaoDeTransicoes();
            var primeira = Andar(Com("nada", sessao));
            var chaves = ((IDictionary)Campo(primeira, "_grades")).Keys.Cast<(double Diametro, double Rebaixo)>().ToList();
            Assert.Equal(2, chaves.Count);
            object Grade(object andar, double diametro, double rebaixo) =>
                andar.GetType().GetMethod("Obter", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(andar,
                    new object[] { new[] { new Ponto(250, 2000, 0) }, diametro, rebaixo, Campo(andar, "_semTubo") });

            Com("nada", sessao); // a repetição sem busca não deve perder as grades da primeira
            var seguinte = Andar(Com(mudanca, sessao));
            Assert.NotSame(Campo(primeira, "_buscas"), Campo(seguinte, "_buscas"));
            foreach (var (diametro, rebaixo) in chaves)
            {
                object inicial = Grade(primeira, diametro, rebaixo);
                Assert.Equal(mesma, ReferenceEquals(inicial, Grade(seguinte, diametro, rebaixo)));
                Assert.NotSame(inicial, Grade(seguinte, diametro + 10, rebaixo));
                Assert.NotSame(inicial, Grade(seguinte, diametro, rebaixo + 10));
            }
            // Os diâmetros e rebaixos extras calculados aqui não podem aumentar o que passa para a próxima rodada.
            Assert.Null(seguinte.GetType().GetMethod("Guardar", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(seguinte, null));
        }

        [Theory]
        [InlineData("nada")]
        [InlineData("Meu ponto")]
        [InlineData("aprovada longe")]
        public void SemMudancaNoDesvioACausaSeRepeteSemRefazerAsGradesDoAndar(string depois)
        {
            var sessao = new SessaoDeTransicoes();
            var primeira = Com("nada", sessao);
            Assert.Contains(primeira.Plano.Pendencias, p => p.Contains(LugarDoVizinho));
            Assert.Equal(2, GradesDoAndar(primeira));
            for (int vez = 0; vez < 2; vez++)
            {
                var repetida = Com(depois, sessao);
                Assert.Equal(Textos(primeira), Textos(repetida));
                Assert.Equal(0, GradesDoAndar(repetida));
            }
        }

        /// <summary>O que foi guardado não vale para outra leitura, outro tubo, outra altura ou outra reserva. E volta a valer quando a mudança
        /// é desfeita.</summary>
        [Theory]
        [InlineData("obstáculo", TubosSeCruzam)]
        [InlineData("tubo a mais", "Chuveiro 1 e Serviço 1. Tipo 2 · A maior face de pilar ou parede tem 353 mm, e o shaft pede ")]
        [InlineData("declividade", TubosSeCruzam)]
        [InlineData("curva", TubosSeCruzam)]
        [InlineData("pé-direito", "Tipo 2 · No andar, o forro ficou acima do fundo da laje em toda parte.")]
        [InlineData("aprovada no andar", "Tipo 2 · Nenhum lugar livre para a reserva. Motivo mais comum: ocupado por outro elemento.")]
        [InlineData("aprovada abaixo", "Chuveiro 2. Tipo 2 · A reserva nova desceria sobre o shaft aprovado SH-09, mais abaixo.")]
        public void AMudancaTrocaACausaGuardada(string mudanca, string causa)
        {
            var sessao = new SessaoDeTransicoes();
            var antes = Com("nada", sessao);
            Assert.DoesNotContain(antes.Plano.Pendencias, p => p.Contains(causa));
            for (int vez = 0; vez < 2; vez++)
            {
                var mudada = Com(mudanca, sessao);
                Assert.Contains(mudada.Plano.Pendencias, p => p.Contains(causa));
                Assert.DoesNotContain(mudada.Plano.Pendencias, p => p.Contains(LugarDoVizinho));
                Assert.Equal(Textos(Com(mudanca, new SessaoDeTransicoes())), Textos(mudada));
                Assert.Equal(Textos(antes), Textos(Com("nada", sessao)));
            }
        }

        /// <summary>Com outra parede ao lado, a volta de um tubo no outro só cabe até a primeira. O shaft aprovado abaixo passa de uma para a
        /// outra: sobra sempre um lugar, mas não o mesmo.</summary>
        [Fact]
        public void OAprovadoAbaixoQueMudaDeLugarTrocaACausaGuardada()
        {
            var doisLugares = Torre(Elemento(CategoriaDoPrisma.ParedeLeve, 23, 600, 500, 953.2, 650, 0, 2850));
            var sessao = new SessaoDeTransicoes();
            string[] Pendencias(RegiaoEmPlanta aprovado) =>
                Planejar(sessao, doisLugares, indice: 1, reserva: Aprovado(aprovado)).Plano.Pendencias.ToArray();
            for (int vez = 0; vez < 2; vez++)
            {
                Assert.Contains(Pendencias(Lugar), p => p.Contains(TubosSeCruzam));
                Assert.Contains(Pendencias(Regiao(600, 650, 953, 770)), p => p.Contains(LugarDoVizinho));
            }
        }

        [Fact]
        public void CancelarEmQualquerPontoDeixaOQueEstavaGuardado()
        {
            var relatos = new List<double>();
            string[] mudada = Textos(Planejar(new SessaoDeTransicoes(), curvaMm: 200, progresso: new Avanco(relatos.Add)));
            var sessao = new SessaoDeTransicoes();
            string[] antes = Textos(Com("nada", sessao));
            var guardadas = Campo(sessao, "_grades");
            Assert.NotNull(guardadas);
            for (int parte = 0; parte < relatos.Count - 1; parte++)
            {
                int n = 0;
                using (var fim = new CancellationTokenSource())
                    Assert.ThrowsAny<OperationCanceledException>(() => Planejar(sessao, curvaMm: 200, cancelar: fim.Token,
                        progresso: new Avanco(_ => { if (n++ == parte) fim.Cancel(); })));
                Assert.Same(guardadas, Campo(sessao, "_grades"));
                var depois = Com("nada", sessao);
                Assert.Equal(antes, Textos(depois));
                Assert.Equal(0, GradesDoAndar(depois));
            }
            Assert.Equal(mudada, Textos(Com("curva", sessao)));
        }

        private sealed class Avanco : IProgress<double>
        {
            private readonly Action<double> _relatar;
            internal Avanco(Action<double> relatar) => _relatar = relatar;
            public void Report(double valor) { lock (this) _relatar(valor); }
        }
    }
}
