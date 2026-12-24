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
        private const double GanhoMinimoMm = 10; // de altura ou de sobra, para guardar uma chegada mais longa
        private const double PartidaProximaMm = 500;
        private const double ComprimentoIndistintoMm = 200; // a grade não distingue rotas com esta diferença
        private const double DegrauDaSobraMm = 10;
        private const int TiradasPorConferencia = 4096;

        private readonly GradeDeRotas _grade;
        private readonly double _declividadePercentual;
        // Nula na busca que parte do destino.
        private readonly Ponto? _prumada;
        private readonly PartidaDoTubo _partidaDaPrumada;
        private readonly bool[] _ligada;
        private readonly List<Chegada> _chegadas = new List<Chegada>();
        // As chegadas de uma célula formam uma lista: a última de cada célula e, para cada chegada, a anterior na mesma célula.
        private readonly int[] _ultimaNaCelula;
        private readonly List<int> _anteriorNaCelula = new List<int>();

        private BuscaDeRotas(GradeDeRotas grade, double declividadePercentual, CancellationToken cancelar,
            IReadOnlyList<int> celulasDaPartida, Ponto? prumada)
        {
            if (!Medida.Positivo(declividadePercentual))
                throw new ArgumentException("A declividade precisa ser positiva.", nameof(declividadePercentual));
            _grade = grade; _declividadePercentual = declividadePercentual; _prumada = prumada;
            TemPartida = celulasDaPartida.Count > 0;
            _ligada = Ligar(celulasDaPartida);
            _ultimaNaCelula = new int[grade.Celulas];
            for (int celula = 0; celula < grade.Celulas; celula++) _ultimaNaCelula[celula] = GradeDeRotas.Fora;

            var fila = new FilaDeChegadas();
            if (ContraOEscoamento)
                foreach (int celula in celulasDaPartida)
                    fila.Entrar(new Chegada(celula, GradeDeRotas.Fora, 0, Teto(celula), Teto(celula) - Piso(celula)));
            else if (TemPartida)
            {
                int celula = celulasDaPartida[0];
                Ponto centro = grade.Centro(celula);
                bool outraCelula = celula != grade.Celula(prumada.Value);
                PartidaDeslocada = outraCelula || !grade.PartidaCabeEm(celula, prumada.Value);
                // Na própria célula, a viga sobre a prumada continua a limitar a saída, mesmo com a partida deslocada.
                _partidaDaPrumada = grade.PartidaEm(celula, outraCelula ? centro : prumada.Value, prumada.Value);
                int distanciaCentesimos = Chegada.Centesimos(Medida.Horizontal(prumada.Value, centro));
                DaPrumadaAPartidaMm = Chegada.Mm(distanciaCentesimos);
                // No centro da célula da partida, a viga ao lado ainda não limita o eixo.
                double eixoMm = PerfilDaRota.Avancar(_partidaDaPrumada.EixoMm, DaPrumadaAPartidaMm, declividadePercentual,
                    _partidaDaPrumada.EixoMm);
                if (eixoMm >= Piso(celula))
                    fila.Entrar(new Chegada(celula, GradeDeRotas.Fora, distanciaCentesimos, eixoMm, eixoMm - Piso(celula)));
            }
            Percorrer(fila, cancelar);
        }

        /// <summary>Falso quando a prumada fica presa, sem célula livre por perto, ou quando nenhum destino tem célula livre.</summary>
        public bool TemPartida { get; }
        /// <summary>A prumada não parte de onde está: a célula dela é bloqueada, ou a estrutura a menos de meio diâmetro não
        /// deixa altura sobre o forro. O primeiro ponto da rota continua a ser a prumada, e o tubo segue dela ao centro da
        /// célula livre mais próxima, que pode ser a dela.</summary>
        public bool PartidaDeslocada { get; }
        /// <summary>Da prumada ao centro da célula de onde a rota parte. Zero na busca do destino.</summary>
        public double DaPrumadaAPartidaMm { get; }

        // A busca que parte do destino anda de trás para a frente: o tubo sai do local consultado e escoa até a partida.
        private bool ContraOEscoamento => !_prumada.HasValue;

        /// <summary>Falso para a prumada presa: nem a célula dela nem outra a até 500 mm é livre.</summary>
        internal static bool PrumadaTemPartida(GradeDeRotas grade, Ponto prumada) =>
            grade.LivreJuntoA(prumada, PartidaProximaMm) != GradeDeRotas.Fora;

        internal static bool DestinoTemPartida(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos) =>
            destinos.Any(d => grade.LivresNa(d).Count > 0);

        public static BuscaDeRotas DaPrumada(GradeDeRotas grade, Ponto prumada, double declividadePercentual, CancellationToken cancelar)
        {
            if (!Medida.Finito(prumada))
                throw new ArgumentException("A prumada precisa de coordenadas finitas.", nameof(prumada));
            int celula = grade.LivreJuntoA(prumada, PartidaProximaMm);
            return new BuscaDeRotas(grade, declividadePercentual, cancelar,
                celula == GradeDeRotas.Fora ? new int[0] : new[] { celula }, prumada);
        }

        /// <summary>De trás para a frente, a partir das células de todos os destinos. A rota sai na ordem do escoamento, do
        /// local consultado ao destino.</summary>
        public static BuscaDeRotas DoDestino(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos, double declividadePercentual,
            CancellationToken cancelar) =>
            new BuscaDeRotas(grade, declividadePercentual, cancelar, destinos.SelectMany(grade.LivresNa).Distinct().ToList(), null);

        /// <summary>A melhor rota até uma célula do retângulo. Sem queda: alguma célula se liga à partida, mas em nenhuma o tubo
        /// chega acima do forro.</summary>
        public ResultadoDaBusca Ate(IReadOnlyList<Ponto> retanguloDoShaft)
        {
            var centroDoShaft = new Ponto(retanguloDoShaft.Average(p => p.X), retanguloDoShaft.Average(p => p.Y), 0);
            var viaveis = new List<(int Chegada, double SobraMm, double AoCentroMm)>();
            bool ligada = false;
            foreach (int celula in _grade.LivresNa(new RegiaoEmPlanta(retanguloDoShaft)))
            {
                if (!_ligada[celula]) continue;
                ligada = true;
                if (_ultimaNaCelula[celula] == GradeDeRotas.Fora) continue;
                double aoCentroMm = Medida.Horizontal(_grade.Centro(celula), centroDoShaft);
                // Contra o escoamento, o tubo sai daqui, e o eixo da chegada é o menor com que ele pode sair, de sinal trocado.
                // No outro sentido, a saída já entrou na busca e não limita mais nada.
                double saidaMm = ContraOEscoamento ? _grade.SaidaNoShaftMm(celula) : double.PositiveInfinity;
                for (int chegada = _ultimaNaCelula[celula]; chegada != GradeDeRotas.Fora; chegada = _anteriorNaCelula[chegada])
                {
                    double sobraMm = Math.Min(Medida.SemRuido(saidaMm + _chegadas[chegada].EixoMm), _chegadas[chegada].SobraMm);
                    if (sobraMm >= 0) viaveis.Add((chegada, sobraMm, aoCentroMm));
                }
            }
            if (viaveis.Count == 0) return new ResultadoDaBusca(ligada ? SituacaoDaBusca.SemQueda : SituacaoDaBusca.SemRota, null);

            int limiteCentesimos = viaveis.Min(v => _chegadas[v.Chegada].DistanciaCentesimos) + Chegada.Centesimos(ComprimentoIndistintoMm);
            var escolhida = viaveis.Where(v => _chegadas[v.Chegada].DistanciaCentesimos <= limiteCentesimos)
                .OrderByDescending(v => Math.Floor(v.SobraMm / DegrauDaSobraMm))
                .ThenBy(v => Medida.SemRuido(v.AoCentroMm))
                .ThenBy(v => _chegadas[v.Chegada].DistanciaCentesimos).First();
            return new ResultadoDaBusca(SituacaoDaBusca.ComRota, Montar(escolhida.Chegada));
        }

        // Contra o escoamento, os limites trocam de sinal: o forro vira o teto da conta, e a laje, o piso.
        private double Teto(int celula) => ContraOEscoamento ? -_grade.EixoMinimoMm(celula) : _grade.EixoMaximoMm(celula);
        private double Piso(int celula) => ContraOEscoamento ? -_grade.EixoMaximoMm(celula) : _grade.EixoMinimoMm(celula);

        // Células livres que se ligam à partida, mesmo sem queda.
        private bool[] Ligar(IReadOnlyList<int> celulasDaPartida)
        {
            var ligada = new bool[_grade.Celulas];
            var pilha = new Stack<int>(celulasDaPartida);
            foreach (int celula in celulasDaPartida) ligada[celula] = true;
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
                    double pisoMm = Piso(vizinha);
                    double eixoMm = PerfilDaRota.Avancar(chegada.EixoMm, Chegada.Mm(passoCentesimos), _declividadePercentual,
                        Teto(vizinha));
                    if (eixoMm < pisoMm) continue;
                    double sobraMm = Math.Min(chegada.SobraMm, eixoMm - pisoMm);
                    // A fila descartaria depois a chegada que não ganha nada: não entra.
                    if (Superada(vizinha, eixoMm, sobraMm)) continue;
                    fila.Entrar(new Chegada(vizinha, _chegadas.Count - 1, chegada.DistanciaCentesimos + passoCentesimos, eixoMm, sobraMm));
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

        // A sobra sai do perfil da rota escolhida e é igual à da busca, que usa a mesma conta a cada passo. Dela sai o quanto a
        // grade baixou o forro, para valer contra o forro de hoje.
        private Rota Montar(int chegada)
        {
            var cadeia = new List<Chegada>();
            for (int i = chegada; i != GradeDeRotas.Fora; i = _chegadas[i].Anterior) cadeia.Add(_chegadas[i]);
            var perfil = new List<PontoDoPerfil>();
            var planta = new List<Ponto>();
            PartidaDoTubo partida;
            int origemCentesimos = 0;
            if (ContraOEscoamento)
            {
                // A cadeia já vem do shaft ao destino, e a distância de cada chegada é a que falta até ele.
                int shaft = cadeia[0].Celula;
                partida = new PartidaDoTubo(_grade.SaidaNoShaftMm(shaft), _grade.VigasDa(shaft).ToList(), new string[0]);
                origemCentesimos = cadeia[0].DistanciaCentesimos;
            }
            else
            {
                cadeia.Reverse();
                partida = _partidaDaPrumada;
                perfil.Add(new PontoDoPerfil(0, partida.EixoMm, _grade.EixoMinimoMm(cadeia[0].Celula)));
                planta.Add(_prumada.Value);
            }
            var vigas = new List<string>(partida.Vigas);
            var paredes = new List<string>(partida.Paredes);
            for (int i = 0; i < cadeia.Count; i++)
            {
                int celula = cadeia[i].Celula;
                // Na primeira célula valem o eixo, as vigas e as paredes da saída do tubo.
                perfil.Add(new PontoDoPerfil(Chegada.Mm(Math.Abs(cadeia[i].DistanciaCentesimos - origemCentesimos)),
                    i == 0 ? partida.EixoMm : _grade.EixoMaximoMm(celula), _grade.EixoMinimoMm(celula)));
                if (i > 0)
                {
                    vigas.AddRange(_grade.VigasDa(celula));
                    paredes.AddRange(_grade.ParedesCruzadas(planta[planta.Count - 1], celula));
                }
                planta.Add(_grade.Centro(celula));
            }
            PerfilDaRota queda = PerfilDaRota.Calcular(perfil, partida.EixoMm, _declividadePercentual);
            var pontos = planta.Select((p, i) => new Ponto(p.X, p.Y, queda.EixosMm[i])).ToList();
            return new Rota(SemAlinhados(pontos), perfil[perfil.Count - 1].DistanciaMm, queda.SobraMm - _grade.RebaixoDoForroMm,
                vigas.Distinct().ToList(), paredes.Distinct().ToList());
        }

        // Tira o ponto repetido e o que fica na reta entre os vizinhos, em planta e na queda.
        private static IReadOnlyList<Ponto> SemAlinhados(IReadOnlyList<Ponto> pontos)
        {
            var vertices = new List<Ponto>();
            foreach (Ponto ponto in pontos)
            {
                int ultimo = vertices.Count - 1;
                if (ultimo >= 0 && Medida.Comprimento(vertices[ultimo], ponto) <= Medida.Epsilon) continue;
                if (ultimo >= 1 && NaMesmaReta(vertices[ultimo - 1], vertices[ultimo], ponto)) vertices.RemoveAt(ultimo);
                vertices.Add(ponto);
            }
            return vertices;
        }

        private static bool NaMesmaReta(Ponto a, Ponto b, Ponto c)
        {
            const double senoDoDesvio = 1e-6;
            Ponto ab = Medida.Diferenca(b, a), bc = Medida.Diferenca(c, b);
            double x = ab.Y * bc.Z - ab.Z * bc.Y, y = ab.Z * bc.X - ab.X * bc.Z, z = ab.X * bc.Y - ab.Y * bc.X;
            return Medida.ProdutoEscalar(ab, bc) > 0 && Math.Sqrt(x * x + y * y + z * z) <=
                senoDoDesvio * Math.Sqrt(Medida.ProdutoEscalar(ab, ab) * Medida.ProdutoEscalar(bc, bc));
        }
    }
}
