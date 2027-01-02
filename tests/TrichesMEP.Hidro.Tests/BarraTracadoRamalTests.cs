using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;
using static TrichesMEP.Hidro.Tests.ThreadSta;

namespace TrichesMEP.Hidro.Tests
{
    [Collection(UmaPorVez)]
    public sealed class BarraTracadoRamalTests
    {
        private const BindingFlags Membros = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string Area = "TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.";

        private sealed class Barra : IDisposable
        {
            private readonly Window _janela;
            internal readonly HwndSource Tela;
            internal readonly List<OpcoesTracadoRamal> Aplicadas = new List<OpcoesTracadoRamal>();
            internal readonly List<AcaoTracadoRamal> Acoes = new List<AcaoTracadoRamal>();

            internal Barra()
            {
                var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType(Area + "BarraTracadoRamal", true);
                _janela = (Window)Activator.CreateInstance(tipo, Membros, null, new object[] {
                    IntPtr.Zero, new Action<AcaoTracadoRamal>(Acoes.Add), new Action<OpcoesTracadoRamal>(Aplicadas.Add) }, null);
                var raiz = (FrameworkElement)_janela.Content;
                raiz.Width = 448;
                Tela = new HwndSource(new HwndSourceParameters("Ramal") { WindowStyle = unchecked((int)0x80000000) })
                    { SizeToContent = SizeToContent.WidthAndHeight, RootVisual = raiz };
                Chamar("DefinirOpcoes", new OpcoesTracadoRamal(1.25, 100, false));
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                raiz.UpdateLayout();
            }

            internal T Campo<T>(string nome) => Assert.IsType<T>(_janela.GetType().GetField(nome, Membros).GetValue(_janela));
            internal TextBox Dn => Campo<TextBox>("_campoDn");
            internal TextBox Inclinacao => Campo<TextBox>("_campoInclinacao");
            internal CheckBox Contra => Campo<CheckBox>("_caixaContraEscoamento");
            internal Button Aplicar => Campo<Button>("_aplicarParametros");
            internal bool Editando => (bool)_janela.GetType().GetProperty("EditandoParametros", Membros).GetValue(_janela);
            internal void Chamar(string nome, params object[] argumentos) =>
                _janela.GetType().GetMethod(nome, Membros).Invoke(_janela, argumentos);
            internal void Atualizar() =>
                Chamar("Atualizar", TextoTracadoRamal.Painel(new EstadoTracadoRamal(), 0, null, false, null, null));
            public void Dispose() => Tela.Dispose();
        }

        [Fact]
        public void SoAlteracaoExternaDoMesmoDocumentoInvalidaASessaoMesmoDepoisDeUmaFalha()
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType(Area + "SessaoTracadoRamal", true);
            var sessao = FormatterServices.GetUninitializedObject(tipo);
            var alteracao = tipo.GetMethod("ConferirAlteracao", Membros);
            var invalidada = tipo.GetField("_invalidada", Membros);
            Action desfazer = () =>
            {
                alteracao.Invoke(sessao, new object[] { true });
                Assert.False((bool)invalidada.GetValue(sessao));
                throw new InvalidOperationException("Ligação recusada");
            };
            var falha = Assert.Throws<TargetInvocationException>(() =>
                tipo.GetMethod("Montando", Membros).Invoke(sessao, new object[] { desfazer }));
            Assert.IsType<InvalidOperationException>(falha.InnerException);
            alteracao.Invoke(sessao, new object[] { false });
            Assert.False((bool)invalidada.GetValue(sessao));
            alteracao.Invoke(sessao, new object[] { true });
            Assert.True((bool)invalidada.GetValue(sessao));
        }

