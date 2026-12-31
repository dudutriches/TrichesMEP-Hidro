using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static class GeradorImplantacoes
    {
        // Folgas de estudo (não normativas), medidas entre os contornos levantados.
        private const double FolgaLateral = 100, FolgaParede = 30;
        private static readonly int[] PassosDeGiroGraus = { 45, -45, 90, -90, 135, -135, 180 };
        private enum Estudo { Completo, Atual, Giro, Aproximacao, Laterais }

        private sealed class EstudoDePose
        {
            public string Nome, Recusa;
            public bool GiroNoLocal;
            public PosicaoPecaImplantacao[] Poses;
            public Dictionary<int, PosicaoPecaImplantacao> Mudancas;
            public PecaSanitaria[] Projetadas;
            public Task<IReadOnlyList<AlternativaSanitaria>> Tarefa;
        }

        // A melhor de cada posição das peças, depois a segunda de cada uma, e assim por diante.
        private static IEnumerable<T> AlternarPosicoes<T>(IEnumerable<T> opcoes, Func<T, string> nome, Func<IEnumerable<T>, IEnumerable<T>> ordenar)
        {
            var porPosicao = opcoes.GroupBy(a => nome(a).Substring(0, nome(a).LastIndexOf(" · ", StringComparison.Ordinal)))
                .Select(g => ordenar(g).ToArray()).ToArray();
            return Enumerable.Range(0, porPosicao.Max(g => g.Length))
                .SelectMany(i => ordenar(porPosicao.Where(g => i < g.Length).Select(g => g[i])));
        }

        public static IReadOnlyList<ImplantacaoSanitaria> Gerar(IReadOnlyList<PecaSanitaria> pecas, ContextoImplantacao contexto) =>
            Gerar(pecas, contexto, CancellationToken.None);

        /// <summary>Cancelar interrompe também os estudos em andamento: com muitos núcleos, nenhum fica na fila.</summary>
        public static IReadOnlyList<ImplantacaoSanitaria> Gerar(IReadOnlyList<PecaSanitaria> pecas, ContextoImplantacao contexto, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            ValidarEntrada(pecas, ref contexto, out var geometria, out var avisos);
            // A posição ou o giro de uma peça proposta não muda a indicação de saída da seleção original.
            Ponto? rumo = PlanejadorSanitario.ResolverRumoLivre(pecas, contexto.Destinos, contexto.DirecaoSaidaPreferida);
            var originais = geometria.ToDictionary(g => g.Id, g => new PosicaoPecaImplantacao(g, g.CentroMm, 0));
            var selecionadas = new HashSet<int>(pecas.Select(p => p.Id));
            var ambientes = MapearAmbientes(contexto.Ambientes);
            ClassificarMoveis(geometria, selecionadas, ambientes, originais, avisos, out var caixas, out var ralos);
            var cenarios = new List<Dictionary<int, PosicaoPecaImplantacao>>();
            var result = new List<(ImplantacaoSanitaria Cenario, bool GiroNoLocal)>();
            void AvaliarPosicoes(Estudo estudo)
            {
                double? anguloColetor = caixas.Count > 0 ? AnguloDeReferenciaDoColetor(contexto.Destinos, rumo, geometria) : null;
                var estudos = DispararEstudos(pecas, contexto, geometria, originais, selecionadas, ambientes,
                    caixas, ralos, anguloColetor, rumo, cancelar, estudo);
                foreach (var item in estudos)
                {
                    cancelar.ThrowIfCancellationRequested();
                    ColetarEstudo(item, cenarios, caixas, ralos, ambientes, result, avisos);
                }
            }

            // Onde o recinto só apareceu pelo corte das paredes, conservar a implantação executiva
            // e as suas reservas. O coletor só exige procurar outra posição se ainda não foi atendido.
            bool par = ParComColetor(pecas, contexto, caixas);
            bool porEtapas = par && caixas[0].AmbienteId.Contains(":corte:");
            bool Atendeu() => result.Any(r => r.Cenario.Rede.DestinosAtendidos.Count > 0);
            AvaliarPosicoes(porEtapas ? Estudo.Atual : Estudo.Completo);
            if (porEtapas && !Atendeu()) AvaliarPosicoes(Estudo.Giro);
            if (par && !Atendeu() && PodeAproximar(pecas, contexto, caixas[0], geometria))
                AvaliarPosicoes(Estudo.Aproximacao);
            if (porEtapas && !Atendeu()) AvaliarPosicoes(Estudo.Laterais);
            if (result.Count == 0 && CaixaSemRecinto(pecas, contexto, geometria, originais) is GeometriaPecaImplantacao caixa)
            {
                caixas.Add(caixa);
                AvaliarPosicoes(Estudo.Giro);
                if (result.Count > 0)
                    avisos.Add($"Caixa {caixa.Id}: giro no centro sem perímetro de ambiente. Confira paredes e vizinhos não levantados.");
            }

            if (result.Count == 0)
            {
                var mensagens = avisos.Distinct();
                if (contexto.Destinos?.Count > 0)
                    mensagens = mensagens.OrderByDescending(a => a.Contains("Nenhuma das rotas avaliadas"));
                throw new ArgumentException(string.Join(Environment.NewLine, mensagens));
            }
            return SelecionarEOrdenar(result, contexto, caixas, avisos.Distinct().ToArray());
        }

        private static void ValidarEntrada(IReadOnlyList<PecaSanitaria> pecas, ref ContextoImplantacao contexto,
            out List<GeometriaPecaImplantacao> geometria, out List<string> avisos)
        {
            if (pecas == null || pecas.Count < 2 || pecas.Any(p => p == null) || pecas.Select(p => p.Id).Distinct().Count() != pecas.Count)
                throw new ArgumentException("Selecione duas ou mais peças de esgoto distintas para o estudo.");
            contexto = contexto ?? new ContextoImplantacao();
            var lista = (contexto.Geometrias ?? Array.Empty<GeometriaPecaImplantacao>()).Where(g => g != null && Medida.Finito(g.CentroMm)).ToList();
            if (lista.GroupBy(g => g.Id).Any(g => g.Count() > 1)) throw new ArgumentException("Há geometrias de peças com ID duplicado.");
            avisos = new List<string>();
            if (!string.IsNullOrWhiteSpace(contexto.Motivo)) avisos.Add(contexto.Motivo);
            foreach (var p in pecas.Where(p => lista.All(g => g.Id != p.Id)))
                lista.Add(new GeometriaPecaImplantacao(p.Id, p.Tipo, p.SaidaMm));
            geometria = lista;
        }

        private static Dictionary<string, AmbienteImplantacao> MapearAmbientes(IReadOnlyList<AmbienteImplantacao> lista) =>
            (lista ?? Array.Empty<AmbienteImplantacao>())
                .Where(a => a != null && !string.IsNullOrWhiteSpace(a.Id) && a.ContornosMm?.Count > 0 && a.ContornosMm.All(Valido))
                .GroupBy(a => a.Id).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());

        private static void ClassificarMoveis(List<GeometriaPecaImplantacao> geometria, HashSet<int> selecionadas,
            Dictionary<string, AmbienteImplantacao> ambientes, Dictionary<int, PosicaoPecaImplantacao> originais,
            List<string> avisos, out List<GeometriaPecaImplantacao> caixas, out List<GeometriaPecaImplantacao> ralos)
        {
            caixas = new List<GeometriaPecaImplantacao>();
            ralos = new List<GeometriaPecaImplantacao>();
            foreach (var g in geometria.Where(g => selecionadas.Contains(g.Id) && !g.Fixa &&
                (g.Tipo == TipoPecaSanitaria.CaixaSifonada || (g.RaloLinear &&
                (g.Tipo == TipoPecaSanitaria.RaloSeco || g.Tipo == TipoPecaSanitaria.RaloSifonado)))).OrderBy(g => g.Id))
            {
                if (string.IsNullOrEmpty(g.AmbienteId) || !ambientes.ContainsKey(g.AmbienteId) || !Valido(originais[g.Id].ContornoPropostoMm))
                {
                    avisos.Add($"Peça {g.Id}: falta perímetro do ambiente ou contorno físico da peça para propor deslocamento.");
                    continue;
                }
                if (g.Tipo == TipoPecaSanitaria.CaixaSifonada) caixas.Add(g);
                else ralos.Add(g);
            }
            if (caixas.Count + ralos.Count == 0 && avisos.Count == 0)
                avisos.Add("A seleção não contém caixa sifonada ou ralo linear móvel com referência espacial para comparar posições.");
        }

        private static double? AnguloDeReferenciaDoColetor(IReadOnlyList<DestinoSanitario> destinos, Ponto? rumo,
            List<GeometriaPecaImplantacao> geometria)
        {
            var esgoto = destinos?.FirstOrDefault(d => d != null && d.Rede == TipoTrechoSanitario.Esgoto && Math.Abs(d.DirecaoExterna.Z) <= 0.1);
            if (esgoto != null) return Math.Atan2(-esgoto.DirecaoExterna.Y, -esgoto.DirecaoExterna.X);
            if (rumo.HasValue) return Math.Atan2(rumo.Value.Y, rumo.Value.X);
            var bacia = geometria.FirstOrDefault(g => g.Tipo == TipoPecaSanitaria.Bacia && Unitario(g.Frente).HasValue);
            return bacia == null ? (double?)null : Math.Atan2(bacia.Frente.Value.Y, bacia.Frente.Value.X);
        }

        private static bool PodeGirarCaixa(PecaSanitaria caixa) =>
            !caixa.GiroDeCaixaBloqueado && caixa.DirecaoSaida.HasValue &&
            caixa.Entradas?.Any(e => e?.FontesLigadas?.Count > 0) != true;

        private static bool ParComColetor(IReadOnlyList<PecaSanitaria> pecas, ContextoImplantacao contexto,
            List<GeometriaPecaImplantacao> caixas) =>
            caixas.Count == 1 && pecas.Count == 2 && pecas.Any(p => p.Tipo == TipoPecaSanitaria.Bacia) &&
            pecas.Any(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada && p.Id == caixas[0].Id) &&
            contexto.Destinos?.Count == 1 && contexto.Destinos[0]?.Rede == TipoTrechoSanitario.Esgoto &&
            Math.Abs(contexto.Destinos[0].DirecaoExterna.Z) <= 0.1 && !contexto.ParedeDoBoxObrigatoria;

        private static bool PodeAproximar(IReadOnlyList<PecaSanitaria> pecas, ContextoImplantacao contexto,
            GeometriaPecaImplantacao caixa, List<GeometriaPecaImplantacao> geometria)
        {
            var peca = pecas.First(p => p.Id == caixa.Id);
            var bacia = pecas.First(p => p.Tipo == TipoPecaSanitaria.Bacia);
            return PodeGirarCaixa(peca) && ColetorObliquo(peca, contexto.Destinos[0]) &&
                geometria.Any(g => g.Id == bacia.Id && g.Tipo == bacia.Tipo && g.AmbienteId == caixa.AmbienteId);
        }

        private static bool ColetorObliquo(PecaSanitaria caixa, DestinoSanitario destino)
        {
            var saida = caixa.DirecaoSaida.Value;
            var eixo = destino.DirecaoExterna;
            double delta = Math.Atan2(eixo.Y, eixo.X) - Math.Atan2(saida.Y, saida.X);
            return Math.Abs(Math.IEEERemainder(delta, Math.PI / 4)) > Math.PI / 360;
        }

        private static GeometriaPecaImplantacao CaixaSemRecinto(IReadOnlyList<PecaSanitaria> pecas, ContextoImplantacao contexto,
            List<GeometriaPecaImplantacao> geometria, Dictionary<int, PosicaoPecaImplantacao> originais)
        {
            if (pecas.Count != 2 || !pecas.Any(p => p.Tipo == TipoPecaSanitaria.Bacia) || contexto.Destinos?.Count != 1 ||
                contexto.Ambientes?.Count > 0 || contexto.ParedeDoBoxObrigatoria) return null;
            var destino = contexto.Destinos[0];
            var caixa = pecas.FirstOrDefault(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada);
            if (caixa == null || !PodeGirarCaixa(caixa) || destino?.Rede != TipoTrechoSanitario.Esgoto ||
                Math.Abs(destino.DirecaoExterna.Z) > 0.1) return null;
            if (!ColetorObliquo(caixa, destino)) return null;
            return geometria.FirstOrDefault(g => g.Id == caixa.Id && g.Tipo == caixa.Tipo && !g.Fixa &&
                g.AmbienteId == null && Valido(originais[g.Id].ContornoPropostoMm));
        }

        private static IReadOnlyList<double> GirosDaCaixa(IReadOnlyList<PecaSanitaria> pecas, ICollection<int> idsAlvo, double? anguloColetor,
            bool soGradeDoColetor)
        {
            var giros = new List<double> { 0 };
            var giraveis = pecas.Where(p => idsAlvo.Contains(p.Id) && PodeGirarCaixa(p)).ToArray();
            if (giraveis.Length == 0) return giros;
            void Incluir(double rad)
            {
                double norm = Math.IEEERemainder(rad, 2 * Math.PI);
                if (giros.All(g => Math.Abs(Math.IEEERemainder(g - norm, 2 * Math.PI)) > Math.PI / 360))
                    giros.Add(norm);
            }
            if (!soGradeDoColetor)
                foreach (int graus in PassosDeGiroGraus) Incluir(graus * Math.PI / 180);
            if (!anguloColetor.HasValue) return giros;
            foreach (var caixa in giraveis.OrderBy(p => p.Id))
            {
                double angCaixa = Math.Atan2(caixa.DirecaoSaida.Value.Y, caixa.DirecaoSaida.Value.X);
                double delta = anguloColetor.Value - angCaixa;
                for (int k = 0; k < 8; k++) Incluir(delta + k * Math.PI / 4);
            }
            return giros;
        }

        private static List<EstudoDePose> DispararEstudos(IReadOnlyList<PecaSanitaria> pecas, ContextoImplantacao contexto,
            List<GeometriaPecaImplantacao> geometria, Dictionary<int, PosicaoPecaImplantacao> originais, HashSet<int> selecionadas,
            Dictionary<string, AmbienteImplantacao> ambientes, List<GeometriaPecaImplantacao> caixas, List<GeometriaPecaImplantacao> ralos,
            double? anguloColetor, Ponto? rumo, CancellationToken cancelar, Estudo estudo)
        {
            var estudos = new List<EstudoDePose>();
            var mapaPecas = pecas.ToDictionary(p => p.Id);

            void Estudar(string nome, Dictionary<int, PosicaoPecaImplantacao> propostas, bool giroNoLocal)
            {
                var poses = geometria.Where(g => selecionadas.Contains(g.Id) || g.Tipo == TipoPecaSanitaria.Chuveiro)
                    .OrderBy(g => g.Id).Select(g => propostas.TryGetValue(g.Id, out var p) ? p : originais[g.Id]).ToArray();
                var mudancas = poses.Where(p => p.Movida).ToDictionary(p => p.Id);
                var projetadas = pecas.Select(p => propostas.TryGetValue(p.Id, out var pos) ? pos.Transformar(p) : p).ToArray();
                var redes = estudos.FirstOrDefault(e => e.Tarefa != null && MesmaPosicao(e.Mudancas, mudancas, 0, 0))?.Tarefa;
                if (redes == null)
                    redes = Task.Run(() => PlanejadorSanitario.GerarComRumoResolvido(projetadas, contexto.Destinos, rumo, cancelar), cancelar);
                var item = new EstudoDePose
                {
                    Nome = nome, GiroNoLocal = giroNoLocal,
                    Poses = poses, Mudancas = mudancas, Projetadas = projetadas, Tarefa = redes
                };
                estudos.Add(item);
            }

            if (estudo == Estudo.Completo || estudo == Estudo.Atual)
                Estudar("Implantação atual", new Dictionary<int, PosicaoPecaImplantacao>(), false);
            if (estudo == Estudo.Atual) return estudos;
            if (estudo == Estudo.Aproximacao)
            {
                foreach (var proposta in AproximarDoColetor(pecas, contexto.Destinos[0], caixas[0], geometria, originais, ambientes))
                {
                    cancelar.ThrowIfCancellationRequested();
                    Estudar("Caixa aproximada do coletor", proposta, false);
                }
                return estudos;
            }

            var idsCaixasMoveis = new HashSet<int>(caixas.Where(c => PodeGirarCaixa(mapaPecas[c.Id])).Select(c => c.Id));
            foreach (var lados in Distribuicoes(caixas))
            foreach (bool moverRalo in ralos.Count > 0 ? new[] { false, true } : new[] { false })
            {
                bool giroNoLocal = lados.Count == 0 && !moverRalo;
                if (estudo != Estudo.Completo && (estudo == Estudo.Giro) != giroNoLocal) continue;
                var alvosDeGiro = giroNoLocal ? (ICollection<int>)idsCaixasMoveis : lados.Keys;
                string nome = NomearImplantacao(lados, caixas, ralos, moverRalo, ambientes, giroNoLocal ? idsCaixasMoveis : null);
                foreach (double giro in GirosDaCaixa(pecas, alvosDeGiro, anguloColetor, estudo != Estudo.Completo))
                {
                    cancelar.ThrowIfCancellationRequested();
                    if (giroNoLocal && Math.Abs(giro) < 1e-6) continue;
                    try
                    {
                        var propostas = ConstruirPropostas(lados, giro, giroNoLocal, moverRalo, caixas, ralos,
                            mapaPecas, geometria, originais, selecionadas, ambientes, contexto.ParedeDoBoxObrigatoria);
                        if (propostas.Values.All(p => !p.Movida)) continue;
                        Estudar(nome, propostas, giroNoLocal);
                    }
                    catch (ArgumentException e)
                    {
                        if (Math.Abs(giro) < 1e-6) estudos.Add(new EstudoDePose { Recusa = nome + " — " + e.Message });
                    }
                }
            }
            return estudos;
        }

        // Para um coletor oblíquo, ganhar queda reduzindo o percurso sem mudar a cota.
        // Um único avanço de até 200 mm e só as saídas a até 45° da direção da boca.
        private static IEnumerable<Dictionary<int, PosicaoPecaImplantacao>> AproximarDoColetor(
            IReadOnlyList<PecaSanitaria> pecas, DestinoSanitario destino, GeometriaPecaImplantacao caixa,
            List<GeometriaPecaImplantacao> geometria, Dictionary<int, PosicaoPecaImplantacao> originais,
            Dictionary<string, AmbienteImplantacao> ambientes)
        {
            var bacia = originais[pecas.First(p => p.Tipo == TipoPecaSanitaria.Bacia).Id].ContornoPropostoMm;
            var saida = pecas.First(p => p.Id == caixa.Id).DirecaoSaida.Value;
            var delta = Vetor(caixa.CentroMm, destino.PontoMm);
            var rumo = Unitario(delta);
            if (!rumo.HasValue || !Valido(bacia)) yield break;
            var centro = Somar(caixa.CentroMm, rumo.Value, Math.Min(200, Math.Sqrt(Dot(delta, delta)) / 2));
            var eixo = destino.DirecaoExterna;
            var angulo = Math.Atan2(-eixo.Y, -eixo.X);
            var ids = new HashSet<int> { caixa.Id };
            foreach (double giro in GirosDaCaixa(pecas, ids, angulo, true))
            {
                if (Math.Abs(giro) < 1e-6) continue;
                var pose = new PosicaoPecaImplantacao(caixa, centro, giro);
                if (Dot(pose.Girar(saida), rumo.Value) < Math.Sqrt(0.5) - 1e-6) continue;
                if (!PoseCabeContraFixos(caixa, pose, geometria, originais, ambientes, ids)) continue;
                if (!ComFolga(pose.ContornoPropostoMm, bacia) || !ComFolga(bacia, pose.ContornoPropostoMm)) continue;
                yield return new Dictionary<int, PosicaoPecaImplantacao> { [caixa.Id] = pose };
            }
        }

        private static bool ComFolga(IReadOnlyList<Ponto> vertices, IReadOnlyList<Ponto> borda)
        {
            foreach (var p in vertices)
            for (int i = 0; i < borda.Count; i++)
                if (Medida.Horizontal(p, Projetar(p, borda[i], borda[(i + 1) % borda.Count])) < FolgaLateral - Tolerancia)
                    return false;
            return true;
        }

        private static void ColetarEstudo(EstudoDePose item, List<Dictionary<int, PosicaoPecaImplantacao>> cenarios,
            List<GeometriaPecaImplantacao> caixas, List<GeometriaPecaImplantacao> ralos,
            Dictionary<string, AmbienteImplantacao> ambientes, List<(ImplantacaoSanitaria Cenario, bool GiroNoLocal)> result, List<string> avisos)
        {
            if (item.Recusa != null) { avisos.Add(item.Recusa); return; }
            if (cenarios.Any(c => MesmaPosicao(c, item.Mudancas, 1, 0.1))) return;
            IReadOnlyList<AlternativaSanitaria> redes;
            try { redes = item.Tarefa.GetAwaiter().GetResult(); }
            catch (ArgumentException e)
            {
                if (!item.GiroNoLocal) avisos.Add(item.Nome + " — " + e.Message);
                return;
            }
            cenarios.Add(item.Mudancas);
            var criterios = MontarCriterios(caixas, ralos, item.Mudancas, ambientes, item.GiroNoLocal);
            foreach (var rede in redes)
                result.Add((new ImplantacaoSanitaria(item.Nome + " · " + rede.Nome, rede, item.Projetadas, item.Poses, criterios), item.GiroNoLocal));
        }

        private static string NomearImplantacao(Dictionary<int, int> lados, List<GeometriaPecaImplantacao> caixas,
            List<GeometriaPecaImplantacao> ralos, bool moverRalo, Dictionary<string, AmbienteImplantacao> ambientes, HashSet<int> noLocal)
        {
            if (noLocal != null)
                return caixas.Count == 1 ? "Caixa girada no local" :
                    string.Join(" + ", caixas.Where(c => noLocal.Contains(c.Id)).Select(c => $"Caixa {c.Id} girada no local"));
            string nomeCaixa = lados.Count == 0 ? null : string.Join(" + ", lados.Select(par =>
                "Caixa" + (caixas.Count == 1 ? "" : " " + par.Key) + " à " + (par.Value > 0 ? "direita" : "esquerda") + " da bacia"));
            bool soBox = ralos.Count > 0 && ralos.All(g => ambientes[g.AmbienteId].BoxConfirmado);
            string nomeRalo = !moverRalo ? null : "Ralo na parede oposta " + (soBox ? "do box" : "ao chuveiro");
            return string.Join(" + ", new[] { nomeCaixa, nomeRalo }.Where(x => x != null));
        }

        private static string[] MontarCriterios(List<GeometriaPecaImplantacao> caixas, List<GeometriaPecaImplantacao> ralos,
            Dictionary<int, PosicaoPecaImplantacao> mudancas, Dictionary<string, AmbienteImplantacao> ambientes, bool giroNoLocal)
        {
            var criterios = new List<string>();
            if (!giroNoLocal && caixas.Any(g => mudancas.ContainsKey(g.Id)))
                criterios.Add("A implantação adota 100 mm entre as bordas da caixa e da bacia como folga de estudo. Conferir acesso e acabamentos.");
            if (ralos.Any(g => mudancas.ContainsKey(g.Id)))
            {
                criterios.Add("O ralo mantém 30 mm de folga de estudo junto à parede. Conferir impermeabilização, caimento do piso e detalhe do fabricante.");
                if (ralos.Any(g => mudancas.ContainsKey(g.Id) && !ambientes[g.AmbienteId].BoxConfirmado))
                    criterios.Add("A parede oposta pertence ao perímetro do ambiente. Confirmar a posição do fechamento do box.");
            }
            return criterios.ToArray();
        }

        private static Dictionary<int, PosicaoPecaImplantacao> ConstruirPropostas(Dictionary<int, int> lados, double giro,
            bool giroNoLocal, bool moverRalo, List<GeometriaPecaImplantacao> caixas, List<GeometriaPecaImplantacao> ralos,
            Dictionary<int, PecaSanitaria> mapaPecas, List<GeometriaPecaImplantacao> geometria,
            Dictionary<int, PosicaoPecaImplantacao> originais, HashSet<int> selecionadas,
            Dictionary<string, AmbienteImplantacao> ambientes, bool paredeBoxObrigatoria)
        {
            var propostas = new Dictionary<int, PosicaoPecaImplantacao>();
            if (giroNoLocal)
            {
                foreach (var g in caixas.Where(c => PodeGirarCaixa(mapaPecas[c.Id])))
                    propostas[g.Id] = new PosicaoPecaImplantacao(g, g.CentroMm, giro);
            }
            else
            {
                var idsMoveis = new HashSet<int>(lados.Keys);
                if (moverRalo) idsMoveis.UnionWith(ralos.Select(r => r.Id));
                foreach (var g in caixas.Where(c => lados.ContainsKey(c.Id)))
                {
                    double radianos = PodeGirarCaixa(mapaPecas[g.Id]) ? giro : 0;
                    propostas[g.Id] = PosicionarCaixaLateral(g, lados[g.Id], radianos, geometria, originais, selecionadas, ambientes, idsMoveis);
                }
                if (moverRalo)
                    foreach (var g in ralos)
                    {
                        var ambiente = ambientes[g.AmbienteId];
                        if (paredeBoxObrigatoria && !ambiente.BoxConfirmado)
                            throw new ArgumentException("O perímetro do box não está identificado.");
                        var chuveiro = Referencia(g, geometria, selecionadas, TipoPecaSanitaria.Chuveiro, "chuveiro");
                        propostas[g.Id] = PosicionarRalo(g, chuveiro, ambiente);
                    }
            }
            ConferirContornos(propostas, geometria, ambientes, originais);
            return propostas;
        }

        private static PosicaoPecaImplantacao PosicionarCaixaLateral(GeometriaPecaImplantacao g, int lado, double radianos,
            List<GeometriaPecaImplantacao> geometria, Dictionary<int, PosicaoPecaImplantacao> originais,
            HashSet<int> selecionadas, Dictionary<string, AmbienteImplantacao> ambientes, HashSet<int> idsMoveis)
        {
            var bacia = Referencia(g, geometria, selecionadas, TipoPecaSanitaria.Bacia, "bacia");
            var frente = Unitario(bacia.Frente);
            if (!frente.HasValue || !Valido(originais[bacia.Id].ContornoPropostoMm))
                throw new ArgumentException($"Bacia {bacia.Id}: falta frente ou contorno para identificar o lado.");
            var lateral = new Ponto(lado * frente.Value.Y, -lado * frente.Value.X, 0);
            var orientada = new PosicaoPecaImplantacao(g, g.CentroMm, radianos);
            double distLateral = Extremo(originais[bacia.Id], lateral, true) - Extremo(orientada, lateral, false) + FolgaLateral;
            var baseLateral = Somar(new Ponto(bacia.CentroMm.X, bacia.CentroMm.Y, g.CentroMm.Z), lateral, distLateral);

            double avancoFrente = Math.Max(0, Extremo(originais[bacia.Id], frente.Value, true) - Extremo(orientada, frente.Value, true));
            double recuoTras = Math.Min(0, Extremo(originais[bacia.Id], frente.Value, false) - Extremo(orientada, frente.Value, false));
            var avancos = new[] { 0d, avancoFrente, 0.5 * avancoFrente, recuoTras }.Distinct();

            PosicaoPecaImplantacao primeira = null;
            foreach (double avanco in avancos)
            {
                var candidata = new PosicaoPecaImplantacao(g, Somar(baseLateral, frente.Value, avanco), radianos);
                if (primeira == null) primeira = candidata;
                if (PoseCabeContraFixos(g, candidata, geometria, originais, ambientes, idsMoveis))
                    return candidata;
            }
            // A conferência final explica por que a posição central foi recusada.
            return primeira;
        }

        private static bool PoseCabeContraFixos(GeometriaPecaImplantacao g, PosicaoPecaImplantacao candidata,
            List<GeometriaPecaImplantacao> geometria, Dictionary<int, PosicaoPecaImplantacao> originais,
            Dictionary<string, AmbienteImplantacao> ambientes, HashSet<int> idsMoveis)
        {
            if (!Cabe(ambientes[g.AmbienteId], candidata.ContornoPropostoMm)) return false;
            foreach (var outra in geometria.Where(x => x.Id != g.Id && x.AmbienteId == g.AmbienteId && !idsMoveis.Contains(x.Id)))
            {
                var vizinha = originais[outra.Id];
                if (!Valido(vizinha.ContornoPropostoMm))
                {
                    if (outra.Tipo == TipoPecaSanitaria.Chuveiro) continue;
                    return false;
                }
                if (Sobrepoe(candidata.ContornoPropostoMm, vizinha.ContornoPropostoMm)) return false;
            }
            return true;
        }

        // A peça movida precisa caber no ambiente e não encostar nas vizinhas.
        private static void ConferirContornos(Dictionary<int, PosicaoPecaImplantacao> propostas, List<GeometriaPecaImplantacao> geometria,
            Dictionary<string, AmbienteImplantacao> ambientes, Dictionary<int, PosicaoPecaImplantacao> originais)
        {
            foreach (var p in propostas.Values.Where(p => p.Movida))
            {
                var g = geometria.First(x => x.Id == p.Id);
                // Sem recinto só há estudo de giro no centro, contra todos os corpos disponíveis.
                if (g.AmbienteId == null ? !p.CentroPropostoMm.Equals(p.CentroOriginalMm)
                    : !Cabe(ambientes[g.AmbienteId], p.ContornoPropostoMm))
                    throw new ArgumentException($"O contorno da peça {p.Id} alcança o limite ou uma abertura do ambiente.");
                foreach (var outra in geometria.Where(x => x.Id != p.Id && (g.AmbienteId == null || x.AmbienteId == g.AmbienteId ||
                    (g.Tipo == TipoPecaSanitaria.CaixaSifonada && x.Tipo == TipoPecaSanitaria.Bacia && x.AmbienteId == null))))
                {
                    var vizinha = propostas.TryGetValue(outra.Id, out var movida) ? movida : originais[outra.Id];
                    if (!Valido(vizinha.ContornoPropostoMm))
                    {
                        if (outra.Tipo == TipoPecaSanitaria.Chuveiro) continue;
                        throw new ArgumentException($"Peça {outra.Id}: falta o contorno para excluir sobreposição.");
                    }
                    if (Sobrepoe(p.ContornoPropostoMm, vizinha.ContornoPropostoMm))
                        throw new ArgumentException($"Os contornos das peças {p.Id} e {outra.Id} se sobrepõem.");
                }
            }
        }

        private static bool MesmaPosicao(Dictionary<int, PosicaoPecaImplantacao> a, Dictionary<int, PosicaoPecaImplantacao> b,
            double toleranciaMm, double toleranciaGraus) =>
            a.Count == b.Count && b.All(m => a.TryGetValue(m.Key, out var p) &&
                Dentro(Medida.Horizontal(p.CentroPropostoMm, m.Value.CentroPropostoMm), toleranciaMm) &&
                Dentro(Math.Abs(p.RotacaoGraus - m.Value.RotacaoGraus), toleranciaGraus));

        private static bool Dentro(double diferenca, double tolerancia) => tolerancia == 0 ? diferenca == 0 : diferenca < tolerancia;

        private static ImplantacaoSanitaria[] SelecionarEOrdenar(List<(ImplantacaoSanitaria Cenario, bool GiroNoLocal)> result, ContextoImplantacao contexto,
            List<GeometriaPecaImplantacao> caixas, string[] comuns)
        {
            var idsCaixas = new HashSet<int>(caixas.Select(g => g.Id));
            bool usarDrenagem = contexto.DirecaoSaidaPreferida.HasValue;
            var candidatos = result.Select(item =>
            {
                var c = item.Cenario;
                double graus = c.Posicoes.Where(p => idsCaixas.Contains(p.Id)).Sum(p => Math.Abs(p.RotacaoGraus));
                return new GiroDaCaixa(c, graus, usarDrenagem || c.Rede.DestinosSelecionados.Count > 0
                    ? PlanejadorSanitario.CustoParaEscolha(c.Rede.Trechos, c.Pecas, true, usarDrenagem ? c.Rede.DestinosAtendidos : null)
                    : default((int, int, double, int, double)?)) { GiroNoLocal = item.GiroNoLocal };
            }).ToArray();

            var atuaisPorRede = candidatos.Where(a => a.Cenario.Existente)
                .GroupBy(a => a.Cenario.Rede.Nome).ToDictionary(g => g.Key, g => GiroDaCaixa.EmOrdem(g).First());
            var melhorAtual = GiroDaCaixa.EmOrdem(atuaisPorRede.Values).FirstOrDefault();

            var escolhidos = candidatos.GroupBy(a => a.Cenario.Nome).Select(g =>
            {
                var itens = g.ToArray();
                if (!itens[0].GiroNoLocal) return GiroDaCaixa.Escolher(itens);
                var referencia = atuaisPorRede.TryGetValue(itens[0].Cenario.Rede.Nome, out var atual) ? atual : melhorAtual;
                return GiroDaCaixa.Escolher(itens, referencia, exigirGanho: referencia != null);
            }).Where(x => x != null).ToArray();

            var ordenados = escolhidos.GroupBy(a => a.Cenario.Rede.GrupoDeEscolha).OrderBy(grupo => grupo.Key).SelectMany(grupo =>
                AlternarPosicoes(grupo, a => a.Cenario.Nome, GiroDaCaixa.EmOrdem));
            ImplantacaoSanitaria ComAvisos(ImplantacaoSanitaria c) => new ImplantacaoSanitaria(c.Nome, c.Rede,
                c.Pecas, c.Posicoes, comuns.Concat(c.Pendencias).Distinct().ToArray());
            return ordenados.Select(a => a.Reserva == null ? ComAvisos(a.Cenario) :
                ComAvisos(a.Cenario).ComReservaDeMontagem(ComAvisos(a.Reserva))).ToArray();
        }

        private static IEnumerable<Dictionary<int, int>> Distribuicoes(IReadOnlyList<GeometriaPecaImplantacao> caixas)
        {
            yield return new Dictionary<int, int>();
            foreach (int lado in new[] { 1, -1 })
            {
                if (caixas.Count == 0) yield break;
                yield return caixas.ToDictionary(c => c.Id, c => lado);
                if (caixas.Count < 2) continue;
                var alternada = new Dictionary<int, int>();
                for (int i = 0; i < caixas.Count; i++) alternada[caixas[i].Id] = i % 2 == 0 ? lado : -lado;
                yield return alternada;
                // Também estudar uma caixa de cada vez: uma referência ausente não elimina as opções das demais.
                foreach (var c in caixas) yield return new Dictionary<int, int> { [c.Id] = lado };
            }
        }

        private static GeometriaPecaImplantacao Referencia(GeometriaPecaImplantacao p, List<GeometriaPecaImplantacao> geometrias,
            HashSet<int> selecionadas, TipoPecaSanitaria tipo, string nome)
        {
            var locais = geometrias.Where(g => g.AmbienteId == p.AmbienteId && g.Tipo == tipo).ToArray();
            var escolhidas = locais.Where(g => selecionadas.Contains(g.Id) || g.Selecionada).ToArray();
            var candidatas = (escolhidas.Length == 0 ? locais : escolhidas).OrderBy(g => Medida.Horizontal(p.CentroMm, g.CentroMm)).ThenBy(g => g.Id).ToArray();
            if (candidatas.Length == 0) throw new ArgumentException($"Peça {p.Id}: falta {nome} no mesmo ambiente.");
            if (candidatas.Length > 1 && Math.Abs(Medida.Horizontal(p.CentroMm, candidatas[0].CentroMm) -
                Medida.Horizontal(p.CentroMm, candidatas[1].CentroMm)) <= 1)
                throw new ArgumentException($"Peça {p.Id}: há duas referências de {nome} à mesma distância.");
            return candidatas[0];
        }

        private static double Extremo(PosicaoPecaImplantacao p, Ponto eixo, bool maior)
        {
            var projecoes = p.ContornoPropostoMm.Select(v => Dot(Vetor(p.CentroPropostoMm, v), eixo));
            return maior ? projecoes.Max() : projecoes.Min();
        }

        private static PosicaoPecaImplantacao PosicionarRalo(GeometriaPecaImplantacao g, GeometriaPecaImplantacao chuveiro, AmbienteImplantacao ambiente)
        {
            var eixo = Unitario(g.EixoLongitudinal);
            if (!eixo.HasValue) throw new ArgumentException($"Ralo {g.Id}: falta o eixo longitudinal da família.");
            var paredes = (ambiente.Paredes ?? Array.Empty<ParedeImplantacao>()).Where(w => w != null &&
                Medida.Finito(w.InicioMm) && Medida.Finito(w.FimMm) && Medida.Horizontal(w.InicioMm, w.FimMm) > 1).ToArray();
            var frente = Unitario(chuveiro.Frente);
            if (!chuveiro.ParedeHospedeiraId.HasValue && !frente.HasValue)
                throw new ArgumentException($"Chuveiro {chuveiro.Id}: falta parede hospedeira ou orientação para identificar a parede de referência.");
            var candidatas = paredes.Where(w => !chuveiro.ParedeHospedeiraId.HasValue || w.Id == chuveiro.ParedeHospedeiraId)
                .Select(w => new { Parede = w, Pe = Projetar(chuveiro.CentroMm, w.InicioMm, w.FimMm) })
                .OrderBy(w => Medida.Horizontal(w.Pe, chuveiro.CentroMm));
            ParedeImplantacao host = null;
            Ponto origem = default, normal = default;
            foreach (var candidata in candidatas)
            {
                var w = candidata.Parede;
                var d = Unitario(Vetor(w.InicioMm, w.FimMm)).Value;
                var n = new Ponto(-d.Y, d.X, 0);
                if (!Contem(ambiente, Somar(candidata.Pe, n, 2))) n = new Ponto(-n.X, -n.Y, 0);
                if (!Contem(ambiente, Somar(candidata.Pe, n, 2))) continue;
                if (!chuveiro.ParedeHospedeiraId.HasValue &&
                    (Medida.Horizontal(candidata.Pe, chuveiro.CentroMm) > 350 || Dot(n, frente.Value) < 0.9)) continue;
                host = w; normal = n; origem = Somar(candidata.Pe, n, 2); break;
            }
            if (host == null) throw new ArgumentException($"Chuveiro {chuveiro.Id}: nenhuma parede física de referência reconhecida no perímetro.");
            var oposto = PrimeiraFronteira(ambiente, origem, normal);
            if (!oposto.HasValue) throw new ArgumentException("O perímetro não determina uma parede em frente ao chuveiro.");
            foreach (var w in paredes.Where(w => w.Id != host.Id && Medida.Horizontal(oposto.Value, Projetar(oposto.Value, w.InicioMm, w.FimMm)) < 2))
            {
                var u = Unitario(Vetor(w.InicioMm, w.FimMm)).Value;
                if (Math.Abs(Dot(u, normal)) > 0.71) continue;
                if (Dot(u, eixo.Value) < 0) u = new Ponto(-u.X, -u.Y, 0);
                double angulo = Math.Atan2(Cross(eixo.Value, u), Dot(eixo.Value, u));
                var orientada = new PosicaoPecaImplantacao(g, g.CentroMm, angulo);
                var n = new Ponto(-u.Y, u.X, 0);
                if (Dot(n, normal) > 0) n = new Ponto(-n.X, -n.Y, 0);
                var centro = Somar(new Ponto(oposto.Value.X, oposto.Value.Y, g.CentroMm.Z), n, FolgaParede - Extremo(orientada, n, false));
                // Ajustar ao comprimento útil sem ultrapassar as extremidades reais da parede.
                double a = Dot(Vetor(centro, w.InicioMm), u), b = Dot(Vetor(centro, w.FimMm), u);
                double min = Math.Min(a, b) + FolgaParede - Extremo(orientada, u, false);
                double max = Math.Max(a, b) - FolgaParede - Extremo(orientada, u, true);
                if (min > max) continue;
                return new PosicaoPecaImplantacao(g, Somar(centro, u, Math.Max(min, Math.Min(0, max))), angulo);
            }
            throw new ArgumentException("A primeira fronteira em frente ao chuveiro não oferece parede física com extensão para o ralo.");
        }
    }
}
