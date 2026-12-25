using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Retrato do pavimento: os elementos lidos do modelo, separados pela altura. As listas saem na mesma ordem
    /// para qualquer ordem de leitura.</summary>
    public sealed class PavimentoLido
    {
        internal const double ForroOuPisoProximoMm = 300; // os dois param na face da parede

        // Rebaixo, degrau ou viga invertida até esta distância do nível ainda são do piso ou do teto dele.
        private const double FaixaDoNivelMm = 500;
        // O que sobe até aqui só aflora no piso, como o pilar que termina no pavimento.
        private const double AfloramentoMm = 100;
        // Mureta e viga de escada param antes desta fração da altura até o nível de cima.
        private const double FracaoDoTeto = 2.0 / 3;
        private const double VaoEntrePaineisMm = 50;
        private const double FracaoCoberta = 0.9; // daí em diante, o piso sobre a laje é acabamento dela
        private const double LongeDaLajeMm = 500; // até aqui, o forro só passa um pouco da borda da laje

        private readonly IReadOnlyList<Prisma> _coberturaDoPiso;

        public PavimentoLido(double nivelMm, double nivelAcimaMm, IReadOnlyList<Prisma> elementos)
        {
            if (!Medida.Finito(nivelMm) || !Medida.Finito(nivelAcimaMm) || nivelAcimaMm <= nivelMm)
                throw new ArgumentException("O nível de cima precisa ficar acima do nível do pavimento, em cotas finitas.");
            NivelMm = nivelMm; NivelAcimaMm = nivelAcimaMm;
            Elementos = elementos.OrderBy(e => e.Referencia, StringComparer.Ordinal).ThenBy(e => e.FundoMm).ThenBy(e => e.TopoMm)
                .ThenBy(e => e.Regiao.Contorno[0].X).ThenBy(e => e.Regiao.Contorno[0].Y).ToList().AsReadOnly();
            VigasDoTeto = Filtrar(NoTeto, CategoriaDoPrisma.Viga);
            LajesDoTeto = Lajes(NoTeto, VigasDoTeto);
            VigasDoPiso = Filtrar(NoPiso, CategoriaDoPrisma.Viga);
            LajesDoPiso = Lajes(NoPiso, VigasDoPiso);
            EstruturaNoTeto = Filtrar(e => OcupaAte(e, NivelAcimaMm), CategoriaDoPrisma.Viga, CategoriaDoPrisma.Pilar,
                CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.NaoClassificado);
            Apoios = Filtrar(e => ChegaAoPiso(e) && ChegaAoTeto(e), CategoriaDoPrisma.Pilar,
                CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.ParedeLeve);
            CoberturaDoTeto = Cobertura(LajesDoTeto, VigasDoTeto, Da(CategoriaDoPrisma.Piso, CategoriaDoPrisma.Forro));
            _coberturaDoPiso = Cobertura(LajesDoPiso, VigasDoPiso, Da(CategoriaDoPrisma.Piso));
        }

        public double NivelMm { get; }
        public double NivelAcimaMm { get; }
        public IReadOnlyList<Prisma> Elementos { get; }
        /// <summary>As lajes e, onde nenhuma o cobre, o piso que pode ser laje.</summary>
        public IReadOnlyList<Prisma> LajesDoTeto { get; }
        public IReadOnlyList<Prisma> VigasDoTeto { get; }
        public IReadOnlyList<Prisma> LajesDoPiso { get; }
        public IReadOnlyList<Prisma> VigasDoPiso { get; }
        /// <summary>O que o tubo pode encontrar no entreforro.</summary>
        public IReadOnlyList<Prisma> EstruturaNoTeto { get; }
        /// <summary>Pilares e paredes que vão do piso ao teto.</summary>
        public IReadOnlyList<Prisma> Apoios { get; }
        /// <summary>O que delimita o edifício em <see cref="SobOTeto"/>: as lajes e vigas do teto ou, sem laje lida, os pisos e
        /// forros.</summary>
        internal IReadOnlyList<Prisma> CoberturaDoTeto { get; }

        /// <summary>Elementos dessas categorias na altura do pavimento.</summary>
        public IReadOnlyList<Prisma> Da(params CategoriaDoPrisma[] categorias)
        {
            if (categorias.Any(c => c is CategoriaDoPrisma.Laje or CategoriaDoPrisma.LajeSuposta or CategoriaDoPrisma.Viga))
                throw new ArgumentException("Laje e viga têm listas próprias, do teto e do piso.", nameof(categorias));
            return Filtrar(NoPavimento, categorias);
        }

        /// <summary>O ponto está sob o edifício. Sem laje do teto lida, o edifício é onde há piso acabado ou forro; sem nenhum
        /// deles, vale para qualquer ponto.</summary>
        public bool SobOTeto(Ponto ponto) => NoEdificio(ponto, LajesDoTeto, CoberturaDoTeto);

        /// <summary>O ponto está sobre a laje do pavimento. Sem laje do piso lida, vale o piso acabado; sem ele, qualquer
        /// ponto.</summary>
        public bool SobreOPiso(Ponto ponto) => NoEdificio(ponto, LajesDoPiso, _coberturaDoPiso);

        /// <summary>O forro a mais de 500 mm de toda laje e viga do teto, dentro da envoltória das lajes: ali a laje pode ter ficado
        /// fora da leitura. A abertura tem laje. Vazio sem nenhuma laje do teto, que é outra pendência.</summary>
        public (double AreaM2, IReadOnlyList<string> Forros) ForroSemLaje()
        {
            const double ladoMm = AlturasDoPavimento.CelulaDaGradeMm;
            if (LajesDoTeto.Count == 0) return (0, Array.Empty<string>());
            var edificio = new RegiaoEmPlanta(ContornosEmPlanta.Envoltoria(LajesDoTeto.SelectMany(l => l.Regiao.Contorno)));
            // Dois forros no mesmo lugar contam uma vez, com o nome do primeiro.
            List<string> porCelula = Da(CategoriaDoPrisma.Forro)
                .SelectMany(f => f.Regiao.CentrosDaMalha(ladoMm), (forro, centro) => (forro.Referencia, Centro: centro))
                .Where(c => !CoberturaDoTeto.Any(e => e.Regiao.Cobre(c.Centro, LongeDaLajeMm + Medida.Epsilon)) &&
                    !SobOTeto(c.Centro) && edificio.Contem(c.Centro))
                .GroupBy(c => (c.Centro.X, c.Centro.Y)).Select(celula => celula.First().Referencia).ToList();
            return (porCelula.Count * ladoMm * ladoMm / 1e6, // mm² por m²
                porCelula.Distinct().Select(RegrasDaLeitura.SemParte).Distinct().ToList().AsReadOnly());
        }

        private IReadOnlyList<Prisma> Lajes(Func<Prisma, bool> naAltura, IReadOnlyList<Prisma> vigas)
        {
            IReadOnlyList<Prisma> certas = Filtrar(naAltura, CategoriaDoPrisma.Laje);
            return Filtrar(e => naAltura(e) && (e.Categoria == CategoriaDoPrisma.Laje || !Coberto(e, certas, vigas)),
                CategoriaDoPrisma.Laje, CategoriaDoPrisma.LajeSuposta);
        }

        // Só a laje com o fundo no nível do fundo do piso, ou abaixo, o cobre: no piso que passa por baixo dela o tubo bateria.
        private static bool Coberto(Prisma piso, IReadOnlyList<Prisma> certas, IReadOnlyList<Prisma> vigas)
        {
            List<Prisma> lajes = certas.Where(laje => laje.FundoMm <= piso.FundoMm + Medida.Epsilon &&
                laje.Regiao.Sobrepoe(piso.Regiao.Contorno)).ToList();
            if (lajes.Count == 0) return false;
            List<Prisma> cobertura = lajes.Concat(vigas).ToList();
            List<Ponto> pontos = piso.Regiao.CentrosDaMalha(AlturasDoPavimento.CelulaDaGradeMm).ToList();
            if (pontos.Count == 0) pontos.AddRange(piso.Regiao.Contorno); // faixa estreita, entre dois centros da malha
            // Com alcance zero, Cobre é Contem com a recusa pela caixa envolvente: são muitos pontos e painéis.
            ILookup<bool, Ponto> semLaje = pontos.Where(p => !cobertura.Any(e => e.Regiao.Cobre(p, 0)))
                .ToLookup(p => lajes.Any(laje => laje.Regiao.ContemNoContorno(p)));
            // O vão estreito entre painéis conta como laje. A abertura não tem essa folga: a peça que a fecha se apoia na borda dela.
            int naAbertura = semLaje[true].Count();
            int foraDoContorno = semLaje[false].Count(p => !cobertura.Any(e => e.Regiao.Cobre(p, VaoEntrePaineisMm)));
            // O acabamento passa por cima da abertura. A peça que tem metade dela na abertura, ou mais, é outra laje.
            return pontos.Count - foraDoContorno >= FracaoCoberta * pontos.Count &&
                (naAbertura + foraDoContorno) * 2 < pontos.Count;
        }

        // O que delimita o edifício: as lajes e as vigas ou, sem laje lida, os acabamentos.
        private static IReadOnlyList<Prisma> Cobertura(IReadOnlyList<Prisma> lajes, IReadOnlyList<Prisma> vigas,
            IReadOnlyList<Prisma> acabamentos) => lajes.Count == 0 ? acabamentos : lajes.Concat(vigas).ToList().AsReadOnly();

        // A abertura fica dentro do edifício. A viga e o vão estreito também, porque a laje pode vir em painéis entre vigas.
        private static bool NoEdificio(Ponto ponto, IReadOnlyList<Prisma> lajes, IReadOnlyList<Prisma> cobertura) =>
            lajes.Count == 0
                ? cobertura.Count == 0 || cobertura.Any(e => e.Regiao.Cobre(ponto, ForroOuPisoProximoMm + Medida.Epsilon))
                : lajes.Any(l => l.Regiao.ContemNoContorno(ponto)) || cobertura.Any(e => e.Regiao.Cobre(ponto, VaoEntrePaineisMm));

        private IReadOnlyList<Prisma> Filtrar(Func<Prisma, bool> naAltura, params CategoriaDoPrisma[] categorias) =>
            Elementos.Where(e => categorias.Contains(e.Categoria) && naAltura(e)).ToList().AsReadOnly();

        private bool NoTeto(Prisma e) => ChegaAoTeto(e) && e.FundoMm < NivelAcimaMm + FaixaDoNivelMm;
        private bool NoPiso(Prisma e) => ChegaAoPiso(e) && e.TopoMm >= NivelMm - FaixaDoNivelMm;
        private bool ChegaAoTeto(Prisma e) => e.TopoMm >= NivelMm + (NivelAcimaMm - NivelMm) * FracaoDoTeto;
        private bool ChegaAoPiso(Prisma e) => e.FundoMm < NivelMm + FaixaDoNivelMm;
        private bool OcupaAte(Prisma e, double limiteMm) => e.TopoMm > NivelMm + AfloramentoMm && e.FundoMm < limiteMm;

        private bool NoPavimento(Prisma e) => e.Categoria switch
        {
            CategoriaDoPrisma.Piso => Math.Abs(e.TopoMm - NivelMm) <= FaixaDoNivelMm,
            CategoriaDoPrisma.Forro => OcupaAte(e, NivelAcimaMm),
            _ => OcupaAte(e, NivelAcimaMm - FaixaDoNivelMm), // acima disso, o elemento é do teto
        };
    }
}
