using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Corte indicativo no cartão. As cotas são relativas ao mesmo nível, em milímetros.</summary>
    internal sealed class CorteDeCotaRamal : FrameworkElement
    {
        private double _chegada, _alvo;
        private bool _boca, _naPrumada;
        private double _diagonalMm;
        private RotaRamal _rota;
        internal void Definir(double? chegada, double? alvo, bool boca, RotaRamal rota, bool naPrumada, double diagonalMm)
        {
            if (!chegada.HasValue || !alvo.HasValue) { Visibility = Visibility.Collapsed; return; }
            _chegada = chegada.Value; _alvo = alvo.Value; _boca = boca; _rota = rota;
            _naPrumada = naPrumada;
            _diagonalMm = diagonalMm;
            Visibility = Visibility.Visible; InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            var tinta = Brushes.DarkSlateGray;
            var caneta = new Pen(tinta, 2);
            double yRamo = _chegada >= _alvo ? 13 : 38, yAlvo = 51-yRamo;
            if (Math.Abs(_chegada-_alvo) < 0.5) yAlvo = yRamo = 26;
            if (_rota == null)
            {
                dc.DrawLine(caneta, new Point(2,yRamo-6), new Point(31,yRamo));
                dc.DrawLine(new Pen(Brushes.Gray,1) { DashStyle = DashStyles.Dot }, new Point(31,yRamo), new Point(44,yAlvo));
            }
            else
            {
                var pontos = _rota.PontosMm;
                Point anterior = new Point(2,8);
                double percurso = 0;
                double comprimento = _rota.ComprimentoHorizontalMm + _diagonalMm;
                double queda = _rota.QuedaMm + _diagonalMm;
                for (int i=1; i<pontos.Count; i++)
                {
                    double dx=pontos[i].X-pontos[i-1].X, dy=pontos[i].Y-pontos[i-1].Y;
                    percurso += Math.Sqrt(dx*dx+dy*dy);
                    yAlvo = 8 + 30*(pontos[0].Z-pontos[i].Z)/Math.Max(1, queda);
                    var atual = new Point(2 + 42*percurso/comprimento, yAlvo);
                    dc.DrawLine(caneta, anterior, atual); anterior = atual;
                }
                if (_diagonalMm > 0)
                {
                    yAlvo = 38;
                    dc.DrawLine(caneta, anterior, new Point(44, yAlvo));
                }
            }
            dc.DrawEllipse(Brushes.White, caneta, new Point(44,yAlvo), 5,5);
            void Rotulo(string s, double y) => dc.DrawText(new FormattedText(s, CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11.5, tinta, VisualTreeHelper.GetDpi(this).PixelsPerDip),
                new Point(57,y));
            Rotulo($"{(_rota == null ? "Chegada do ramal" : "Início do trecho")}  {Centimetros(_chegada)}", 5);
            string referencia = _naPrumada ? (_boca ? "Entrada na prumada" : "Referência na prumada")
                : _boca ? "Boca da peça" : "Eixo da principal";
            Rotulo($"{referencia}  {Centimetros(_alvo)}", 27);
        }
    }
}
