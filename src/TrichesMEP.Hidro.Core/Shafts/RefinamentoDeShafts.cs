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
            var mudancas = indices.Select(i => Comparar(antes[i], depois[i])).ToList();
            string Coluna(Func<(List<string> Antes, List<string> Depois), List<string>> lado) => string.Join(Environment.NewLine,
                indices.SelectMany((i, n) => (indices.Length > 1 ? new[] { Nomes(antes[i]) + ":" } : new string[0]).Concat(lado(mudancas[n]))));
            Antes = Coluna(m => m.Antes);
            Depois = Coluna(m => m.Depois);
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
                if (antes[i].Local.Local != depois[i].Local.Local)
                    motivos.AddRange(TrocaDeLugar(antes[i], depois[i]));
                if (depois[i].Local.RecuoExtraEmDn > 0)
                    motivos.Add("Recuar as curvas de " + Nomes(depois[i]) + " com a queda prevista.");
            }
            if (motivos.Count == 0)
            {
                var a = antes[indices[0]];
                var b = depois[indices[0]];
                double maior = a.Prumadas.Zip(b.Prumadas, (x, y) => Medida.Horizontal(x.Ponto, y.Ponto))
                    .Concat(a.Local.Descida.Tubos.Zip(b.Local.Descida.Tubos, (x, y) => Medida.Horizontal(x.Centro, y.Centro))).Max();
                if (a.NoModelo) motivos.Add($"A reserva {TextoDosInseridos.Codigo(a)} fica no lugar em que está no modelo.");
                if (maior > Medida.Epsilon)
                    motivos.Add($"Reposicionar os tubos em até {Numero(maior, "0.#")} mm dentro das reservas para acomodar as bolsas.");
                motivos.Add("Ajustar o traçado aos ângulos comerciais e conferir a queda.");
            }
            Motivo = string.Join(" ", motivos.Distinct());
        }

        internal AlteracaoDeShafts(LocalAnalisado anterior, IReadOnlyList<LocalAnalisado> novas, OpcaoDeTransicao desvio,
            IReadOnlyList<string> ressalvas = null)
        {
            Indices = Array.Empty<int>();
            SemSaida = anterior;
            Substitutas = novas;
            Desvio = desvio;
            Ressalvas = ressalvas ?? Array.Empty<string>();
            Nome = anterior.Lugar.Nome;
            Antes = TextoDeShafts.DoLocal(anterior.Local) + " · " + TextoDaDescida.Observacao(anterior.Descida);
            string Descida(LocalAnalisado linha)
            {
                var d = linha.Local.Dimensoes;
                return $"{linha.Lugar.Nome} · {TextoDeShafts.DoLocal(linha.Local)} · {Numero(d.LarguraMm)} × " +
                    $"{Numero(d.ProfundidadeMm)} mm. Descida reta até a saída.";
            }
            Depois = desvio == null ? string.Join(Environment.NewLine, novas.Select(Descida)) : Descrever(desvio);
            var motivos = new List<string>();
            if (novas.Count > 1) motivos.Add($"Separar o grupo em {novas.Count} reservas, uma para cada aparelho. Confira as prumadas adicionais.");
            foreach (var linha in novas)
            {
                var area = new RegiaoEmPlanta(linha.Local.Retangulo);
                var antes = new RegiaoEmPlanta(anterior.Local.Retangulo);
                double deslocamento = Medida.Horizontal(anterior.Local.Centro, linha.Local.Centro);
                motivos.Add($"Deslocamento de {Numero(deslocamento / 1000, "0.00")} m.");
                foreach (var a in linha.Lugar.Aparelhos)
                {
                    string Metros(RegiaoEmPlanta r) => Numero(a.Pontos.Min(p => r.DistanciaMm(p)) / 1000, "0.00");
                    motivos.Add($"{a.Nome} · distância em planta de {Metros(antes)} para {Metros(area)} m.");
                }
                if (CantosDoTipo.ForaDoCanto(linha)) motivos.Add($"A reserva de {linha.Lugar.Nome} encosta em uma parede só, fora do canto.");
                motivos.AddRange(linha.Avisos.Intersect(anterior.Avisos));
                motivos.AddRange(AvisosNovos(anterior.Descida.Avisos, desvio?.AvisosDaPrumada(linha) ?? linha.Descida.Avisos,
                    linha.Avisos.Concat(desvio?.Local.Avisos ?? Array.Empty<string>()).Except(anterior.Avisos)));
            }
            motivos.Add("Confira ramais, queda, acesso e passagens nas lajes antes de inserir.");
            Motivo = string.Join(" ", motivos.Distinct());
        }

        /// <summary>O que falta em cada lugar da proposta, sem ela e com ela sozinha.</summary>
        public IReadOnlyList<ClassificacaoDeShaft> ClassesAntes { get; private set; }
        public IReadOnlyList<ClassificacaoDeShaft> ClassesDepois { get; private set; }
        /// <summary>Os lugares que ficam numa classe pior, também os dos outros desvios. Vazio quando nenhum fica: só essa proposta pode
        /// ser recomendada.</summary>
        public string Piora { get; private set; }

        internal void Classificar(QuadroDeShafts sem, QuadroDeShafts com, IReadOnlyList<OpcaoDeTransicao> antes, IReadOnlyList<OpcaoDeTransicao> depois)
        {
            ClassesAntes = (RecuperaDescida ? new[] { SemSaida } : Indices.SelectMany(i => antes[i].Origens)).Select(sem.De).ToList().AsReadOnly();
            ClassesDepois = (RecuperaDescida ? Substitutas : Indices.SelectMany(i => depois[i].Origens)).Select(com.De).ToList().AsReadOnly();
            // O grupo que se separa em vários compara cada reserva nova com a única anterior.
            var piores = ClassesDepois.Select((c, i) => (Antes: ClassesAntes[RecuperaDescida ? 0 : i], Depois: c))
                .Where(p => p.Depois.Classe > p.Antes.Classe)
                // O desvio novo também pode pôr um tubo no caminho de um lugar que não é desta proposta.
                .Concat(sem.Piores(com).Where(p => ClassesDepois.All(c => c.Nome != p.Depois.Nome)))
                .Select(p => $"{p.Depois.Nome} passa de {p.Antes.Rotulo} para {p.Depois.Rotulo}").ToList();
            Piora = piores.Count == 0 ? "" : "Não recomendada: " + TextoDaDescida.Lista(piores) + ".";
        }

        /// <summary>A posição que ficou sem saída. Nula na proposta do refinamento.</summary>
        internal LocalAnalisado SemSaida { get; }
        internal IReadOnlyList<LocalAnalisado> Substitutas { get; }
        internal OpcaoDeTransicao Desvio { get; }
        internal IReadOnlyList<string> Ressalvas { get; }
        public bool RecuperaDescida => SemSaida != null;
        internal int[] Indices { get; }
        public string Nome { get; }
        public string Antes { get; }
        public string Depois { get; }
        public string Motivo { get; }

        // As colunas de antes e depois mostram a reserva da origem. O andar do desvio e o que a troca piora são ditos aqui.
        private static IEnumerable<string> TrocaDeLugar(OpcaoDeTransicao a, OpcaoDeTransicao b)
        {
            string andar = b.Local.Descida.Caminho.Analisado.Nome;
            yield return $"Levar o desvio de {Nomes(b)} para {TextoDeShafts.DoLocal(b.Local)} em {andar}, onde cabem as curvas de 45° e 90°.";
            if (a.Indice != b.Indice)
                yield return $"O desvio sai de {a.Local.Descida.Caminho.Analisado.Nome} e vai para {andar}" +
                    (b.Antecipada ? $", antes da parada em {b.Origens[0].Descida.Pavimento}." : ".");
            // O aviso de pouca queda traz a medida no texto. Só é novo quando antes a queda sobrava.
            bool sobrava = a.Local.SobraMm >= LocalEmAnalise.SobraQueAvisaMm - Medida.Epsilon;
            foreach (string aviso in AvisosNovos(a.Origens.SelectMany(a.AvisosDaPrumada), b.Origens.SelectMany(b.AvisosDaPrumada),
                (sobrava ? b.Local.Avisos : b.Local.Verificacao.Avisos).Except(a.Local.Avisos))) yield return aviso;
        }

        /// <param name="notas">Os avisos da reserva que ainda não existiam.</param>
        private static IEnumerable<string> AvisosNovos(IEnumerable<ObstaculoDaDescida> antes, IEnumerable<ObstaculoDaDescida> depois,
            IEnumerable<string> notas)
        {
            var antigos = antes.Select(Chave).ToList();
            var novos = TextoDaDescida.Avisos(depois.Where(o => !antigos.Contains(Chave(o))), true).Concat(notas.Select(t => t.TrimEnd('.')))
                .ToList();
            if (novos.Count > 0)
                yield return (novos.Count == 1 ? "Aviso novo · " : "Avisos novos · ") + string.Join("; ", novos) + ".";

            (MotivoDaDescida, string, string) Chave(ObstaculoDaDescida o) => (o.Motivo, o.Pavimento, o.Peca);
        }

        internal static string Objetivo(OpcaoDeTransicao a, OpcaoDeTransicao b)
        {
            var piso = a.Local.Descida.Caminho.Analisado.Pavimento;
            int Contatos(OpcaoDeTransicao o) => PosicoesNaLaje.Interferencias(
                TubosDaTransicao.NoAndar(o.Origens[0].Descida, o.Indice).ToArray(), piso, true);
            return Contatos(b) < Contatos(a) ? "aproveitar um vazio da laje" : "reduzir interferências de montagem";
        }

        internal static string Nomes(OpcaoDeTransicao o) => TextoDaDescida.Lista(o.Origens.Select(l => l.Lugar.Nome));

        // Cada posição é um assunto. O lugar vem primeiro, e o que se diz da reserva não se mistura com o traçado.
        private static string[] Assuntos(OpcaoDeTransicao o)
        {
            var local = o.Origens[0].Local;
            var tamanho = local.Dimensoes;
            var eixos = o.Simulacao.Eixos;
            double complemento = eixos.Sum(e => e.ComplementoMm);
            var contatos = TravessiasDoDesvio.Conferir(o);
            return new[]
            {
                TextoDeShafts.DoLocal(local),
                $"{Numero(tamanho.LarguraMm)} × {Numero(tamanho.ProfundidadeMm)} mm",
                Numero(o.PercursoMm / 1000, "0.00") + " m em planta",
                eixos.Sum(e => e.Curvas) + " curvas",
                complemento > Medida.Epsilon ? $"Complemento até os tubos de {Numero(complemento, "0.#")} mm" : "Chegada direta aos tubos",
                contatos.Rebaixo?.TrimEnd('.') ?? "Forro atual",
                contatos.Travessias == 0 ? "Sem contato com paredes leves" :
                    $"Travessias em paredes leves · {contatos.Travessias} no total, {contatos.CurvasEmParede} com curva ou bolsa",
            };
        }

        private static List<string> Lajes(OpcaoDeTransicao o) => PosicoesNaLaje.Passagens(o).Distinct().ToList();

        private static string Descrever(OpcaoDeTransicao o)
        {
            var a = Assuntos(o);
            var lajes = Lajes(o);
            string passagem = lajes.Count == 0 ? "Sem contato nas lajes lidas." : "Conferir " + TextoDaDescida.Lista(lajes) + ".";
            return $"{a[0]} · {a[1]}. {a[2]} · {a[3]}. {string.Join(". ", a.Skip(4))}. {passagem}";
        }

        // Uma linha por assunto que mudou, com o mesmo assunto na mesma linha dos dois lados.
        private static (List<string> Antes, List<string> Depois) Comparar(OpcaoDeTransicao a, OpcaoDeTransicao b)
        {
            string[] antes = Assuntos(a), depois = Assuntos(b);
            double andou = Medida.Horizontal(a.Origens[0].Local.Centro, b.Origens[0].Local.Centro);
            if (andou >= 5) depois[0] += $", a {Numero(andou / 1000, "0.00")} m da reserva anterior"; // menos que isso lê 0,00
            var mudaram = antes.Zip(depois, (x, y) => (Antes: x, Depois: y)).Where(m => m.Antes != m.Depois).ToList();
            List<string> de = Lajes(a), para = Lajes(b);
            void Contato(List<string> so, bool livrou)
            {
                if (so.Count == 0) return;
                string lajes = TextoDaDescida.Lista(so);
                string com = "Em contato com " + lajes, sem = "Sem contato com " + lajes;
                mudaram.Add(livrou ? (com, sem) : (sem, com));
            }
            Contato(de.Except(para).ToList(), true);
            Contato(para.Except(de).ToList(), false);
            if (mudaram.Count == 0) mudaram.Add(("Traçado inicial", "Traçado ajustado, com os mesmos números"));
            return (mudaram.Select(m => m.Antes + ".").ToList(), mudaram.Select(m => m.Depois + ".").ToList());
        }
    }

    /// <summary>Compara uma montagem com o plano que lhe deu origem, sem recalcular a planta ao mudar a seleção.</summary>
    public sealed class RefinamentoDeShafts
    {
        internal const string PontosAConferir =
            "Há pontos a conferir. Abra Refinar soluções e consulte a compatibilização da seleção antes de inserir.";
        private readonly IReadOnlyList<OpcaoDeTransicao> _novas;
        private readonly IReadOnlyList<string> _avisos;
        private readonly int _diretas;
        private readonly ReservaNaLaje _revisao;
        private readonly RodadaDeTransicoes _rodada;
        private readonly RefinamentoDeShafts _anterior;
        public IReadOnlyList<string> AvisosDaBusca { get; } = Array.Empty<string>();
        /// <summary>Quantos desvios o refinamento não conseguiu montar, com os nomes. Vazio quando todos montam.</summary>
        public string SemMontagem { get; }
        private readonly string[] _retas;
        private readonly ClassesConferidas _classes;
        private readonly QuadroDeShafts _doOriginal;

        internal RefinamentoDeShafts(ResultadoDaAnalise original, IReadOnlyList<string> avisos, int diretas,
            double? peDireito, double curva, RodadaDeTransicoes rodada,
            IReadOnlyList<OpcaoDeTransicao> opcoes, ReservaNaLaje revisao,
            IProgress<double> progresso, CancellationToken cancelar)
        {
            _revisao = revisao;
            _rodada = rodada;
            _classes = new ClassesConferidas(original.Conferido, rodada, peDireito);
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
                rodada, new List<string>(), cancelar, revisao: revisao, vincular: Vincular, progresso: progresso, opcoes: opcoes);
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
            var falhas = antes.Where((o, i) => o == _novas[i] && !o.SemRota).Select(AlteracaoDeShafts.Nomes).ToList();
            SemMontagem = falhas.Count == 0 ? "" : (falhas.Count == 1 ? "1 desvio" : $"{falhas.Count} desvios") +
                " sem montagem com curvas de 45° e 90° · " + string.Join("; ", falhas) + ". " +
                (falhas.Count == 1 ? "Refaça o traçado deste desvio." : "Refaça o traçado destes desvios.");
            // Uma leitura por traçado. A seleção só consulta os resultados da origem e da opção escolhida.
            var diferencas = new string[antes.Count];
            var verticais = PlanejamentoDeShafts.DescidasRetas(original.Locais);
            MontagemDoDesvio SemEncaixe(OpcaoDeTransicao o) =>
                MontagemDasTransicoes.SoOShaftImpede(o, _novas, verticais, _classes.Alturas(o), curva, cancelar)
                    ? MontagemDoDesvio.SemEncaixeNoShaft : MontagemDoDesvio.SemEncaixe;
            for (int i = 0; i < antes.Count; i++)
            {
                cancelar.ThrowIfCancellationRequested();
                bool mudou = mudancas.Contains(i);
                var atual = _classes.Conferir(antes[i], antes[i] == _novas[i] ? SemEncaixe(antes[i]) :
                    mudou ? MontagemDoDesvio.Pendente : MontagemDoDesvio.Conferida);
                if (mudou) diferencas[i] = _classes.Conferir(_novas[i], MontagemDoDesvio.Conferida).CompararCom(atual);
            }
            var retas = new List<string>();
            foreach (var linha in original.Locais.Where(ClassificacaoDeShaft.Principal))
            {
                cancelar.ThrowIfCancellationRequested();
                if (original.Plano.Para(linha) != null) continue;
                string[] contatos = linha.Descida?.ChegaAoFim == true
                    ? ContatosDaArquitetura.Descrever(linha).ToArray() : Array.Empty<string>();
                retas.AddRange(contatos.Select(a => linha.Lugar.Nome + " · " + a));
                _classes.Conferir(linha, original.Plano.CausaDe(linha));
            }
            _retas = retas.ToArray();
            Classificar(Alteracoes, cancelar);
            foreach (var proposta in Alteracoes.Where(a => a.Piora.Length == 0))
            {
                string conjunto = proposta.Indices.Length > 1 ? " em conjunto" : "";
                var lugares = proposta.Indices.SelectMany(i => antes[i].Origens.Select(origem => (Desvio: i, Origem: origem))).ToList();
                foreach (var (lugar, nova) in lugares.Zip(proposta.ClassesDepois, (l, c) => (l, c)).Where(l => l.c.Classe != ClasseDeShaft.SemSaida))
                    _classes.Comparar(lugar.Origem, antes[lugar.Desvio], $"Compare{conjunto} a proposta “{proposta.Nome}” · {nova.Titulo}. " +
                        (diferencas[lugar.Desvio] ?? proposta.Motivo));
            }
            _doOriginal = _classes.Quadro(original.Locais, original.Plano);
            progresso?.Report(1);
            cancelar.ThrowIfCancellationRequested();
        }

        internal RefinamentoDeShafts BuscarAlternativas(IProgress<double> progresso, CancellationToken cancelar)
        {
            if (_anterior != null) return this;
            var notas = new List<string>();
            var opcoes = Original.Plano.Escolhidas.Concat(_novas).Distinct().ToList();
            var novas = _revisao.Buscar(Original, opcoes, _rodada, notas, progresso, cancelar);
            cancelar.ThrowIfCancellationRequested();
            return new RefinamentoDeShafts(this, novas, notas);
        }

        private RefinamentoDeShafts(RefinamentoDeShafts anterior, List<AlteracaoDeShafts> novas, List<string> notas)
        {
            _anterior = anterior;
            _revisao = anterior._revisao;
            _rodada = anterior._rodada;
            Original = anterior.Original;
            _avisos = anterior._avisos;
            _diretas = anterior._diretas;
            _novas = anterior._novas;
            _retas = anterior._retas;
            SemMontagem = anterior.SemMontagem;
            _classes = new ClassesConferidas(anterior._classes);
            Alteracoes = novas.Concat(anterior.Alteracoes).ToList().AsReadOnly();
            AvisosDaBusca = notas.AsReadOnly();
            foreach (var proposta in novas)
                if (proposta.Desvio != null) _classes.Conferir(proposta.Desvio, MontagemDoDesvio.Conferida);
                else foreach (var linha in proposta.Substitutas) _classes.Conferir(linha);
            Classificar(novas, default);
            foreach (var proposta in novas.Where(a => a.Piora.Length == 0))
                _classes.Comparar(proposta.SemSaida, null, proposta.Depois);
            _doOriginal = _classes.Quadro(Original.Locais, Original.Plano);
        }

        // Cada proposta sozinha: o conjunto marcado tem a conta dele.
        private void Classificar(IEnumerable<AlteracaoDeShafts> propostas, CancellationToken cancelar)
        {
            var sem = _classes.Quadro(Original.Locais, Original.Plano);
            foreach (var proposta in propostas)
            {
                cancelar.ThrowIfCancellationRequested();
                proposta.Classificar(sem, Aplicar(new[] { proposta }).Quadro, Original.Plano.Escolhidas, _novas);
            }
        }

        /// <summary>O que falta em cada lugar de uma seleção deste refinamento.</summary>
        public QuadroDeShafts Quadro(ResultadoDaAnalise previa)
        {
            if (previa == Original) return _doOriginal;
            if (previa?.Estudo == this) return previa.Quadro;
            if (_anterior == null || previa?.Estudo != _anterior)
                throw new ArgumentException("Confira somente uma seleção deste refinamento.", nameof(previa));
            return _classes.Quadro(previa.Locais, previa.Plano);
        }

        /// <summary>Uma classificação por posição principal, na ordem da seleção, sem contar alternativas duas vezes.</summary>
        public IReadOnlyList<ClassificacaoDeShaft> Classificacoes(ResultadoDaAnalise previa) => Quadro(previa).Classificacoes;

        public ResultadoDaAnalise Original { get; }
        public IReadOnlyList<AlteracaoDeShafts> Alteracoes { get; }

        /// <summary>Conferência da seleção na janela, incluindo desvios sem alternativa melhor.</summary>
        public IReadOnlyList<string> Conferencia(ResultadoDaAnalise previa)
        {
            var quadro = Quadro(previa);
            return previa.Plano.Escolhidas.Select(o => _classes.Nota(o)).Where(n => n.Length > 0)
                .Concat(_retas).Concat(previa.AlteracoesAceitas.Where(a => a.RecuperaDescida && a.Desvio == null)
                    .SelectMany(a => a.Substitutas).Select(quadro.De)
                    .Where(c => c.Classe != ClasseDeShaft.Pronto).Select(c => c.Nome + " · " + c.Motivo))
                .ToList().AsReadOnly();
        }

        private static bool Mudou(OpcaoDeTransicao a, OpcaoDeTransicao b) => a != b &&
            (a.Origens[0].Local != b.Origens[0].Local ||
             !MontagemDasTransicoes.MesmosPontos(a.Prumadas.Select(p => p.Ponto), b.Prumadas.Select(p => p.Ponto)) ||
             !MontagemDasTransicoes.MesmoTracado(a.Local, b.Local) || a.RebaixoMm != b.RebaixoMm ||
             !a.Simulacao.Avisos.SequenceEqual(b.Simulacao.Avisos));

        private static bool Depende(OpcaoDeTransicao nova, OpcaoDeTransicao antiga) =>
            nova.Origens.Any(a => antiga.Origens.Any(b => a.Local.Sobrepoe(b.Local.Retangulo))) ||
            nova.EncostaEmOuPassaPeloPluvial(antiga);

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
            var iniciais = new List<OpcaoDeTransicao>();
            var indices = new HashSet<int>(selecao.SelectMany(a => a.Indices));
            for (int i = 0; i < plano.Length; i++)
            {
                if (!indices.Contains(i))
                {
                    if (Mudou(plano[i], _novas[i])) iniciais.Add(plano[i]);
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
            if (SemMontagem.Length > 0) avisos.Add(SemMontagem);
            MontagemDasTransicoes.AvisarIniciais(iniciais, avisos);
            var aceitos = Alteracoes.Where(selecao.Contains).ToList();
            var recuperadas = aceitos.Where(a => a.RecuperaDescida).ToList();
            var completo = plano.ToList();
            int diretas = _diretas;
            foreach (var a in recuperadas)
            {
                RevisaoDoTipo.Trocar(linhas, a.SemSaida, a.Substitutas[0]);
                linhas.InsertRange(linhas.IndexOf(a.Substitutas[0]) + 1, a.Substitutas.Skip(1));
                if (a.Desvio == null) diretas += a.Substitutas.Count;
                else completo.Add(a.Desvio);
                avisos.AddRange(a.Ressalvas);
                avisos.Add(a.Nome + " · " + a.Motivo);
            }
            avisos.AddRange(_rodada.AvisosDosAndares(completo));
            MontagemDasTransicoes.AvisarPassagens(completo, avisos);
            if (completo.Any(o => _classes.Nota(o).Length > 0) || _retas.Length > 0 || recuperadas.Count > 0)
                avisos.Add(PontosAConferir);
            var (notas, resumo) = _revisao.Atualizar(Original, recuperadas);
            var final = new PlanoDeTransicoes(linhas, completo, avisos, diretas, Original.Plano.Causas);
            return new ResultadoDaAnalise(linhas, Original.Descartados, Original.Pendencias, notas,
                Original.AlturasDoAnalisado, Original.AlturasDoAbaixo, resumo)
            {
                Plano = final,
                Quadro = _classes.Quadro(linhas, final),
                Classes = _classes,
                SemDono = Original.SemDono,
                AlteracoesAceitas = aceitos.AsReadOnly(),
                Estudo = this,
                Comparar = (_, __) => this
            };
        }
    }
}
