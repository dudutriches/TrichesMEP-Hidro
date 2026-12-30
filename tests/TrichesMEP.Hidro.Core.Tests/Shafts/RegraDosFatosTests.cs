using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Shafts.ClasseDeShaft;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A classe de cada fato e a ordem entre eles. Fato, aviso da descida ou situação da laje que apareça sem classe cai aqui, e
    /// não some na tela.</summary>
    public sealed class RegraDosFatosTests
    {
        private const string Estrutura = "estrutura", Arquitetura = "arquitetura";

        // Do que mais impede ao que menos pede. Quem é de quem resolve; DeTodos, o que sai da classe porque vale para o pavimento.
        private static readonly (string Fato, ClasseDeShaft Classe, string Quem, bool DeTodos)[] Tabela =
        {
            ("LugarReprovado", SemSaida, null, false), ("NaoDesce", SemSaida, null, false), ("CruzaComOutro", SemSaida, null, false),
            ("TubosSeCruzam", SemSaida, null, false), ("SemProposta", SemSaida, null, false), ("SemRotaAteAReserva", SemSaida, null, false),
            ("DesvioSemSaida", SemSaida, null, false),
            ("VigaNaSaida", MudaProjetoDeOutro, Estrutura, false), ("PertoDaViga", MudaProjetoDeOutro, Estrutura, false),
            ("BordaDaLaje", MudaProjetoDeOutro, Estrutura, false), ("ForroBaixa", MudaProjetoDeOutro, Arquitetura, false),
            ("TuboNaArquitetura", MudaProjetoDeOutro, Arquitetura, false), ("ReservaNaArquitetura", MudaProjetoDeOutro, Arquitetura, false),
            ("EmCimaDePeca", MudaProjetoDeOutro, Arquitetura, false), ("SobreArmario", MudaProjetoDeOutro, Arquitetura, false),
            ("SoltoNoAmbiente", MudaProjetoDeOutro, Arquitetura, false), ("SemApoioEmbaixo", MudaProjetoDeOutro, Arquitetura, false),
            ("DescidaNaoConferida", FaltaConferir, null, false), ("ContinuaEmOutraReserva", FaltaConferir, null, false),
            ("TuboForaDaReserva", FaltaConferir, null, false),
            ("SemMontagem", FaltaConferir, null, false), ("MontagemComAviso", FaltaConferir, null, false),
            ("CurvaEmParede", FaltaConferir, null, false), ("ForroSuposto", FaltaConferir, null, false),
            ("FolgaCurta", FaltaConferir, null, false), ("QuedaDaRota", FaltaConferir, null, false),
            ("PrumadaNaPeca", FaltaConferir, null, false), ("TuboNoCaminho", FaltaConferir, null, false),
            ("PrumadaPendente", FaltaConferir, null, false), ("LajeSuposta", FaltaConferir, null, false),
            ("VazioGrande", FaltaConferir, null, false), ("SobrepoeSugerido", FaltaConferir, null, false),
            ("ReservaDeslocada", FaltaConferir, null, false), ("InseridoAConferir", FaltaConferir, null, false),
            ("LeituraDoLugar", FaltaConferir, null, false), ("AvisoDoLugar", FaltaConferir, null, false),
            ("TracadoInicial", FaltaConferir, null, false), ("LeituraIncompleta", FaltaConferir, null, true),
            ("LeituraPendente", FaltaConferir, null, true), ("LajeSemFuro", SoPedirOFuro, Estrutura, true),
            ("LajeNoMeio", SoPedirOFuro, Estrutura, false), ("PassagemEmParede", SoPedirOFuro, Arquitetura, false),
            ("SobreParedeFina", SoPedirOFuro, Arquitetura, false), ("ParedeNaDescida", SoPedirOFuro, Arquitetura, false),
            ("PisoDaArquitetura", SoPedirOFuro, Arquitetura, true), ("ConfirmarVao", Pronto, Arquitetura, true),
            ("AberturaExistente", Pronto, null, true)
        };

        private const BindingFlags Internos = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static Type Tipo(string nome) => typeof(ClassificacaoDeShaft).Assembly.GetType("TrichesMEP.Hidro.Core.Shafts." + nome, true);

        private static object Motivo(string nome) => Enum.Parse(Tipo("MotivoDoFato"), nome);

        private static object Chamar(string metodo, object arg) =>
            Tipo("FatoDoShaft").GetMethod(metodo, Internos).Invoke(null, new[] { arg });

        internal static (ClasseDeShaft Classe, string Quem, bool DeTodos) Regra(string fato) =>
            ((ClasseDeShaft, string, bool))Chamar("Regra", Motivo(fato));

        internal static bool Tem(ClassificacaoDeShaft classe, string fato) =>
            (bool)typeof(ClassificacaoDeShaft).GetMethod("Tem", Internos).Invoke(classe, new[] { Motivo(fato) });

        /// <summary>Todos os que a análise pode dizer: o fato novo entra sozinho em cada teste que os percorre.</summary>
        public static IEnumerable<object[]> Fatos => Enum.GetNames(Tipo("MotivoDoFato")).Select(f => new object[] { f });

        [Fact]
        public void CadaFatoTemAClasseEOLugarDeleNaOrdem() =>
            Assert.Equal(Tabela, Fatos.Select(f => (string)f[0]).Select(f => (f, Regra(f).Classe, Regra(f).Quem, Regra(f).DeTodos)));

        // O texto de cada fato é o nome dele.
        internal static ClassificacaoDeShaft Com(string nome, params string[] fatos)
        {
            var lista = Array.CreateInstance(Tipo("FatoDoShaft"), fatos.Length);
            for (int i = 0; i < fatos.Length; i++)
                lista.SetValue(Activator.CreateInstance(Tipo("FatoDoShaft"), Internos, null,
                    new[] { Motivo(fatos[i]), fatos[i], null, null, null }, null), i);
            return (ClassificacaoDeShaft)Activator.CreateInstance(typeof(ClassificacaoDeShaft), Internos, null,
                new object[] { nome, lista, "", "" }, null);
        }

        [Theory]
        [MemberData(nameof(Fatos))]
        public void EntreDoisFatosOPiorDecideEOOutroContinuaNosDetalhes(string pior)
        {
            var (classe, _, deTodos) = Regra(pior);
            foreach (var leve in Tabela.SkipWhile(t => t.Fato != pior).Skip(1))
            {
                // A leitura que falta ao pavimento inteiro não esconde o que já se pode pedir.
                bool lembrete = deTodos && classe == FaltaConferir && leve.Classe == SoPedirOFuro;
                string[] ordem = lembrete ? new[] { leve.Fato, pior } : new[] { pior, leve.Fato };
                foreach (var conta in new[] { Com("Pia 1", pior, leve.Fato), Com("Pia 1", leve.Fato, pior) })
                {
                    Assert.Equal(lembrete ? leve.Classe : classe, conta.Classe);
                    Assert.Equal(ordem, conta.Detalhes.Split(new[] { Environment.NewLine }, StringSplitOptions.None)
                        .Select(l => l.Split(new[] { " · " }, StringSplitOptions.None).Last().TrimEnd('.')));
                    if (conta.Classe != Pronto) Assert.StartsWith(ordem[0] + ".", conta.Motivo);
                }
            }
        }

        [Fact]
        public void TodoAvisoDaDescidaETodaSituacaoDaLajeTemFato()
        {
            // Os que param a prumada já são o desvio ou a falta de saída.
            var param = new[]
            {
                MotivoDaDescida.AreaMarcada, MotivoDaDescida.Escada, MotivoDaDescida.Vaga, MotivoDaDescida.Porta, MotivoDaDescida.Janela,
                MotivoDaDescida.Louca, MotivoDaDescida.Estrutura, MotivoDaDescida.LongeDaParede
            };
            foreach (var motivo in Enum.GetValues(typeof(MotivoDaDescida)).Cast<MotivoDaDescida>().Except(param))
                Assert.Contains(Tabela, t => t.Fato == Chamar("Do", motivo).ToString());
            Assert.All(param, motivo => Assert.IsType<ArgumentOutOfRangeException>(
                Assert.Throws<TargetInvocationException>(() => Chamar("Do", motivo)).InnerException));

            foreach (var laje in Enum.GetValues(typeof(LajeNoShaft)).Cast<LajeNoShaft>())
                Assert.Equal(laje == LajeNoShaft.Abertura, Chamar("Da", laje) == null);
        }
    }
}
