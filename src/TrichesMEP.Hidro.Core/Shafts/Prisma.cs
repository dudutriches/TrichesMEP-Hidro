using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>LajeSuposta é o piso que pode não ser laje: o modelo não diz que ele é estrutural, ou ele é fino demais. Ela só vale
    /// onde nenhuma laje a cobre: <see cref="PavimentoLido"/>.</summary>
    public enum CategoriaDoPrisma
    {
        Laje, LajeSuposta, Viga, Pilar, ParedeEstrutural, ParedeLeve, Piso, Forro, PortaOuJanela, Escada, NaoClassificado
    }

    /// <summary>Elemento lido do modelo: uma região em planta, do fundo ao topo, em cotas absolutas.</summary>
    public sealed class Prisma
    {
        public Prisma(string referencia, CategoriaDoPrisma categoria, RegiaoEmPlanta regiao, double fundoMm, double topoMm)
        {
            if (!Medida.Finito(fundoMm) || !Medida.Finito(topoMm) || topoMm <= fundoMm)
                throw new ArgumentException($"O topo do elemento {referencia} precisa ficar acima do fundo, em cotas finitas.");
            Regiao = regiao ?? throw new ArgumentNullException(nameof(regiao), $"O elemento {referencia} precisa de uma região em planta.");
            Referencia = referencia; Categoria = categoria; FundoMm = fundoMm; TopoMm = topoMm;
        }

        public string Referencia { get; }
        public CategoriaDoPrisma Categoria { get; }
        public RegiaoEmPlanta Regiao { get; }
        public double FundoMm { get; }
        public double TopoMm { get; }
    }
}
