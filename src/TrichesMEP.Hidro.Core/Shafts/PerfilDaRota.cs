using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Ponto da rota: a distância em planta desde a partida e os limites do eixo do tubo ali. O máximo vem da laje ou da
    /// viga; o mínimo, do forro.</summary>
    public readonly struct PontoDoPerfil
    {
        public PontoDoPerfil(double distanciaMm, double eixoMaximoMm, double eixoMinimoMm)
        {
            if (!Medida.Finito(distanciaMm) || !Medida.Finito(eixoMaximoMm) || !Medida.Finito(eixoMinimoMm))
                throw new ArgumentException("A distância e os limites do eixo precisam ser finitos.");
            DistanciaMm = distanciaMm; EixoMaximoMm = eixoMaximoMm; EixoMinimoMm = eixoMinimoMm;
        }

        public double DistanciaMm { get; }
        public double EixoMaximoMm { get; }
        public double EixoMinimoMm { get; }
    }

    /// <summary>Queda do tubo ao longo de uma rota já escolhida. O eixo desce com a declividade e nunca volta a subir, nem depois
    /// de passar sob uma viga.</summary>
    public sealed class PerfilDaRota
    {
        private PerfilDaRota(IReadOnlyList<double> eixosMm, double sobraMm) { EixosMm = eixosMm; SobraMm = sobraMm; }

        /// <summary>Cotas do eixo, uma por ponto da rota.</summary>
        public IReadOnlyList<double> EixosMm { get; }
        /// <summary>Menor distância do eixo ao mínimo, em toda a rota. Negativa quando a queda não cabe.</summary>
        public double SobraMm { get; }
        public double EixoFinalMm => EixosMm[EixosMm.Count - 1];

        public static PerfilDaRota Calcular(IReadOnlyList<PontoDoPerfil> pontos, double eixoNaPartidaMm, double declividadePercentual)
        {
            if (pontos == null || pontos.Count == 0)
                throw new ArgumentException("A rota precisa de um ou mais pontos.", nameof(pontos));
            if (!Medida.Finito(eixoNaPartidaMm) || !Medida.Positivo(declividadePercentual))
                throw new ArgumentException("O eixo na partida precisa ser finito, e a declividade, positiva.");
            var eixosMm = new List<double>(pontos.Count);
            double percorridoMm = 0, eixoMm = eixoNaPartidaMm, sobraMm = double.PositiveInfinity;
            foreach (var ponto in pontos)
            {
                if (ponto.DistanciaMm < percorridoMm) // igual é um degrau de laje no mesmo ponto
                    throw new ArgumentException("A distância não pode diminuir ao longo da rota.", nameof(pontos));
                eixoMm = Avancar(eixoMm, ponto.DistanciaMm - percorridoMm, declividadePercentual, ponto.EixoMaximoMm);
                sobraMm = Math.Min(sobraMm, eixoMm - ponto.EixoMinimoMm);
                percorridoMm = ponto.DistanciaMm;
                eixosMm.Add(eixoMm);
            }
            return new PerfilDaRota(eixosMm.AsReadOnly(), sobraMm);
        }

        /// <summary>Um passo da queda. A busca de rotas usa esta mesma conta, para a sobra dela ser igual à do perfil. Sem o ruído,
        /// o mesmo pavimento dá as mesmas rotas em qualquer cota.</summary>
        internal static double Avancar(double eixoMm, double passoMm, double declividadePercentual, double eixoMaximoMm) =>
            Medida.SemRuido(Math.Min(eixoMm - passoMm * declividadePercentual / 100, eixoMaximoMm));
    }
}
