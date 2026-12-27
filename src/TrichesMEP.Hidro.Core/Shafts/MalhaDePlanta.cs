using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;
using static TrichesMEP.Hidro.Core.Shafts.ContornosEmPlanta;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Células livres ligadas pelos quatro lados.</summary>
    internal sealed class RegiaoDaMalha
    {
        internal RegiaoDaMalha(IReadOnlyList<int> celulas, bool chegaABorda, bool encostaEmPorta)
        {
            Celulas = celulas; ChegaABorda = chegaABorda; EncostaEmPorta = encostaEmPorta;
        }

        internal IReadOnlyList<int> Celulas { get; }
        internal bool ChegaABorda { get; }
        /// <summary>Uma célula dela é vizinha, por um dos quatro lados, de célula tomada por porta.</summary>
        internal bool EncostaEmPorta { get; }
        internal double AreaMm2 => Celulas.Count * MalhaDePlanta.CelulaMm * MalhaDePlanta.CelulaMm;
    }

    /// <summary>A planta em células de 25 mm, livres ou tomadas pelo que separa um ambiente do outro. Ela só diz em que região um
    /// ponto está: a célula erra alguns milímetros, e toda medida sai dos contornos.</summary>
    internal sealed class MalhaDePlanta
    {
        internal const double CelulaMm = 25;
        private const double AlturaDoCorteMm = 1500;
        private const double AlemDasBarreirasMm = 1000;
        private const double PontaQueCresceMm = 50; // no modelo, a parede pode parar um pouco antes da outra
        private const double AteABarreiraMm = CelulaMm / 2 + Medida.Epsilon; // inclusive: a parede fina passa no meio de dois centros
        private const double AteACelulaMm = 40;
        private const int BlocosPorConferencia = 1000;
        private const int Livre = 0, TomadaPorParede = -1, TomadaPorPorta = -2, Borda = -3; // de 1 em diante, a região

        private readonly Ponto _canto, _direcao; // a primeira célula e para onde vão as colunas
        private readonly int _colunas, _linhas;
        private readonly int[] _celulas;
        private readonly List<RegiaoDaMalha> _regioes = new List<RegiaoDaMalha>();

        /// <param name="caixa">A partir da origem, na direção e na perpendicular dela.</param>
        private MalhaDePlanta(IReadOnlyList<Prisma> barreiras, Func<Prisma, bool> ehPorta, Ponto origem, Ponto direcao,
            (Ponto Minimo, Ponto Maximo) caixa, CancellationToken cancelar)
        {
            Barreiras = barreiras;
            // Uma volta de células de borda poupa a busca de conferir o limite a cada passo.
            int Fileira(double limiteMm) => (int)Math.Floor(Medida.SemRuido(limiteMm / CelulaMm));
            int coluna0 = Fileira(caixa.Minimo.X) - 1, linha0 = Fileira(caixa.Minimo.Y) - 1;
            _direcao = direcao;
            _canto = Somar(Somar(origem, direcao, coluna0 * CelulaMm), Perpendicular(direcao), linha0 * CelulaMm);
            _colunas = Fileira(caixa.Maximo.X) + 2 - coluna0; _linhas = Fileira(caixa.Maximo.Y) + 2 - linha0;
            _celulas = new int[_colunas * _linhas];
            for (int i = 0; i < _celulas.Length; i++)
                if (i < _colunas || i >= _celulas.Length - _colunas || i % _colunas == 0 || i % _colunas == _colunas - 1)
                    _celulas[i] = Borda;

            int blocos = 0;
            void Tomar(RegiaoEmPlanta regiao, int marca, int coluna, int linha, int colunas, int linhas)
            {
                if (colunas == 0 || linhas == 0) return;
                if (++blocos % BlocosPorConferencia == 0) cancelar.ThrowIfCancellationRequested();
                Ponto primeira = Centro(linha * _colunas + coluna);
                Ponto ultima = Centro((linha + linhas - 1) * _colunas + coluna + colunas - 1);
                Ponto meio = Somar(primeira, Vetor(primeira, ultima), 0.5);
                double raioMm = Medida.Horizontal(meio, primeira);
                if (!regiao.Cobre(meio, raioMm + AteABarreiraMm)) return;
                if (raioMm > 0 && !regiao.CobreCirculo(meio, raioMm, AteABarreiraMm, furoConta: false))
                {
                    int metade = colunas / 2, meiaAltura = linhas / 2;
                    Tomar(regiao, marca, coluna, linha, metade, meiaAltura);
                    Tomar(regiao, marca, coluna + metade, linha, colunas - metade, meiaAltura);
                    Tomar(regiao, marca, coluna, linha + meiaAltura, metade, linhas - meiaAltura);
                    Tomar(regiao, marca, coluna + metade, linha + meiaAltura, colunas - metade, linhas - meiaAltura);
                    return;
                }
                for (int l = linha; l < linha + linhas; l++)
                    for (int c = coluna; c < coluna + colunas; c++) _celulas[l * _colunas + c] = marca;
            }
            Ponto meioDaMalha = Somar(Centro(0), Vetor(Centro(0), Centro(_celulas.Length - 1)), 0.5);
            double alcanceMm = Medida.Horizontal(meioDaMalha, Centro(0)) + 2 * PontaQueCresceMm;
            // A porta fica dentro da parede: vem depois, para a célula ser dela.
            foreach (Prisma barreira in barreiras.Where(b => b.Regiao.Cobre(meioDaMalha, alcanceMm)).OrderBy(ehPorta))
                foreach (RegiaoEmPlanta parte in ComAsPontas(barreira))
                {
                    cancelar.ThrowIfCancellationRequested();
                    Tomar(parte, ehPorta(barreira) ? TomadaPorPorta : TomadaPorParede, 1, 1, _colunas - 2, _linhas - 2);
                }

            for (int i = 0; i < _celulas.Length; i++)
            {
                if (i % _colunas == 0) cancelar.ThrowIfCancellationRequested();
                if (_celulas[i] == Livre) _regioes.Add(RegiaoDesde(i));
            }
        }

        internal IReadOnlyList<Prisma> Barreiras { get; }
        internal IReadOnlyList<RegiaoDaMalha> Regioes => _regioes;

        /// <summary>O que separa ambientes, na ordem das referências: parede de qualquer espessura e pilar que cortam o plano a 1,5 m
        /// do nível, e porta e janela em qualquer altura. A mureta e o vidro de box ficam fora.</summary>
        internal static IReadOnlyList<Prisma> BarreirasDe(PavimentoLido pavimento)
        {
            double corteMm = pavimento.NivelMm + AlturaDoCorteMm;
            // Da parede partida bem no plano, corta a parte de cima.
            return pavimento.Da(CategoriaDoPrisma.ParedeLeve, CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.Pilar,
                CategoriaDoPrisma.PortaOuJanela).Where(e => e.Categoria == CategoriaDoPrisma.PortaOuJanela ||
                    (Medida.SemRuido(e.FundoMm - corteMm) <= 0 && Medida.SemRuido(e.TopoMm - corteMm) > 0)).ToList();
        }

        /// <summary>As malhas até esta distância dos pontos, sem passar de 1 m além das barreiras. Quase sempre é uma. O ponto perdido
        /// longe do prédio tem a dele: uma só cobriria tudo entre os dois.</summary>
        /// <param name="barreiras">As de <see cref="BarreirasDe"/>.</param>
        /// <param name="ehPorta">Quais delas contam em <see cref="RegiaoDaMalha.EncostaEmPorta"/>.</param>
        internal static IReadOnlyList<MalhaDePlanta> EmVolta(IReadOnlyList<Ponto> pontos, double alcanceMm,
            IReadOnlyList<Prisma> barreiras, Func<Prisma, bool> ehPorta, CancellationToken cancelar)
        {
            if (barreiras.Count == 0) return new MalhaDePlanta[0];
            // Os eixos são os do maior lado das barreiras, e não os do modelo: no prédio girado, cada célula cai no mesmo lugar dele.
            var (origem, fim) = barreiras.SelectMany(b => b.Regiao.Lados)
                .OrderByDescending(lado => Medida.SemRuido(Medida.Horizontal(lado.De, lado.Ate))).First();
            Ponto direcao = Unitario(Vetor(origem, fim)).Value;
            Ponto NosEixos(Ponto ponto) => new Ponto(Dot(Vetor(origem, ponto), direcao), Cross(direcao, Vetor(origem, ponto)), 0);

            var caixas = new List<(Ponto Minimo, Ponto Maximo)>();
            foreach (Ponto ponto in pontos)
            {
                var caixa = GradeDeRotas.Caixa(new[] { NosEixos(ponto) }, alcanceMm);
                int junta;
                while ((junta = caixas.FindIndex(c => !Vazia(Comum(c, caixa)))) >= 0)
                {
                    caixa = GradeDeRotas.Caixa(new[] { caixa.Minimo, caixa.Maximo, caixas[junta].Minimo, caixas[junta].Maximo }, 0);
                    caixas.RemoveAt(junta);
                }
                caixas.Add(caixa);
            }
            var dasBarreiras = GradeDeRotas.Caixa(
                barreiras.SelectMany(b => b.Regiao.Contorno).Select(NosEixos).ToList(), AlemDasBarreirasMm);
            return caixas.Select(caixa => Comum(caixa, dasBarreiras)).Where(caixa => !Vazia(caixa))
                .Select(caixa => new MalhaDePlanta(barreiras, ehPorta, origem, direcao, caixa, cancelar)).ToList();
        }

        internal Ponto Centro(int celula) => Somar(Somar(_canto, _direcao, (celula % _colunas + 0.5) * CelulaMm),
            Perpendicular(_direcao), (celula / _colunas + 0.5) * CelulaMm);

        /// <summary>A média dos centros das células.</summary>
        internal Ponto Meio(RegiaoDaMalha regiao) =>
            new Ponto(regiao.Celulas.Average(c => Centro(c).X), regiao.Celulas.Average(c => Centro(c).Y), 0);

        /// <summary>A região em que o ponto está. Nula dentro de barreira, na face dela e fora da malha.</summary>
        internal RegiaoDaMalha Em(Ponto ponto) => Barreiras.Any(b => b.Regiao.Cobre(ponto, Medida.Epsilon)) ? null : Perto(ponto);

        /// <summary>A região da célula livre mais próxima, a até 40 mm: junto da parede, a célula do ponto pode ser dela. A do outro
        /// lado de uma parede fina não serve.</summary>
        internal RegiaoDaMalha Perto(Ponto ponto)
        {
            List<RegiaoEmPlanta> junto = Barreiras.Select(b => b.Regiao).Where(r => r.Cobre(ponto, AteACelulaMm)).ToList();
            const int volta = (int)(AteACelulaMm / CelulaMm) + 1;
            Ponto doCanto = Vetor(_canto, ponto);
            double coluna = Math.Floor(Dot(doCanto, _direcao) / CelulaMm), linha = Math.Floor(Cross(_direcao, doCanto) / CelulaMm);
            RegiaoDaMalha achada = null;
            double menorMm = AteACelulaMm + Medida.Epsilon;
            for (double l = Math.Max(0, linha - volta); l <= Math.Min(_linhas - 1, linha + volta); l++)
                for (double c = Math.Max(0, coluna - volta); c <= Math.Min(_colunas - 1, coluna + volta); c++)
                {
                    int celula = (int)l * _colunas + (int)c;
                    if (_celulas[celula] <= Livre) continue;
                    Ponto centro = Centro(celula);
                    double mm = Medida.SemRuido(Medida.Horizontal(ponto, centro));
                    if (mm >= menorMm || junto.Any(r => r.Cruzamentos(ponto, centro).Any())) continue;
                    menorMm = mm; achada = _regioes[_celulas[celula] - 1];
                }
            return achada;
        }

        private RegiaoDaMalha RegiaoDesde(int celula)
        {
            int numero = _regioes.Count + 1;
            int[] passos = { -1, 1, -_colunas, _colunas };
            bool chegaABorda = false, encostaEmPorta = false;
            var celulas = new List<int> { celula };
            _celulas[celula] = numero;
            for (int i = 0; i < celulas.Count; i++)
                foreach (int passo in passos)
                {
                    int vizinha = celulas[i] + passo;
                    chegaABorda |= _celulas[vizinha] == Borda; encostaEmPorta |= _celulas[vizinha] == TomadaPorPorta;
                    if (_celulas[vizinha] != Livre) continue;
                    _celulas[vizinha] = numero; celulas.Add(vizinha);
                }
            return new RegiaoDaMalha(celulas, chegaABorda, encostaEmPorta);
        }

        /// <summary>A barreira com as pontas do maior lado prolongadas na malha.</summary>
        private static IEnumerable<RegiaoEmPlanta> ComAsPontas(Prisma barreira)
        {
            RegiaoEmPlanta parede = barreira.Regiao;
            if (barreira.Categoria != CategoriaDoPrisma.ParedeLeve && barreira.Categoria != CategoriaDoPrisma.ParedeEstrutural)
            {
                yield return parede;
                yield break;
            }
            // Em sentido anti-horário, a parede fica à esquerda de cada lado.
            List<Ponto> cantos = FaceDeApoio.Cantos(parede.Contorno);
            var (de, ate) = cantos.Select((canto, i) => (canto, cantos[(i + 1) % cantos.Count]))
                .OrderByDescending(lado => Medida.SemRuido(Medida.Horizontal(lado.Item1, lado.Item2))).First();
            Ponto direcao = Unitario(Vetor(de, ate)).Value, paraDentro = Perpendicular(direcao);
            Ponto meio = Somar(de, Vetor(de, ate), 0.5);
            double alcanceMm = 2 * Medida.Horizontal(de, ate);
            double espessuraMm = alcanceMm *
                parede.Cruzamentos(meio, Somar(meio, paraDentro, alcanceMm)).DefaultIfEmpty(0).Min();
            var aoLongo = Extensao(new[] { de, ate }, direcao);
            double naFaceMm = Dot(de, paraDentro);
            RegiaoEmPlanta Faixa(double inicio, double fim) => Retangulo(direcao, (inicio, fim), (naFaceMm, naFaceMm + espessuraMm));
            double antes = aoLongo.DeMm - PontaQueCresceMm, depois = aoLongo.AteMm + PontaQueCresceMm;
            bool TemCanto(Ponto ponto) => cantos.Any(p => Medida.Horizontal(p, ponto) <= Medida.Epsilon);
            if (cantos.Count == 4 && parede.Furos.Count == 0 && espessuraMm > 0 &&
                TemCanto(Somar(de, paraDentro, espessuraMm)) && TemCanto(Somar(ate, paraDentro, espessuraMm)) &&
                Faixa(antes, depois) is RegiaoEmPlanta retangulo)
            {
                yield return retangulo;
                yield break;
            }
            // A espessura medida no meio de uma parede em U pode cobrir o próprio vão.
            yield return parede;
            if (Faixa(antes, aoLongo.DeMm) is RegiaoEmPlanta inicio) yield return inicio;
            if (Faixa(aoLongo.AteMm, depois) is RegiaoEmPlanta fim) yield return fim;
        }

        private static (Ponto Minimo, Ponto Maximo) Comum((Ponto Minimo, Ponto Maximo) a, (Ponto Minimo, Ponto Maximo) b) =>
            (new Ponto(Math.Max(a.Minimo.X, b.Minimo.X), Math.Max(a.Minimo.Y, b.Minimo.Y), 0),
             new Ponto(Math.Min(a.Maximo.X, b.Maximo.X), Math.Min(a.Maximo.Y, b.Maximo.Y), 0));

        private static bool Vazia((Ponto Minimo, Ponto Maximo) caixa) =>
            caixa.Minimo.X >= caixa.Maximo.X || caixa.Minimo.Y >= caixa.Maximo.Y;
    }
}
