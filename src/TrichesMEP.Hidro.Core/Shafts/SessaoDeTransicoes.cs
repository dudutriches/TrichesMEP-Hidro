using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Guarda os desvios e até duas grades da última análise concluída na janela. O tipo e a seleção das
    /// combinações são sempre refeitos, inclusive quando só mudou um ponto manual.</summary>
    public sealed class SessaoDeTransicoes
    {
        private IReadOnlyList<DesviosCalculados> _anteriores = Array.Empty<DesviosCalculados>();
        private Dictionary<LocalAnalisado, LocalAnalisado> _montagens = new();
        private GradesDaTransicao.Guardadas _grades;

        public ResultadoDaAnalise Executar(PedidoPorAparelho pedido,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? declividade, double curvaMm,
            IProgress<double> progresso, CancellationToken cancelar) =>
            Calcular(pedido, existentes, declividade, curvaMm, progresso, cancelar, false);

        /// <summary>Entrega o plano antes do ajuste fino das reservas, bolsas e curvas.</summary>
        public ResultadoDaAnalise Planejar(PedidoPorAparelho pedido,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? declividade, double curvaMm,
            IProgress<double> progresso, CancellationToken cancelar) =>
            Calcular(pedido, existentes, declividade, curvaMm, progresso, cancelar, true);

        private ResultadoDaAnalise Calcular(PedidoPorAparelho pedido,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? declividade, double curvaMm,
            IProgress<double> progresso, CancellationToken cancelar, bool emEtapas)
        {
            var rodada = new RodadaDeTransicoes(_anteriores) { MontagensAnteriores = _montagens, GradesAnteriores = _grades };
            var resultado = AnaliseDasTransicoes.Calcular(pedido, existentes, declividade, curvaMm, progresso, cancelar, rodada, emEtapas);
            cancelar.ThrowIfCancellationRequested();
            _anteriores = rodada.Concluidos;
            _montagens = rodada.Montagens;
            _grades = rodada.GuardarGrades();
            return resultado;
        }
    }

    internal sealed class RodadaDeTransicoes
    {
        internal RodadaDeTransicoes(IReadOnlyList<DesviosCalculados> anteriores) => Anteriores = anteriores;
        internal IReadOnlyList<DesviosCalculados> Anteriores { get; }
        internal List<DesviosCalculados> Concluidos { get; } = new();
        internal Dictionary<LocalAnalisado, LocalAnalisado> MontagensAnteriores { get; set; }
        internal Dictionary<LocalAnalisado, LocalAnalisado> Montagens { get; } = new();
        /// <summary>Por que cada origem não teve desvio em cada andar do caminho.</summary>
        internal Dictionary<(LocalAnalisado Origem, int Indice), (string Andar, string Causa)> Causas { get; } = new();
        /// <summary>Onde cada origem tinha lugar na primeira busca, ainda que outro já o ocupasse. Só ali e nos <see cref="Cruzados"/> vale
        /// procurar de novo.</summary>
        internal HashSet<(LocalAnalisado Origem, int Indice)> ComLugar { get; } = new();
        /// <summary>Os desvios de cada origem que tem posição em que só faltou os tubos dela não se cruzarem.</summary>
        internal Dictionary<(LocalAnalisado Origem, int Indice), DesviosCalculados> Cruzados { get; } = new();
        /// <summary>As transições que já estão no modelo.</summary>
        internal IReadOnlyList<OpcaoDeTransicao> Prontas { get; set; } = Array.Empty<OpcaoDeTransicao>();
        /// <summary>As reservas do modelo que continuam uma transição, com o pavimento de cada uma.</summary>
        internal IReadOnlyList<(int Indice, ShaftExistente Shaft)> Continuacoes { get; set; } = Array.Empty<(int, ShaftExistente)>();
        private int _vagas = 20000;

        /// <summary>O código da reserva que continua a descida desta origem, entre o desvio e o andar em que ela para. Nulo quando a
        /// descida chega à saída ou nenhuma continua.</summary>
        internal string Continuacao(OpcaoDeTransicao opcao, LocalAnalisado origem)
        {
            var descida = opcao.Local.Descida;
            var noCaminho = Continuacoes.Where(c => c.Indice > opcao.Indice && c.Indice <= opcao.Indice + descida.Vencidos).ToList();
            if (descida.ChegaAoFim || noCaminho.Count == 0) return null;
            var divisorias = AparelhosDoPavimento.Divisorias(origem.Descida.Caminho.Analisado.Pavimento);
            var shaft = noCaminho.OrderBy(c => c.Indice).ThenBy(c => c.Shaft.Codigo, StringComparer.Ordinal).Select(c => c.Shaft)
                .FirstOrDefault(s => s.Identidade.Atende.Any(x => origem.Lugar.Aparelhos.Any(a =>
                    IdentidadeDoShaft.MesmoAparelho((a.Tipo, a.Pecas), x, divisorias))));
            return shaft == null ? null : TextoDosInseridos.Codigo(shaft.Codigo);
        }

        internal void Guardar(DesviosCalculados grupo)
        {
            // Limita o que fica entre duas análises em torres grandes. O excedente continua no cálculo.
            int quantidade = grupo.Candidatos?.Count ?? 0;
            if (quantidade > _vagas) grupo.Candidatos = null;
            else _vagas -= quantidade;
            Concluidos.Add(grupo);
        }

        /// <summary>O que o estudo avisa do andar inteiro, só dos andares em que estes desvios estão. O refinamento pode levar um desvio a
        /// outro andar: peça os avisos do plano que vai para a janela.</summary>
        internal IEnumerable<string> AvisosDosAndares(IEnumerable<OpcaoDeTransicao> doPlano) => doPlano.OrderBy(o => o.Indice)
            .Select(o => (o.Indice, Andar: o.Local.Descida.Caminho.Analisado)).GroupBy(a => a.Indice, a => a.Andar)
            .SelectMany(g => DoAndar(g.Key, g.First().Pavimento).Select(aviso => $"{g.First().Nome} · {aviso}"));

        // Só com reservas inseridas, o andar não tem desvio calculado, e as alturas foram medidas para as rotas delas.
        private IReadOnlyList<string> DoAndar(int indice, PavimentoLido pavimento) =>
            Concluidos.FirstOrDefault(c => c.Pavimento == pavimento)?.Avisos ??
            (_alturas.TryGetValue(indice, out var alturas) ? alturas.Value.Avisos : Array.Empty<string>());

        // O último nível visitado é o primeiro na descida. A revisão do tipo pode voltar a ele.
        private int _indice = -1;
        private GradesDaTransicao _grades;
        internal GradesDaTransicao.Guardadas GradesAnteriores { get; set; }
        internal GradesDaTransicao.Guardadas GuardarGrades()
        {
            // O resultado leva esta rodada para o refino. Libera a leitura anterior se ela não serviu.
            GradesAnteriores = null;
            return _grades?.Guardar();
        }

        // O refinamento alterna de andar entre as opções de uma origem. Guarda as alturas de todos e as grades só do último.
        private readonly Dictionary<int, Lazy<AlturasDoPavimento>> _alturas = new();

        /// <summary>Uma busca a mais na mesma leitura, com causas e cálculos próprios. Aproveita as alturas e as grades do andar que já estão prontas.</summary>
        internal RodadaDeTransicoes OutraNosMesmosAndares()
        {
            var outra = new RodadaDeTransicoes(Array.Empty<DesviosCalculados>()) { _indice = _indice, _grades = _grades };
            foreach (var andar in _alturas) outra._alturas.Add(andar.Key, andar.Value);
            return outra;
        }

        internal GradesDaTransicao NoNivel(int indice, CaminhoDaDescida caminho, AlturasInformadas informadas, double curva)
        {
            if (indice != _indice)
            {
                _grades = new GradesDaTransicao(caminho, AlturasDe(indice, caminho, informadas), curva, GradesAnteriores);
                _indice = indice;
            }
            return _grades;
        }

        /// <summary>As do andar do desvio, sem trocar as grades guardadas.</summary>
        internal AlturasDoPavimento Alturas(OpcaoDeTransicao opcao, double? peDireitoMm) => AlturasDe(opcao.Indice,
            opcao.Local.Descida.Caminho, new AlturasInformadas(peDireitoMm, null, false, false)).Value;

        private Lazy<AlturasDoPavimento> AlturasDe(int indice, CaminhoDaDescida caminho, AlturasInformadas informadas)
        {
            if (!_alturas.TryGetValue(indice, out var alturas))
                _alturas[indice] = alturas = new Lazy<AlturasDoPavimento>(
                    () => new AlturasDoPavimento(caminho.Analisado.Pavimento, informadas));
            return alturas;
        }
    }

    // Uma entrada por grupo. Não retém a grade de busca, as rotas descartadas ou o documento do Revit.
    internal sealed class DesviosCalculados
    {
        private readonly PedidoDeAnalise _pedido;
        private readonly IReadOnlyList<Ponto> _eixos;
        internal IReadOnlyList<LocalAnalisado> Locais { get; }
        internal IReadOnlyList<string> Pendencias { get; }
        /// <summary>Os do andar. O da partida fica em cada proposta; o tamanho justo, as áreas e os tubos lado a lado, o plano já trata.</summary>
        internal IReadOnlyList<string> Avisos { get; }
        internal PavimentoLido Pavimento => _pedido.Analisado;
        /// <summary>Por que nenhuma posição serviu. Nula quando há <see cref="Locais"/>. A da planta vale enquanto a planta for a mesma.</summary>
        internal string Causa { get; private set; }
        internal string CausaDaPlanta { get; set; }
        /// <summary>O shaft que está no único lugar que servia.</summary>
        internal ShaftExistente Inserido { get; private set; }

        // A geometria vertical e os impedimentos em planta independem da altura do forro.
        internal IReadOnlyList<(LocalDeShaft Local, VerificacaoDoLocal Verificacao, DescidaReta Descida)> Candidatos { get; set; }
        /// <summary>Se a posição cabe em volta do que o plano já escolheu. Nulo na primeira busca, que ainda não sabe.</summary>
        internal Func<LocalAnalisado, bool> Livre { get; }
        /// <summary>As posições completas, da melhor à pior, quando nenhuma serviu e em alguma os tubos da própria origem se cruzam.</summary>
        internal IReadOnlyList<LocalAnalisado> Cruzados { get; private set; }
        // O resto de que a volta depende é o que já precisa ser igual para o cálculo valer de novo.
        private IReadOnlyList<LocalAnalisado> _vagos;
        private LocalAnalisado _volta;

        internal DesviosCalculados(PedidoDeAnalise pedido, IReadOnlyList<Ponto> eixos, GradesDaTransicao grades,
            IReadOnlyList<DesviosCalculados> anteriores, CancellationToken cancelar, Func<LocalAnalisado, bool> livre = null)
        {
            _pedido = pedido;
            _eixos = eixos;
            Livre = livre;
            var anterior = anteriores.FirstOrDefault(a => a.MesmaPlanta(pedido, eixos));
            Candidatos = anterior?.Candidatos;
            CausaDaPlanta = anterior?.CausaDaPlanta;
            if (livre == null && anterior != null && anterior._pedido.DescidaDaCurvaMm == pedido.DescidaDaCurvaMm &&
                anterior._pedido.AlturasDoAnalisado.PeDireitoMm == pedido.AlturasDoAnalisado.PeDireitoMm)
            {
                Locais = anterior.Locais;
                Pendencias = anterior.Pendencias;
                Avisos = anterior.Avisos;
                Causa = anterior.Causa;
                Inserido = anterior.Inserido;
                Cruzados = anterior.Cruzados;
                (_vagos, _volta) = (anterior._vagos, anterior._volta);
                return;
            }
            var resultado = AnaliseDeShafts.Executar(pedido, null, cancelar, eixos, grades, grupo: this);
            Locais = resultado.Locais;
            Pendencias = resultado.Pendencias;
            Avisos = grades.Alturas.Avisos;
        }

        private DesviosCalculados(PedidoDeAnalise pedido, LocalDeShaft local, DescidaReta descida)
        {
            _pedido = pedido;
            NoModelo = true;
            Candidatos = new[] { (local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()), descida) };
        }

        internal bool NoModelo { get; }

        internal void NenhumServiu(IReadOnlyList<LocalAnalisado> ordenados, bool tubosCruzados, ShaftExistente inserido)
        {
            Causa = CausaDaPlanta ?? CausaSemProposta.DasPosicoes(ordenados, tubosCruzados, inserido?.Codigo);
            Inserido = inserido;
            if (tubosCruzados)
                Cruzados = ordenados.Where(l => l.Viavel && l.Descida.ChegaAoFim && l.Descida.DeFora.Count == 0 &&
                    l.Verificacao.JaInserido == null).ToList();
        }

        /// <summary>A volta de um tubo no outro sem as outras origens no andar, ou nulo. Traçar custa as grades do andar inteiro, que a
        /// repetição não monta: só traça de novo quando mudam as posições vagas.</summary>
        internal LocalAnalisado VoltaGuardada(IReadOnlyList<LocalAnalisado> vagos, Func<LocalAnalisado> tracar)
        {
            if (_vagos?.SequenceEqual(vagos) != true) (_volta, _vagos) = (tracar(), vagos);
            return _volta;
        }

        /// <summary>As rotas até o shaft que já está no modelo, sem procurar outro lugar.</summary>
        internal static ResultadoDaAnalise AteOShaft(PedidoDeAnalise pedido, LocalDeShaft local, DescidaReta descida,
            GradesDaTransicao grades, CancellationToken cancelar) =>
            AnaliseDeShafts.Executar(pedido, null, cancelar, null, grades, grupo: new DesviosCalculados(pedido, local, descida));

        private bool MesmaPlanta(PedidoDeAnalise novo, IReadOnlyList<Ponto> eixos)
        {
            if (_pedido.Analisado != novo.Analisado ||
                !_pedido.Prumadas.Select(Dados).SequenceEqual(novo.Prumadas.Select(Dados)) ||
                !_eixos.SequenceEqual(eixos) || !RegiaoEmPlanta.Iguais(_pedido.AreasSemTubo, novo.AreasSemTubo)) return false;
            var a = _pedido.Descida;
            var b = novo.Descida;
            return a.Saida.NoSolo == b.Saida.NoSolo && a.Saida.NivelMm == b.Saida.NivelMm &&
                a.Saida.Pavimento == b.Saida.Pavimento && MesmoPiso(a.Analisado, b.Analisado) &&
                a.Pavimentos.Count == b.Pavimentos.Count && a.Pavimentos.Zip(b.Pavimentos, MesmoPiso).All(igual => igual) &&
                _pedido.Existentes.Count == novo.Existentes.Count && _pedido.Existentes.Zip(novo.Existentes,
                    (x, y) => x.Situacao == y.Situacao && x.Codigo == y.Codigo && x.Retangulo.SequenceEqual(y.Retangulo)).All(igual => igual);
        }

        private static (string, RedeDaPrumada, Ponto, double, double, double) Dados(PrumadaDeEntrada p) =>
            (p.Nome, p.Rede, p.Ponto, p.DnMm, p.DiametroExternoDoDesvioMm, p.DeclividadePercentual);

        private static bool MesmoPiso(PavimentoDaDescida a, PavimentoDaDescida b) => a.Pavimento == b.Pavimento &&
            a.Nome == b.Nome && RegiaoEmPlanta.Iguais(a.AreasSemShaft, b.AreasSemShaft) && RegiaoEmPlanta.Iguais(a.Vagas, b.Vagas) &&
            a.Pecas.SequenceEqual(b.Pecas);
    }
}
