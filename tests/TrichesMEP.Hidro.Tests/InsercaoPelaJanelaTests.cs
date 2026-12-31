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

        /// <summary>Quem lê a coluna, os detalhes e a prévia da linha inserida é a mesma análise, com o código.</summary>
        [Fact]
        public void InserirMantemADescida() => EmSta(() =>
        {
            var ensaio = new Ensaio(QuePara("Pilar 1"), QuePara("Pilar 2"));
            ensaio.Marcar("Pilar 1");
            object plantas = ensaio.Plantas;
            Assert.True(ensaio.Inserir());

            Assert.Equal(new[] { "já inserido: SH-01", null }, ensaio.Situacoes);
            Assert.Equal(new[] { "teto: Térreo", "teto: Térreo" }, ensaio.RetoAte);
            Assert.Same(plantas, ensaio.Plantas);
            ensaio.Marcar("Pilar 2"); // a segunda inserção usa a análise que a primeira deixou
            Assert.True(ensaio.Inserir());
            Assert.Equal(new[] { "já inserido: SH-01", "já inserido: SH-02" }, ensaio.Situacoes);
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

        /// <summary>A marca feita depois da leitura dos marcados não entrou no lote e continua na lista.</summary>
        [Fact]
        public void QuemFicouDeForaDoLoteSegueMarcado() => NaJanela(ensaio =>
        {
            ensaio.Marcar("Pilar 1");
            ensaio.AoInserir = () => ensaio.Marcar("Pilar 3");
            Assert.True(ensaio.Inserir());
            Assert.Equal(new[] { "Pilar 1" }, ensaio.NoModelo);
            Assert.Equal(new[] { "Pilar 3" }, ensaio.Marcados);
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

        /// <summary>O lote põe no modelo as reservas depois dos marcados: a lista e o plano ficam com o código de cada um.</summary>
        [Fact]
        public void ComOsDesviosOPlanoTambemGanhaOsCodigos() => EmSta(() =>
        {
            var ensaio = new Ensaio(JanelaShaftsTests.ComSugestao().Resultado);
            ensaio.MarcarTodos();
            ensaio.LevarOsDesvios();
            ensaio.AoInserir = () => ensaio.NoModelo.Add("a reserva de Chuveiro 1");
            Assert.True(ensaio.Inserir());

            Assert.Equal(new[] { "SH-01", "SH-02" }, ensaio.Resultado.Locais.Select(l => l.Verificacao.JaInserido));
            Assert.Equal("SH-03", Assert.Single(ensaio.Resultado.Plano.Escolhidas).Local.Verificacao.JaInserido);
            Assert.Contains("Falta o desvio de Chuveiro 2.", ensaio.Textos);
            Assert.Equal(FaseDaAnalise.ComResultado, ensaio.Estado.Fase);
        });

        [Fact]
        public void SemACaixaOsDesviosFicamNoPlanoEVaoDepoisSozinhos() => EmSta(() =>
        {
            var ensaio = new Ensaio(JanelaShaftsTests.ComSugestao().Resultado);
            string Codigo() => Assert.Single(ensaio.Resultado.Plano.Escolhidas).Local.Verificacao.JaInserido;
            ensaio.MarcarTodos();
            Assert.True(ensaio.Inserir());
            Assert.Null(Codigo());
            Assert.Equal(2, ensaio.NoModelo.Count);
            Assert.True(ensaio.Inserir()); // sem marca e sem a caixa, nada a fazer
            Assert.Null(Codigo());

            ensaio.LevarOsDesvios();
            Assert.True(ensaio.InserirLigado);
            ensaio.AoInserir = () => ensaio.NoModelo.Add("a reserva de Chuveiro 1");
            Assert.True(ensaio.Inserir());
            Assert.Equal("SH-03", Codigo());
            Assert.Equal(new[] { "SH-01", "SH-02" }, ensaio.Resultado.Locais.Select(l => l.Verificacao.JaInserido));
            Assert.False(ensaio.InserirLigado);

            Assert.True(ensaio.Inserir()); // o segundo clique, que esperava a vez na fila
            Assert.Equal(3, ensaio.NoModelo.Count);
        });

        [Fact]
        public void ONaoNaConfirmacaoMantemAsMarcasSemMensagem() => EmSta(() =>
        {
            var ensaio = new Ensaio(JanelaShaftsTests.ComSugestao().Resultado);
            ensaio.MarcarTodos();
            ensaio.LevarOsDesvios();
            ensaio.AoInserir = () => throw new OperationCanceledException();
            Assert.False(ensaio.Inserir());
            Assert.Equal(2, ensaio.Marcados.Count());
            Assert.True(ensaio.InserirLigado);
            Assert.DoesNotContain(ensaio.Textos, texto => texto.StartsWith(NadaEntrou));
            Assert.False(ensaio.Inserindo);
        });

        /// <summary>Só o Revit roda a gravação: aqui dá para prender a ordem no fonte. O que seria recusado não chega à pergunta, e
        /// nada entra sem o Sim.</summary>
        [Fact]
        public void OLoteConfereCadaAndarPerguntaESoEntaoGrava()
        {
            string Fonte(string classe) => System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Path.Combine(Repositorio.Raiz,
                "src", "TrichesMEP.Hidro", "Revit", "Shafts", classe + ".cs")), @"\s+", " ");
            string insercao = Fonte("InsercaoPelaJanela");
            int[] ordem = new[] { "_lote.Preparar(", "ColetorDoPavimento.CotaMm(nivel), FamiliaShaft.Existentes(_doc, nivel)", "_pedidos.NotasDe)",
                "if (!Dialogos.Perguntar(_lote.Pergunta, _lote.Pendente)) throw new OperationCanceledException();", "if (!_estado.PodeInserir)",
                "InsercaoDeShafts.InserirPartes(_doc, _pedidos.Fase, partes" }
                .Select(trecho => insercao.IndexOf(trecho, StringComparison.Ordinal)).ToArray();
            Assert.DoesNotContain(-1, ordem);
            Assert.Equal(ordem.OrderBy(i => i), ordem);
            // Um grupo e uma transação para todos os andares: um Ctrl+Z desfaz tudo.
            string noModelo = Fonte("InsercaoDeShafts");
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(noModelo, @"new TransactionGroup\(").Cast<object>());
            Assert.Contains("OperacoesMep.EmTransacao(doc, Grupo, () => { FamilySymbol tipo = FamiliaShaft.CarregarSeFaltar(doc); " +
                "foreach (var (nivel, parte, shaft) in shafts)", noModelo);
            Assert.Contains("CaminhoDaSessao.DasNotas(_posicoes.Skip(planta).ToList(), Saida)", Fonte("LeituraDaSessao"));
            Assert.Contains("_leitura.Atravessados.Skip(planta).ToList(), _escolha.PorPlanta(PapelDaRegiao.SemShaft)", Fonte("PedidoDaSessao"));
        }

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

        private static LocalAnalisado Viavel(string apoio, DescidaReta descida = null) => new LocalAnalisado(
            new LocalDeShaft(new Ponto(0, 0, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(210, 210), apoio, 0, doUsuario: false),
            new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]),
            new[] { new Rota(new Ponto[0], 12400, 150, new string[0], new string[0]) }, null, new string[0], redes: 1, descida);

        /// <summary>No teto do Térreo, por uma porta.</summary>
        private static LocalAnalisado QuePara(string apoio)
        {
            PavimentoDaDescida Pavimento(string nome) => new PavimentoDaDescida(nome, new PavimentoLido(0, 3000, new Prisma[0]),
                new RegiaoEmPlanta[0], new RegiaoEmPlanta[0], new PecaLida[0]);
            var caminho = new CaminhoDaDescida(Pavimento("Tipo"), new[] { Pavimento("Térreo") },
                new SaidaDoEsgoto("Térreo", 0, noSolo: true), new RegiaoEmPlanta[0]);
            return Viavel(apoio, new DescidaReta(caminho, SituacaoDaDescida.Para, 1, "Térreo",
                new ObstaculoDaDescida(MotivoDaDescida.Porta, "porta 30 (ARQ)", null, "Térreo"), new ObstaculoDaDescida[0],
                new[] { new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, new Ponto(0, 0, 0)) }, 0, new TuboPedido[0], 121.6));
        }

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

            internal Ensaio(params LocalAnalisado[] locais) : this(
                new ResultadoDaAnalise(locais, new LocalAnalisado[0], new string[0], new string[0], null, null)) { }

            internal Ensaio(ResultadoDaAnalise resultado)
            {
                _janela = (Window)Criar("Janelas.JanelaShafts", IntPtr.Zero, Estado);
                _insercao = Criar("Revit.Shafts.InsercaoPelaJanela", null, _janela, Estado, null);
                _sessao = FormatterServices.GetUninitializedObject(Tipo("Revit.Shafts.SessaoShafts"));
                _sessao.GetType().GetField("_janela", Membros).SetValue(_sessao, _janela);

                Array plantas = Array.CreateInstance(Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.ElementId", true), 0);
                _insercao.GetType().GetProperty("Analise", Membros)
                    .SetValue(_insercao, Criar("Revit.Shafts.Analise", null, resultado, null, null, plantas));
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

            internal ResultadoDaAnalise Resultado => (ResultadoDaAnalise)Ler(Ler(_insercao, "Analise"), "Resultado");
            internal void LevarOsDesvios() => typeof(CheckBox).GetMethod("OnClick", Membros)
                .Invoke(Dentro<CheckBox>().Single(c => Equals(c.Content, "Inserir também os desvios")), null);

            internal bool Inserindo => (bool)Ler(_insercao, "Inserindo");

            internal void Marcar(params string[] apoios)
            {
                foreach (object linha in Linhas.Where(l => apoios.Contains(((LocalAnalisado)Ler(l, "Local")).Local.Apoio)))
                    linha.GetType().GetProperty("Marcado").SetValue(linha, true);
            }

            internal void MarcarTodos()
            {
                foreach (object linha in Linhas) linha.GetType().GetProperty("Marcado").SetValue(linha, true);
            }

            internal IEnumerable<string> Marcados => ((IReadOnlyList<LocalAnalisado>)Ler(_janela, "Marcados")).Select(l => l.Local.Apoio);
            internal IEnumerable<string> Situacoes => Linhas.Select(l => (string)Ler(l, "Situacao"));
            /// <summary>Sem a coluna, nenhum.</summary>
            internal IEnumerable<string> RetoAte => Tabela.Columns.Where(c => Equals(c.Header, "Reto até"))
                .SelectMany(_ => Linhas.Select(l => (string)Ler(l, "RetoAte")));
            internal object Plantas => Ler(Ler(_insercao, "Analise"), "Plantas");
            internal IReadOnlyList<string> Textos =>
                Dentro<TextBlock>().Where(t => t.Visibility == Visibility.Visible).Select(t => t.Text).ToList();
            internal bool InserirLigado => Dentro<Button>().Single(b => $"{b.Content}".StartsWith("Inserir ")).IsEnabled;

            private DataGrid Tabela => Dentro<DataGrid>().Single(t => AutomationProperties.GetName(t) == "Locais");
            private IReadOnlyList<object> Linhas => Tabela.Items.Cast<object>().ToList();
            private IEnumerable<T> Dentro<T>() where T : class => Dentro((DependencyObject)_janela.Content).OfType<T>();
            private static IEnumerable<DependencyObject> Dentro(DependencyObject raiz) => LogicalTreeHelper.GetChildren(raiz)
                .OfType<DependencyObject>().SelectMany(filho => Dentro(filho).Prepend(filho));
        }
    }
}
