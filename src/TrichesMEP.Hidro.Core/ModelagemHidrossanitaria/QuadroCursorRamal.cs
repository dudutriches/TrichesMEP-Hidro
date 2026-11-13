using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Snapshot imutável da projeção, utilizável sem consultar a API Revit durante o clique.</summary>
    public sealed class QuadroCursorRamal
    {
        private readonly double _left, _top, _right, _bottom;
        private readonly Ponto _canto1, _canto2, _direita, _cima;
        private readonly bool _valido;

        public QuadroCursorRamal(double left, double top, double right, double bottom,
            Ponto canto1, Ponto canto2, Ponto direita, Ponto cima)
        {
            _left = left; _top = top; _right = right; _bottom = bottom;
            _canto1 = canto1; _canto2 = canto2; _direita = direita; _cima = cima;
            _valido = ProjecaoCursorRamal.TentarProjetar(left, top, left, top, right, bottom,
                canto1, canto2, direita, cima, out _);
        }

        public bool TentarProjetar(int x, int y, out Ponto ponto)
        {
            ponto = default;
            return _valido && ProjecaoCursorRamal.TentarProjetar(x, y, _left, _top, _right, _bottom,
                _canto1, _canto2, _direita, _cima, out ponto);
        }

        /// <summary>Largura de um pixel da vista na unidade dos cantos; 0 sem projeção válida.</summary>
        public double UnidadesPorPixel
        {
            get
            {
                if (!_valido || !ProjecaoCursorRamal.TentarProjetar(_left, _top, _left, _top, _right, _bottom,
                        _canto1, _canto2, _direita, _cima, out Ponto a)
                    || !ProjecaoCursorRamal.TentarProjetar(_right, _top, _left, _top, _right, _bottom,
                        _canto1, _canto2, _direita, _cima, out Ponto b)) return 0;
                double x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z;
                return Math.Sqrt(x * x + y * y + z * z) / (_right - _left);
            }
        }

        /// <summary>Rejeita pan, zoom, rotação e alteração do retângulo entre captura e processamento do clique.</summary>
        public bool MesmoEnquadramento(QuadroCursorRamal outro)
        {
            if (!_valido || outro == null || !outro._valido) return false;
            if (ReferenceEquals(this, outro)) return true;
            // Tolerâncias absolutas: georreferenciamento não pode ampliar a margem aceita para movimento.
            return _left == outro._left && _top == outro._top && _right == outro._right && _bottom == outro._bottom
                && Perto(_canto1, outro._canto1, 1e-6) && Perto(_canto2, outro._canto2, 1e-6)
                && Perto(_direita, outro._direita, 1e-12) && Perto(_cima, outro._cima, 1e-12);
        }

        private static bool Perto(Ponto a, Ponto b, double tolerancia) => Math.Abs(a.X - b.X) <= tolerancia
            && Math.Abs(a.Y - b.Y) <= tolerancia && Math.Abs(a.Z - b.Z) <= tolerancia;
    }
}
