using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O começo de uma rota: a célula de onde ela segue e como o tubo chega ao centro dela.</summary>
    internal sealed class PartidaDoTubo
    {
        public PartidaDoTubo(int celula, Ponto? virada, double distanciaMm, double eixoMm, double eixoMinimoMm,
            IReadOnlyList<string> vigas, IReadOnlyList<string> paredes)
        {
            Celula = celula; Virada = virada; DistanciaMm = distanciaMm; EixoMm = eixoMm; EixoMinimoMm = eixoMinimoMm;
            Vigas = vigas; Paredes = paredes;
        }

        public int Celula { get; }
        /// <summary>Onde o tubo vira antes do centro da célula; nula quando ele vai reto.</summary>
        public Ponto? Virada { get; }
        /// <summary>Pelo caminho, até o centro da célula.</summary>
        public double DistanciaMm { get; }
        /// <summary>Na saída da curva. Já é o eixo que passa sob tudo até o centro da célula.</summary>
        public double EixoMm { get; }
        /// <summary>O que o forro pede em todo o trecho.</summary>
        public double EixoMinimoMm { get; }
        public IReadOnlyList<string> Vigas { get; }
        public IReadOnlyList<string> Paredes { get; }

        /// <summary>No centro da célula, depois da queda.</summary>
        public double EixoNaCelulaMm(double declividadePercentual) =>
            PerfilDaRota.Avancar(EixoMm, Chegada.Mm(Chegada.Centesimos(DistanciaMm)), declividadePercentual, EixoMm);
    }

    /// <summary>Por onde o tubo sai da prumada até a grade. O trecho inteiro guarda a folga de cada obstáculo ou, do que já está
    /// mais perto da prumada, a distância que ela tem: o tubo segue ao lado ou se afasta. O que já entra no tubo da prumada e deixa
    /// altura o rebaixa; do que não deixa, ele sai uma vez só.</summary>
    internal sealed class SaidasDaPrumada
    {
        private const double LimiteMm = 500; // pelo caminho, da prumada ao centro da célula
        private const double PassoDaViradaMm = 50;
        private const double LadoMm = AlturasDoPavimento.CelulaDaGradeMm;

        private readonly GradeDeRotas _grade;
        private readonly Ponto _prumada;
        private readonly double _raioMm, _alcanceMm;
        private readonly MedidaDeAltura _sobreOForro, _sobALaje;
        private readonly List<Obstaculo> _porPerto;

        public SaidasDaPrumada(GradeDeRotas grade, Ponto prumada)
        {
            _grade = grade; _prumada = prumada; _raioMm = grade.DoTubo.RaioMm; _alcanceMm = grade.DoTubo.AlcanceMm;
            _sobreOForro = grade.DoTubo.EixoSobreOForro(prumada); _sobALaje = grade.DoTubo.EixoSobALaje(prumada);
            _porPerto = grade.DoTubo.Todos.Where(o => o.Regiao.Cobre(prumada, LimiteMm + _alcanceMm)).ToList();
            Todas = Achar();
        }

        /// <summary>Uma por célula, da mais próxima à mais distante.</summary>
        public IReadOnlyList<PartidaDoTubo> Todas { get; }

        /// <summary>Onde a prumada está, o tubo guarda a folga de tudo o que não deixa altura sobre o forro.</summary>
        public bool TemFolga
        {
            get
            {
                double minimoMm = NaPrumadaMm(Todas.Count > 0 ? Todas[0].EixoMinimoMm : double.NegativeInfinity);
                return !_porPerto.Any(o => o.EixoMaximoMm < minimoMm && o.EixoPorCimaMm > minimoMm && o.Regiao.Cobre(_prumada, _alcanceMm));
            }
        }

        /// <summary>De cada lado por onde o tubo sai, a célula mais próxima, mesmo sem queda. Outra do mesmo lado só entra quando
        /// ele chega a ela com queda e mais alto ou com mais sobra, como a que se afasta de uma viga.</summary>
        public IReadOnlyList<PartidaDoTubo> Escolher(double declividadePercentual)
        {
            const double ganhoMm = BuscaDeRotas.GanhoMinimoMm + Medida.Epsilon;
            var escolhidas = new List<PartidaDoTubo>();
            foreach (List<PartidaDoTubo> lado in PorLado())
            {
                double maiorEixoMm = double.NegativeInfinity, maiorSobraMm = double.NegativeInfinity;
                foreach (PartidaDoTubo partida in lado)
                {
                    double eixoMm = partida.EixoNaCelulaMm(declividadePercentual), sobraMm = eixoMm - partida.EixoMinimoMm;
                    bool ganha = sobraMm >= 0 && (eixoMm > maiorEixoMm + ganhoMm || sobraMm > maiorSobraMm + ganhoMm);
                    if (ganha || partida == lado[0]) escolhidas.Add(partida);
                    if (!ganha) continue;
                    maiorEixoMm = Math.Max(maiorEixoMm, eixoMm); maiorSobraMm = Math.Max(maiorSobraMm, sobraMm);
                }
            }
            return escolhidas;
        }

        // São do mesmo lado as células ligadas umas às outras. Os dois lados de uma parede podem se ligar só bem longe dali.
        private IEnumerable<List<PartidaDoTubo>> PorLado()
        {
            var restantes = new HashSet<int>(Todas.Select(p => p.Celula));
            foreach (PartidaDoTubo primeira in Todas)
            {
                if (!restantes.Remove(primeira.Celula)) continue;
                var lado = new List<int> { primeira.Celula };
                for (int i = 0; i < lado.Count; i++)
                    for (int direcao = 0; direcao < GradeDeRotas.Direcoes; direcao++)
                    {
                        int vizinha = _grade.Vizinha(lado[i], direcao);
                        if (restantes.Remove(vizinha)) lado.Add(vizinha);
                    }
                yield return Todas.Where(p => lado.Contains(p.Celula)).ToList();
            }
        }

        private IReadOnlyList<PartidaDoTubo> Achar()
        {
            int daPrumada = _grade.Celula(_prumada);
            List<PartidaDoTubo> retas = _grade.NaCaixa(new[] { _prumada }, LimiteMm).Select(c => Ate(c, null)).Where(p => p != null).ToList();
            var emLinhaReta = new HashSet<int>(retas.Select(p => p.Celula));
            IEnumerable<PartidaDoTubo> comVirada = Viradas().SelectMany(v => _grade.NaCaixa(new[] { v }, LadoMm)
                .Where(c => !emLinhaReta.Contains(c)).Select(c => Ate(c, v))).Where(p => p != null);
            // A distância inteira faz o empate exato: a prumada no canto de quatro células fica com a dela.
            return retas.Concat(comVirada).OrderBy(p => Chegada.Centesimos(p.DistanciaMm))
                .ThenBy(p => p.Celula != daPrumada).ThenBy(p => p.Celula)
                .GroupBy(p => p.Celula).Select(g => g.First()).ToList();
        }

        /// <summary>Entre duas faces próximas, a reta até qualquer centro chegaria mais perto de uma delas. Antes de virar, o tubo
        /// segue ao longo de uma face ou direto para longe dela.</summary>
        private IEnumerable<Ponto> Viradas()
        {
            // Com as faces mais longe que isto, a célula da prumada já guarda a folga delas em qualquer giro da malha.
            double pertoMm = _alcanceMm + LadoMm * Math.Sqrt(0.5);
            IEnumerable<Ponto> rumos = _porPerto.Where(o => o.Regiao.Cobre(_prumada, pertoMm)).SelectMany(o => o.Regiao.Lados)
                .Where(l => Medida.Horizontal(_prumada, Projetar(_prumada, l.De, l.Ate)) < pertoMm)
                .Select(l => Unitario(Vetor(l.De, l.Ate))).Where(u => u.HasValue)
                .SelectMany(u => new[] { u.Value, new Ponto(-u.Value.Y, u.Value.X, 0) })
                .SelectMany(u => new[] { u, new Ponto(-u.X, -u.Y, 0) });
            foreach (Ponto rumo in rumos.ToList())
                for (double mm = PassoDaViradaMm; mm < LimiteMm; mm += PassoDaViradaMm)
                {
                    Ponto virada = Somar(_prumada, rumo, mm);
                    if (_grade.DoTubo.SobOTeto(virada)) yield return virada;
                }
        }

        /// <summary>Nula quando a célula é bloqueada, fica além do limite ou só tem passagem através de um obstáculo.</summary>
        private PartidaDoTubo Ate(int celula, Ponto? virada)
        {
            if (!_grade.Livre(celula)) return null;
            Ponto centro = _grade.Centro(celula), fimDaReta = virada ?? centro;
            double distanciaMm = Medida.Horizontal(_prumada, fimDaReta) + Medida.Horizontal(fimDaReta, centro);
            if (distanciaMm > LimiteMm + Medida.Epsilon) return null;

            List<Obstaculo> naReta = NoTrecho(_prumada, fimDaReta),
                depois = virada.HasValue ? NoTrecho(fimDaReta, centro) : new List<Obstaculo>();
            double minimoMm = naReta.Concat(depois).Select(o => o.EixoMinimoMm).Append(_grade.EixoMinimoMm(celula)).Max();
            // O forro lido já está entre os obstáculos. O que não está sobre a prumada não a limita, mesmo sendo o mais próximo dela.
            if (_sobreOForro.Origem == OrigemDaMedida.Informada) minimoMm = Math.Max(minimoMm, _sobreOForro.ValorMm);
            double naPrumadaMm = NaPrumadaMm(minimoMm);
            List<Obstaculo> limitam = naReta.Where(o => !FicaAoLado(o, fimDaReta, naPrumadaMm)).Concat(depois)
                .Where(o => o.EixoPorCimaMm > minimoMm).ToList();
            double maximoMm = limitam.Select(o => o.EixoMaximoMm).Append(_grade.EixoMaximoMm(celula)).Min();
            if (maximoMm < minimoMm) return null;

            double sobALajeDaPrumadaMm = _sobALaje.Origem == OrigemDaMedida.Ausente
                ? _grade.DoTubo.EixoSobALaje(centro).ValorMm : _sobALaje.ValorMm;
            // A viga embutida na laje não rebaixa o tubo.
            double sobALajeMm = limitam.Where(o => o.Estrutura == null).Select(o => o.EixoMaximoMm).Append(sobALajeDaPrumadaMm).Min();
            List<Prisma> paredes = _grade.DoTubo.ParedesLeves(minimoMm).ToList();
            return new PartidaDoTubo(celula, virada, distanciaMm,
                Math.Min(maximoMm, sobALajeDaPrumadaMm - _grade.DoTubo.CurvaAlemDaFolgaMm), minimoMm,
                limitam.Where(o => o.Estrutura != null && o.EixoMaximoMm < sobALajeMm).Select(o => o.Estrutura).ToList(),
                ObstaculosDoTubo.Cruzadas(paredes, _prumada, fimDaReta)
                    .Concat(ObstaculosDoTubo.Cruzadas(paredes, fimDaReta, centro)).ToList());
        }

        private List<Obstaculo> NoTrecho(Ponto de, Ponto ate) => _porPerto.Where(o => o.Regiao.Cobre(de, ate, _alcanceMm)).ToList();

        // O que encosta na prumada deixa altura ou não pelo forro dali, e não pelo que o tubo encontra adiante.
        private double NaPrumadaMm(double semForroMm) => _sobreOForro.Origem == OrigemDaMedida.Ausente ? semForroMm : _sobreOForro.ValorMm;

        /// <summary>O que já está mais perto da prumada que a folga e de que o tubo se afasta sem antes chegar mais perto. De dentro
        /// dele, o tubo sai uma vez só; com o eixo na face, não entra.</summary>
        private bool FicaAoLado(Obstaculo obstaculo, Ponto ate, double minimoNaPrumadaMm)
        {
            RegiaoEmPlanta regiao = obstaculo.Regiao;
            bool jaPassaPorBaixo = obstaculo.EixoMaximoMm >= minimoNaPrumadaMm && regiao.Cobre(_prumada, _raioMm);
            if (jaPassaPorBaixo || regiao.Cobre(ate, _alcanceMm)) return false;
            Ponto naFace = regiao.MaisProximo(_prumada);
            double daFaceMm = Medida.Horizontal(_prumada, naFace);
            if (daFaceMm <= Tolerancia) return regiao.Cruzamentos(naFace, ate) == 0;
            if (regiao.Contem(_prumada)) return regiao.Cruzamentos(_prumada, ate) == 1;
            return regiao.DistanciaMm(_prumada, ate) >= daFaceMm - Tolerancia;
        }
    }
}
