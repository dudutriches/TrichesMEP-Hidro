using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Rotas de uma partida a qualquer local da grade. A criação percorre a grade uma vez, e <see cref="Ate"/> consulta
    /// cada local. Em cada célula ficam a chegada mais curta e as mais longas que chegam mais altas ou com mais sobra, porque o
    /// caminho curto pode passar sob uma viga e ficar sem queda.</summary>
    public sealed class BuscaDeRotas
    {
        internal const double GanhoMinimoMm = 10; // de altura ou de sobra, para guardar uma chegada mais longa
        private const double ComprimentoIndistintoMm = 200; // a grade não distingue rotas com esta diferença
        private const double DegrauDaSobraMm = 10;
        private const int TiradasPorConferencia = 4096;

        private readonly GradeDeRotas _grade;
        private readonly double _declividadePercentual;
        // Nula na busca que parte do destino.
        private readonly Ponto? _prumada;
        // Da prumada, pela célula de onde a rota segue.
        private readonly Dictionary<int, PartidaDoTubo> _partidas = new Dictionary<int, PartidaDoTubo>();
        // Pela célula em que ela acaba. Vazio na busca que parte da prumada.
        private readonly Dictionary<int, PontaDaRota> _noDestino;
        private readonly bool[] _ligada;
        private readonly List<Chegada> _chegadas = new List<Chegada>();
        // As chegadas de uma célula formam uma lista: a última de cada célula e, para cada chegada, a anterior na mesma célula.
        private readonly int[] _ultimaNaCelula;
        private readonly List<int> _anteriorNaCelula = new List<int>();

        private BuscaDeRotas(GradeDeRotas grade, double declividadePercentual, CancellationToken cancelar,
            Dictionary<int, PontaDaRota> noDestino, Ponto? prumada)
        {
            if (!Medida.Positivo(declividadePercentual))
                throw new ArgumentException("A declividade precisa ser positiva.", nameof(declividadePercentual));
            _grade = grade; _declividadePercentual = declividadePercentual; _prumada = prumada; _noDestino = noDestino;
            _ultimaNaCelula = new int[grade.Celulas];
            for (int celula = 0; celula < grade.Celulas; celula++) _ultimaNaCelula[celula] = GradeDeRotas.Fora;

            var fila = new FilaDeChegadas();
            if (prumada.HasValue)
            {
                var saidas = new SaidasDaPrumada(grade, prumada.Value);
                foreach (PartidaDoTubo partida in saidas.Escolher(declividadePercentual))
                {
                    _partidas[partida.Celula] = partida;
                    int distanciaCentesimos = Chegada.Centesimos(partida.DistanciaMm);
                    DaPrumadaAPartidaMm = Math.Max(DaPrumadaAPartidaMm, Chegada.Mm(distanciaCentesimos));
                    double eixoMm = partida.EixoNaCelulaMm(declividadePercentual), sobraMm = eixoMm - partida.EixoMinimoMm;
                    if (sobraMm >= 0)
                        fila.Entrar(new Chegada(partida.Celula, GradeDeRotas.Fora, distanciaCentesimos, eixoMm, partida.EixoMinimoMm,
                            sobraMm));
                }
                PartidaDeslocada = _partidas.Count > 0 && !saidas.TemFolga;
            }
            // Contra o escoamento, a cota entra com o sinal trocado: o forro vira o teto da conta, e a laje, o piso.
            foreach (var chegada in noDestino.Where(c => c.Value.AlturaMm >= 0))
                fila.Entrar(new Chegada(chegada.Key, GradeDeRotas.Fora, 0, -chegada.Value.EixoMinimoMm, -chegada.Value.EixoMaximoMm,
                    chegada.Value.AlturaMm));
            List<int> comecos = _partidas.Keys.Concat(noDestino.Keys).ToList();
            TemPartida = comecos.Count > 0;
            _ligada = Ligar(comecos);
            Percorrer(fila, cancelar);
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
            Ate(shaft.Retangulo, shaft.Centro, shaft.Lugares(2 * _grade.DoTubo.RaioMm, prumadas));

        // Sem queda: o tubo chega ao shaft por alguma célula ligada à partida, mas por nenhuma fica acima do forro.
        private ResultadoDaBusca Ate(IReadOnlyList<Ponto> retanguloDoShaft, Ponto centroDoShaft, LugaresDoTubo lugares)
        {
            var shaft = new RegiaoEmPlanta(retanguloDoShaft);
            var noShaft = new PontasNoShaft(_grade, shaft, centroDoShaft, lugares, _declividadePercentual);
            var viaveis = new List<(int Chegada, PontaDaRota Ponta, double SobraMm, double AoCentroMm)>();
            bool ligada = false;
            foreach (int celula in _grade.LivresNa(shaft))
            {
                if (!_ligada[celula]) continue;
                PontaDaRota ponta = ContraOEscoamento ? noShaft.Saida(celula) : noShaft.Chegada(celula);
                if (ponta == null) continue;
                ligada = true;
                double aoCentroMm = Medida.Horizontal(_grade.Centro(celula), centroDoShaft);
                for (int i = _ultimaNaCelula[celula]; i != GradeDeRotas.Fora; i = _anteriorNaCelula[i])
                {
                    // Contra o escoamento, o tubo sai daqui, e o eixo da chegada é o menor com que ele pode sair, de sinal trocado.
                    double minimoMm = Math.Max(ponta.EixoMinimoMm, ContraOEscoamento ? -_chegadas[i].EixoMm : _chegadas[i].PisoMm);
                    double maximoMm = ContraOEscoamento ? ponta.EixoMaximoMm : Math.Min(ponta.EixoMaximoMm, _chegadas[i].EixoMm);
                    double sobraMm = Math.Min(Medida.SemRuido(maximoMm - minimoMm), _chegadas[i].SobraMm);
                    if (sobraMm >= 0) viaveis.Add((i, ponta, sobraMm, aoCentroMm));
                }
            }
            if (viaveis.Count == 0) return new ResultadoDaBusca(ligada ? SituacaoDaBusca.SemQueda : SituacaoDaBusca.SemRota, null);

            int limiteCentesimos = viaveis.Min(v => _chegadas[v.Chegada].DistanciaCentesimos) + Chegada.Centesimos(ComprimentoIndistintoMm);
            var escolhida = viaveis.Where(v => _chegadas[v.Chegada].DistanciaCentesimos <= limiteCentesimos)
                .OrderByDescending(v => Math.Floor(v.SobraMm / DegrauDaSobraMm))
                .ThenBy(v => Medida.SemRuido(v.AoCentroMm))
                .ThenBy(v => _chegadas[v.Chegada].DistanciaCentesimos).First();
            return new ResultadoDaBusca(SituacaoDaBusca.ComRota, Montar(escolhida.Chegada, escolhida.Ponta));
        }

        // As células livres de cada destino por onde o tubo chega a ele. Na que serve a dois, vale a chegada com mais altura.
        private static Dictionary<int, PontaDaRota> ChegadasNosDestinos(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos,
            double declividadePercentual) => destinos
                .SelectMany(d => grade.LivresNa(d).Select(c => (Celula: c, Ponta: PontaDaRota.NoDestino(grade, c, d, declividadePercentual))))
                .Where(c => c.Ponta != null).GroupBy(c => c.Celula, c => c.Ponta)
                .ToDictionary(c => c.Key, c => c.OrderByDescending(p => p.AlturaMm).First());

        // Os limites na célula a que o passo chega. Contra o escoamento, ela fica a montante, uma queda acima da outra.
        private (double PisoMm, double TetoMm) NoPasso(int celula, int vizinha, double quedaMm)
        {
            if (!ContraOEscoamento) return _grade.NoPasso(celula, vizinha, quedaMm);
            var (minimoMm, maximoMm) = _grade.NoPasso(vizinha, celula, quedaMm);
            return (-Math.Min(_grade.EixoMaximoMm(vizinha), maximoMm + quedaMm), -(minimoMm + quedaMm));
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

        private void Percorrer(FilaDeChegadas fila, CancellationToken cancelar)
        {
            for (int tiradas = 0; fila.Quantidade > 0; tiradas++)
            {
                if (tiradas % TiradasPorConferencia == 0) cancelar.ThrowIfCancellationRequested();
                Chegada chegada = fila.Sair();
                if (Superada(chegada.Celula, chegada.EixoMm, chegada.SobraMm)) continue;
                _anteriorNaCelula.Add(_ultimaNaCelula[chegada.Celula]);
                _ultimaNaCelula[chegada.Celula] = _chegadas.Count;
                _chegadas.Add(chegada);
                for (int direcao = 0; direcao < GradeDeRotas.Direcoes; direcao++)
                {
                    int vizinha = _grade.Vizinha(chegada.Celula, direcao);
                    if (vizinha == GradeDeRotas.Fora) continue;
                    int passoCentesimos = GradeDeRotas.PassoCentesimos(direcao);
                    double passoMm = Chegada.Mm(passoCentesimos), quedaMm = passoMm * _declividadePercentual / 100;
                    var (pisoMm, tetoMm) = NoPasso(chegada.Celula, vizinha, quedaMm);
                    // O tubo não desce no meio do passo: já entra nele na altura que a vizinha pede.
                    double naEntradaMm = Math.Min(chegada.EixoMm, tetoMm + quedaMm);
                    double eixoMm = PerfilDaRota.Avancar(naEntradaMm, passoMm, _declividadePercentual, tetoMm);
                    double sobraMm = Medida.SemRuido(Math.Min(chegada.SobraMm,
                        Math.Min(naEntradaMm - chegada.PisoMm, eixoMm - pisoMm)));
                    // A fila descartaria depois a chegada que não ganha nada: não entra.
                    if (sobraMm < 0 || Superada(vizinha, eixoMm, sobraMm)) continue;
                    fila.Entrar(new Chegada(vizinha, _chegadas.Count - 1, chegada.DistanciaCentesimos + passoCentesimos, eixoMm, pisoMm,
                        sobraMm, direcao, chegada.Curvas + GradeDeRotas.CurvasEntre(chegada.Direcao, direcao)));
                }
            }
        }

        // As guardadas na célula são mais curtas, ou iguais. A altura sozinha não basta para ficar com a mais longa: contra o
        // escoamento, o desvio de uma viga chega sempre mais baixo, mesmo com muito mais sobra.
        private bool Superada(int celula, double eixoMm, double sobraMm)
        {
            for (int guardada = _ultimaNaCelula[celula]; guardada != GradeDeRotas.Fora; guardada = _anteriorNaCelula[guardada])
                if (eixoMm - _chegadas[guardada].EixoMm <= GanhoMinimoMm + Medida.Epsilon &&
                    sobraMm - _chegadas[guardada].SobraMm <= GanhoMinimoMm + Medida.Epsilon) return true;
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
