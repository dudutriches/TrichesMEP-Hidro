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
        private const double SobraQueAvisaMm = 20;
        internal const double RebaixoMaximoDoForroMm = 300;
        private const double DeclividadeMaximaPercentual = 5; // NBR 8160, 4.2.5.2
        private const int LocaisNaLista = 20;
        internal const string Destino = "destino"; // a referência do local que não alcança o destino
        private const string PavimentoAnalisado = "pavimento analisado", PavimentoDeBaixo = "pavimento de baixo";

        /// <summary>O que o usuário precisa fazer antes de analisar; nulo quando pode. Mede as alturas dos pavimentos.</summary>
        public static string MotivoParaNaoAnalisar(PedidoDeAnalise pedido) =>
            MotivoDoPedido(pedido) ?? MotivoDasAlturas(MedirAlturasDoAnalisado(pedido), MedirAlturasDoAbaixo(pedido));

        /// <summary>Recusa com <see cref="InvalidOperationException"/> e o texto para o usuário quando não pode analisar,
        /// quando uma prumada continua presa com o forro 300 mm mais baixo e quando nenhum destino tem espaço para o tubo. As
        /// recusas saem antes de qualquer rota. O cancelamento vence todas, menos a das alturas quando é pedido enquanto elas são
        /// medidas.</summary>
        /// <param name="progresso">Fração concluída, de 0 a 1. Pode ser nulo.</param>
        public static ResultadoDaAnalise Executar(PedidoDeAnalise pedido, IProgress<double> progresso, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            Recusar(MotivoDoPedido(pedido));
            // Uma por pavimento: sem pé-direito informado, medir as alturas custa perto de meio segundo.
            AlturasDoPavimento alturas = MedirAlturasDoAnalisado(pedido), alturasDoAbaixo = MedirAlturasDoAbaixo(pedido);
            Recusar(MotivoDasAlturas(alturas, alturasDoAbaixo));

            List<PrumadaDeEntrada> comRota = pedido.Prumadas.Where(p => p.TemRota).ToList();
            List<Ponto> pontos = comRota.Select(p => p.Ponto).ToList();
            List<double> diametrosMm = comRota.Select(p => p.DiametroExternoDoDesvioMm).Distinct().ToList();
            // No trecho 2 vai um tubo por rede. O comprimento conta todos; a rota é a de um só, de maior diâmetro e declividade.
            int redes = comRota.Select(p => p.Rede).Distinct().Count();
            var tuboDoTrecho2 = (DiametroMm: diametrosMm.Max(), DeclividadePercentual: comRota.Max(p => p.DeclividadePercentual));
            bool comDestino = TemDestino(pedido);
            // As grades, o gerador e as buscas.
            int etapas = diametrosMm.Count + 1 + comRota.Count + (comDestino ? 2 : 0), feitas = 0;
            void Avancar()
            {
                cancelar.ThrowIfCancellationRequested();
                progresso?.Report(++feitas / (double)etapas);
            }
            GradeDeRotas Grade(PavimentoLido pavimento, AlturasDoPavimento doPavimento, double diametroMm, double rebaixoDoForroMm = 0)
            {
                cancelar.ThrowIfCancellationRequested();
                return new GradeDeRotas(pavimento, doPavimento, pedido.AreasSemTubo, pontos, diametroMm, pedido.DescidaDaCurvaMm,
                    rebaixoDoForroMm);
            }

            // Todas as grades antes de qualquer busca, para a recusa não esperar as rotas e nomear todas as prumadas presas.
            // A grade, que custa mais que a busca, serve a todas as prumadas do mesmo diâmetro.
            var grades = new Dictionary<double, GradeDeRotas>();
            foreach (double diametroMm in diametrosMm)
            {
                grades[diametroMm] = Grade(pedido.Analisado, alturas, diametroMm);
                Avancar();
            }
            GradeDeRotas gradeDoAbaixo = null;
            if (comDestino)
            {
                gradeDoAbaixo = Grade(pedido.Abaixo, alturasDoAbaixo, tuboDoTrecho2.DiametroMm);
                Avancar();
            }
            // Feitas só quando alguma prumada falha com o forro de hoje.
            Dictionary<double, Lazy<GradeDeRotas>> gradesComForroBaixo = diametrosMm.ToDictionary(d => d,
                d => new Lazy<GradeDeRotas>(() => Grade(pedido.Analisado, alturas, d, RebaixoMaximoDoForroMm)));
            List<PrumadaDeEntrada> presas = comRota.Where(p =>
                !BuscaDeRotas.PrumadaTemPartida(grades[p.DiametroExternoDoDesvioMm], p.Ponto) &&
                !BuscaDeRotas.PrumadaTemPartida(gradesComForroBaixo[p.DiametroExternoDoDesvioMm].Value, p.Ponto)).ToList();
            // O cancelamento pedido durante a última grade também vence as recusas.
            cancelar.ThrowIfCancellationRequested();
            Recusar(MotivoDasPresas(presas));
            if (comDestino && !BuscaDeRotas.DestinoTemPartida(gradeDoAbaixo, pedido.Destinos))
                Recusar(MotivoDoDestinoSemEspaco(alturasDoAbaixo, tuboDoTrecho2, pedido.DescidaDaCurvaMm));

            List<string> avisos = AvisosDoPedido(pedido, alturas, alturasDoAbaixo, comRota, tuboDoTrecho2, redes);
            // A geometria vem primeiro: só o local que passa nela vai às rotas.
            var gerador = new GeradorDeCandidatos(pedido.Analisado, pedido.Abaixo, comDestino,
                pedido.AreasSemShaft.Concat(pedido.AreasSemTubo).ToList(), pedido.Existentes, pedido.Prumadas);
            IReadOnlyList<LocalDeShaft> achados = gerador.Gerar(pedido.Dimensoes);
            if (achados.Count == 0)
                avisos.Add($"Nenhum pilar ou parede tem face de {Numero(pedido.Dimensoes.LarguraMm)} mm ou mais: diminua a largura " +
                    "do shaft ou use Meu ponto.");
            List<LocalEmAnalise> locais = achados.Concat(pedido.PontosDoUsuario.Select(p => gerador.DoUsuario(p, pedido.Dimensoes)))
                .Select(l => new LocalEmAnalise(l, gerador.Verificar(l))).ToList();
            Avancar();

            foreach (PrumadaDeEntrada prumada in comRota)
            {
                string partidaDeslocada = RotearTrecho1(locais.Where(l => l.Viavel).ToList(), prumada,
                    grades[prumada.DiametroExternoDoDesvioMm], gradesComForroBaixo[prumada.DiametroExternoDoDesvioMm], cancelar);
                if (partidaDeslocada != null) avisos.Add(partidaDeslocada);
                Avancar();
            }
            if (comDestino)
            {
                BuscaDeRotas busca = BuscaDeRotas.DoDestino(gradeDoAbaixo, pedido.Destinos, tuboDoTrecho2.DeclividadePercentual, cancelar);
                foreach (LocalEmAnalise local in locais.Where(l => l.Viavel)) local.RotearTrecho2(busca);
                Avancar();
            }

            IReadOnlyList<LocalAnalisado> ordenados = Ordenar(locais.Select(l => l.Fechar(redes)));
            // As leituras dos dois pavimentos repetem o texto da mesma fonte: cada um sai uma vez só.
            return new ResultadoDaAnalise(ManterNaLista(ordenados, pedido.Existentes),
                ordenados.Where(l => !l.Viavel && !l.Local.DoUsuario).ToList(),
                pedido.PendenciasDaLeitura.Concat(PendenciasDaEstrutura(pedido)).Distinct().ToList(),
                pedido.AvisosDaLeitura.Concat(avisos).Distinct().ToList(), alturas, alturasDoAbaixo);
        }

        // O local a que a prumada chega com o forro de hoje fica com essa rota. Só os outros passam pela segunda busca, com o
        // forro mais baixo, e quem falha também nela sai com o motivo da primeira. Uma busca por vez na memória. Devolve o aviso
        // da partida deslocada, ou nulo: sem nenhuma rota com o forro de hoje, vale a partida da segunda busca.
        private static string RotearTrecho1(IReadOnlyList<LocalEmAnalise> viaveis, PrumadaDeEntrada prumada, GradeDeRotas grade,
            Lazy<GradeDeRotas> gradeComForroBaixo, CancellationToken cancelar)
        {
            BuscaDeRotas Buscar(GradeDeRotas naGrade) =>
                BuscaDeRotas.DaPrumada(naGrade, prumada.Ponto, prumada.DeclividadePercentual, cancelar);
            string AvisoDaPartida(BuscaDeRotas daPrumada) => !daPrumada.PartidaDeslocada ? null :
                $"A prumada {prumada.Nome} não tem espaço livre onde está: a folga de {Numero(GradeDeRotas.FolgaDeObstaculoMm)} mm só " +
                $"fica garantida depois de {Numero(daPrumada.DaPrumadaAPartidaMm, "0")} mm de rota.";

            BuscaDeRotas busca = Buscar(grade);
            string aviso = AvisoDaPartida(busca);
            var falhas = new List<(LocalEmAnalise Local, SituacaoDaBusca Situacao)>();
            foreach (LocalEmAnalise local in viaveis)
            {
                SituacaoDaBusca situacao = local.RotearTrecho1(busca);
                if (situacao != SituacaoDaBusca.ComRota) falhas.Add((local, situacao));
            }
            if (falhas.Count == 0) return aviso;

            busca = Buscar(gradeComForroBaixo.Value);
            foreach (var (local, situacao) in falhas)
                if (local.RotearTrecho1(busca) != SituacaoDaBusca.ComRota) local.Reprovar(situacao, prumada.Nome);
            return falhas.Count < viaveis.Count ? aviso : AvisoDaPartida(busca);
        }

        /// <summary>Os viáveis, os que pedem rebaixo do forro e os reprovados; em cada grupo, a faixa de comprimento, a maior
        /// sobra, o menor comprimento e a posição. Os números entram sem o ruído da conta, que não pode decidir entre dois locais
        /// simétricos.</summary>
        public static IReadOnlyList<LocalAnalisado> Ordenar(IEnumerable<LocalAnalisado> locais) => locais
            .OrderBy(l => !l.Viavel).ThenBy(l => l.SobraMm < 0)
            .ThenBy(l => Math.Floor(Medida.SemRuido(l.ComprimentoMm ?? 0) / FaixaDeComprimentoMm))
            .ThenByDescending(l => Medida.SemRuido(l.SobraMm ?? 0))
            .ThenBy(l => Medida.SemRuido(l.ComprimentoMm ?? 0))
            .ThenBy(l => Medida.SemRuido(l.Local.Centro.X)).ThenBy(l => Medida.SemRuido(l.Local.Centro.Y)).ToList().AsReadOnly();

        private static bool TemDestino(PedidoDeAnalise pedido) => pedido.Destinos.Count > 0;

        // O que não depende das alturas, que custam para medir.
        private static string MotivoDoPedido(PedidoDeAnalise pedido)
        {
            if (!pedido.Prumadas.Any(p => p.TemRota))
                return "Indique ao menos uma prumada de esgoto, gordura ou serviço. A de ventilação só ocupa espaço no shaft.";
            List<PrumadaDeEntrada> ingremes = pedido.Prumadas
                .Where(p => p.TemRota && p.DeclividadePercentual > DeclividadeMaximaPercentual).ToList();
            if (ingremes.Count > 0)
                return $"Declividade acima de {Numero(DeclividadeMaximaPercentual)}%, o máximo da NBR 8160 (4.2.5.2): {Nomes(ingremes)}.";
            if (!Medida.Finito(pedido.DescidaDaCurvaMm) || pedido.DescidaDaCurvaMm < 0)
                return "A descida da curva precisa ser de zero ou mais milímetros.";
            // A soma dos diâmetros traz o ruído da conta: o shaft exatamente no mínimo passa.
            if (pedido.Dimensoes.DoTuboABordaMm(pedido.Prumadas) < -Medida.Epsilon)
                return $"Os tubos não cabem no shaft de {Numero(pedido.Dimensoes.LarguraMm)} × {Numero(pedido.Dimensoes.ProfundidadeMm)} mm. " +
                    $"O mínimo, com eles encostados, é {Numero(pedido.Prumadas.Sum(p => p.DiametroExternoDoDesvioMm))} × " +
                    $"{Numero(pedido.Prumadas.Max(p => p.DiametroExternoDoDesvioMm))} mm.";
            if (TemDestino(pedido) && pedido.Abaixo == null)
                return $"O destino fica no {PavimentoDeBaixo}, que não foi lido. Indique o nível de baixo ou tire o destino.";
            return SemContorno(pedido.Analisado, PavimentoAnalisado) ??
                (TemDestino(pedido) ? SemContorno(pedido.Abaixo, PavimentoDeBaixo) : null);
        }

        private static string SemContorno(PavimentoLido pavimento, string nome) => pavimento.CoberturaDoTeto.Count > 0 ? null :
            $"Nenhuma laje do teto, piso ou forro foi lido no {nome}: falta o contorno do prédio. Confira os vínculos e o papel " +
            "de cada um.";

        private static AlturasDoPavimento MedirAlturasDoAnalisado(PedidoDeAnalise pedido) =>
            new AlturasDoPavimento(pedido.Analisado, pedido.AlturasDoAnalisado);

        // Nulas sem destino: o pavimento de baixo só tem rota no trecho 2.
        private static AlturasDoPavimento MedirAlturasDoAbaixo(PedidoDeAnalise pedido) =>
            TemDestino(pedido) ? new AlturasDoPavimento(pedido.Abaixo, pedido.AlturasDoAbaixo) : null;

        private static string MotivoDasAlturas(AlturasDoPavimento analisado, AlturasDoPavimento abaixo) =>
            MotivoDasAlturasDoPavimento(analisado, PavimentoAnalisado) ??
            (abaixo == null ? null : MotivoDasAlturasDoPavimento(abaixo, PavimentoDeBaixo));

        private static string MotivoDasAlturasDoPavimento(AlturasDoPavimento alturas, string nome)
        {
            if (alturas.FaltaAlturaAteALaje)
                return $"Nenhuma laje foi lida no teto do {nome}. Informe a altura do piso acabado até a laje.";
            if (alturas.FaltaPeDireito) return $"Há lugar sem forro lido no {nome}. Informe o pé-direito.";
            // Engano comum: a altura até a laje digitada no lugar do pé-direito.
            if (!(alturas.Entreforro?.MaximoMm > 0))
                return $"No {nome}, o forro ficou acima do fundo da laje em toda parte. Confira as alturas.";
            return null;
        }

        private static void Recusar(string motivo)
        {
            if (motivo != null) throw new InvalidOperationException(motivo);
        }

        private static string MotivoDasPresas(IReadOnlyList<PrumadaDeEntrada> presas) => presas.Count == 0 ? null :
            $"Prumada presa, sem espaço livre para o tubo por perto: {Nomes(presas)}. Confira ali a laje, o forro, pilar, parede " +
            "estrutural, escada e área sem tubo.";

        // Aumentar a área do destino não resolve quando o tubo não cabe em lugar nenhum do pavimento.
        private static string MotivoDoDestinoSemEspaco(AlturasDoPavimento alturasDoAbaixo,
            (double DiametroMm, double DeclividadePercentual) tubo, double descidaDaCurvaMm) =>
            EntreforroBaixo(alturasDoAbaixo, tubo, descidaDaCurvaMm) is string entreforro
                ? "O tubo não cabe em nenhum destino. " + entreforro
                : $"Nenhum destino tem espaço livre para o tubo no {PavimentoDeBaixo}. Aumente a área do destino ou mude-a de lugar.";

        private static List<string> AvisosDoPedido(PedidoDeAnalise pedido, AlturasDoPavimento alturas, AlturasDoPavimento alturasDoAbaixo,
            IReadOnlyList<PrumadaDeEntrada> comRota, (double DiametroMm, double DeclividadePercentual) tuboDoTrecho2, int redes)
        {
            bool comDestino = TemDestino(pedido);
            var avisos = new List<string>(alturas.Avisos);
            if (comDestino) avisos.AddRange(alturasDoAbaixo.Avisos.Select(aviso => $"No {PavimentoDeBaixo}: {aviso}"));
            if (TextoDeShafts.DoTamanhoJusto(pedido.Dimensoes, pedido.Prumadas) is string justo) avisos.Add(justo);
            List<PrumadaDeEntrada> ventilacao = pedido.Prumadas.Where(p => !p.TemRota).ToList();
            if (ventilacao.Count > 0)
                avisos.Add($"A ventilação não foi traçada e só ocupa espaço no shaft: {Nomes(ventilacao)}.");

            // É aviso, e não recusa, porque o maior entreforro vem de uma amostra do pavimento.
            if (comDestino && EntreforroBaixo(alturasDoAbaixo, tuboDoTrecho2, pedido.DescidaDaCurvaMm) is string entreforro)
                avisos.Add(entreforro);
            List<PrumadaDeEntrada> comDesvioMaior = comRota.Where(p => p.DnDoDesvioMm > p.DnMm).ToList();
            if (comDesvioMaior.Count > 0)
                avisos.Add($"Desvio e descida calculados em DN {Numero(comDesvioMaior[0].DnDoDesvioMm)}, o menor permitido para o " +
                    $"desvio: {Nomes(comDesvioMaior)}.");
            if (comDestino && redes > 1)
                avisos.Add("Redes diferentes: o comprimento conta um tubo por rede até o destino. Confira se eles cabem lado a lado " +
                    "no entreforro.");
            if (pedido.AreasSemTubo.Count == 0)
                avisos.Add("Nenhuma área sem tubo foi marcada: a rota pode passar por elevador, antecâmara e o duto dela. Só a " +
                    "escada modelada bloqueia sozinha.");
            avisos.AddRange(AvisosDasVigas(pedido));
            // Aviso, e não pendência: o pavimento mais baixo do prédio não tem outro embaixo.
            if (pedido.Abaixo == null)
                avisos.Add($"Nenhum {PavimentoDeBaixo} lido: a descida não foi conferida contra pilar, parede, escada, vaga nem fundação.");
            // A parede estrutural não conta: ela vem da estrutura.
            if (pedido.Analisado.Da(CategoriaDoPrisma.ParedeLeve, CategoriaDoPrisma.PortaOuJanela, CategoriaDoPrisma.Forro).Count == 0)
                avisos.Add("Nenhuma parede, porta nem forro da arquitetura foi lido: os locais e as rotas não foram conferidos contra " +
                    "eles. Se o prédio tem arquitetura, confira o vínculo dela.");
            return avisos;
        }

        private static string Nomes(IEnumerable<PrumadaDeEntrada> prumadas) => string.Join(", ", prumadas.Select(p => p.Nome));

        /// <summary>O entreforro que há no pavimento de baixo, o que o tubo do trecho 2 precisa na saída e a queda por metro; nulo
        /// quando o maior entreforro basta na saída.</summary>
        private static string EntreforroBaixo(AlturasDoPavimento alturasDoAbaixo,
            (double DiametroMm, double DeclividadePercentual) tubo, double descidaDaCurvaMm)
        {
            // Acima do tubo, a descida da curva ou a folga que ele guarda da laje, a maior; abaixo, a folga do forro.
            double naSaidaMm = tubo.DiametroMm + Math.Max(descidaDaCurvaMm, GradeDeRotas.FolgaDeObstaculoMm) +
                GradeDeRotas.FolgaDeObstaculoMm;
            return alturasDoAbaixo.Entreforro.MaximoMm >= naSaidaMm ? null :
                $"O maior entreforro do {PavimentoDeBaixo} tem {Numero(alturasDoAbaixo.Entreforro.MaximoMm)} mm. O tubo de " +
                $"{Numero(tubo.DiametroMm)} mm precisa de {Numero(naSaidaMm)} mm na saída e de mais " +
                $"{Numero(tubo.DeclividadePercentual * 10)} mm por metro de rota.";
        }

        // A laje e as vigas entre os dois pavimentos são o piso de um e o teto do outro: com destino, faltam quando um dos
        // lados não as leu.
        private static IEnumerable<string> PendenciasDaEstrutura(PedidoDeAnalise pedido)
        {
            bool comDestino = TemDestino(pedido);
            if (pedido.Analisado.LajesDoTeto.Count == 0)
                yield return "Nenhuma laje do teto lida: o fundo da laje e o contorno do prédio não foram conferidos.";
            if (pedido.Analisado.LajesDoPiso.Count == 0 || (comDestino && pedido.Abaixo.LajesDoTeto.Count == 0))
                yield return "Nenhuma laje do piso lida: a borda e as aberturas da laje sob o shaft não foram conferidas" +
                    (comDestino ? ", e a rota até o destino não foi conferida contra ela." : ".");
        }

        // Aviso, e não pendência: prédio de laje plana não tem viga, e daqui não dá para saber se ela faltou na leitura.
        private static IEnumerable<string> AvisosDasVigas(PedidoDeAnalise pedido)
        {
            const string seHaVigas = " contra vigas. Se o prédio tem vigas, confira o vínculo da estrutura.";
            bool comDestino = TemDestino(pedido);
            if (pedido.Analisado.VigasDoTeto.Count == 0)
                yield return "Nenhuma viga do teto lida: as rotas não foram conferidas" + seHaVigas;
            if (pedido.Analisado.VigasDoPiso.Count == 0 || (comDestino && pedido.Abaixo.VigasDoTeto.Count == 0))
                yield return "Nenhuma viga do piso lida: " + (comDestino
                    ? "a descida do shaft e a rota até o destino não foram conferidas" : "a descida do shaft não foi conferida") + seHaVigas;
        }

        // Percorre em ordem: do achado sai o que se sobrepõe a um já mantido, o segundo de cada face e o que passa do limite.
        // O ponto do usuário fica sempre, mesmo reprovado. Os mantidos voltam na ordem da lista.
        private static List<LocalAnalisado> ManterNaLista(IReadOnlyList<LocalAnalisado> ordenados, IReadOnlyList<ShaftExistente> existentes)
        {
            List<LocalDeShaft> viaveisDoUsuario = ordenados.Where(l => l.Viavel && l.Local.DoUsuario).Select(l => l.Local).ToList();
            List<ShaftExistente> inseridos = existentes.Where(s => s.Situacao == SituacaoDoShaft.Sugerido).ToList();
            var mantidos = new HashSet<LocalAnalisado>();
            var achados = new List<LocalDeShaft>();
            var ocupadas = new HashSet<(string Apoio, int Face)>();
            // O que coincide com um shaft já inserido passa antes: nem o vizinho que só o sobrepõe nem o limite tiram a linha marcada.
            foreach (LocalAnalisado analisado in ordenados.OrderBy(l => l.Verificacao.JaInserido == null))
            {
                LocalDeShaft local = analisado.Local;
                if (local.DoUsuario) { mantidos.Add(analisado); continue; }
                if (!analisado.Viavel || achados.Count == LocaisNaLista || achados.Any(a => a.Sobrepoe(local.Retangulo))) continue;
                // O que bate num shaft já inserido entra mesmo com a face ocupada e não a ocupa.
                if (!inseridos.Any(s => local.Sobrepoe(s.Retangulo)) && !ocupadas.Add((local.Apoio, local.Face))) continue;
                achados.Add(local);
                // No lugar de um ponto do usuário, o achado conta no limite e ocupa a face, mas a linha é a do ponto.
                if (!viaveisDoUsuario.Any(u => u.Coincide(local.Retangulo))) mantidos.Add(analisado);
            }
            return ordenados.Where(mantidos.Contains).ToList();
        }

        /// <summary>Um local enquanto as buscas passam por ele.</summary>
        private sealed class LocalEmAnalise
        {
            private readonly LocalDeShaft _local;
            private readonly List<Rota> _trecho1 = new List<Rota>();
            private VerificacaoDoLocal _verificacao;
            private Rota _trecho2;

            public LocalEmAnalise(LocalDeShaft local, VerificacaoDoLocal verificacao) { _local = local; _verificacao = verificacao; }

            /// <summary>O local reprovado não vai às buscas seguintes.</summary>
            public bool Viavel => _verificacao.Motivo == MotivoDeDescarte.Nenhum;

            public SituacaoDaBusca RotearTrecho1(BuscaDeRotas daPrumada)
            {
                ResultadoDaBusca resultado = daPrumada.Ate(_local.Retangulo);
                if (resultado.Situacao == SituacaoDaBusca.ComRota) _trecho1.Add(resultado.Rota);
                return resultado.Situacao;
            }

            public void RotearTrecho2(BuscaDeRotas doDestino)
            {
                ResultadoDaBusca resultado = doDestino.Ate(_local.Retangulo);
                _trecho2 = resultado.Rota;
                if (resultado.Situacao != SituacaoDaBusca.ComRota) Reprovar(resultado.Situacao, Destino);
            }

            /// <summary>Fica a referência de quem não tem rota até o local, que perde as rotas que já tinha.</summary>
            public void Reprovar(SituacaoDaBusca situacao, string referencia)
            {
                _verificacao = new VerificacaoDoLocal(situacao == SituacaoDaBusca.SemRota
                    ? MotivoDeDescarte.SemRota : MotivoDeDescarte.SemQueda, referencia, _verificacao.JaInserido, _verificacao.Avisos);
                _trecho1.Clear();
            }

            public LocalAnalisado Fechar(int redes)
            {
                var avisos = new List<string>(_verificacao.Avisos);
                double? sobraMm = _trecho1.Append(_trecho2).Min(r => r?.SobraMm);
                // O rebaixo sai arredondado para cima, para não faltar queda depois de baixar o forro. A sobra traz o ruído da
                // conta: 20 mm exatos não avisam. O texto dela trunca, para 19,97 não aparecer como 20.
                if (sobraMm < 0)
                    avisos.Add($"O forro teria de baixar {Numero(Math.Ceiling(Medida.SemRuido(-sobraMm.Value)))} mm.");
                else if (sobraMm < SobraQueAvisaMm - Medida.Epsilon)
                    avisos.Add($"Sobra de queda de só {Numero(Math.Floor(Medida.SemRuido(sobraMm.Value * 10)) / 10, "0.#")} mm: " +
                        "confira o forro e as vigas no caminho.");
                return new LocalAnalisado(_local, _verificacao, _trecho1, _trecho2, avisos, redes);
            }
        }
    }
}
