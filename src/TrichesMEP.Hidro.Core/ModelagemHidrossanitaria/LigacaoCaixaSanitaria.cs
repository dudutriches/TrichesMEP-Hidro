using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    internal static class LigacaoCaixaSanitaria
    {
        internal const double ReservaNormalEmDn = 2;
        internal const double ReservaCompactaEmDn = 1.25;

        // Usa as normais externas das bocas. A chegada permanece do lado externo da face de entrada. Quando só falta altura, vem a medida que faria
        // sair a primeira rota e a descida que ela pede além da declividade mínima. A do desvio pede mais 3 DN. A sobra que não chega a 2 DN vira
        // declividade; acima do teto, ela desce a 45° onde houver lugar.
        internal static (List<Ponto> Rota, (double Mm, double DescidaMm)? Falta) Calcular(PecaSanitaria fonte, EntradaCaixaSanitaria entrada, int dn,
            double tetoPercentual)
        {
            Ponto saida = fonte.SaidaMm, fim = entrada.PontoMm;
            var eixoFinal = entrada.Direcao;
            if (eixoFinal.HasValue && (!Medida.Finito(eixoFinal.Value) || Math.Abs(eixoFinal.Value.Z) > 0.1)) return (null, null);
            if (eixoFinal.HasValue && Projecao(fim, saida, eixoFinal.Value) < -Medida.Epsilon) return (null, null);
            bool vertical = fonte.SaidaVertical;
            var eixoInicial = vertical ? null : fonte.DirecaoSaida;
            if (eixoInicial.HasValue && eixoInicial.Value.Z < -DeclividadeRamal.MinimoUsual(dn) / 100)
                saida = new Ponto(saida.X + 2 * dn * eixoInicial.Value.X, saida.Y + 2 * dn * eixoInicial.Value.Y,
                    saida.Z + 2 * dn * eixoInicial.Value.Z);
            IEnumerable<(List<Ponto> Pontos, bool QuedaObrigatoria)> Plantas()
            {
                var nominal = CaminhoDe45(saida, fim, eixoInicial, eixoFinal, dn);
                if (nominal != null) yield return (nominal, false);
                if (eixoInicial.HasValue && eixoFinal.HasValue)
                {
                    var desvio = Deslocar(saida, eixoInicial.Value, 3 * dn);
                    var restante = CaminhoDe45(desvio, fim, null, eixoFinal, dn);
                    if (restante != null)
                    {
                        restante.Insert(0, saida);
                        yield return (restante, true);
                    }
                }
            }
            (double, double)? falta = null;
            foreach (var candidata in Plantas())
            {
                var planta = candidata.Pontos;
                if (planta == null || (eixoFinal.HasValue && planta.Any(p => Projecao(fim, p, eixoFinal.Value) < -Medida.Epsilon))) continue;
                double comprimento = 0;
                for (int j = 1; j < planta.Count; j++) comprimento += Medida.Horizontal(planta[j - 1], planta[j]);
                double declive = DeclividadeRamal.MinimoUsual(dn) / 100;
                double excesso = saida.Z - fim.Z - comprimento * declive;
                double exigido = vertical ? 2 * dn : candidata.QuedaObrigatoria ? 3 * dn : -1e-7;
                if (excesso < exigido)
                {
                    // A saída inclinada já desce nos primeiros 2 DN: o que passa da declividade mínima também é descida.
                    double daSaida = fonte.SaidaMm.Z - saida.Z - Medida.Horizontal(fonte.SaidaMm, saida) * declive;
                    falta ??= (exigido - excesso, Math.Max(0, exigido) + daSaida);
                    continue;
                }
                var rota = ComCotas(planta, comprimento, excesso, dn, eixoInicial.HasValue ? 1 : 0, tetoPercentual);
                if (!saida.Equals(fonte.SaidaMm)) rota.Insert(0, fonte.SaidaMm);
                return (rota, null);
            }
            return (null, falta);
        }

        // As cotas do caminho: a declividade mínima e, no pé da descida, a sobra. Sem descida, a sobra vira declividade do tubo.
        private static List<Ponto> ComCotas(List<Ponto> planta, double comprimento, double sobra, int dn, int vertice, double tetoPercentual)
        {
            double declive = DeclividadeRamal.MinimoUsual(dn) / 100, z = planta[0].Z;
            Ponto fim = planta.Last();
            var (pontos, pe) = ComDescida(planta, sobra, (tetoPercentual / 100 - declive) * comprimento, dn, vertice);
            if (pe == 0) declive = (z - fim.Z) / comprimento;
            var rota = new List<Ponto> { planta[0] };
            for (int j = 1; j < pontos.Count; j++)
            {
                z -= Medida.Horizontal(pontos[j - 1], pontos[j]) * declive;
                if (j == pe) z -= sobra;
                rota.Add(j == pontos.Count - 1 ? fim : new Ponto(pontos[j].X, pontos[j].Y, z));
            }
            return rota;
        }

        // Onde a sobra desce: a planta com o alto e o pé da descida e o índice do pé, 0 sem ela. A partir de 2 DN cabem as duas curvas de 90° da
        // queda vertical, no vértice indicado. Com menos, o tubo absorve o que o teto deixa. Acima disso, dois joelhos de 45° no primeiro trecho
        // reto com lugar para a reserva entre eles e de cada lado.
        private static (List<Ponto> Planta, int Pe) ComDescida(List<Ponto> planta, double sobra, double absorvida, int dn, int vertice)
        {
            if (sobra >= 2 * dn)
                return vertice == planta.Count - 1 ? NoMeio(planta, 1, 0) : (Inserir(planta, vertice, planta[vertice]), vertice + 1);
            bool Cabe(int j)
            {
                var (minima, maxima) = SobraA45(Medida.Horizontal(planta[j - 1], planta[j]), dn);
                return minima <= sobra && sobra <= maxima;
            }
            int trecho = sobra <= absorvida ? 0 : Enumerable.Range(1, planta.Count - 1).FirstOrDefault(Cabe);
            return trecho == 0 ? (planta, 0) : NoMeio(planta, trecho, sobra / DescidaPorMmA45(dn));
        }

        // A sobra que a descida a 45° vence num trecho reto: com a reserva entre os centros dos joelhos e de cada lado da diagonal.
        internal static (double Minima, double Maxima) SobraA45(double trechoMm, int dn)
        {
            double porMm = DescidaPorMmA45(dn), diagonal = InclinacaoA45(DeclividadeRamal.MinimoUsual(dn) / 100), reserva = ReservaNormalEmDn * dn;
            return (reserva * porMm / Math.Sqrt(1 + diagonal * diagonal), (trechoMm - 2 * reserva) * porMm);
        }

        // Quanto a diagonal desce além da declividade mínima em cada milímetro de planta.
        private static double DescidaPorMmA45(int dn)
        {
            double declive = DeclividadeRamal.MinimoUsual(dn) / 100;
            return InclinacaoA45(declive) - declive;
        }

        // A descida no meio do trecho que termina nesse vértice. A vertical não tem projeção em planta.
        private static (List<Ponto> Planta, int Pe) NoMeio(List<Ponto> planta, int vertice, double projecao)
        {
            Ponto a = planta[vertice - 1], b = planta[vertice];
            double x = (a.X + b.X) / 2, y = (a.Y + b.Y) / 2, f = projecao / Medida.Horizontal(a, b) / 2;
            double dx = f * (b.X - a.X), dy = f * (b.Y - a.Y);
            return (Inserir(planta, vertice, new Ponto(x - dx, y - dy, 0), new Ponto(x + dx, y + dy, 0)), vertice + 1);
        }

        private static List<Ponto> Inserir(List<Ponto> planta, int indice, params Ponto[] novos) =>
            planta.Take(indice).Concat(novos).Concat(planta.Skip(indice)).ToList();

        // Inclinação do tubo que faz 45° no espaço com outro de declividade q, no mesmo plano vertical.
        internal static double InclinacaoA45(double q) => Math.Tan(Math.PI / 4 + Math.Atan(q));

        private static double Projecao(Ponto a, Ponto b, Ponto dir) => (b.X - a.X) * dir.X + (b.Y - a.Y) * dir.Y;

        private static Ponto Deslocar(Ponto a, Ponto dir, double mm)
        {
            double norma = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
            return new Ponto(a.X + dir.X / norma * mm, a.Y + dir.Y / norma * mm, 0);
        }

        // Com bocas fixas, a direção da primeira e da última reta é dada pelas famílias. Os
        // comprimentos intermediários são resolvidos em planta, mantendo cada mudança em 45°.
        internal static List<Ponto> CaminhoDe45(Ponto inicio, Ponto fim, Ponto? saida, Ponto? entrada, int dn,
            double reservaMm = 0, int ladoDoDesvio = 0, bool resguardarFace = true, bool compacto = false,
            double minimoInicial = 0, double minimoFinal = 0)
        {
            double dx = fim.X - inicio.X, dy = fim.Y - inicio.Y;
            double minimo = Math.Max((compacto ? ReservaCompactaEmDn : ReservaNormalEmDn) * dn, reservaMm);
            if (Math.Sqrt(dx * dx + dy * dy) < minimo) return null;
            if (!saida.HasValue && !entrada.HasValue) return new List<Ponto> { inicio, fim };
            double baseAngular = saida.HasValue ? Math.Atan2(saida.Value.Y, saida.Value.X) :
                Math.Atan2(-entrada.Value.Y, -entrada.Value.X);
            if (!TentarOctanteDeChegada(inicio, fim, entrada, resguardarFace, baseAngular, out var chegada)) return null;
            var busca = new BuscaPlanta45(inicio, fim, resguardarFace ? entrada : null, chegada,
                ConstruirEixosOctogonais(baseAngular), ladoDoDesvio, minimo, minimoInicial, minimoFinal);
            // Preferir menos curvas e, entre elas, o menor percurso.
            for (int n = 1; n <= 5; n++)
            {
                var melhor = busca.BuscarComTrechos(n, saida.HasValue);
                if (melhor != null) return melhor;
            }
            return null;
        }

        private static bool TentarOctanteDeChegada(Ponto inicio, Ponto fim, Ponto? entrada, bool resguardarFace,
            double baseAngular, out int? chegada)
        {
            chegada = null;
            if (!entrada.HasValue) return true;
            // O primeiro vértice é comum a todos os caminhos e também precisa respeitar a face.
            if (resguardarFace && Projecao(fim, inicio, entrada.Value) < -Medida.Epsilon) return false;
            double a = Math.Atan2(-entrada.Value.Y, -entrada.Value.X) - baseAngular;
            int k = (int)Math.Round(a / (Math.PI / 4));
            if (Math.Abs(a - k * Math.PI / 4) > Math.PI / 720) return false;
            chegada = (k % 8 + 8) % 8;
            return true;
        }

        private static Ponto[] ConstruirEixosOctogonais(double baseAngular)
        {
            var eixos = new Ponto[8];
            for (int i = 0; i < eixos.Length; i++)
            {
                double angulo = baseAngular + i * (Math.PI / 4);
                eixos[i] = new Ponto(Math.Cos(angulo), Math.Sin(angulo), 0);
            }
            return eixos;
        }

        private struct BuscaPlanta45
        {
            private readonly Ponto _inicio, _fim;
            private readonly Ponto? _face;
            private readonly int? _chegada;
            private readonly Ponto[] _eixos, _vertices;
            private readonly int[] _direcoes;
            private readonly int _ladoDoDesvio;
            private readonly double _minimo, _extraInicial, _extraFinal;
            private double _menorComprimento;
            private List<Ponto> _melhor;

            internal BuscaPlanta45(Ponto inicio, Ponto fim, Ponto? face, int? chegada, Ponto[] eixos,
                int ladoDoDesvio, double minimo, double minimoInicial, double minimoFinal)
            {
                _inicio = inicio;
                _fim = fim;
                _face = face;
                _chegada = chegada;
                _eixos = eixos;
                _ladoDoDesvio = ladoDoDesvio;
                _minimo = minimo;
                _extraInicial = Math.Max(0, minimoInicial - minimo);
                _extraFinal = Math.Max(0, minimoFinal - minimo);
                _direcoes = new int[5];
                _vertices = new Ponto[6];
                _vertices[0] = inicio;
                _menorComprimento = double.MaxValue;
                _melhor = null;
            }

            internal List<Ponto> BuscarComTrechos(int n, bool saidaFixa)
            {
                for (int primeiro = 0; primeiro < (saidaFixa ? 1 : 8); primeiro++)
                    Continuar(0, n, primeiro);
                return _melhor;
            }

            private bool PodeAlcancarChegada(int octanteAtual, int passosRestantes)
            {
                if (!_chegada.HasValue) return true;
                int diff = Math.Abs(octanteAtual - _chegada.Value);
                int dist = diff <= 4 ? diff : 8 - diff;
                // Cada curva avança ou recua um octante. Passos extras só cabem em pares.
                return dist <= passosRestantes && ((passosRestantes - dist) & 1) == 0;
            }

            private void Continuar(int i, int n, int atual)
            {
                if (!PodeAlcancarChegada(atual, n - 1 - i)) return;
                if (i < 2 && !LadoCompativel(i, atual)) return;
                _direcoes[i] = atual;
                if (i == n - 1)
                {
                    AvaliarFolha(n);
                    return;
                }
                Continuar(i + 1, n, (atual + 1) % 8);
                Continuar(i + 1, n, (atual + 7) % 8);
            }

            private bool LadoCompativel(int i, int atual)
            {
                // A primeira direção lateral define o lado. Se a saída é axial, a curva de 45° já o define.
                if (_ladoDoDesvio == 0 || atual == 0 || atual == 4) return true;
                if (i == 1 && _direcoes[0] != 0 && _direcoes[0] != 4) return true;
                return (atual < 4 ? 1 : -1) == _ladoDoDesvio;
            }

            private void AvaliarFolha(int n)
            {
                double somaX = 0, somaY = 0;
                for (int i = 0; i < n; i++)
                {
                    ref readonly var eixo = ref _eixos[_direcoes[i]];
                    somaX += eixo.X;
                    somaY += eixo.Y;
                }
                ref readonly var primeiro = ref _eixos[_direcoes[0]];
                ref readonly var ultimo = ref _eixos[_direcoes[n - 1]];
                double reservaFinal = n == 1 ? Math.Max(0, _extraFinal - _extraInicial) : _extraFinal;
                double x = _fim.X - _inicio.X - _minimo * somaX - _extraInicial * primeiro.X - reservaFinal * ultimo.X;
                double y = _fim.Y - _inicio.Y - _minimo * somaY - _extraInicial * primeiro.Y - reservaFinal * ultimo.Y;
                // O saldo em planta pode ser composto por até duas direções do percurso.
                for (int i = 0; i < n; i++)
                for (int j = i; j < n; j++)
                    TestarParDeDirecoes(n, i, j, x, y, reservaFinal);
            }

            private void TestarParDeDirecoes(int n, int i, int j, double x, double y, double reservaFinal)
            {
                if (!ResolverComprimentosExtras(i, j, x, y, out double m, out double l)) return;
                if (m < -1e-6 || l < -1e-6) return;
                double comprimento = n * _minimo + _extraInicial + reservaFinal + m + l;
                if (comprimento >= _menorComprimento - (_ladoDoDesvio == 0 ? 0 : Medida.Epsilon)) return;
                if (!MontarVerticesValidos(n, i, j, m, l)) return;
                _melhor = new List<Ponto>(n + 1);
                for (int k = 0; k <= n; k++) _melhor.Add(_vertices[k]);
                _menorComprimento = comprimento;
            }

            private bool ResolverComprimentosExtras(int i, int j, double x, double y, out double m, out double l)
            {
                ref readonly var u = ref _eixos[_direcoes[i]];
                m = l = 0;
                if (i == j)
                {
                    if (Math.Abs(x * u.Y - y * u.X) > 1e-6) return false;
                    m = x * u.X + y * u.Y;
                    return true;
                }
                ref readonly var v = ref _eixos[_direcoes[j]];
                double det = u.X * v.Y - u.Y * v.X;
                if (Math.Abs(det) < 1e-6) return false;
                m = (x * v.Y - y * v.X) / det;
                l = (u.X * y - u.Y * x) / det;
                return true;
            }

            private bool MontarVerticesValidos(int n, int i, int j, double m, double l)
            {
                for (int k = 0; k < n - 1; k++)
                {
                    double d = _minimo + (k == 0 ? _extraInicial : 0) + (k == i ? m : 0) + (k == j ? l : 0);
                    var anterior = _vertices[k];
                    var eixo = _eixos[_direcoes[k]];
                    _vertices[k + 1] = new Ponto(anterior.X + d * eixo.X, anterior.Y + d * eixo.Y, 0);
                }
                if (_face.HasValue)
                    for (int k = 1; k < n; k++)
                        if (Projecao(_fim, _vertices[k], _face.Value) < -Medida.Epsilon) return false;
                _vertices[n] = _fim;
                return true;
            }
        }
    }
}
