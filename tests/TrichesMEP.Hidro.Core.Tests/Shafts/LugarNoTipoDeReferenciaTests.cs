using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using Xunit.Abstractions;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Os estudos são privados. Sem a pasta deles, o teste é pulado. Com a pasta incompleta, falha e diz o que falta.</summary>
    public sealed class FatoComReferenciaDoTipoAttribute : FactAttribute
    {
        public FatoComReferenciaDoTipoAttribute()
        {
            if (!Directory.Exists(Pasta())) Skip = "Sem a pasta .local/shafts.";
        }

        internal static string Pasta()
        {
            var pasta = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (pasta != null && !File.Exists(Path.Combine(pasta.FullName, "TrichesMEP.Hidro.sln"))) pasta = pasta.Parent;
            return pasta == null ? null : Path.Combine(pasta.FullName, ".local", "shafts");
        }

        internal static JObject Ler(string pasta, string nome)
        {
            string arquivo = Path.Combine(pasta, nome + ".json");
            if (!File.Exists(arquivo)) throw new FileNotFoundException($"Falta o arquivo {nome}.json em {pasta}.");
            return JObject.Parse(File.ReadAllText(arquivo));
        }
    }

    public sealed class LugarNoTipoDeReferenciaTests
    {
        private const string Com = "tipo-com-shafts", Sem = "tipo-sem-shafts";
        private const double FaixaDoNivelMm = 600;
        private const double ToleranciaMm = 10; // o estudo mediu os vãos numa malha de 25 mm
        private readonly ITestOutputHelper _saida;

        public LugarNoTipoDeReferenciaTests(ITestOutputHelper saida) => _saida = saida;

        [FatoComReferenciaDoTipo]
        public void OitoBanheirosComOsShaftsDaArquitetura() => Conferir(Com, (3, 3, 2));

        [FatoComReferenciaDoTipo]
        public void OitoBanheirosSemOsShaftsDaArquitetura() => Conferir(Sem, (4, 2, 2), (4, 4, 0));

        [Fact]
        public void PastaIncompletaDizQualArquivoFalta()
        {
            string vazia = Path.Combine(Path.GetTempPath(), "hidro-" + Guid.NewGuid().ToString("N"));
            var falta = Assert.Throws<FileNotFoundException>(() => FatoComReferenciaDoTipoAttribute.Ler(vazia, "alternativas-do-prototipo"));
            Assert.Contains("Falta o arquivo alternativas-do-prototipo.json", falta.Message);
        }

        private void Conferir(string arquivo, (int, int, int) primeiras, (int, int, int)? melhores = null)
        {
            string pasta = FatoComReferenciaDoTipoAttribute.Pasta();
            var estudo = FatoComReferenciaDoTipoAttribute.Ler(pasta, arquivo);
            // A lista inicial e os ensaios posteriores do protótipo divergem nas alternativas.
            // A primeira linha vem sempre do estudo, e o relatório conserva as duas leituras da segunda.
            var alternativas = Campo(FatoComReferenciaDoTipoAttribute.Ler(pasta, "alternativas-do-prototipo"), arquivo);
            var chuveiros = Campo(estudo, "chuveiros").ToList();
            Assert.Equal(8, chuveiros.Count);
            PedidoPorAparelho pedido = Pedido(estudo, chuveiros);
            ResultadoDaAnalise resultado = AnalisePorAparelho.Executar(pedido, null, default);
            var antes = new List<DescidaReta>();
            var melhor = new List<DescidaReta>();
            var erros = new List<string>();
            foreach (JToken esperado in chuveiros)
            {
                string nome = (string)Campo(esperado, "nome");
                // O estudo numera "chuveiro 1", a lista mostra "Chuveiro 1".
                var locais = resultado.Locais.Where(l => l.Lugar.Aparelhos.Any(a =>
                    string.Equals(a.Nome, nome, StringComparison.OrdinalIgnoreCase))).ToList();
                var principal = locais.Where(l => !l.Lugar.SegundaLinha).ToList();
                var outras = locais.Where(l => l.Lugar.SegundaLinha).ToList();
                if (principal.Count == 1) antes.Add(principal[0].Descida);
                if (locais.Count > 0) melhor.Add(locais.OrderByDescending(l => l.Descida.Vencidos).First().Descida);
                ConferirLinha(nome, Campo(esperado, "primeira"), principal, false, erros);
                var divergencias = new List<string>();
                ConferirLinha(nome, esperado["segunda"], outras, true, divergencias);
                foreach (string diferenca in divergencias) _saida.WriteLine("Divergência do estudo inicial: " + diferenca);
                ConferirLinha(nome, alternativas[nome], outras, true, erros);
            }

            var caminho = pedido.Caminho.Pavimentos;
            (int, int, int) Totais(List<DescidaReta> linhas) => (linhas.Count(d => d.ChegaAoFim),
                linhas.Count(d => d.Pavimento == caminho.Last().Nome),
                linhas.Count(d => d.Pavimento == caminho[caminho.Count - 2].Nome));
            _saida.WriteLine($"{arquivo} — {antes.Count} de {chuveiros.Count} chuveiros. Saída, térreo e intermediário " +
                $"na primeira linha {Totais(antes)} e na melhor {Totais(melhor)}.");
            Assert.False(resultado.Conferido);
            Assert.Empty(erros);
            Assert.Equal(primeiras, Totais(antes));
            if (melhores.HasValue) Assert.Equal(melhores.Value, Totais(melhor));
        }

        private void ConferirLinha(string nome, JToken esperado, List<LocalAnalisado> locais, bool segunda, List<string> erros)
        {
            string linha = nome + (segunda ? ", segunda" : ", primeira");
            if (esperado == null && locais.Count == 0) return;
            if (esperado == null || locais.Count != 1)
            {
                string diferenca = $"{linha} com {locais.Count} ocorrência(s), esperadas {(esperado == null ? 0 : 1)}.";
                if (esperado != null) diferenca += $" Distância esperada {(double)Campo(esperado, "distanciaMm"):0.0} mm.";
                foreach (var extra in locais)
                    diferenca += $" {extra.Lugar.DistanciaMm:0.0} mm, {extra.Descida.Vencidos} barreiras, " +
                        $"{extra.Descida.Situacao} {extra.Descida.Obstaculo?.Motivo}.";
                erros.Add(diferenca);
                _saida.WriteLine(diferenca);
                return;
            }
            var local = locais[0];
            var descida = local.Descida;
            bool vao = !segunda && (bool)Campo(esperado, "vao");
            double distanciaMm = (double)Campo(esperado, "distanciaMm");
            string teto = (string)Campo(esperado, "teto", aceitaNulo: true);
            string motivo = (string)Campo(esperado, "motivo", aceitaNulo: true);
            var situacao = teto == null ? SituacaoDaDescida.ChegaAoFim : SituacaoDaDescida.Para;
            bool bate = local.Lugar.VaoFechado == vao && Math.Abs(local.Lugar.DistanciaMm.Value - distanciaMm) <= ToleranciaMm &&
                descida.Situacao == situacao && descida.Pavimento == teto && descida.Obstaculo?.Motivo.ToString() == motivo;
            string Posicao(string nivel) => nivel == null ? "saída" : "teto " +
                (1 + descida.Caminho.Pavimentos.TakeWhile(p => p.Nome != nivel).Count());
            string Medida(bool fechado, double mm, string nivel, string causa) =>
                $"{(fechado ? "vão" : "canto")}, {mm:0.0} mm, {Posicao(nivel)} {causa}".TrimEnd();
            string texto = $"{linha} — {Medida(local.Lugar.VaoFechado, local.Lugar.DistanciaMm.Value, descida.Pavimento,
                descida.Obstaculo?.Motivo.ToString())}";
            if (!bate)
            {
                texto += $", esperado {Medida(vao, distanciaMm, teto, motivo)}.";
                erros.Add(texto);
            }
            _saida.WriteLine(texto + $" ({local.Avisos.Count} avisos do lugar, " +
                $"{string.Join(", ", descida.Avisos.Select(a => a.Motivo).Distinct())})");
        }

        private static PedidoPorAparelho Pedido(JToken estudo, IReadOnlyList<JToken> chuveiros)
        {
            var niveis = Campo(estudo, "niveis").Select(n => (Nome: (string)Campo(n, "nome"), Mm: (double)Campo(n, "mm"))).ToList();
            int Indice(string campo)
            {
                string nome = (string)Campo(estudo, campo);
                return Enumerable.Range(0, niveis.Count).Single(i => niveis[i].Nome == nome);
            }
            int analisado = Indice("analisado"), saida = Indice("saida");
            var elementos = Campo(estudo, "elementos").Select(e => new Prisma((string)Campo(e, "referencia"),
                (CategoriaDoPrisma)Enum.Parse(typeof(CategoriaDoPrisma), (string)Campo(e, "categoria")),
                new RegiaoEmPlanta(Contorno(Campo(e, "contorno")), e["furos"]?.Select(Contorno).ToList()),
                (double)Campo(e, "fundoMm"), (double)Campo(e, "topoMm"))).ToList();
            JToken vagas = Campo(estudo, "vagas");
            PavimentoDaDescida Pavimento(int i)
            {
                double pisoMm = niveis[i].Mm, acimaMm = niveis[i + 1].Mm;
                var lidos = elementos.Where(p => p.TopoMm >= pisoMm - FaixaDoNivelMm && p.FundoMm <= acimaMm + FaixaDoNivelMm).ToList();
                var doNivel = vagas[i.ToString(CultureInfo.InvariantCulture)] ?? new JArray();
                return new PavimentoDaDescida(niveis[i].Nome, new PavimentoLido(pisoMm, acimaMm, lidos),
                    Array.Empty<RegiaoEmPlanta>(), doNivel.Select(Regiao).ToList(), Array.Empty<PecaLida>());
            }
            var ateASaida = Enumerable.Range(saida + 1, analisado - saida - 1).Reverse().Select(Pavimento).ToList();
            var caminho = new CaminhoDaDescida(Pavimento(analisado), ateASaida,
                new SaidaDoEsgoto(niveis[saida].Nome, niveis[saida].Mm, noSolo: false),
                Campo(estudo, "semShaftESemTubo").Select(Regiao).ToList());
            var cliques = chuveiros.Select(c => (TipoDeAparelho.Chuveiro, PontoLido(Campo(c, "ponto")))).ToList();
            return new PedidoPorAparelho(caminho, cliques, (double)Campo(estudo, "larguraMm"), (double)Campo(estudo, "profundidadeMm"),
                (int)Campo(estudo, "esgoto"), (int)Campo(estudo, "pluvial"), Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(),
                AlturasInformadas.Nenhuma, Array.Empty<string>(), Array.Empty<string>());
        }

        private static RegiaoEmPlanta Regiao(JToken contorno) => new RegiaoEmPlanta(Contorno(contorno));
        private static IReadOnlyList<Ponto> Contorno(JToken contorno) => contorno.Select(PontoLido).ToList();
        private static Ponto PontoLido(JToken ponto) => new Ponto((double)ponto[0], (double)ponto[1], 0);

        private static JToken Campo(JToken objeto, string campo, bool aceitaNulo = false)
        {
            JToken valor = objeto[campo];
            if (valor == null || (!aceitaNulo && valor.Type == JTokenType.Null))
                throw new InvalidDataException($"Falta o campo {campo} em {objeto.Path}.");
            return valor;
        }
    }
}
