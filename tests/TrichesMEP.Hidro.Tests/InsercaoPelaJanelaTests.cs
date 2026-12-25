using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Tests.ThreadSta;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O Inserir marcados com a janela de verdade e sem o Revit: quem entra, o que a lista mostra depois e o que o
    /// usuário lê quando algo falha. No lugar do modelo, o ensaio anota os locais que chegariam a ele.</summary>
    [Collection(ThreadSta.UmaPorVez)]
    public sealed class InsercaoPelaJanelaTests
    {
        private const string NadaEntrou = "Nenhum shaft foi inserido, e o modelo não foi alterado. ";

        [Fact]
        public void OsMarcadosEntramNaOrdemDaAnaliseEGanhamOCodigo() => NaJanela(ensaio =>
        {
            ensaio.Marcar("Pilar 3", "Pilar 1");
            Assert.True(ensaio.Inserir());

            Assert.Equal(new[] { "Pilar 1", "Pilar 3" }, ensaio.NoModelo);
            Assert.Equal(new[] { "já inserido: SH-01", null, "já inserido: SH-02" }, ensaio.Situacoes);
            Assert.Empty(ensaio.Marcados);
            Assert.Equal(FaseDaAnalise.ComResultado, ensaio.Estado.Fase); // dá para inserir outro sem analisar de novo
        });

        [Fact]
        public void OSegundoCliqueNaoInsereDeNovo() => NaJanela(ensaio =>
        {
            ensaio.Marcar("Pilar 1");
            ensaio.Inserir();
            ensaio.AoInserir = () => throw new InvalidOperationException("O modelo foi chamado de novo.");
            Assert.True(ensaio.Inserir()); // esperava a vez na fila
            Assert.Equal(new[] { "Pilar 1" }, ensaio.NoModelo);

            ensaio.AoInserir = null;
            ensaio.Marcar("Pilar 1", "Pilar 2"); // o já inserido não aceita a marca
            ensaio.Inserir();
            Assert.Equal(new[] { "Pilar 1", "Pilar 2" }, ensaio.NoModelo);
            Assert.Equal(new[] { "já inserido: SH-01", "já inserido: SH-02", null }, ensaio.Situacoes);
        });

        [Fact]
        public void OLocalRepetidoNaListaEntraUmaVez() => EmSta(() =>
        {
            LocalAnalisado repetido = Viavel("Pilar 1");
            var ensaio = new Ensaio(repetido, repetido);
            ensaio.Marcar("Pilar 1"); // as duas linhas
            Assert.True(ensaio.Inserir());

            Assert.Equal(new[] { "Pilar 1" }, ensaio.NoModelo);
            Assert.Equal(new[] { "já inserido: SH-01", "já inserido: SH-01" }, ensaio.Situacoes);
        });

        [Fact]
        public void ARecusaTrazOMotivoEMantemAsMarcas() => NaJanela(ensaio =>
        {
            ensaio.Marcar("Pilar 1", "Pilar 2");
            ensaio.AoInserir = () => throw new InvalidOperationException("A planta foi apagada.");
            Assert.False(ensaio.Inserir());

            Assert.Contains(NadaEntrou + "A planta foi apagada.", ensaio.Textos);
            Assert.Equal(new[] { "Pilar 1", "Pilar 2" }, ensaio.Marcados);
            Assert.True(ensaio.InserirLigado);

            ensaio.AoInserir = null;
            Assert.True(ensaio.Inserir());
            Assert.DoesNotContain(ensaio.Textos, texto => texto.StartsWith(NadaEntrou)); // a recusa de antes sai da tela
        });

        [Fact]
        public void OutraFalhaAntesDeEntrarTambemDizQueOModeloNaoMudou() => NaJanela(ensaio =>
        {
            ensaio.Marcar("Pilar 1");
            ensaio.AoInserir = () => throw new ArgumentException("O ponto não serve.", "ponto");
            Assert.False(ensaio.Inserir());

            Assert.Contains(NadaEntrou + "O ponto não serve. Os detalhes estão no log.", ensaio.Textos);
            Assert.Equal(new[] { "Pilar 1" }, ensaio.Marcados);
        });

        [Fact]
        public void AFalhaDepoisDeEntrarNuncaDizQueOModeloNaoMudou() => NaJanela(ensaio =>
        {
            ensaio.Marcar("Pilar 1", "Pilar 2");
            ensaio.AoLerOsCodigos = () => throw new ArgumentException("O shaft não tem código.");
            Assert.False(ensaio.Inserir());

            Assert.Contains("Os 2 shafts entraram no modelo, mas a lista não foi atualizada. Analise de novo. " +
                "Os detalhes estão no log.", ensaio.Textos);
            Assert.DoesNotContain(ensaio.Textos, texto => texto.Contains("não foi alterado"));
            Assert.False(ensaio.InserirLigado); // as marcas continuam na tela, e outro clique duplicaria os shafts

            ensaio.AoLerOsCodigos = null;
            Assert.False(ensaio.Inserir());
            Assert.Equal(2, ensaio.NoModelo.Count);
        });

        [Fact]
        public void OModeloQueMudouComOPedidoNaFilaRecusaAInsercao() => NaJanela(ensaio =>
        {
            ensaio.Marcar("Pilar 1");
            ensaio.Estado.Mudou();
            Assert.False(ensaio.Inserir());

            Assert.Empty(ensaio.NoModelo);
            Assert.Contains(NadaEntrou + "A análise ficou desatualizada. Analise de novo.", ensaio.Textos);
        });

        /// <summary>Do vínculo recarregado ou descarregado o Revit não avisa a sessão: quem percebe é a pergunta feita antes de
        /// gravar.</summary>
        [Fact]
        public void OModeloQueMudouSemAvisoRecusaAInsercaoAteOutraAnalise() => NaJanela(ensaio =>
        {
            ensaio.Marcar("Pilar 1");
            ensaio.AindaVale = () => false;
            Assert.False(ensaio.Inserir());

            Assert.Empty(ensaio.NoModelo);
            Assert.Contains(NadaEntrou + "A análise ficou desatualizada. Analise de novo.", ensaio.Textos);
            Assert.False(ensaio.InserirLigado);

            ensaio.AindaVale = () => true;
            Assert.False(ensaio.Inserir());
            Assert.Empty(ensaio.NoModelo);
        });

        /// <summary>Fora da inserção, ninguém conferiu se o modelo mudou. A segunda linha, que o .NET acrescenta, é o nome do
        /// parâmetro.</summary>
        [Fact]
        public void AFalhaInesperadaDaSessaoDizACausaEMandaConferirOModelo() => NaJanela(ensaio =>
        {
            Assert.False(ensaio.Tentar(() => throw new ArgumentException("O ponto não serve.", "ponto")));
            Assert.Contains("O comando falhou: O ponto não serve. Confira o modelo: se algo mudou, desfaça com Ctrl+Z.", ensaio.Textos);
        });

        /// <summary>É a marca que a sessão olha para não tomar a própria inserção por uma mudança do usuário.</summary>
        [Fact]
        public void AMarcaDaSessaoSoValeEnquantoOModeloMuda() => NaJanela(ensaio =>
        {
            bool aoInserir = false, aoLerOsCodigos = true;
            ensaio.AoInserir = () => aoInserir = ensaio.Inserindo;
            ensaio.AoLerOsCodigos = () => aoLerOsCodigos = ensaio.Inserindo;
            ensaio.Marcar("Pilar 1");
            ensaio.Inserir();
            Assert.True(aoInserir);
            Assert.False(aoLerOsCodigos);

            ensaio.AoInserir = () => throw new InvalidOperationException("A planta foi apagada.");
            ensaio.Marcar("Pilar 2");
            ensaio.Inserir();
            Assert.False(ensaio.Inserindo); // ligada, a sessão não veria mais nenhuma mudança do modelo
        });

        [Fact] // só o Revit nega o pedido: aqui dá para prender o texto do fonte
        public void OPedidoNegadoEsvaziaAFilaJuntoComAFrase() => Assert.Contains(
            "_fila.Clear(); Dizer(\"O Revit não aceitou o pedido. Tente de novo.\")",
            File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "Shafts", "SessaoShafts.cs")));

        private static LocalAnalisado Viavel(string apoio) => new LocalAnalisado(
            new LocalDeShaft(new Ponto(0, 0, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(210, 210), apoio, 0, doUsuario: false),
            new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]),
            new[] { new Rota(new Ponto[0], 12400, 150, new string[0], new string[0]) }, null, new string[0], redes: 1);

        private static void NaJanela(Action<Ensaio> corpo) =>
            EmSta(() => corpo(new Ensaio(Viavel("Pilar 1"), Viavel("Pilar 2"), Viavel("Pilar 3"))));

        /// <summary>A janela não aparece: os textos e a tabela são lidos da árvore dela. A sessão não passa pelo construtor, que
        /// precisa do Revit: dela só roda o Tentar, que mostra as falhas na janela.</summary>
        private sealed class Ensaio
        {
            private const BindingFlags Membros = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            private static readonly Assembly Produto = Repositorio.Produto("TrichesMEP.Hidro");

            private readonly Window _janela;
            private readonly object _insercao, _sessao;
            internal readonly EstadoDeShafts Estado = new EstadoDeShafts();
            /// <summary>Os apoios dos locais que chegaram ao modelo, na ordem em que chegaram.</summary>
            internal readonly List<string> NoModelo = new List<string>();
            internal Action AoInserir, AoLerOsCodigos;
            internal Func<bool> AindaVale = () => true;

            internal Ensaio(params LocalAnalisado[] locais)
            {
                _janela = (Window)Criar("Janelas.JanelaShafts", IntPtr.Zero, Estado);
                _insercao = Criar("Revit.Shafts.InsercaoPelaJanela", null, _janela, Estado, null);
                _sessao = FormatterServices.GetUninitializedObject(Tipo("Revit.Shafts.SessaoShafts"));
                _sessao.GetType().GetField("_janela", Membros).SetValue(_sessao, _janela);

                var resultado = new ResultadoDaAnalise(locais, new LocalAnalisado[0], new string[0], new string[0], null, null);
                PropertyInfo analise = _insercao.GetType().GetProperty("Analise", Membros);
                analise.SetValue(_insercao, Activator.CreateInstance(analise.PropertyType, null, resultado, null, null));
                Estado.Iniciar();
                Estado.Terminar(true);
                Chamar(_janela, "MostrarResultado", resultado);
            }

            private static Type Tipo(string nome) => Produto.GetType("TrichesMEP.Hidro." + nome, true);
            private static object Criar(string tipo, params object[] args) =>
                Activator.CreateInstance(Tipo(tipo), Membros, null, args, null);
            private static object Chamar(object de, string metodo, params object[] args) =>
                de.GetType().GetMethod(metodo, Membros).Invoke(de, args);
            private static object Ler(object de, string propriedade) => de.GetType().GetProperty(propriedade, Membros).GetValue(de);

            /// <summary>O que a sessão faz com o clique. Falso na recusa e na falha.</summary>
            internal bool Tentar(Action acao) => (bool)Chamar(_sessao, "Tentar", acao);
            internal bool Inserir() => Tentar(InserirMarcados);

            private void InserirMarcados()
            {
                int antes = NoModelo.Count;
                Action<IReadOnlyList<LocalAnalisado>> noModelo = marcados =>
                {
                    AoInserir?.Invoke();
                    NoModelo.AddRange(marcados.Select(l => l.Local.Apoio));
                };
                Func<IReadOnlyList<string>> codigos = () =>
                {
                    AoLerOsCodigos?.Invoke();
                    return Enumerable.Range(antes + 1, NoModelo.Count - antes).Select(n => $"SH-{n:00}").ToList();
                };
                // Por delegado, e não por Invoke, que embrulharia a exceção em outra.
                var inserir = (Action<Func<bool>, Action<IReadOnlyList<LocalAnalisado>>, Func<IReadOnlyList<string>>>)_insercao
                    .GetType().GetMethod("InserirMarcados", Membros).CreateDelegate(
                        typeof(Action<Func<bool>, Action<IReadOnlyList<LocalAnalisado>>, Func<IReadOnlyList<string>>>), _insercao);
                inserir(AindaVale, noModelo, codigos);
            }

            internal bool Inserindo => (bool)Ler(_insercao, "Inserindo");

            internal void Marcar(params string[] apoios)
            {
                foreach (object linha in Linhas.Where(l => apoios.Contains(((LocalAnalisado)Ler(l, "Local")).Local.Apoio)))
                    linha.GetType().GetProperty("Marcado").SetValue(linha, true);
            }

            internal IEnumerable<string> Marcados => ((IReadOnlyList<LocalAnalisado>)Ler(_janela, "Marcados")).Select(l => l.Local.Apoio);
            internal IEnumerable<string> Situacoes => Linhas.Select(l => (string)Ler(l, "Situacao"));
            internal IReadOnlyList<string> Textos =>
                Dentro<TextBlock>().Where(t => t.Visibility == Visibility.Visible).Select(t => t.Text).ToList();
            internal bool InserirLigado => Dentro<Button>().Single(b => $"{b.Content}".StartsWith("Inserir marcados")).IsEnabled;

            private IReadOnlyList<object> Linhas =>
                Dentro<DataGrid>().Single(t => AutomationProperties.GetName(t) == "Locais").Items.Cast<object>().ToList();
            private IEnumerable<T> Dentro<T>() where T : class => Dentro((DependencyObject)_janela.Content).OfType<T>();
            private static IEnumerable<DependencyObject> Dentro(DependencyObject raiz) => LogicalTreeHelper.GetChildren(raiz)
                .OfType<DependencyObject>().SelectMany(filho => Dentro(filho).Prepend(filho));
        }
    }
}
