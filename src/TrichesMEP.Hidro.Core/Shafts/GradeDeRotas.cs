using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Como o tubo sai da curva num ponto: a cota do eixo, as vigas que a rebaixam e as paredes até o centro da célula.</summary>
    internal sealed class PartidaDoTubo
    {
        public PartidaDoTubo(double eixoMm, IReadOnlyList<string> vigas, IReadOnlyList<string> paredes)
        {
            EixoMm = eixoMm; Vigas = vigas; Paredes = paredes;
        }

        public double EixoMm { get; }
        public IReadOnlyList<string> Vigas { get; }
        public IReadOnlyList<string> Paredes { get; }
    }

    /// <summary>Entreforro do pavimento em células de 100 mm, para um diâmetro de tubo: as células por onde ele passa e, em cada
    /// uma, entre que cotas o eixo cabe. A medida vale no centro da célula.</summary>
    public sealed class GradeDeRotas
    {
        internal const double FolgaDeObstaculoMm = 30;
        internal const int Fora = -1, Direcoes = 8;

        private const int DirecoesRetas = 4;
        private const double LadoMm = AlturasDoPavimento.CelulaDaGradeMm;
        private static readonly int PassoRetoCentesimos = Chegada.Centesimos(LadoMm),
            PassoDiagonalCentesimos = Chegada.Centesimos(LadoMm * Math.Sqrt(2));
        // A 1%, uma rota de 100 m já pediria 1 m de queda.
        private const double AlcanceDasPrumadasMm = 100000;
        // Mais que a diagonal da célula: toda parede cruzada por um passo fica a menos disto do centro de chegada.
        private const double ParedeNoPassoMm = 1.5 * LadoMm;

        private readonly PavimentoLido _pavimento;
        private readonly AlturasDoPavimento _alturas;
        private readonly IReadOnlyList<Prisma> _paredesLeves;
        private readonly double _raioMm, _alcanceMm, _descidaDaCurvaMm, _origemXMm, _origemYMm;
        private readonly int _colunas, _linhas;
        private readonly int[] _passoNaColuna, _passoNaLinha; // por direção, em células
        private readonly bool[] _livre;
        private readonly double[] _eixoMinimoMm, _eixoMaximoMm;
        // Só das células livres que têm viga ou parede.
        private readonly Dictionary<int, Prisma[]> _vigas = new Dictionary<int, Prisma[]>(), _paredes = new Dictionary<int, Prisma[]>();

        /// <param name="prumadas">Centro da área coberta: a grade vai até 100 m delas.</param>
        /// <param name="rebaixoDoForroMm">Quanto o forro fica abaixo do das alturas, no pavimento inteiro.</param>
        public GradeDeRotas(PavimentoLido pavimento, AlturasDoPavimento alturas, IReadOnlyList<RegiaoEmPlanta> areasSemTubo,
            IReadOnlyList<Ponto> prumadas, double diametroExternoMm, double descidaDaCurvaMm, double rebaixoDoForroMm = 0)
        {
            // Com a descida negativa, o tubo sairia acima da laje.
            if (prumadas.Count == 0 || !Medida.Positivo(diametroExternoMm) || !Medida.Finito(descidaDaCurvaMm) || descidaDaCurvaMm < 0)
                throw new ArgumentException(
                    "A grade precisa de uma prumada, de um diâmetro positivo e de uma descida da curva que não seja negativa.");
            _pavimento = pavimento; _alturas = alturas; _descidaDaCurvaMm = descidaDaCurvaMm; RebaixoDoForroMm = rebaixoDoForroMm;
            _raioMm = diametroExternoMm / 2; _alcanceMm = _raioMm + FolgaDeObstaculoMm;
            _paredesLeves = pavimento.Da(CategoriaDoPrisma.ParedeLeve);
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
            _livre = new bool[_colunas * _linhas];
            _eixoMinimoMm = new double[_livre.Length]; _eixoMaximoMm = new double[_livre.Length];

            var semTubo = areasSemTubo.Concat(pavimento.Da(CategoriaDoPrisma.Escada).Select(e => e.Regiao)).ToList();
            var avaliada = new bool[_livre.Length];
            // Um elemento por vez, porque entre o prédio e o elemento perdido não há o que avaliar.
            foreach (Prisma elemento in cobertura)
                foreach (int celula in NaCaixa(elemento.Regiao.Contorno, PavimentoLido.ForroOuPisoProximoMm))
                {
                    if (!avaliada[celula]) Avaliar(celula, semTubo);
                    avaliada[celula] = true;
                }
        }

        internal int Celulas => _livre.Length;
        internal double RebaixoDoForroMm { get; }

        internal static int PassoCentesimos(int direcao) => direcao < DirecoesRetas ? PassoRetoCentesimos : PassoDiagonalCentesimos;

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

        /// <summary>A célula do ponto ou, se ela for bloqueada, a livre de centro mais próximo até o limite. Sem nenhuma,
        /// <see cref="Fora"/>.</summary>
        internal int LivreJuntoA(Ponto ponto, double limiteMm)
        {
            int maisProxima = Celula(ponto);
            if (maisProxima != Fora && _livre[maisProxima]) return maisProxima;
            maisProxima = Fora;
            double menorMm = limiteMm + Medida.Epsilon;
            foreach (int celula in NaCaixa(new[] { ponto }, limiteMm))
            {
                double distanciaMm = Medida.Horizontal(ponto, Centro(celula));
                if (!_livre[celula] || distanciaMm >= menorMm) continue;
                maisProxima = celula; menorMm = distanciaMm;
            }
            return maisProxima;
        }

        /// <summary>A célula livre ao lado, numa das oito direções, ou <see cref="Fora"/>. As quatro primeiras são as retas.</summary>
        internal int Vizinha(int celula, int direcao)
        {
            int naColuna = _passoNaColuna[direcao], naLinha = _passoNaLinha[direcao], vizinha = celula + naColuna + naLinha;
            // A diagonal não corta a quina de uma célula bloqueada.
            bool passa = _livre[vizinha] && (direcao < DirecoesRetas || (_livre[celula + naColuna] && _livre[celula + naLinha]));
            return passa ? vizinha : Fora;
        }

        /// <summary>Estrutura sob a qual o tubo passa na célula.</summary>
        internal IEnumerable<string> VigasDa(int celula) =>
            _vigas.TryGetValue(celula, out Prisma[] vigas) ? Referencias(vigas) : Enumerable.Empty<string>();

        /// <summary>Paredes leves cruzadas pelo passo que chega ao centro da célula.</summary>
        internal IEnumerable<string> ParedesCruzadas(Ponto de, int ate) =>
            _paredes.TryGetValue(ate, out Prisma[] paredes) ? Referencias(Cruzadas(paredes, de, ate)) : Enumerable.Empty<string>();

        /// <summary>O tubo sai da curva junto à laje, na origem, e segue até o centro da célula. A viga só rebaixa a saída, e só
        /// conta na rota, a menos de meio diâmetro da referência, porque ao lado dela a prumada já desce livre. A estrutura que não
        /// deixa altura sobre o forro fica de fora: a célula é livre, e o tubo sai ao lado dela.</summary>
        internal PartidaDoTubo PartidaEm(int celula, Ponto referencia, Ponto origem)
        {
            var vigas = VigasNaPartida(celula, referencia).Where(v => DeixaAltura(v, celula)).ToList();
            // Com a descida menor que a folga, vale a folga: a laje também é obstáculo.
            double sobLajeMm = FundoDaLajeMm(celula) - _raioMm - Math.Max(_descidaDaCurvaMm, FolgaDeObstaculoMm);
            double eixoMm = vigas.Select(v => v.FundoMm - _alcanceMm).Append(sobLajeMm).Min();
            var paredes = Cruzadas(_paredesLeves.Where(p => p.TopoMm > TopoDoForroMm(celula)), origem, celula);
            return new PartidaDoTubo(eixoMm, Referencias(vigas).ToList(), Referencias(paredes).ToList());
        }

        /// <summary>Eixo com que o tubo sai do shaft na busca contra o escoamento: a curva desce da laje, e a estrutura da célula
        /// limita como em qualquer outra.</summary>
        internal double SaidaNoShaftMm(int celula) =>
            Math.Min(FundoDaLajeMm(celula) - _raioMm - _descidaDaCurvaMm, _eixoMaximoMm[celula]);

        /// <summary>Falso quando a estrutura a menos de meio diâmetro do ponto não deixa altura sobre o forro da célula. No
        /// centro de uma célula livre, sempre cabe.</summary>
        internal bool PartidaCabeEm(int celula, Ponto ponto) =>
            VigasNaPartida(celula, ponto).All(v => DeixaAltura(v, celula));

        private List<int> LivresAte(RegiaoEmPlanta regiao, double distanciaMm) => NaCaixa(regiao.Contorno, distanciaMm)
            .Where(c => _livre[c] && regiao.DistanciaMm(Centro(c)) <= distanciaMm).ToList();

        private void Avaliar(int celula, IReadOnlyList<RegiaoEmPlanta> semTubo)
        {
            Ponto centro = Centro(celula);
            if (!_pavimento.SobOTeto(centro) || semTubo.Any(r => r.Cobre(centro, _alcanceMm))) return;
            MedidaDeAltura forro = _alturas.TopoDoForro(centro, _alcanceMm), laje = _alturas.FundoDaLaje(centro, _alcanceMm);
            if (forro.Origem == OrigemDaMedida.Ausente || laje.Origem == OrigemDaMedida.Ausente) return;
            double topoDoForroMm = forro.ValorMm - RebaixoDoForroMm;
            Prisma[] vigas = VigasSobre(centro, _alcanceMm, topoDoForroMm, laje.ValorMm).ToArray();
            double minimoMm = Medida.SemRuido(topoDoForroMm + _alcanceMm);
            double maximoMm = Medida.SemRuido(vigas.Select(v => v.FundoMm).Append(laje.ValorMm).Min() - _alcanceMm);
            if (maximoMm < minimoMm) return;
            _livre[celula] = true; _eixoMinimoMm[celula] = minimoMm; _eixoMaximoMm[celula] = maximoMm;
            if (vigas.Length > 0) _vigas[celula] = vigas;
            Prisma[] paredes = _paredesLeves.Where(p => p.TopoMm > topoDoForroMm && p.Regiao.Cobre(centro, ParedeNoPassoMm)).ToArray();
            if (paredes.Length > 0) _paredes[celula] = paredes;
        }

        // O que fica acima do forro e abaixo da laje. Pilar e parede estrutural que não descem até o forro entram como a viga.
        private IEnumerable<Prisma> VigasSobre(Ponto ponto, double alcanceMm, double topoDoForroMm, double fundoDaLajeMm) =>
            _pavimento.EstruturaNoTeto.Where(e => e.TopoMm > topoDoForroMm && e.FundoMm < fundoDaLajeMm && e.Regiao.Cobre(ponto, alcanceMm));

        private IEnumerable<Prisma> VigasNaPartida(int celula, Ponto ponto) =>
            VigasSobre(ponto, _raioMm, TopoDoForroMm(celula), FundoDaLajeMm(celula));

        private bool DeixaAltura(Prisma viga, int celula) => Medida.SemRuido(viga.FundoMm - _alcanceMm) >= _eixoMinimoMm[celula];

        private double FundoDaLajeMm(int celula) => _alturas.FundoDaLaje(Centro(celula)).ValorMm;
        private double TopoDoForroMm(int celula) => _eixoMinimoMm[celula] - _alcanceMm;

        private IEnumerable<Prisma> Cruzadas(IEnumerable<Prisma> paredes, Ponto de, int ate)
        {
            var passo = new[] { de, Centro(ate) };
            return paredes.Where(p => p.Regiao.Sobrepoe(passo));
        }

        private static IEnumerable<string> Referencias(IEnumerable<Prisma> elementos) => elementos.Select(e => e.Referencia);

        private static (Ponto Minimo, Ponto Maximo) Caixa(IReadOnlyList<Ponto> pontos, double margemMm) =>
            (new Ponto(pontos.Min(p => p.X) - margemMm, pontos.Min(p => p.Y) - margemMm, 0),
             new Ponto(pontos.Max(p => p.X) + margemMm, pontos.Max(p => p.Y) + margemMm, 0));

        // Limita antes de converter, para um ponto muito distante não estourar o inteiro.
        private static int Limitar(double valor, int minimo, int maximo) => (int)Math.Min(Math.Max(valor, minimo), maximo);
    }
}
