using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Louça, aparelho, bancada ou vidro de box lido do modelo, em cotas absolutas. Não é <see cref="Prisma"/>: a rota, as
    /// alturas e os candidatos não o veem.</summary>
    public sealed class PecaLida
    {
        public PecaLida(TipoDePeca tipo, RegiaoEmPlanta corpo, double fundoMm, double topoMm, string referencia)
        {
            if (tipo == TipoDePeca.Nenhuma || corpo == null ||
                !Medida.Finito(fundoMm) || !Medida.Finito(topoMm) || topoMm < fundoMm)
                throw new ArgumentException($"A peça {referencia} precisa de tipo, de corpo em planta e de cotas finitas, com o topo " +
                    "nunca abaixo do fundo.");
            Tipo = tipo; Corpo = corpo; FundoMm = fundoMm; TopoMm = topoMm; Referencia = referencia;
        }

        public TipoDePeca Tipo { get; }
        public RegiaoEmPlanta Corpo { get; }
        public double FundoMm { get; }
        public double TopoMm { get; }
        public string Referencia { get; }

        /// <summary>As que têm o meio da altura no pavimento: do nível dele, inclusive, até o de cima, que já é do outro.</summary>
        public static IReadOnlyList<PecaLida> DoPavimento(IEnumerable<PecaLida> pecas, double nivelMm, double nivelAcimaMm) =>
            pecas.Where(peca =>
            {
                double meioMm = (peca.FundoMm + peca.TopoMm) / 2;
                return Medida.SemRuido(meioMm - nivelMm) >= 0 && Medida.SemRuido(meioMm - nivelAcimaMm) < 0;
            }).ToList().AsReadOnly();
    }
}
