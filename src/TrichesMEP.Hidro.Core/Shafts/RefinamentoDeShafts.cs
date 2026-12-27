using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Um desvio ou um conjunto de desvios que precisam mudar juntos.</summary>
    public sealed class AlteracaoDeShafts
    {
        internal AlteracaoDeShafts(int[] indices, IReadOnlyList<OpcaoDeTransicao> antes, IReadOnlyList<OpcaoDeTransicao> depois)
        {
            Indices = indices;
            Nome = string.Join(" + ", indices.Select(i => Nomes(antes[i])));
            string Coluna(IReadOnlyList<OpcaoDeTransicao> plano) => string.Join(Environment.NewLine,
                indices.Select(i => (indices.Length > 1 ? Nomes(plano[i]) + " · " : "") + Descrever(plano[i])));
            Antes = Coluna(antes);
            Depois = Coluna(depois);
            var motivos = new List<string>();
            if (indices.Length > 1) motivos.Add("Aplique em conjunto para manter espaço entre as redes.");
            foreach (int i in indices)
            {
                var a = antes[i].Origens[0];
                var b = depois[i].Origens[0];
                if (a.Local != b.Local)
                {
                    double deslocamento = Medida.Horizontal(a.Local.Centro, b.Local.Centro);
                    motivos.Add($"Deslocar a reserva de {a.Lugar.Nome} em {Numero(deslocamento / 1000, "0.00")} m " +
                        $"para {Objetivo(antes[i], depois[i])}. Distância ao aparelho de {Numero(a.Lugar.DistanciaMm.Value / 1000, "0.00")} " +
                        $"para {Numero(b.Lugar.DistanciaMm.Value / 1000, "0.00")} m.");
                    motivos.AddRange(b.Avisos);
                }
                if (depois[i].Local.RecuoExtraEmDn > 0)
                    motivos.Add("Recuar as curvas de " + Nomes(depois[i]) + " com a queda prevista.");
            }
            if (motivos.Count == 0)
            {
                var a = antes[indices[0]];
                var b = depois[indices[0]];
                double maior = a.Prumadas.Zip(b.Prumadas, (x, y) => Medida.Horizontal(x.Ponto, y.Ponto))
                    .Concat(a.Local.Descida.Tubos.Zip(b.Local.Descida.Tubos, (x, y) => Medida.Horizontal(x.Centro, y.Centro))).Max();
                if (maior > Medida.Epsilon)
                    motivos.Add($"Reposicionar os tubos em até {Numero(maior, "0.#")} mm dentro das reservas para acomodar as bolsas.");
                motivos.Add("Ajustar o traçado aos ângulos comerciais e conferir a queda.");
            }
            Motivo = string.Join(" ", motivos.Distinct());
        }

        internal int[] Indices { get; }
        public string Nome { get; }
        public string Antes { get; }
        public string Depois { get; }
        public string Motivo { get; }

        internal static string Objetivo(OpcaoDeTransicao a, OpcaoDeTransicao b)
        {
            var piso = a.Local.Descida.Caminho.Analisado.Pavimento;
            int Contatos(OpcaoDeTransicao o) => PosicoesNaLaje.Interferencias(
                TubosDaTransicao.NoAndar(o.Origens[0].Descida, o.Indice).ToArray(), piso, true);
            return Contatos(b) < Contatos(a) ? "aproveitar um vazio da laje" : "reduzir interferências de montagem";
        }

        internal static string Nomes(OpcaoDeTransicao o) => TextoDaDescida.Lista(o.Origens.Select(l => l.Lugar.Nome));

        private static string Descrever(OpcaoDeTransicao o)
        {
            var local = o.Origens[0].Local;
            var tamanho = local.Dimensoes;
            var eixos = o.Simulacao.Eixos;
            var lajes = PosicoesNaLaje.Passagens(o).Distinct().ToList();
            string passagem = lajes.Count == 0 ? "Sem contato nas lajes lidas." : "Conferir " + TextoDaDescida.Lista(lajes) + ".";
            double complemento = eixos.Sum(e => e.ComplementoMm);
            string ligacao = complemento > Medida.Epsilon ? $"Complemento até os tubos de {Numero(complemento, "0.#")} mm." : "Chegada direta aos tubos.";
            string forro = o.RebaixoMm > 0 ? $"Rebaixo de {Numero(o.RebaixoMm)} mm." : "Forro atual.";
            var contatos = TravessiasDoDesvio.Conferir(o);
            string paredes = contatos.Travessias == 0 ? "Sem contato com paredes leves." :
                $"Travessias em paredes leves · {contatos.Travessias} no total, {contatos.CurvasEmParede} com curva ou bolsa.";
            return $"{TextoDeShafts.DoLocal(local)} · {Numero(tamanho.LarguraMm)} × {Numero(tamanho.ProfundidadeMm)} mm. " +
                $"{Numero(o.PercursoMm / 1000, "0.00")} m em planta · {eixos.Sum(e => e.Curvas)} curvas. " +
                $"{ligacao} {forro} {paredes} {passagem}";
        }
    }

    /// <summary>Compara uma montagem com o plano que lhe deu origem, sem recalcular a planta ao mudar a seleção.</summary>
    public sealed class RefinamentoDeShafts
    {
        private readonly IReadOnlyList<OpcaoDeTransicao> _novas;
        private readonly IReadOnlyList<string> _avisos;
        private readonly int _diretas;
        private readonly Dictionary<OpcaoDeTransicao, string> _conferencia = new();
        private readonly string[] _retas;
        private readonly Dictionary<(LugarNoTipo, OpcaoDeTransicao), ClassificacaoDeShaft> _classes = new();

        internal RefinamentoDeShafts(ResultadoDaAnalise original, IReadOnlyList<string> avisos, int diretas,
            double? peDireito, double curva, RodadaDeTransicoes rodada, ReservaNaLaje revisao,
            IProgress<double> progresso, CancellationToken cancelar)
        {
            Original = original;
            _avisos = avisos;
            _diretas = diretas;
            var antes = original.Plano.Escolhidas;
            var grupo = Enumerable.Range(0, antes.Count).ToArray();
            void Vincular(int i, int j)
            {
                int unir = grupo[j];
                for (int n = 0; n < grupo.Length; n++)
                    if (grupo[n] == unir) grupo[n] = grupo[i];
            }

            _novas = MontagemDasTransicoes.Refinar(antes, original.Locais.ToList(), peDireito, curva,
                rodada, new List<string>(), cancelar, revisao: revisao, vincular: Vincular, progresso: progresso);
            var mudancas = Enumerable.Range(0, antes.Count).Where(i => Mudou(antes[i], _novas[i])).ToList();
            // Confira os dois planos mistos. Dois desvios livres no plano completo podem disputar a mesma passagem
            // quando o projetista mantém somente um dos traçados antigos.
            foreach (int i in mudancas)
            {
                cancelar.ThrowIfCancellationRequested();
                foreach (int j in mudancas)
                    if (i != j && grupo[i] != grupo[j] && Depende(_novas[i], antes[j])) Vincular(i, j);
            }
            Alteracoes = mudancas.GroupBy(i => grupo[i])
                .Select(g => new AlteracaoDeShafts(g.ToArray(), antes, _novas)).ToList().AsReadOnly();
            // Uma leitura por traçado. A seleção só consulta os resultados da origem e da opção escolhida.
            for (int i = 0; i < antes.Count; i++)
            {
                cancelar.ThrowIfCancellationRequested();
                var proposta = Alteracoes.FirstOrDefault(a => a.Indices.Contains(i));
                var atual = Avaliar(antes[i], proposta != null || antes[i] == _novas[i]);
                if (proposta == null) continue;
                var ajuste = Avaliar(_novas[i], false);
                string diferenca = ajuste.CompararCom(atual);
                for (int j = 0; j < antes[i].Origens.Count; j++)
                {
                    var chave = (antes[i].Origens[j].Lugar, antes[i]);
                    var inicial = _classes[chave];
                    var nova = _classes[(_novas[i].Origens[j].Lugar, _novas[i])];
                    if (nova.Classe > inicial.Classe || nova.Classe == ClasseDeShaft.Inviavel) continue;
                    string conjunto = proposta.Indices.Length > 1 ? " em conjunto" : "";
                    _classes[chave] = inicial.ComAlternativa($"Compare{conjunto} a proposta “{proposta.Nome}” · {nova.Rotulo}. " +
                        (diferenca ?? proposta.Motivo));
                }
            }
            var retas = new List<string>();
            foreach (var linha in original.Locais.Where(ClassificacaoDeShaft.Principal))
            {
                cancelar.ThrowIfCancellationRequested();
                if (original.Plano.Para(linha) != null) continue;
                string[] contatos = linha.Descida?.ChegaAoFim == true
                    ? ContatosDaArquitetura.Descrever(linha).ToArray() : Array.Empty<string>();
                retas.AddRange(contatos.Select(a => linha.Lugar.Nome + " · " + a));
                _classes[(linha.Lugar, null)] = ClassificacaoDeShaft.SemTransicao(linha, original.Conferido, contatos);
            }
            _retas = retas.ToArray();
            progresso?.Report(1);
            cancelar.ThrowIfCancellationRequested();
        }

        private CompatibilidadeDaTransicao Avaliar(OpcaoDeTransicao opcao, bool montagemPendente)
        {
            var compatibilidade = new CompatibilidadeDaTransicao(opcao);
            string nota = compatibilidade.Descrever();
            _conferencia[opcao] = nota.Length == 0 ? "" : AlteracaoDeShafts.Nomes(opcao) + " · " + nota;
            foreach (var origem in opcao.Origens)
                _classes[(origem.Lugar, opcao)] = compatibilidade.Classificar(origem, nota, Original.Conferido, montagemPendente);
            return compatibilidade;
        }

        internal ClassificacaoDeShaft Classificacao(LocalAnalisado linha, PlanoDeTransicoes plano) =>
            linha?.Lugar != null && _classes.TryGetValue((linha.Lugar, plano.Para(linha)), out var classe) ? classe : null;

        /// <summary>Uma classificação por posição principal, na ordem da seleção, sem contar alternativas duas vezes.</summary>
        public IReadOnlyList<ClassificacaoDeShaft> Classificacoes(ResultadoDaAnalise previa)
        {
            ConferirSelecao(previa);
            return previa.Locais.Where(ClassificacaoDeShaft.Principal)
                .Select(l => Classificacao(l, previa.Plano)).ToList().AsReadOnly();
        }

        private void ConferirSelecao(ResultadoDaAnalise previa)
        {
            if (previa != Original && previa?.Estudo != this)
                throw new ArgumentException("Confira somente uma seleção deste refinamento.", nameof(previa));
        }

        public ResultadoDaAnalise Original { get; }
        public IReadOnlyList<AlteracaoDeShafts> Alteracoes { get; }

        /// <summary>Conferência da seleção na janela, incluindo desvios sem alternativa melhor.</summary>
        public IReadOnlyList<string> Conferencia(ResultadoDaAnalise previa)
        {
            ConferirSelecao(previa);
            return previa.Plano.Escolhidas.Select(o => _conferencia[o]).Where(n => n.Length > 0)
                .Concat(_retas).ToList().AsReadOnly();
        }

        private static bool Mudou(OpcaoDeTransicao a, OpcaoDeTransicao b) => a != b &&
            (a.Origens[0].Local != b.Origens[0].Local ||
             !a.Prumadas.Select(p => p.Ponto).SequenceEqual(b.Prumadas.Select(p => p.Ponto)) ||
             !MontagemDasTransicoes.MesmoTracado(a.Local, b.Local) || a.RebaixoMm != b.RebaixoMm ||
             !a.Simulacao.Avisos.SequenceEqual(b.Simulacao.Avisos));

        private static bool Depende(OpcaoDeTransicao nova, OpcaoDeTransicao antiga) =>
            nova.Origens.Any(a => antiga.Origens.Any(b => a.Local.Sobrepoe(b.Local.Retangulo))) ||
            ReservaNaLaje.Conflito(nova, antiga);

        public ResultadoDaAnalise Aplicar(IEnumerable<AlteracaoDeShafts> aceitas)
        {
            if (aceitas == null) throw new ArgumentNullException(nameof(aceitas));
            var selecao = new HashSet<AlteracaoDeShafts>(aceitas);
            if (!selecao.IsSubsetOf(Alteracoes))
                throw new ArgumentException("Escolha somente propostas desta comparação.", nameof(aceitas));
            if (selecao.Count == 0) return Original;

            var plano = Original.Plano.Escolhidas.ToArray();
            var linhas = Original.Locais.ToList();
            var avisos = _avisos.ToList();
            var indices = new HashSet<int>(selecao.SelectMany(a => a.Indices));
            for (int i = 0; i < plano.Length; i++)
            {
                if (!indices.Contains(i))
                {
                    if (plano[i] == _novas[i] || Mudou(plano[i], _novas[i]))
                        avisos.Add("Conferir bolsas e ângulos no traçado inicial de " + AlteracaoDeShafts.Nomes(plano[i]) + ".");
                    continue;
                }
                var antiga = plano[i].Origens[0];
                var nova = _novas[i].Origens[0];
                if (antiga.Local != nova.Local)
                {
                    RevisaoDoTipo.Trocar(linhas, antiga, nova);
                    avisos.Add(RevisaoDoTipo.Descrever(antiga, nova, AlteracaoDeShafts.Objetivo(plano[i], _novas[i])));
                }
                else if (antiga != nova) linhas[linhas.IndexOf(antiga)] = nova;
                plano[i] = _novas[i];
                if (plano[i].Local.RecuoExtraEmDn > 0)
                    avisos.Add("Curvas ajustadas dentro das reservas de " + AlteracaoDeShafts.Nomes(plano[i]) + ".");
            }
            MontagemDasTransicoes.AvisarPassagens(plano, avisos);
            if (plano.Any(o => _conferencia[o].Length > 0) || _retas.Length > 0)
                avisos.Add("Há pontos a conferir. Abra Refinar soluções e consulte a compatibilização da seleção antes de inserir.");
            return new ResultadoDaAnalise(linhas, Original.Descartados, Original.Pendencias, Original.Avisos,
                Original.AlturasDoAnalisado, Original.AlturasDoAbaixo, Original.Resumo)
            {
                Plano = new PlanoDeTransicoes(linhas.Where(TubosDaTransicao.DoTipo).ToList(), plano, avisos, _diretas),
                AlteracoesAceitas = Alteracoes.Where(selecao.Contains).ToList().AsReadOnly(),
                Estudo = this,
                Comparar = (_, __) => this
            };
        }
    }
}
