using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O painel de vidro do chuveiro sem "box" no nome, que o modelo traz como porta ou janela.</summary>
    public static class VidroDeBox
    {
        private const double AteOChuveiroMm = 1000, MeiaMalhaMm = 3000, AlemDaFaceMm = 50;
        private const double PisoDaPortaMm = 100; // o vão com o fundo mais alto que isto é de janela

        private static readonly string ComoJanela = RegrasDaLeitura.Referencia(CategoriaDoPrisma.PortaOuJanela, "", 1, null);
        private static readonly string ComoBox = RegrasDaLeitura.Referencia(TipoDePeca.Box, "", null);

        /// <summary>O pavimento sem os painéis que são box e as peças com eles no fim. Perto de um chuveiro, é box o painel que não
        /// separa dois ambientes: com ele no lugar, os dois lados ainda se ligam, ou o lado do chuveiro fica sem porta.</summary>
        /// <param name="paineis">As referências, no pavimento, de painel e parede cortina sem "box" no nome.</param>
        public static (PavimentoLido Pavimento, IReadOnlyList<PecaLida> Pecas) Separar(PavimentoLido pavimento,
            IReadOnlyCollection<string> paineis, IReadOnlyList<PecaLida> pecas, CancellationToken cancelar)
        {
            var nomes = new HashSet<string>(paineis);
            List<Prisma> portasEJanelas = pavimento.Da(CategoriaDoPrisma.PortaOuJanela).ToList();
            List<Prisma> vidros = portasEJanelas.Where(e => nomes.Contains(e.Referencia)).ToList();
            var portas = new HashSet<Prisma>(portasEJanelas.Except(vidros)
                .Where(e => Medida.SemRuido(e.FundoMm - pavimento.NivelMm) < PisoDaPortaMm));
            IReadOnlyList<Prisma> barreiras = MalhaDePlanta.BarreirasDe(pavimento);
            var deBox = new HashSet<Prisma>();
            foreach (RegiaoEmPlanta chuveiro in pecas.Where(p => p.Tipo == TipoDePeca.Chuveiro).Select(p => p.Corpo))
            {
                List<Prisma> perto = vidros.Where(v => AteOChuveiro(v.Regiao, chuveiro) <= AteOChuveiroMm).ToList();
                Ponto centro = MeioEFace(chuveiro).Meio;
                MalhaDePlanta malha = perto.Count == 0 ? null
                    : MalhaDePlanta.EmVolta(new[] { centro }, MeiaMalhaMm, barreiras, portas.Contains, cancelar).FirstOrDefault();
                if (malha == null) continue;
                RegiaoDaMalha doChuveiro = malha.Em(centro);
                // Na borda da malha, a porta pode estar logo adiante.
                bool semPorta = doChuveiro != null && !doChuveiro.ChegaABorda && !doChuveiro.EncostaEmPorta;
                deBox.UnionWith(perto.Where(v =>
                {
                    var (meio, paraFora, daFaceMm) = MeioEFace(v.Regiao);
                    RegiaoDaMalha umLado = malha.Em(Somar(meio, paraFora, daFaceMm + AlemDaFaceMm));
                    RegiaoDaMalha outroLado = malha.Em(Somar(meio, paraFora, -daFaceMm - AlemDaFaceMm));
                    return umLado != null && umLado == outroLado || semPorta && (umLado == doChuveiro || outroLado == doChuveiro);
                }));
            }
            if (deBox.Count == 0) return (pavimento, pecas);
            List<Prisma> semBox = pavimento.Elementos.Where(e => !deBox.Contains(e)).ToList();
            return (new PavimentoLido(pavimento.NivelMm, pavimento.NivelAcimaMm, semBox),
                pecas.Concat(vidros.Where(deBox.Contains).Select(Box)).ToList().AsReadOnly());
        }

        /// <summary>A peça tem o nome que os avisos mostram: "Porta ou janela 41 (ARQ)" passa a "Vidro de box 41 (ARQ)".</summary>
        private static PecaLida Box(Prisma vidro) => new PecaLida(TipoDePeca.Box, vidro.Regiao, vidro.FundoMm, vidro.TopoMm,
            vidro.Referencia.StartsWith(ComoJanela, StringComparison.Ordinal)
                ? ComoBox + vidro.Referencia.Substring(ComoJanela.Length) : vidro.Referencia);

        private static double AteOChuveiro(RegiaoEmPlanta vidro, RegiaoEmPlanta chuveiro) =>
            Medida.SemRuido(vidro.Lados.Min(lado => chuveiro.DistanciaMm(lado.De, lado.Ate)));

        /// <summary>O meio do menor retângulo em volta da região, para onde olha a face maior dele e a que distância do meio ela
        /// fica.</summary>
        private static (Ponto Meio, Ponto ParaFora, double DaFaceMm) MeioEFace(RegiaoEmPlanta regiao)
        {
            IReadOnlyList<Ponto> cantos = ContornosEmPlanta.MenorRetangulo(new[] { regiao.Contorno }).Contorno;
            Ponto espessura = new[] { Vetor(cantos[0], cantos[1]), Vetor(cantos[1], cantos[2]) }
                .OrderBy(lado => Medida.SemRuido(Dot(lado, lado))).First();
            return (Somar(cantos[0], Vetor(cantos[0], cantos[2]), 0.5), Unitario(espessura).Value,
                Math.Sqrt(Dot(espessura, espessura)) / 2);
        }
    }
}
