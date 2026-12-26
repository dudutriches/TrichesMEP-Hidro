using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;
using static TrichesMEP.Hidro.Core.Shafts.ContornosEmPlanta;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O shaft que a arquitetura desenha cheio: uma parede curta e grossa, com uma ponta solta, encostada na de trás ou no
    /// fim de uma mais fina. A frente, a ponta e as costas saem dos contornos; a malha só diz de quem é a frente.</summary>
    internal sealed class BlocoDeParede
    {
        private const double ComprimentoMinimoMm = 400, ComprimentoMaximoMm = 1200;
        private const double ParteDoRetangulo = 0.75; // a ponta pode ser em meia-esquadria
        private const double EntreAmostrasMm = 50, DaFaceMm = 20, PassoMm = 10;
        private const double AtravesDaParedeFinaMm = 80; // o revestimento e o vidro não tapam a frente
        private const double FrestaNasCostasMm = 100; // por ela, o DN 100 não passa
        private const double AlemDaPontaMm = 70, FundoDaPontaMm = 80;
        private const double ContatoMm = GeradorDeCandidatos.RecuoDeContatoMm + Medida.Epsilon; // a 1 mm, inclusive, ainda é parede

        private readonly MalhaDePlanta _malha;
        private readonly Func<RegiaoDaMalha, int> _ambiente;
        private readonly IReadOnlyList<LocalDeShaft> _lados;
        // Só o que as amostras alcançam. A própria parede vem junto e não pesa: elas e os raios ficam do lado de fora dela. A porta e a
        // janela tapam a frente e a ponta, mas não servem de encosto.
        private readonly IReadOnlyList<RegiaoEmPlanta> _barreiras, _encostos, _paredesFinas, _vaos;

        private BlocoDeParede(MalhaDePlanta malha, IReadOnlyList<LocalDeShaft> lados, IReadOnlyList<RegiaoEmPlanta> vaos,
            Func<RegiaoDaMalha, int> ambiente)
        {
            _malha = malha; _lados = lados; _vaos = vaos; _ambiente = ambiente;
            Ponto[] alcance = lados[0].Recuado(-FrestaNasCostasMm - 2 * ContatoMm, -FrestaNasCostasMm - 2 * ContatoMm);
            ILookup<bool, Prisma> perto =
                malha.Barreiras.Where(b => b.Regiao.Sobrepoe(alcance)).ToLookup(GeradorDeCandidatos.EhParedeFina);
            _paredesFinas = perto[true].Select(b => b.Regiao).ToList();
            _barreiras = perto[false].Select(b => b.Regiao).ToList();
            _encostos = perto[false].Where(b => b.Categoria != CategoriaDoPrisma.PortaOuJanela).Select(b => b.Regiao).ToList();
        }

        /// <summary>Os blocos do pavimento, na ordem das referências.</summary>
        /// <param name="vaos">Os vãos fechados dele.</param>
        /// <param name="ambiente">O número do ambiente da região; na de um vão, <see cref="AmbientesDoPavimento.Nenhum"/>.</param>
        /// <param name="queVe">O mesmo, só para as regiões que contam nas vistas.</param>
        internal static IEnumerable<VaoFechado> Achar(PavimentoLido pavimento, MalhaDePlanta malha, IReadOnlyList<VaoFechado> vaos,
            Func<RegiaoDaMalha, int> ambiente, Func<RegiaoDaMalha, int> queVe, CancellationToken cancelar)
        {
            List<RegiaoEmPlanta> comTubo = vaos.Where(v => v.Lugar.Dimensoes.ProfundidadeMm >= TuboPedido.ExternoDoDn100Mm)
                .Select(v => new RegiaoEmPlanta(v.Lugar.Retangulo)).ToList();
            foreach (Prisma parede in malha.Barreiras.Intersect(pavimento.Apoios).Where(e => e.Categoria == CategoriaDoPrisma.ParedeLeve))
            {
                cancelar.ThrowIfCancellationRequested();
                IReadOnlyList<LocalDeShaft> lados = Lados(parede);
                // O revestimento do pilar tem as medidas de um bloco, e ali não passa tubo.
                bool naEstrutura = lados != null && malha.Barreiras.Any(b => b.Regiao.Cobre(lados[0].Centro, Medida.Epsilon) &&
                    (b.Categoria == CategoriaDoPrisma.Pilar || b.Categoria == CategoriaDoPrisma.ParedeEstrutural));
                VaoFechado bloco = lados == null || naEstrutura ? null
                    : new BlocoDeParede(malha, lados, comTubo, ambiente).ComDonos(queVe);
                if (bloco != null) yield return bloco;
            }
        }

        /// <summary>O retângulo da parede na direção da face mais comprida, de frente para cada lado: primeiro o dessa face, que é a
        /// primeira, do começo do contorno em sentido anti-horário, entre as que empatam a 1 mm. Nulo quando ele não tem as medidas
        /// de um bloco.</summary>
        private static IReadOnlyList<LocalDeShaft> Lados(Prisma parede)
        {
            List<Ponto> contorno = parede.Regiao.Contorno.ToList();
            List<FaceDeApoio> faces = FaceDeApoio.De(parede).ToList();
            double maiorMm = faces.Max(f => f.ComprimentoMm);
            int sentido = AreaComSinalMm2(contorno) < 0 ? -1 : 1; // o contorno pode vir nos dois
            int Ordem(FaceDeApoio face) => (sentido * contorno.IndexOf(face.Inicio) + contorno.Count) % contorno.Count;
            Ponto direcao = faces.Where(f => Medida.SemRuido(maiorMm - f.ComprimentoMm) <= MedidaDoVao.EmpateDasFacesMm)
                .OrderBy(Ordem).First().Direcao;
            var aoLongo = Extensao(contorno, direcao);
            var atravessado = Extensao(contorno, Perpendicular(direcao));
            double comprimentoMm = Medida.SemRuido(TamanhoMm(aoLongo)), espessuraMm = Medida.SemRuido(TamanhoMm(atravessado));
            double areaMm2 = Medida.SemRuido(comprimentoMm * espessuraMm);
            double ocupadaMm2 = AreaMm2(contorno) - parede.Regiao.Furos.Sum(AreaMm2);
            if (comprimentoMm < ComprimentoMinimoMm || comprimentoMm > ComprimentoMaximoMm || espessuraMm < TuboPedido.ExternoDoDn100Mm ||
                areaMm2 > MedidaDoVao.AreaMaximaMm2 || Medida.SemRuido(ocupadaMm2 / areaMm2) < ParteDoRetangulo) return null;

            IReadOnlyList<Ponto> cantos = Retangulo(direcao, aoLongo, atravessado).Contorno;
            Ponto centro = Somar(cantos[0], Vetor(cantos[0], cantos[2]), 0.5);
            var dimensoes = new DimensoesDoShaft(comprimentoMm, espessuraMm);
            return new[] { direcao, new Ponto(-direcao.X, -direcao.Y, 0) }
                .Select(d => new LocalDeShaft(centro, d, dimensoes, parede.Referencia, face: -1, doUsuario: false)).ToList();
        }

        /// <summary>Nulo quando nenhum lado serve.</summary>
        private VaoFechado ComDonos(Func<RegiaoDaMalha, int> queVe)
        {
            var queServem = _lados.Select(lado => (Lugar: lado, Dono: DonoPor(lado)))
                .Where(l => l.Dono != AmbientesDoPavimento.Nenhum).ToList();
            if (queServem.Count == 0) return null;
            List<int> donos = queServem.Select(l => l.Dono).Distinct().ToList();
            var raios = MedidaDoVao.Raios(_malha.Barreiras, _lados[0], dentroMm: 0, noVao: _ => false)
                .Select(r => (r.ParaFora, r.ParedeMm, r.TrechoMm, Adiante: Adiante(r.Saida, r.ParaFora))).Where(r => r.Adiante != null);
            // O dono vê em qualquer tamanho de ambiente, e sem parede no meio, também atrás de um revestimento.
            List<VistaDoVao> vistas = MedidaDoVao.Vistas(raios, r => donos.Contains(_ambiente(r)) ? _ambiente(r) : queVe(r));
            IEnumerable<VistaDoVao> dosDonos = donos.Select(d =>
                new VistaDoVao(d, 0, vistas.Where(v => v.Ambiente == d).Sum(v => v.TrechoMm)));
            return new VaoFechado(queServem[0].Lugar, donos, dosDonos.Concat(vistas.Where(v => !donos.Contains(v.Ambiente))).ToList(),
                cheio: true);
        }

        /// <summary>O ambiente da frente deste lado. <see cref="AmbientesDoPavimento.Nenhum"/> quando ela se divide, quando nenhuma
        /// ponta está solta ou quando não há parede às costas nem na linha do bloco.</summary>
        private int DonoPor(LocalDeShaft lado)
        {
            double comprimentoMm = lado.Dimensoes.LarguraMm, espessuraMm = lado.Dimensoes.ProfundidadeMm;
            Ponto paraFora = LocalDeShaft.Frente(lado.Direcao);
            Ponto Em(double doMeioMm, double atrasDaFrenteMm) =>
                Somar(Somar(lado.Centro, lado.Direcao, doMeioMm), paraFora, espessuraMm / 2 - atrasDaFrenteMm);
            int quantas = (int)(comprimentoMm / EntreAmostrasMm);
            List<double> amostras = Enumerable.Range(0, quantas).Select(i => ((i + 0.5) / quantas - 0.5) * comprimentoMm).ToList();
            bool Bastam(int achadas) => 3 * achadas >= 2 * quantas;

            bool TemEncosto(double doMeioMm)
            {
                for (double mm = DaFaceMm; mm <= FrestaNasCostasMm; mm += PassoMm)
                    if (Toca(_encostos, Em(doMeioMm, espessuraMm + mm))) return true;
                return false;
            }
            bool encostado = Bastam(amostras.Count(TemEncosto));
            bool PontaServe(double doMeioMm) => new[] { DaFaceMm, FundoDaPontaMm }.Select(mm => Em(doMeioMm, mm))
                    .All(ponto => Livre(ponto) && !_vaos.Any(v => v.Cobre(ponto, Medida.Epsilon))) &&
                (encostado || !Livre(Em(doMeioMm, espessuraMm - DaFaceMm)));
            double daPontaMm = comprimentoMm / 2 + AlemDaPontaMm;
            if (!PontaServe(-daPontaMm) && !PontaServe(daPontaMm)) return AmbientesDoPavimento.Nenhum;

            return amostras.Select(doMeioMm => AFrente(Em(doMeioMm, -DaFaceMm), paraFora)).GroupBy(ambiente => ambiente)
                .Where(doMesmo => Bastam(doMesmo.Count())).Select(doMesmo => doMesmo.Key)
                .DefaultIfEmpty(AmbientesDoPavimento.Nenhum).First();
        }

        /// <summary>O ambiente adiante deste ponto, a 20 mm da frente. A parede fina que acaba antes de 80 mm não o tapa; a barreira,
        /// sim.</summary>
        private int AFrente(Ponto ponto, Ponto paraFora)
        {
            for (double mm = DaFaceMm; mm < AtravesDaParedeFinaMm && Livre(ponto) && Toca(_paredesFinas, ponto); mm += PassoMm)
                ponto = Somar(ponto, paraFora, PassoMm);
            RegiaoDaMalha regiao = Livre(ponto) && !Toca(_paredesFinas, ponto) ? _malha.Perto(ponto) : null;
            return regiao == null ? AmbientesDoPavimento.Nenhum : _ambiente(regiao);
        }

        /// <summary>A região em que o raio sai. Na malha, a ponta da parede cresce, e a célula livre pode estar além dela.</summary>
        private RegiaoDaMalha Adiante(Ponto saida, Ponto paraFora)
        {
            Ponto alem = Somar(saida, paraFora, AlemDaPontaMm + Medida.Epsilon); // a face a 70 mm, inclusive, fica no caminho
            return _malha.Perto(saida) ??
                (_malha.Barreiras.Any(b => b.Regiao.Cruzamentos(saida, alem).Any()) ? null : _malha.Perto(alem));
        }

        private bool Livre(Ponto ponto) => !Toca(_barreiras, ponto);

        private static bool Toca(IReadOnlyList<RegiaoEmPlanta> regioes, Ponto ponto) => regioes.Any(r => r.Cobre(ponto, ContatoMm));
    }
}
