using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Janelas
{
    internal enum AcaoDaJanelaShafts
    {
        SelecionarPrumadas, AdicionarPonto, LimparPrumadas,
        SelecionarSemShaft, LimparSemShaft, SelecionarSemTubo, LimparSemTubo, SelecionarDestino, LimparDestino,
        LerAlturas, Analisar, CancelarCalculo, MeuPonto, LimparPontos, Inserir, Fechar, ClicarAparelho, LimparAparelhos,
        LevarParaATransicao, Refinar, BuscarAlternativas, VoltarAoTipo
    }

    /// <summary>A janela do Analisar Shafts, ao lado da planta e sem bloquear o Revit. Não chama o Revit: mostra o que recebe,
    /// valida o que o usuário digita e pede o resto à sessão. O que fica ligado sai de <see cref="EstadoDeShafts"/>.</summary>
    internal sealed class JanelaShafts : Window
    {
        private const double AlturaDeTresLinhas = 155;

        private readonly EstadoDeShafts _estado;
        private readonly AjustesDaJanela _ajustes;
        private readonly BarraDaAnalise _barra;
        private readonly ListaMarcavel _locais, _lugares;
        private readonly AltoDaLista _alto = new AltoDaLista();
        private readonly Border _painelDaLista = new Border();
        private ListaMarcavel _lista => (ListaMarcavel)_painelDaLista.Child;
        private readonly DetalhesDoResultado _detalhes;
        private readonly ScrollViewer _rolagemDosDetalhes;
        private readonly RowDefinition _alturaDoAlto = new RowDefinition(), _alturaDaLista = new RowDefinition(),
            _alturaDosDetalhes = new RowDefinition();
        private readonly Button _inserir, _levar, _refinar, _buscar, _voltar;
        private readonly CheckBox _comDesvios = new CheckBox { Content = "Inserir também os desvios", Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right };
        private readonly TextBlock _nota = BlocoDeTexto.Nota();
        private ResultadoDaAnalise _resultado;
        private LocalAnalisado _selecionado;
        private int _pontos;
        private bool _encerrando, _comVolta;
        internal bool BuscandoAlternativas { private get; set; }

        internal JanelaShafts(IntPtr dono, EstadoDeShafts estado)
        {
            _estado = estado;
            Width = 500; MinWidth = 460;
            Height = Math.Min(900, SystemParameters.WorkArea.Height); MinHeight = 420;
            WindowStyle = WindowStyle.ToolWindow; // redimensiona sem os botões de minimizar e maximizar
            ShowInTaskbar = false;
            UseLayoutRounding = true;
            FontFamily = FonteDasJanelas.Familia;
            FontSize = 13;

            _ajustes = new AjustesDaJanela(Pedir, AoMudar, MostrarEstado);
            _barra = new BarraDaAnalise(Pedir);
            _comDesvios.Click += (_, __) => MostrarEstado();
            void AoEscolherLinha()
            {
                if (_lista.Selecionado != null) _detalhes.TirarSelecao();
                AoSelecionar();
            }
            _locais = new ListaDeLocais(MostrarEstado, AoEscolherLinha);
            _lugares = new ListaDeLugares(MostrarEstado, AoEscolherLinha);
            _painelDaLista.Child = _locais;
            _detalhes = new DetalhesDoResultado(() =>
            {
                if (_detalhes.Selecionado != null) _lista.TirarSelecao();
                AoSelecionar();
            });
            _rolagemDosDetalhes = Rolagem(new ScrollViewer { IsTabStop = true }, _detalhes); // no teclado, rola com o foco nela
            AutomationProperties.SetName(_rolagemDosDetalhes, "Detalhes do resultado");
            _levar = GrupoDeEscolha.BotaoPequeno("Levar para a transição", () => Pedir(AcaoDaJanelaShafts.LevarParaATransicao));
            _levar.Margin = new Thickness(0, 0, 8, 0);
            ToolTipService.SetShowOnDisabled(_levar, true);
            _inserir = new Button { Margin = new Thickness(0, 0, 8, 0) };
            _inserir.Click += (_, __) => Pedir(AcaoDaJanelaShafts.Inserir);
            Button BotaoDeEstudo(string titulo, AcaoDaJanelaShafts acao, string ajuda)
            {
                var botao = GrupoDeEscolha.BotaoPequeno(titulo, () => Pedir(acao));
                botao.ToolTip = ajuda;
                AutomationProperties.SetHelpText(botao, ajuda);
                return botao;
            }
            _refinar = BotaoDeEstudo("Refinar soluções", AcaoDaJanelaShafts.Refinar,
                "Compare reservas, bolsas e curvas. Escolha as alterações antes de inserir os shafts.");
            _refinar.Margin = new Thickness(0, 0, 10, 0);
            _buscar = BotaoDeEstudo("Buscar alternativas", AcaoDaJanelaShafts.BuscarAlternativas,
                "Procure outro lugar para o shaft que não passa da primeira laje ou que o plano deixou sem desvio. " +
                "Cada alternativa diz o aviso que traz. Compare antes de aplicar.");
            _buscar.Margin = new Thickness(0, 4, 10, 0);
            _voltar = BotaoDeEstudo("Voltar ao tipo", AcaoDaJanelaShafts.VoltarAoTipo,
                "Mostre de novo a lista do tipo, com o plano, as propostas aceitas e as marcas, sem analisar outra vez.");
            _voltar.Margin = new Thickness(0, 0, 10, 0);
            const string desvios = "Leve também as reservas que o plano propõe para os marcados e para os shafts que já estão no modelo. " +
                "Antes de gravar, a janela mostra o que está pendente.";
            _comDesvios.ToolTip = desvios;
            AutomationProperties.SetHelpText(_comDesvios, desvios);
            Content = Montar();
            MostrarEstado();

            if (dono != IntPtr.Zero) new WindowInteropHelper(this).Owner = dono;
            SourceInitialized += (_, __) => EncostarADireita(new WindowInteropHelper(this).Handle, dono);
            Closing += (_, e) =>
            {
                if (_encerrando) return;
                e.Cancel = true;
                Hide();
                Pedir(AcaoDaJanelaShafts.Fechar);
            };
            // KeyDown, e não PreviewKeyDown: a lista suspensa aberta fica com o Esc dela.
            KeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                if (_estado.Fase == FaseDaAnalise.Calculando || _estado.Fase == FaseDaAnalise.Cancelando)
                    Pedir(AcaoDaJanelaShafts.CancelarCalculo);
                else Close();
            };
        }

        internal event Action<AcaoDaJanelaShafts> Pedido;
        /// <summary>O local da linha escolhida, na lista ou nos descartados. Nulo: nenhuma linha.</summary>
        internal event Action<LocalAnalisado> Selecionado;

        /// <summary>Nulas com um nível por escolher ou algum campo inválido.</summary>
        internal EscolhasDoUsuario Escolhas => _ajustes.Escolhas;
        internal string MotivoParaNaoAnalisar => _ajustes.MotivoParaNaoAnalisar; // nulo quando dá para analisar
        /// <summary>Na ordem da análise.</summary>
        internal IReadOnlyList<LocalAnalisado> Marcados => _lista.Marcados;
        /// <summary>As reservas do plano entram com os marcados. A escolha só vale enquanto falta inserir alguma.</summary>
        internal bool ComDesvios => TemDesvio && _comDesvios.IsChecked == true;
        private bool TemDesvio => _resultado?.Plano != null && new LoteDoTipo(_resultado, _lista.Marcaveis).Reservas.Count > 0;
        internal LocalAnalisado LugarParaTransicao { get; private set; }
        internal IReadOnlyList<LocalAnalisado> GrupoParaTransicao { get; private set; }
        internal bool PlanejarTransicoes => _ajustes.PlanejarTransicoes;
        internal OpcaoDeTransicao PlanoParaTransicao { get; private set; }
        internal ResultadoDaAnalise Resultado => _resultado;

        /// <param name="niveis">Em ordem de cota.</param>
        internal void MostrarNiveis(IReadOnlyList<(int Id, string Nome, double NivelMm)> niveis, int analisado, int? acima,
            int? abaixo) => Atualizar(() => _ajustes.MostrarNiveis(niveis, analisado, acima, abaixo));

        /// <param name="contados">Os ids dos níveis que são pavimento com cada escolha de papéis. A janela a chama a cada troca, fora do
        /// contexto da API.</param>
        internal void MostrarPavimentos(Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> contados) =>
            Atualizar(() => _ajustes.MostrarPavimentos(contados));

        internal void MostrarFontes(IReadOnlyList<(string Id, string Nome, PapelDaFonte Sugerido)> fontes) =>
            Atualizar(() => _ajustes.MostrarFontes(fontes));

        internal void MostrarPrumadas(IReadOnlyList<PrumadaDeEntrada> prumadas) => Atualizar(() => _ajustes.MostrarPrumadas(prumadas));

        /// <param name="vagas">As lidas do modelo.</param>
        internal void MostrarAreas(int semShaft, int semTubo, int destinos, int vagas) =>
            Atualizar(() => _ajustes.MostrarAreas(semShaft, semTubo, destinos, vagas));

        internal void MostrarPontos(int pontos) => Atualizar(() => _pontos = pontos);

        internal void MostrarAparelhos(IReadOnlyList<int> niveis) => Atualizar(() => _ajustes.NiveisDosAparelhos = niveis);

        internal void NaTransicao(int analisado, int acima, int? abaixo)
        {
            _estado.EsquecerResultado();
            Atualizar(() => _ajustes.NaTransicao(analisado, acima, abaixo));
        }

        /// <param name="sim">Há um estudo do tipo guardado.</param>
        internal void OferecerVolta(bool sim) => Atualizar(() => _comVolta = sim);

        /// <summary>O que o usuário digitou e escolheu nos ajustes. A ação devolvida põe tudo de volta.</summary>
        internal Action GuardarAjustes() => _ajustes.Guardar();

        /// <param name="atual">Falso quando a análise guardada não vale mais para inserir.</param>
        internal void VoltarAoTipo(ResultadoDaAnalise resultado, IReadOnlyList<LocalAnalisado> marcados, bool atual)
        {
            _estado.Retomar(atual);
            AtualizarResultado(resultado, marcados);
        }

        /// <summary>Nulas sem leitura.</summary>
        internal void MostrarAlturas(AlturasDoPavimento analisado, AlturasDoPavimento abaixo) =>
            Atualizar(() => _ajustes.MostrarAlturas(analisado, abaixo));

        /// <summary>Depois de o estado receber a volta do cálculo: fora de um resultado, a lista fica vazia.</summary>
        internal void MostrarResultado(ResultadoDaAnalise resultado) =>
            Atualizar(() => TrocarResultado(resultado, Array.Empty<LocalAnalisado>()));

        /// <summary>O mesmo estudo depois de refinar, de aceitar uma alternativa ou de inserir.</summary>
        /// <param name="marcados">As linhas que seguem marcadas, se ainda estiverem no mesmo lugar.</param>
        internal void AtualizarResultado(ResultadoDaAnalise resultado, IReadOnlyList<LocalAnalisado> marcados) =>
            Atualizar(() => TrocarResultado(resultado, marcados));

        /// <param name="texto">Recusa, falha ou instrução. Nulo limpa.</param>
        internal void MostrarMensagem(string texto) => _barra.Dizer(texto);

        /// <param name="fracao">De 0 a 1.</param>
        internal void MostrarProgresso(double fracao) => _barra.Avancar(fracao);

        /// <summary>Depois de cada mudança do estado.</summary>
        internal void MostrarEstado()
        {
            bool comResultado = _estado.Refinando || _estado.Fase == FaseDaAnalise.ComResultado || _estado.Fase == FaseDaAnalise.Desatualizada;
            if (!_estado.PodeInserir) EsquecerTransicao();
            bool calculando = _estado.Fase == FaseDaAnalise.Calculando || _estado.Fase == FaseDaAnalise.Cancelando;
            if (!comResultado && calculando)
            {
                // A lista só se esconde: se o usuário cancelar, ela volta com as marcas.
                _lista.TirarSelecao();
                _detalhes.TirarSelecao();
            }
            else if (!comResultado && _resultado != null) TrocarResultado(null, Array.Empty<LocalAnalisado>());
            _painelDaLista.Visibility = comResultado || !calculando ? Visibility.Visible : Visibility.Collapsed;
            _alto.Ligar(comResultado);
            int marcados = Marcados.Count;
            // Um botão azul só, o do próximo passo.
            bool faltaInserir = _estado.PodeInserir && (_lista.Marcaveis.Count > 0 || TemDesvio);
            int soReservas = marcados == 0 && ComDesvios ? new LoteDoTipo(_resultado, Marcados).Reservas.Count : 0;

            _ajustes.IsEnabled = _estado.PodeAnalisar;
            _ajustes.LigarLeitura(_estado.Fase == FaseDaAnalise.ComResultado ? _resultado?.Resumo : null);
            _nota.Text = (_resultado == null ? _ajustes.PorAparelho : _lista == _lugares)
                ? "A análise por aparelho não traça os ramais. Confira a descida, as bolsas e a fixação dos tubos."
                : "O comprimento não inclui ventilação do desvio, inspeção nem dimensionamento do tubo. " +
                    "A rota é um estudo: as curvas e as conexões se conferem no lançamento.";
            _barra.Mostrar(_estado, _ajustes.MotivoParaNaoAnalisar, Situacao(marcados), _pontos, !faltaInserir);
            _inserir.Content = soReservas > 0 ? $"Inserir reservas ({soReservas})" : $"Inserir marcados ({marcados})";
            void MostrarEstudo(Button botao, bool disponivel, bool ligado)
            {
                botao.Visibility = disponivel ? Visibility.Visible : Visibility.Collapsed;
                BotoesDasJanelas.Ligar(botao, disponivel && ligado, _lista);
            }
            MostrarEstudo(_refinar, _resultado?.PodeRefinar == true, _estado.PodeInserir);
            MostrarEstudo(_buscar, _resultado?.PodeBuscarAlternativas == true, _estado.PodeInserir);
            MostrarEstudo(_voltar, _comVolta, _estado.PodeAnalisar);
            _comDesvios.Visibility = TemDesvio ? Visibility.Visible : Visibility.Collapsed;
            _comDesvios.IsEnabled = _estado.PodeInserir;
            BotoesDasJanelas.Ligar(_inserir, _estado.PodeInserir && marcados + soReservas > 0, _lista);
            _inserir.Style = faltaInserir ? BotoesDasJanelas.Primario : BotoesDasJanelas.Secundario;
            LigarTransicao();

            DividirAltura(comResultado);
            string nivel = _ajustes.NivelAnalisado;
            Title = nivel == null ? "Analisar Shafts" : "Analisar Shafts · " + nivel;
        }

        private void DividirAltura(bool comResultado)
        {
            _alturaDoAlto.Height = _alto.Visibility == Visibility.Visible ? new GridLength(3, GridUnitType.Star) : GridLength.Auto;
            bool comLinhas = comResultado && _lista.Quantidade > 0;
            _alturaDaLista.Height = comLinhas ? new GridLength(3, GridUnitType.Star) : GridLength.Auto;
            _alturaDaLista.MinHeight = comLinhas ? AlturaDeTresLinhas : 0;
            _alturaDosDetalhes.Height = comResultado ? new GridLength(2, GridUnitType.Star) : GridLength.Auto;
            _rolagemDosDetalhes.Visibility = comResultado ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Só ele fecha de verdade: o X, o Esc e o Fechar escondem a janela e pedem à sessão.</summary>
        internal void Encerrar() { _encerrando = true; Close(); }

        private void Pedir(AcaoDaJanelaShafts acao)
        {
            if (acao == AcaoDaJanelaShafts.LevarParaATransicao)
            {
                LugarParaTransicao = _selecionado;
                PlanoParaTransicao = _detalhes.Sugestao;
                GrupoParaTransicao = new[] { _selecionado }.Concat(_detalhes.Parceiras).ToList();
            }
            if (acao == AcaoDaJanelaShafts.Analisar) _ajustes.EsquecerSaidaPerdida(); // quem analisa já a leu
            Pedido?.Invoke(acao);
        }

        private void AoMudar() { _estado.Mudou(); MostrarEstado(); }

        private void Atualizar(Action mostrar) { mostrar(); MostrarEstado(); }

        private void TrocarResultado(ResultadoDaAnalise resultado, IReadOnlyList<LocalAnalisado> marcados)
        {
            _resultado = resultado;
            var proxima = resultado?.Resumo != null || resultado?.Locais.Any(l => l.Lugar != null) == true ? _lugares : _locais;
            if (proxima != _lista)
            {
                _lista.Mostrar(null, Array.Empty<LocalAnalisado>());
                _painelDaLista.Child = proxima;
            }
            _alto.Mostrar(resultado?.Quadro);
            _lista.Mostrar(resultado, marcados);
            _detalhes.Mostrar(resultado);
        }

        // Uma linha por vez: escolher numa tabela tira a escolha da outra, e a troca chega à sessão uma vez só.
        private void AoSelecionar()
        {
            LocalAnalisado local = _lista.Selecionado ?? _detalhes.Selecionado;
            if (local == _selecionado) return;
            _selecionado = local;
            _detalhes.OferecerGrupo(local, _resultado, AoMudarGrupo);
            AoMudarGrupo();
            if (local?.Lugar != null) _rolagemDosDetalhes.ScrollToTop();
            _detalhes.Detalhar(local);
            Selecionado?.Invoke(local);
        }

        private void AoMudarGrupo()
        {
            EsquecerTransicao();
            LigarTransicao();
        }

        private void EsquecerTransicao()
        {
            // O Revit pode estar ocupado quando muda uma marca ou a linha escolhida.
            LugarParaTransicao = null;
            GrupoParaTransicao = null;
            PlanoParaTransicao = null;
        }

        private void LigarTransicao()
        {
            string motivo = _estado.Fase == FaseDaAnalise.Desatualizada ? TextoDeShafts.AnaliseDesatualizada
                : TubosDaTransicao.MotivoParaNaoLevar(_selecionado);
            if (motivo == null && _detalhes.Parceiras.Count > 0)
                motivo = TubosDaTransicao.MotivoDoGrupo(new[] { _selecionado }.Concat(_detalhes.Parceiras).ToList());
            _levar.ToolTip = motivo;
            AutomationProperties.SetHelpText(_levar, motivo ?? "");
            BotoesDasJanelas.Ligar(_levar, _estado.PodeInserir && motivo == null, _lista);
        }

        private string Situacao(int marcados) => _estado.Fase switch
        {
            FaseDaAnalise.Calculando when _estado.Refinando => BuscandoAlternativas ? "Buscando alternativas…" : "Refinando soluções…",
            FaseDaAnalise.Calculando => "Calculando…",
            FaseDaAnalise.Cancelando => "Cancelando…",
            FaseDaAnalise.Desatualizada => "O modelo ou uma escolha mudou. Analise de novo antes de inserir.",
            // As marcas também: quem marca com o Espaço só ouve o que muda aqui.
            FaseDaAnalise.ComResultado when _lista.Quantidade > 0 =>
                $"{_lista.Quantidade} {(_lista.Quantidade == 1 ? "local" : "locais")} na lista" +
                (marcados == 0 ? "" : marcados == 1 ? ", 1 marcado" : $", {marcados} marcados") +
                (_resultado.Conferido ? "." : ". Resultado não conferido: veja as pendências.") +
                (_pontos > _resultado.Locais.Count(l => l.Local.DoUsuario) ? " Cliques de Meu ponto no mesmo lugar dividem a linha." : "") +
                (_resultado.Avisos.Count == 0 ? "" : " Leia os avisos da análise, abaixo dos descartados."),
            _ => null, // a lista vazia já diz por quê
        };

        private static ScrollViewer Rolagem(ScrollViewer rolagem, FrameworkElement conteudo)
        {
            conteudo.Margin = new Thickness(0, 0, 10, 8); // longe da barra de rolagem
            rolagem.Content = conteudo;
            rolagem.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            return rolagem;
        }

        // Sobre uma lista suspensa com foco, a roda do WPF troca a opção: o nível mudaria sem o usuário ver.
        private sealed class RolagemDosAjustes : ScrollViewer
        {
            protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
            {
                if (Mouse.Captured == null) OnMouseWheel(e); // com a lista aberta, a roda é dela
            }
        }

        private Grid Montar()
        {
            var fechar = new Button { Content = "Fechar", Style = BotoesDasJanelas.Secundario };
            fechar.Click += (_, __) => Close();
            var botoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 8, 0, 0) };
            botoes.Children.Add(_levar);
            botoes.Children.Add(_inserir);
            botoes.Children.Add(fechar);
            var rodape = new StackPanel();
            var estudo = new DockPanel();
            var acoes = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            acoes.Children.Add(_refinar);
            acoes.Children.Add(_buscar);
            acoes.Children.Add(_voltar);
            estudo.Children.Add(acoes);
            estudo.Children.Add(_nota);
            rodape.Children.Add(estudo);
            rodape.Children.Add(_comDesvios);
            rodape.Children.Add(botoes);

            // Ocupa só o que tem a dizer. Na tela baixa, rola: os botões de baixo não podem sair da janela.
            _alto.VerticalAlignment = VerticalAlignment.Top;
            _alto.SizeChanged += (_, __) => _alturaDoAlto.MaxHeight = _alto.ActualHeight + _alto.Margin.Bottom;
            var rolagemDoAlto = new ScrollViewer { Content = _alto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

            var grade = new Grid { Margin = new Thickness(16, 12, 16, 12) };
            foreach (var (bloco, altura) in new (UIElement, RowDefinition)[]
            {
                (Rolagem(new RolagemDosAjustes { Focusable = false }, _ajustes),
                    new RowDefinition { Height = new GridLength(2, GridUnitType.Star) }),
                (Separado(_barra), new RowDefinition { Height = GridLength.Auto }),
                (rolagemDoAlto, _alturaDoAlto), (_painelDaLista, _alturaDaLista), (_rolagemDosDetalhes, _alturaDosDetalhes),
                (Separado(rodape), new RowDefinition { Height = GridLength.Auto }),
            })
            {
                Grid.SetRow(bloco, grade.RowDefinitions.Count);
                grade.RowDefinitions.Add(altura);
                grade.Children.Add(bloco);
            }
            return grade;
        }

        // A linha mostra onde termina o que rola.
        private static Border Separado(UIElement bloco) => new Border { Child = bloco, BorderBrush = SystemColors.ControlLightBrush,
            BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 10, 0, 0) };

        // Na tela em que o Revit está. Se não couber, o que fica à vista é a barra de título.
        private static void EncostarADireita(IntPtr janela, IntPtr dono)
        {
            if (!JanelaNativa.Area(dono, out AreaViewportRamal revit) || !JanelaNativa.Area(janela, out AreaViewportRamal area)) return;
            JanelaNativa.MoverSemAtivar(janela, revit.Direita - (area.Direita - area.Esquerda),
                Math.Max(revit.Topo, revit.Base - (area.Base - area.Topo)));
        }
    }
}
