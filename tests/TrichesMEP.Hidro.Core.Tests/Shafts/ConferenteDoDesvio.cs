using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ConferenteDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.MedidasPorAmostra;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Confere os desvios do plano ponto a ponto, com a geometria própria: queda, chegada, forro, estrutura e tubos.</summary>
    internal sealed class ConferenteDoDesvio
    {
        // O guia promete 30 mm entre o tubo e a viga ou o forro.
        private const double FolgaMm = 30, QuedaMinima = 0.01, QuedaMaxima = 0.01746;
        // Joelhos de esgoto DN 100 do catálogo: do vértice à boca da bolsa, e a meia largura dela.
        internal const double Joelho45Mm = 78.5, Joelho90Mm = 108.5, RaioDaBolsaMm = 55.65;

        private readonly PredioSorteado _predio;
        private readonly PlanoDeTransicoes _plano;
        private readonly IReadOnlyList<LocalAnalisado> _linhas;
        private readonly string _semMontagem;

        private ConferenteDoDesvio(PredioSorteado predio, ResultadoDaAnalise r, string semMontagem)
        {
            _predio = predio; _plano = r.Plano; _semMontagem = semMontagem;
            _linhas = Principais(r).ToList();
        }

        /// <param name="semMontagem">A frase do estudo com os desvios que ficaram sem montagem. Nos outros, com as curvas já montadas,
        /// valem também os giros de 45° e 90° e o tamanho das peças. Nula no plano inicial, em que nada foi montado.</param>
        internal static List<string> Conferir(PredioSorteado predio, ResultadoDaAnalise r, string semMontagem)
        {
            var c = new ConferenteDoDesvio(predio, r, semMontagem);
            var achados = new List<string>();
            foreach (var o in r.Plano.Escolhidas)
            {
                string nome = Nome(o);
                achados.AddRange(c.Reserva(o).Concat(Descida(o.Local.Local, o.Local.Descida, Chegada(o))).Concat(Pontas(o))
                    .Concat(o.Simulacao.Eixos.SelectMany(e => c.Eixo(o, e))).Concat(c.OutrosTubos(o))
                    .Select(a => $"desvio de {nome}: {a}"));
            }
            return achados;
        }

        private static string Nome(OpcaoDeTransicao o) => string.Join(" e ", o.Origens.Select(l => l.Lugar.Nome));
        // O cruzamento que ficou só passa quando o plano o diz com o nome dos dois, e só para o que já está no modelo.
        private bool Diz(string frase) => _plano.Impedimentos.Any(p => p.StartsWith(frase + " em ") && p.Contains(". Mova "));
        private bool DizQueCruza(OpcaoDeTransicao a, OpcaoDeTransicao b) =>
            Diz($"O desvio de {Nome(a)} cruza o de {Nome(b)}") || Diz($"O desvio de {Nome(b)} cruza o de {Nome(a)}");
        private bool DizQuePassaPor(OpcaoDeTransicao o, string dona) => Diz($"O desvio de {Nome(o)} passa pela prumada de {dona}") ||
            Diz($"A reserva de {Nome(o)} ocupa o lugar da prumada de {dona}");
        private bool Montado(OpcaoDeTransicao o) => _semMontagem != null && !_semMontagem.Contains(Nome(o));

        private static double Chegada(OpcaoDeTransicao o) => o.Simulacao.Eixos.Max(e =>
            e.Pontos[e.Pontos.Count - 1].Z + e.Prumada.DiametroExternoDoDesvioMm / 2);

        private static PavimentoDaDescida Andar(OpcaoDeTransicao o) => o.Origens[0].Descida.Caminho.Pavimentos[o.Indice];

        private IEnumerable<string> Reserva(OpcaoDeTransicao o)
        {
            if (o.Local.Verificacao.JaInserido != null) yield break;
            var malha = Malha(o.Local.Local.Retangulo, ContatoMm).ToList();
            var caminho = o.Origens[0].Descida.Caminho;
            foreach (var e in NoAndar(caminho, o.Indice + 1))
                if (e.Categoria == CategoriaDoPrisma.PortaOuJanela && malha.Any(p => NaFrente(p, e.Regiao, 0, -RuidoMm)) ||
                    Apoia(e) && malha.Any(p => AteMm(p, e.Regiao) == 0))
                    yield return $"a reserva cai em {e.Referencia}";
            var andar = Andar(o);
            if (andar.Vagas.Any(v => malha.Any(p => AteMm(p, v) == 0))) yield return "a reserva cai em vaga";
            if (andar.AreasSemShaft.Concat(caminho.AreasSemTubo).Any(v => malha.Any(p => AteMm(p, v) == 0)))
                yield return "a reserva cai em área marcada";
            // Do andar do desvio para baixo, a prumada nova atravessa cada um.
            foreach (var (nivel, shaft) in _predio.Existentes)
                if (nivel >= o.Indice && shaft.Situacao == SituacaoDoShaft.Aprovado && malha.Any(p => Dentro(p, shaft.Retangulo)))
                    yield return $"a reserva ou a descida dela cai em {shaft.Codigo}, aprovado";
            foreach (var outra in _plano.Escolhidas.TakeWhile(x => x != o))
                if (malha.Any(p => Dentro(p, outra.Local.Local.Retangulo)))
                    yield return $"a reserva cai na de {outra.Origens[0].Lugar.Nome}";
        }

        // Cada tubo com rota sai do lugar dele no tipo e chega ao da mesma rede no shaft novo, um para um.
        private static IEnumerable<string> Pontas(OpcaoDeTransicao o)
        {
            List<TuboDaDescida> ComRota(IEnumerable<TuboDaDescida> tubos) => tubos
                .Where(t => t.Rede is not (RedeDaPrumada.Pluvial or RedeDaPrumada.Ventilacao)).ToList();
            var partidas = ComRota(o.Origens.SelectMany(l => l.Descida.Tubos));
            var chegadas = ComRota(o.Local.Descida.Tubos);
            if (o.Simulacao.Eixos.Count != partidas.Count || chegadas.Count != partidas.Count)
                yield return $"{partidas.Count} tubos partem, {o.Simulacao.Eixos.Count} têm rota e {chegadas.Count} descem";
            foreach (var e in o.Simulacao.Eixos)
            {
                bool Tira(List<TuboDaDescida> de, Ponto ponta) => de.FirstOrDefault(t => t.Rede == e.Prumada.Rede &&
                    t.DnMm == e.Prumada.DnMm && Planta(t.Centro, ponta) < RuidoMm) is TuboDaDescida t && de.Remove(t);
                if (!Tira(partidas, e.Pontos[0])) yield return $"{e.Prumada.Nome} não sai de nenhum tubo da rede dele";
                if (!Tira(chegadas, e.Pontos[e.Pontos.Count - 1])) yield return $"{e.Prumada.Nome} não chega a nenhum da rede dele";
            }
        }

        private IEnumerable<string> Eixo(OpcaoDeTransicao o, EixoDoDesvio e)
        {
            var piso = Andar(o).Pavimento;
            var caminho = o.Origens[0].Descida.Caminho;
            var solidos = NoAndar(caminho, o.Indice + 1)
                .Where(s => Duros.Contains(s.Categoria) || s.Categoria == CategoriaDoPrisma.Laje).ToList();
            var forros = piso.Elementos.Where(f => f.Categoria == CategoriaDoPrisma.Forro && f.FundoMm > piso.NivelMm &&
                f.TopoMm < piso.NivelAcimaMm).ToList();
            double raio = e.Prumada.DiametroExternoDoDesvioMm / 2;
            for (int i = 1; i < e.Pontos.Count; i++)
            {
                double trecho = Planta(e.Pontos[i - 1], e.Pontos[i]), queda = (e.Pontos[i - 1].Z - e.Pontos[i].Z) / trecho;
                // A busca arredonda cada passo em até 0,005 mm, que a 1% são 0,00005 mm de altura. Num trecho curto, passa de um milionésimo.
                if (queda < QuedaMinima - 1e-6 - 5e-5 / trecho) yield return $"{e.Prumada.Nome} cai {queda:0.0000} no trecho {i}";
                if (Montado(o) && queda > QuedaMaxima + 1e-6)
                    yield return $"{e.Prumada.Nome} cai {queda:0.0000} no trecho {i}, mais de 1°";
            }
            // O pilar ou a escada de onde a prumada já sai é aviso próprio do produto, e não um choque da rota.
            bool DaPartida(RegiaoEmPlanta r) => AteMm(e.Pontos[0], r) < raio + FolgaMm;
            foreach (var s in solidos.Where(s => !DaPartida(s.Regiao)))
            {
                double perto = AoLongo(e.Pontos).Min(p => AteOSolidoMm(p, s)) - raio;
                if (perto < (s.Categoria == CategoriaDoPrisma.Laje ? 0 : FolgaMm) - RuidoMm)
                    yield return $"{e.Prumada.Nome} passa a {perto:0.0} mm de {s.Referencia}";
            }
            foreach (var (onde, regiao) in NoAndar(caminho, o.Indice + 1).Where(s => s.Categoria == CategoriaDoPrisma.Escada)
                .Select(s => (s.Referencia, s.Regiao)).Concat(caminho.AreasSemTubo.Select(a => ("área sem tubo", a))))
                if (!DaPartida(regiao) && AoLongo(e.Pontos).Min(p => AteMm(p, regiao)) < raio - RuidoMm)
                    yield return $"{e.Prumada.Nome} passa por {onde}";
            // Dentro da reserva não há forro: o rebaixo é o do caminho até ela.
            double TopoDoForro(Ponto p) => forros.Where(f => AteMm(p, f.Regiao) == 0).Select(f => f.TopoMm)
                .DefaultIfEmpty(piso.NivelMm + _predio.PeDireitoMm + 50).Max();
            double sobra = AoLongo(e.Pontos).Where(p => !Dentro(p, o.Local.Local.Retangulo))
                .Select(p => p.Z - raio - TopoDoForro(p)).DefaultIfEmpty(FolgaMm).Min();
            if (sobra < FolgaMm - o.RebaixoMm - RuidoMm)
                yield return $"{e.Prumada.Nome} fica a {sobra:0.0} mm do forro com rebaixo de {o.RebaixoMm:0} mm";
            if (Montado(o)) foreach (string a in Pecas(e, piso)) yield return a;
        }

        private IEnumerable<string> Pecas(EixoDoDesvio e, PavimentoLido piso)
        {
            var eixo = Completo(e, piso.NivelAcimaMm, piso.NivelMm);
            double Peca(double giro) => giro > 67.5 ? Joelho90Mm : Joelho45Mm;
            for (int i = 1; i < eixo.Count - 1; i++)
            {
                double giro = GiroGraus(eixo[i - 1], eixo[i], eixo[i + 1]);
                if (Math.Min(Math.Abs(giro - 45), Math.Abs(giro - 90)) > 1.01)
                    yield return $"{e.Prumada.Nome} gira {giro:0.0}° no vértice {i}";
                if (i > eixo.Count - 3) continue;
                double perna = Planta(eixo[i], eixo[i + 1]), pecas = Peca(giro) + Peca(GiroGraus(eixo[i], eixo[i + 1], eixo[i + 2]));
                if (perna < pecas) yield return $"{e.Prumada.Nome} tem {perna:0} mm onde as peças pedem {pecas:0} mm";
            }
        }

        private static List<Ponto> Completo(EixoDoDesvio e, double topo, double fundo)
        {
            Ponto a = e.Pontos[0], b = e.Pontos[e.Pontos.Count - 1];
            return e.Pontos.Prepend(new Ponto(a.X, a.Y, topo)).Append(new Ponto(b.X, b.Y, fundo)).ToList();
        }

        // Os tubos de toda origem que passam pelo andar do desvio, cada um no caminho que o plano lhe dá.
        private IEnumerable<string> OutrosTubos(OpcaoDeTransicao o)
        {
            var piso = Andar(o).Pavimento;
            double topo = piso.NivelAcimaMm, fundo = piso.NivelMm;
            var meus = o.Simulacao.Eixos.ToList();
            var anunciados = _plano.NoCaminho(o).Select(t => t.Tubo.Centro).ToList();
            IEnumerable<string> Choques(string nome, double raio, IReadOnlyList<Ponto> eixo, IEnumerable<EixoDoDesvio> contra) =>
                from e in contra
                let doTubo = EntreEixosMm(Eixo(e), eixo) - e.Prumada.DiametroExternoDoDesvioMm / 2
                let daBolsa = !Montado(o) ? doTubo : e.Pontos.Min(p => EntreEixosMm(new[] { p, p }, eixo)) - RaioDaBolsaMm
                let vao = Math.Min(doTubo, daBolsa) - raio
                where vao < -RuidoMm select $"{e.Prumada.Nome} entra {-vao:0.0} mm em {nome}";
            // Montado, vale o vértice de cada peça. Antes disso, a curva que a prévia desenha.
            // shortcut: o vértice fica fora da curva até 7 mm a 45° e 33 mm a 90°, medir a bolsa sobre Tracado3D se acusar um par justo.
            IReadOnlyList<Ponto> Eixo(EixoDoDesvio e) => Montado(o) ? Completo(e, topo, fundo) : e.Tracado3D;
            Ponto[] Reta(TuboDaDescida t) =>
                new[] { new Ponto(t.Centro.X, t.Centro.Y, topo), new Ponto(t.Centro.X, t.Centro.Y, fundo) };
            bool SemRota(TuboDaDescida t) => t.Rede is RedeDaPrumada.Pluvial or RedeDaPrumada.Ventilacao;
            bool Anunciado(TuboDaDescida t) => SemRota(t) && anunciados.Any(p => Planta(p, t.Centro) < RuidoMm);
            IEnumerable<TuboDaDescida> Passam(DescidaReta d, int andares) =>
                d.Tubos.Where(t => t.Rede != RedeDaPrumada.Ventilacao || andares < d.VentilacaoAte);

            var achados = Diz($"Os tubos de {Nome(o)} se cruzam no desvio") ? Enumerable.Empty<string>() : meus.SelectMany((e, i) =>
                Choques(e.Prumada.Nome, e.Prumada.DiametroExternoDoDesvioMm / 2, Eixo(e), meus.Skip(i + 1)));
            foreach (var outra in _plano.Escolhidas.Where(x => x != o && x.Indice == o.Indice && !DizQueCruza(o, x)))
                achados = achados.Concat(outra.Simulacao.Eixos.SelectMany(e => Choques($"{e.Prumada.Nome} de {outra.Origens[0].Lugar.Nome}",
                    e.Prumada.DiametroExternoDoDesvioMm / 2, Eixo(e), meus)));
            foreach (var x in _plano.Escolhidas.Where(x => x.Indice <= o.Indice && !(x.Indice < o.Indice && DizQuePassaPor(o, Nome(x)))))
            {
                // No andar do desvio só interessam o pluvial e a ventilação, que o plano anuncia. Abaixo dele, a descida nova inteira.
                var tubos = x.Indice < o.Indice ? Passam(x.Local.Descida, o.Indice - x.Indice - 1)
                    : x.Origens.SelectMany(l => Passam(l.Descida, o.Indice)).Concat(x.Local.Descida.Tubos).Where(SemRota);
                achados = achados.Concat(tubos.Where(t => !Anunciado(t))
                    .SelectMany(t => Choques($"{t.Rede} de {x.Origens[0].Lugar.Nome}", t.ExternoMm / 2, Reta(t), meus)));
            }
            // As que ainda descem retas por este andar: chegam ao fim ou só desviam mais abaixo.
            foreach (var l in _linhas.Where(l => l.Descida.Vencidos > o.Indice && !(_plano.Para(l)?.Indice <= o.Indice)))
            {
                if (DizQuePassaPor(o, l.Lugar.Nome)) continue;
                // A que ficou sem proposta tem aviso próprio.
                if (_plano.Para(l) == null && !l.Descida.ChegaAoFim && _plano.AvisoDaPendente(o)?.Contains(l.Lugar.Nome) == true) continue;
                achados = achados.Concat(Passam(l.Descida, o.Indice)
                    .SelectMany(t => Choques($"{t.Rede} de {l.Lugar.Nome}", t.ExternoMm / 2, Reta(t), meus)));
            }
            return achados;
        }
    }
}
