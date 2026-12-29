using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Junta os candidatos, as rotas, a queda e a descida numa lista de locais em ordem. É a entrada do add-in no cálculo, e
    /// os textos daqui vão direto para a janela.</summary>
    public static class AnaliseDeShafts
    {
        public const double DescidaPadraoMm = 80;

        private const double FaixaDeComprimentoMm = 500;
        internal const double RebaixoMaximoDoForroMm = 300;
        private const double DeclividadeMaximaPercentual = 5; // NBR 8160, 4.2.5.2: subcoletor e coletor; ao desvio, a norma não dá máximo
        internal const int LocaisNaLista = 20;
        internal const string SemTracado = "A ventilação e o pluvial não foram traçados";
        private const double DnDaVentilacaoMm = 100; // da que a análise soma às prumadas
        internal const string Destino = "destino"; // a referência do local que não alcança o destino
        internal const string PavimentoAnalisado = "pavimento analisado", PavimentoDeBaixo = "pavimento de baixo";
        private const string AndarDoPlano = "andar";

        /// <summary>Recusa com <see cref="InvalidOperationException"/> e o texto para o usuário quando não pode analisar,
        /// quando uma prumada continua presa com o forro 300 mm mais baixo e quando nenhum destino tem espaço para o tubo. As
        /// recusas saem antes de qualquer rota. O cancelamento vence todas, menos a das alturas quando é pedido enquanto elas são
        /// medidas.</summary>
        /// <param name="progresso">Fração concluída, de 0 a 1. Pode ser nulo.</param>
        public static ResultadoDaAnalise Executar(PedidoDeAnalise pedido, IProgress<double> progresso, CancellationToken cancelar) =>
            Executar(pedido, progresso, cancelar, null);

        internal static ResultadoDaAnalise Executar(PedidoDeAnalise pedido, IProgress<double> progresso, CancellationToken cancelar,
            IReadOnlyList<Ponto> eixosComuns, GradesDaTransicao gradesDoNivel = null, LocalDeShaft planejado = null,
            DesviosCalculados grupo = null)
        {
            cancelar.ThrowIfCancellationRequested();
            // No plano, a recusa sai com o nome do andar na frente. "Pavimento analisado", ali, seria o do tipo.
            string nome = gradesDoNivel == null ? PavimentoAnalisado : AndarDoPlano;
            Recusar(MotivoDoPedido(pedido, nome));
            // Uma por pavimento: sem pé-direito informado, medir as alturas custa perto de meio segundo.
            AlturasDoPavimento alturas = gradesDoNivel?.Alturas ?? MedirAlturasDoAnalisado(pedido);
            AlturasDoPavimento alturasDoAbaixo = MedirAlturasDoAbaixo(pedido);
            Recusar(MotivoDasAlturas(alturas, alturasDoAbaixo, nome));

            List<PrumadaDeEntrada> comRota = pedido.Prumadas.Where(p => p.TemRota).ToList();
            List<Ponto> pontos = comRota.Select(p => p.Ponto).ToList();
            List<double> diametrosMm = comRota.Select(p => p.DiametroExternoDoDesvioMm).Distinct().ToList();
            // No trecho 2 vai um tubo por rede. O comprimento conta todos; a rota é a de um só, de maior diâmetro e declividade.
            int redes = comRota.Select(p => p.Rede).Distinct().Count();
            var tuboDoTrecho2 = (DiametroMm: diametrosMm.Max(), DeclividadePercentual: comRota.Max(p => p.DeclividadePercentual));
            bool comDestino = TemDestino(pedido);
            CaminhoDaDescida caminho = CaminhoAteASaida(pedido);
            // As grades, o gerador, as buscas e a descida.
            int etapas = diametrosMm.Count + 1 + comRota.Count + (comDestino ? 2 : 0) + (caminho == null ? 0 : 1), feitas = 0;
            void Avancar()
            {
                cancelar.ThrowIfCancellationRequested();
                progresso?.Report(++feitas / (double)etapas);
            }
            GradeDeRotas Grade(PavimentoLido pavimento, AlturasDoPavimento doPavimento, double diametroMm, double rebaixoDoForroMm = 0)
            {
                var semTubo = pavimento == pedido.Analisado ? pedido.SemTuboNoAnalisado : pedido.AreasSemTubo;
                cancelar.ThrowIfCancellationRequested();
                if (gradesDoNivel != null) return gradesDoNivel.Obter(pontos, diametroMm, rebaixoDoForroMm, semTubo);
                return new GradeDeRotas(pavimento, doPavimento, semTubo, pontos, diametroMm, pedido.DescidaDaCurvaMm, rebaixoDoForroMm);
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
            // A geometria vem primeiro: só o local que passa nela vai às rotas. Com a saída informada, o que há no pavimento de baixo
            // é da descida, e não descarta.
            var eixos = eixosComuns == null ? pontos : pontos.Concat(eixosComuns).ToList();
            var locais = PrepararLocais(pedido, caminho, eixos, planejado, avisos, grupo, cancelar);
            Avancar();

            foreach (PrumadaDeEntrada prumada in comRota)
            {
                string partidaDeslocada = RotearTrecho1(locais.Where(l => l.Viavel).ToList(), prumada,
                    grades[prumada.DiametroExternoDoDesvioMm], gradesComForroBaixo[prumada.DiametroExternoDoDesvioMm],
                    gradesDoNivel, caminho != null, cancelar);
                if (partidaDeslocada != null) avisos.Add(partidaDeslocada);
                Avancar();
            }
            if (comDestino)
            {
                BuscaDeRotas busca = BuscaDeRotas.DoDestino(gradeDoAbaixo, pedido.Destinos, tuboDoTrecho2.DeclividadePercentual, cancelar);
                foreach (LocalEmAnalise local in locais.Where(l => l.Viavel)) local.RotearTrecho2(busca);
                Avancar();
            }
            if (caminho != null)
            {
                IReadOnlyList<TuboPedido> tubos = TubosDaDescida(pedido.Prumadas);
                for (int i = 0; i < locais.Count; i++)
                {
                    if (!locais[i].Viavel) continue;
                    cancelar.ThrowIfCancellationRequested();
                    if (grupo == null) locais[i].Descer(tubos, caminho);
                    else locais[i].UsarDescida(grupo.Candidatos[i].Descida);
                }
                Avancar();
            }

            IReadOnlyList<LocalAnalisado> ordenados = Ordenar(locais.Select(l => l.Fechar(redes)));
            // O shaft que já está no modelo fica, mesmo com a montagem a conferir.
            bool planejar = gradesDoNivel != null && grupo?.NoModelo != true;
            var mantidos = ConferirMontagem(ordenados, pedido, grades, planejar, planejado, grupo?.Livre, cancelar,
                out bool tubosCruzados, out ShaftExistente inserido);
            if (grupo != null && mantidos.Count == 0) grupo.NenhumServiu(ordenados, tubosCruzados, inserido);
            return ComNotas(pedido, mantidos, ordenados.Where(l => !l.Viavel && !l.Local.DoUsuario).ToList(), avisos, alturas,
                alturasDoAbaixo);
        }

        /// <summary>O resultado da transição só com a proposta do plano, que já tem a rota e a descida. As pendências e os avisos são os
        /// que a análise do andar daria.</summary>
        internal static ResultadoDaAnalise DaProposta(PedidoDeAnalise pedido, LocalAnalisado proposta, AlturasDoPavimento alturas) =>
            ComNotas(pedido, new[] { proposta }, Array.Empty<LocalAnalisado>(), AvisosDoPedido(pedido, alturas, null,
                pedido.Prumadas.Where(p => p.TemRota).ToList(), default, 1), alturas, null);

        // As leituras dos dois pavimentos repetem o texto da mesma fonte: cada um sai uma vez só.
        private static ResultadoDaAnalise ComNotas(PedidoDeAnalise pedido, IReadOnlyList<LocalAnalisado> locais,
            IReadOnlyList<LocalAnalisado> descartados, IEnumerable<string> avisos, AlturasDoPavimento alturas,
            AlturasDoPavimento alturasDoAbaixo) => new ResultadoDaAnalise(locais, descartados,
                pedido.PendenciasDaLeitura.Concat(PendenciasDaAnalise.De(pedido, TemDestino(pedido))).Distinct().ToList(),
                pedido.AvisosDaLeitura.Concat(avisos).Distinct().ToList(), alturas, alturasDoAbaixo);

        private static List<LocalEmAnalise> PrepararLocais(PedidoDeAnalise pedido, CaminhoDaDescida caminho,
            IReadOnlyList<Ponto> eixos, LocalDeShaft planejado, List<string> avisos, DesviosCalculados grupo, CancellationToken cancelar)
        {
            // A altura muda a queda e o percurso. O apoio e as interferências em planta continuam os mesmos.
            List<LocalEmAnalise> Reiniciar() => grupo.Candidatos
                .Select(c => new LocalEmAnalise(c.Local, c.Verificacao, pedido.Prumadas)).ToList();
            if (grupo?.Candidatos != null) return Reiniciar();
            var gerador = new GeradorDeCandidatos(pedido.Analisado, caminho == null ? pedido.Abaixo : null, TemDestino(pedido),
                pedido.AreasSemShaft.Concat(pedido.AreasSemTubo).ToList(), pedido.Existentes, pedido.Prumadas, caminho?.Analisado.Pecas);
            var achados = gerador.Gerar(pedido.Dimensoes, perto: null, alcanceMm: 0, eixos: caminho == null ? null : eixos);
            // As posições seguem os tubos, e refinar pode ter mudado a fila de onde a do plano saiu. A face dela ainda tem de existir.
            if (planejado != null && !achados.Any(l => l.Coincide(planejado.Retangulo)))
            {
                var centro = new[] { planejado.Centro };
                achados = achados.Concat(gerador.Gerar(pedido.Dimensoes, centro, GeradorDeCandidatos.MesmaPosicaoMm, centro)
                    .Where(l => l.Coincide(planejado.Retangulo)).Take(1)).ToList();
            }
            if (achados.Count == 0) avisos.Add(SemFaceParaOShaft(gerador.MaiorFaceMm, pedido, grupo != null));
            if (grupo == null)
                return achados.Concat(pedido.PontosDoUsuario.Select(p => gerador.DoUsuario(p, pedido.Dimensoes)))
                    .Select(l => new LocalEmAnalise(l, gerador.Verificar(l), pedido.Prumadas)).ToList();

            // O planejamento interno só consulta os viáveis. A análise aberta pelo usuário conserva os descartes e motivos.
            // Confira a vertical antes das rotas. Uma posição que nem vence a primeira laje
            // nunca entra no plano e vem depois de todas as que descem na ordenação.
            var tubos = TubosDaDescida(pedido.Prumadas);
            var candidatos = new List<(LocalDeShaft, VerificacaoDoLocal, DescidaReta)>();
            var impedidas = new List<MotivoDeDescarte>();
            foreach (var local in achados)
            {
                cancelar.ThrowIfCancellationRequested();
                var verificacao = gerador.VerificarNoPlano(local, out var motivo);
                if (verificacao == null)
                {
                    impedidas.Add(motivo);
                    continue;
                }
                var descida = DescidaReta.NaMelhorPosicao(local, tubos, local.Centro, caminho);
                // Na laje do andar, só a estrutura para o tubo.
                if (descida.Situacao == SituacaoDaDescida.NaoDesce) impedidas.Add(MotivoDeDescarte.SemFolga);
                else candidatos.Add((local, verificacao, descida));
            }
            grupo.Candidatos = candidatos;
            if (candidatos.Count == 0)
                grupo.CausaDaPlanta = achados.Count == 0 ? avisos.Last() : CausaSemProposta.DaPlanta(impedidas);
            return Reiniciar();
        }

        internal static List<LocalAnalisado> ConferirMontagem(IReadOnlyList<LocalAnalisado> ordenados, PedidoDeAnalise pedido,
            IReadOnlyDictionary<double, GradeDeRotas> grades, bool planejar, LocalDeShaft planejado, Func<LocalAnalisado, bool> livre,
            CancellationToken cancelar, out bool tubosCruzados, out ShaftExistente inserido)
        {
            bool cruzam = false;
            ShaftExistente noLugar = null;
            // No canto, o mesmo quadrado encosta em duas faces, e a fila de tubos segue a face.
            int DoPlano(LocalAnalisado l) => !l.Viavel || l.Descida?.ChegaAoFim != true || !l.Local.Coincide(planejado.Retangulo) ? 0
                : l.Local.Apoio == planejado.Apoio && l.Local.Face == planejado.Face ? 2 : 1;
            if (planejado != null) ordenados = ordenados.OrderByDescending(DoPlano).ToList();
            bool CabeNoPlano(LocalAnalisado local)
            {
                cancelar.ThrowIfCancellationRequested();
                if (local.Descida?.ChegaAoFim != true || local.Descida.DeFora.Count > 0) return false;
                var simulacao = SimulacaoDoDesvio.ComGrades(local, pedido.Prumadas, pedido.DescidaDaCurvaMm, grades);
                cruzam |= simulacao.TemInterferenciaInterna;
                if (simulacao.TemInterferenciaInterna || simulacao.Eixos.Count != local.Trecho1.Count) return false;
                if (local.Verificacao.JaInserido != null)
                {
                    noLugar ??= pedido.Existentes.First(s => s.Situacao == SituacaoDoShaft.Sugerido && s.Codigo != null &&
                        local.Local.Coincide(s.Retangulo));
                    return false;
                }
                local.Simulacao = simulacao;
                return livre == null || livre(local);
            }
            var mantidos = ManterNaLista(ordenados, pedido.Existentes, planejar ? CabeNoPlano : null);
            (tubosCruzados, inserido) = (cruzam, noLugar);
            foreach (var local in mantidos.Where(l => l.Descida != null && l.Trecho1.Count > 0))
            {
                cancelar.ThrowIfCancellationRequested();
                local.Simulacao ??= SimulacaoDoDesvio.ComGrades(local, pedido.Prumadas, pedido.DescidaDaCurvaMm, grades);
            }
            return mantidos;
        }

        // O local a que a prumada chega com o forro de hoje fica com essa rota. Só os outros passam pela segunda busca, com o
        // forro mais baixo, e quem falha também nela sai com o motivo da primeira. Uma busca por vez na memória. Devolve o aviso
        // da partida deslocada, ou nulo: sem nenhuma rota com o forro de hoje, vale a partida da segunda busca.
        private static string RotearTrecho1(IReadOnlyList<LocalEmAnalise> viaveis, PrumadaDeEntrada prumada, GradeDeRotas grade,
            Lazy<GradeDeRotas> gradeComForroBaixo, GradesDaTransicao nivel, bool comDescida, CancellationToken cancelar)
        {
            BuscaDeRotas Buscar(GradeDeRotas naGrade) => nivel?.Buscar(naGrade, prumada, cancelar) ??
                BuscaDeRotas.DaPrumada(naGrade, prumada.Ponto, prumada.DeclividadePercentual, cancelar);
            // Para cima: com a prumada afastada o que o texto diz, a folga fica garantida.
            string AvisoDaPartida(BuscaDeRotas daPrumada) => !daPrumada.PartidaDeslocada ? null :
                $"A prumada {prumada.Nome} não tem espaço livre onde está: a folga de {Numero(GradeDeRotas.FolgaDeObstaculoMm)} mm só " +
                $"fica garantida depois de {Numero(Math.Ceiling(Medida.SemRuido(daPrumada.DaPrumadaAPartidaMm)))} mm de rota. " +
                "Afaste a prumada do obstáculo ou confira o começo da rota no lançamento.";

            BuscaDeRotas busca = Buscar(grade);
            string aviso = AvisoDaPartida(busca);
            // Sem uma fila de descida a parear, o trecho termina no centro como na busca pelo destino.
            var chegada = comDescida ? prumada : null;
            var falhas = new List<(LocalEmAnalise Local, SituacaoDaBusca Situacao)>();
            foreach (LocalEmAnalise local in viaveis)
            {
                SituacaoDaBusca situacao = local.RotearTrecho1(busca, chegada, nivel == null ? null : aviso);
                if (situacao != SituacaoDaBusca.ComRota) falhas.Add((local, situacao));
            }
            if (falhas.Count == 0) return aviso;

            busca = Buscar(gradeComForroBaixo.Value);
            string avisoComForroBaixo = AvisoDaPartida(busca);
            foreach (var (local, situacao) in falhas)
                if (local.RotearTrecho1(busca, chegada, nivel == null ? null : avisoComForroBaixo) != SituacaoDaBusca.ComRota)
                    local.Reprovar(situacao, prumada.Nome, busca.PassagemGarantidaMm);
            return falhas.Count < viaveis.Count ? aviso : avisoComForroBaixo;
        }

        /// <summary>Compara as transições antes de manter um só lugar por face. Sem descida, valem a faixa de comprimento,
        /// a sobra, o comprimento e a posição.</summary>
        public static IReadOnlyList<LocalAnalisado> Ordenar(IEnumerable<LocalAnalisado> locais) => locais
            .OrderBy(l => !l.Viavel)
            .ThenBy(l => l.Descida?.Situacao == SituacaoDaDescida.NaoDesce)
            .ThenBy(l => l.SobraMm < 0)
            .ThenBy(l => Continuidade(l.Descida))
            .ThenBy(l => FaixaDeRebaixo(l))
            .ThenBy(l => Math.Floor(Medida.SemRuido(l.ComprimentoMm ?? 0) / FaixaDeComprimentoMm))
            .ThenByDescending(l => FolgaEstruturalMm(l.Descida))
            .ThenBy(l => l.Descida?.DeFora.Count ?? 0)
            .ThenBy(l => l.Descida?.Avisos.Count ?? 0)
            .ThenBy(l => l.Descida == null ? 0 : l.Vigas.Count)
            .ThenBy(l => l.Descida == null ? 0 : l.Travessias.Count)
            .ThenBy(l => l.Descida == null ? 0 : l.Local.AvancoMm)
            .ThenBy(l => l.Local.Recuo?.Armario != null)
            .ThenBy(l => l.Descida != null && l.Local.Enchimento == null)
            .ThenByDescending(l => Medida.SemRuido(l.SobraMm ?? 0))
            .ThenBy(l => Medida.SemRuido(l.ComprimentoMm ?? 0))
            .ThenBy(l => Medida.SemRuido(l.Local.Centro.X)).ThenBy(l => Medida.SemRuido(l.Local.Centro.Y)).ToList().AsReadOnly();

        // Em Para ainda dá para levar os tubos ao próximo desvio. Abaixo da primeira barreira sem leitura não há garantia.
        private static (int Situacao, int Avanco) Continuidade(DescidaReta descida) => descida?.Situacao switch
        {
            SituacaoDaDescida.Para => (1, -descida.Vencidos),
            SituacaoDaDescida.NaoConferida => (2, -descida.Vencidos),
            _ => (0, 0)
        };

        // O mesmo intervalo do aviso de pouca sobra evita preferir uma rota muito mais longa para poupar um milímetro.
        private static double FaixaDeRebaixo(LocalAnalisado local) => local.Descida != null && local.SobraMm < 0
            ? Math.Ceiling(-Medida.SemRuido(local.SobraMm.Value) / LocalEmAnalise.SobraQueAvisaMm) : 0;

        private static double FolgaEstruturalMm(DescidaReta descida)
        {
            double menor = GradeDeRotas.FolgaDeObstaculoMm;
            if (descida == null) return menor;
            foreach (var aviso in descida.Avisos)
            {
                if (aviso.Motivo == MotivoDaDescida.PoucaFolga) menor = Math.Min(menor, aviso.MedidaMm ?? 0);
                if (aviso.Motivo == MotivoDaDescida.VigaNoSolo) return 0;
            }
            return Medida.SemRuido(menor);
        }

        private static bool TemDestino(PedidoDeAnalise pedido) => pedido.Destinos.Count > 0;

        // Nulo também com destino: o tubo corre até ele no pavimento de baixo, e não desce mais.
        private static CaminhoDaDescida CaminhoAteASaida(PedidoDeAnalise pedido) => TemDestino(pedido) ? null : pedido.Descida;

        // Cada prumada desce com o tubo do desvio. A ventilação que o usuário não escolheu só entra no shaft em que couber.
        internal static IReadOnlyList<TuboPedido> TubosDaDescida(IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            List<TuboPedido> tubos = prumadas
                .Select(p => new TuboPedido(p.Rede, p.DnDoDesvioMm, p.DiametroExternoDoDesvioMm, soSeCouber: false)).ToList();
            if (prumadas.All(p => p.Rede != RedeDaPrumada.Ventilacao))
                tubos.Add(new TuboPedido(RedeDaPrumada.Ventilacao, DnDaVentilacaoMm, TuboPedido.ExternoDoDn100Mm, soSeCouber: true));
            return tubos;
        }

        // O que não depende das alturas, que custam para medir.
        private static string MotivoDoPedido(PedidoDeAnalise pedido, string nome)
        {
            if (!pedido.Prumadas.Any(p => p.TemRota))
                return "Indique ao menos uma prumada de esgoto, gordura ou serviço. A de ventilação e a pluvial só ocupam espaço no shaft.";
            List<PrumadaDeEntrada> ingremes = pedido.Prumadas
                .Where(p => p.TemRota && p.DeclividadePercentual > DeclividadeMaximaPercentual).ToList();
            if (ingremes.Count > 0)
                return $"Declividade acima de {Numero(DeclividadeMaximaPercentual)}%, o máximo da NBR 8160 para subcoletor e coletor " +
                    $"(4.2.5.2), usado aqui também no desvio: {Nomes(ingremes)}.";
            if (!Medida.Finito(pedido.DescidaDaCurvaMm) || pedido.DescidaDaCurvaMm < 0)
                return "A descida da curva precisa ser de zero ou mais milímetros.";
            // A soma dos diâmetros traz o ruído da conta: o shaft exatamente no mínimo passa.
            if (pedido.Dimensoes.DoTuboABordaMm(pedido.Prumadas) < -Medida.Epsilon)
            {
                DimensoesDoShaft minimo = DimensoesDoShaft.DosTubosEncostados(pedido.Prumadas);
                return $"Os tubos não cabem no shaft de {Numero(pedido.Dimensoes.LarguraMm)} × {Numero(pedido.Dimensoes.ProfundidadeMm)} mm. " +
                    $"O mínimo, com eles encostados, é {ParaCima(minimo.LarguraMm)} × {ParaCima(minimo.ProfundidadeMm)} mm.";
            }
            if (TemDestino(pedido) && pedido.Abaixo == null)
                return $"O destino fica no {PavimentoDeBaixo}, que não foi lido. Indique o nível de baixo ou tire o destino.";
            return SemContorno(pedido.Analisado, nome) ??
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

        /// <summary>A recusa que vale para qualquer origem do andar, e não só para a que a recebeu.</summary>
        internal static bool RecusaDoAndar(string recusa, PavimentoLido pavimento, AlturasDoPavimento alturas) =>
            recusa == (SemContorno(pavimento, AndarDoPlano) ?? MotivoDasAlturasDoPavimento(alturas, AndarDoPlano));

        private static string MotivoDasAlturas(AlturasDoPavimento analisado, AlturasDoPavimento abaixo, string nome) =>
            MotivoDasAlturasDoPavimento(analisado, nome) ??
            (abaixo == null ? null : MotivoDasAlturasDoPavimento(abaixo, PavimentoDeBaixo));

        internal static string SemAlturaAteALaje(string nome) =>
            $"Nenhuma laje foi lida no teto do {nome}. Informe a altura do piso acabado até a laje.";

        private static string MotivoDasAlturasDoPavimento(AlturasDoPavimento alturas, string nome)
        {
            if (alturas.FaltaAlturaAteALaje) return SemAlturaAteALaje(nome);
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

        internal const string PrumadaPresa = "Prumada presa";

        private static string MotivoDasPresas(IReadOnlyList<PrumadaDeEntrada> presas) => presas.Count == 0 ? null :
            $"{PrumadaPresa}, sem espaço livre para o tubo por perto: {Nomes(presas)}. Confira ali {TextoDeShafts.OQueFechaOCaminho}.";

        // Aumentar a área do destino não resolve quando o tubo não cabe em lugar nenhum do pavimento.
        private static string MotivoDoDestinoSemEspaco(AlturasDoPavimento alturasDoAbaixo,
            (double DiametroMm, double DeclividadePercentual) tubo, double descidaDaCurvaMm) =>
            EntreforroBaixo(alturasDoAbaixo, tubo, descidaDaCurvaMm) is string entreforro
                ? "O tubo não cabe em nenhum destino. " + entreforro
                : $"Nenhum destino tem espaço livre para o tubo no {PavimentoDeBaixo}. Aumente a área do destino ou mude-a de lugar.";

        // A largura que o aviso manda usar tem de caber: a face vai arredondada para baixo, e os tubos, para cima.
        private static string SemFaceParaOShaft(double? maiorFaceMm, PedidoDeAnalise pedido, bool noPlano)
        {
            string meuPonto = noPlano ? "Meu ponto no estudo do andar" : "Meu ponto";
            if (!maiorFaceMm.HasValue)
                return $"Nenhum pilar nem parede de mais de {Numero(GeradorDeCandidatos.ParedeFinaMm)} mm foi lido no " +
                    $"{(noPlano ? AndarDoPlano : PavimentoAnalisado)}: sem apoio, nenhum lugar foi sugerido. Confira os vínculos e o papel de cada um ou use {meuPonto}.";
            double faceMm = Math.Floor(Medida.SemRuido(maiorFaceMm.Value));
            double tubosMm = Math.Ceiling(Medida.SemRuido(DimensoesDoShaft.DosTubosEncostados(pedido.Prumadas).LarguraMm));
            string causa = $"A maior face de pilar ou parede tem {Numero(faceMm)} mm, e o shaft pede {Numero(pedido.Dimensoes.LarguraMm)} mm: ";
            if (tubosMm <= faceMm) return causa + $"diminua a largura do shaft ou use {meuPonto}.";
            // Se nem o menor tubo cabe na face, dividir as prumadas não resolve para nenhuma. As sem rota não se analisam sozinhas.
            double menorTuboMm = pedido.Prumadas.Where(p => p.TemRota).Min(p => p.DiametroExternoDoDesvioMm);
            return causa + $"só os tubos encostados já pedem {Numero(tubosMm)} mm. Use {meuPonto}" +
                (menorTuboMm <= faceMm ? " ou analise menos prumadas por shaft." : ".");
        }

        private static List<string> AvisosDoPedido(PedidoDeAnalise pedido, AlturasDoPavimento alturas, AlturasDoPavimento alturasDoAbaixo,
            IReadOnlyList<PrumadaDeEntrada> comRota, (double DiametroMm, double DeclividadePercentual) tuboDoTrecho2, int redes)
        {
            bool comDestino = TemDestino(pedido);
            CaminhoDaDescida caminho = CaminhoAteASaida(pedido);
            var avisos = new List<string>(alturas.Avisos);
            if (comDestino) avisos.AddRange(alturasDoAbaixo.Avisos.Select(aviso => $"No {PavimentoDeBaixo}: {aviso}"));
            if (TextoDeShafts.DoTamanhoJusto(pedido.Dimensoes, pedido.Prumadas) is string justo) avisos.Add(justo);
            List<PrumadaDeEntrada> semRota = pedido.Prumadas.Where(p => !p.TemRota).ToList();
            if (semRota.Count > 0)
                avisos.Add(SemTracado + " " +
                    $"{(caminho == null ? "e só ocupam espaço no shaft" : "até o shaft")}: {Nomes(semRota)}.");

            // É aviso, e não recusa, porque o maior entreforro vem de uma amostra do pavimento.
            if (comDestino && EntreforroBaixo(alturasDoAbaixo, tuboDoTrecho2, pedido.DescidaDaCurvaMm) is string entreforro)
                avisos.Add(entreforro);
            List<PrumadaDeEntrada> comDesvioMaior = comRota.Where(p => p.DnDoDesvioMm > p.DnMm).ToList();
            if (comDesvioMaior.Count > 0)
                avisos.Add($"Desvio e descida calculados em DN {Numero(comDesvioMaior[0].DnDoDesvioMm)}, o menor permitido para o " +
                    $"desvio: {Nomes(comDesvioMaior)}.");
            if (TextoDeShafts.DosTubosLadoALado(comRota) is string ladoALado) avisos.Add(ladoALado);
            if (comDestino && redes > 1)
                avisos.Add("Redes diferentes: o comprimento conta um tubo por rede até o destino. Confira se eles cabem lado a lado " +
                    "no entreforro.");
            if (pedido.AreasSemTubo.Count == 0)
                avisos.Add($"Nenhuma área sem tubo foi marcada: a rota {(caminho == null ? "pode" : "e a descida podem")} passar por " +
                    "elevador, antecâmara e o duto dela. Só a escada modelada bloqueia sozinha: marque os outros em Sem shaft e sem tubo.");
            if (caminho != null) avisos.AddRange(AvisosDaDescida(caminho));
            else if (pedido.Descida != null) avisos.Add("Com Destino marcado, a descida até a saída não foi calculada.");
            // Aviso, e não pendência: o pavimento mais baixo do prédio não tem outro embaixo.
            else if (pedido.Abaixo == null)
                avisos.Add($"Nenhum {PavimentoDeBaixo} lido: a descida não foi conferida contra pilar, parede, escada, vaga nem " +
                    "fundação. Se há um, escolha o nível dele em De baixo.");
            return avisos;
        }

        internal static IEnumerable<string> AvisosDaDescida(CaminhoDaDescida caminho)
        {
            if (caminho.Saida.NoSolo) yield return "Esgoto no solo: a fundação não é lida. Confira blocos e baldrames.";
            if (caminho.Pavimentos.Count > 0 && !caminho.Pavimentos.SelectMany(p => p.Pecas).Any(p => p.EhAparelho))
                yield return $"Ventilação fora da conta: nenhum aparelho foi lido abaixo de {caminho.Analisado.Nome}. Reserve o lugar " +
                    "dela no shaft.";
        }

        private static string Nomes(IEnumerable<PrumadaDeEntrada> prumadas) => string.Join(", ", prumadas.Select(p => p.Nome));

        // Para cima, na última casa que o texto mostra: a medida que ele pede, usada como está escrita, passa.
        private static string ParaCima(double mm) => Numero(Math.Ceiling(Medida.SemRuido(mm * 100)) / 100);

        /// <summary>O entreforro que há no pavimento de baixo, o que o tubo do trecho 2 precisa na saída, a queda por metro e o que
        /// fazer; nulo quando o maior entreforro basta na saída.</summary>
        private static string EntreforroBaixo(AlturasDoPavimento alturasDoAbaixo,
            (double DiametroMm, double DeclividadePercentual) tubo, double descidaDaCurvaMm)
        {
            // Acima do tubo, a descida da curva ou a folga que ele guarda da laje, a maior; abaixo, a folga do forro.
            double naSaidaMm = Medida.SemRuido(tubo.DiametroMm + Math.Max(descidaDaCurvaMm, GradeDeRotas.FolgaDeObstaculoMm) +
                GradeDeRotas.FolgaDeObstaculoMm);
            // Sem o ruído das cotas, dos dois lados: 3000 − 2788,4 dá 211,5999…, que basta para 211,6.
            double maiorMm = Medida.SemRuido(alturasDoAbaixo.Entreforro.MaximoMm);
            return maiorMm >= naSaidaMm ? null :
                $"O maior entreforro do {PavimentoDeBaixo} tem {Numero(Math.Floor(Medida.SemRuido(maiorMm * 100)) / 100)} mm. O tubo de " +
                $"{Numero(tubo.DiametroMm)} mm precisa de {ParaCima(naSaidaMm)} mm na saída e de mais " +
                $"{Numero(tubo.DeclividadePercentual * 10)} mm por metro de rota. Baixe o forro de lá ou tire o destino.";
        }

        // Percorre em ordem: do achado sai o que se sobrepõe a um já mantido, o segundo de cada face e o que passa do limite.
        // O ponto do usuário fica sempre, mesmo reprovado, e dois no mesmo lugar dão uma linha só. Os mantidos voltam na ordem da lista.
        private static List<LocalAnalisado> ManterNaLista(IReadOnlyList<LocalAnalisado> ordenados,
            IReadOnlyList<ShaftExistente> existentes, Func<LocalAnalisado, bool> cabeNoPlano)
        {
            List<LocalDeShaft> viaveisDoUsuario = ordenados.Where(l => l.Viavel && l.Local.DoUsuario).Select(l => l.Local).ToList();
            List<ShaftExistente> inseridos = existentes.Where(s => s.Situacao == SituacaoDoShaft.Sugerido).ToList();
            var mantidos = new HashSet<LocalAnalisado>();
            var achados = new List<LocalDeShaft>();
            var ocupadas = new HashSet<(string Apoio, int Face)>();
            // Antes do limite de 20, guarda a melhor opção sem outro desvio além da primeira com o forro de hoje.
            // Os já inseridos continuam tendo preferência e as duas opções passam pelas mesmas regras de sobreposição.
            var primeira = ordenados.FirstOrDefault(l => l.Viavel && !l.Local.DoUsuario);
            var direta = primeira?.Descida?.Situacao == SituacaoDaDescida.Para
                ? ordenados.FirstOrDefault(l => l.Descida?.ChegaAoFim == true && !l.Local.DoUsuario &&
                    (l.Local.Apoio, l.Local.Face) != (primeira.Local.Apoio, primeira.Local.Face) &&
                    !primeira.Local.Sobrepoe(l.Local.Retangulo)) : null;
            foreach (LocalAnalisado analisado in ordenados.OrderBy(l => l.Verificacao.JaInserido == null)
                .ThenBy(l => direta != null && l != primeira && l != direta))
            {
                LocalDeShaft local = analisado.Local;
                if (local.DoUsuario)
                {
                    if (!mantidos.Any(m => m.Local.DoUsuario && m.Local.Coincide(local.Retangulo))) mantidos.Add(analisado);
                    continue;
                }
                if (!analisado.Viavel || achados.Count == LocaisNaLista || achados.Any(a => a.Sobrepoe(local.Retangulo))) continue;
                // O que bate num shaft já inserido entra mesmo com a face ocupada e não a ocupa.
                bool ocupa = !inseridos.Any(s => local.Sobrepoe(s.Retangulo));
                if (ocupa && ocupadas.Contains((local.Apoio, local.Face))) continue;
                // Uma posição com tubos em choque não pode esgotar a face ou a lista do planejamento.
                if (cabeNoPlano != null && !cabeNoPlano(analisado)) continue;
                if (ocupa) ocupadas.Add((local.Apoio, local.Face));
                achados.Add(local);
                // No lugar de um ponto do usuário, o achado conta no limite e ocupa a face, mas a linha é a do ponto.
                if (!viaveisDoUsuario.Any(u => u.Coincide(local.Retangulo))) mantidos.Add(analisado);
            }
            return ordenados.Where(mantidos.Contains).ToList();
        }
    }
}
