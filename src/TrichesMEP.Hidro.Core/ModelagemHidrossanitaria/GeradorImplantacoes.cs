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

        // A melhor de cada posição das peças, depois a segunda de cada uma, e assim por diante.
        private static IEnumerable<T> AlternarPosicoes<T>(IEnumerable<T> opcoes, Func<T,string> nome, Func<IEnumerable<T>,IEnumerable<T>> ordenar)
        {
            var porPosicao = opcoes.GroupBy(a=>nome(a).Substring(0,nome(a).LastIndexOf(" · ",StringComparison.Ordinal)))
                .Select(g=>ordenar(g).ToArray()).ToArray();
            return Enumerable.Range(0, porPosicao.Max(g => g.Length))
                .SelectMany(i => ordenar(porPosicao.Where(g => i < g.Length).Select(g => g[i])));
        }

        public static IReadOnlyList<ImplantacaoSanitaria> Gerar(IReadOnlyList<PecaSanitaria> pecas, ContextoImplantacao contexto) =>
            Gerar(pecas, contexto, CancellationToken.None);

        /// <summary>Cancelar interrompe também os estudos em andamento: com muitos núcleos, nenhum fica na fila.</summary>
        public static IReadOnlyList<ImplantacaoSanitaria> Gerar(IReadOnlyList<PecaSanitaria> pecas, ContextoImplantacao contexto, CancellationToken cancelar)
        {
            if (pecas == null || pecas.Count < 2 || pecas.Any(p => p == null) || pecas.Select(p => p.Id).Distinct().Count() != pecas.Count)
                throw new ArgumentException("Selecione duas ou mais peças de esgoto distintas para o estudo.");
            contexto = contexto ?? new ContextoImplantacao();
            // A posição ou o giro de uma peça proposta não muda a indicação de saída da seleção original.
            Ponto? rumo = PlanejadorSanitario.ResolverRumoLivre(pecas,contexto.Destinos,contexto.DirecaoSaidaPreferida);
            var geometria = (contexto.Geometrias ?? Array.Empty<GeometriaPecaImplantacao>()).Where(g => g != null && Medida.Finito(g.CentroMm)).ToList();
            if (geometria.GroupBy(g => g.Id).Any(g => g.Count() > 1)) throw new ArgumentException("Há geometrias de peças com ID duplicado.");
            var avisos = new List<string>();
            if (!string.IsNullOrWhiteSpace(contexto.Motivo)) avisos.Add(contexto.Motivo);
            foreach (var p in pecas.Where(p => geometria.All(g => g.Id != p.Id)))
                geometria.Add(new GeometriaPecaImplantacao(p.Id, p.Tipo, p.SaidaMm));
            var originais = geometria.ToDictionary(g => g.Id, g => new PosicaoPecaImplantacao(g, g.CentroMm, 0));
            var selecionadas = new HashSet<int>(pecas.Select(p => p.Id));
            var ambientes = (contexto.Ambientes ?? Array.Empty<AmbienteImplantacao>())
                .Where(a => a != null && !string.IsNullOrWhiteSpace(a.Id) && a.ContornosMm?.Count > 0 && a.ContornosMm.All(Valido))
                .GroupBy(a => a.Id).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());
            var caixas = new List<GeometriaPecaImplantacao>();
            var ralos = new List<GeometriaPecaImplantacao>();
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
            var result = new List<ImplantacaoSanitaria>();
            var cenarios = new List<Dictionary<int, PosicaoPecaImplantacao>>();
            // Cada posição é um estudo à parte: todas são calculadas em paralelo, e as opções e os avisos entram na ordem dos passos.
            var estudos = new List<(Dictionary<int, PosicaoPecaImplantacao> Mudancas, Task<IReadOnlyList<AlternativaSanitaria>> Redes)>();
            var passos = new List<Action>();
            // A implantação atual permanece disponível mesmo quando faltam ambiente, referências ou dimensões.
            Estudar("Implantação atual", new Dictionary<int, PosicaoPecaImplantacao>());
            foreach (var lados in Distribuicoes(caixas))
            foreach (bool moverRalo in ralos.Count > 0 ? new[] { false, true } : new[] { false })
            foreach (double giro in Giros(lados))
            {
                if (lados.Count == 0 && !moverRalo) continue;
                var propostas = new Dictionary<int, PosicaoPecaImplantacao>();
                string nomeCaixa = lados.Count == 0 ? null : string.Join(" + ", lados.Select(par =>
                    "Caixa" + (caixas.Count == 1 ? "" : " " + par.Key) + " à " + (par.Value > 0 ? "direita" : "esquerda") + " da bacia"));
                bool soBox = ralos.Count > 0 && ralos.All(g => ambientes[g.AmbienteId].BoxConfirmado);
                string nomeRalo = !moverRalo ? null : "Ralo na parede oposta " + (soBox ? "do box" : "ao chuveiro");
                string nome = string.Join(" + ", new[] { nomeCaixa, nomeRalo }.Where(x => x != null));
                try
                {
                    foreach (var g in caixas.Where(c => lados.ContainsKey(c.Id)))
                        {
                            var bacia = Referencia(g, geometria, selecionadas, TipoPecaSanitaria.Bacia, "bacia");
                            var frente = Unitario(bacia.Frente);
                            if (!frente.HasValue || !Valido(originais[bacia.Id].ContornoPropostoMm))
                                throw new ArgumentException($"Bacia {bacia.Id}: falta frente ou contorno para identificar o lado.");
                            var lateral = new Ponto(lados[g.Id] * frente.Value.Y, -lados[g.Id] * frente.Value.X, 0);
                            double bordaBacia = Extremo(originais[bacia.Id], lateral, true);
                            var caixa=pecas.First(p=>p.Id==g.Id);
                            bool manterOrientacao = caixa.GiroDeCaixaBloqueado || !caixa.DirecaoSaida.HasValue ||
                                caixa.Entradas?.Any(e => e?.FontesLigadas?.Count > 0) == true;
                            double radianos = manterOrientacao ? 0 : giro;
                            var orientada=new PosicaoPecaImplantacao(g,g.CentroMm,radianos);
                            double bordaCaixa = Extremo(orientada, lateral, false);
                            var centro = Somar(new Ponto(bacia.CentroMm.X, bacia.CentroMm.Y, g.CentroMm.Z), lateral, bordaBacia - bordaCaixa + FolgaLateral);
                            propostas[g.Id] = new PosicaoPecaImplantacao(g, centro, radianos);
                        }
                    if (moverRalo)
                        foreach (var g in ralos)
                        {
                            var ambiente = ambientes[g.AmbienteId];
                            if (contexto.ParedeDoBoxObrigatoria && !ambiente.BoxConfirmado)
                                throw new ArgumentException("O perímetro do box não está identificado.");
                            var chuveiro = Referencia(g, geometria, selecionadas, TipoPecaSanitaria.Chuveiro, "chuveiro");
                            propostas[g.Id] = PosicionarRalo(g, chuveiro, ambiente);
                        }
                    if (propostas.Values.All(p => !p.Movida)) continue;
                    ConferirContornos(propostas, geometria, ambientes, originais);
                    Estudar(nome, propostas);
                }
                catch (ArgumentException e) { if (giro==0) passos.Add(() => avisos.Add(nome + " — " + e.Message)); }
            }
            foreach (var passo in passos) passo();
            if (result.Count == 0)
            {
                var mensagens=avisos.Distinct();
                if (contexto.Destinos?.Count>0)
                    mensagens=mensagens.OrderByDescending(a=>a.Contains("Nenhuma das rotas avaliadas"));
                throw new ArgumentException(string.Join(Environment.NewLine,mensagens));
            }
            var comuns = avisos.Distinct().ToArray();
            // Cada pose revalida contornos e bocas de entrada. O segundo giro fica como reserva
            // para o ensaio das peças físicas na mesma opção, na ordem de mérito já calculada.
            var idsCaixas=new HashSet<int>(caixas.Select(g=>g.Id));
            var escolhidos=result.Select(c=>new { Cenario=c,Custo=PlanejadorSanitario.CustoDeRota(c.Rede.Trechos,c.Pecas),
                Drenagem=contexto.DirecaoSaidaPreferida.HasValue || c.Rede.DestinosSelecionados.Count>0 ?
                    PlanejadorSanitario.CustoParaEscolha(c.Rede.Trechos,c.Pecas,true,
                        contexto.DirecaoSaidaPreferida.HasValue ? c.Rede.DestinosAtendidos : null) : default,
                Giro=c.Posicoes.Where(p=>idsCaixas.Contains(p.Id)).Sum(p=>Math.Abs(p.RotacaoGraus)) }).GroupBy(a=>a.Cenario.Nome)
                .Select(g=>
                {
                    var baseFixa=g.FirstOrDefault(a=>a.Giro<0.1);
                    var entradas=baseFixa==null ? null : PlanejadorSanitario.RamaisDeEntrada(baseFixa.Cenario);
                    var montagens = g.Where(a=>
                    {
                        if (baseFixa==null || a.Giro<0.1) return true;
                        if (a.Custo.CurvasTotais>baseFixa.Custo.CurvasTotais || a.Custo.Comprimento>baseFixa.Custo.Comprimento+0.1) return false;
                        var propostas=PlanejadorSanitario.RamaisDeEntrada(a.Cenario);
                        return entradas.Count==propostas.Count && entradas.All(e=>propostas.TryGetValue(e.Key,out var p) &&
                            p.Curvas<=e.Value.Curvas && p.Comprimento<=e.Value.Comprimento+0.1);
                    }).OrderBy(a=>a.Cenario.Rede.Preferencia).ThenBy(a=>a.Drenagem).ThenBy(a=>a.Custo).ThenBy(a=>a.Giro).ToArray();
                    var melhor = montagens[0];
                    return new { melhor.Cenario, melhor.Custo, melhor.Drenagem, melhor.Giro,
                        Reserva = montagens.FirstOrDefault(a=>!MesmaGeometria(a.Cenario, melhor.Cenario))?.Cenario };
                }).ToArray();
            var ordenados = escolhidos.GroupBy(a=>a.Cenario.Rede.GrupoDeEscolha).OrderBy(grupo=>grupo.Key).SelectMany(grupo=>
                AlternarPosicoes(grupo,a=>a.Cenario.Nome,
                    lista=>lista.OrderBy(a=>a.Cenario.Rede.Preferencia).ThenBy(a=>a.Drenagem).ThenBy(a=>a.Custo).ThenBy(a=>a.Giro)));
            ImplantacaoSanitaria ComAvisos(ImplantacaoSanitaria c) => new ImplantacaoSanitaria(c.Nome, c.Rede,
                c.Pecas, c.Posicoes, comuns.Concat(c.Pendencias).Distinct().ToArray());
            return ordenados.Select(a => a.Reserva == null ? ComAvisos(a.Cenario) :
                ComAvisos(a.Cenario).ComReservaDeMontagem(ComAvisos(a.Reserva))).ToArray();

            IEnumerable<double> Giros(Dictionary<int,int> lados)
            {
                yield return 0;
                if (!pecas.Any(p=>lados.ContainsKey(p.Id) && !p.GiroDeCaixaBloqueado && p.DirecaoSaida.HasValue)) yield break;
                foreach(int graus in new[]{45,-45,90,-90,135,-135,180}) yield return graus*Math.PI/180;
            }

            void Estudar(string nome, Dictionary<int, PosicaoPecaImplantacao> propostas)
            {
                var poses = geometria.Where(g => selecionadas.Contains(g.Id) || g.Tipo == TipoPecaSanitaria.Chuveiro)
                    .OrderBy(g => g.Id).Select(g => propostas.TryGetValue(g.Id, out var p) ? p : originais[g.Id]).ToArray();
                var mudancas = poses.Where(p => p.Movida).ToDictionary(p => p.Id);
                var projetadas = pecas.Select(p => propostas.TryGetValue(p.Id, out var posicao) ? posicao.Transformar(p) : p).ToArray();
                // A caixa com entradas ligadas não gira: os oito giros dão a mesma posição, e um estudo serve a todos.
                var redes = estudos.FirstOrDefault(e => MesmaPosicao(e.Mudancas, mudancas, 0, 0)).Redes;
                if (redes == null)
                    estudos.Add((mudancas, redes = Task.Run(() => PlanejadorSanitario.GerarComRumoResolvido(projetadas, contexto.Destinos, rumo, cancelar), cancelar)));
                passos.Add(() => Registrar(nome, poses, mudancas, projetadas, redes));
            }

            void Registrar(string nome, PosicaoPecaImplantacao[] poses, Dictionary<int, PosicaoPecaImplantacao> mudancas,
                PecaSanitaria[] projetadas, Task<IReadOnlyList<AlternativaSanitaria>> estudo)
            {
                if (cenarios.Any(c => MesmaPosicao(c, mudancas, 1, 0.1))) return;
                IReadOnlyList<AlternativaSanitaria> redes;
                try { redes = estudo.GetAwaiter().GetResult(); }
                catch (ArgumentException e) { avisos.Add(nome + " — " + e.Message); return; }
                cenarios.Add(mudancas);
                var criterios = new List<string>();
                if (caixas.Any(g => mudancas.ContainsKey(g.Id)))
                    criterios.Add("A implantação adota 100 mm entre as bordas da caixa e da bacia como folga de estudo. Conferir acesso e acabamentos.");
                if (ralos.Any(g => mudancas.ContainsKey(g.Id)))
                {
                    criterios.Add("O ralo mantém 30 mm de folga de estudo junto à parede. Conferir impermeabilização, caimento do piso e detalhe do fabricante.");
                    if (ralos.Any(g => mudancas.ContainsKey(g.Id) && !ambientes[g.AmbienteId].BoxConfirmado))
                        criterios.Add("A parede oposta pertence ao perímetro do ambiente. Confirmar a posição do fechamento do box.");
                }
                foreach (var rede in redes)
                    result.Add(new ImplantacaoSanitaria(nome + " · " + rede.Nome, rede, projetadas, poses, criterios));
            }
        }

        // A peça movida precisa caber no ambiente e não encostar nas vizinhas.
        private static void ConferirContornos(Dictionary<int, PosicaoPecaImplantacao> propostas, List<GeometriaPecaImplantacao> geometria,
            Dictionary<string, AmbienteImplantacao> ambientes, Dictionary<int, PosicaoPecaImplantacao> originais)
        {
            foreach (var p in propostas.Values.Where(p => p.Movida))
            {
                var g = geometria.First(x => x.Id == p.Id);
                if (!Cabe(ambientes[g.AmbienteId], p.ContornoPropostoMm))
                    throw new ArgumentException($"O contorno da peça {p.Id} alcança o limite ou uma abertura do ambiente.");
                foreach (var outra in geometria.Where(x => x.Id != p.Id && x.AmbienteId == g.AmbienteId))
                {
                    var vizinha = propostas.TryGetValue(outra.Id, out var movida) ? movida : originais[outra.Id];
                    if (!Valido(vizinha.ContornoPropostoMm))
                    {
                        // Chuveiro de parede é referência aérea. Demais corpos desconhecidos podem ocupar o piso.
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

        // Tolerância zero pede igualdade. As demais ficam abertas no limite.
        private static bool Dentro(double diferenca, double tolerancia) => tolerancia == 0 ? diferenca == 0 : diferenca < tolerancia;

        // O planejador repete a mesma rede em mais de uma tentativa. A reserva tem de ser outra geometria.
        private static bool MesmaGeometria(ImplantacaoSanitaria a, ImplantacaoSanitaria b) =>
            ReferenceEquals(a.Posicoes, b.Posicoes) && a.Rede.Trechos.Count == b.Rede.Trechos.Count &&
            a.Rede.Trechos.Zip(b.Rede.Trechos, (t, o) => t.DnMm == o.DnMm && Medida.Comprimento(t.InicioMm, o.InicioMm) < 1 &&
                Medida.Comprimento(t.FimMm, o.FimMm) < 1).All(igual => igual);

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
