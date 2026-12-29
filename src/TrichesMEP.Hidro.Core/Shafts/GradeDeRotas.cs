using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Entreforro do pavimento em células de 100 mm, para um diâmetro de tubo: as células por onde ele passa e, em cada
    /// uma, entre que cotas o eixo cabe. A medida vale no centro da célula e em todo o passo até o centro da vizinha.</summary>
    public sealed class GradeDeRotas
    {
        internal const double FolgaDeObstaculoMm = 30;
        internal const int Fora = -1, Direcoes = 8;

        private const int DirecoesRetas = 4;
        private const double LadoMm = AlturasDoPavimento.CelulaDaGradeMm;
        private static readonly double DiagonalMm = LadoMm * Math.Sqrt(2);
        private static readonly int PassoRetoCentesimos = Chegada.Centesimos(LadoMm),
            PassoDiagonalCentesimos = Chegada.Centesimos(DiagonalMm);
        private static readonly int[] Rumo = { 0, 4, 2, 6, 1, 7, 3, 5 }; // por direção, em oitavos de volta
        // A 1%, uma rota de 100 m já pediria 1 m de queda.
        internal const double AlcanceDasPrumadasMm = 100000;
        // Mais que a diagonal da célula: toda parede cruzada por um passo fica a menos disto do centro de chegada.
        private const double ParedeNoPassoMm = 1.5 * LadoMm;

        private readonly double _origemXMm, _origemYMm;
        private readonly int _colunas, _linhas;
        private readonly int[] _passoNaColuna, _passoNaLinha; // por direção, em células
        private readonly bool[] _livre, _noPredio;
        private readonly bool[] _aoLadoDaDiagonal; // a diagonal só passa entre duas destas
        private readonly double[] _eixoMinimoMm, _eixoMaximoMm;
        // Só das células livres que têm viga ou parede.
        private readonly Dictionary<int, string[]> _vigas = new Dictionary<int, string[]>();
        private readonly Dictionary<int, List<Prisma>> _paredes = new Dictionary<int, List<Prisma>>();
        private readonly QuinasNoPasso _quinas;
        private const int MaximoDeLocaisGuardados = 2048, MaximoDeCelulasPorLocal = 64;
        private readonly Dictionary<(Ponto, Ponto, Ponto, Ponto, Ponto, Ponto, Ponto, double, double), Lazy<PontasNoShaft>> _pontas = new();

        /// <param name="prumadas">Centro da área coberta: a grade vai até 100 m delas.</param>
        /// <param name="rebaixoDoForroMm">Quanto o forro fica abaixo do das alturas, no pavimento inteiro.</param>
        public GradeDeRotas(PavimentoLido pavimento, AlturasDoPavimento alturas, IReadOnlyList<RegiaoEmPlanta> areasSemTubo,
            IReadOnlyList<Ponto> prumadas, double diametroExternoMm, double descidaDaCurvaMm, double rebaixoDoForroMm = 0)
        {
            // Com a descida negativa, o tubo sairia acima da laje.
            if (prumadas.Count == 0 || !Medida.Positivo(diametroExternoMm) || !Medida.Finito(descidaDaCurvaMm) || descidaDaCurvaMm < 0)
                throw new ArgumentException(
                    "A grade precisa de uma prumada, de um diâmetro positivo e de uma descida da curva que não seja negativa.");
            DoTubo = new ObstaculosDoTubo(pavimento, alturas, areasSemTubo, diametroExternoMm, descidaDaCurvaMm, rebaixoDoForroMm);
            IReadOnlyList<Prisma> cobertura = pavimento.CoberturaDoTeto;
            if (cobertura.Count > 0)
            {
                // Um elemento perdido longe do prédio não aumenta a grade.
                var (minimo, maximo) = Caixa(cobertura.SelectMany(e => e.Regiao.Contorno).ToList(), PavimentoLido.ForroOuPisoProximoMm);
                var (perto, longe) = Caixa(prumadas, AlcanceDasPrumadasMm);
                // Uma volta de células bloqueadas em torno da grade poupa a busca de conferir a borda a cada passo.
                _origemXMm = (Math.Floor(Math.Max(minimo.X, perto.X) / LadoMm) - 1) * LadoMm;
                _origemYMm = (Math.Floor(Math.Max(minimo.Y, perto.Y) / LadoMm) - 1) * LadoMm;
                _colunas = Math.Max(0, (int)Math.Ceiling((Math.Min(maximo.X, longe.X) - _origemXMm) / LadoMm) + 1);
                _linhas = Math.Max(0, (int)Math.Ceiling((Math.Min(maximo.Y, longe.Y) - _origemYMm) / LadoMm) + 1);
            }
            _passoNaColuna = new[] { 1, -1, 0, 0, 1, 1, -1, -1 };
            _passoNaLinha = new[] { 0, 0, _colunas, -_colunas, _colunas, -_colunas, _colunas, -_colunas };
            _livre = new bool[_colunas * _linhas]; _noPredio = new bool[_livre.Length];
            // A face que cruza a diagonal fica a até metade dela de um dos centros, e a que só se aproxima do meio tem quina ali. O tubo
            // com esse alcance já está conferido: resta não sair do prédio. Com um mais fino, uma chapa caberia entre os centros.
            _aoLadoDaDiagonal = DoTubo.AlcanceMm >= DiagonalMm / 2 ? _noPredio : _livre;
            _eixoMinimoMm = new double[_livre.Length]; _eixoMaximoMm = new double[_livre.Length];

            var avaliar = new bool[_livre.Length];
            // As caixas de cobertura podem se sobrepor. Marca primeiro para avaliar cada centro uma única vez.
            foreach (Prisma elemento in cobertura)
                foreach (int celula in NaCaixa(elemento.Regiao.Contorno, PavimentoLido.ForroOuPisoProximoMm))
                    avaliar[celula] = true;
            const int bloco = 2048;
            CalculoEmParalelo.Para((avaliar.Length + bloco - 1) / bloco, default, i =>
            {
                int limite = Math.Min((i + 1) * bloco, avaliar.Length);
                for (int j = i * bloco; j < limite; j++)
                    if (avaliar[j]) Avaliar(j);
            });
            IndexarParedes();
            _quinas = new QuinasNoPasso(this);
        }

        private GradeDeRotas(GradeDeRotas outra, ObstaculosDoTubo doTubo, IEnumerable<RegiaoEmPlanta> mudadas)
        {
            DoTubo = doTubo;
            _origemXMm = outra._origemXMm; _origemYMm = outra._origemYMm; _colunas = outra._colunas; _linhas = outra._linhas;
            _passoNaColuna = outra._passoNaColuna; _passoNaLinha = outra._passoNaLinha;
            _livre = (bool[])outra._livre.Clone(); _noPredio = outra._noPredio;
            _aoLadoDaDiagonal = outra._aoLadoDaDiagonal == outra._livre ? _livre : _noPredio;
            _eixoMinimoMm = (double[])outra._eixoMinimoMm.Clone(); _eixoMaximoMm = (double[])outra._eixoMaximoMm.Clone();
            foreach (var par in outra._vigas) _vigas.Add(par.Key, par.Value);
            foreach (var area in mudadas)
                foreach (int celula in NaCaixa(area.Contorno, DoTubo.AlcanceMm))
                {
                    if (!area.Cobre(Centro(celula), DoTubo.AlcanceMm)) continue;
                    _livre[celula] = false;
                    _vigas.Remove(celula);
                    Avaliar(celula);
                }
            IndexarParedes();
            _quinas = new QuinasNoPasso(this);
        }

        /// <summary>A mesma grade com outras áreas sem tubo. Medir as células é quase todo o custo da grade, e pôr ou tirar uma área só
        /// muda as que ficam ao alcance dela.</summary>
        internal GradeDeRotas ComOutrasAreas(IEnumerable<RegiaoEmPlanta> mudadas, ObstaculosDoTubo doTubo) =>
            new GradeDeRotas(this, doTubo, mudadas);

        internal int Celulas => _livre.Length;
        internal ObstaculosDoTubo DoTubo { get; }

        // Prumadas diferentes consultam a mesma ponta. A grade já fixa diâmetro, obstáculos e rebaixo.
        // Não arredondar a geometria: uma diferença pequena junto à viga pode mudar a queda disponível.
        internal PontasNoShaft PontasEm(RegiaoEmPlanta shaft, Ponto centro, LugaresDoTubo lugares, double declividade, int celulas)
        {
            PontasNoShaft Criar(bool guardar) => new PontasNoShaft(this, shaft, centro, lugares, declividade, guardar);
            var cantos = shaft.Contorno;
            if (cantos.Count != 4 || celulas > MaximoDeCelulasPorLocal) return Criar(false);
            var chave = (centro, cantos[0], cantos[1], cantos[2], cantos[3], lugares.Primeiro, lugares.Ultimo,
                lugares.AteABordaMm, declividade);
            Lazy<PontasNoShaft> pontas;
            lock (_pontas)
            {
                if (!_pontas.TryGetValue(chave, out pontas) && _pontas.Count < MaximoDeLocaisGuardados)
                    _pontas[chave] = pontas = new Lazy<PontasNoShaft>(() => Criar(true));
            }
            return pontas?.Value ?? Criar(false);
        }

        /// <summary>A passagem mais estreita que a grade sempre vê para o desvio, DN 100 ou maior, em qualquer giro: o tubo com a folga dos
        /// dois lados e uma célula, para algum centro cair nela.</summary>
        internal double PassagemGarantidaMm => 2 * DoTubo.AlcanceMm + LadoMm;

        internal static int PassoCentesimos(int direcao) => direcao < DirecoesRetas ? PassoRetoCentesimos : PassoDiagonalCentesimos;

        /// <summary>De um passo ao seguinte, em curvas de 45 graus. Nenhuma quando o seguinte é o primeiro da rota.</summary>
        internal static int CurvasEntre(int direcao, int seguinte)
        {
            if (direcao == Fora) return 0;
            int entre = Math.Abs(Rumo[direcao] - Rumo[seguinte]);
            return Math.Min(entre, Direcoes - entre);
        }

        internal bool Livre(int celula) => _livre[celula];
        internal double EixoMinimoMm(int celula) => _eixoMinimoMm[celula];
        internal double EixoMaximoMm(int celula) => _eixoMaximoMm[celula];

        internal Ponto Centro(int celula) =>
            new Ponto(_origemXMm + (celula % _colunas + 0.5) * LadoMm, _origemYMm + (celula / _colunas + 0.5) * LadoMm, 0);

        /// <summary>Células, fora a volta bloqueada, com o centro na caixa envolvente dos pontos, aumentada da margem.</summary>
        internal IEnumerable<int> NaCaixa(IReadOnlyList<Ponto> pontos, double margemMm)
        {
            var (minimo, maximo) = Caixa(pontos, margemMm);
            int primeiraColuna = Limitar(Math.Ceiling((minimo.X - _origemXMm) / LadoMm - 0.5), 1, _colunas);
            int ultimaColuna = Limitar(Math.Floor((maximo.X - _origemXMm) / LadoMm - 0.5), -1, _colunas - 2);
            int ultimaLinha = Limitar(Math.Floor((maximo.Y - _origemYMm) / LadoMm - 0.5), -1, _linhas - 2);
            for (int linha = Limitar(Math.Ceiling((minimo.Y - _origemYMm) / LadoMm - 0.5), 1, _linhas); linha <= ultimaLinha; linha++)
                for (int coluna = primeiraColuna; coluna <= ultimaColuna; coluna++)
                    yield return linha * _colunas + coluna;
        }

        /// <summary>Células livres de uma região, como o retângulo do shaft ou um destino: as que têm o centro nela ou na borda
        /// dela. Sem nenhuma, as que ficam a até uma célula: junto a pilar, a faixa livre de um shaft estreito pode cair entre
        /// dois centros.</summary>
        internal IReadOnlyList<int> LivresNa(RegiaoEmPlanta regiao)
        {
            List<int> dentro = LivresAte(regiao, Medida.Epsilon);
            return dentro.Count > 0 ? dentro : LivresAte(regiao, LadoMm);
        }

        /// <summary>A célula do ponto, ou <see cref="Fora"/>.</summary>
        internal int Celula(Ponto ponto)
        {
            double coluna = Math.Floor((ponto.X - _origemXMm) / LadoMm), linha = Math.Floor((ponto.Y - _origemYMm) / LadoMm);
            return coluna >= 0 && coluna < _colunas && linha >= 0 && linha < _linhas ? (int)linha * _colunas + (int)coluna : Fora;
        }

        /// <summary>A célula ao lado a que o tubo passa, numa das oito direções, ou <see cref="Fora"/>. As quatro primeiras são as
        /// retas.</summary>
        internal int Vizinha(int celula, int direcao)
        {
            int vizinha = LivreAoLado(celula, direcao);
            if (vizinha == Fora || !_quinas.TemNaCelula(celula)) return vizinha;
            var (minimoMm, maximoMm) = _quinas.Limites(celula, vizinha);
            return maximoMm >= Math.Max(minimoMm, Math.Max(_eixoMinimoMm[celula], _eixoMinimoMm[vizinha])) ? vizinha : Fora;
        }

        /// <summary>A mesma, sem olhar as quinas entre os dois centros.</summary>
        internal int LivreAoLado(int celula, int direcao)
        {
            int naColuna = _passoNaColuna[direcao], naLinha = _passoNaLinha[direcao], vizinha = celula + naColuna + naLinha;
            bool passa = _livre[vizinha] &&
                (direcao < DirecoesRetas || (_aoLadoDaDiagonal[celula + naColuna] && _aoLadoDaDiagonal[celula + naLinha]));
            return passa ? vizinha : Fora;
        }

        /// <summary>Entre que cotas o eixo cabe no passo inteiro, em qualquer sentido: o tubo entra nele já abaixo do máximo das duas
        /// células e sai ainda acima do mínimo das duas. A quina que só o meio alcança também conta.</summary>
        internal (double MinimoMm, double MaximoMm) NoPasso(int celula, int vizinha)
        {
            if (!_quinas.TemNaCelula(celula))
                return (Math.Max(_eixoMinimoMm[celula], _eixoMinimoMm[vizinha]),
                    Math.Min(_eixoMaximoMm[celula], _eixoMaximoMm[vizinha]));
            var (minimoMm, maximoMm) = _quinas.Limites(celula, vizinha);
            return (Math.Max(minimoMm, Math.Max(_eixoMinimoMm[celula], _eixoMinimoMm[vizinha])),
                Math.Min(maximoMm, Math.Min(_eixoMaximoMm[celula], _eixoMaximoMm[vizinha])));
        }

        /// <summary>Estrutura sob a qual o tubo passa na célula.</summary>
        internal IEnumerable<string> VigasDa(int celula) =>
            _vigas.TryGetValue(celula, out string[] vigas) ? vigas : Enumerable.Empty<string>();

        /// <summary>Paredes leves cruzadas pelo passo que chega ao centro da célula.</summary>
        internal IEnumerable<string> ParedesCruzadas(Ponto de, int ate) =>
            _paredes.TryGetValue(ate, out List<Prisma> paredes)
                ? ObstaculosDoTubo.Cruzadas(paredes, de, Centro(ate)) : Enumerable.Empty<string>();

        private List<int> LivresAte(RegiaoEmPlanta regiao, double distanciaMm) => NaCaixa(regiao.Contorno, distanciaMm)
            .Where(c => _livre[c] && regiao.DistanciaMm(Centro(c)) <= distanciaMm).ToList();

        private void Avaliar(int celula)
        {
            Ponto centro = Centro(celula);
            _noPredio[celula] = DoTubo.SobOTeto(centro);
            if (!_noPredio[celula] || !DoTubo.TentarEixo(centro, out double minimoMm, out double maximoMm, out string[] vigas)) return;
            _livre[celula] = true; _eixoMinimoMm[celula] = minimoMm; _eixoMaximoMm[celula] = maximoMm;
            if (vigas.Length > 0) lock (_vigas) _vigas[celula] = vigas;
        }

        // Cada parede visita só as células ao alcance dela, na mesma ordem em que a rota lê as travessias.
        private void IndexarParedes()
        {
            foreach (var (parede, limiteMm) in DoTubo.ParedesComLimite)
                foreach (int celula in NaCaixa(parede.Regiao.Contorno, ParedeNoPassoMm))
                {
                    if (!_livre[celula] || limiteMm <= _eixoMinimoMm[celula] ||
                        !parede.Regiao.Cobre(Centro(celula), ParedeNoPassoMm)) continue;
                    if (!_paredes.TryGetValue(celula, out List<Prisma> paredes))
                        _paredes[celula] = paredes = new List<Prisma>();
                    paredes.Add(parede);
                }
        }

        internal static (Ponto Minimo, Ponto Maximo) Caixa(IReadOnlyList<Ponto> pontos, double margemMm) =>
            (new Ponto(pontos.Min(p => p.X) - margemMm, pontos.Min(p => p.Y) - margemMm, 0),
             new Ponto(pontos.Max(p => p.X) + margemMm, pontos.Max(p => p.Y) + margemMm, 0));

        // Limita antes de converter, para um ponto muito distante não estourar o inteiro.
        private static int Limitar(double valor, int minimo, int maximo) => (int)Math.Min(Math.Max(valor, minimo), maximo);
    }
}
