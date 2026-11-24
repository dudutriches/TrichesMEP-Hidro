using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Janelas
{
    internal sealed class EsquemaSanitario : Canvas
    {
        private readonly bool isometrica;
        private IReadOnlyList<PecaSanitaria> pecas;
        private AlternativaSanitaria alternativa;

        internal EsquemaSanitario(bool isometrica)
        {
            this.isometrica = isometrica;
            Background = Brushes.White;
            ClipToBounds = true;
            SizeChanged += (_, __) => Desenhar();
        }

        internal void Exibir(IReadOnlyList<PecaSanitaria> selecao, AlternativaSanitaria opcao)
        {
            pecas = selecao;
            alternativa = opcao;
            Desenhar();
        }

        internal static Brush Cor(TipoTrechoSanitario tipo)
        {
            if (tipo == TipoTrechoSanitario.Ventilacao) return Brushes.Teal;
            if (tipo == TipoTrechoSanitario.Gordura) return Brushes.SaddleBrown;
            return tipo == TipoTrechoSanitario.Esgoto ? Brushes.Indigo : Brushes.DarkOliveGreen;
        }

        private Point Projetar(Ponto p) => isometrica
            ? new Point((p.X - p.Y) * Math.Sqrt(3) / 2, (p.X + p.Y) / 2 - p.Z)
            : new Point(p.X, -p.Y);

        private void Desenhar()
        {
            Children.Clear();
            if (alternativa == null || ActualWidth < 100 || ActualHeight < 65) return;
            var limites = Rect.Empty;
            foreach (var trecho in alternativa.Trechos)
            {
                limites.Union(Projetar(trecho.InicioMm));
                limites.Union(Projetar(trecho.FimMm));
            }
            foreach (var peca in pecas) limites.Union(Projetar(peca.SaidaMm));
            if (limites.IsEmpty) return;
            double escala = Math.Min((ActualWidth - 94) / Math.Max(1, limites.Width),
                (ActualHeight - 60) / Math.Max(1, limites.Height));
            Point Tela(Ponto p)
            {
                Point q = Projetar(p);
                return new Point((q.X - limites.X - limites.Width / 2) * escala + ActualWidth / 2,
                    (q.Y - limites.Y - limites.Height / 2) * escala + ActualHeight / 2);
            }
            foreach (var t in alternativa.Trechos)
            {
                Point a = Tela(t.InicioMm), b = Tela(t.FimMm);
                var cor = Cor(t.Tipo);
                var direcao = b - a;
                var dica = JanelaOneClickModelling.Rede(t.Tipo) + " · DN " + JanelaOneClickModelling.F(t.DnMm, "0.#")
                    + (t.DeclividadePercentual.HasValue ? " · " + JanelaOneClickModelling.F(Math.Abs(t.DeclividadePercentual.Value), "0.##") + "%" : " · Vertical");
                if (direcao.Length < 1)
                {
                    Marcar(b, cor, Brushes.White, 8, dica);
                    continue;
                }
                var linha = new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y,
                    Stroke = cor, StrokeThickness = 2.6, ToolTip = dica };
                if (t.Tipo == TipoTrechoSanitario.Ventilacao) linha.StrokeDashArray = new DoubleCollection { 3, 1.5 };
                Children.Add(linha);
                if (direcao.Length < 22) continue;
                Point ponta = a + direcao * 0.6;
                direcao.Normalize();
                var lado = new Vector(-direcao.Y, direcao.X) * 3.2;
                Children.Add(new Polygon { Fill = cor, IsHitTestVisible = false,
                    Points = new PointCollection { ponta + direcao * 4, ponta - direcao * 4 + lado, ponta - direcao * 4 - lado } });
            }
            var rotulos = new List<Rect>();
            foreach (var peca in pecas)
            {
                Point p = Tela(peca.SaidaMm);
                var dica = JanelaOneClickModelling.NomePeca(peca);
                Marcar(p, Brushes.Black, Brushes.White, 8, dica);
                var rotulo = new TextBlock { Text = dica, FontSize = 11, ToolTip = dica,
                    Foreground = Brushes.Black, Background = Brushes.White };
                rotulo.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var area = new Rect(new Point(Math.Max(1, Math.Min(ActualWidth - rotulo.DesiredSize.Width - 1, p.X + 6)),
                    Math.Max(1, p.Y - rotulo.DesiredSize.Height - 3)), rotulo.DesiredSize);
                if (rotulos.Any(r => r.IntersectsWith(area))) area.Y = p.Y + 4;
                if (area.Bottom > ActualHeight || rotulos.Any(r => r.IntersectsWith(area))) continue;
                rotulos.Add(area);
                SetLeft(rotulo, area.X);
                SetTop(rotulo, area.Y);
                Children.Add(rotulo);
            }
        }

        private void Marcar(Point p, Brush contorno, Brush fundo, double diametro, string dica)
        {
            var circulo = new Ellipse { Width = diametro, Height = diametro, Stroke = contorno,
                StrokeThickness = 2, Fill = fundo, ToolTip = dica };
            SetLeft(circulo, p.X - diametro / 2);
            SetTop(circulo, p.Y - diametro / 2);
            Children.Add(circulo);
        }
    }
}
