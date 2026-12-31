using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Tudo o que o usuário escolhe antes de analisar, na ordem da tela.</summary>
    internal sealed class AjustesDaJanela : StackPanel
    {
        private const double DnPadraoDoPontoMm = 100, MmPorMetro = 1000;

        private readonly NiveisEFontes _niveis;
        private readonly GrupoDeAparelhos _aparelhos;
        private readonly GrupoDeEscolha _prumadas, _semShaft, _semTubo, _destinos;
        private readonly TextBlock _nomesDasPrumadas = BlocoDeTexto.Nota(), _sugerido = BlocoDeTexto.Nota(), _justo = BlocoDeTexto.Nota();
        private readonly ComboBox _redeDoPonto;
        private readonly CampoDeNumero _dnDoPonto, _largura, _profundidade, _declividade, _descida;
        private readonly AlturasDaJanela _analisado, _abaixo;
        private readonly Button _lerAlturas;
        private IReadOnlyList<PrumadaDeEntrada> _prumadasEscolhidas;
        private DimensoesDoShaft _sugestao;

        /// <param name="aoDigitarODn">O DN do ponto só vale para o próximo clique: não desatualiza a análise, mas o inválido desliga
        /// o Analisar.</param>
        internal AjustesDaJanela(Action<AcaoDaJanelaShafts> pedir, Action aoMudar, Action aoDigitarODn)
        {
            CampoDeNumero Campo(string rotulo, LeituraDeNumero ler, string oQueDigitar, TextBlock padrao) =>
                new CampoDeNumero(rotulo, rotulo, ler, oQueDigitar, padrao, aoMudar);
            CampoDeNumero DoTamanho(string rotulo, string oQueDigitar, TextBlock aoLado) =>
                new CampoDeNumero(rotulo, rotulo, LerMetros, oQueDigitar, aoLado, () => { MostrarJusto(); aoMudar(); });
            GrupoDeEscolha Area(string nome, AcaoDaJanelaShafts escolher, AcaoDaJanelaShafts limpar) =>
                new GrupoDeEscolha(nome, () => pedir(limpar), ("Escolher", () => pedir(escolher)));

            // Trocado um nível ou um papel, as alturas mostradas são de outra leitura.
            _aparelhos = new GrupoDeAparelhos(pedir, aoMudar);
            _niveis = new NiveisEFontes(() => { MostrarAlturas(null, null); aoMudar(); }, aoMudar, _aparelhos);
            _prumadas = new GrupoDeEscolha("Prumadas", () => pedir(AcaoDaJanelaShafts.LimparPrumadas),
                ("Selecionar tubos", () => pedir(AcaoDaJanelaShafts.SelecionarPrumadas)),
                ("Clicar ponto", () => pedir(AcaoDaJanelaShafts.AdicionarPonto))) { Margin = new Thickness(0, 12, 0, 2) };
            TextElement.SetFontWeight(_prumadas, FontWeights.SemiBold); // a linha serve de título
            _redeDoPonto = new ComboBox { ItemsSource = Enum.GetValues(typeof(RedeDaPrumada)).Cast<RedeDaPrumada>()
                .Select(r => new Opcao<RedeDaPrumada>(r, TextoDeShafts.DaRede(r))).ToList(), SelectedIndex = 0 };
            const string dn = "DN do ponto (mm)";
            _dnDoPonto = new CampoDeNumero(dn, dn, CampoDeNumero.LerPositivo, "Digite o DN em milímetros, como 100.",
                BlocoDeTexto.Nota($"Vazio: {DnPadraoDoPontoMm} mm"), aoDigitarODn);
            _semShaft = Area("Sem shaft", AcaoDaJanelaShafts.SelecionarSemShaft, AcaoDaJanelaShafts.LimparSemShaft);
            _semTubo = Area("Sem shaft e sem tubo", AcaoDaJanelaShafts.SelecionarSemTubo, AcaoDaJanelaShafts.LimparSemTubo);
            _destinos = Area("Destino, opcional", AcaoDaJanelaShafts.SelecionarDestino, AcaoDaJanelaShafts.LimparDestino);
            _lerAlturas = GrupoDeEscolha.BotaoPequeno("Ler alturas", () => pedir(AcaoDaJanelaShafts.LerAlturas));
            _lerAlturas.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(_lerAlturas, Dock.Right);
            var alturas = new DockPanel();
            alturas.Children.Add(_lerAlturas);
            alturas.Children.Add(BlocoDeTexto.Titulo("Alturas"));
            _analisado = new AlturasDaJanela("pavimento analisado", aoMudar);
            _abaixo = new AlturasDaJanela("pavimento de baixo", aoMudar) { Margin = new Thickness(0, 8, 0, 0) };
            _largura = DoTamanho("Largura (m)", "Digite a largura em metros, como 0,53.", _sugerido);
            _profundidade = DoTamanho("Profundidade (m)", "Digite a profundidade em metros, como 0,21.", BlocoDeTexto.Nota());
            BlocoDeTexto.Trocar(_justo, null);
            _declividade = Campo("Declividade (%)", DeclividadeRamal.TentarLer, "Digite um percentual positivo, como 1,5.",
                BlocoDeTexto.Nota("Vazio: a mínima de cada DN. Abaixo da mínima do DN, vale a mínima."));
            _descida = Campo("Descida da curva (mm)", CampoDeNumero.LerNumero, "Digite a descida em milímetros, como 80.",
                BlocoDeTexto.Nota($"Vazio: {AnaliseDeShafts.DescidaPadraoMm} mm"));
            foreach (UIElement bloco in new UIElement[]
            {
                _niveis,
                _prumadas, _nomesDasPrumadas,
                LinhaDeCampo.Montar(new Grid(), "Rede do ponto", _redeDoPonto, new GridLength(110)), _dnDoPonto,
                BlocoDeTexto.Titulo("Áreas"), _semShaft, _semTubo, _destinos,
                alturas, _analisado, _abaixo,
                BlocoDeTexto.Titulo("Tamanho do shaft e queda"), _largura, _profundidade, _justo, _declividade, _descida,
            }) Children.Add(bloco);
            MostrarPrumadas(new PrumadaDeEntrada[0]);
            MostrarAreas(0, 0, 0, 0);
            MostrarAlturas(null, null);
        }

        /// <summary>Nulo enquanto a sessão não mostra os níveis.</summary>
        internal string NivelAnalisado => _niveis.Analisado?.ToString();
        internal IReadOnlyList<int> NiveisDosAparelhos { private get; set; } = Array.Empty<int>();
        internal bool PorAparelho => _prumadasEscolhidas.Count == 0 && _niveis.Saida != null;
        internal bool PlanejarTransicoes => PorAparelho && _aparelhos.PlanejarTransicoes;

        /// <summary>Nulas com um nível por escolher ou algum campo inválido.</summary>
        internal EscolhasDoUsuario Escolhas
        {
            get
            {
                if (!(_niveis.Analisado?.Valor is int analisado) || !(_niveis.Acima is int acima) || _niveis.FaltaAbaixo ||
                    Invalido != null) return null;
                return new EscolhasDoUsuario(analisado, acima, _niveis.Abaixo, _niveis.Saida, _niveis.Conferidos,
                    _niveis.PavimentoDaSaida, _niveis.PapelPorFonte, ((Opcao<RedeDaPrumada>)_redeDoPonto.SelectedItem).Valor,
                    _dnDoPonto.Valor ?? DnPadraoDoPontoMm, _declividade.Valor, _analisado.Informadas,
                    ComDestino ? _abaixo.Informadas : AlturasInformadas.Nenhuma, Dimensoes,
                    _descida.Valor ?? AnaliseDeShafts.DescidaPadraoMm, _aparelhos.Tipo, _aparelhos.TubosDeEsgoto,
                    _aparelhos.TubosDePluvial, _largura.Valor, _profundidade.Valor);
            }
        }

        /// <summary>A primeira pendência, na ordem em que se resolvem; nulo quando pode. O que depende do modelo quem recusa é a
        /// análise.</summary>
        internal string MotivoParaNaoAnalisar
        {
            get
            {
                if (_niveis.SemNivelAcima)
                    return $"Não há nível acima de {_niveis.Analisado}. Escolha outro nível analisado, ou crie o nível do teto no Revit, " +
                        "feche a janela e abra a ferramenta de novo.";
                if (_niveis.Acima == null) return "Escolha o nível de cima.";
                if (_niveis.Analisado == null) return "Escolha o nível analisado.";
                if (_niveis.FaltaAbaixo) return "Escolha o nível de baixo, ou Nenhum.";
                if (_niveis.Pulado is string pulado) return pulado;
                if (Invalido is CampoDeNumero campo) return $"Corrija o campo {campo.Nome}.";
                if (PorAparelho) return null;
                if (_prumadasEscolhidas.Count == 0)
                    return "Escolha as prumadas ou, para achar um lugar por aparelho, informe onde o esgoto sai.";
                if (!_prumadasEscolhidas.Any(p => p.TemRota)) return "Indique ao menos uma prumada de esgoto, gordura ou serviço.";
                return _analisado.Falta ?? (ComDestino ? _abaixo.Falta : null);
            }
        }

        private bool ComDestino => _destinos.Quantidade > 0;

        // O campo vazio vale o sugerido, que só existe com prumada. Nulas quando falta um dos dois lados.
        private DimensoesDoShaft Dimensoes
        {
            get
            {
                double? larguraMm = _largura.Valor ?? _sugestao?.LarguraMm;
                double? profundidadeMm = _profundidade.Valor ?? _sugestao?.ProfundidadeMm;
                return larguraMm == null || profundidadeMm == null ? null : new DimensoesDoShaft(larguraMm.Value, profundidadeMm.Value);
            }
        }

        // O pavimento de baixo só conta quando aparece.
        private CampoDeNumero Invalido => new[] { _dnDoPonto }.Concat(_analisado.Campos)
            .Concat(ComDestino ? _abaixo.Campos : new CampoDeNumero[0])
            .Concat(new[] { _largura, _profundidade, _declividade, _descida }).FirstOrDefault(c => c.Invalido);

        internal void MostrarNiveis(IReadOnlyList<(int Id, string Nome, double NivelMm)> niveis, int analisado, int? acima,
            int? abaixo) => _niveis.MostrarNiveis(niveis, analisado, acima, abaixo);

        internal void MostrarPavimentos(Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> contados) =>
            _niveis.MostrarPavimentos(contados);

        internal void EsquecerSaidaPerdida() => _niveis.EsquecerSaidaPerdida();

        internal void NaTransicao(int analisado, int acima, int? abaixo)
        {
            _aparelhos.DesmarcarPlanejamento();
            _niveis.NaTransicao(analisado, acima, abaixo);
            _largura.Limpar();
            _profundidade.Limpar();
            _analisado.Limpar();
            _abaixo.Limpar();
            MostrarAlturas(null, null);
        }

        /// <summary>O que o usuário digitou e escolheu, menos a rede e o DN do próximo ponto e o papel das fontes. A ação devolvida põe tudo
        /// de volta. As alturas lidas são outras: quem tem a leitura as mostra depois.</summary>
        internal Action Guardar()
        {
            Action repor = _niveis.Guardar() + _aparelhos.Guardar() + _analisado.Guardar() + _abaixo.Guardar();
            foreach (var campo in new[] { _largura, _profundidade, _declividade, _descida }) repor += campo.Guardar();
            return repor + (() => MostrarAlturas(null, null));
        }

        internal void MostrarFontes(IReadOnlyList<(string Id, string Nome, PapelDaFonte Sugerido)> fontes) => _niveis.MostrarFontes(fontes);

        internal void MostrarPrumadas(IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            _prumadasEscolhidas = prumadas;
            _prumadas.Mostrar(prumadas.Count);
            BlocoDeTexto.Trocar(_nomesDasPrumadas, string.Join("; ", prumadas.Select(p => p.Nome)));
            _sugestao = prumadas.Count == 0 ? null : DimensoesDoShaft.Sugerir(prumadas);
            string Metros(double mm) => TextoTracadoRamal.Numero(mm / MmPorMetro, "0.###");
            if (_sugestao != null) _sugerido.Text = $"Sugerido: {Metros(_sugestao.LarguraMm)} × {Metros(_sugestao.ProfundidadeMm)} m";
            MostrarJusto();
        }

        // Com um dos campos inválido, quem fala é ele.
        private void MostrarJusto() => BlocoDeTexto.Anunciar(_justo,
            _prumadasEscolhidas.Count == 0 || _largura.Invalido || _profundidade.Invalido
                ? null : TextoDeShafts.DoTamanhoJusto(Dimensoes, _prumadasEscolhidas));

        /// <param name="vagas">As lidas do modelo, que também são área sem shaft.</param>
        internal void MostrarAreas(int semShaft, int semTubo, int destinos, int vagas)
        {
            _semShaft.Mostrar(semShaft, vagas == 0 ? "" : vagas == 1 ? ", mais 1 vaga do modelo" : $", mais {vagas} vagas do modelo");
            _semTubo.Mostrar(semTubo);
            _destinos.Mostrar(destinos);
            _abaixo.Visibility = ComDestino ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Nulas sem leitura.</summary>
        internal void MostrarAlturas(AlturasDoPavimento analisado, AlturasDoPavimento abaixo)
        {
            _analisado.Mostrar(analisado);
            _abaixo.Mostrar(abaixo);
            // O botão que some solta o foco, e o Tab recomeçaria do alto da janela.
            if (analisado != null && _lerAlturas.IsKeyboardFocused)
                _lerAlturas.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            _lerAlturas.Visibility = analisado == null ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>A sessão lê com as escolhas: sem elas, não há o que ler.</summary>
        internal void LigarLeitura(string resumo)
        {
            _lerAlturas.IsEnabled = Escolhas != null;
            _aparelhos.Mostrar(PorAparelho, _lerAlturas.IsEnabled, NiveisDosAparelhos.Count(id => id == _niveis.Analisado?.Valor), resumo);
            if (_sugestao == null) _sugerido.Text = PorAparelho ? "Vazio: o tamanho é calculado por aparelho."
                : "O tamanho sugerido vem com as prumadas.";
        }

        // Já em milímetros: em metros, um número enorme passaria e daria infinito em DimensoesDoShaft.
        private static bool LerMetros(string texto, out double mm)
        {
            bool numero = CampoDeNumero.LerNumero(texto, out double metros);
            mm = metros * MmPorMetro;
            return numero && Medida.Positivo(mm);
        }
    }
}
