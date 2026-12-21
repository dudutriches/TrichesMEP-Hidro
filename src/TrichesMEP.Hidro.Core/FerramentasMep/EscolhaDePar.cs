using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    public enum MotivoSemPar { Nenhum, SemConectorLivre, MauAlinhamento, DominioOuFormaDiferente }

    public sealed class ParDeConectores
    {
        public ParDeConectores(ConectorMep fixo, ConectorMep movel, double distanciaMm, double alinhamento)
        {
            Fixo = fixo; Movel = movel; DistanciaMm = distanciaMm; Alinhamento = alinhamento;
        }

        public static ParDeConectores Medir(ConectorMep fixo, ConectorMep movel) =>
            new ParDeConectores(fixo, movel, Distancia(fixo, movel), ProdutoDasDirecoes(fixo, movel));

        internal static double Distancia(ConectorMep fixo, ConectorMep movel) =>
            Vetor.Norma(Vetor.Subtrair(movel.OrigemMm, fixo.OrigemMm));

        internal static double ProdutoDasDirecoes(ConectorMep fixo, ConectorMep movel) =>
            Vetor.Produto(Vetor.Unitario(fixo.Direcao), Vetor.Unitario(movel.Direcao));

        public ConectorMep Fixo { get; }
        public ConectorMep Movel { get; }
        public double DistanciaMm { get; }
        /// <summary>Produto escalar das direções unitárias: −1 quando os conectores se olham.</summary>
        public double Alinhamento { get; }
    }

    public sealed class ResultadoDoPar
    {
        public ResultadoDoPar(ParDeConectores par, MotivoSemPar motivo, IReadOnlyDictionary<MotivoSemPar, int> recusas)
        {
            Par = par; Motivo = motivo; Recusas = recusas;
        }

        /// <summary>Nulo quando nenhum par passou; <see cref="Motivo"/> diz a recusa mais frequente.</summary>
        public ParDeConectores Par { get; }
        public MotivoSemPar Motivo { get; }
        /// <summary>Quantos pares cada motivo recusou; todo motivo de recusa tem entrada, mesmo zero.</summary>
        public IReadOnlyDictionary<MotivoSemPar, int> Recusas { get; }
    }

    public static class EscolhaDePar
    {
        /// <summary>Avalia todos os pares fixo × móvel e fica com o válido de menor distância entre origens.
        /// Com <paramref name="exigirOpostos"/>, o par só vale se o fixo apontar para o oposto do móvel dentro da tolerância.</summary>
        public static ResultadoDoPar Escolher(IReadOnlyList<ConectorMep> fixos, IReadOnlyList<ConectorMep> moveis,
            double toleranciaGraus, bool exigirOpostos)
        {
            var recusas = new Dictionary<MotivoSemPar, int>
            {
                [MotivoSemPar.SemConectorLivre] = 0, [MotivoSemPar.MauAlinhamento] = 0, [MotivoSemPar.DominioOuFormaDiferente] = 0,
            };
            ParDeConectores melhor = null;
            foreach (var f in fixos ?? Array.Empty<ConectorMep>())
            foreach (var m in moveis ?? Array.Empty<ConectorMep>())
            {
                double alinhamento = ParDeConectores.ProdutoDasDirecoes(f, m);
                MotivoSemPar motivo =
                    f.Ligado || m.Ligado ? MotivoSemPar.SemConectorLivre :
                    f.Dominio != m.Dominio || f.Forma != m.Forma ? MotivoSemPar.DominioOuFormaDiferente :
                    exigirOpostos && Math.Acos(Math.Max(-1, Math.Min(1, -alinhamento))) * 180 / Math.PI > toleranciaGraus
                        ? MotivoSemPar.MauAlinhamento : MotivoSemPar.Nenhum;
                if (motivo != MotivoSemPar.Nenhum) { recusas[motivo]++; continue; }
                double distancia = ParDeConectores.Distancia(f, m);
                if (melhor == null || distancia < melhor.DistanciaMm) melhor = new ParDeConectores(f, m, distancia, alinhamento);
            }
            if (melhor != null) return new ResultadoDoPar(melhor, MotivoSemPar.Nenhum, recusas);
            // Falta conector livre só quando nenhum par livre × livre existe; senão o motivo vem desses pares
            // (empate fica com o primeiro motivo do enum).
            bool haParLivre = (fixos ?? Array.Empty<ConectorMep>()).Any(f => !f.Ligado)
                && (moveis ?? Array.Empty<ConectorMep>()).Any(m => !m.Ligado);
            if (!haParLivre) return new ResultadoDoPar(null, MotivoSemPar.SemConectorLivre, recusas);
            var maisFrequente = recusas.Where(r => r.Key != MotivoSemPar.SemConectorLivre)
                .OrderByDescending(r => r.Value).ThenBy(r => r.Key).First();
            return new ResultadoDoPar(null, maisFrequente.Key, recusas);
        }
    }
}
