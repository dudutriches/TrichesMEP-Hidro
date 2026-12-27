using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class ResultadoDaAnaliseTests
    {
        private static readonly string[] Nenhum = new string[0];

        private static Rota Rota(double comprimentoMm, double sobraMm, string viga) =>
            new Rota(new Ponto[0], comprimentoMm, sobraMm, new[] { viga }, new[] { "Parede 1" });

        /// <summary>Com duas redes, o trecho 2 conta duas vezes no comprimento. A sobra é negativa: o forro teria de baixar.</summary>
        private static LocalAnalisado ComDuasRedes(double x) => new LocalAnalisado(
            new LocalDeShaft(new Ponto(x, 0, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(530, 210), "Pilar 1", 0, doUsuario: false),
            new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, "Pilar 1", null, new[] { "Da verificação." }),
            new[] { Rota(8000, 40, "Viga 11"), Rota(6000, -135.8, "Viga 12") }, Rota(5000, 90, "Viga 13"),
            new[] { "Do local." }, redes: 2);

        [Fact]
        public void OInseridoGanhaOCodigoENadaMaisMuda()
        {
            LocalAnalisado outro = ComDuasRedes(0), inserido = ComDuasRedes(4000), descartado = new LocalAnalisado(outro.Local,
                new VerificacaoDoLocal(MotivoDeDescarte.ForaDaLaje, null, null, Nenhum), new Rota[0], null, Nenhum, redes: 1);
            var antes = new ResultadoDaAnalise(new[] { outro, inserido }, new[] { descartado }, new[] { "Pendência." }, new[] { "Aviso." },
                new AlturasDoPavimento(PredioFicticio.Padrao(), AlturasInformadas.Nenhuma),
                new AlturasDoPavimento(PredioFicticio.Padrao(), AlturasInformadas.Nenhuma));

            ResultadoDaAnalise depois = antes.ComInseridos(new Dictionary<LocalAnalisado, string> { [inserido] = "SH-07" });

            LocalAnalisado marcado = depois.Locais[1];
            Assert.Equal("SH-07", marcado.Verificacao.JaInserido);
            AssertIguaisMenosEm(nameof(VerificacaoDoLocal.JaInserido), inserido.Verificacao, marcado.Verificacao);
            AssertIguaisMenosEm(nameof(LocalAnalisado.Verificacao), inserido, marcado);
            AssertIguaisMenosEm(nameof(ResultadoDaAnalise.Locais), antes, depois);
            Assert.Equal(new[] { outro, marcado }, depois.Locais);
            Assert.Null(inserido.Verificacao.JaInserido); // o resultado de antes fica como estava
        }

        /// <summary>Percorre as propriedades: a que nascer depois e ficar fora da cópia também derruba o teste.</summary>
        private static void AssertIguaisMenosEm<T>(string propriedade, T esperado, T obtido)
        {
            foreach (PropertyInfo cada in typeof(T).GetProperties().Where(p => p.Name != propriedade))
                Assert.Equal(cada.GetValue(esperado), cada.GetValue(obtido));
        }
    }
}
