using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using static TrichesMEP.Hidro.Core.Tests.Shafts.MedidasPorAmostra;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Confere as linhas do tipo pelas regras escritas no guia, com a geometria própria de <see cref="MedidasPorAmostra"/>.
    /// Só lê do produto os pontos e os textos que ele mostra. Devolve o que achou de errado, uma frase por achado.</summary>
    internal sealed class ConferenteDoTipo
    {
        // O que o guia promete: encostar é até 1 mm, e o tubo para no que ele toca. O 0,05 é só ruído da conta.
        internal const double ContatoMm = 1, RuidoMm = 0.05;
        internal static readonly CategoriaDoPrisma[] Duros = { CategoriaDoPrisma.Viga, CategoriaDoPrisma.Pilar,
            CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.NaoClassificado };
        private const double LajeMm = 150;
        private static readonly Regex PorQue = new Regex("mesma parede|pilar|enchimento|recuo|solto|armário|" +
            "^A posição sugerida.* para (aproveitar|descer|liberar|reduzir)| · Deslocamento de ", RegexOptions.IgnoreCase);

        private readonly PredioSorteado _predio;
        private readonly ResultadoDaAnalise _resultado;
        private readonly List<string> _achados = new List<string>();

        private ConferenteDoTipo(PredioSorteado predio, ResultadoDaAnalise resultado)
        {
            _predio = predio;
            _resultado = resultado;
        }

        internal static List<string> Conferir(PredioSorteado predio, ResultadoDaAnalise resultado)
        {
            var conferente = new ConferenteDoTipo(predio, resultado);
            conferente.CadaAparelhoTemLinha();
            foreach (var linha in resultado.Locais)
            {
                string nome = linha.Lugar.Nome;
                conferente._achados.AddRange(conferente.Lugar(linha).Concat(Descida(linha.Local, linha.Descida))
                    .Select(a => $"{nome}: {a}"));
            }
            return conferente._achados;
        }

        internal static IEnumerable<LocalAnalisado> Principais(ResultadoDaAnalise r) => r.Locais.Where(l => !l.Lugar.SegundaLinha);

        private void CadaAparelhoTemLinha()
        {
            int semLugar = 0;
            foreach (var (tipo, centro) in _predio.Aparelhos)
            {
                var linhas = _resultado.Locais.Where(l => l.Lugar.Aparelhos.Any(a => a.Tipo == tipo &&
                    Planta(DoGerador(_predio, a), centro) == 0)).ToList();
                int principais = linhas.Count(l => !l.Lugar.SegundaLinha);
                if (principais > 1) _achados.Add($"{tipo} em {centro.X:0};{centro.Y:0} tem {principais} linhas");
                // O outro canto, na linha de baixo, também é um lugar.
                if (linhas.All(l => l.Descida.Vencidos == 0)) semLugar++;
            }
            // Quem fica sem lugar perto de um chuveiro entra no aviso e não na conta, porque o shaft do banheiro o atende.
            var avisos = _resultado.Avisos.Where(a => Regex.IsMatch(a, @"^(Chuveiro|Pia|Serviço) \d+: nenhum")).ToList();
            int contados = avisos.Count(a => !a.Contains("O lugar de Chuveiro"));
            if (avisos.Count != semLugar) _achados.Add($"{semLugar} aparelhos sem lugar e {avisos.Count} avisos");
            string lidos = "Lidos: " + string.Join(", ", _predio.Aparelhos.GroupBy(a => a.Tipo).OrderBy(g => g.Key)
                .Select(g => Contagem(g.Key, g.Count()))) + ". Clicados: nenhum. Sem lugar: " + contados + ".";
            if (_resultado.Resumo != lidos) _achados.Add($"o resumo diz \"{_resultado.Resumo}\" e o prédio tem \"{lidos}\"");
        }

        // O produto mostra o ponto junto da parede: o aparelho é o mais próximo dele, do mesmo tipo.
        internal static Ponto DoGerador(PredioSorteado predio, Aparelho a) => predio.Aparelhos.Where(x => x.Tipo == a.Tipo)
            .Select(x => x.Centro).OrderBy(c => a.Pontos.Min(p => Planta(p, c))).First();

        private static string Contagem(TipoDeAparelho tipo, int n) => tipo == TipoDeAparelho.Servico
            ? n == 1 ? "1 área de serviço" : $"{n} áreas de serviço"
            : $"{n} {(tipo == TipoDeAparelho.Pia ? "pia" : "chuveiro")}{(n == 1 ? "" : "s")}";

        private IEnumerable<string> Lugar(LocalAnalisado linha)
        {
            // O shaft que já está no modelo fica onde o projetista o pôs.
            if (linha.Verificacao.JaInserido != null) yield break;
            var r = linha.Local.Retangulo;
            var caminho = linha.Descida.Caminho;
            var tipo = caminho.Analisado;
            var elementos = NoAndar(caminho, 0).ToList();
            var malha = Malha(r, ContatoMm).ToList();
            foreach (var vao in elementos.Where(e => e.Categoria == CategoriaDoPrisma.PortaOuJanela))
                if (malha.Any(p => NaFrente(p, vao.Regiao, 20, -RuidoMm))) yield return $"em frente a {vao.Referencia}";
            // O vão que a arquitetura fechou pode ser um bloco cheio de parede.
            foreach (var e in elementos.Where(e => Apoia(e) && !linha.Lugar.VaoFechado))
                if (malha.Any(p => AteMm(p, e.Regiao) == 0)) yield return $"dentro de {e.Referencia}";
            foreach (var area in tipo.AreasSemShaft.Concat(caminho.AreasSemTubo))
                if (malha.Any(p => AteMm(p, area) == 0)) yield return "em área marcada";
            if (!linha.Lugar.VaoFechado && !EncostaEmDuas(r, elementos) && !DizPorQue(linha))
                yield return $"não encosta em duas paredes e não diz por quê ({TextoDeShafts.DoLocal(linha)})";
        }

        internal static bool Apoia(Prisma e) =>
            e.Categoria is CategoriaDoPrisma.ParedeLeve or CategoriaDoPrisma.ParedeEstrutural or CategoriaDoPrisma.Pilar;

        // Uma parede no meio de um lado e outra no meio de um lado vizinho, a até 11 mm.
        private static bool EncostaEmDuas(IReadOnlyList<Ponto> r, List<Prisma> elementos)
        {
            double largura = Planta(r[0], r[1]), fundo = Planta(r[1], r[2]);
            bool Parede(double aoLongo, double paraFrente) => elementos.Any(e => Apoia(e) &&
                AteMm(NoRetangulo(r, aoLongo, paraFrente), e.Regiao) <= ContatoMm + RuidoMm);
            return (Parede(largura / 2, -10) || Parede(largura / 2, fundo + 10)) &&
                (Parede(-10, fundo / 2) || Parede(largura + 10, fundo / 2));
        }

        // Na linha ou, para o lugar que o estudo trocou, no aviso do plano.
        private bool DizPorQue(LocalAnalisado linha)
        {
            var trocado = _resultado.Plano.Pendencias.Where(a => a.StartsWith($"A posição sugerida para {linha.Lugar.Nome} mudou") ||
                a.StartsWith(linha.Lugar.Nome + " · Deslocamento de "));
            return new[] { linha.Lugar.Nome, TextoDeShafts.DoLocal(linha) }.Concat(linha.Avisos).Concat(trocado).Any(PorQue.IsMatch);
        }

        /// <summary>Os elementos por que o tubo passa num andar do caminho: do fundo da laje de piso ao fundo da laje de cima ou, no
        /// andar em que ele chega de um desvio, até a altura da chegada.</summary>
        internal static IEnumerable<Prisma> NoAndar(CaminhoDaDescida caminho, int i, double chegadaMm = double.PositiveInfinity)
        {
            var andar = (i == 0 ? caminho.Analisado : caminho.Pavimentos[i - 1]).Pavimento;
            double topo = i == 0 ? Math.Min(chegadaMm, andar.NivelAcimaMm - LajeMm) : andar.NivelAcimaMm - LajeMm;
            return andar.Elementos.Where(e => e.TopoMm > andar.NivelMm - LajeMm + ContatoMm && e.FundoMm < topo - ContatoMm);
        }

        /// <summary>A descida diz a verdade: nenhum tubo entra em nada nos andares que ela vence, e algum entra no que a para.</summary>
        internal static IEnumerable<string> Descida(LocalDeShaft shaft, DescidaReta d, double chegadaMm = double.PositiveInfinity)
        {
            for (int i = 0; i <= d.Vencidos && i <= d.Caminho.Pavimentos.Count; i++)
            {
                var tubos = d.Tubos.Where(t => t.Rede != RedeDaPrumada.Ventilacao || i <= d.VentilacaoAte).ToList();
                string andar = i == 0 ? d.Caminho.Analisado.Nome : d.Caminho.Pavimentos[i - 1].Nome;
                if (i < d.Vencidos)
                {
                    foreach (var tubo in tubos)
                    foreach (string peca in NoCaminhoDoTubo(shaft, d.Caminho, i, tubo, -ContatoMm - RuidoMm, null, chegadaMm))
                        yield return $"o tubo de {tubo.Rede} entra em {peca} em {andar}, que ele diz vencer";
                }
                else if (d.Situacao is SituacaoDaDescida.Para or SituacaoDaDescida.NaoDesce &&
                    // O motivo que não é da estrutura guarda 9 mm em volta do tubo, medidos no quadrado.
                    !tubos.Any(t => NoCaminhoDoTubo(shaft, d.Caminho, i, t, (t.ExternoMm / 2 + 9) * Math.Sqrt(2) - t.ExternoMm / 2,
                        d.Obstaculo.Motivo, chegadaMm).Any()))
                    yield return $"diz que para em {andar} por {d.Obstaculo.Motivo}, e nada disso está no caminho";
            }
            if (d.Situacao == SituacaoDaDescida.ChegaAoFim && d.Vencidos != d.Caminho.Pavimentos.Count + 1)
                yield return "diz que chega ao fim e não vence todos os andares";
        }

        private static IEnumerable<string> NoCaminhoDoTubo(LocalDeShaft shaft, CaminhoDaDescida caminho, int i, TuboDaDescida tubo,
            double folgaMm, MotivoDaDescida? so, double chegadaMm)
        {
            bool Vale(params MotivoDaDescida[] motivos) => so == null || motivos.Contains(so.Value);
            double raio = tubo.ExternoMm / 2, naEstrutura = so == null ? raio + folgaMm : raio - ContatoMm + RuidoMm;
            foreach (var e in NoAndar(caminho, i, chegadaMm))
                if (Duros.Contains(e.Categoria) && Vale(MotivoDaDescida.Estrutura) && AteMm(tubo.Centro, e.Regiao) < naEstrutura ||
                    i > 0 && e.Categoria == CategoriaDoPrisma.Escada && Vale(MotivoDaDescida.Escada) &&
                        AteMm(tubo.Centro, e.Regiao) < raio + folgaMm ||
                    i > 0 && e.Categoria == CategoriaDoPrisma.PortaOuJanela && Vale(MotivoDaDescida.Porta, MotivoDaDescida.Janela) &&
                        EmVolta(tubo.Centro, raio + folgaMm).Any(p => NaFrente(p, e.Regiao, 60))) yield return e.Referencia;
            if (i == 0) yield break;
            var andar = caminho.Pavimentos[i - 1];
            if (Vale(MotivoDaDescida.Vaga) && andar.Vagas.Any(v => AteMm(tubo.Centro, v) < raio + folgaMm)) yield return "vaga";
            if (Vale(MotivoDaDescida.AreaMarcada) &&
                andar.AreasSemShaft.Concat(caminho.AreasSemTubo).Any(a => AteMm(tubo.Centro, a) < raio + folgaMm))
                yield return "área marcada";
            if (Vale(MotivoDaDescida.Louca))
                foreach (var p in andar.Pecas.Where(p => AteMm(tubo.Centro, p.Corpo) < raio + folgaMm &&
                    p.Tipo is TipoDePeca.Pia or TipoDePeca.Bacia or TipoDePeca.Lavatorio or TipoDePeca.Tanque)) yield return p.Referencia;
            // Os 10 cm são contados de cada lado do shaft. Na quina, a parede fica a até 14 cm em diagonal.
            double alcanceMm = 100 + (so == null ? ContatoMm : -ContatoMm);
            if (Vale(MotivoDaDescida.LongeDaParede) && !Malha(shaft.Retangulo, -alcanceMm).Any(p => NoAndar(caminho, i).Any(e =>
                Apoia(e) && AteMm(p, e.Regiao) == 0))) yield return "um lugar a mais de 10 cm de qualquer parede";
        }

        private static IEnumerable<Ponto> EmVolta(Ponto c, double raio) => Enumerable.Range(0, 48)
            .Select(k => new Ponto(c.X + raio * Math.Cos(k * Math.PI / 24), c.Y + raio * Math.Sin(k * Math.PI / 24), 0));
    }
}
