using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O gerador dos prédios sorteados: a semente repete a cena, e as cenas da suíte têm os casos que ela diz cobrir.</summary>
    public sealed class PredioSorteadoTests
    {
        [Fact]
        public void AMesmaSementeMontaOMesmoPredio()
        {
            Assert.Equal(Descrever(PredioSorteado.Com(7)), Descrever(PredioSorteado.Com(7)));
            Assert.NotEqual(Descrever(PredioSorteado.Com(7)), Descrever(PredioSorteado.Com(8)));
        }

        [Fact]
        public void ACenaDizASementeEOQueMudouNela()
        {
            string cena = PredioSorteado.Com(3).Girado(90).Espelhado().Cena;
            Assert.StartsWith("semente 3: ", cena);
            Assert.EndsWith(", girado 90°, espelhado", cena);
        }

        [Fact]
        public void AExcecaoDoCalculoDizACena()
        {
            var predio = PredioSorteado.Com(3);
            var queda = Assert.Throws<InvalidOperationException>(() =>
                PredioAnalisado.NaCena<object>(predio, () => throw new ArgumentException("estourou")));
            Assert.Equal(predio.Cena + "\nestourou", queda.Message);
            Assert.IsType<ArgumentException>(queda.InnerException);
        }

        [Fact]
        public void AsCenasDaSuiteTemCadaCaso()
        {
            string cenas = string.Join("\n", PredioSorteado.Sementes.Select(s => PredioSorteado.Com(s).Cena));
            foreach (string caso in new[] { "2 banheiros", "4 banheiros", "divisa de 100 mm", "divisa de 150 mm", "1 shafts fechados",
                "lavadora do lado da cozinha", "elevador;", "elevador ao lado", "repete o tipo", "aberto", "nervurada", "com aberturas",
                "shaft aprovado", "shaft sugerido", "2 de esgoto", "0 de pluvial", "2 de pluvial",
                "todo sobre viga", "cozinha em área sem shaft" }) Assert.Contains(caso, cenas);
        }

        // Contadas na cena montada, e não no texto dela. O andar que repete o tipo não vale, porque já traz as portas do tipo, e a viga
        // conta no piso em que está, não no teto do andar de baixo.
        [Fact]
        public void OsAndaresAbertosTemTudoOQueParaUmaPrumada()
        {
            var predios = PredioSorteado.Sementes.Select(PredioSorteado.Com).ToList();
            var abertos = predios.SelectMany(p => p.Torre.Caminho().Pavimentos.Select((andar, i) => (p, andar, i)))
                .Where(x => x.p.Cena.Contains(x.andar.Nome + " aberto")).ToList();
            foreach (var categoria in new[] { CategoriaDoPrisma.Viga, CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural,
                CategoriaDoPrisma.Forro, CategoriaDoPrisma.PortaOuJanela, CategoriaDoPrisma.Escada })
                Vezes(categoria.ToString(), abertos.Count(x => ConferenteDoTipo.NoAndar(x.p.Torre.Caminho(), x.i + 1)
                    .Any(e => e.Categoria == categoria && e.TopoMm < x.andar.Pavimento.NivelAcimaMm)));
            Vezes("vaga", abertos.Count(x => x.andar.Vagas.Count > 0));
            Vezes("área sem shaft", abertos.Count(x => x.andar.AreasSemShaft.Count > 0));
            Vezes("área sem tubo", predios.Count(p => p.Torre.Caminho().AreasSemTubo.Count > 0));

            void Vezes(string peca, int quantas) => Assert.True(quantas >= 3, $"{peca} só aparece {quantas} vezes");
        }

        // Só a estrutura fica quando a arquitetura sai do lugar.
        [Fact]
        public void AArquiteturaMovidaLevaOsAparelhosEDeixaAEstrutura()
        {
            var predio = PredioSorteado.Com(7);
            var movido = predio.ComArquiteturaMovida(20);
            var mudou = Elementos(predio).Zip(Elementos(movido), (a, b) => (a.Categoria, Mudou:
                MedidasPorAmostra.Planta(a.Regiao.Contorno[0], b.Regiao.Contorno[0]))).ToLookup(x => x.Categoria, x => x.Mudou);
            Assert.All(mudou[CategoriaDoPrisma.ParedeLeve], d => Assert.Equal(20, d, 6));
            Assert.All(mudou[CategoriaDoPrisma.Pilar].Concat(mudou[CategoriaDoPrisma.Laje]), d => Assert.Equal(0, d));
            Assert.All(predio.Aparelhos.Zip(movido.Aparelhos, (a, b) => MedidasPorAmostra.Planta(a.Centro, b.Centro)),
                d => Assert.Equal(20, d, 6));
        }

        private static IEnumerable<Prisma> Elementos(PredioSorteado p) => p.Torre.Caminho().Analisado.Pavimento.Elementos;

        private static string Descrever(PredioSorteado p) => p.Cena + string.Concat(Elementos(p).Select(e =>
            $"\n{e.Referencia} {string.Join(" ", e.Regiao.Contorno.Select(c => $"{c.X};{c.Y}"))}"));
    }
}
