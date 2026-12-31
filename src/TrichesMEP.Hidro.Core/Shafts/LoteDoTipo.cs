using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Os shafts de um andar que entram juntos, com a análise de onde vieram.</summary>
    public sealed class ParteDoLote
    {
        public ParteDoLote(int planta, IReadOnlyList<ShaftAInserir> shafts, IReadOnlyList<PrumadaDeEntrada> prumadas,
            ResultadoDaAnalise resultado)
        {
            Planta = planta; Shafts = shafts; Prumadas = prumadas; Resultado = resultado;
        }

        /// <summary>Zero no pavimento analisado. O pavimento i de <see cref="CaminhoDaDescida.Pavimentos"/> é a planta i + 1.</summary>
        public int Planta { get; }
        public IReadOnlyList<ShaftAInserir> Shafts { get; }
        /// <summary>As da análise de onde a parte vem. Vazia no tipo, em que valem os tubos de cada lugar.</summary>
        public IReadOnlyList<PrumadaDeEntrada> Prumadas { get; }
        public ResultadoDaAnalise Resultado { get; }
    }

    /// <summary>Os lugares marcados no tipo e as reservas de desvio que o plano propõe para eles e para os que já estão no modelo. Entram
    /// todos, ou nenhum.</summary>
    public sealed class LoteDoTipo
    {
        private readonly ResultadoDaAnalise _tipo;
        private readonly CaminhoDaDescida _caminho;

        /// <param name="tipo">Com o plano das transições.</param>
        /// <param name="marcados">Vazia quando só faltam as reservas de quem já está no modelo.</param>
        public LoteDoTipo(ResultadoDaAnalise tipo, IReadOnlyList<LocalAnalisado> marcados)
        {
            _tipo = tipo;
            Marcados = marcados;
            _caminho = tipo.Locais.Select(l => l.Descida?.Caminho).FirstOrDefault(c => c != null);
            var prontos = tipo.Locais.Where(l => l.Verificacao.JaInserido != null).Concat(marcados).ToList();
            bool Entra(OpcaoDeTransicao o) => o.Origens.All(origem => prontos.Any(l => l.Lugar == origem.Lugar));
            // Quem está no modelo não tem marca para tirar: na dúvida, a reserva fica para uma escolha à parte.
            bool Duvidosa(OpcaoDeTransicao o) => prontos.Any(l => l.Verificacao.SoPeloLugar != null && o.Origens.Any(origem => origem.Lugar == l.Lugar) &&
                (Conferir(l) != null || tipo.SemDono.Any(s => s.Indice < l.Descida.Vencidos)));
            var propostas = prontos.Select(tipo.Plano.Para).Where(o => o != null && !o.NoModelo).Distinct().OrderBy(o => o.Indice).ToList();
            Reservas = propostas.Where(o => Entra(o) && !Duvidosa(o)).ToList().AsReadOnly();
            Duvidosas = propostas.Where(o => Entra(o) && Duvidosa(o)).ToList();
            var andares = propostas.SelectMany(o => o.Origens).Select(l => l.Descida.Vencidos).DefaultIfEmpty().Max();
            SemDono = tipo.SemDono.Where(s => s.Indice < andares).ToList();
            AConferir = prontos.Where(l => propostas.Contains(tipo.Plano.Para(l))).Select(Conferir).Where(t => t != null).ToList();
            SemMarca = propostas.Where(o => !Entra(o))
                .Select(o => (o, o.Origens.Where(origem => prontos.All(l => l.Lugar != origem.Lugar)).ToList())).ToList();
            // Dos que já estão no modelo, outra linha pode ser do mesmo shaft: Meu ponto no lugar de um aparelho, ou outro canto.
            SemProposta = prontos.Where(l => l.Descida?.Situacao == SituacaoDaDescida.Para && tipo.Plano.Para(l) == null &&
                (l.Verificacao.JaInserido == null || !l.Lugar.SegundaLinha && !prontos.Any(outra =>
                    outra.Verificacao.JaInserido == l.Verificacao.JaInserido && tipo.Plano.Para(outra) != null))).ToList();
        }

        // O que a análise avisou sobre o shaft que está nesta linha.
        private static string Conferir(LocalAnalisado linha) =>
            linha.Fatos.FirstOrDefault(f => f.Motivo == MotivoDoFato.InseridoAConferir)?.Texto;

        public IReadOnlyList<LocalAnalisado> Marcados { get; }
        /// <summary>De cima para baixo. A reserva comum a duas origens aparece uma vez.</summary>
        public IReadOnlyList<OpcaoDeTransicao> Reservas { get; }
        /// <summary>As reservas comuns que ficam de fora, com as origens que não estão marcadas nem inseridas.</summary>
        internal IReadOnlyList<(OpcaoDeTransicao Reserva, List<LocalAnalisado> Faltam)> SemMarca { get; }
        /// <summary>As que ficam de fora porque o shaft do modelo pode ser de outro aparelho, ou porque a reserva pode já existir.</summary>
        internal IReadOnlyList<OpcaoDeTransicao> Duvidosas { get; }
        /// <summary>Os shafts que podem já ser uma das reservas.</summary>
        internal IReadOnlyList<(int Indice, ShaftExistente Shaft)> SemDono { get; }
        /// <summary>O que conferir nos shafts do tipo que já estão no modelo.</summary>
        internal IReadOnlyList<string> AConferir { get; }
        /// <summary>Os marcados e os do modelo que param no caminho e para os quais o plano não achou desvio.</summary>
        internal IReadOnlyList<LocalAnalisado> SemProposta { get; }

        /// <summary>Quantos shafts e quantas reservas, em que andares.</summary>
        public string Pergunta => TextoDoLote.Pergunta(this, _caminho);
        /// <summary>O que está pendente, para ler antes de responder.</summary>
        public string Pendente => TextoDoLote.Pendente(this, _tipo, _caminho);
        /// <summary>O desvio que não entra, e por quê. Nulo quando entram todos.</summary>
        public string Falta => TextoDoLote.Falta(this);

        /// <summary>Confere cada andar com o modelo de agora. O que não puder entrar recusa o lote inteiro, com
        /// <see cref="InvalidOperationException"/> e o nome do lugar.</summary>
        /// <param name="codigosEmUso">Os do projeto inteiro, em qualquer situação.</param>
        /// <param name="doModelo">Os shafts de todos os níveis no momento da inserção.</param>
        /// <param name="nivel">A cota de agora e os shafts do nível da planta. Nula a cota do nível apagado.</param>
        /// <param name="notas">As pendências e os avisos da leitura, da planta até a saída.</param>
        public IReadOnlyList<ParteDoLote> Preparar(IEnumerable<string> codigosEmUso, IReadOnlyList<ShaftExistente> doModelo,
            Func<int, (double? CotaMm, IReadOnlyList<ShaftExistente> Existentes)> nivel,
            Func<int, (IReadOnlyList<string> Pendencias, IReadOnlyList<string> Avisos)> notas)
        {
            var emUso = codigosEmUso.ToList();
            var partes = new List<ParteDoLote>();
            void Juntar(int planta, IReadOnlyList<LocalAnalisado> locais, IReadOnlyList<ShaftExistente> noNivel,
                IReadOnlyList<PrumadaDeEntrada> prumadas, ResultadoDaAnalise resultado, IdentidadeDoShaft identidade)
            {
                var shafts = ShaftAInserir.Preparar(locais, emUso, noNivel, resultado.AlturasDoAnalisado, identidade, doModelo);
                emUso.AddRange(shafts.Select(s => s.Codigo));
                partes.Add(new ParteDoLote(planta, shafts, prumadas, resultado));
            }
            IReadOnlyList<ShaftExistente> No(int planta, PavimentoDaDescida andar)
            {
                var (cotaMm, noNivel) = nivel(planta);
                if (!(Math.Abs((cotaMm ?? double.NaN) - andar.Pavimento.NivelMm) <= Medida.Epsilon))
                    throw new InvalidOperationException($"O nível de {andar.Nome} mudou de cota ou foi apagado. Analise de novo.");
                return noNivel;
            }

            Juntar(0, Marcados, No(0, _caminho.Analisado), Array.Empty<PrumadaDeEntrada>(), _tipo, null);
            // Nada entra no modelo antes de o lote inteiro estar conferido: as reservas do andar, seguidas na lista, valem a mesma leitura.
            int lida = 0;
            IReadOnlyList<ShaftExistente> noNivel = null;
            (IReadOnlyList<string> Pendencias, IReadOnlyList<string> Avisos) doAndar = default;
            foreach (var reserva in Reservas)
            {
                try
                {
                    int planta = reserva.Indice + 1;
                    if (planta != lida)
                    {
                        noNivel = No(planta, reserva.Local.Descida.Caminho.Analisado);
                        doAndar = notas(planta);
                        lida = planta;
                    }
                    // Na transição, o usuário compara lugares que se cruzam. O lote grava sem mostrar cada um.
                    if (noNivel.FirstOrDefault(s => s.Situacao != SituacaoDoShaft.Descartado && reserva.Local.Local.Sobrepoe(s.Retangulo))
                        is ShaftExistente ocupa)
                        throw new InvalidOperationException($"{TextoDosInseridos.Codigo(ocupa.Codigo)} já ocupa o lugar. Marque-o como " +
                            $"Descartado ou {(Marcados.Any(l => _tipo.Plano.Para(l) == reserva) ? "desmarque este lugar" : "analise de novo")}.");
                    Juntar(planta, new[] { reserva.Local }, noNivel, reserva.Prumadas, ComoNaTransicao(reserva, noNivel, doAndar),
                        TubosDaTransicao.DoPlano(reserva).Identidade(null));
                }
                catch (InvalidOperationException recusa)
                {
                    throw new InvalidOperationException(TextoDoLote.Recusa(reserva, recusa.Message), recusa);
                }
            }
            return partes;
        }

        // O pedido que a transição faria no andar. A curva só entra nas rotas, que o plano já tem.
        private ResultadoDaAnalise ComoNaTransicao(OpcaoDeTransicao reserva, IReadOnlyList<ShaftExistente> existentes,
            (IReadOnlyList<string> Pendencias, IReadOnlyList<string> Avisos) notas)
        {
            var caminho = reserva.Local.Descida.Caminho;
            var andar = caminho.Analisado;
            var alturas = _tipo.Classes.Alturas(reserva);
            var pedido = new PedidoDeAnalise(andar.Pavimento, null, alturas.Informadas, null, reserva.Prumadas,
                reserva.Local.Local.Dimensoes, AnaliseDeShafts.DescidaPadraoMm, andar.AreasSemShaft.Concat(andar.Vagas).ToList(),
                caminho.AreasSemTubo, Array.Empty<RegiaoEmPlanta>(), existentes, Array.Empty<Ponto>(), notas.Pendencias, notas.Avisos,
                caminho);
            return AnaliseDeShafts.DaProposta(pedido, reserva.Local, alturas);
        }

        /// <summary>O tipo depois que o lote entrou: os marcados e as reservas, com o código de cada um.</summary>
        /// <param name="codigos">Os que ficaram nas famílias, na ordem de <see cref="Preparar"/>: os marcados e depois as reservas.</param>
        public ResultadoDaAnalise Inserido(IReadOnlyList<string> codigos) => _tipo
            .ComInseridos(Marcados.Zip(codigos, (local, codigo) => (local, codigo)).ToDictionary(p => p.local, p => p.codigo))
            .ComReservas(Reservas.Zip(codigos.Skip(Marcados.Count),
                (reserva, codigo) => TubosDaTransicao.DoPlano(reserva).Inserida(reserva.Local, codigo, reserva.Prumadas)).ToList());
    }
}
