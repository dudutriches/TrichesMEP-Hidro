using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Rotas de uma partida a qualquer local da grade. A criação percorre a grade uma vez, e <see cref="Ate"/> consulta
    /// cada local. Em cada célula ficam a chegada mais curta e as mais longas que chegam mais altas, com mais sobra ou podendo baixar
    /// mais, porque o caminho curto pode passar sob uma viga e ficar sem queda.</summary>
    public sealed class BuscaDeRotas
    {
        private const double ComprimentoIndistintoMm = 200; // a grade não distingue rotas com esta diferença
        private const double DegrauDaSobraMm = 10;
        private const double RebaixoPorMetroMm = 20; // o que cada metro a mais de rota tem de poupar do forro
        private const int TiradasPorConferencia = 4096;
        private const int ChegadasRecentes = 1024;

        private readonly GradeDeRotas _grade;
        private readonly double _declividadePercentual;
        // Nula na busca que parte do destino.
        private readonly Ponto? _prumada;
        // As saídas da prumada, pela célula em que cada uma acaba.
        private readonly Dictionary<int, PartidaDoTubo> _partidas = new Dictionary<int, PartidaDoTubo>();
        // Pela célula em que ela acaba. Vazio na busca que parte da prumada.
        private readonly Dictionary<int, PontaDaRota> _noDestino;
        private readonly bool[] _ligada;
        // Quanto falta de cada célula aos shafts procurados, em linha reta. Nula na busca que vai à grade inteira.
        private readonly int[] _faltaCentesimos;
        private readonly List<Chegada> _chegadas = new List<Chegada>();
        // As chegadas de uma célula formam uma lista: a última de cada célula e, para cada chegada, a anterior na mesma célula.
        private readonly int[] _ultimaNaCelula;
        private readonly List<int> _anteriorNaCelula = new List<int>();

        private BuscaDeRotas(GradeDeRotas grade, double declividadePercentual, CancellationToken cancelar,
            Dictionary<int, PontaDaRota> noDestino, Ponto? prumada, IReadOnlyList<LocalDeShaft> shafts = null, double ateMm = 0)
        {
            if (!Medida.Positivo(declividadePercentual))
                throw new ArgumentException("A declividade precisa ser positiva.", nameof(declividadePercentual));
            _grade = grade; _declividadePercentual = declividadePercentual; _prumada = prumada; _noDestino = noDestino;
            _ultimaNaCelula = new int[grade.Celulas];
            for (int celula = 0; celula < grade.Celulas; celula++) _ultimaNaCelula[celula] = GradeDeRotas.Fora;

            var comecos = new List<Chegada>();
            if (prumada.HasValue)
            {
                var saidas = new SaidasDaPrumada(grade, prumada.Value);
                foreach (PartidaDoTubo partida in saidas.Todas) _partidas[partida.Celula] = partida;
                PartidaDeslocada = _partidas.Count > 0 && !saidas.TemFolga;
                comecos = Escolher(saidas.Todas.Select(p => p.NaCelula(declividadePercentual)).Where(c => c.SobraMm >= 0).ToList(),
                    cancelar);
                // Toda partida escolhida pode ser o fim de uma rota, a do shaft que fica nela. Sem nenhuma com queda, a mais próxima.
                DaPrumadaAPartidaMm = Chegada.Mm(comecos.Count > 0 ? comecos.Max(c => c.DistanciaCentesimos)
                    : _partidas.Values.Select(p => Chegada.Centesimos(p.DistanciaMm)).DefaultIfEmpty().Min());
            }
            // Contra o escoamento, a cota entra com o sinal trocado: o forro vira o teto da conta, e a laje, o piso.
            foreach (var chegada in noDestino.Where(c => c.Value.AlturaMm >= 0))
                comecos.Add(new Chegada(chegada.Key, GradeDeRotas.Fora, 0, -chegada.Value.EixoMinimoMm, -chegada.Value.EixoMaximoMm,
                    chegada.Value.AlturaMm));
            List<int> celulas = _partidas.Keys.Concat(noDestino.Keys).ToList();
            TemPartida = celulas.Count > 0;
            _ligada = Ligar(celulas);
            if (shafts != null)
                _faltaCentesimos = Enumerable.Range(0, grade.Celulas).Select(grade.Centro).Select(p => Chegada.Centesimos(Math.Max(0,
                    shafts.Min(s => Medida.Horizontal(p, s.Centro) - (s.Dimensoes.LarguraMm + s.Dimensoes.ProfundidadeMm) / 2)))).ToArray();
            Percorrer(comecos, cancelar, shafts == null ? int.MaxValue : Chegada.Centesimos(ateMm));
        }

        /// <summary>Falso quando a prumada fica presa, sem célula a que o tubo chegue por perto, ou quando nenhum destino tem célula
        /// livre.</summary>
        public bool TemPartida { get; }
        /// <summary>Onde a prumada está, falta ao tubo a folga de algo que não deixa altura sobre o forro. No começo da rota, ele
        /// guarda só a distância que a prumada já tem.</summary>
        public bool PartidaDeslocada { get; }
        /// <summary>Pelo caminho, da prumada à célula de onde a rota segue: dali em diante o tubo guarda a folga de tudo. Com mais de
        /// uma, vale a mais distante. Zero na busca do destino.</summary>
        public double DaPrumadaAPartidaMm { get; }
        internal double PassagemGarantidaMm => _grade.PassagemGarantidaMm;
        // Estimativa dos vetores que ficariam vivos para a busca de um par no mesmo nível.
        internal long BytesDosVetores => 5L * _grade.Celulas + 48L * _chegadas.Capacity + 4L * _anteriorNaCelula.Capacity;

        // A busca que parte do destino anda de trás para a frente: o tubo sai do local consultado e escoa até a partida.
        private bool ContraOEscoamento => !_prumada.HasValue;

        /// <summary>Falso para a prumada presa, pela mesma conta da busca.</summary>
        internal static bool PrumadaTemPartida(GradeDeRotas grade, Ponto prumada) => new SaidasDaPrumada(grade, prumada).Todas.Count > 0;

        // A queda não muda a resposta: basta o tubo passar.
        internal static bool DestinoTemPartida(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos) =>
            ChegadasNosDestinos(grade, destinos, declividadePercentual: 0).Count > 0;

        public static BuscaDeRotas DaPrumada(GradeDeRotas grade, Ponto prumada, double declividadePercentual, CancellationToken cancelar)
        {
            if (!Medida.Finito(prumada))
                throw new ArgumentException("A prumada precisa de coordenadas finitas.", nameof(prumada));
            return new BuscaDeRotas(grade, declividadePercentual, cancelar, new Dictionary<int, PontaDaRota>(), prumada);
        }

        /// <summary>Só até estes shafts. A rota mais comprida que <paramref name="ateMm"/> não sai.</summary>
        internal static BuscaDeRotas AteOsShafts(GradeDeRotas grade, PrumadaDeEntrada prumada, IReadOnlyList<LocalDeShaft> shafts,
            double ateMm, CancellationToken cancelar) => new BuscaDeRotas(grade, prumada.DeclividadePercentual, cancelar,
                new Dictionary<int, PontaDaRota>(), prumada.Ponto, shafts, ateMm);

        /// <summary>De trás para a frente, a partir das células de todos os destinos. A rota sai na ordem do escoamento, do
        /// local consultado ao destino.</summary>
        public static BuscaDeRotas DoDestino(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos, double declividadePercentual,
            CancellationToken cancelar) =>
            new BuscaDeRotas(grade, declividadePercentual, cancelar, ChegadasNosDestinos(grade, destinos, declividadePercentual), null);

        /// <summary>A melhor rota até um retângulo com um tubo só, que desce no centro dele.</summary>
        public ResultadoDaBusca Ate(IReadOnlyList<Ponto> retanguloDoShaft)
        {
            var centro = new Ponto(retanguloDoShaft.Average(p => p.X), retanguloDoShaft.Average(p => p.Y), 0);
            return Ate(retanguloDoShaft, centro, new LugaresDoTubo(centro, centro, GradeDeRotas.FolgaDeObstaculoMm));
        }

        /// <summary>A melhor rota até o shaft, com a folga guardada até qualquer lugar do tubo na fila.</summary>
        /// <param name="prumadas">Todas as que descem no shaft.</param>
        internal ResultadoDaBusca Ate(LocalDeShaft shaft, IReadOnlyList<PrumadaDeEntrada> prumadas) =>
            Ate(shaft, prumadas, shaft.Centro);

        internal ResultadoDaBusca Ate(LocalDeShaft shaft, IReadOnlyList<PrumadaDeEntrada> prumadas, Ponto alvoDeDesempate) =>
            Ate(shaft.Retangulo, shaft.Centro, shaft.Lugares(2 * _grade.DoTubo.RaioMm, prumadas), alvoDeDesempate);

        // Sem queda: o tubo chega ao shaft por alguma célula ligada à partida, mas por nenhuma fica acima do forro.
        private ResultadoDaBusca Ate(IReadOnlyList<Ponto> retanguloDoShaft, Ponto centroDoShaft, LugaresDoTubo lugares,
            Ponto? alvo = null)
        {
            var shaft = new RegiaoEmPlanta(retanguloDoShaft);
            PontasNoShaft noShaft = null;
            var viaveis = new List<(int Chegada, PontaDaRota Ponta, double SobraMm, bool InvadeOutraMetade, double AoCentroMm)>();
            var lado = Unitario(Vetor(centroDoShaft, alvo ?? centroDoShaft));
            bool ligada = false;
            var livres = _grade.LivresNa(shaft);
            foreach (int celula in livres)
            {
                // Sem chegada, a ponta só serve para distinguir falta de queda de falta de rota, uma vez por shaft.
                if (!_ligada[celula] || (ligada && _ultimaNaCelula[celula] == GradeDeRotas.Fora)) continue;
                noShaft ??= ContraOEscoamento
                    ? new PontasNoShaft(_grade, shaft, centroDoShaft, lugares, _declividadePercentual)
                    : _grade.PontasEm(shaft, centroDoShaft, lugares, _declividadePercentual, livres.Count);
                PontaDaRota ponta = ContraOEscoamento ? noShaft.Saida(celula) : noShaft.Chegada(celula);
                if (ponta == null) continue;
                ligada = true;
                var ponto = _grade.Centro(celula);
                double aoCentroMm = Medida.Horizontal(ponto, alvo ?? centroDoShaft);
                // Em uma célula a 50 mm do meio, até um tubo de 101,6 mm invade o lado da outra chegada.
                bool invade = lado.HasValue && Dot(Vetor(centroDoShaft, ponto), lado.Value) < _grade.DoTubo.RaioMm - Medida.Epsilon;
                for (int i = _ultimaNaCelula[celula]; i != GradeDeRotas.Fora; i = _anteriorNaCelula[i])
                {
                    // Contra o escoamento, o tubo sai daqui, e os limites da chegada têm o sinal trocado.
                    var (minimoMm, maximoMm) = ContraOEscoamento ? (-_chegadas[i].EixoMm, -_chegadas[i].PisoMm)
                        : (_chegadas[i].PisoMm, _chegadas[i].EixoMm);
                    double alturaMm = Math.Min(ponta.EixoMaximoMm, maximoMm) - Math.Max(ponta.EixoMinimoMm, minimoMm);
                    double sobraMm = Math.Min(Medida.SemRuido(alturaMm), _chegadas[i].SobraMm);
                    if (sobraMm >= 0) viaveis.Add((i, ponta, sobraMm, invade, aoCentroMm));
                }
            }
            if (viaveis.Count == 0) return new ResultadoDaBusca(ligada ? SituacaoDaBusca.SemQueda : SituacaoDaBusca.SemRota, null);

            // Com o forro rebaixado, a sobra diz quanto ele tem de baixar: vale a rota que pede menos, contado o preço do comprimento
            // dela, e, no empate, a mais curta.
            if (_grade.DoTubo.RebaixoDoForroMm > 0)
                viaveis = viaveis.GroupBy(v => DegrauDa(Medida.SemRuido(
                    v.SobraMm - RebaixoPorMetroMm * Chegada.Mm(_chegadas[v.Chegada].DistanciaCentesimos) / 1000)))
                    .OrderByDescending(degrau => degrau.Key).First().ToList();

            int limiteCentesimos = viaveis.Min(v => _chegadas[v.Chegada].DistanciaCentesimos) + Chegada.Centesimos(ComprimentoIndistintoMm);
            var escolhida = viaveis.Where(v => _chegadas[v.Chegada].DistanciaCentesimos <= limiteCentesimos)
                .OrderByDescending(v => DegrauDa(v.SobraMm))
                .ThenBy(v => v.InvadeOutraMetade)
                .ThenBy(v => Medida.SemRuido(v.AoCentroMm))
                .ThenBy(v => v.Chegada).First(); // na ordem da fila: a mais curta e, entre iguais, a de menos curvas
            return new ResultadoDaBusca(SituacaoDaBusca.ComRota, Montar(escolhida.Chegada, escolhida.Ponta));
        }

        private static double DegrauDa(double sobraMm) => Math.Floor(sobraMm / DegrauDaSobraMm);

        // As células livres de cada destino por onde o tubo chega a ele. Na que serve a dois, vale a chegada com mais altura.
        private static Dictionary<int, PontaDaRota> ChegadasNosDestinos(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos,
            double declividadePercentual) => destinos
                .SelectMany(d => grade.LivresNa(d).Select(c => (Celula: c, Ponta: PontaDaRota.NoDestino(grade, c, d, declividadePercentual))))
                .Where(c => c.Ponta != null).GroupBy(c => c.Celula, c => c.Ponta)
                .ToDictionary(c => c.Key, c => c.OrderByDescending(p => p.AlturaMm).First());

        /// <summary>De onde a rota segue. Só fica de fora a célula a que a grade, saindo das escolhidas, leva o tubo tão bem quanto a
        /// saída direta e com até <see cref="ComprimentoIndistintoMm"/> a mais. Com uma parede, uma viga ou um forro alto no caminho,
        /// ela entra. Quando a prumada está deslocada, entra no lugar dela a mais próxima de onde a grade leva até lá, e a folga volta a
        /// valer mais cedo.</summary>
        /// <param name="diretas">As saídas com queda, da mais próxima da prumada à mais distante.</param>
        private List<Chegada> Escolher(List<Chegada> diretas, CancellationToken cancelar)
        {
            var escolhidas = new List<Chegada>();
            List<Chegada> faltam = diretas;
            while (faltam.Count > 0)
            {
                Chegada falta = faltam[0];
                // Uma já escolhida não serve: com as outras na busca, a chegada dela até a que falta foi dispensada. Sem esta
                // trava, a mesma entraria de novo e a volta não acabaria.
                bool LevaAteEla(Chegada direta) => direta.Celula == falta.Celula ||
                    (!escolhidas.Exists(e => e.Celula == direta.Celula) &&
                    SemChegada(new List<Chegada> { falta }, new List<Chegada> { direta }, cancelar).Count == 0);
                escolhidas.Add(PartidaDeslocada ? diretas.Find(LevaAteEla) : falta);
                faltam = SemChegada(diretas, escolhidas, cancelar);
            }
            return escolhidas;
        }

        // As saídas diretas que a grade, partindo das escolhidas, não iguala.
        private List<Chegada> SemChegada(List<Chegada> diretas, List<Chegada> escolhidas, CancellationToken cancelar)
        {
            int indistintoCentesimos = Chegada.Centesimos(ComprimentoIndistintoMm);
            Percorrer(escolhidas, cancelar, diretas.Max(d => d.DistanciaCentesimos) + indistintoCentesimos);
            return diretas.Where(d => !_chegadas.Any(c => c.Celula == d.Celula && c.Dispensa(d) &&
                c.DistanciaCentesimos <= d.DistanciaCentesimos + indistintoCentesimos)).ToList();
        }

        // O teto vale já na entrada do passo, e o piso, ainda na saída.
        private (double PisoMm, double TetoMm) NoPasso(int celula, int vizinha)
        {
            var (minimoMm, maximoMm) = _grade.NoPasso(celula, vizinha);
            return ContraOEscoamento ? (-maximoMm, -minimoMm) : (minimoMm, maximoMm);
        }

        // Células livres que se ligam a algum dos começos, mesmo sem queda.
        private bool[] Ligar(IReadOnlyList<int> comecos)
        {
            var ligada = new bool[_grade.Celulas];
            var pilha = new Stack<int>(comecos);
            foreach (int celula in comecos) ligada[celula] = true;
            while (pilha.Count > 0)
            {
                int celula = pilha.Pop();
                for (int direcao = 0; direcao < GradeDeRotas.Direcoes; direcao++)
                {
                    int vizinha = _grade.Vizinha(celula, direcao);
                    if (vizinha == GradeDeRotas.Fora || ligada[vizinha]) continue;
                    ligada[vizinha] = true;
                    pilha.Push(vizinha);
                }
            }
            return ligada;
        }

        // Do zero: as chegadas da volta anterior saem.
        private void Percorrer(List<Chegada> comecos, CancellationToken cancelar, int ateCentesimos = int.MaxValue)
        {
            foreach (Chegada anterior in _chegadas) _ultimaNaCelula[anterior.Celula] = GradeDeRotas.Fora;
            _chegadas.Clear();
            _anteriorNaCelula.Clear();
            var fila = new FilaDeChegadas();
            var recentes = ateCentesimos == int.MaxValue ? new Chegada[ChegadasRecentes] : null;
            foreach (Chegada comeco in comecos) fila.Entrar(comeco);
            for (int tiradas = 0; fila.Quantidade > 0; tiradas++)
            {
                if (tiradas % TiradasPorConferencia == 0) cancelar.ThrowIfCancellationRequested();
                Chegada chegada = fila.Sair();
                if (chegada.DistanciaCentesimos > ateCentesimos) return;
                if (Superada(chegada)) continue;
                _anteriorNaCelula.Add(_ultimaNaCelula[chegada.Celula]);
                _ultimaNaCelula[chegada.Celula] = _chegadas.Count;
                _chegadas.Add(chegada);
                for (int direcao = 0; direcao < GradeDeRotas.Direcoes; direcao++)
                {
                    int vizinha = _grade.Vizinha(chegada.Celula, direcao);
                    if (vizinha == GradeDeRotas.Fora) continue;
                    int passoCentesimos = GradeDeRotas.PassoCentesimos(direcao);
                    if (_faltaCentesimos != null &&
                        chegada.DistanciaCentesimos + passoCentesimos + _faltaCentesimos[vizinha] > ateCentesimos) continue;
                    var (pisoMm, tetoMm) = NoPasso(chegada.Celula, vizinha);
                    // O tubo não desce no meio do passo: já entra nele na altura que o passo inteiro pede.
                    double naEntradaMm = Math.Min(chegada.EixoMm, tetoMm);
                    double eixoMm = PerfilDaRota.Avancar(naEntradaMm, Chegada.Mm(passoCentesimos), _declividadePercentual, tetoMm);
                    double sobraMm = Math.Min(chegada.SobraMm, Math.Min(naEntradaMm - chegada.PisoMm, eixoMm - pisoMm));
                    var nova = new Chegada(vizinha, _chegadas.Count - 1, chegada.DistanciaCentesimos + passoCentesimos, eixoMm, pisoMm,
                        sobraMm, direcao, chegada.Curvas + GradeDeRotas.CurvasEntre(chegada.Direcao, direcao));
                    // A fila descartaria depois a chegada que não ganha nada: não entra.
                    if (nova.SobraMm >= 0 && !Superada(nova) && !JaEnfileirada(recentes, nova)) fila.Entrar(nova);
                }
            }
        }

        // Sem a tolerância de Dispensa: se outra chegada dispensar a anterior na fila, dispensará esta também.
        // Duas células podem usar o mesmo índice. Nesse caso a fila continua fazendo a comparação completa.
        private static bool JaEnfileirada(Chegada[] recentes, in Chegada nova)
        {
            if (recentes == null) return false;
            ref var antes = ref recentes[nova.Celula % ChegadasRecentes];
            if (antes.Celula == nova.Celula && antes.EixoMm >= nova.EixoMm && antes.SobraMm >= nova.SobraMm &&
                antes.PisoMm <= nova.PisoMm && (antes.DistanciaCentesimos < nova.DistanciaCentesimos ||
                antes.DistanciaCentesimos == nova.DistanciaCentesimos && antes.Curvas <= nova.Curvas)) return true;
            antes = nova;
            return false;
        }

        // As guardadas na célula são mais curtas, ou iguais.
        private bool Superada(in Chegada nova)
        {
            for (int guardada = _ultimaNaCelula[nova.Celula]; guardada != GradeDeRotas.Fora; guardada = _anteriorNaCelula[guardada])
                if (_chegadas[guardada].Dispensa(nova)) return true;
            return false;
        }

        /// <param name="noShaft">O fim da rota da prumada ou o começo da que vai ao destino.</param>
        private Rota Montar(int chegada, PontaDaRota noShaft)
        {
            var cadeia = new List<Chegada>();
            for (int i = chegada; i != GradeDeRotas.Fora; i = _chegadas[i].Anterior) cadeia.Add(_chegadas[i]);
            // Contra o escoamento, a cadeia já vem do shaft ao destino, e a distância de cada chegada é a que falta até ele.
            if (!ContraOEscoamento) cadeia.Reverse();
            int primeira = cadeia[0].Celula, origemCentesimos = ContraOEscoamento ? cadeia[0].DistanciaCentesimos : 0;
            PartidaDoTubo partida = ContraOEscoamento
                ? new PartidaDoTubo(primeira, null, 0, noShaft.EixoMaximoMm, noShaft.EixoMinimoMm,
                    _grade.VigasDa(primeira).Concat(noShaft.Vigas).ToList(), new string[0])
                : _partidas[primeira];
            return MontagemDaRota.Montar(_grade, _prumada, partida, cadeia.Select(c =>
                (c.Celula, Chegada.Mm(Math.Abs(c.DistanciaCentesimos - origemCentesimos)))).ToList(),
                ContraOEscoamento ? _noDestino[cadeia[cadeia.Count - 1].Celula] : noShaft, _declividadePercentual);
        }
    }
}