        [Fact]
        public void DesfazerTrechoSoPedeAReversaoComPassoLivreEForaDaMontagem() => EmSta(() =>
        {
            using var barra = new Barra();
            var desfazer = barra.Campo<Button>("_desfazerTrecho");
            Assert.Equal("Desfazer trecho", desfazer.Content);
            Assert.False(desfazer.IsEnabled);
            Keyboard.Focus(barra.Dn);
            barra.Chamar("AtualizarDesfazer", true, false, false);
            Assert.Same(barra.Dn, Keyboard.FocusedElement);
            Assert.True(desfazer.IsEnabled);
            barra.Chamar("AtualizarDesfazer", true, true, false);
            Assert.False(desfazer.IsEnabled);
            desfazer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Empty(barra.Acoes);
            barra.Chamar("AtualizarDesfazer", true, false, false);
            desfazer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AcaoTracadoRamal.DesfazerTrecho, Assert.Single(barra.Acoes));
            Assert.Empty(barra.Aplicadas);
            barra.Chamar("AtualizarDesfazer", false, false, false);
            Assert.False(desfazer.IsEnabled);
        });

        [Fact]
        public void DesfazerTrechoOrientaCtrlZSomenteQuandoRestaAPrimeiraDerivacao() => EmSta(() =>
        {
            using var barra = new Barra();
            var desfazer = barra.Campo<Button>("_desfazerTrecho");
            barra.Chamar("AtualizarDesfazer", false, false, true);
            Assert.False(desfazer.IsEnabled);
            Assert.True(ToolTipService.GetShowOnDisabled(desfazer));
            Assert.Contains("Ctrl+Z", Assert.IsType<string>(desfazer.ToolTip));
            barra.Chamar("AtualizarDesfazer", true, false, false);
            Assert.True(desfazer.IsEnabled);
            Assert.DoesNotContain("Ctrl+Z", Assert.IsType<string>(desfazer.ToolTip));
            barra.Chamar("AtualizarDesfazer", false, false, true);
            Assert.False(desfazer.IsEnabled);
            Assert.Contains("Ctrl+Z", Assert.IsType<string>(desfazer.ToolTip));
        });

        [Theory]
        [InlineData("75,5", "1.75")]
        [InlineData("75.5", "1,75")]
        public void AplicarLeOsDoisFormatosESoAlteraOsParametros(string dn, string inclinacao) => EmSta(() =>
        {
            using var barra = new Barra();
            barra.Campo<TextBlock>("_diametro");
            barra.Campo<TextBlock>("_inclinacao");
            barra.Dn.Text = dn;
            barra.Inclinacao.Text = inclinacao;
            barra.Contra.IsChecked = true;
            barra.Atualizar();
            Assert.Empty(barra.Aplicadas);
            barra.Aplicar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var opcoes = Assert.Single(barra.Aplicadas);
            Assert.Equal(75.5, opcoes.DiametroMm);
            Assert.Equal(1.75, opcoes.DeclividadePercentual);
            Assert.True(opcoes.ContraEscoamento);
            Assert.Empty(barra.Acoes);
        });

        [Fact]
        public void AtualizarPreservaFocoERascunhoEEnterDoCampoNaoConfirmaARota() => EmSta(() =>
        {
            using var barra = new Barra();
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType(Area + "EntradaViewportRamal", true);
            var editavel = tipo.GetMethod("Editavel", BindingFlags.Static | BindingFlags.NonPublic);
            var entrada = new EntradaTracadoRamal();
            foreach (var campo in new[] { barra.Dn, barra.Inclinacao })
            {
                Keyboard.Focus(campo);
                barra.Atualizar();
                Assert.Same(campo, Keyboard.FocusedElement);
                Assert.True(barra.Editando);
                bool noCampo = (bool)editavel.Invoke(null, new object[] { barra.Tela.Handle });
                Assert.True(noCampo);
                foreach (int tecla in new[] { EntradaTracadoRamal.Espaco, EntradaTracadoRamal.Enter, 0x31 })
                {
                    entrada.Habilitar();
                    var decisao = entrada.Processar(0x100, tecla, false, false, true, noCampo);
                    Assert.False(decisao.Consumir);
                    Assert.Equal(AcaoTracadoRamal.Nenhuma, decisao.Acao);
                }
            }
            barra.Inclinacao.Text = "2,25";
            barra.Atualizar();
            var enter = new KeyEventArgs(Keyboard.PrimaryDevice, barra.Tela, 0, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            barra.Inclinacao.RaiseEvent(enter);
            Assert.True(enter.Handled);
            Assert.Equal(2.25, Assert.Single(barra.Aplicadas).DeclividadePercentual);
            Assert.Empty(barra.Acoes);
        });

        [Fact]
        public void RecusaMantemOFocoEAceitePermiteRetomarAPrevia() => EmSta(() =>
        {
            using var barra = new Barra();
            Keyboard.Focus(barra.Dn);
            barra.Chamar("AvisarAjuste", "DN incompatível com a ponta.");
            Assert.Same(barra.Dn, Keyboard.FocusedElement);
            barra.Chamar("DefinirOpcoes", new OpcoesTracadoRamal(1, 100, false));
            Assert.False(barra.Editando);
            Assert.False(Keyboard.FocusedElement is TextBox);
            Assert.Empty(barra.Acoes);
        });

        [Fact]
        public void MudarSoOSentidoPreservaAPrecisaoDaInclinacao() => EmSta(() =>
        {
            using var barra = new Barra();
            const double queda = 1.234567891234567;
            barra.Chamar("DefinirOpcoes", new OpcoesTracadoRamal(queda, 50, false));
            barra.Contra.IsChecked = true;
            barra.Aplicar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(queda, Assert.Single(barra.Aplicadas).DeclividadePercentual);
        });

        [Fact]
        public void MontagemSuspendeAEdicaoSemPerderORascunho() => EmSta(() =>
        {
            using var barra = new Barra();
            barra.Inclinacao.Text = "1,7";
            barra.Chamar("HabilitarAjustes", false);
            Assert.False(barra.Dn.IsEnabled);
            Assert.False(barra.Inclinacao.IsEnabled);
            Assert.False(barra.Contra.IsEnabled);
            Assert.False(barra.Aplicar.IsEnabled);
            barra.Aplicar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Empty(barra.Aplicadas);
            barra.Chamar("HabilitarAjustes", true);
            Assert.True(barra.Aplicar.IsEnabled);
            barra.Aplicar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1.7, Assert.Single(barra.Aplicadas).DeclividadePercentual);
        });

        [Theory]
        [InlineData("", "1")]
        [InlineData("0", "1")]
        [InlineData("50", "-2")]
        [InlineData("50", "NaN")]
        public void EntradaInvalidaMantemAvisoAteEditarSemPedirMontagem(string dn, string inclinacao) => EmSta(() =>
        {
            using var barra = new Barra();
            barra.Dn.Text = dn;
            barra.Inclinacao.Text = inclinacao;
            barra.Aplicar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            barra.Atualizar();
            var aviso = barra.Campo<TextBlock>("_avisoAjuste");
            Assert.False(string.IsNullOrWhiteSpace(aviso.Text));
            Assert.Empty(barra.Aplicadas);
            Assert.Empty(barra.Acoes);
            barra.Dn.Text = "100";
            barra.Inclinacao.Text = "1";
            Assert.Equal(Visibility.Collapsed, aviso.Visibility);
        });
    }
}
