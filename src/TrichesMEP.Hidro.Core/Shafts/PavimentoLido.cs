using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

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

        private readonly IReadOnlyList<Prisma> _coberturaDoPiso;

        public PavimentoLido(double nivelMm, double nivelAcimaMm, IReadOnlyList<Prisma> elementos)
        {
            if (!Medida.Finito(nivelMm) || !Medida.Finito(nivelAcimaMm) || nivelAcimaMm <= nivelMm)
                throw new ArgumentException("O nível de cima precisa ficar acima do nível do pavimento, em cotas finitas.");
            NivelMm = nivelMm; NivelAcimaMm = nivelAcimaMm;
            Elementos = elementos.OrderBy(e => e.Referencia, StringComparer.Ordinal).ThenBy(e => e.FundoMm).ThenBy(e => e.TopoMm)
                .ThenBy(e => e.Regiao.Contorno[0].X).ThenBy(e => e.Regiao.Contorno[0].Y).ToList().AsReadOnly();
            LajesDoTeto = Filtrar(NoTeto, CategoriaDoPrisma.Laje);
            VigasDoTeto = Filtrar(NoTeto, CategoriaDoPrisma.Viga);
            LajesDoPiso = Filtrar(NoPiso, CategoriaDoPrisma.Laje);
            VigasDoPiso = Filtrar(NoPiso, CategoriaDoPrisma.Viga);
            LajesNoMeio = Filtrar(NoMeio, CategoriaDoPrisma.Laje);
            VigasNoMeio = Filtrar(NoMeio, CategoriaDoPrisma.Viga);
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
        public IReadOnlyList<Prisma> LajesDoTeto { get; }
        public IReadOnlyList<Prisma> VigasDoTeto { get; }
        public IReadOnlyList<Prisma> LajesDoPiso { get; }
        public IReadOnlyList<Prisma> VigasDoPiso { get; }
        /// <summary>Nem do piso nem do teto, como a de patamar e a de mezanino.</summary>
        internal IReadOnlyList<Prisma> LajesNoMeio { get; }
        internal IReadOnlyList<Prisma> VigasNoMeio { get; }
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
            if (categorias.Contains(CategoriaDoPrisma.Laje) || categorias.Contains(CategoriaDoPrisma.Viga))
                throw new ArgumentException("Laje e viga têm listas próprias, do teto e do piso.", nameof(categorias));
            return Filtrar(NoPavimento, categorias);
        }

        /// <summary>O ponto está sob o edifício. Sem laje do teto lida, o edifício é onde há piso acabado ou forro; sem nenhum
        /// deles, vale para qualquer ponto.</summary>
        public bool SobOTeto(Ponto ponto) => NoEdificio(ponto, 0, LajesDoTeto, CoberturaDoTeto, aberturaConta: true);

        /// <summary>A mesma pergunta, para o retângulo inteiro.</summary>
        internal bool SobOTeto(IReadOnlyList<Ponto> retangulo) => Inteiro(retangulo,
            (centro, raioMm) => NoEdificio(centro, raioMm, LajesDoTeto, CoberturaDoTeto, aberturaConta: true));

        /// <summary>O ponto está sobre a laje do pavimento. Sem laje do piso lida, vale o piso acabado; sem ele, qualquer
        /// ponto.</summary>
        public bool SobreOPiso(Ponto ponto) => NoEdificio(ponto, 0, LajesDoPiso, _coberturaDoPiso, aberturaConta: true);

        /// <summary>A mesma pergunta, para o retângulo inteiro.</summary>
        /// <param name="aberturaConta">Falso para a abertura da laje contar como fora dela.</param>
        internal bool SobreOPiso(IReadOnlyList<Ponto> retangulo, bool aberturaConta) => Inteiro(retangulo,
            (centro, raioMm) => NoEdificio(centro, raioMm, LajesDoPiso, _coberturaDoPiso, aberturaConta));

        // O que delimita o edifício: as lajes e as vigas ou, sem laje lida, os acabamentos.
        private static IReadOnlyList<Prisma> Cobertura(IReadOnlyList<Prisma> lajes, IReadOnlyList<Prisma> vigas,
            IReadOnlyList<Prisma> acabamentos) => lajes.Count == 0 ? acabamentos : lajes.Concat(vigas).ToList().AsReadOnly();

        // O círculo fica todo num elemento, com a faixa em volta dele; com raio zero, é a pergunta de um ponto. A abertura fica dentro
        // do edifício. A viga e o vão estreito também, porque a laje pode vir em painéis entre vigas.
        private static bool NoEdificio(Ponto centro, double raioMm, IReadOnlyList<Prisma> lajes, IReadOnlyList<Prisma> cobertura,
            bool aberturaConta)
        {
            if (lajes.Count == 0)
                return cobertura.Count == 0 || cobertura.Any(e =>
                    e.Regiao.CobreCirculo(centro, raioMm, ForroOuPisoProximoMm + Medida.Epsilon, furoConta: false));
            return cobertura.Any(e => e.Categoria == CategoriaDoPrisma.Laje
                ? e.Regiao.CobreCirculo(centro, raioMm, VaoEntrePaineisMm, furoConta: true) &&
                    (aberturaConta || !e.Regiao.FuroNoCirculo(centro, raioMm))
                : e.Regiao.CobreCirculo(centro, raioMm, VaoEntrePaineisMm, furoConta: false));
        }

        // Conferir alguns pontos do retângulo não basta: entre dois deles cabe uma reentrância. Os cantos vêm antes porque é por eles
        // que o shaft mais sai, e a resposta deles é exata.
        private static bool Inteiro(IReadOnlyList<Ponto> retangulo, Func<Ponto, double, bool> noEdificio) =>
            retangulo.All(canto => noEdificio(canto, 0)) &&
            Inteiro(retangulo[0], Vetor(retangulo[0], retangulo[1]), Vetor(retangulo[0], retangulo[3]), noEdificio);

        // Um elemento só cobre o círculo em volta do retângulo: dentro. O centro está fora: fora. Senão, respondem as duas metades,
        // partidas pelo lado maior.
        private static bool Inteiro(Ponto canto, Ponto lado, Ponto outroLado, Func<Ponto, double, bool> noEdificio)
        {
            if (Dot(lado, lado) < Dot(outroLado, outroLado)) return Inteiro(canto, outroLado, lado, noEdificio);
            Ponto centro = Somar(Somar(canto, lado, 0.5), outroLado, 0.5);
            double raioMm = Medida.Horizontal(canto, centro);
            if (noEdificio(centro, raioMm)) return true;
            if (!noEdificio(centro, 0)) return false;
            if (raioMm < GeradorDeCandidatos.RecuoDeContatoMm) return true; // daí para baixo, encostar e sobrepor são o mesmo
            var metade = new Ponto(lado.X / 2, lado.Y / 2, 0);
            return Inteiro(canto, metade, outroLado, noEdificio) && Inteiro(Somar(canto, metade, 1), metade, outroLado, noEdificio);
        }

        private IReadOnlyList<Prisma> Filtrar(Func<Prisma, bool> naAltura, params CategoriaDoPrisma[] categorias) =>
            Elementos.Where(e => categorias.Contains(e.Categoria) && naAltura(e)).ToList().AsReadOnly();

        private bool NoTeto(Prisma e) => ChegaAoTeto(e) && e.FundoMm < NivelAcimaMm + FaixaDoNivelMm;
        private bool NoPiso(Prisma e) => ChegaAoPiso(e) && e.TopoMm >= NivelMm - FaixaDoNivelMm;
        private bool NoMeio(Prisma e) => !ChegaAoPiso(e) && !ChegaAoTeto(e);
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
