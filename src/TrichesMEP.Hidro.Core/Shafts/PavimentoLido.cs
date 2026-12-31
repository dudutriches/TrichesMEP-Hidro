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
        private const double FracaoCoberta = 0.9; // daí em diante, o piso sobre a laje é acabamento dela
        private const double LongeDaLajeMm = 500; // até aqui, o forro só passa um pouco da borda da laje
        private const double FundoDaJanelaMm = 100; // acima do nível; mais baixo que isto, o vão é de porta

        private readonly IndiceEmPlanta<Prisma> _tetoPerto, _pisoPerto;
        private readonly VaoNaLaje _vaosDoTeto, _vaosDoPiso;
        private readonly Lazy<(double, IReadOnlyList<string>)> _forroSemLaje;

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
            VigasNoMeio = Filtrar(NoMeio, CategoriaDoPrisma.Viga);
            LajesNoMeio = Lajes(NoMeio, VigasNoMeio);
            EstruturaNoTeto = Filtrar(e => OcupaAte(e, NivelAcimaMm), CategoriaDoPrisma.Viga, CategoriaDoPrisma.Pilar,
                CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.NaoClassificado);
            Apoios = Filtrar(e => ChegaAoPiso(e) && ChegaAoTeto(e), CategoriaDoPrisma.Pilar,
                CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.ParedeLeve);
            CoberturaDoTeto = Cobertura(LajesDoTeto, VigasDoTeto, Da(CategoriaDoPrisma.Piso, CategoriaDoPrisma.Forro));
            _tetoPerto = new IndiceEmPlanta<Prisma>(CoberturaDoTeto, e => e.Regiao.Contorno, ForroOuPisoProximoMm + Medida.Epsilon);
            IReadOnlyList<Prisma> doPiso = Cobertura(LajesDoPiso, VigasDoPiso, Da(CategoriaDoPrisma.Piso));
            _pisoPerto = new IndiceEmPlanta<Prisma>(doPiso, e => e.Regiao.Contorno, ForroOuPisoProximoMm + Medida.Epsilon);
            _vaosDoTeto = new VaoNaLaje(CoberturaDoTeto, _tetoPerto);
            _vaosDoPiso = new VaoNaLaje(doPiso, _pisoPerto);
            _forroSemLaje = new Lazy<(double, IReadOnlyList<string>)>(MedirForroSemLaje);
            ArquiteturaLida = Da(CategoriaDoPrisma.ParedeLeve, CategoriaDoPrisma.PortaOuJanela, CategoriaDoPrisma.Forro).Count > 0;
            EstruturaLida = VigasDoPiso.Count > 0 || VigasNoMeio.Count > 0 || Da(CategoriaDoPrisma.ParedeEstrutural).Count > 0 ||
                LajesDoPiso.Any(l => l.Categoria == CategoriaDoPrisma.Laje);
        }

        public double NivelMm { get; }
        public double NivelAcimaMm { get; }
        public IReadOnlyList<Prisma> Elementos { get; }
        /// <summary>As lajes e, onde nenhuma o cobre, o piso que pode ser laje.</summary>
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
        /// <summary>Há parede, porta, janela ou forro. A parede estrutural não conta: ela vem da estrutura.</summary>
        internal bool ArquiteturaLida { get; }
        /// <summary>Há viga, parede estrutural ou laje certa neste pavimento. O pilar e a laje suposta não contam, porque a arquitetura
        /// também os traz, nem o que é do teto, que é o piso do pavimento de cima.</summary>
        internal bool EstruturaLida { get; }

        /// <summary>Elementos dessas categorias na altura do pavimento.</summary>
        public IReadOnlyList<Prisma> Da(params CategoriaDoPrisma[] categorias)
        {
            if (categorias.Any(c => c is CategoriaDoPrisma.Laje or CategoriaDoPrisma.LajeSuposta or CategoriaDoPrisma.Viga))
                throw new ArgumentException("Laje e viga têm listas próprias, do teto e do piso.", nameof(categorias));
            return Filtrar(NoPavimento, categorias);
        }

        /// <summary>O vão desce até o piso. O de janela para mais acima.</summary>
        internal bool EhPorta(Prisma vao) => Medida.SemRuido(vao.FundoMm - NivelMm) < FundoDaJanelaMm;

        /// <summary>O ponto está sob o edifício. Sem laje do teto lida, o edifício é onde há piso acabado ou forro; sem nenhum
        /// deles, vale para qualquer ponto.</summary>
        public bool SobOTeto(Ponto ponto) => NoEdificio(ponto, 0, LajesDoTeto, _tetoPerto, _vaosDoTeto);

        /// <summary>A mesma pergunta, para o retângulo inteiro.</summary>
        internal bool SobOTeto(IReadOnlyList<Ponto> retangulo) => Inteiro(retangulo,
            (centro, raioMm) => NoEdificio(centro, raioMm, LajesDoTeto, _tetoPerto, _vaosDoTeto));

        /// <summary>O ponto está sobre a laje do pavimento. Sem laje do piso lida, vale o piso acabado; sem ele, qualquer
        /// ponto.</summary>
        public bool SobreOPiso(Ponto ponto) => NoEdificio(ponto, 0, LajesDoPiso, _pisoPerto, _vaosDoPiso);

        /// <summary>A mesma pergunta, para o retângulo inteiro.</summary>
        /// <param name="aberturaConta">Falso para a abertura da laje contar como fora dela.</param>
        internal bool SobreOPiso(IReadOnlyList<Ponto> retangulo, bool aberturaConta) => Inteiro(retangulo,
            (centro, raioMm) => NoEdificio(centro, raioMm, LajesDoPiso, _pisoPerto, aberturaConta ? _vaosDoPiso : null));

        /// <summary>O que os tubos de um shaft encontram na laje do piso, uma vez cada coisa: o vazio sob um não esconde a laje cheia sob
        /// o outro. A abertura só aparece quando é a de todos: enquanto um pede algo, a passagem não está pronta.</summary>
        internal IReadOnlyList<LajeNoShaft> LajesDosTubos(IEnumerable<TuboDaDescida> tubos)
        {
            var lajes = tubos.Select(t => LajeDoPiso(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t))).Distinct().OrderBy(l => l).ToList();
            if (lajes.Count > 1) lajes.Remove(LajeNoShaft.Abertura);
            return lajes;
        }

        // O que o tubo, com a bolsa, encontra.
        private LajeNoShaft LajeDoPiso(Ponto centro, double raioMm)
        {
            if (LajesDoPiso.Count == 0) return LajeNoShaft.NaoLida;
            if (_pisoPerto.PertoDe(centro, raioMm).Any(e => e.Regiao.Cobre(centro, raioMm))) return LajeNoShaft.Cheia;
            return _vaosDoPiso.Contem(centro) ? LajeNoShaft.Abertura
                : LajesDoPiso.Any(l => l.Regiao.ContemNoContorno(centro)) ? LajeNoShaft.VazioGrande : LajeNoShaft.ForaDaLaje;
        }

        /// <summary>O forro a mais de 500 mm de toda laje e viga do teto, dentro da envoltória das lajes: ali a laje pode ter ficado
        /// fora da leitura. A abertura tem laje. Vazio sem nenhuma laje do teto, que é outra pendência.</summary>
        public (double AreaM2, IReadOnlyList<string> Forros) ForroSemLaje() => _forroSemLaje.Value;

        private (double AreaM2, IReadOnlyList<string> Forros) MedirForroSemLaje()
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

        // O círculo fica todo num elemento, com a faixa em volta dele; com raio zero, é a pergunta de um ponto. A abertura fica dentro
        // do edifício. A viga, o vão estreito e a passagem de shaft também, porque a laje pode vir em painéis entre vigas.
        // Sem os vãos, a abertura conta como fora.
        private static bool NoEdificio(Ponto centro, double raioMm, IReadOnlyList<Prisma> lajes, IndiceEmPlanta<Prisma> cobertura,
            VaoNaLaje vaos)
        {
            if (lajes.Count == 0)
                return cobertura.Vazio || cobertura.PertoDe(centro).Any(e =>
                    e.Regiao.CobreCirculo(centro, raioMm, ForroOuPisoProximoMm + Medida.Epsilon, furoConta: false));
            return cobertura.PertoDe(centro).Any(e => e.Categoria is CategoriaDoPrisma.Laje or CategoriaDoPrisma.LajeSuposta
                ? e.Regiao.CobreCirculo(centro, raioMm, VaoEntrePaineisMm, furoConta: true) &&
                    (vaos != null || !e.Regiao.FuroNoCirculo(centro, raioMm))
                : e.Regiao.CobreCirculo(centro, raioMm, VaoEntrePaineisMm, furoConta: false)) ||
                raioMm <= VaoNaLaje.EmendaMm && vaos?.Contem(centro) == true;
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
