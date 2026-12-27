using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Peça de arquitetura em cotas absolutas. Não é um obstáculo da grade de rotas.</summary>
    public sealed class PecaLida
    {
        // Há arquitetura que desenha o chuveiro na altura do piso, com metade do corpo para baixo.
        private const double MargemAbaixoDoNivelMm = 100;

        public PecaLida(TipoDePeca tipo, RegiaoEmPlanta corpo, double fundoMm, double topoMm, string referencia)
            : this(tipo, corpo, fundoMm, topoMm, referencia, null) { }

        public PecaLida(TipoDePeca tipo, RegiaoEmPlanta corpo, double fundoMm, double topoMm, string referencia, Ponto? frente)
            : this(tipo, corpo, fundoMm, topoMm, referencia, frente, null) { }

        public PecaLida(TipoDePeca tipo, RegiaoEmPlanta corpo, double fundoMm, double topoMm, string referencia, Ponto? frente,
            IReadOnlyList<(RegiaoEmPlanta Corpo, double FundoMm, double TopoMm)> partes)
        {
            if (tipo == TipoDePeca.Nenhuma || corpo == null ||
                !Medida.Finito(fundoMm) || !Medida.Finito(topoMm) || topoMm < fundoMm)
                throw new ArgumentException($"A peça {referencia} precisa de tipo, de corpo em planta e de cotas finitas, com o topo " +
                    "nunca abaixo do fundo.");
            Tipo = tipo; Corpo = corpo; FundoMm = fundoMm; TopoMm = topoMm; Referencia = referencia;
            if (tipo == TipoDePeca.Armario && frente is Ponto f && Math.Abs(f.Z) < 1e-6)
                Frente = ContornoImplantacao.Unitario(f);
            if (tipo is TipoDePeca.Bancada or TipoDePeca.Box)
            {
                if (partes != null && partes.Any(p => p.Corpo == null || !Medida.Finito(p.FundoMm) || !Medida.Finito(p.TopoMm) ||
                    p.FundoMm < fundoMm || p.TopoMm > topoMm || p.TopoMm < p.FundoMm))
                    throw new ArgumentException($"Confira as partes de {referencia}.", nameof(partes));
                Partes = partes?.Count > 0 ? partes.ToArray() : new[] { (corpo, fundoMm, topoMm) };
            }
        }

        // Envoltórias individuais já lidas, antes de reduzir o conjunto ao retângulo usado na análise inicial.
        internal IReadOnlyList<(RegiaoEmPlanta Corpo, double FundoMm, double TopoMm)> Partes { get; }
        public TipoDePeca Tipo { get; }
        public RegiaoEmPlanta Corpo { get; }
        public double FundoMm { get; }
        public double TopoMm { get; }
        public string Referencia { get; }
        /// <summary>Direção unitária da frente do armário em planta no modelo hospedeiro. Nula se não identificada.</summary>
        public Ponto? Frente { get; }
        /// <summary>Aparelho ou louça, que puxa a ventilação.</summary>
        internal bool EhAparelho => !(Tipo is TipoDePeca.Bancada or TipoDePeca.Box or TipoDePeca.Armario);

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
