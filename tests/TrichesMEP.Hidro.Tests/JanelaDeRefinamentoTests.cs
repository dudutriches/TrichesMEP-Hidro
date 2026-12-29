using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    [Collection(ThreadSta.UmaPorVez)]
    public sealed class JanelaDeRefinamentoDeShaftsTests
    {
        private const BindingFlags Membros = BindingFlags.Instance | BindingFlags.NonPublic;

        private enum Cenario { Livre, VigaNaSegunda, PrimeiraBloqueada, FaixaLivre, SemMontagem }

        internal static RefinamentoDeShafts Propostas(bool comViga = true) =>
            Planejar(comViga ? Cenario.VigaNaSegunda : Cenario.Livre).Refinar(null, default);

        internal static ResultadoDaAnalise PlanoComBloqueio() => Planejar(Cenario.PrimeiraBloqueada);

        // Mesmo banheiro de ReservaNaLajeTests, variando a posição das vigas.
        private static ResultadoDaAnalise Planejar(Cenario cenario)
        {
            Ponto[] Retangulo(int x, int y, int u, int v) => new[] {
                new Ponto(x, y, 0), new Ponto(u, y, 0), new Ponto(u, v, 0), new Ponto(x, v, 0) };
            var elementos = new List<Prisma>();
            for (int z = -3000; z <= 12000; z += 3000)
            {
                var furos = z == 9000 ? new[] { Retangulo(900, 2380, 1300, 2600) } : null;
                elementos.Add(new Prisma("Laje 1", CategoriaDoPrisma.Laje,
                    new RegiaoEmPlanta(Retangulo(0, 0, 10000, 8000), furos), z - 150, z));
                if (cenario == Cenario.SemMontagem && z == 6000) continue;
                void Parede(int id, int x, int y, int u, int v) => elementos.Add(new Prisma(
                    $"Parede {id}", CategoriaDoPrisma.ParedeLeve, new RegiaoEmPlanta(Retangulo(x, y, u, v)), z, z + 2850));
                Parede(11, 0, 0, 1900, 150);
                Parede(12, 0, 2550, 1900, 2700);
                Parede(13, 0, 150, 150, 2550);
                Parede(14, 1750, 150, 1900, 2550);
                elementos.Add(new Prisma("Porta", CategoriaDoPrisma.PortaOuJanela,
                    new RegiaoEmPlanta(Retangulo(200, 0, 900, 150)), z, z + 2100));
            }
            void Viga(string nome, int y, int u, int v, int z) => elementos.Add(new Prisma(nome, CategoriaDoPrisma.Viga,
                new RegiaoEmPlanta(Retangulo(0, y, u, v)), z - 500, z));
            if (cenario == Cenario.VigaNaSegunda) Viga("Viga", 1800, 1900, 2700, 6000);
            if (cenario == Cenario.PrimeiraBloqueada) Viga("Viga 98", 0, 3200, 3300, 9000);
            if (cenario == Cenario.FaixaLivre)
            {
                Viga("Viga 98", 0, 1900, 850, 9000);
                Viga("Viga 99", 1800, 1900, 2700, 9000);
            }
            if (cenario == Cenario.SemMontagem)
            {
                // A face do pilar fica encostada numa parede estrutural, onde as curvas não cabem.
                Viga("Viga", 0, 2200, 2900, 6000);
                void Peca(string nome, CategoriaDoPrisma tipo, int x, int y, int u, int v, int z, int topo) =>
                    elementos.Add(new Prisma(nome, tipo, new RegiaoEmPlanta(Retangulo(x, y, u, v)), z, topo));
                Peca("Forro", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 8350, 8400);
                foreach (int z in new[] { 0, 3000, 6000 }) Peca("Pilar 30", CategoriaDoPrisma.Pilar, 3320, 900, 3880, 1250, z, z + 2850);
                Peca("Parede 31", CategoriaDoPrisma.ParedeEstrutural, 3170, 870, 3370, 2800, 6000, 8850);
                Peca("Parede 32", CategoriaDoPrisma.ParedeEstrutural, 4430, 2290, 6310, 2490, 6000, 8850);
            }
            var posicao = cenario == Cenario.FaixaLivre ? Retangulo(850, 1250, 1050, 1450) : Retangulo(1300, 2110, 1500, 2310);
            var tanque = new PecaLida(TipoDePeca.Tanque, new RegiaoEmPlanta(posicao), 9000, 9800, "Tanque");
            var areas = Array.Empty<RegiaoEmPlanta>();
            PavimentoDaDescida Andar(int z) => new PavimentoDaDescida($"Andar {z}", new PavimentoLido(z, z + 3000, elementos),
                areas, areas, z == 9000 ? new[] { tanque } : Array.Empty<PecaLida>());
            var caminho = new CaminhoDaDescida(Andar(9000), new[] { Andar(6000), Andar(3000), Andar(0) },
                new SaidaDoEsgoto("Subsolo", -3000, false), areas);
            var pedido = new PedidoPorAparelho(caminho, Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, cenario == Cenario.SemMontagem ? 0 : 1,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            var existentes = caminho.Pavimentos.Select(_ => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray();
            return new SessaoDeTransicoes().Planejar(pedido, existentes, null, 80, null, default);
        }

        private static IEnumerable<DependencyObject> Controles(DependencyObject raiz)
        {
            yield return raiz;
            foreach (var filho in LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>())
                foreach (var item in Controles(filho)) yield return item;
        }

        [Fact]
        public void BuscaSemSaidaMostraOsAvisosEAClassificacaoSemOferecerAplicacao() => ThreadSta.EmSta(() =>
        {
            var plano = PlanoComBloqueio();
            var busca = plano.BuscarAlternativas(null, default);
            Assert.Empty(busca.Alteracoes);
            Assert.NotEmpty(busca.AvisosDaBusca);
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Janelas.JanelaDeRefinamento", true);
            var janela = (Window)Activator.CreateInstance(tipo, Membros, null, new object[] { busca, plano, true }, null);
            var controles = Controles(janela).ToList();
            Assert.Equal("Buscar alternativas", janela.Title);
            var avisos = Assert.Single(controles.OfType<StackPanel>(), p => AutomationProperties.GetAutomationId(p) == "AvisosDaBusca");
            Assert.Equal(busca.AvisosDaBusca, avisos.Children.Cast<TextBlock>().Select(t => t.Text));
            var conferir = Assert.Single(controles.OfType<Expander>(), e => AutomationProperties.GetAutomationId(e) == "ClassificacaoDaSelecao");
            Assert.True(conferir.IsExpanded);
            Assert.Equal("Fechar", Assert.Single(controles.OfType<Button>()).Content);
            Assert.Null(tipo.GetProperty("Escolhido", Membros).GetValue(janela));
            janela.Close();
        });

        [Fact]
        public void AlternativaSoEntraNaPreviaAoMarcarESuaAceitacaoPodeSerRevista() => ThreadSta.EmSta(() =>
        {
            var plano = Planejar(Cenario.FaixaLivre);
            var busca = plano.BuscarAlternativas(null, default);
            var alternativa = Assert.Single(busca.Alteracoes, a => a.RecuperaDescida);
            var aceito = busca.Aplicar(new[] { alternativa });
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Janelas.JanelaDeRefinamento", true);
            foreach (var (atual, buscar, titulo) in new[] { (plano, true, "Buscar alternativas"), (aceito, true, "Buscar alternativas"),
                (aceito, false, "Refinar soluções") }) // o título é o do botão clicado, e não o da busca que já foi aceita
            {
                var janela = (Window)Activator.CreateInstance(tipo, Membros, null, new object[] { busca, atual, buscar }, null);
                Assert.Equal(titulo, janela.Title);
                var controles = Controles(janela).ToList();
                var caixa = controles.OfType<CheckBox>().First();
                Assert.Equal("AlternativaDeDescida", AutomationProperties.GetAutomationId(caixa));
                Assert.Contains(alternativa.Nome, AutomationProperties.GetName(caixa));
                Assert.Equal(atual == aceito, caixa.IsChecked);
                var aplicar = Assert.Single(controles.OfType<Button>(), b => b.IsDefault);
                Assert.False(aplicar.IsEnabled);
                caixa.IsChecked = atual == plano;
                Assert.True(aplicar.IsEnabled);
                Assert.Null(tipo.GetProperty("Escolhido", Membros).GetValue(janela));
                Assert.Empty(plano.AlteracoesAceitas);
                janela.Close();
            }
        });

        [Fact]
        public void DizQuaisDesviosFicaramSemMontagem() => ThreadSta.EmSta(() =>
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Janelas.JanelaDeRefinamento", true);
            foreach (var estudo in new[] { Planejar(Cenario.SemMontagem).Refinar(null, default), Propostas() })
            {
                var janela = (Window)Activator.CreateInstance(tipo, Membros, null, new object[] { estudo }, null);
                var aviso = Controles(janela).OfType<TextBlock>()
                    .SingleOrDefault(t => AutomationProperties.GetAutomationId(t) == "DesviosSemMontagem");
                Assert.Equal(estudo.SemMontagem, aviso?.Text ?? "");
                janela.Close();
            }
            Assert.StartsWith("1 desvio sem montagem com curvas de 45° e 90° · ", Planejar(Cenario.SemMontagem).Refinar(null, default).SemMontagem);
        });

        /// <summary>4,5 para 1 sobre o branco da janela, e uma cor para cada classe. O nome da classe vem sempre escrito.</summary>
        [Fact]
        public void AsCoresDasClassesPassamNoContraste() => ThreadSta.EmSta(() =>
        {
            if (SystemParameters.HighContrast) return; // aí vale a cor do Windows
            var cor = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Janelas.IndicadorDeShaft", true)
                .GetMethod("Cor", BindingFlags.Static | BindingFlags.NonPublic);
            var cores = Enum.GetValues(typeof(ClasseDeShaft)).Cast<object>()
                .Select(c => ((SolidColorBrush)cor.Invoke(null, new[] { c })).Color).ToList();
            Assert.Equal(cores.Count, cores.Distinct().Count());
            double Canal(byte v) => v / 255.0 <= 0.03928 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            Assert.All(cores, c => Assert.True(1.05 / (0.2126 * Canal(c.R) + 0.7152 * Canal(c.G) + 0.0722 * Canal(c.B) + 0.05) >= 4.5, $"{c}"));
        });

        [Fact]
        public void SoDescidaRetaAbreAClassificacaoSemOferecerAjustes() => ThreadSta.EmSta(() =>
        {
            var estudo = Propostas(comViga: false);
            Assert.True(estudo.Original.Locais.First().Descida.ChegaAoFim);
            Assert.Empty(estudo.Alteracoes);
            var local = Assert.Single(estudo.Classificacoes(estudo.Original));
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Janelas.JanelaDeRefinamento", true);
            var janela = (Window)Activator.CreateInstance(tipo, Membros, null, new object[] { estudo }, null);
            var controles = Controles(janela).ToList();
            var conferencia = Assert.Single(controles.OfType<Expander>(),
                e => AutomationProperties.GetAutomationId(e) == "ClassificacaoDaSelecao");
            Assert.True(conferencia.IsExpanded);
            Assert.Contains(controles.OfType<TextBlock>(), t => t.Text == $"{local.Titulo} · {local.Nome}");
            Assert.Contains(controles.OfType<TextBlock>(), t => t.Text == local.Motivo);
            Assert.Empty(controles.OfType<CheckBox>());
            var fechar = Assert.Single(controles.OfType<Button>());
            Assert.True(fechar.IsCancel);
            Assert.Equal("Fechar", fechar.Content);
            janela.Close();
        });

        [Fact]
        public void ComparaAoMarcarEPermiteDesfazerUmaEscolhaAnteriorSemAlterarOPlano() => ThreadSta.EmSta(() =>
        {
            var propostas = Propostas();
            var proposta = Assert.Single(propostas.Alteracoes);
            var aceito = propostas.Aplicar(propostas.Alteracoes);
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Janelas.JanelaDeRefinamento", true);
            foreach (bool reabrir in new[] { false, true })
            {
                var args = reabrir ? new object[] { propostas, aceito, false } : new object[] { propostas };
                var janela = (Window)Activator.CreateInstance(tipo, Membros, null, args, null);
                var controles = Controles(janela).ToList();
                var caixa = Assert.Single(controles.OfType<CheckBox>());
                var conferencia = Assert.Single(controles.OfType<Expander>());
                Assert.Equal("ClassificacaoDaSelecao", AutomationProperties.GetAutomationId(conferencia));
                Assert.Contains("Compatibilização", conferencia.Header.ToString());
                Assert.False(conferencia.IsExpanded);
                var contagem = Assert.Single(controles.OfType<TextBlock>(), p => AutomationProperties.GetAutomationId(p) == "ContagemDeShafts");
                conferencia.IsExpanded = true;
                string Conferir(ResultadoDaAnalise selecao)
                {
                    var local = Assert.Single(propostas.Classificacoes(selecao));
                    Assert.Equal(propostas.Quadro(selecao).Resumo, AutomationProperties.GetName(contagem));
                    var conta = Assert.Single(contagem.Inlines.Cast<Run>());
                    Assert.Equal(propostas.Quadro(selecao).Resumo, conta.Text);
                    var itens = Controles(conferencia).ToList();
                    var titulo = Assert.Single(itens.OfType<TextBlock>(), t => t.Text == $"{local.Titulo} · {local.Nome}");
                    Assert.Equal(conta.Foreground, titulo.Foreground);
                    Assert.Contains(itens.OfType<TextBlock>(), t => t.Text == local.Motivo);
                    if (!string.IsNullOrEmpty(local.Alternativa))
                        Assert.Contains(itens.OfType<TextBlock>(), t => t.Text == local.Alternativa);
                    var detalhes = Assert.Single(itens.OfType<Expander>(), e => e != conferencia);
                    Assert.False(detalhes.IsExpanded);
                    Assert.Contains(local.Nome, AutomationProperties.GetName(detalhes));
                    detalhes.IsExpanded = true;
                    var texto = Assert.IsType<TextBlock>(detalhes.Content);
                    Assert.Equal(local.Detalhes, texto.Text);
                    // Os fatos vêm antes, e a conferência das lajes e das paredes fecha o texto.
                    Assert.EndsWith(Assert.Single(propostas.Conferencia(selecao)).Substring((local.Nome + " · ").Length), texto.Text);
                    return texto.Text;
                }
                string antes = Conferir(reabrir ? aceito : propostas.Original);
                var textos = controles.OfType<TextBlock>().ToList();
                var botoes = controles.OfType<Button>().ToList();
                var aplicar = Assert.Single(botoes, b => b.IsDefault);
                void Clicar(string nome) => Assert.Single(botoes, b => Equals(b.Content, nome))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains(proposta.Nome, AutomationProperties.GetName(caixa));
                Assert.Contains(textos, b => b.Text == proposta.Antes);
                Assert.Contains(textos, b => b.Text == proposta.Depois);
                Assert.Contains(textos, b => b.Text == proposta.Motivo);
                // Em cada coluna, a classe e o pior fato vêm antes da descrição.
                foreach (var (descricao, classe) in new[] { (proposta.Antes, Assert.Single(proposta.ClassesAntes)),
                    (proposta.Depois, Assert.Single(proposta.ClassesDepois)) })
                    Assert.Contains(controles.OfType<StackPanel>(), c => c.Children.OfType<TextBlock>().Select(t => t.Text).Skip(1)
                        .SequenceEqual(new[] { classe.Titulo, classe.Motivo, descricao }));
                Assert.Contains($"Antes, {proposta.ClassesAntes[0].Titulo}.", AutomationProperties.GetHelpText(caixa));
                Assert.Contains($"Depois, {proposta.ClassesDepois[0].Titulo}.", AutomationProperties.GetHelpText(caixa));
                Assert.Contains(botoes, b => b.IsCancel);
                Assert.Equal(reabrir, caixa.IsChecked);
                Assert.False(aplicar.IsEnabled);

                caixa.IsChecked = !reabrir;
                Assert.True(aplicar.IsEnabled);
                var previa = reabrir ? propostas.Original : aceito;
                Assert.NotEqual(antes, Conferir(previa));
                Assert.Contains(textos, b => b.Text.Contains(previa.Plano.Resumo));
                conferencia.IsExpanded = false;
                Clicar("Marcar todas");
                Assert.True(caixa.IsChecked);
                Assert.Equal(!reabrir, aplicar.IsEnabled);
                conferencia.IsExpanded = true;
                Conferir(aceito);
                Clicar("Desmarcar todas");
                Assert.False(caixa.IsChecked);
                Assert.Equal(reabrir, aplicar.IsEnabled);
                Conferir(propostas.Original);
                Assert.Null(tipo.GetProperty("Escolhido", Membros).GetValue(janela));
                Assert.Single(aceito.AlteracoesAceitas);
                Assert.Empty(propostas.Original.AlteracoesAceitas);
                janela.Close();
            }
        });
    }
}
