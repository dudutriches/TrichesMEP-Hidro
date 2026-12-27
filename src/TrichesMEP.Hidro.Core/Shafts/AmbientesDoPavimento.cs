using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Os ambientes em volta dos aparelhos do pavimento, separados por parede, pilar, porta e janela, e os vãos que a
    /// arquitetura fechou entre eles.</summary>
    public sealed class AmbientesDoPavimento
    {
        /// <summary>Em cima de barreira, na face dela ou longe dos aparelhos.</summary>
        public const int Nenhum = 0;
        /// <summary>O que se liga ao lado de fora do prédio, como a varanda aberta. Daí em diante, cada número é um ambiente ou um
        /// vão.</summary>
        public const int Fora = 1;

        internal const double AlemDosAparelhosMm = 20000;
        private const double AmbienteDonoMm2 = 500000;
        private const double DaBarreiraMm = 20; // o ponto do aparelho guarda esta distância
        private const double PassoNoCorpoMm = 5, AteORegiaoMm = 400;

        private readonly IReadOnlyList<Prisma> _barreiras;
        private readonly IReadOnlyList<MalhaDePlanta> _malhas;
        private readonly Dictionary<RegiaoDaMalha, int> _numeros = new Dictionary<RegiaoDaMalha, int>();
        private readonly HashSet<RegiaoDaMalha> _doVao = new HashSet<RegiaoDaMalha>();

        /// <param name="perto">Os pontos dos aparelhos. Só até 20 m deles há ambiente.</param>
        public AmbientesDoPavimento(PavimentoLido pavimento, IReadOnlyList<Ponto> perto, CancellationToken cancelar)
        {
            if (pavimento == null) throw new ArgumentNullException(nameof(pavimento));
            if (perto == null) throw new ArgumentNullException(nameof(perto));
            if (!perto.All(Medida.Finito)) throw new ArgumentException("O ponto do aparelho precisa ser finito.", nameof(perto));
            _barreiras = MalhaDePlanta.BarreirasDe(pavimento);
            _malhas = MalhaDePlanta.EmVolta(perto, AlemDosAparelhosMm, _barreiras,
                e => e.Categoria == CategoriaDoPrisma.PortaOuJanela, cancelar);
            // Primeiro todos os vãos: um não é dono do outro.
            var vaos = new List<(MedidaDoVao Medida, int Numero)>();
            int JaMedido(Ponto ponto) => vaos.FindIndex(v => v.Medida.Contem(ponto));
            int ultimo = Fora;
            foreach (MalhaDePlanta malha in _malhas)
                foreach (RegiaoDaMalha regiao in malha.Regioes)
                {
                    cancelar.ThrowIfCancellationRequested();
                    _numeros[regiao] = regiao.ChegaABorda ? Fora : ++ultimo;
                    if (!MedidaDoVao.PodeSerVao(regiao)) continue;
                    // Torta em relação à malha, a fresta sai partida em várias regiões. A que tem o meio num vão já medido é dele, sem
                    // medir de novo. Entre paredes fora do paralelo, nem todas têm, e aí decide o meio do retângulo dela.
                    Ponto meio = malha.Meio(regiao);
                    int vao = JaMedido(meio);
                    if (vao < 0)
                    {
                        MedidaDoVao medida = MedidaDoVao.De(malha, regiao, meio);
                        if (medida == null) continue;
                        vao = JaMedido(medida.Lugar.Centro);
                        if (vao < 0) { vao = vaos.Count; vaos.Add((medida, ultimo)); }
                    }
                    _numeros[regiao] = vaos[vao].Numero;
                    _doVao.Add(regiao);
                }
            int Ambiente(RegiaoDaMalha regiao) => _doVao.Contains(regiao) ? Nenhum : _numeros[regiao];
            int QueVe(RegiaoDaMalha regiao) => regiao.ChegaABorda || regiao.AreaMm2 > AmbienteDonoMm2 ? Ambiente(regiao) : Nenhum;
            List<VaoFechado> fechados = vaos.Select(v =>
            {
                cancelar.ThrowIfCancellationRequested();
                return v.Medida.ComDonos(QueVe);
            }).ToList();
            Vaos = fechados.Concat(_malhas.SelectMany(malha =>
                BlocoDeParede.Achar(pavimento, malha, fechados, Ambiente, QueVe, cancelar))).ToList().AsReadOnly();
        }

        /// <summary>Os espaços cercados e, depois deles, os blocos de parede.</summary>
        public IReadOnlyList<VaoFechado> Vaos { get; }

        /// <summary>O número do ambiente ou do vão em que o ponto está, <see cref="Fora"/> ou <see cref="Nenhum"/>.</summary>
        public int De(Ponto ponto)
        {
            RegiaoDaMalha regiao = Em(ponto);
            return regiao == null ? Nenhum : _numeros[regiao];
        }

        /// <summary>O lugar de onde contar as distâncias do aparelho, a 20 mm ou mais das barreiras, e o ambiente dele. O corpo pode
        /// encostar na parede, entrar nela ou atravessar um vão: o ponto que não serve anda por ele até o ambiente do centro. Sem
        /// lugar no corpo, vale o mais próximo em volta do ponto; sem nenhum a até 400 mm, <see cref="Nenhum"/>.</summary>
        /// <param name="centro">O meio do corpo; no clique, o próprio ponto.</param>
        public (int Ambiente, Ponto Ponto) MaisProximo(Ponto ponto, Ponto centro)
        {
            RegiaoDaMalha doCentro = Em(centro);
            if (doCentro != null && _doVao.Contains(doCentro)) doCentro = null;
            bool Serve(Ponto lugar)
            {
                RegiaoDaMalha regiao = Livre(lugar);
                return regiao != null && (doCentro == null || regiao == doCentro);
            }
            // Em volta, o ambiente vem antes do lado de fora, mesmo mais longe.
            Ponto? achado = NoCorpo(ponto, centro, Serve) ??
                LugaresEmVolta(ponto).Where(Serve).OrderBy(lugar => Livre(lugar).ChegaABorda).Cast<Ponto?>().FirstOrDefault();
            return achado.HasValue ? (_numeros[Livre(achado.Value)], achado.Value) : (Nenhum, ponto);
        }

        /// <summary>O primeiro lugar que serve, do ponto ao centro e, além dele, até a mesma distância do outro lado.</summary>
        private static Ponto? NoCorpo(Ponto ponto, Ponto centro, Func<Ponto, bool> serve)
        {
            if (serve(ponto)) return ponto;
            Ponto? paraOCentro = Unitario(Vetor(ponto, centro));
            if (!paraOCentro.HasValue) return null;
            Ponto A(double doPontoMm) => Somar(ponto, paraOCentro.Value, doPontoMm);
            double fimMm = 2 * Medida.Horizontal(ponto, centro);
            for (double naoServeMm = 0; naoServeMm < fimMm; naoServeMm += PassoNoCorpoMm)
            {
                double serveMm = Math.Min(naoServeMm + PassoNoCorpoMm, fimMm);
                if (!serve(A(serveMm))) continue;
                while (serveMm - naoServeMm > Medida.Epsilon)
                {
                    double meioMm = (naoServeMm + serveMm) / 2;
                    if (serve(A(meioMm))) serveMm = meioMm; else naoServeMm = meioMm;
                }
                return A(serveMm);
            }
            return null;
        }

        /// <summary>Do mais perto ao mais longe, os lugares a 20 mm das barreiras em que o mais próximo pode estar: em frente a uma
        /// face, em volta de uma quina e no canto entre duas faces.</summary>
        private IEnumerable<Ponto> LugaresEmVolta(Ponto ponto)
        {
            const double alcanceMm = AteORegiaoMm + DaBarreiraMm;
            var lugares = new List<Ponto>();
            var linhas = new List<(Ponto Em, Ponto Direcao)>();
            foreach (var (de, ate) in _barreiras.Where(b => b.Regiao.Cobre(ponto, alcanceMm + Medida.Epsilon))
                .SelectMany(b => b.Regiao.Lados))
            {
                Ponto? daQuina = Unitario(Vetor(de, ponto)), direcao = Unitario(Vetor(de, ate));
                if (daQuina.HasValue) lugares.Add(Somar(de, daQuina.Value, DaBarreiraMm));
                if (!direcao.HasValue) continue;
                foreach (Ponto paraOLado in new[] { LocalDeShaft.Frente(direcao.Value), ContornosEmPlanta.Perpendicular(direcao.Value) })
                {
                    lugares.Add(Somar(Projetar(ponto, de, ate), paraOLado, DaBarreiraMm));
                    linhas.Add((Somar(de, paraOLado, DaBarreiraMm), direcao.Value));
                }
            }
            for (int i = 0; i < linhas.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    double seno = Cross(linhas[i].Direcao, linhas[j].Direcao);
                    if (Medida.SemRuido(seno) == 0) continue;
                    double ateACruzadaMm = Cross(Vetor(linhas[i].Em, linhas[j].Em), linhas[j].Direcao) / seno;
                    lugares.Add(Somar(linhas[i].Em, linhas[i].Direcao, ateACruzadaMm));
                }
            return lugares.Select(lugar => (Lugar: lugar, Mm: Medida.SemRuido(Medida.Horizontal(ponto, lugar))))
                .Where(l => l.Mm <= alcanceMm).OrderBy(l => l.Mm).Select(l => l.Lugar);
        }

        /// <summary>A região do lugar fora de vão e a 20 mm ou mais de toda barreira, medidos no contorno; nula nos outros.</summary>
        private RegiaoDaMalha Livre(Ponto lugar)
        {
            if (_barreiras.Any(b => b.Regiao.Cobre(lugar, DaBarreiraMm - Medida.Epsilon))) return null;
            RegiaoDaMalha regiao = _malhas.Select(m => m.Perto(lugar)).FirstOrDefault(r => r != null);
            return regiao == null || _doVao.Contains(regiao) ? null : regiao;
        }

        private RegiaoDaMalha Em(Ponto ponto) => _malhas.Select(m => m.Em(ponto)).FirstOrDefault(r => r != null);
    }
}
