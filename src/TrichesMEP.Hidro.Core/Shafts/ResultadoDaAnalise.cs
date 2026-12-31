using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Um local depois da análise: a conferência dele e, quando é viável, as rotas e as medidas da lista.</summary>
    public sealed class LocalAnalisado
    {
        private readonly int _redes;

        /// <param name="trecho1">Uma rota por prumada. Vazio no local reprovado.</param>
        /// <param name="trecho2">Nulo sem destino e no local reprovado.</param>
        /// <param name="avisos">Os da verificação e os da análise.</param>
        /// <param name="redes">Quantas seguem até o destino, cada uma com um tubo no trecho 2.</param>
        /// <param name="descida">Nula com destino, sem a saída do esgoto informada e no local reprovado.</param>
        public LocalAnalisado(LocalDeShaft local, VerificacaoDoLocal verificacao, IReadOnlyList<Rota> trecho1, Rota trecho2,
            IReadOnlyList<string> avisos, int redes, DescidaReta descida = null, LugarNoTipo lugar = null)
            : this(local, verificacao, trecho1, trecho2, FatoDoShaft.DosTextos(avisos), redes, descida, lugar) { }

        internal LocalAnalisado(LocalDeShaft local, VerificacaoDoLocal verificacao, IReadOnlyList<Rota> trecho1, Rota trecho2,
            IReadOnlyList<FatoDoShaft> fatos, int redes, DescidaReta descida = null, LugarNoTipo lugar = null)
        {
            if (verificacao.Motivo != MotivoDeDescarte.Nenhum && (trecho1.Count > 0 || trecho2 != null || descida != null))
                throw new ArgumentException("O local reprovado não tem rota nem descida.");
            Local = local; Verificacao = verificacao; Trecho2 = trecho2; Descida = descida; Lugar = lugar; _redes = redes;
            Trecho1 = trecho1.ToList().AsReadOnly(); Fatos = fatos; Avisos = fatos.Select(f => f.Texto).ToList().AsReadOnly();
            List<Rota> rotas = trecho2 == null ? Trecho1.ToList() : Trecho1.Append(trecho2).ToList();
            if (rotas.Count > 0) ComprimentoMm = Trecho1.Sum(r => r.ComprimentoMm) + redes * (trecho2?.ComprimentoMm ?? 0);
            SobraMm = rotas.Min(r => (double?)r.SobraMm);
            Vigas = rotas.SelectMany(r => r.Vigas).Distinct().ToList().AsReadOnly();
            Travessias = rotas.SelectMany(r => r.ParedesAtravessadas).Distinct().ToList().AsReadOnly();
        }

        public LocalDeShaft Local { get; }
        /// <summary>Com os motivos geométricos e os da rota: sem rota e sem queda.</summary>
        public VerificacaoDoLocal Verificacao { get; }
        public IReadOnlyList<Rota> Trecho1 { get; }
        public Rota Trecho2 { get; }
        public IReadOnlyList<string> Avisos { get; }
        /// <summary>Os avisos, cada um com o que falta para o shaft existir.</summary>
        internal IReadOnlyList<FatoDoShaft> Fatos { get; }
        /// <summary>Soma dos trechos, em planta, com o trecho 2 uma vez por rede. Nulo no local reprovado, que não tem rota.</summary>
        public double? ComprimentoMm { get; }
        /// <summary>A menor entre os trechos. Negativa quando o forro do pavimento teria de baixar: é quanto falta. Nula no local
        /// reprovado.</summary>
        public double? SobraMm { get; }
        /// <summary>De todos os trechos, sem repetir.</summary>
        public IReadOnlyList<string> Vigas { get; }
        public IReadOnlyList<string> Travessias { get; }
        /// <summary>Até onde as prumadas descem retas neste lugar.</summary>
        public DescidaReta Descida { get; }
        /// <summary>O que os tubos encontram na laje de piso de cada pavimento que cruzam, de cima para baixo. O pavimento se repete
        /// quando eles encontram coisas diferentes, e a abertura só aparece quando é a de todos. Vazia sem descida.</summary>
        public IReadOnlyList<(string Pavimento, LajeNoShaft Laje)> LajesDaDescida() =>
            Descida?.Lajes() ?? Array.Empty<(string, LajeNoShaft)>();
        public LugarNoTipo Lugar { get; }
        public SimulacaoDoDesvio Simulacao { get; internal set; }
        /// <summary>Os de falta de folga onde as prumadas estão, que valem para qualquer rota que saia delas.</summary>
        internal IReadOnlyList<FatoDoShaft> FatosDaPartida { get; set; } = Array.Empty<FatoDoShaft>();
        internal int RecuoExtraEmDn { get; set; }
        /// <summary>Passou na geometria e tem todas as rotas com queda, mesmo que o forro tenha de baixar.</summary>
        public bool Viavel => Verificacao.Motivo == MotivoDeDescarte.Nenhum;

        /// <summary>A mesma linha do mesmo estudo, depois de refinar, de aceitar uma alternativa ou de inserir. Os tubos dentro do shaft
        /// e a descida podem ter mudado. A posição que a alternativa trocou vira segunda linha, e não é mais a mesma.</summary>
        public bool MesmaLinha(LocalAnalisado outra) => Local == outra.Local && Lugar?.SegundaLinha == outra.Lugar?.SegundaLinha;

        internal LocalAnalisado ComDescida(DescidaReta descida)
        {
            var ocupante = Verificacao.SoPeloLugar;
            if (ocupante == null) return new LocalAnalisado(Local, Verificacao, Trecho1, Trecho2, Fatos, _redes, descida, Lugar);
            // O aviso dele é dos tubos de antes, que podiam estar fora do shaft.
            var linha = new LocalAnalisado(Local, Verificacao, Trecho1, Trecho2,
                Fatos.Where(f => f.Motivo != MotivoDoFato.InseridoAConferir).ToList(), _redes, descida, Lugar);
            return linha.ComoInserido(Verificacao.JaInserido, LinhasDoTipo.AConferir(linha, ocupante), ocupante);
        }

        /// <param name="aviso">O que conferir no shaft inserido.</param>
        internal LocalAnalisado ComoInserido(string codigo, string aviso = null, ShaftExistente soPeloLugar = null) =>
            new LocalAnalisado(Local, Verificacao.ComoInserido(codigo, soPeloLugar), Trecho1, Trecho2,
                aviso == null ? Fatos : Fatos.Append(new FatoDoShaft(MotivoDoFato.InseridoAConferir, aviso)).ToList(), _redes, Descida, Lugar)
                { Simulacao = Simulacao, FatosDaPartida = FatosDaPartida };
    }

    public sealed class ResultadoDaAnalise
    {
        public ResultadoDaAnalise(IReadOnlyList<LocalAnalisado> locais, IReadOnlyList<LocalAnalisado> descartados,
            IReadOnlyList<string> pendencias, IReadOnlyList<string> avisos, AlturasDoPavimento alturasDoAnalisado,
            AlturasDoPavimento alturasDoAbaixo, string resumo = null)
        {
            Locais = locais.ToList().AsReadOnly(); Descartados = descartados.ToList().AsReadOnly();
            Pendencias = pendencias.ToList().AsReadOnly(); Avisos = avisos.ToList().AsReadOnly();
            AlturasDoAnalisado = alturasDoAnalisado; AlturasDoAbaixo = alturasDoAbaixo; Resumo = resumo;
        }

        /// <summary>Na ordem da lista: os viáveis, um por face, sem sobreposição e até o limite, e todos os pontos do usuário,
        /// mesmo reprovados. O local que bate num shaft sugerido já inserido não ocupa a face.</summary>
        public IReadOnlyList<LocalAnalisado> Locais { get; }
        /// <summary>Só locais achados. O que saiu pela face, por sobreposição ou pelo limite da lista não é descarte.</summary>
        public IReadOnlyList<LocalAnalisado> Descartados { get; }
        /// <summary>O que não pôde ser conferido: o que a leitura apontou e a laje, a viga ou a arquitetura que faltou.</summary>
        public IReadOnlyList<string> Pendencias { get; }
        /// <summary>Da leitura e da análise inteira, e não de um local.</summary>
        public IReadOnlyList<string> Avisos { get; }
        /// <summary>As que a análise mediu e usou. Medir de novo custaria até 1,5 s num pavimento grande.</summary>
        public AlturasDoPavimento AlturasDoAnalisado { get; }
        /// <summary>Nulas sem destino.</summary>
        public AlturasDoPavimento AlturasDoAbaixo { get; }
        public bool Conferido => Pendencias.Count == 0;
        public string Resumo { get; }
        public string Comparacao { get; internal set; }
        public PlanoDeTransicoes Plano { get; internal set; }
        internal Func<IProgress<double>, CancellationToken, RefinamentoDeShafts> Comparar { get; set; }
        internal RefinamentoDeShafts Estudo { get; set; }
        public bool PodeRefinar => Comparar != null;
        public bool PodeBuscarAlternativas => PodeRefinar && (Estudo?.AvisosDaBusca.Count > 0 || Locais.Any(l => ReservaNaLaje.SemSaida(l, Plano)));

        /// <summary>Procura posições para quem ficou sem saída, sem alterar a seleção em andamento.</summary>
        public RefinamentoDeShafts BuscarAlternativas(IProgress<double> progresso, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            if (!PodeBuscarAlternativas) throw new InvalidOperationException("Só há o que buscar quando uma posição fica sem saída no plano das transições.");
            return Refinar(null, cancelar).BuscarAlternativas(progresso, cancelar);
        }

        /// <summary>O que falta em cada lugar da seleção. Nulo sem o plano do pavimento.</summary>
        public QuadroDeShafts Quadro { get; internal set; }
        internal ClassesConferidas Classes { get; set; }
        /// <summary>Os shafts dos andares de baixo que podem já ser uma das reservas do plano, com o índice do pavimento no caminho.</summary>
        internal IReadOnlyList<(int Indice, ShaftExistente Shaft)> SemDono { get; set; } = Array.Empty<(int, ShaftExistente)>();
        /// <summary>A da posição principal. Nula sem plano ou em uma alternativa.</summary>
        public ClassificacaoDeShaft Classificacao(LocalAnalisado local) => Quadro?.De(local);
        public IReadOnlyList<AlteracaoDeShafts> AlteracoesAceitas { get; internal set; } = Array.Empty<AlteracaoDeShafts>();

        /// <summary>Compara as montagens sobre a leitura do plano. A seleção só muda ao aplicar o resultado.</summary>
        public RefinamentoDeShafts Refinar(IProgress<double> progresso, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            if (!PodeRefinar) throw new InvalidOperationException("Planeje as transições do pavimento antes de refinar.");
            return Comparar(progresso, cancelar);
        }

        /// <summary>O mesmo resultado, com os locais que acabaram de entrar no modelo marcados como já inseridos.</summary>
        /// <param name="codigos">O código de cada inserido.</param>
        public ResultadoDaAnalise ComInseridos(IReadOnlyDictionary<LocalAnalisado, string> codigos) =>
            Com(Locais.Select(l => codigos.TryGetValue(l, out string codigo) ? l.ComoInserido(codigo) : l).ToList(), Plano, Quadro, Classes);

        /// <summary>O mesmo estudo do tipo, com as reservas de transição que entraram no modelo depois dele. A origem de cada uma fica
        /// pronta. A proposta que ficou sem lugar sai do plano, que pede outra análise.</summary>
        /// <param name="inseridas">Já com o código, como em <see cref="TubosDaTransicao.Inserida"/>.</param>
        public ResultadoDaAnalise ComReservas(IReadOnlyList<OpcaoDeTransicao> inseridas) => ReservasInseridas.No(this, inseridas);

        // Sem Comparar: o que entrou no modelo não muda mais de lugar.
        internal ResultadoDaAnalise Com(IReadOnlyList<LocalAnalisado> locais, PlanoDeTransicoes plano, QuadroDeShafts quadro, ClassesConferidas classes) =>
            new ResultadoDaAnalise(locais, Descartados, Pendencias, Avisos, AlturasDoAnalisado, AlturasDoAbaixo, Resumo)
            { Comparacao = Comparacao, Plano = plano, Quadro = quadro, Classes = classes, SemDono = SemDono, Estudo = Estudo, AlteracoesAceitas = AlteracoesAceitas };
    }
}
