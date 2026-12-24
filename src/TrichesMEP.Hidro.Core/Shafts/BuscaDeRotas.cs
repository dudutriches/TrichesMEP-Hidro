using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Rotas de uma partida a qualquer local da grade. A criação percorre a grade uma vez, e <see cref="Ate"/> consulta
    /// cada local. Em cada célula ficam a chegada mais curta e as mais longas que chegam mais altas, porque o caminho curto
    /// pode passar sob uma viga e ficar sem queda.</summary>
    public sealed class BuscaDeRotas
    {
        private const double GanhoMinimoMm = 10; // de altura, para guardar uma chegada mais longa
        private const double PartidaProximaMm = 500;
        private const double ComprimentoIndistintoMm = 200; // a grade não distingue rotas com esta diferença
        private const double DegrauDaSobraMm = 10;
        private const double CentesimosPorMm = 100;
        private const int TiradasPorConferencia = 4096;

        private readonly GradeDeRotas _grade;
        private readonly double _declividadePercentual;
        // Nula na busca que parte do destino, contra o escoamento.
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
            var melhorEixoMm = new double[grade.Celulas];
            for (int celula = 0; celula < grade.Celulas; celula++)
            {
                _ultimaNaCelula[celula] = GradeDeRotas.Fora; melhorEixoMm[celula] = double.NegativeInfinity;
            }

            var fila = new FilaDeChegadas();
            if (prumada.HasValue && TemPartida)
            {
                int celula = celulasDaPartida[0];
                Ponto centro = grade.Centro(celula);
                bool outraCelula = celula != grade.Celula(prumada.Value);
                PartidaDeslocada = outraCelula || !grade.PartidaCabeEm(celula, prumada.Value);
                // Na própria célula, a viga sobre a prumada continua a limitar a saída, mesmo com a partida deslocada.
                _partidaDaPrumada = grade.PartidaEm(celula, outraCelula ? centro : prumada.Value, prumada.Value);
                int distanciaCentesimos = (int)Math.Round(Medida.Horizontal(prumada.Value, centro) * CentesimosPorMm);
                // No centro da célula da partida, a viga ao lado ainda não limita o eixo.
                double eixoMm = PerfilDaRota.Avancar(_partidaDaPrumada.EixoMm, distanciaCentesimos / CentesimosPorMm,
                    declividadePercentual, _partidaDaPrumada.EixoMm);
                if (eixoMm >= Piso(celula))
                    fila.Entrar(new Chegada(celula, GradeDeRotas.Fora, distanciaCentesimos, eixoMm, eixoMm - Piso(celula)));
            }
            else
                foreach (int celula in celulasDaPartida)
                    fila.Entrar(new Chegada(celula, GradeDeRotas.Fora, 0, Teto(celula), Teto(celula) - Piso(celula)));
            Percorrer(fila, melhorEixoMm, cancelar);
        }

        /// <summary>Falso quando a prumada fica presa, sem célula livre por perto, ou quando nenhum destino tem célula livre.</summary>
        public bool TemPartida { get; }
        /// <summary>A prumada não parte de onde está: a célula dela é bloqueada, ou a estrutura a menos de meio diâmetro não
        /// deixa altura sobre o forro. A rota começa no centro da célula livre mais próxima.</summary>
        public bool PartidaDeslocada { get; }

        public static BuscaDeRotas DaPrumada(GradeDeRotas grade, Ponto prumada, double declividadePercentual, CancellationToken cancelar)
        {
            int celula = grade.LivreJuntoA(prumada, PartidaProximaMm);
            return new BuscaDeRotas(grade, declividadePercentual, cancelar,
                celula == GradeDeRotas.Fora ? new int[0] : new[] { celula }, prumada);
        }

        /// <summary>De trás para a frente, a partir de todas as células livres dos destinos. A rota sai na ordem do escoamento, do
        /// local consultado ao destino.</summary>
        public static BuscaDeRotas DoDestino(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos, double declividadePercentual,
            CancellationToken cancelar) =>
            new BuscaDeRotas(grade, declividadePercentual, cancelar, destinos.SelectMany(d => grade.NaCaixa(d.Contorno, 0)
                .Where(c => grade.Livre(c) && d.Contem(grade.Centro(c)))).Distinct().ToList(), null);

        /// <summary>A melhor rota até uma célula livre com o centro no retângulo. Sem queda: alguma célula se liga à partida, mas
        /// em nenhuma o tubo chega acima do forro.</summary>
        public ResultadoDaBusca Ate(IReadOnlyList<Ponto> retanguloDoShaft)
        {
            var centroDoShaft = new Ponto(retanguloDoShaft.Average(p => p.X), retanguloDoShaft.Average(p => p.Y), 0);
            var viaveis = new List<(int Chegada, PartidaDoTubo Partida, double SobraMm, double AoCentroMm)>();
            bool ligada = false;
            foreach (int celula in _grade.NaCaixa(retanguloDoShaft, 0))
            {
                Ponto centro = _grade.Centro(celula);
                if (!_ligada[celula] || !ContornoImplantacao.Interior(centro, retanguloDoShaft)) continue;
                ligada = true;
                if (_ultimaNaCelula[celula] == GradeDeRotas.Fora) continue;
                PartidaDoTubo partida = _prumada.HasValue ? _partidaDaPrumada : _grade.PartidaEm(celula, centro, centro);
                for (int chegada = _ultimaNaCelula[celula]; chegada != GradeDeRotas.Fora; chegada = _anteriorNaCelula[chegada])
                {
                    // Contra o escoamento, o tubo sai daqui, e o eixo da chegada é o menor com que ele pode sair, de sinal trocado.
                    double sobraMm = _prumada.HasValue ? _chegadas[chegada].SobraMm
                        : Math.Min(SaidaMm(partida, celula) + _chegadas[chegada].EixoMm, _chegadas[chegada].SobraMm);
                    if (sobraMm >= 0) viaveis.Add((chegada, partida, sobraMm, Medida.Horizontal(centro, centroDoShaft)));
                }
            }
            if (viaveis.Count == 0) return new ResultadoDaBusca(ligada ? SituacaoDaBusca.SemQueda : SituacaoDaBusca.SemRota, null);

            double limiteCentesimos = viaveis.Min(v => _chegadas[v.Chegada].DistanciaCentesimos) + ComprimentoIndistintoMm * CentesimosPorMm;
            var escolhida = viaveis.Where(v => _chegadas[v.Chegada].DistanciaCentesimos <= limiteCentesimos)
                .OrderByDescending(v => Math.Floor(v.SobraMm / DegrauDaSobraMm))
                .ThenBy(v => Math.Round(v.AoCentroMm / Medida.Epsilon))
                .ThenBy(v => _chegadas[v.Chegada].DistanciaCentesimos).First();
            return new ResultadoDaBusca(SituacaoDaBusca.ComRota, Montar(escolhida.Chegada, escolhida.Partida));
        }

        // Contra o escoamento, os limites trocam de sinal: o forro vira o teto da conta, e a laje, o piso.
        private double Teto(int celula) => _prumada.HasValue ? _grade.EixoMaximoMm(celula) : -_grade.EixoMinimoMm(celula);
        private double Piso(int celula) => _prumada.HasValue ? _grade.EixoMinimoMm(celula) : -_grade.EixoMaximoMm(celula);

        // Ao lado da prumada, a viga não limita a saída; no local consultado contra o escoamento, o máximo da célula limita.
        private double SaidaMm(PartidaDoTubo partida, int celula) =>
            _prumada.HasValue ? partida.EixoMm : Math.Min(partida.EixoMm, _grade.EixoMaximoMm(celula));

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

        private void Percorrer(FilaDeChegadas fila, double[] melhorEixoMm, CancellationToken cancelar)
        {
            for (int tiradas = 0; fila.Quantidade > 0; tiradas++)
            {
                if (tiradas % TiradasPorConferencia == 0) cancelar.ThrowIfCancellationRequested();
                Chegada chegada = fila.Sair();
                if (chegada.EixoMm <= melhorEixoMm[chegada.Celula] + GanhoMinimoMm) continue;
                melhorEixoMm[chegada.Celula] = chegada.EixoMm;
                _anteriorNaCelula.Add(_ultimaNaCelula[chegada.Celula]);
                _ultimaNaCelula[chegada.Celula] = _chegadas.Count;
                _chegadas.Add(chegada);
                for (int direcao = 0; direcao < GradeDeRotas.Direcoes; direcao++)
                {
                    int vizinha = _grade.Vizinha(chegada.Celula, direcao);
                    if (vizinha == GradeDeRotas.Fora) continue;
                    int passoCentesimos = GradeDeRotas.PassoCentesimos(direcao);
                    double pisoMm = Piso(vizinha);
                    double eixoMm = PerfilDaRota.Avancar(chegada.EixoMm, passoCentesimos / CentesimosPorMm, _declividadePercentual,
                        Teto(vizinha));
                    // A fila descartaria depois a chegada que não ganha altura: não entra.
                    if (eixoMm < pisoMm || eixoMm <= melhorEixoMm[vizinha] + GanhoMinimoMm) continue;
                    fila.Entrar(new Chegada(vizinha, _chegadas.Count - 1, chegada.DistanciaCentesimos + passoCentesimos, eixoMm,
                        Math.Min(chegada.SobraMm, eixoMm - pisoMm)));
                }
            }
        }

        // A sobra sai do perfil da rota escolhida e é igual à da busca, que usa a mesma conta a cada passo.
        private Rota Montar(int chegada, PartidaDoTubo partida)
        {
            var cadeia = new List<Chegada>();
            for (int i = chegada; i != GradeDeRotas.Fora; i = _chegadas[i].Anterior) cadeia.Add(_chegadas[i]);
            if (_prumada.HasValue) cadeia.Reverse();
            int primeira = cadeia[0].Celula;
            double saidaMm = SaidaMm(partida, primeira);
            var perfil = new List<PontoDoPerfil>();
            var planta = new List<Ponto>();
            var vigas = new List<string>(partida.Vigas);
            var paredes = new List<string>(partida.Paredes);
            if (_prumada.HasValue)
            {
                perfil.Add(new PontoDoPerfil(0, saidaMm, _grade.EixoMinimoMm(primeira)));
                planta.Add(_prumada.Value);
            }
            foreach (Chegada passo in cadeia)
            {
                int centesimos = _prumada.HasValue ? passo.DistanciaCentesimos : cadeia[0].DistanciaCentesimos - passo.DistanciaCentesimos;
                bool naPartida = perfil.Count == (_prumada.HasValue ? 1 : 0);
                perfil.Add(new PontoDoPerfil(centesimos / CentesimosPorMm,
                    naPartida ? saidaMm : _grade.EixoMaximoMm(passo.Celula), _grade.EixoMinimoMm(passo.Celula)));
                if (!naPartida)
                {
                    vigas.AddRange(_grade.VigasDa(passo.Celula));
                    paredes.AddRange(_grade.ParedesCruzadas(planta[planta.Count - 1], passo.Celula));
                }
                planta.Add(_grade.Centro(passo.Celula));
            }
            PerfilDaRota queda = PerfilDaRota.Calcular(perfil, saidaMm, _declividadePercentual);
            var pontos = planta.Select((p, i) => new Ponto(p.X, p.Y, queda.EixosMm[i])).ToList();
            return new Rota(SemAlinhados(pontos), perfil[perfil.Count - 1].DistanciaMm, queda.SobraMm,
                vigas.Distinct().ToList().AsReadOnly(), paredes.Distinct().ToList().AsReadOnly());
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
            return vertices.AsReadOnly();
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
