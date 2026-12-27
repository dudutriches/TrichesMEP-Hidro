using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    [Collection(ThreadSta.UmaPorVez)]
    public sealed class JanelaDeRefinamentoDeShaftsTests
    {
        private const BindingFlags Membros = BindingFlags.Instance | BindingFlags.NonPublic;

        // Mesmo caso de ReservaNaLajeTests, com uma viga sob o tanque e uma abertura ao lado.
        internal static RefinamentoDeShafts Propostas()
        {
            Ponto[] Retangulo(int x, int y, int u, int v) => new[] {
                new Ponto(x, y, 0), new Ponto(u, y, 0), new Ponto(u, v, 0), new Ponto(x, v, 0) };
            var elementos = new List<Prisma>();
            for (int z = -3000; z <= 12000; z += 3000)
            {
                var furos = z == 9000 ? new[] { Retangulo(900, 2380, 1300, 2600) } : null;
                elementos.Add(new Prisma("Laje 1", CategoriaDoPrisma.Laje,
                    new RegiaoEmPlanta(Retangulo(0, 0, 10000, 8000), furos), z - 150, z));
                void Parede(int id, int x, int y, int u, int v) => elementos.Add(new Prisma(
                    $"Parede {id}", CategoriaDoPrisma.ParedeLeve, new RegiaoEmPlanta(Retangulo(x, y, u, v)), z, z + 2850));
                Parede(11, 0, 0, 1900, 150);
                Parede(12, 0, 2550, 1900, 2700);
                Parede(13, 0, 150, 150, 2550);
                Parede(14, 1750, 150, 1900, 2550);
                elementos.Add(new Prisma("Porta", CategoriaDoPrisma.PortaOuJanela,
                    new RegiaoEmPlanta(Retangulo(200, 0, 900, 150)), z, z + 2100));
            }
            elementos.Add(new Prisma("Viga", CategoriaDoPrisma.Viga, new RegiaoEmPlanta(Retangulo(0, 1800, 1900, 2700)), 5500, 6000));
            var tanque = new PecaLida(TipoDePeca.Tanque, new RegiaoEmPlanta(Retangulo(1300, 2110, 1500, 2310)), 9000, 9800, "Tanque");
            var areas = Array.Empty<RegiaoEmPlanta>();
            PavimentoDaDescida Andar(int z) => new PavimentoDaDescida($"Andar {z}", new PavimentoLido(z, z + 3000, elementos),
                areas, areas, z == 9000 ? new[] { tanque } : Array.Empty<PecaLida>());
            var caminho = new CaminhoDaDescida(Andar(9000), new[] { Andar(6000), Andar(3000), Andar(0) },
                new SaidaDoEsgoto("Subsolo", -3000, false), areas);
            var pedido = new PedidoPorAparelho(caminho, Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, 1,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            var existentes = caminho.Pavimentos.Select(_ => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray();
            return new SessaoDeTransicoes().Planejar(pedido, existentes, null, 80, null, default).Refinar(null, default);
        }

        private static IEnumerable<DependencyObject> Controles(DependencyObject raiz)
        {
            yield return raiz;
            foreach (var filho in LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>())
                foreach (var item in Controles(filho)) yield return item;
        }

        [Fact]
        public void ComparaAoMarcarEPermiteDesfazerUmaEscolhaAnteriorSemAlterarOPlano() => ThreadSta.EmSta(() =>
        {
            var propostas = Propostas();
            var proposta = Assert.Single(propostas.Alteracoes);
            var aceito = propostas.Aplicar(propostas.Alteracoes);
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Janelas.JanelaDeRefinamento", true);
            foreach (bool reabrir in new[] { false, true })
            {
                var args = reabrir ? new object[] { propostas, aceito } : new object[] { propostas };
                var janela = (Window)Activator.CreateInstance(tipo, Membros, null, args, null);
                var controles = Controles(janela).ToList();
                var caixa = Assert.Single(controles.OfType<CheckBox>());
                var conferencia = Assert.Single(controles.OfType<Expander>());
                var detalhes = Assert.IsType<TextBlock>(conferencia.Content);
                Assert.Contains("Compatibilização", conferencia.Header.ToString());
                string antes = detalhes.Text;
                var textos = controles.OfType<TextBlock>().ToList();
                var botoes = controles.OfType<Button>().ToList();
                var aplicar = Assert.Single(botoes, b => b.IsDefault);
                void Clicar(string nome) => Assert.Single(botoes, b => Equals(b.Content, nome))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains(proposta.Nome, AutomationProperties.GetName(caixa));
                Assert.Contains(textos, b => b.Text == proposta.Antes);
                Assert.Contains(textos, b => b.Text == proposta.Depois);
                Assert.Contains(textos, b => b.Text == proposta.Motivo);
                Assert.Contains(botoes, b => b.IsCancel);
                Assert.Equal(reabrir, caixa.IsChecked);
                Assert.False(aplicar.IsEnabled);

                caixa.IsChecked = !reabrir;
                Assert.True(aplicar.IsEnabled);
                var previa = reabrir ? propostas.Original : aceito;
                Assert.NotEqual(antes, detalhes.Text);
                Assert.Contains(Assert.Single(propostas.Conferencia(previa)), detalhes.Text);
                Assert.Contains(textos, b => b.Text.Contains(previa.Plano.Resumo));
                Clicar("Marcar todas");
                Assert.True(caixa.IsChecked);
                Assert.Equal(!reabrir, aplicar.IsEnabled);
                Clicar("Desmarcar todas");
                Assert.False(caixa.IsChecked);
                Assert.Equal(reabrir, aplicar.IsEnabled);
                Assert.Null(tipo.GetProperty("Escolhido", Membros).GetValue(janela));
                Assert.Single(aceito.AlteracoesAceitas);
                Assert.Empty(propostas.Original.AlteracoesAceitas);
                janela.Close();
            }
        });
    }
}
