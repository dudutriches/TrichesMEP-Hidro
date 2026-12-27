using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que o tubo encontra no entreforro e entre que cotas o eixo guarda dele a folga: abaixo da estrutura e da laje,
    /// acima do forro, e em nenhuma junto da escada e da área sem tubo, que tomam a altura toda.</summary>
    internal sealed class Obstaculo
    {
        public Obstaculo(RegiaoEmPlanta regiao, double eixoMinimoMm, double eixoMaximoMm,
            double eixoPorCimaMm = double.PositiveInfinity, string estrutura = null)
        {
            Regiao = regiao; EixoMinimoMm = eixoMinimoMm; EixoMaximoMm = eixoMaximoMm; EixoPorCimaMm = eixoPorCimaMm;
            Estrutura = estrutura;
        }

        public RegiaoEmPlanta Regiao { get; }
        public double EixoMinimoMm { get; }
        public double EixoMaximoMm { get; }
        /// <summary>O eixo mais baixo do tubo que passa por cima dele com a folga.</summary>
        public double EixoPorCimaMm { get; }
        /// <summary>A referência da viga, do pilar ou da parede; nula nos outros.</summary>
        public string Estrutura { get; }
        /// <summary>A escada e a área sem tubo.</summary>
        public bool TomaAAlturaToda => double.IsNegativeInfinity(EixoMaximoMm);
        /// <summary>O forro.</summary>
        public bool SoPorBaixo => double.IsPositiveInfinity(EixoMaximoMm);
        /// <summary>Onde o eixo mínimo já é <see cref="EixoPorCimaMm"/> ou mais alto, o tubo passa por cima, e o obstáculo não
        /// conta.</summary>
        public bool PassaPorCima(double eixoMinimoMm) => EixoPorCimaMm <= eixoMinimoMm;
    }

    /// <summary>O entreforro de um pavimento para um diâmetro de tubo: os obstáculos e entre que cotas o eixo cabe em cada
    /// ponto.</summary>
    internal sealed class ObstaculosDoTubo
    {
        private const double SemMinimo = double.NegativeInfinity, SemMaximo = double.PositiveInfinity, SemAltura = double.NegativeInfinity;

        private readonly PavimentoLido _pavimento;
        private readonly AlturasDoPavimento _alturas;
        private readonly IndiceEmPlanta<Obstaculo> _semTubo, _estrutura;

        public ObstaculosDoTubo(PavimentoLido pavimento, AlturasDoPavimento alturas, IReadOnlyList<RegiaoEmPlanta> areasSemTubo,
            double diametroExternoMm, double descidaDaCurvaMm, double rebaixoDoForroMm)
        {
            _pavimento = pavimento; _alturas = alturas; RebaixoDoForroMm = rebaixoDoForroMm;
            RaioMm = diametroExternoMm / 2; AlcanceMm = RaioMm + GradeDeRotas.FolgaDeObstaculoMm;
            // Com a descida menor que a folga, vale a folga: a laje também é obstáculo.
            CurvaAlemDaFolgaMm = Math.Max(0, descidaDaCurvaMm - GradeDeRotas.FolgaDeObstaculoMm);
            ParedesComLimite = pavimento.Da(CategoriaDoPrisma.ParedeLeve)
                .Select(p => (p, EixoSobreMm(p.TopoMm))).ToList().AsReadOnly();
            var semTubo = areasSemTubo.Concat(pavimento.Da(CategoriaDoPrisma.Escada).Select(e => e.Regiao))
                .Select(r => new Obstaculo(r, SemMinimo, SemAltura)).ToList();
            var estrutura = pavimento.EstruturaNoTeto
                .Select(e => new Obstaculo(e.Regiao, SemMinimo, EixoSobMm(e.FundoMm), EixoSobreMm(e.TopoMm), e.Referencia)).ToList();
            _semTubo = new IndiceEmPlanta<Obstaculo>(semTubo, o => o.Regiao.Contorno, AlcanceMm);
            _estrutura = new IndiceEmPlanta<Obstaculo>(estrutura, o => o.Regiao.Contorno, AlcanceMm);
            Todos = semTubo.Concat(estrutura)
                .Concat(alturas.LajesQueValem.Select(l => new Obstaculo(l.Regiao, SemMinimo, EixoSobMm(l.FundoMm))))
                .Concat(alturas.ForrosQueValem.Select(f => new Obstaculo(f.Regiao, EixoSobreMm(f.TopoMm - rebaixoDoForroMm), SemMaximo)))
                .ToList();
        }

        public double RaioMm { get; }
        /// <summary>Do eixo do tubo à face do obstáculo: o raio e a folga.</summary>
        public double AlcanceMm { get; }
        /// <summary>Quanto a curva desce o tubo além da folga que ele já guarda da laje.</summary>
        public double CurvaAlemDaFolgaMm { get; }
        /// <summary>Quanto o forro fica abaixo do das alturas, no pavimento inteiro.</summary>
        public double RebaixoDoForroMm { get; }
        public IReadOnlyList<Obstaculo> Todos { get; }

        public bool SobOTeto(Ponto ponto) => _pavimento.SobOTeto(ponto);

        /// <summary>O trecho reto inteiro: entre duas pontas sob o teto cabe uma reentrância da fachada.</summary>
        public bool SobOTeto(Ponto de, Ponto ate) => _pavimento.SobOTeto(new[] { de, ate, ate, de });

        /// <summary>O eixo mais baixo que o forro deixa no ponto.</summary>
        public MedidaDeAltura EixoSobreOForro(Ponto ponto)
        {
            MedidaDeAltura forro = _alturas.TopoDoForro(ponto, AlcanceMm);
            return new MedidaDeAltura(EixoSobreMm(forro.ValorMm - RebaixoDoForroMm), forro.Origem);
        }

        /// <summary>O eixo mais alto que a laje deixa no ponto, com a laje sobre ele ou a menos de <paramref name="alcanceMm"/>.</summary>
        public MedidaDeAltura EixoSobALaje(Ponto ponto, double alcanceMm = 0)
        {
            MedidaDeAltura laje = _alturas.FundoDaLaje(ponto, alcanceMm);
            return new MedidaDeAltura(EixoSobMm(laje.ValorMm), laje.Origem);
        }

        /// <summary>De um ponto do edifício. Falso onde falta a laje ou o forro e onde o tubo não cabe. A estrutura é a que o
        /// rebaixa.</summary>
        public bool TentarEixo(Ponto ponto, out double minimoMm, out double maximoMm, out string[] estrutura)
        {
            minimoMm = 0; maximoMm = 0; estrutura = null;
            foreach (var o in _semTubo.PertoDe(ponto))
                if (o.Regiao.Cobre(ponto, AlcanceMm)) return false;
            MedidaDeAltura forro = EixoSobreOForro(ponto), laje = EixoSobALaje(ponto, AlcanceMm);
            if (forro.Origem == OrigemDaMedida.Ausente || laje.Origem == OrigemDaMedida.Ausente) return false;
            minimoMm = forro.ValorMm;
            maximoMm = laje.ValorMm;
            List<string> acima = null;
            foreach (var o in _estrutura.PertoDe(ponto))
            {
                if (o.PassaPorCima(minimoMm) || o.EixoMaximoMm >= laje.ValorMm || !o.Regiao.Cobre(ponto, AlcanceMm)) continue;
                maximoMm = Math.Min(maximoMm, o.EixoMaximoMm);
                (acima ??= new List<string>()).Add(o.Estrutura);
            }
            estrutura = acima?.ToArray() ?? Array.Empty<string>();
            return maximoMm >= minimoMm;
        }

        /// <summary>Do que limita o tubo num trecho, a estrutura que o rebaixa. A viga embutida na laje não conta.</summary>
        public static IReadOnlyList<string> QueRebaixam(IReadOnlyList<Obstaculo> limitam, double sobALajeMm)
        {
            double daLajeMm = limitam.Where(o => o.Estrutura == null).Select(o => o.EixoMaximoMm).Append(sobALajeMm).Min();
            return limitam.Where(o => o.Estrutura != null && o.EixoMaximoMm < daLajeMm).Select(o => o.Estrutura).ToList();
        }

        /// <summary>Altura mínima do eixo para passar por cima de cada parede leve, na ordem da leitura.</summary>
        internal IReadOnlyList<(Prisma Parede, double LimiteMm)> ParedesComLimite { get; }

        /// <summary>As paredes leves que passam do forro.</summary>
        public IEnumerable<Prisma> ParedesLeves(double eixoMinimoMm) =>
            ParedesComLimite.Where(p => p.LimiteMm > eixoMinimoMm).Select(p => p.Parede);

        /// <summary>As referências das paredes que o trecho reto cruza.</summary>
        public static IEnumerable<string> Cruzadas(IEnumerable<Prisma> paredes, Ponto de, Ponto ate)
        {
            var trecho = new[] { de, ate };
            return paredes.Where(p => p.Regiao.Sobrepoe(trecho)).Select(p => p.Referencia);
        }

        private double EixoSobMm(double fundoMm) => Medida.SemRuido(fundoMm - AlcanceMm);
        private double EixoSobreMm(double topoMm) => Medida.SemRuido(topoMm + AlcanceMm);
    }
}
