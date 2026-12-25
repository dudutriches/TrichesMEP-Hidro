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
        /// <summary>Estrutura sob a qual ele passa na reta.</summary>
        public IReadOnlyList<string> Vigas { get; }

        /// <summary>Do centro da célula ao ponto mais próximo do destino. Nula quando o tubo não chega a ele.</summary>
        public static PontaDaRota NoDestino(GradeDeRotas grade, int celula, RegiaoEmPlanta destino)
        {
            Ponto centro = grade.Centro(celula);
            if (destino.DistanciaMm(centro) <= Medida.Epsilon)
                return new PontaDaRota(grade.EixoMinimoMm(celula), grade.EixoMaximoMm(celula), Array.Empty<string>());
            Ponto naBorda = destino.MaisProximo(centro);
            return Entre(grade, celula, grade.DoTubo.Todos.Where(o => o.Regiao.Cobre(centro, naBorda, grade.DoTubo.AlcanceMm)));
        }

        /// <summary>Nula quando algo na reta não deixa altura para o tubo.</summary>
        /// <param name="naReta">O que fica a menos da folga dele em algum ponto dela.</param>
        internal static PontaDaRota Entre(GradeDeRotas grade, int celula, IEnumerable<Obstaculo> naReta)
        {
            List<Obstaculo> todos = naReta.ToList();
            double minimoMm = todos.Select(o => o.EixoMinimoMm).Append(grade.EixoMinimoMm(celula)).Max();
            List<Obstaculo> limitam = todos.Where(o => o.EixoPorCimaMm > minimoMm).ToList();
            double maximoMm = limitam.Select(o => o.EixoMaximoMm).Append(grade.EixoMaximoMm(celula)).Min();
            return maximoMm < minimoMm ? null : new PontaDaRota(minimoMm, maximoMm,
                ObstaculosDoTubo.QueRebaixam(limitam, grade.DoTubo.EixoSobALaje(grade.Centro(celula)).ValorMm));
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

    /// <summary>As retas entre os lugares do tubo no shaft e as células dele. No shaft não há forro.</summary>
    internal sealed class PontasNoShaft
    {
        private readonly GradeDeRotas _grade;
        private readonly LugaresDoTubo _lugares;
        private readonly List<Obstaculo> _porPerto;
        private readonly double _alcanceMm, _alcanceDaEscadaMm;

        /// <param name="raioDoShaftMm">Do centro do shaft à célula mais distante dele.</param>
        public PontasNoShaft(GradeDeRotas grade, LugaresDoTubo lugares, Ponto centroDoShaft, double raioDoShaftMm)
        {
            _grade = grade; _lugares = lugares;
            // O forro só limita por baixo.
            _porPerto = grade.DoTubo.Todos.Where(o => o.EixoMaximoMm < double.PositiveInfinity &&
                o.Regiao.Cobre(centroDoShaft, raioDoShaftMm + grade.DoTubo.AlcanceMm)).ToList();
            // O gerador aceita a estrutura até o recuo de contato. A escada e a área sem tubo, ele só não deixa entrar no shaft: no
            // mais justo, o tubo fica delas à distância da borda.
            _alcanceMm = grade.DoTubo.AlcanceMm - GeradorDeCandidatos.RecuoDeContatoMm;
            _alcanceDaEscadaMm = _alcanceMm - Math.Max(0, GradeDeRotas.FolgaDeObstaculoMm - lugares.AteABordaMm);
        }

        /// <summary>Do centro da célula a qualquer um dos lugares. Nula quando o tubo não chega a algum deles.</summary>
        public PontaDaRota Chegada(int celula)
        {
            Ponto centro = _grade.Centro(celula);
            var leque = new[] { centro, _lugares.Primeiro, _lugares.Ultimo };
            bool NoLeque(Obstaculo o)
            {
                double alcanceMm = o.TomaAAlturaToda ? _alcanceDaEscadaMm : _alcanceMm;
                return o.Regiao.Cobre(centro, _lugares.Primeiro, alcanceMm) || o.Regiao.Cobre(centro, _lugares.Ultimo, alcanceMm) ||
                    o.Regiao.Cobre(_lugares.Primeiro, _lugares.Ultimo, alcanceMm) || o.Regiao.Sobrepoe(leque);
            }
            return PontaDaRota.Entre(_grade, celula, _porPerto.Where(NoLeque));
        }

        /// <summary>A mesma, para o tubo que sai do shaft: a curva desce da laje sobre ele, e até o centro da célula o tubo já caiu com a
        /// declividade. Vale o lugar mais distante dela.</summary>
        public PontaDaRota Saida(int celula, double declividadePercentual)
        {
            PontaDaRota ponta = Chegada(celula);
            if (ponta == null) return null;
            Ponto centro = _grade.Centro(celula);
            double noLugarMm = Math.Min(ponta.EixoMaximoMm, SobALajeMm(centro) - _grade.DoTubo.CurvaAlemDaFolgaMm);
            double ateACelulaMm = Math.Max(Medida.Horizontal(_lugares.Primeiro, centro), Medida.Horizontal(_lugares.Ultimo, centro));
            return new PontaDaRota(ponta.EixoMinimoMm,
                PerfilDaRota.Avancar(noLugarMm, ateACelulaMm, declividadePercentual, noLugarMm), ponta.Vigas);
        }

        // Sob a laje mais baixa entre os lugares. Sem nenhuma por perto, vale a da célula.
        private double SobALajeMm(Ponto centroDaCelula) => new[] { _lugares.Primeiro, _lugares.Ultimo }
            .Select(lugar => _grade.DoTubo.EixoSobALaje(lugar)).Where(laje => laje.Origem != OrigemDaMedida.Ausente)
            .Select(laje => laje.ValorMm)
            .Concat(_porPerto.Where(o => o.Estrutura == null &&
                o.Regiao.Cobre(_lugares.Primeiro, _lugares.Ultimo, ContornoImplantacao.Tolerancia)).Select(o => o.EixoMaximoMm))
            .DefaultIfEmpty(_grade.DoTubo.EixoSobALaje(centroDaCelula).ValorMm).Min();
    }
}
