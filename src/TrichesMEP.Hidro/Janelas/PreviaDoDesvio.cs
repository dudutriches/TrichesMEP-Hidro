using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>As curvas vêm do mesmo traçado usado na conferência dos desvios.</summary>
    internal sealed class PreviaDoDesvio : StackPanel
    {
        private static readonly Brush[] Cores = { Brushes.SteelBlue, Brushes.DarkOrange, Brushes.SeaGreen, Brushes.MediumPurple,
            Brushes.Crimson, Brushes.DarkCyan, Brushes.Sienna, Brushes.Olive };
        private readonly Grid _cena = new Grid { Height = 210, Background = Brushes.WhiteSmoke, ClipToBounds = true };
        private readonly OrthographicCamera _vista = new OrthographicCamera();
        private readonly DirectionalLight _luz = new DirectionalLight { Color = Colors.White };
        private readonly List<(Ponto[] Trajeto, Polyline Linha)> _linhas = new List<(Ponto[], Polyline)>();
        private readonly List<Ponto> _limites = new List<Ponto>();
        private readonly double _tamanho;
        private CameraOrbital _camera = new CameraOrbital();

        internal static void Oferecer(StackPanel painel, SimulacaoDoDesvio simulacao, IReadOnlyList<TuboNoCaminho> noCaminho)
        {
            if (simulacao == null || !simulacao.Eixos.Any(e => e.Tracado3D.Count >= 2)) return;
            const string nome = "Ver desvios em 3D";
            var abrir = new Expander { Header = nome, Margin = new Thickness(0, 6, 0, 4) };
            AutomationProperties.SetName(abrir, nome);
            abrir.Expanded += (_, __) => abrir.Content ??= new PreviaDoDesvio(simulacao, noCaminho);
            painel.Children.Add(abrir);
        }

        private PreviaDoDesvio(SimulacaoDoDesvio simulacao, IReadOnlyList<TuboNoCaminho> noCaminho)
        {
            var tubos = new Model3DGroup();
            tubos.Children.Add(new AmbientLight(Color.FromRgb(115, 115, 115)));
            tubos.Children.Add(_luz);
            var volumes = new Viewport3D { Camera = _vista, IsHitTestVisible = false };
            volumes.Children.Add(new ModelVisual3D { Content = tubos });
            var eixos = new Canvas { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            _cena.Children.Add(volumes);
            _cena.Children.Add(eixos);
            Children.Add(_cena);

            var botoes = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            var soEixos = new CheckBox { Content = "Eixos", Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            void Mudar(object sender, RoutedEventArgs args)
            {
                volumes.Visibility = soEixos.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
                eixos.Visibility = soEixos.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                Atualizar();
            }
            soEixos.Checked += Mudar;
            soEixos.Unchecked += Mudar;
            botoes.Children.Add(soEixos);
            void Botao(string texto, Action agir, string nome = null)
            {
                var botao = GrupoDeEscolha.BotaoPequeno(texto, () => { agir(); Atualizar(); });
                AutomationProperties.SetName(botao, nome ?? texto);
                botoes.Children.Add(botao);
            }
            Botao("Girar", () => _camera.Girar(Math.PI / 8, 0));
            Botao("Inclinar", () => _camera.Girar(0, _camera.Elevacao > 1.2 ? -Math.PI / 2 : Math.PI / 8));
            Botao("+", () => _camera.Aproximar(0.8), "Aproximar desvios");
            Botao("−", () => _camera.Aproximar(1.25), "Afastar desvios");
            Botao("Restaurar", () => _camera = new CameraOrbital());
            Children.Add(botoes);
            Children.Add(BlocoDeTexto.Nota("Arraste para girar. Os volumes usam o diâmetro externo. Confira as conexões reais."));

            // Coordenadas locais preservam a precisão da malha do WPF nos vínculos distantes da origem.
            var origem = simulacao.Eixos[0].Pontos[0];
            void Desenhar(Ponto[] pontos, double diametro, Brush cor, string texto)
            {
                var malha = Tubo(pontos, diametro / 2);
                tubos.Children.Add(new GeometryModel3D(malha, new DiffuseMaterial(cor)) { BackMaterial = new DiffuseMaterial(Brushes.DimGray) });
                _limites.AddRange(malha.Positions.Select(p => new Ponto(p.X, p.Y, p.Z)));
                var linha = new Polyline { Stroke = cor, StrokeThickness = 2.5 };
                _linhas.Add((pontos, linha));
                eixos.Children.Add(linha);
                Children.Add(new Border { BorderBrush = cor, BorderThickness = new Thickness(6, 0, 0, 0), Child = BlocoDeTexto.Normal(texto),
                    Padding = new Thickness(5, 0, 0, 0), Margin = new Thickness(0, 4, 0, 0) });
            }
            foreach (var eixo in simulacao.Eixos)
            {
                var pontos = eixo.Tracado3D.Select(p => new Ponto(p.X - origem.X, p.Y - origem.Y, p.Z - origem.Z)).ToArray();
                if (pontos.Length < 2) continue;
                double diametro = eixo.Prumada.DiametroExternoDoDesvioMm;
                Desenhar(pontos, diametro, Cores[_linhas.Count % Cores.Length], $"{eixo.Prumada.Nome} · Ø {Numero(diametro, "0.#")} mm · " +
                    $"queda {Numero(eixo.QuedaMm, "0.#")} mm · {Numero(eixo.Prumada.DeclividadePercentual, "0.##")}%");
            }
            // O estudo não traça estes tubos: a altura do desenho é a dos desvios.
            double fundo = _limites.Select(p => p.Z).DefaultIfEmpty(0).Min(), topo = _limites.Select(p => p.Z).DefaultIfEmpty(0).Max();
            foreach (var t in noCaminho)
            {
                double x = t.Tubo.Centro.X - origem.X, y = t.Tubo.Centro.Y - origem.Y;
                Desenhar(new[] { new Ponto(x, y, topo), new Ponto(x, y, fundo) }, t.Tubo.ExternoMm, BlocoDeTexto.CorDeAlerta,
                    $"No caminho: {t.Nome}. Confira em corte.");
            }
            _tamanho = _limites.Select(p => Math.Abs(p.X) + Math.Abs(p.Y) + Math.Abs(p.Z)).DefaultIfEmpty(1).Max();
            Point inicio = default;
            _cena.MouseLeftButtonDown += (_, e) => { inicio = e.GetPosition(_cena); _cena.CaptureMouse(); };
            _cena.MouseMove += (_, e) =>
            {
                if (!_cena.IsMouseCaptured) return;
                var fim = e.GetPosition(_cena);
                _camera.Girar((inicio.X - fim.X) * 0.01, (fim.Y - inicio.Y) * 0.01);
                inicio = fim;
                Atualizar();
            };
            _cena.MouseLeftButtonUp += (_, __) => _cena.ReleaseMouseCapture();
            _cena.SizeChanged += (_, __) => Atualizar();
        }

        private void Atualizar()
        {
            double w = _cena.ActualWidth, h = _cena.ActualHeight;
            if (w < 25 || h < 25 || _limites.Count == 0) return;
            _camera.Enquadrar(_limites, w, h, 12);
            Ponto a = _camera.Alvo, d = _camera.Direcao, c = _camera.Cima, r = _camera.Direita;
            _vista.LookDirection = new Vector3D(d.X, d.Y, d.Z);
            _vista.UpDirection = new Vector3D(c.X, c.Y, c.Z);
            _vista.Width = _camera.LarguraMm;
            _vista.Position = new Point3D(a.X, a.Y, a.Z) - _vista.LookDirection * (3 * _tamanho);
            _vista.NearPlaneDistance = _tamanho;
            _vista.FarPlaneDistance = 5 * _tamanho;
            _luz.Direction = _vista.LookDirection + new Vector3D(r.X, r.Y, r.Z) * 0.4 - _vista.UpDirection * 0.5;
            foreach (var (trajeto, linha) in _linhas)
                if (linha.IsVisible) linha.Points = new PointCollection(trajeto.Select(p => _camera.Projetar(p, w, h))
                    .Select(p => new Point(p.X, p.Y)));
        }

        private static MeshGeometry3D Tubo(Ponto[] pontos, double raio)
        {
            const int lados = 16;
            var malha = new MeshGeometry3D();
            var u = new Vector3D(1, 0, 0);
            Vector3D Direcao(int i)
            {
                Ponto a = pontos[i], b = pontos[i + 1];
                var vetor = new Vector3D(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
                vetor.Normalize();
                return vetor;
            }
            for (int i = 0; i < pontos.Length; i++)
            {
                var normal = i == 0 ? Direcao(0) : Direcao(i - 1);
                if (i > 0 && i + 1 < pontos.Length && (normal + Direcao(i)).LengthSquared > 1e-8) normal += Direcao(i);
                normal.Normalize();
                // Reaproveita a orientação do anel anterior para não torcer a superfície nas curvas.
                var v = Vector3D.CrossProduct(normal, u);
                if (v.LengthSquared < 1e-8)
                    v = Vector3D.CrossProduct(normal, Math.Abs(normal.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0));
                v.Normalize();
                u = Vector3D.CrossProduct(v, normal);
                var centro = new Point3D(pontos[i].X, pontos[i].Y, pontos[i].Z);
                for (int j = 0; j < lados; j++)
                {
                    double angulo = 2 * Math.PI * j / lados;
                    malha.Positions.Add(centro + (Math.Cos(angulo) * u + Math.Sin(angulo) * v) * raio);
                    if (i == 0) continue;
                    int a = (i - 1) * lados + j, b = (i - 1) * lados + (j + 1) % lados;
                    foreach (int k in new[] { a, b, a + lados, b, b + lados, a + lados }) malha.TriangleIndices.Add(k);
                }
            }
            malha.Freeze();
            return malha;
        }
    }
}
