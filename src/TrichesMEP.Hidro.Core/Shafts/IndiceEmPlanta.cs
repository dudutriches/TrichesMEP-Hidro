using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Filtra pelas caixas envolventes em quadrados de 1 m. O teste exato continua com a região.</summary>
    internal sealed class IndiceEmPlanta<T>
    {
        private const double LadoMm = 1000;
        private readonly IReadOnlyList<T> _todos;
        private readonly double _margemMm;
        private readonly Dictionary<(int, int), List<T>> _porCelula;

        internal IndiceEmPlanta(IReadOnlyList<T> todos, Func<T, IReadOnlyList<Ponto>> contorno, double margemMm)
        {
            _todos = todos;
            _margemMm = margemMm;
            if (todos.Count < 8) return;
            var mapa = new Dictionary<(int, int), List<T>>();
            foreach (var elemento in todos)
            {
                var (minimo, maximo) = GradeDeRotas.Caixa(contorno(elemento), margemMm + Medida.Epsilon);
                // Uma geometria de extensão anormal não pode estourar os índices nem ocupar a malha inteira.
                if (minimo.X < -1e10 || minimo.Y < -1e10 || maximo.X > 1e10 || maximo.Y > 1e10) return;
                int x0 = Celula(minimo.X), x1 = Celula(maximo.X), y0 = Celula(minimo.Y), y1 = Celula(maximo.Y);
                if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) > 10000) return;
                for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                {
                    if (!mapa.TryGetValue((x, y), out var lista)) mapa[(x, y)] = lista = new List<T>();
                    lista.Add(elemento);
                }
            }
            _porCelula = mapa;
        }

        private static int Celula(double mm) => (int)Math.Floor(mm / LadoMm);

        internal bool Vazio => _todos.Count == 0;

        internal IReadOnlyList<T> PertoDe(Ponto ponto, double alcanceMm = 0)
        {
            if (_porCelula == null || alcanceMm > _margemMm) return _todos;
            return _porCelula.TryGetValue((Celula(ponto.X), Celula(ponto.Y)), out var lista) ? lista : Array.Empty<T>();
        }
    }
}
