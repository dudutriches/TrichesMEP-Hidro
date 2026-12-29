using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que a linha que parou num pavimento leva para a análise da transição, feita nele: os tubos e os três níveis.</summary>
    public sealed class TubosDaTransicao
    {
        private const double AlcanceMm = 4000;
        /// <summary>Fala da lista da janela, e não do shaft.</summary>
        internal const string MesmaPosicao =
            "Posição planejada na primeira linha. Confira as cotas e as demais reservas com a leitura atual.";
        private readonly IReadOnlyList<LocalAnalisado> _origens;
        private readonly OpcaoDeTransicao _sugestao;

        private TubosDaTransicao(IReadOnlyList<LocalAnalisado> origens, OpcaoDeTransicao sugestao = null)
        {
            _sugestao = sugestao;
            _origens = origens.ToList().AsReadOnly();
            var descida = origens[0].Descida;
            CaminhoDaDescida caminho = descida.Caminho;
            int parada = sugestao?.Indice ?? descida.Vencidos - 1; // a primeira barreira vencida é a laje do analisado
            bool sobreOSolo = caminho.Saida.NoSolo && parada == caminho.Pavimentos.Count - 1;
            Tubos = origens.SelectMany(o => NoAndar(o.Descida, parada)).ToList().AsReadOnly();
            Niveis = (parada, parada - 1, sobreOSolo ? (int?)null : parada + 1);
        }

        internal static IEnumerable<TuboDaDescida> NoAndar(DescidaReta descida, int indice) => descida.Tubos
            .Where(t => t.Rede != RedeDaPrumada.Ventilacao || indice < descida.VentilacaoAte);

        public static TubosDaTransicao DoPlano(OpcaoDeTransicao opcao)
        {
            if (opcao == null) throw new ArgumentNullException(nameof(opcao));
            if (opcao.NoModelo) throw new InvalidOperationException(TextoDosInseridos.JaTemReserva(TextoDosInseridos.Codigo(opcao)));
            if (opcao.Origens.Count > 1 && MotivoDoGrupo(opcao.Origens) is string motivo)
                throw new InvalidOperationException(motivo);
            return new TubosDaTransicao(opcao.Origens, opcao);
        }

        /// <summary>Com a rede, o diâmetro e a posição da descida. A ventilação só vai quando ainda há aparelho no pavimento da parada ou
        /// abaixo dele.</summary>
        public IReadOnlyList<TuboDaDescida> Tubos { get; }
        /// <summary>Índices em <see cref="CaminhoDaDescida.Pavimentos"/>, porque o nome de um nível pode se repetir. Em Acima, −1 é o
        /// analisado de antes. Em Abaixo, o que passa do último é o pavimento da saída, e nulo é Nenhum, com o esgoto no solo.</summary>
        public (int Analisado, int Acima, int? Abaixo) Niveis { get; }

        /// <summary>A que a reserva desta transição vai guardar. Nula quando a análise não sabe de que aparelho são os tubos.</summary>
        /// <param name="anterior">A da reserva de onde os tubos vêm, quando eles já saíram de outra transição.</param>
        public IdentidadeDoShaft Identidade(IdentidadeDoShaft anterior)
        {
            var caminho = _origens[0].Descida.Caminho;
            double nivelMm = caminho.Pavimentos[Niveis.Analisado].Pavimento.NivelMm;
            if (_origens[0].Lugar == null)
                return anterior?.Seguinte(nivelMm);
            return _origens.All(o => o.Lugar.Aparelhos.Count == 0) ? null
                : IdentidadeDoShaft.De(1, caminho.Analisado.Pavimento, nivelMm, _origens);
        }

        /// <summary>A reserva desta transição, depois de entrar no modelo, como o plano do tipo a mostra. Nula quando o plano não atende a
        /// origem: os tubos vêm de outra transição, algum ficou fora do shaft ou a reserva não está no caminho deles.</summary>
        /// <param name="local">A linha inserida, com a rota e a descida da análise.</param>
        /// <param name="prumadas">As da análise.</param>
        public OpcaoDeTransicao Inserida(LocalAnalisado local, string codigo, IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            if (local?.Descida == null || !_origens.All(DoTipo)) return null;
            double nivelMm = local.Descida.Caminho.Analisado.Pavimento.NivelMm;
            int indice = _origens[0].Descida.Caminho.Pavimentos.Take(_origens[0].Descida.Vencidos).ToList()
                .FindIndex(p => Math.Abs(p.Pavimento.NivelMm - nivelMm) <= Medida.Epsilon);
            // A linha com descida já traz a montagem: a descida da curva só serviria para refazê-la.
            return indice < 0 ? null
                : new OpcaoDeTransicao(_origens, indice, local.ComoInserido(codigo), prumadas, AnaliseDeShafts.DescidaPadraoMm);
        }

        /// <summary>O texto para o usuário quando não dá para levar. Nulo quando dá.</summary>
        /// <param name="local">Nulo sem linha selecionada.</param>
        public static string MotivoParaNaoLevar(LocalAnalisado local) => local == null
            ? "Selecione na lista uma linha que parou num pavimento."
            : local.Descida?.Situacao switch
            {
                SituacaoDaDescida.Para => null,
                SituacaoDaDescida.ChegaAoFim => "Este lugar chega reto à saída: não há transição.",
                SituacaoDaDescida.NaoDesce => "Este lugar não desce da laje do pavimento.",
                SituacaoDaDescida.NaoConferida => "A descida deste lugar não foi conferida.",
                _ when !local.Viavel => "Este lugar foi reprovado: não há prumada para levar.",
                _ => "A descida deste lugar não foi calculada. Informe onde o esgoto sai, sem Destino, e analise de novo.",
            };

        /// <summary>Recusa com <see cref="InvalidOperationException"/> e o texto de <see cref="MotivoParaNaoLevar"/>.</summary>
        public static TubosDaTransicao De(LocalAnalisado local)
        {
            string motivo = MotivoParaNaoLevar(local);
            if (motivo != null) throw new InvalidOperationException(motivo);
            return new TubosDaTransicao(new[] { local });
        }

        /// <summary>A origem que o plano atende.</summary>
        internal static bool DoTipo(LocalAnalisado l) => Parada(l) && l.Descida.DeFora.Count == 0 &&
            l.Descida.Tubos.Any(t => t.Rede != RedeDaPrumada.Ventilacao && t.Rede != RedeDaPrumada.Pluvial);

        /// <summary>A que o plano não atende porque algum tubo não coube no shaft.</summary>
        internal static bool ForaDoPlano(LocalAnalisado l) => Parada(l) && l.Descida.DeFora.Count > 0;

        private static bool Parada(LocalAnalisado l) => l?.Lugar != null && ClassificacaoDeShaft.Principal(l) &&
            l.Lugar.Aparelhos.Count > 0 && l.Viavel && l.Descida?.Situacao == SituacaoDaDescida.Para;

        private static bool Compativeis(LocalAnalisado a, LocalAnalisado b) =>
            a.Descida.Caminho == b.Descida.Caminho && a.Descida.Vencidos == b.Descida.Vencidos &&
            Medida.SemRuido(Medida.Horizontal(a.Local.Centro, b.Local.Centro)) <= AlcanceMm &&
            !a.Local.Sobrepoe(b.Local.Retangulo) && !a.Lugar.Aparelhos.Intersect(b.Lugar.Aparelhos).Any();

        /// <summary>Origens próximas na mesma parada. A viabilidade do shaft compartilhado depende das rotas no novo nível.</summary>
        public static IReadOnlyList<LocalAnalisado> Parceiras(LocalAnalisado origem, IReadOnlyList<LocalAnalisado> locais)
        {
            if (!DoTipo(origem) || locais == null) return Array.Empty<LocalAnalisado>();
            string peca = origem.Descida.Obstaculo?.Peca;
            return locais.Where(l => DoTipo(l) && Compativeis(origem, l))
                .OrderByDescending(l => peca != null && l.Descida.Obstaculo?.Peca == peca)
                .ThenBy(l => Medida.SemRuido(Medida.Horizontal(origem.Local.Centro, l.Local.Centro))).ToList().AsReadOnly();
        }

        public static string MotivoDoGrupo(IReadOnlyList<LocalAnalisado> locais)
        {
            if (locais == null || locais.Count < 2 || !locais.All(DoTipo))
                return "Escolha pelo menos duas posições principais que pararam com todos os tubos.";
            for (int i = 1; i < locais.Count; i++)
                if (locais.Take(i).Any(l => !Compativeis(l, locais[i])))
                    return "Escolha locais distintos da mesma análise, com a mesma parada e até 4 m entre si.";
            return null;
        }

        public static TubosDaTransicao DoGrupo(IReadOnlyList<LocalAnalisado> locais)
        {
            if (MotivoDoGrupo(locais) is string motivo) throw new InvalidOperationException(motivo);
            return new TubosDaTransicao(locais);
        }

        /// <summary>Compara uma reserva única com as escolhas individuais feitas nas mesmas condições de projeto.</summary>
        public ResultadoDaAnalise Analisar(PedidoDeAnalise pedido, IProgress<double> progresso, CancellationToken cancelar)
        {
            var planejado = _sugestao?.Local.Local;
            var resultado = _origens.Count == 1
                ? AnaliseDeShafts.Executar(pedido, progresso, cancelar, null, planejado: planejado)
                : TransicaoCompartilhada.Executar(pedido, _origens, Tubos, Niveis.Analisado, progresso, cancelar, planejado);
            if (_sugestao == null) return resultado;
            // O novo cálculo pode ter outro forro, áreas ou reservas existentes. Só destacar a posição que ainda existe.
            var nivel = _origens[0].Descida.Caminho.Pavimentos[Niveis.Analisado];
            bool mesmaPlanta = Math.Abs(pedido.Analisado.NivelMm - nivel.Pavimento.NivelMm) <= Medida.Epsilon;
            var alvo = resultado.Locais.FirstOrDefault(l => mesmaPlanta && l.Viavel && l.Descida?.ChegaAoFim == true &&
                l.Descida.DeFora.Count == 0 && l.Local.Coincide(_sugestao.Local.Local.Retangulo));
            var linhas = resultado.Locais.ToList();
            if (alvo != null && ComVolta(alvo, pedido, resultado.AlturasDoAnalisado, cancelar) is LocalAnalisado volta)
                linhas[linhas.IndexOf(alvo)] = alvo = volta;
            // A análise individual respeita a escolha de manter o traçado da grade.
            if (!_sugestao.PlanoInicial && alvo != null && alvo.Verificacao.JaInserido == null && alvo.Simulacao != null &&
                pedido.Prumadas.Count == Tubos.Count && Tubos.Zip(pedido.Prumadas, TransicaoCompartilhada.MesmoTubo).All(t => t))
            {
                // O cálculo isolado não vê as vizinhas que levaram o plano a esta montagem. Vale a do plano, se ela ainda couber.
                var nova = MontagemDasTransicoes.Repetir(_sugestao, alvo, pedido.Prumadas, resultado.AlturasDoAnalisado,
                    pedido.DescidaDaCurvaMm, cancelar) ??
                    MontagemDasTransicoes.Tentar(new OpcaoDeTransicao(_origens, Niveis.Analisado, alvo, pedido.Prumadas,
                        pedido.DescidaDaCurvaMm), resultado.AlturasDoAnalisado, pedido.DescidaDaCurvaMm, cancelar, _ => true, fixarPartida: true);
                if (nova != null) linhas[linhas.IndexOf(alvo)] = alvo = nova.Local;
            }
            string aviso = alvo == null
                ? "A posição planejada não se repetiu. Confira o nível, as alturas e as demais reservas antes de escolher outra."
                : MontagemDasTransicoes.MesmoTracado(_sugestao.Local, alvo)
                    ? MesmaPosicao
                    : "O contorno planejado se repetiu, mas a montagem mudou. Confira os tubos e as outras reservas.";
            return new ResultadoDaAnalise(linhas, resultado.Descartados, resultado.Pendencias, resultado.Avisos.Prepend(aviso).ToList(),
                resultado.AlturasDoAnalisado, resultado.AlturasDoAbaixo, resultado.Resumo) { Comparacao = resultado.Comparacao };
        }

        // Aqui cada tubo faz o caminho mais curto. Se no plano um deles dava a volta no outro, dá também no lugar planejado.
        private static LocalAnalisado ComVolta(LocalAnalisado alvo, PedidoDeAnalise pedido, AlturasDoPavimento alturas,
            CancellationToken cancelar) => alvo.Verificacao.JaInserido == null && alvo.Simulacao?.TemInterferenciaInterna == true
                ? VoltaNoOutroTubo.Tracar(new[] { alvo }, pedido, new GradesDaTransicao(pedido.Descida, new Lazy<AlturasDoPavimento>(
                    () => alturas), pedido.DescidaDaCurvaMm), _ => true, cancelar) : null;
    }
}
