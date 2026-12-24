using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Junta os candidatos, as rotas e a queda numa lista de locais em ordem. É a entrada do add-in no cálculo, e os
    /// textos daqui vão direto para a janela.</summary>
    public static class AnaliseDeShafts
    {
        public const double DescidaPadraoMm = 80;

        private const double FaixaDeComprimentoMm = 500;
        private const double EntreLocaisDaFaceMm = 500;
        private const double SobraQueAvisaMm = 20;
        private const int LocaisNaLista = 20;
        private const string Destino = "destino";

        /// <summary>O que o usuário precisa fazer antes de analisar; nulo quando pode. Mede as alturas dos pavimentos.</summary>
        public static string MotivoParaNaoAnalisar(PedidoDeAnalise pedido) =>
            MotivoDoPedido(pedido) ?? MotivoDasAlturas(AlturasDoAnalisado(pedido), AlturasDoAbaixo(pedido));

        /// <summary>Recusa com <see cref="InvalidOperationException"/> e o texto para o usuário quando não pode analisar,
        /// quando uma prumada fica presa ou sem entreforro para sair e quando nenhum destino tem espaço para o tubo.</summary>
        /// <param name="progresso">Fração concluída, de 0 a 1. Pode ser nulo.</param>
        public static ResultadoDaAnalise Executar(PedidoDeAnalise pedido, IProgress<double> progresso, CancellationToken cancelar)
        {
            Recusar(MotivoDoPedido(pedido));
            // Uma por pavimento: sem pé-direito informado, medir as alturas custa perto de meio segundo.
            AlturasDoPavimento alturas = AlturasDoAnalisado(pedido), alturasDoAbaixo = AlturasDoAbaixo(pedido);
            Recusar(MotivoDasAlturas(alturas, alturasDoAbaixo));

            List<PrumadaDeEntrada> comRota = pedido.Prumadas.Where(p => p.TemRota).ToList();
            List<Ponto> pontos = comRota.Select(p => p.Ponto).ToList();
            List<string> avisos = AvisosDoPedido(pedido, alturas, alturasDoAbaixo, comRota);
            int etapas = comRota.Count + (alturasDoAbaixo == null ? 1 : 2), feitas = 0;
            void Avancar()
            {
                cancelar.ThrowIfCancellationRequested();
                progresso?.Report(++feitas / (double)etapas);
            }

            // A geometria vem primeiro: só o local que passa nela vai às rotas.
            var gerador = new GeradorDeCandidatos(pedido.Analisado, pedido.Abaixo,
                pedido.AreasSemShaft.Concat(pedido.AreasSemTubo).ToList(), pedido.Existentes, pedido.Prumadas);
            List<LocalEmAnalise> locais = gerador.Gerar(pedido.Dimensoes)
                .Concat(pedido.PontosDoUsuario.Select(p => gerador.DoUsuario(p, pedido.Dimensoes)))
                .Select(l => new LocalEmAnalise(l, gerador.Verificar(l))).ToList();
            Avancar();

            // Uma busca por vez na memória. A grade, que custa mais que a busca, serve a todas as prumadas do mesmo diâmetro.
            var grades = new Dictionary<double, GradeDeRotas>();
            foreach (PrumadaDeEntrada prumada in comRota)
            {
                if (!grades.TryGetValue(prumada.DiametroExternoDoDesvioMm, out GradeDeRotas grade))
                    grades[prumada.DiametroExternoDoDesvioMm] = grade = new GradeDeRotas(pedido.Analisado, alturas, pedido.AreasSemTubo, pontos,
                        prumada.DiametroExternoDoDesvioMm, pedido.DescidaDaCurvaMm);
                BuscaDeRotas busca = BuscaDeRotas.DaPrumada(grade, prumada.Ponto, prumada.DeclividadePercentual, cancelar);
                if (!busca.TemPartida)
                    // Com o entreforro baixo, o defeito é do pavimento, e conferir o ponto da prumada não resolve.
                    throw new InvalidOperationException(
                        EntreforroBaixo(alturas, prumada, pedido.DescidaDaCurvaMm) is string entreforro
                            ? $"A prumada {prumada.Nome} não tem por onde sair. {entreforro}"
                            : $"A prumada {prumada.Nome} está presa: não há espaço livre para o tubo perto dela. Confira a laje " +
                              "e o forro nesse ponto.");
                if (busca.PartidaDeslocada)
                    avisos.Add($"A prumada {prumada.Nome} não tem espaço livre onde está: a rota dela parte do mais próximo.");
                foreach (LocalEmAnalise local in locais.Where(l => l.Viavel))
                    if (local.Rotear(busca, prumada.Nome) is Rota rota) local.Trecho1.Add(rota);
                Avancar();
            }
            if (alturasDoAbaixo != null)
            {
                var grade = new GradeDeRotas(pedido.Abaixo, alturasDoAbaixo, pedido.AreasSemTubo, pontos,
                    comRota.Max(p => p.DiametroExternoDoDesvioMm), pedido.DescidaDaCurvaMm);
                BuscaDeRotas busca = BuscaDeRotas.DoDestino(grade, pedido.Destinos, comRota.Max(p => p.DeclividadePercentual), cancelar);
                if (!busca.TemPartida)
                    throw new InvalidOperationException("Nenhum destino tem espaço livre para o tubo no pavimento de baixo. " +
                        "Aumente a área do destino ou mude-a de lugar.");
                foreach (LocalEmAnalise local in locais.Where(l => l.Viavel)) local.Trecho2 = local.Rotear(busca, Destino);
                Avancar();
            }

            IReadOnlyList<LocalAnalisado> ordenados = Ordenar(locais.Select(l => l.Fechar()));
            return new ResultadoDaAnalise(ManterNaLista(ordenados), ordenados.Where(l => !l.Viavel && !l.Local.DoUsuario).ToList(),
                pedido.PendenciasDaLeitura.Concat(PendenciasDaEstrutura(pedido.Analisado)).ToList(), avisos);
        }

        /// <summary>Viáveis antes dos reprovados; depois a faixa de comprimento, a maior sobra, o menor comprimento e a posição.
        /// Os números entram sem o ruído da conta, que não pode decidir entre dois locais simétricos.</summary>
        public static IReadOnlyList<LocalAnalisado> Ordenar(IEnumerable<LocalAnalisado> locais) => locais
            .OrderBy(l => !l.Viavel)
            .ThenBy(l => Math.Floor(Medida.SemRuido(l.ComprimentoMm ?? 0) / FaixaDeComprimentoMm))
            .ThenByDescending(l => Medida.SemRuido(l.SobraMm ?? 0))
            .ThenBy(l => Medida.SemRuido(l.ComprimentoMm ?? 0))
            .ThenBy(l => Medida.SemRuido(l.Local.Centro.X)).ThenBy(l => Medida.SemRuido(l.Local.Centro.Y)).ToList().AsReadOnly();

        // O que não depende das alturas, que custam para medir.
        private static string MotivoDoPedido(PedidoDeAnalise pedido)
        {
            if (!pedido.Prumadas.Any(p => p.TemRota))
                return "Indique ao menos uma prumada de esgoto, gordura ou serviço. A de ventilação só ocupa espaço no shaft.";
            if (!Medida.Finito(pedido.DescidaDaCurvaMm) || pedido.DescidaDaCurvaMm < 0)
                return "A descida da curva precisa ser de zero ou mais milímetros.";
            if (pedido.Dimensoes.DoTuboABordaMm(pedido.Prumadas) < 0)
                return $"Os tubos não cabem no shaft de {Numero(pedido.Dimensoes.LarguraMm)} × {Numero(pedido.Dimensoes.ProfundidadeMm)} mm. " +
                    $"O mínimo, com eles encostados, é {Numero(pedido.Prumadas.Sum(p => p.DiametroExternoDoDesvioMm))} × " +
                    $"{Numero(pedido.Prumadas.Max(p => p.DiametroExternoDoDesvioMm))} mm.";
            if (pedido.Destinos.Count > 0 && pedido.Abaixo == null)
                return "O destino fica no pavimento de baixo, que não foi lido. Indique o nível de baixo ou tire o destino.";
            return SemContorno(pedido.Analisado, "pavimento analisado") ??
                (pedido.Destinos.Count > 0 ? SemContorno(pedido.Abaixo, "pavimento de baixo") : null);
        }

        private static string SemContorno(PavimentoLido pavimento, string nome) => pavimento.CoberturaDoTeto.Count > 0 ? null :
            $"Nenhuma laje do teto, piso ou forro foi lido no {nome}: falta o contorno do prédio. Confira os vínculos e o papel " +
            "de cada um.";

        private static AlturasDoPavimento AlturasDoAnalisado(PedidoDeAnalise pedido) =>
            new AlturasDoPavimento(pedido.Analisado, pedido.AlturasDoAnalisado);

        // Nulas sem destino: o pavimento de baixo só tem rota no trecho 2.
        private static AlturasDoPavimento AlturasDoAbaixo(PedidoDeAnalise pedido) =>
            pedido.Destinos.Count > 0 ? new AlturasDoPavimento(pedido.Abaixo, pedido.AlturasDoAbaixo) : null;

        private static string MotivoDasAlturas(AlturasDoPavimento analisado, AlturasDoPavimento abaixo) =>
            MotivoDasAlturas(analisado, "pavimento analisado") ?? (abaixo == null ? null : MotivoDasAlturas(abaixo, "pavimento de baixo"));

        private static string MotivoDasAlturas(AlturasDoPavimento alturas, string nome)
        {
            if (alturas.FaltaAlturaAteALaje)
                return $"Nenhuma laje foi lida no teto do {nome}. Informe a altura do piso acabado até a laje.";
            if (alturas.FaltaPeDireito) return $"Falta forro em parte do {nome}. Informe o pé-direito.";
            // Engano comum: a altura até a laje digitada no lugar do pé-direito.
            if (!(alturas.Entreforro?.MaximoMm > 0))
                return $"No {nome}, o forro ficou acima do fundo da laje em toda parte. Confira as alturas.";
            return null;
        }

        private static void Recusar(string motivo)
        {
            if (motivo != null) throw new InvalidOperationException(motivo);
        }

        private static List<string> AvisosDoPedido(PedidoDeAnalise pedido, AlturasDoPavimento alturas, AlturasDoPavimento alturasDoAbaixo,
            IReadOnlyList<PrumadaDeEntrada> comRota)
        {
            var avisos = new List<string>(alturas.Avisos);
            if (alturasDoAbaixo != null) avisos.AddRange(alturasDoAbaixo.Avisos.Select(a => "Pavimento de baixo: " + a));
            string[] ventilacao = pedido.Prumadas.Where(p => !p.TemRota).Select(p => p.Nome).ToArray();
            if (ventilacao.Length > 0)
                avisos.Add($"A ventilação não foi traçada e só ocupa espaço no shaft: {string.Join(", ", ventilacao)}.");

            // É aviso, e não recusa, porque o maior entreforro vem de uma amostra do pavimento.
            string entreforro = EntreforroBaixo(alturas, comRota.OrderByDescending(p => p.DiametroExternoDoDesvioMm)
                .ThenByDescending(p => p.DeclividadePercentual).First(), pedido.DescidaDaCurvaMm);
            if (entreforro != null) avisos.Add(entreforro);
            return avisos;
        }

        /// <summary>O entreforro que há, o que o tubo precisa na saída da prumada e a queda por metro; nulo quando o maior
        /// entreforro do pavimento basta na saída.</summary>
        private static string EntreforroBaixo(AlturasDoPavimento alturas, PrumadaDeEntrada prumada, double descidaDaCurvaMm)
        {
            // Acima do tubo, a descida da curva ou a folga que ele guarda da laje, a maior; abaixo, a folga do forro.
            double naSaidaMm = prumada.DiametroExternoDoDesvioMm + Math.Max(descidaDaCurvaMm, GradeDeRotas.FolgaDeObstaculoMm) +
                GradeDeRotas.FolgaDeObstaculoMm;
            return alturas.Entreforro.MaximoMm >= naSaidaMm ? null :
                $"O maior entreforro do pavimento tem {Numero(alturas.Entreforro.MaximoMm)} mm. O tubo de " +
                $"{Numero(prumada.DiametroExternoDoDesvioMm)} mm precisa de {Numero(naSaidaMm)} mm na saída da prumada e de mais " +
                $"{Numero(prumada.DeclividadePercentual * 10)} mm por metro de rota.";
        }

        private static IEnumerable<string> PendenciasDaEstrutura(PavimentoLido analisado)
        {
            if (analisado.LajesDoTeto.Count == 0)
                yield return "Nenhuma laje do teto lida: o fundo da laje e o contorno do prédio não foram conferidos.";
            if (analisado.VigasDoTeto.Count == 0)
                yield return "Nenhuma viga do teto lida: as rotas não foram conferidas contra vigas.";
            if (analisado.LajesDoPiso.Count == 0)
                yield return "Nenhuma laje do piso lida: a borda e as aberturas da laje sob o shaft não foram conferidas.";
            if (analisado.VigasDoPiso.Count == 0)
                yield return "Nenhuma viga do piso lida: a descida do shaft não foi conferida contra vigas.";
        }

        // Percorre em ordem: do achado sai o que está no lugar de um já mantido, em qualquer apoio, o vizinho de um já
        // mantido na mesma face e o que passa do limite. O ponto do usuário fica sempre, mesmo reprovado.
        private static List<LocalAnalisado> ManterNaLista(IReadOnlyList<LocalAnalisado> ordenados)
        {
            List<LocalDeShaft> viaveisDoUsuario = ordenados.Where(l => l.Viavel && l.Local.DoUsuario).Select(l => l.Local).ToList();
            var lista = new List<LocalAnalisado>();
            var achados = new List<LocalDeShaft>();
            foreach (LocalAnalisado analisado in ordenados)
            {
                LocalDeShaft local = analisado.Local;
                if (local.DoUsuario) { lista.Add(analisado); continue; }
                if (!analisado.Viavel || achados.Count == LocaisNaLista || achados.Any(a => a.Coincide(local.Retangulo) ||
                    (a.Apoio == local.Apoio && a.Face == local.Face &&
                        Medida.Horizontal(a.Centro, local.Centro) < EntreLocaisDaFaceMm - Medida.Epsilon))) continue;
                achados.Add(local);
                // No lugar de um ponto do usuário, o achado conta no limite e tira os vizinhos, mas a linha é a do ponto.
                if (!viaveisDoUsuario.Any(u => u.Coincide(local.Retangulo))) lista.Add(analisado);
            }
            return lista;
        }

        /// <summary>Um local enquanto as buscas passam por ele.</summary>
        private sealed class LocalEmAnalise
        {
            private readonly LocalDeShaft _local;
            private VerificacaoDoLocal _verificacao;

            public LocalEmAnalise(LocalDeShaft local, VerificacaoDoLocal verificacao) { _local = local; _verificacao = verificacao; }

            public List<Rota> Trecho1 { get; } = new List<Rota>();
            public Rota Trecho2 { get; set; }
            public bool Viavel => _verificacao.Motivo == MotivoDeDescarte.Nenhum;

            /// <summary>A rota da busca até o local. Sem ela, nula: o local fica reprovado, com a referência de quem falhou, e
            /// perde as rotas que já tinha.</summary>
            public Rota Rotear(BuscaDeRotas busca, string referencia)
            {
                ResultadoDaBusca resultado = busca.Ate(_local.Retangulo);
                if (resultado.Situacao == SituacaoDaBusca.ComRota) return resultado.Rota;
                _verificacao = new VerificacaoDoLocal(resultado.Situacao == SituacaoDaBusca.SemRota
                    ? MotivoDeDescarte.SemRota : MotivoDeDescarte.SemQueda, referencia, _verificacao.JaInserido, _verificacao.Avisos);
                Trecho1.Clear();
                return null;
            }

            public LocalAnalisado Fechar()
            {
                var analisado = new LocalAnalisado(_local, _verificacao, Trecho1, Trecho2, _verificacao.Avisos);
                // A sobra traz o ruído da conta: 20 mm exatos não avisam.
                return analisado.SobraMm < SobraQueAvisaMm - Medida.Epsilon
                    ? new LocalAnalisado(_local, _verificacao, Trecho1, Trecho2, _verificacao.Avisos.Append(
                        $"Sobra de queda de só {Numero(analisado.SobraMm.Value, "0.#")} mm: confira o forro e as vigas no caminho.").ToList())
                    : analisado;
            }
        }
    }
}
