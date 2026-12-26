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
        // Há arquitetura que desenha o chuveiro na altura do piso, com metade do corpo para baixo.
        private const double MargemAbaixoDoNivelMm = 100;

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
        /// <summary>Aparelho ou louça, que puxa a ventilação. A bancada e o vidro de box não são.</summary>
        internal bool EhAparelho => !(Tipo is TipoDePeca.Bancada or TipoDePeca.Box);

        /// <summary>As que têm o meio da altura no pavimento: de 100 mm abaixo do nível dele, inclusive, até 100 mm abaixo do de
        /// cima, que já é do outro.</summary>
        public static IReadOnlyList<PecaLida> DoPavimento(IEnumerable<PecaLida> pecas, double nivelMm, double nivelAcimaMm) =>
            pecas.Where(peca =>
            {
                double meioMm = (peca.FundoMm + peca.TopoMm) / 2;
                return Medida.SemRuido(meioMm - nivelMm) >= -MargemAbaixoDoNivelMm &&
                    Medida.SemRuido(meioMm - nivelAcimaMm) < -MargemAbaixoDoNivelMm;
            }).ToList().AsReadOnly();
    }
}
