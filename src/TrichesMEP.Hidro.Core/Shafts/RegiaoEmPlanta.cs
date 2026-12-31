using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Contorno externo com furos, em planta.</summary>
    public sealed class RegiaoEmPlanta
    {
        private readonly Ponto _minimo, _maximo;
        private readonly IndiceEmPlanta<IReadOnlyList<Ponto>> _furos;

        public RegiaoEmPlanta(IReadOnlyList<Ponto> contorno, IReadOnlyList<IReadOnlyList<Ponto>> furos = null)
        {
            Contorno = Copiar(contorno, nameof(contorno));
            Furos = (furos ?? Array.Empty<IReadOnlyList<Ponto>>()).Select(f => Copiar(f, nameof(furos))).ToList().AsReadOnly();
            if (Furos.Count > 0) _furos = new IndiceEmPlanta<IReadOnlyList<Ponto>>(Furos, f => f, PavimentoLido.ForroOuPisoProximoMm);
            Quinas = Furos.Append(Contorno).SelectMany(borda => borda).ToArray();
            _minimo = new Ponto(Contorno.Min(p => p.X), Contorno.Min(p => p.Y), 0);
            _maximo = new Ponto(Contorno.Max(p => p.X), Contorno.Max(p => p.Y), 0);
        }

        public IReadOnlyList<Ponto> Contorno { get; }
        public IReadOnlyList<IReadOnlyList<Ponto>> Furos { get; }
        internal IEnumerable<RegiaoEmPlanta> VaziosProximos(Ponto centro, double alcanceMm) =>
            FurosPertoDe(centro, alcanceMm)
                .Where(f => AteABordaMm(centro, f) <= alcanceMm || ContornoImplantacao.Interior(centro, f))
                .Select(f => new RegiaoEmPlanta(f));
        /// <summary>Os vértices do contorno e dos furos.</summary>
        internal Ponto[] Quinas { get; }
        internal IEnumerable<(Ponto De, Ponto Ate)> Lados =>
            Furos.Append(Contorno).SelectMany(borda => borda.Select((quina, i) => (quina, borda[(i + 1) % borda.Count])));

        /// <summary>Dentro do contorno e fora dos furos.</summary>
        public bool Contem(Ponto ponto)
        {
            if (!ContemNoContorno(ponto)) return false;
            if (_furos != null)
                foreach (var furo in _furos.PertoDe(ponto))
                    if (ContornoImplantacao.Interior(ponto, furo)) return false;
            return true;
        }

        /// <summary>Dentro do contorno, mesmo num furo.</summary>
        public bool ContemNoContorno(Ponto ponto) => ContornoImplantacao.Interior(ponto, Contorno);

        /// <summary>Zero dentro da região; fora dela ou num furo, até a borda mais próxima.</summary>
        public double DistanciaMm(Ponto ponto) => Contem(ponto) ? 0 : AteABordaMm(ponto, comFuros: true);

        /// <summary>Até a borda mais próxima, do contorno ou de um furo. Negativa dentro da região.</summary>
        internal double DistanciaComSinalMm(Ponto ponto)
        {
            double ateABordaMm = AteABordaMm(ponto, comFuros: true);
            return Contem(ponto) ? -ateABordaMm : ateABordaMm;
        }

        /// <summary>Do segmento à região: zero quando ele encosta nela, a atravessa ou fica dentro.</summary>
        public double DistanciaMm(Ponto de, Ponto ate)
        {
            double menorMm = Math.Min(DistanciaMm(de), DistanciaMm(ate));
            if (menorMm == 0 || Sobrepoe(new[] { de, ate })) return 0;
            // Sem se tocarem, o mais perto do meio do segmento é uma quina da região.
            foreach (Ponto quina in Quinas)
                menorMm = Math.Min(menorMm, Medida.Horizontal(quina, ContornoImplantacao.Projetar(quina, de, ate)));
            return menorMm;
        }

        /// <summary>O ponto da borda, do contorno ou de um furo, mais próximo.</summary>
        internal Ponto MaisProximo(Ponto ponto) => Lados.Select(l => ContornoImplantacao.Projetar(ponto, l.De, l.Ate))
            .OrderBy(naBorda => Medida.Horizontal(ponto, naBorda)).First();

        /// <summary>Em que frações do segmento ele cruza a borda, sem contar a de onde parte: uma só, para quem sai de dentro e não
        /// volta a entrar. Fora de ordem.</summary>
        internal IEnumerable<double> Cruzamentos(Ponto de, Ponto ate)
        {
            Ponto aoLongo = ContornoImplantacao.Vetor(de, ate);
            double naPartida = ContornoImplantacao.Tolerancia / Medida.Horizontal(de, ate);
            foreach (var (a, b) in Lados)
            {
                Ponto ateA = ContornoImplantacao.Vetor(de, a), ateB = ContornoImplantacao.Vetor(de, b);
                // Quem passa por uma quina cruza um dos dois lados dela, e não os dois.
                if (ContornoImplantacao.Cross(aoLongo, ateA) > 0 == ContornoImplantacao.Cross(aoLongo, ateB) > 0) continue;
                Ponto lado = ContornoImplantacao.Vetor(a, b);
                double fracao = ContornoImplantacao.Cross(ateA, lado) / ContornoImplantacao.Cross(aoLongo, lado);
                if (fracao > naPartida && fracao <= 1) yield return fracao;
            }
        }

        /// <summary>A região contém o ponto ou fica a menos de <paramref name="alcanceMm"/> dele. A caixa envolvente recusa
        /// antes porque a grade de rotas faz esta pergunta para cada elemento em dezenas de milhares de células.</summary>
        public bool Cobre(Ponto ponto, double alcanceMm)
        {
            if (!NaCaixa(ponto, alcanceMm)) return false;
            if (Contem(ponto)) return true;
            if (alcanceMm <= 0) return false;
            if (AteABordaMm(ponto, Contorno) < alcanceMm) return true;
            if (_furos != null)
                foreach (var furo in _furos.PertoDe(ponto, alcanceMm))
                    if (AteABordaMm(ponto, furo) < alcanceMm) return true;
            return false;
        }

        /// <summary>Algum ponto do segmento fica a menos de <paramref name="alcanceMm"/> da região.</summary>
        public bool Cobre(Ponto de, Ponto ate, double alcanceMm) =>
            Math.Max(de.X, ate.X) >= _minimo.X - alcanceMm && Math.Min(de.X, ate.X) <= _maximo.X + alcanceMm &&
            Math.Max(de.Y, ate.Y) >= _minimo.Y - alcanceMm && Math.Min(de.Y, ate.Y) <= _maximo.Y + alcanceMm &&
            alcanceMm > 0 && (Cobre(de, alcanceMm) || Cobre(ate, alcanceMm) || Sobrepoe(new[] { de, ate }) ||
                QuinaPertoDe(de, ate, alcanceMm));

        // Sem se tocarem, o mais perto do meio do segmento é uma quina da região. A caixa dele recusa quase todas antes da projeção.
        private bool QuinaPertoDe(Ponto de, Ponto ate, double alcanceMm)
        {
            double x0 = Math.Min(de.X, ate.X) - alcanceMm, x1 = Math.Max(de.X, ate.X) + alcanceMm;
            double y0 = Math.Min(de.Y, ate.Y) - alcanceMm, y1 = Math.Max(de.Y, ate.Y) + alcanceMm;
            foreach (Ponto quina in Quinas)
                if (quina.X >= x0 && quina.X <= x1 && quina.Y >= y0 && quina.Y <= y1 &&
                    Medida.Horizontal(quina, ContornoImplantacao.Projetar(quina, de, ate)) < alcanceMm) return true;
            return false;
        }

        /// <summary>As caixas envolventes das duas ficam a até <paramref name="alcanceMm"/> uma da outra. É a conta barata que vem
        /// antes da cara.</summary>
        internal bool CaixaPertoDe(RegiaoEmPlanta outra, double alcanceMm) =>
            _minimo.X <= outra._maximo.X + alcanceMm && outra._minimo.X <= _maximo.X + alcanceMm &&
            _minimo.Y <= outra._maximo.Y + alcanceMm && outra._minimo.Y <= _maximo.Y + alcanceMm;

        /// <summary>O círculo inteiro fica na região ou a menos de <paramref name="alcanceMm"/> dela. Nunca aceita um círculo que
        /// passa do alcance, mas pode negar um que não passa, como o que cabe entre os dois lados de um recorte: quem pergunta
        /// divide e pergunta de novo.</summary>
        /// <param name="furoConta">O furo conta como parte da região.</param>
        internal bool CobreCirculo(Ponto centro, double raioMm, double alcanceMm, bool furoConta)
        {
            if (!NaCaixa(centro, alcanceMm - raioMm)) return false;
            bool dentro = furoConta ? ContemNoContorno(centro) : Contem(centro);
            // Quase sempre o centro já responde: dentro, com o raio menor que o alcance, ou fora, com o raio maior.
            if (dentro == (raioMm < alcanceMm)) return dentro;
            double ateABordaMm = AteABordaMm(centro, comFuros: !furoConta);
            return Medida.SemRuido(raioMm + (dentro ? -ateABordaMm : ateABordaMm)) < alcanceMm;
        }

        /// <summary>Algum furo entra no círculo.</summary>
        internal bool FuroNoCirculo(Ponto centro, double raioMm) =>
            FurosPertoDe(centro, raioMm).Any(f => ContornoImplantacao.Interior(centro, f) || AteABordaMm(centro, f) < raioMm);

        /// <summary>Centros, dentro da região, das células de uma malha com origem múltipla do passo.</summary>
        internal IEnumerable<Ponto> CentrosDaMalha(double passoMm)
        {
            for (double x = (Math.Floor(_minimo.X / passoMm) + 0.5) * passoMm; x < _maximo.X; x += passoMm)
                for (double y = (Math.Floor(_minimo.Y / passoMm) + 0.5) * passoMm; y < _maximo.Y; y += passoMm)
                {
                    var centro = new Ponto(x, y, 0);
                    if (Contem(centro)) yield return centro;
                }
        }

        /// <summary>Encostar conta; um polígono inteiro dentro de um furo, não. Aceita também um segmento, com dois pontos.
        /// A caixa envolvente recusa antes porque cada local de shaft faz esta pergunta a todos os impedimentos.</summary>
        public bool Sobrepoe(IReadOnlyList<Ponto> poligono) =>
            ChegaACaixa(poligono) && ContornoImplantacao.Sobrepoe(Contorno, poligono) &&
            !FurosPertoDe(poligono[0], 0).Any(f =>
                ContornoImplantacao.Interior(poligono[0], f) && !ContornoImplantacao.BordasSeTocam(poligono, f));

        /// <summary>As mesmas regiões, na mesma ordem: a janela lê as marcas de novo a cada análise e entrega outros objetos.</summary>
        internal static bool Iguais(IReadOnlyList<RegiaoEmPlanta> umas, IReadOnlyList<RegiaoEmPlanta> outras) =>
            umas.Count == outras.Count && umas.Zip(outras, (a, b) => a == b || a.Contorno.SequenceEqual(b.Contorno) &&
                a.Furos.Count == b.Furos.Count && a.Furos.Zip(b.Furos, (f, g) => f.SequenceEqual(g)).All(igual => igual)).All(igual => igual);

        private IReadOnlyList<IReadOnlyList<Ponto>> FurosPertoDe(Ponto ponto, double alcanceMm) =>
            _furos?.PertoDe(ponto, alcanceMm) ?? Furos;

        private bool NaCaixa(Ponto ponto, double margemMm) =>
            ponto.X >= _minimo.X - margemMm && ponto.X <= _maximo.X + margemMm &&
            ponto.Y >= _minimo.Y - margemMm && ponto.Y <= _maximo.Y + margemMm;

        // Fica fora quando todos os pontos estão do mesmo lado da caixa, além da tolerância em que duas bordas se tocam.
        private bool ChegaACaixa(IReadOnlyList<Ponto> poligono)
        {
            const double alcanceMm = ContornoImplantacao.Tolerancia;
            bool aOeste = true, aLeste = true, aoSul = true, aoNorte = true;
            for (int i = 0; i < poligono.Count; i++)
            {
                Ponto p = poligono[i];
                aOeste &= p.X < _minimo.X - alcanceMm; aLeste &= p.X > _maximo.X + alcanceMm;
                aoSul &= p.Y < _minimo.Y - alcanceMm; aoNorte &= p.Y > _maximo.Y + alcanceMm;
            }
            return !(aOeste || aLeste || aoSul || aoNorte);
        }

        private double AteABordaMm(Ponto ponto, bool comFuros)
        {
            double menorMm = AteABordaMm(ponto, Contorno);
            if (comFuros && _furos != null)
            {
                var perto = _furos.PertoDe(ponto);
                foreach (var furo in perto) menorMm = Math.Min(menorMm, AteABordaMm(ponto, furo));
                // Só dá para descartar os demais se a distância já couber na margem indexada.
                if (menorMm > PavimentoLido.ForroOuPisoProximoMm && perto.Count < Furos.Count)
                    foreach (var furo in Furos) menorMm = Math.Min(menorMm, AteABordaMm(ponto, furo));
            }
            return menorMm;
        }

        private static double AteABordaMm(Ponto ponto, IReadOnlyList<Ponto> borda)
        {
            double menorMm = double.PositiveInfinity;
            for (int i = 0; i < borda.Count; i++)
                menorMm = Math.Min(menorMm,
                    Medida.Horizontal(ponto, ContornoImplantacao.Projetar(ponto, borda[i], borda[(i + 1) % borda.Count])));
            return menorMm;
        }

        private static IReadOnlyList<Ponto> Copiar(IReadOnlyList<Ponto> contorno, string parametro)
        {
            if (!ContornoImplantacao.Valido(contorno))
                throw new ArgumentException("O contorno precisa de três ou mais pontos finitos e de uma área.", parametro);
            return contorno.ToList().AsReadOnly();
        }
    }
}
