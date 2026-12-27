using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>A ponta da rota que a grade não vê: a reta entre o centro da célula e o lugar do tubo no shaft ou a borda do destino.
    /// Nela ele guarda a mesma folga do resto da rota.</summary>
    internal sealed class PontaDaRota
    {
        public PontaDaRota(double eixoMinimoMm, double eixoMaximoMm, IReadOnlyList<string> vigas)
        {
            EixoMinimoMm = eixoMinimoMm; EixoMaximoMm = eixoMaximoMm; Vigas = vigas;
        }

        /// <summary>Entre que cotas o eixo cabe no centro da célula para o tubo passar na reta toda.</summary>
        public double EixoMinimoMm { get; }
        public double EixoMaximoMm { get; }
        /// <summary>Negativa quando o tubo passa na reta, mas não com a queda dela.</summary>
        public double AlturaMm => EixoMaximoMm - EixoMinimoMm;
        /// <summary>Estrutura sob a qual ele passa na reta.</summary>
        public IReadOnlyList<string> Vigas { get; }

        /// <summary>Do centro da célula ao ponto mais próximo do destino. Nula quando o tubo não chega a ele.</summary>
        public static PontaDaRota NoDestino(GradeDeRotas grade, int celula, RegiaoEmPlanta destino, double declividadePercentual)
        {
            Ponto centro = grade.Centro(celula);
            if (destino.DistanciaMm(centro) <= Medida.Epsilon)
                return new PontaDaRota(grade.EixoMinimoMm(celula), grade.EixoMaximoMm(celula), Array.Empty<string>());
            Ponto naBorda = destino.MaisProximo(centro);
            double quedaMm = Medida.Horizontal(centro, naBorda) * declividadePercentual / 100;
            return Entre(grade, celula, grade.DoTubo.Todos.Where(o => o.Regiao.Cobre(centro, naBorda, grade.DoTubo.AlcanceMm)),
                quedaMm, quedaMm);
        }

        /// <summary>Nula quando algo na reta não deixa altura para o tubo.</summary>
        /// <param name="naReta">O que fica a menos da folga dele em algum ponto dela.</param>
        /// <param name="quedaMm">Do tubo, do centro ao fim da reta.</param>
        /// <param name="quedaSobreOForroMm">A dele até onde o forro acaba.</param>
        internal static PontaDaRota Entre(GradeDeRotas grade, int celula, IEnumerable<Obstaculo> naReta, double quedaMm,
            double quedaSobreOForroMm)
        {
            List<Obstaculo> todos = naReta.ToList();
            double doForroMm = todos.Select(o => o.EixoMinimoMm).Append(grade.EixoMinimoMm(celula)).Max();
            List<Obstaculo> limitam = todos.Where(o => !o.PassaPorCima(doForroMm)).ToList();
            double maximoMm = limitam.Select(o => o.EixoMaximoMm).Append(grade.EixoMaximoMm(celula)).Min();
            if (maximoMm < doForroMm) return null;
            // A estrutura de baixo do tubo pode estar no fim da reta.
            double minimoMm = todos.Where(o => o.PassaPorCima(doForroMm)).Select(o => o.EixoPorCimaMm + quedaMm)
                .Append(doForroMm + quedaSobreOForroMm).Max();
            return new PontaDaRota(minimoMm, maximoMm, limitam.All(o => o.Estrutura == null) ? Array.Empty<string>()
                : ObstaculosDoTubo.QueRebaixam(limitam, grade.DoTubo.EixoSobALaje(grade.Centro(celula)).ValorMm));
        }
    }

    /// <summary>Onde o tubo da rota pode descer no shaft. A ordem dos tubos na fila só se decide no lançamento: valem todos os lugares, do
    /// primeiro ao último.</summary>
    internal sealed class LugaresDoTubo
    {
        public LugaresDoTubo(Ponto primeiro, Ponto ultimo, double ateABordaMm)
        {
            Primeiro = primeiro; Ultimo = ultimo; AteABordaMm = ateABordaMm;
        }

        public Ponto Primeiro { get; }
        public Ponto Ultimo { get; }
        /// <summary>Do tubo à borda do shaft.</summary>
        public double AteABordaMm { get; }
    }

    /// <summary>As retas entre os lugares do tubo no shaft e as células dele. No shaft não há forro: ele vale até a borda, para a célula
    /// de fora.</summary>
    internal sealed class PontasNoShaft
    {
        private readonly GradeDeRotas _grade;
        private readonly RegiaoEmPlanta _shaft;
        private readonly LugaresDoTubo _lugares;
        private readonly double _declividadePercentual, _alcanceMm, _alcanceDaEscadaMm;
        private readonly List<Obstaculo> _porPerto;
        // Os que alcançam os lugares, como a laje sobre eles, valem para toda célula: o contorno deles é percorrido uma vez só.
        private readonly HashSet<Obstaculo> _nosLugares;
        private readonly Dictionary<int, PontaDaRota> _chegadas;

        public PontasNoShaft(GradeDeRotas grade, RegiaoEmPlanta shaft, Ponto centroDoShaft, LugaresDoTubo lugares,
            double declividadePercentual, bool guardar = false)
        {
            if (guardar) _chegadas = new Dictionary<int, PontaDaRota>();
            _grade = grade; _shaft = shaft; _lugares = lugares; _declividadePercentual = declividadePercentual;
            double ateACelulaMm = Medida.Horizontal(centroDoShaft, shaft.Contorno[0]) + AlturasDoPavimento.CelulaDaGradeMm;
            _porPerto = grade.DoTubo.Todos.Where(o => o.Regiao.Cobre(centroDoShaft, ateACelulaMm + grade.DoTubo.AlcanceMm)).ToList();
            // O gerador aceita a estrutura até o recuo de contato. A escada e a área sem tubo, ele só não deixa entrar no shaft: no
            // mais justo, o tubo fica delas à distância da borda.
            _alcanceMm = grade.DoTubo.AlcanceMm - GeradorDeCandidatos.RecuoDeContatoMm;
            _alcanceDaEscadaMm = _alcanceMm - Math.Max(0, GradeDeRotas.FolgaDeObstaculoMm - lugares.AteABordaMm);
            _nosLugares = new HashSet<Obstaculo>(_porPerto.Where(o =>
                !o.SoPorBaixo && o.Regiao.Cobre(lugares.Primeiro, lugares.Ultimo, AlcanceMm(o))));
        }

        /// <summary>Do centro da célula a qualquer um dos lugares. Nula quando o tubo não chega a algum deles.</summary>
        public PontaDaRota Chegada(int celula)
        {
            if (_chegadas == null) return Ponta(celula, _declividadePercentual);
            lock (_chegadas)
            {
                if (!_chegadas.TryGetValue(celula, out var ponta))
                    _chegadas[celula] = ponta = Ponta(celula, _declividadePercentual);
                return ponta;
            }
        }

        /// <summary>A mesma, para o tubo que sai do shaft: a curva desce da laje sobre ele, e até o centro da célula o tubo já caiu com a
        /// declividade. Vale o lugar mais distante dela. O que limita por baixo pede mais no centro, onde ele passa mais baixo.</summary>
        public PontaDaRota Saida(int celula)
        {
            PontaDaRota ponta = Ponta(celula, declividadePercentual: 0);
            if (ponta == null) return null;
            Ponto centro = _grade.Centro(celula);
            double noLugarMm = Math.Min(ponta.EixoMaximoMm, SobALajeMm(centro) - _grade.DoTubo.CurvaAlemDaFolgaMm);
            return new PontaDaRota(ponta.EixoMinimoMm, PerfilDaRota.Avancar(noLugarMm,
                MaisLongaMm(new[] { centro, _lugares.Primeiro, _lugares.Ultimo }), _declividadePercentual, noLugarMm), ponta.Vigas);
        }

        private PontaDaRota Ponta(int celula, double declividadePercentual)
        {
            Ponto centro = _grade.Centro(celula);
            bool deFora = !_shaft.Contem(centro);
            Ponto[] ateOTubo = { centro, _lugares.Primeiro, _lugares.Ultimo };
            Ponto[] ateABorda = deFora ? new[] { centro, NaBorda(centro, _lugares.Primeiro), NaBorda(centro, _lugares.Ultimo) }
                : new[] { centro, centro, centro };
            bool Limita(Obstaculo o) => o.SoPorBaixo ? deFora && NoLeque(o.Regiao, ateABorda, _grade.DoTubo.AlcanceMm)
                : _nosLugares.Contains(o) || NoLeque(o.Regiao, ateOTubo, AlcanceMm(o));
            return PontaDaRota.Entre(_grade, celula, _porPerto.Where(Limita), MaisLongaMm(ateOTubo) * declividadePercentual / 100,
                MaisLongaMm(ateABorda) * declividadePercentual / 100);
        }

        private double AlcanceMm(Obstaculo obstaculo) => obstaculo.TomaAAlturaToda ? _alcanceDaEscadaMm : _alcanceMm;

        private Ponto NaBorda(Ponto centro, Ponto lugar) => ContornoImplantacao.Somar(centro, ContornoImplantacao.Vetor(centro, lugar),
            _shaft.Cruzamentos(centro, lugar).DefaultIfEmpty(0).Min());

        // Entre as duas retas que saem do primeiro ponto, com elas.
        private static bool NoLeque(RegiaoEmPlanta regiao, Ponto[] leque, double alcanceMm) =>
            regiao.Cobre(leque[0], leque[1], alcanceMm) || regiao.Cobre(leque[0], leque[2], alcanceMm) ||
            regiao.Cobre(leque[1], leque[2], alcanceMm) || regiao.Sobrepoe(leque);

        private static double MaisLongaMm(Ponto[] leque) =>
            Math.Max(Medida.Horizontal(leque[0], leque[1]), Medida.Horizontal(leque[0], leque[2]));

        // Sob a laje mais baixa entre os lugares. Sem nenhuma por perto, vale a da célula.
        private double SobALajeMm(Ponto centroDaCelula) => new[] { _lugares.Primeiro, _lugares.Ultimo }
            .Select(lugar => _grade.DoTubo.EixoSobALaje(lugar)).Where(laje => laje.Origem != OrigemDaMedida.Ausente)
            .Select(laje => laje.ValorMm)
            .Concat(_porPerto.Where(o => o.Estrutura == null && !o.SoPorBaixo &&
                o.Regiao.Cobre(_lugares.Primeiro, _lugares.Ultimo, ContornoImplantacao.Tolerancia)).Select(o => o.EixoMaximoMm))
            .DefaultIfEmpty(_grade.DoTubo.EixoSobALaje(centroDaCelula).ValorMm).Min();
    }
}
