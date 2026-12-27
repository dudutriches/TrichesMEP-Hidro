using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;
using static TrichesMEP.Hidro.Core.Shafts.ContornosEmPlanta;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Espaço que a arquitetura cercou de parede ou pilar, do tamanho de um shaft, ou o bloco de parede que ela desenhou no
    /// lugar dele. Se ele é shaft, duto ou sobra, o modelo não diz.</summary>
    public sealed class VaoFechado
    {
        public VaoFechado(LocalDeShaft lugar, IReadOnlyList<int> donos, IReadOnlyList<VistaDoVao> vistas, bool cheio)
        {
            Lugar = lugar ?? throw new ArgumentNullException(nameof(lugar));
            Donos = (donos ?? throw new ArgumentNullException(nameof(donos))).ToList().AsReadOnly(); Cheio = cheio;
            Vistas = (vistas ?? throw new ArgumentNullException(nameof(vistas))).ToList().AsReadOnly();
        }

        /// <summary>O retângulo do vão, com a largura no lado maior e a barreira às costas como apoio; no bloco, a própria parede.
        /// Olha para um dono, quando algum fica de um dos lados maiores.</summary>
        public LocalDeShaft Lugar { get; }
        /// <summary>Os ambientes que o veem pela parede mais fina, com os números de <see cref="AmbientesDoPavimento"/>: nenhum, um
        /// ou, no empate, os que empatam. No bloco, os que ficam na frente dele.</summary>
        public IReadOnlyList<int> Donos { get; }
        /// <summary>Uma por ambiente que o vê, com as dos donos primeiro, na ordem deles.</summary>
        public IReadOnlyList<VistaDoVao> Vistas { get; }
        /// <summary>É um bloco de parede, sem espaço dentro.</summary>
        public bool Cheio { get; }
    }

    /// <summary>O que um ambiente vê de um vão através da parede.</summary>
    public sealed class VistaDoVao
    {
        public VistaDoVao(int ambiente, double paredeMm, double trechoMm)
        {
            Ambiente = ambiente; ParedeMm = paredeMm; TrechoMm = trechoMm;
        }

        /// <summary>O número em <see cref="AmbientesDoPavimento"/>, <see cref="AmbientesDoPavimento.Fora"/> inclusive.</summary>
        public int Ambiente { get; }
        /// <summary>Entre os dois; onde a espessura muda, a mediana. Zero para o dono de um bloco.</summary>
        public double ParedeMm { get; }
        /// <summary>A soma do que ele vê em cada lado do vão.</summary>
        public double TrechoMm { get; }
    }

    /// <summary>Um espaço cercado, com o retângulo dele medido nos contornos das barreiras.</summary>
    internal sealed class MedidaDoVao
    {
        private const double AreaNaMalhaMm2 = 700000; // a célula erra a borda, e quem decide é o retângulo
        internal const double AreaMaximaMm2 = 600000, EmpateDasFacesMm = 1;
        internal const double AreaMinimaMm2 = 12000, LadoMaximoMm = 2000;
        private const double AlcanceMm = AreaMaximaMm2 / MalhaDePlanta.CelulaMm; // mais comprido, nem com uma célula de largura
        private static readonly double AteAFaceMm = Math.Sqrt(AreaMaximaMm2); // mais longe do meio, o vão passaria da área
        private const double DoMeioAoRaioDoLado = 0.8; // os três raios de um lado ficam a −0,4, 0 e +0,4 da outra medida
        private const double DentroDoVaoMm = 1; // de onde o raio parte, para contar a face em que ele entra
        // Os raios fogem da medida redonda, em décimos de milímetro também: rente a uma face, o ruído é que diria se batem nela.
        private const double ForaDoRedondoMm = 2.17 * Tolerancia;
        private const double EntreRaiosMm = 50;
        private const double ParedeMaximaMm = 400, EntreCamadasMm = MalhaDePlanta.CelulaMm; // ali não cabe ambiente
        private const double EmpateNaParedeMm = 20;

        private readonly MalhaDePlanta _malha;
        private readonly RegiaoDaMalha _regiao;
        private readonly IReadOnlyList<LocalDeShaft> _sentidos;
        private readonly RegiaoEmPlanta _retangulo;

        private MedidaDoVao(MalhaDePlanta malha, RegiaoDaMalha regiao, IReadOnlyList<LocalDeShaft> sentidos)
        {
            _malha = malha; _regiao = regiao; _sentidos = sentidos;
            _retangulo = new RegiaoEmPlanta(Lugar.Retangulo);
        }

        /// <summary>O retângulo, com a frente para onde ele olha quando nenhum dono decide.</summary>
        internal LocalDeShaft Lugar => _sentidos[0];

        internal bool Contem(Ponto ponto) => _retangulo.Cobre(ponto, EmpateDasFacesMm);

        internal static bool PodeSerVao(RegiaoDaMalha regiao) =>
            !regiao.ChegaABorda && !regiao.EncostaEmPorta && regiao.AreaMm2 <= AreaNaMalhaMm2;

        /// <summary>Nula quando o retângulo não tem a área de um vão ou não está cercado.</summary>
        /// <param name="meio">O da região.</param>
        internal static MedidaDoVao De(MalhaDePlanta malha, RegiaoDaMalha regiao, Ponto meio)
        {
            bool NaBarreira(Ponto ponto) => malha.Barreiras.Any(b => b.Regiao.Cobre(ponto, DentroDoVaoMm));
            List<Ponto> celulas = regiao.Celulas.Select(malha.Centro).ToList();
            // Num vão em L, o meio pode cair fora dele.
            if (NaBarreira(meio)) meio = celulas.OrderBy(c => Medida.SemRuido(Medida.Horizontal(meio, c))).First();
            LocalDeShaft primeiro = Medir(malha.Barreiras, meio, celulas)?[0];
            if (primeiro == null || NaBarreira(primeiro.Centro)) return null;
            // De novo a partir do meio do retângulo: o das células erra alguns milímetros, que no vão quadrado escolheriam a direção.
            IReadOnlyList<LocalDeShaft> sentidos =
                Medir(malha.Barreiras, primeiro.Centro, celulas.Concat(primeiro.Retangulo).ToList());
            if (sentidos == null) return null;

            LocalDeShaft lugar = sentidos[0];
            double areaMm2 = Medida.SemRuido(lugar.Dimensoes.LarguraMm * lugar.Dimensoes.ProfundidadeMm);
            if (areaMm2 < AreaMinimaMm2 || areaMm2 > AreaMaximaMm2 || lugar.Dimensoes.LarguraMm > LadoMaximoMm) return null;
            // Na fresta aberta, as células podem se soltar das do ambiente, e os raios seguem dela até o outro lado dele.
            double ateAPontaMm = lugar.Dimensoes.LarguraMm / 2 - MalhaDePlanta.CelulaMm;
            for (double doMeioMm = -ateAPontaMm; doMeioMm <= ateAPontaMm; doMeioMm += EntreRaiosMm)
            {
                RegiaoDaMalha ali = malha.Perto(Somar(lugar.Centro, lugar.Direcao, doMeioMm));
                if (ali != null && ali != regiao && ali.AreaMm2 > areaMm2) return null;
            }
            return new MedidaDoVao(malha, regiao, sentidos);
        }

        /// <param name="ambiente">O número do ambiente que pode ser dono, <see cref="AmbientesDoPavimento.Fora"/> ou, nas outras
        /// regiões, <see cref="AmbientesDoPavimento.Nenhum"/>.</param>
        internal VaoFechado ComDonos(Func<RegiaoDaMalha, int> ambiente)
        {
            // O vão que não é um retângulo ainda tem espaço livre antes da parede.
            var raios = Raios(_malha.Barreiras, Lugar, DentroDoVaoMm, noVao: ponto => _malha.Perto(ponto) == _regiao)
                .Where(r => r.ParedeMm > 0).Select(r => (r.ParaFora, r.ParedeMm, r.TrechoMm, Adiante: _malha.Perto(r.Saida)))
                .Where(r => r.Adiante != null).ToList();
            List<VistaDoVao> vistas = Vistas(raios, ambiente);
            List<VistaDoVao> dosAmbientes = vistas.Where(v => v.Ambiente != AmbientesDoPavimento.Fora).ToList();
            double maisFinaMm = dosAmbientes.Select(v => v.ParedeMm).DefaultIfEmpty().Min();
            var pelaMaisFina = dosAmbientes.Where(v => Medida.SemRuido(v.ParedeMm - maisFinaMm) <= EmpateNaParedeMm).ToList();
            double maiorTrechoMm = pelaMaisFina.Select(v => v.TrechoMm).DefaultIfEmpty().Max();
            // No empate, é dono quem vê dois terços ou mais do que o outro vê.
            var dosDonos = pelaMaisFina.Where(v => Medida.SemRuido(3 * v.TrechoMm - 2 * maiorTrechoMm) >= 0).ToList();
            List<int> donos = dosDonos.Select(v => v.Ambiente).ToList();
            bool OlhaParaDono(LocalDeShaft lugar) =>
                raios.Any(r => donos.Contains(ambiente(r.Adiante)) && Dot(r.ParaFora, LocalDeShaft.Frente(lugar.Direcao)) > 0.5);
            return new VaoFechado(_sentidos.FirstOrDefault(OlhaParaDono) ?? Lugar, donos,
                dosDonos.Concat(vistas.Except(dosDonos)).ToList(), cheio: false);
        }

        /// <summary>Uma por ambiente, da parede mais fina à mais grossa.</summary>
        internal static List<VistaDoVao> Vistas(
            IEnumerable<(Ponto ParaFora, double ParedeMm, double TrechoMm, RegiaoDaMalha Adiante)> raios,
            Func<RegiaoDaMalha, int> ambiente) => raios.GroupBy(r => ambiente(r.Adiante))
                .Where(g => g.Key != AmbientesDoPavimento.Nenhum).Select(g => new VistaDoVao(g.Key,
                    Medida.SemRuido(g.Select(r => r.ParedeMm).OrderBy(mm => mm).ElementAt(g.Count() / 2)),
                    Medida.SemRuido(g.Sum(r => r.TrechoMm))))
                .OrderBy(v => v.ParedeMm).ThenBy(v => v.Ambiente).ToList();

        /// <summary>O retângulo em volta do meio, até as faces, nos dois sentidos da largura: primeiro o que tem às costas a
        /// barreira de referência menor. Nulo quando falta a face de algum lado.</summary>
        /// <param name="dentro">Pontos do vão. Os raios dos lados não se afastam do meio mais que eles, porque numa fresta o do meio
        /// passa pela parede.</param>
        private static IReadOnlyList<LocalDeShaft> Medir(IReadOnlyList<Prisma> barreiras, Ponto meio, IReadOnlyList<Ponto> dentro)
        {
            List<Prisma> perto = barreiras.Where(b => b.Regiao.Cobre(meio, AteAFaceMm)).ToList();
            if (perto.Count == 0) return null;
            Ponto aoLongo = DirecaoDaFace(perto, meio), atravessado = Perpendicular(aoLongo);
            Ponto[] rumos = { aoLongo, atravessado, Perpendicular(atravessado), LocalDeShaft.Frente(aoLongo) };
            meio = Somar(Somar(meio, aoLongo, ForaDoRedondoMm), atravessado, ForaDoRedondoMm);
            Ponto[] dosLados = rumos.Select(rumo => Somar(meio, rumo, DoMeioAoRaioDoLado *
                Math.Min(Face(barreiras, rumo, meio).Mm, dentro.Max(p => Dot(Vetor(meio, p), rumo))))).ToArray();
            var faces = rumos.Select((rumo, i) => Face(barreiras, rumo, meio, dosLados[(i + 1) % 4], dosLados[(i + 3) % 4])).ToArray();
            if (faces.Any(f => double.IsInfinity(f.Mm))) return null;

            Ponto centro = Somar(Somar(meio, aoLongo, (faces[0].Mm - faces[2].Mm) / 2), atravessado, (faces[1].Mm - faces[3].Mm) / 2);
            double aoLongoMm = Medida.SemRuido(faces[0].Mm + faces[2].Mm), atravessadoMm = Medida.SemRuido(faces[1].Mm + faces[3].Mm);
            var dimensoes = new DimensoesDoShaft(Math.Max(aoLongoMm, atravessadoMm), Math.Min(aoLongoMm, atravessadoMm));
            int maior = atravessadoMm > aoLongoMm ? 1 : 0;
            // As costas ficam à esquerda da direção, que é o rumo seguinte.
            return new[] { maior, maior + 2 }
                .Select(i => new LocalDeShaft(centro, rumos[i], dimensoes, faces[(i + 1) % 4].De, face: -1, doUsuario: false))
                .OrderBy(lugar => lugar.Apoio, StringComparer.Ordinal).ToList();
        }

        /// <summary>A direção da face mais próxima; no empate, a da primeira referência e, nela, da face mais comprida.</summary>
        private static Ponto DirecaoDaFace(IReadOnlyList<Prisma> barreiras, Ponto meio)
        {
            var faces = barreiras.SelectMany(b => b.Regiao.Lados.OrderByDescending(l => Medida.SemRuido(Medida.Horizontal(l.De, l.Ate))))
                .Select(l => (l.De, l.Ate, Mm: Medida.Horizontal(meio, Projetar(meio, l.De, l.Ate)))).ToList();
            double menorMm = faces.Min(f => f.Mm);
            var (de, ate, _) = faces.First(f => Medida.SemRuido(f.Mm - menorMm) <= EmpateDasFacesMm);
            return Unitario(Vetor(de, ate)).Value;
        }

        /// <summary>A distância da primeira face que os raios encontram, infinita quando todos passam, e a referência da barreira
        /// dela; no empate, a primeira.</summary>
        private static (double Mm, string De) Face(IReadOnlyList<Prisma> barreiras, Ponto rumo, params Ponto[] raios)
        {
            Ponto deLado = Perpendicular(rumo);
            var dosRaios = Extensao(raios, deLado);
            // De mil paredes, poucas ficam na frente dos raios, e perguntar isto antes custa bem menos que cruzar cada uma.
            bool NaFrente(Prisma barreira)
            {
                var dela = Extensao(barreira.Regiao.Contorno, deLado);
                return dela.DeMm <= dosRaios.AteMm && dela.AteMm >= dosRaios.DeMm;
            }
            List<(double Mm, string De)> faces = barreiras.Where(NaFrente).Select(b => (AlcanceMm * raios.SelectMany(r =>
                b.Regiao.Cruzamentos(r, Somar(r, rumo, AlcanceMm))).DefaultIfEmpty(double.PositiveInfinity).Min(), b.Referencia)).ToList();
            double menorMm = faces.Select(f => f.Mm).DefaultIfEmpty(double.PositiveInfinity).Min();
            return (menorMm, faces.FirstOrDefault(f => Medida.SemRuido(f.Mm - menorMm) <= EmpateDasFacesMm).De);
        }

        /// <summary>Os raios que saem do lugar: a parede que cada um atravessa, o trecho do lado que é dele e onde ele sai da parede.
        /// Cada lado se divide em partes iguais, de 50 mm ou mais, com um raio no meio de cada uma: contados de uma ponta, eles
        /// mudariam no prédio espelhado. Com mais de 400 mm de parede, o raio não vem.</summary>
        /// <param name="dentroMm">Quanto para dentro do lado cada um parte.</param>
        /// <param name="noVao">O espaço livre antes da parede ainda é do vão neste ponto.</param>
        internal static IEnumerable<(Ponto ParaFora, double ParedeMm, double TrechoMm, Ponto Saida)> Raios(
            IReadOnlyList<Prisma> barreiras, LocalDeShaft lugar, double dentroMm, Func<Ponto, bool> noVao)
        {
            Ponto[] emVolta = lugar.Recuado(-ParedeMaximaMm - EntreCamadasMm, -ParedeMaximaMm - EntreCamadasMm);
            List<RegiaoEmPlanta> paredes = barreiras.Select(b => b.Regiao).Where(r => r.Sobrepoe(emVolta)).ToList();
            IReadOnlyList<Ponto> cantos = lugar.Retangulo;
            for (int i = 0; i < cantos.Count; i++)
            {
                Ponto de = cantos[i], ate = cantos[(i + 1) % cantos.Count];
                Ponto aoLongo = Unitario(Vetor(de, ate)).Value, paraFora = Unitario(Vetor(cantos[(i + 3) % cantos.Count], de)).Value;
                double ladoMm = Medida.SemRuido(Medida.Horizontal(de, ate));
                int partes = Math.Max(1, (int)(ladoMm / EntreRaiosMm));
                for (int parte = 0; parte < partes; parte++)
                {
                    double foraDoRedondoMm = 2 * parte + 1 < partes ? -ForaDoRedondoMm : ForaDoRedondoMm; // para a ponta mais próxima
                    Ponto partida = Somar(Somar(de, aoLongo, (parte + 0.5) / partes * ladoMm + foraDoRedondoMm), paraFora, -dentroMm);
                    var (paredeMm, saidaMm) = Atravessar(paredes, partida, paraFora, noVao);
                    if (Medida.SemRuido(paredeMm) > ParedeMaximaMm) continue;
                    yield return (paraFora, paredeMm, ladoMm / partes, Somar(partida, paraFora, saidaMm));
                }
            }
        }

        /// <summary>Quanto de parede o raio atravessa e a que distância da partida ele sai dela. Zero sem parede na frente.</summary>
        private static (double ParedeMm, double SaidaMm) Atravessar(IReadOnlyList<RegiaoEmPlanta> paredes, Ponto partida, Ponto paraFora,
            Func<Ponto, bool> noVao)
        {
            double paredeMm = 0, saidaMm = 0;
            foreach (var (entraMm, saiMm) in paredes.SelectMany(p => Trechos(p, partida, paraFora)).OrderBy(t => t.EntraMm))
            {
                bool aindaNoVao = paredeMm == 0 && noVao(Somar(partida, paraFora, entraMm - DentroDoVaoMm));
                if (!aindaNoVao && Medida.SemRuido(entraMm - saidaMm) > EntreCamadasMm) break;
                paredeMm += Math.Max(0, saiMm - Math.Max(entraMm, saidaMm));
                saidaMm = Math.Max(saidaMm, saiMm);
            }
            return (paredeMm, saidaMm);
        }

        /// <summary>De onde até onde o raio está dentro da parede.</summary>
        private static IEnumerable<(double EntraMm, double SaiMm)> Trechos(RegiaoEmPlanta parede, Ponto partida, Ponto rumo)
        {
            List<double> cruzaMm = parede.Cruzamentos(partida, Somar(partida, rumo, AlcanceMm)).Select(f => f * AlcanceMm)
                .Append(0).Append(AlcanceMm).OrderBy(mm => mm).ToList();
            // No meio, longe das faces, o ruído não diz de que lado de uma delas o ponto fica.
            return cruzaMm.Zip(cruzaMm.Skip(1), (entraMm, saiMm) => (entraMm, saiMm))
                .Where(t => parede.Contem(Somar(partida, rumo, (t.entraMm + t.saiMm) / 2)));
        }
    }
}
