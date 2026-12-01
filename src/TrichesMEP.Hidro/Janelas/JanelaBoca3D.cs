using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Janelas
{
    internal sealed class MarcaBoca
    {
        internal MarcaBoca(Ponto posicaoMm, Ponto direcao, string rotulo)
        { PosicaoMm = posicaoMm; Direcao = direcao; Rotulo = rotulo; }
        internal Ponto PosicaoMm { get; }
        /// <summary>Sentido em que o tubo sai da boca.</summary>
        internal Ponto Direcao { get; }
        internal string Rotulo { get; }
    }

    /// <summary>
    /// Mostra a peça em 3D com um marcador numerado na ponta da seta de cada saída. Os marcadores são 2D, desenhados sobre a cena pela
    /// mesma câmera, para continuarem visíveis e clicáveis atrás do corpo da peça. A lista abaixo repete as saídas
    /// para quem usa o teclado. Não depende do Revit: recebe só a malha e as bocas, em milímetros.
    /// </summary>
    internal sealed class JanelaBoca3D : Window
    {
        private const double Raio = 14;
        private static readonly Brush Destaque = Congelado(BotoesDasJanelas.Azul.R, BotoesDasJanelas.Azul.G, BotoesDasJanelas.Azul.B);
        private static readonly Brush Fundo = Congelado(0xF4, 0xF5, 0xF7);
        internal static readonly Color CorDaPeca = Color.FromRgb(0xB9, 0xC0, 0xCA);

        private readonly CameraOrbital _camera = new CameraOrbital();
        private readonly OrthographicCamera _camera3D = new OrthographicCamera();
        private readonly DirectionalLight _luz = new DirectionalLight { Color = Color.FromRgb(0x8C, 0x8C, 0x8C) };
        private readonly Grid _cena = new Grid { Height = 300, Background = Fundo, ClipToBounds = true, Cursor = Cursors.SizeAll };
        private readonly Ponto _origem;
        private readonly double _tamanho;
        private readonly Ponto[] _posicoes;
        private readonly Ponto[] _pontas;
        private readonly List<Ponto> _enquadrados = new List<Ponto>();
        private readonly Border[] _marcas;
        private readonly Line[] _setas;
        private readonly Ponto[][] _arestas;
        private readonly Path _contornos = new Path { Stroke = Congelado(0x4A, 0x52, 0x5E), StrokeThickness = 0.7, Opacity = 0.55,
            StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
        private readonly RadioButton[] _linhas;
        private readonly Button _usar;
        private Point? _arrasto;
        private int _selecionada = -1;
        private bool _confirmada;

        internal JanelaBoca3D(string nome, string pergunta, IReadOnlyList<Ponto> verticesMm, IReadOnlyList<int> triangulos,
            IReadOnlyList<IReadOnlyList<Ponto>> arestasMm, IReadOnlyList<MarcaBoca> bocas)
        {
            if (bocas == null || bocas.Count == 0) throw new ArgumentException("Informe pelo menos uma saída.", nameof(bocas));
            verticesMm = verticesMm ?? new Ponto[0];
            triangulos = triangulos ?? new int[0];
            if (triangulos.Count % 3 != 0 || triangulos.Any(i => i < 0 || i >= verticesMm.Count))
                throw new ArgumentException("A malha da peça cita vértices inexistentes.", nameof(triangulos));

            // As coordenadas do modelo chegam a dezenas de metros e o WPF 3D guarda float: recentrar preserva o milímetro.
            var todos = verticesMm.Concat(bocas.Select(b => b.PosicaoMm)).ToList();
            if (todos.Any(p => double.IsNaN(p.X + p.Y + p.Z) || double.IsInfinity(p.X + p.Y + p.Z)))
                throw new ArgumentException("A peça tem coordenadas inválidas.", nameof(verticesMm));
            _origem = new Ponto((todos.Min(p => p.X) + todos.Max(p => p.X)) / 2, (todos.Min(p => p.Y) + todos.Max(p => p.Y)) / 2,
                (todos.Min(p => p.Z) + todos.Max(p => p.Z)) / 2);
            var vertices = verticesMm.Select(Local).ToList();
            _posicoes = bocas.Select(b => Local(b.PosicaoMm)).ToArray();
            _arestas = (arestasMm ?? new IReadOnlyList<Ponto>[0]).Where(a => a != null && a.Count > 1).Select(a => a.Select(Local).ToArray()).ToArray();
            double tamanho = _tamanho = Math.Max(1, todos.Max(p => Math.Abs(p.X - _origem.X) + Math.Abs(p.Y - _origem.Y) + Math.Abs(p.Z - _origem.Z)));
            _pontas = bocas.Select((b, i) => new Ponto(_posicoes[i].X + b.Direcao.X * tamanho * 0.25,
                _posicoes[i].Y + b.Direcao.Y * tamanho * 0.25, _posicoes[i].Z + b.Direcao.Z * tamanho * 0.25)).ToArray();
            _enquadrados.AddRange(vertices);
            _enquadrados.AddRange(_posicoes);
            _enquadrados.AddRange(_pontas);

            var malha = new MeshGeometry3D
            {
                Positions = new Point3DCollection(vertices.Select(p => new Point3D(p.X, p.Y, p.Z))),
                TriangleIndices = new Int32Collection(triangulos)
            };
            var material = new DiffuseMaterial(new SolidColorBrush(CorDaPeca));
            var grupo = new Model3DGroup();
            grupo.Children.Add(new AmbientLight(Color.FromRgb(0x84, 0x84, 0x84)));
            grupo.Children.Add(_luz);
            grupo.Children.Add(new GeometryModel3D(malha, material) { BackMaterial = material });
            var vista = new Viewport3D { Camera = _camera3D, IsHitTestVisible = false };
            vista.Children.Add(new ModelVisual3D { Content = grupo });
            var sobreposicao = new Canvas();
            _cena.Children.Add(vista);
            _cena.Children.Add(sobreposicao);
            // As arestas dão o contorno que o sombreado sozinho não mostra em peças claras e finas.
            sobreposicao.Children.Add(_contornos);

            var painel = new StackPanel();
            painel.Children.Add(new TextBlock { Text = pergunta, FontSize = 18, TextWrapping = TextWrapping.Wrap });
            painel.Children.Add(new TextBlock { Text = nome, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10) });
            painel.Children.Add(new Border { BorderBrush = Brushes.Gainsboro, BorderThickness = new Thickness(1), Child = _cena });
            painel.Children.Add(new TextBlock { Text = "Arraste para girar e role para aproximar. Escolha a saída pelo número na peça ou pela lista.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 8) });

            _setas = new Line[bocas.Count];
            _marcas = new Border[bocas.Count];
            _linhas = new RadioButton[bocas.Count];
            for (int i = 0; i < bocas.Count; i++)
            {
                int indice = i;
                string rotulo = "Saída " + (i + 1) + " · " + bocas[i].Rotulo;
                _setas[i] = new Line { Stroke = Destaque, StrokeThickness = 2, StrokeEndLineCap = PenLineCap.Triangle, IsHitTestVisible = false };
                _marcas[i] = new Border
                {
                    Width = 2 * Raio, Height = 2 * Raio, CornerRadius = new CornerRadius(Raio), Background = Brushes.White,
                    BorderBrush = Destaque, BorderThickness = new Thickness(2), Cursor = Cursors.Hand, ToolTip = rotulo,
                    Child = new TextBlock { Text = (i + 1).ToString(), FontWeight = FontWeights.SemiBold, Foreground = Destaque,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                AutomationProperties.SetName(_marcas[i], rotulo);
                _marcas[i].MouseLeftButtonDown += (s, e) => { Selecionar(indice); e.Handled = true; };
                sobreposicao.Children.Add(_setas[i]);
                _linhas[i] = new RadioButton { Content = new TextBlock { Text = rotulo, TextWrapping = TextWrapping.Wrap },
                    GroupName = "saidas", Margin = new Thickness(0, 2, 0, 2) };
                _linhas[i].Checked += (s, e) => Selecionar(indice);
                painel.Children.Add(_linhas[i]);
            }
            // Os marcadores ficam acima de todas as setas.
            foreach (var marca in _marcas) sobreposicao.Children.Add(marca);

            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0) };
            _usar = new Button { Content = "Usar esta saída", IsDefault = true, IsEnabled = false, Style = BotoesDasJanelas.Primario };
            _usar.Click += (s, e) => { _confirmada = true; Close(); };
            acoes.Children.Add(_usar);
            acoes.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Style = BotoesDasJanelas.Secundario, Margin = new Thickness(8, 0, 0, 0) });
            var layout = new Grid { Margin = new Thickness(16) };
            layout.RowDefinitions.Add(new RowDefinition());
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.Children.Add(new ScrollViewer { Content = painel, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            Grid.SetRow(acoes, 1);
            layout.Children.Add(acoes);

            _cena.MouseLeftButtonDown += (s, e) => { _arrasto = e.GetPosition(_cena); _cena.CaptureMouse(); };
            _cena.MouseMove += (s, e) =>
            {
                if (_arrasto == null) return;
                var agora = e.GetPosition(_cena);
                Girar(agora.X - _arrasto.Value.X, agora.Y - _arrasto.Value.Y);
                _arrasto = agora;
            };
            _cena.MouseLeftButtonUp += (s, e) => { _arrasto = null; _cena.ReleaseMouseCapture(); };
            _cena.LostMouseCapture += (s, e) => _arrasto = null;
            _cena.MouseWheel += (s, e) => { Aproximar(e.Delta > 0 ? 0.85 : 1 / 0.85); e.Handled = true; };
            _cena.SizeChanged += (s, e) => Atualizar();

            Title = "One Click Modelling";
            Width = Math.Min(560, SystemParameters.WorkArea.Width);
            MaxHeight = SystemParameters.WorkArea.Height;
            SizeToContent = SizeToContent.Height;
            Content = layout;
            FontFamily = FonteDasJanelas.Familia;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            if (bocas.Count == 1) Selecionar(0);
        }

        /// <summary>Índice da saída confirmada, ou -1 quando a janela foi cancelada.</summary>
        internal int Escolhida => _confirmada ? _selecionada : -1;
        internal int Selecionada => _selecionada;
        internal FrameworkElement Cena => _cena;
        internal UIElement Marca(int indice) => _marcas[indice];
        internal Line Seta(int indice) => _setas[indice];
        internal Button BotaoUsar => _usar;

        internal void Aproximar(double fator)
        {
            _camera.Aproximar(fator);
            Atualizar();
        }

        /// <summary>Ponto do modelo, em milímetros, levado ao pixel da cena.</summary>
        internal Point Projetar(Ponto modeloMm)
        {
            var p = _camera.Projetar(Local(modeloMm), _cena.ActualWidth, _cena.ActualHeight);
            return new Point(p.X, p.Y);
        }

        internal void Girar(double dxPx, double dyPx)
        {
            _camera.Girar(-dxPx * 0.01, dyPx * 0.01);
            Atualizar();
        }

        internal void Selecionar(int indice)
        {
            if (indice == _selecionada || indice < 0 || indice >= _marcas.Length) return;
            _selecionada = indice;
            for (int i = 0; i < _marcas.Length; i++)
            {
                bool ativa = i == indice;
                _marcas[i].Background = ativa ? Destaque : Brushes.White;
                ((TextBlock)_marcas[i].Child).Foreground = ativa ? Brushes.White : Destaque;
                _linhas[i].IsChecked = ativa;
                // Entre marcadores sobrepostos, o escolhido fica por cima.
                Panel.SetZIndex(_marcas[i], ativa ? 1 : 0);
            }
            _usar.IsEnabled = true;
        }

        private Ponto Local(Ponto p) => new Ponto(p.X - _origem.X, p.Y - _origem.Y, p.Z - _origem.Z);

        private void Atualizar()
        {
            double w = _cena.ActualWidth, h = _cena.ActualHeight;
            if (!(w > 0) || !(h > 0)) return;
            // Reenquadrar a cada giro mantém a peça ocupando a cena; a margem guarda o raio dos marcadores.
            _camera.Enquadrar(_enquadrados, w, h, Raio + 8);
            Ponto d = _camera.Direcao, c = _camera.Cima, a = _camera.Alvo;
            double largura = _camera.LarguraMm;
            _camera3D.Width = largura;
            _camera3D.LookDirection = new Vector3D(d.X, d.Y, d.Z);
            _camera3D.UpDirection = new Vector3D(c.X, c.Y, c.Z);
            // A distância segue o tamanho da peça, não o zoom, para os planos de corte nunca a atravessarem.
            _camera3D.Position = new Point3D(a.X - d.X * 3 * _tamanho, a.Y - d.Y * 3 * _tamanho, a.Z - d.Z * 3 * _tamanho);
            _camera3D.NearPlaneDistance = _tamanho;
            _camera3D.FarPlaneDistance = 5 * _tamanho;
            // A luz acompanha a câmera, um pouco de lado, para as faces vizinhas não ficarem do mesmo tom.
            Ponto r = _camera.Direita;
            _luz.Direction = new Vector3D(d.X + 0.4 * r.X - 0.5 * c.X, d.Y + 0.4 * r.Y - 0.5 * c.Y, d.Z + 0.4 * r.Z - 0.5 * c.Z);
            var tracos = new StreamGeometry();
            using (var traco = tracos.Open())
                foreach (var aresta in _arestas)
                {
                    var inicio = _camera.Projetar(aresta[0], w, h);
                    traco.BeginFigure(new Point(inicio.X, inicio.Y), false, false);
                    for (int j = 1; j < aresta.Length; j++)
                    {
                        var q = _camera.Projetar(aresta[j], w, h);
                        traco.LineTo(new Point(q.X, q.Y), true, false);
                    }
                }
            tracos.Freeze();
            _contornos.Data = tracos;
            for (int i = 0; i < _marcas.Length; i++)
            {
                var p = _camera.Projetar(_posicoes[i], w, h);
                var ponta = _camera.Projetar(_pontas[i], w, h);
                // O marcador fica na ponta da seta: saídas vizinhas que apontam para lados diferentes se afastam.
                Canvas.SetLeft(_marcas[i], ponta.X - Raio);
                Canvas.SetTop(_marcas[i], ponta.Y - Raio);
                _setas[i].X1 = p.X; _setas[i].Y1 = p.Y; _setas[i].X2 = ponta.X; _setas[i].Y2 = ponta.Y;
            }
        }

        private static Brush Congelado(byte r, byte g, byte b)
        {
            var pincel = new SolidColorBrush(Color.FromRgb(r, g, b));
            pincel.Freeze();
            return pincel;
        }
    }
}
