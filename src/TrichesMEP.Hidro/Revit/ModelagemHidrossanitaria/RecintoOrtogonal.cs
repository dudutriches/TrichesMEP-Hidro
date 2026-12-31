using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    // No referencial da arquitetura. Cada coordenada vem de uma face física, sem grade de passo fixo.
    internal sealed class RecintoOrtogonal
    {
        private readonly double[] _x, _y;
        private readonly Dictionary<(int A, int B), int> _limites = new Dictionary<(int, int), int>();
        private readonly Dictionary<int, (int Fim, int Parede)> _borda = new Dictionary<int, (int, int)>();

        private static double Mm(double valor) => Math.Round(valor, 3);

        internal static bool Alinhadas(List<ParedeImplantacao> faces) => faces.All(w =>
            Mm(w.InicioMm.X) == Mm(w.FimMm.X) || Mm(w.InicioMm.Y) == Mm(w.FimMm.Y));

        private RecintoOrtogonal(List<ParedeImplantacao> lados)
        {
            var pontos = lados.SelectMany(p => new[] { p.InicioMm, p.FimMm }).ToList();
            _x = pontos.Select(p => Mm(p.X)).Distinct().OrderBy(x => x).ToArray();
            _y = pontos.Select(p => Mm(p.Y)).Distinct().OrderBy(y => y).ToArray();
        }

        internal static AmbienteImplantacao Reconhecer(string fonte, Ponto sonda, double piso,
            List<ParedeImplantacao> faces, Func<ParedeImplantacao, bool> portaComVerga)
        {
            if (faces.Count < 4) return null;
            var malha = new RecintoOrtogonal(faces);
            if ((long)malha._x.Length * malha._y.Length > 65536 || !malha.Registrar(faces, portaComVerga)) return null;
            int x = Array.FindLastIndex(malha._x, v => v <= sonda.X);
            int y = Array.FindLastIndex(malha._y, v => v <= sonda.Y);
            if (!malha.Fechar(x, y)) return null;
            return malha.Contorno(fonte, piso);
        }

        private int No(int x, int y) => y * _x.Length + x;
        private Ponto Posicao(int no, double z) => new Ponto(_x[no % _x.Length], _y[no / _x.Length], z);

        private bool Registrar(List<ParedeImplantacao> faces, Func<ParedeImplantacao, bool> portaComVerga)
        {
            var intervalos = new List<(int Id, bool Horizontal, int Linha, int De, int Ate)>();
            foreach (var lado in faces)
            {
                int a = Array.BinarySearch(_x, Mm(lado.InicioMm.X)), b = Array.BinarySearch(_x, Mm(lado.FimMm.X));
                int c = Array.BinarySearch(_y, Mm(lado.InicioMm.Y)), d = Array.BinarySearch(_y, Mm(lado.FimMm.Y));
                if (a != b && c != d) return false;
                if (a == b && c == d) continue;
                intervalos.Add((lado.Id, c == d, c == d ? c : a, No(Math.Min(a,b),Math.Min(c,d)), No(Math.Max(a,b),Math.Max(c,d))));
            }
            foreach (var grupo in intervalos.GroupBy(i => (i.Id, i.Horizontal, i.Linha)))
            {
                int fim = -1, passo = grupo.Key.Horizontal ? 1 : _x.Length;
                foreach (var i in grupo.OrderBy(s => s.De))
                {
                    if (fim >= 0 && fim < i.De &&
                        portaComVerga(new ParedeImplantacao(i.Id, Posicao(fim,0), Posicao(i.De,0))))
                        Marcar(fim, i.De, passo, 0);
                    Marcar(i.De, i.Ate, passo, i.Id);
                    fim = Math.Max(fim, i.Ate);
                }
            }
            return true;
        }

        // Um vão confirmado limita o ambiente, mas nunca serve de parede hospedeira.
        private void Marcar(int de, int ate, int passo, int id)
        {
            for (int a = de; a < ate; a += passo)
            {
                var chave = (a, a + passo);
                _limites[chave] = _limites.TryGetValue(chave, out int outro) && outro != id ? int.MinValue : id;
            }
        }

        private bool Fechar(int x, int y)
        {
            var fila = new Queue<(int X, int Y)>();
            var visitados = new HashSet<int>();
            fila.Enqueue((x,y));
            while (fila.Count > 0)
            {
                var (i,j) = fila.Dequeue();
                if (i < 0 || i + 1 >= _x.Length || j < 0 || j + 1 >= _y.Length) return false;
                int a = No(i,j), b = a + 1, d = a + _x.Length, c = d + 1;
                if (!visitados.Add(a)) continue;
                if (!Visitar(a,b,i,j-1) || !Visitar(b,c,i+1,j) || !Visitar(c,d,i,j+1) || !Visitar(d,a,i-1,j)) return false;
            }
            return true;

            bool Visitar(int a, int b, int vizinhoX, int vizinhoY)
            {
                if (!_limites.TryGetValue((Math.Min(a,b), Math.Max(a,b)), out int id))
                {
                    fila.Enqueue((vizinhoX,vizinhoY));
                    return true;
                }
                if (id == int.MinValue || _borda.ContainsKey(a)) return false;
                _borda.Add(a, (b,id));
                return true;
            }
        }

        private AmbienteImplantacao Contorno(string fonte, double piso)
        {
            if (!_borda.Values.Any(v => v.Parede == 0) || _borda.Values.Select(v => v.Parede).Distinct().Count() < 5) return null;
            int inicio = _borda.Keys.Min(), atual = inicio;
            var pontos = new List<Ponto>();
            var paredes = new List<ParedeImplantacao>();
            do
            {
                if (!_borda.TryGetValue(atual, out var lado)) return null;
                int passo = lado.Fim - atual;
                var a = Posicao(atual, piso);
                pontos.Add(a);
                do
                {
                    _borda.Remove(atual);
                    atual += passo;
                } while (_borda.TryGetValue(atual, out var proximo) && proximo.Fim - atual == passo && proximo.Parede == lado.Parede);
                if (lado.Parede != 0) paredes.Add(new ParedeImplantacao(lado.Parede, a, Posicao(atual,piso)));
            } while (atual != inicio);

            // Uma ilha ou uma divisória solta produz outra borda. Não ignorar esse obstáculo.
            if (_borda.Count != 0) return null;
            string chave = fonte + ":corte:" + piso.ToString("F3", CultureInfo.InvariantCulture) + ":" +
                string.Join("/", pontos.Select(p => string.Format(CultureInfo.InvariantCulture, "{0},{1}", p.X, p.Y)));
            return new AmbienteImplantacao(chave, new[] { pontos }, paredes);
        }
    }
}
