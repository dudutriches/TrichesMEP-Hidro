using System;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class BocasDePecaRamalTests
    {
        private static MethodInfo Metodo(string nome, string tipo = "Revit.ModelagemHidrossanitaria.MontadorRamal") =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro." + tipo, true)
                .GetMethod(nome, BindingFlags.Static | BindingFlags.NonPublic);

        private static int? Indice(string nome, params object[] argumentos) => (int?)Metodo(nome).Invoke(null, argumentos);

        [Theory]
        [InlineData(DirecaoFluxoBoca.Entrada, false, 0, true, 2, true)]
        [InlineData(DirecaoFluxoBoca.Saida, true, 0, false, 1, true)]
        [InlineData(DirecaoFluxoBoca.Entrada, false, -1, true, 2, true)]
        [InlineData(DirecaoFluxoBoca.Saida, false, 1, false, 2, true)]
        [InlineData(DirecaoFluxoBoca.Indefinida, false, 0, false, 2, true)]
        [InlineData(DirecaoFluxoBoca.Indefinida, true, 0, true, 1, true)]
        [InlineData(DirecaoFluxoBoca.Indefinida, false, 1.5, true, 1.5, false)]
        [InlineData(DirecaoFluxoBoca.Indefinida, true, -1.5, false, 1.5, false)]
        public void PartidaRespeitaOFluxoDeclaradoEUsaOEixoAntesDoPadraoDoSistema(DirecaoFluxoBoca fluxo,
            bool ventilacao, double percentual, bool contra, double queda, bool perguntar)
        {
            double razao = percentual / 100;
            double x = 1 / Math.Sqrt(1 + razao * razao);
            var dados = new object[] { new Ponto(x, 0, x * razao), fluxo, 50d, ventilacao, null };
            var partida = Metodo("PartidaDaPeca", "Comandos.TracarRamal");
            var opcoes = (OpcoesTracadoRamal)partida.Invoke(null, dados);

            Assert.Equal(contra, opcoes.ContraEscoamento);
            Assert.Equal(queda, opcoes.DeclividadePercentual.Value, 12);
            Assert.Equal(perguntar, (bool)dados[4]);
        }

        [Fact]
        public void BocaNiveladaAdmiteDoisPorCentoMasAConfirmacaoNaoLiberaUmAnguloExcessivo()
        {
            var conferir = Metodo("ConferirNaBoca", "Revit.ModelagemHidrossanitaria.JanelaDeclividadeRamal");
            string Aviso(double valor, double? avisado) =>
                (string)conferir.Invoke(null, new object[] { 50d, valor, avisado, new Ponto(1, 0, 0) });

            Assert.Null(Aviso(2, null));
            Assert.Contains("Confirme de novo", Aviso(1, null));
            Assert.Null(Aviso(1, 1));
            Assert.Contains("boca da peça", Aviso(4, 4));
        }

        [Theory]
        [InlineData("Fitting", true)]
        [InlineData("Global", true)]
        [InlineData("Sanitary", false)]
        [InlineData("Vent", false)]
        [InlineData("DomesticHotWater", false)]
        [InlineData("DomesticColdWater", false)]
        public void ClasseAtribuidaNaBocaNaoSeConfundeComADeOutraPorta(string nome, bool generica)
        {
            var metodo = Metodo("ClasseGenerica");
            var declarada = Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.Plumbing.PipeSystemType", true);
            var classe = Enum.Parse(metodo.GetParameters()[0].ParameterType, nome);
            Assert.Equal(Convert.ToInt32(Enum.Parse(declarada, nome)), Convert.ToInt32(classe));
            Assert.Equal(generica, (bool)metodo.Invoke(null, new[] { classe }));
        }

        [Fact]
        public void AEscolhaEmPlantaRecusaEmpateMesmoQuandoAOrdemDasBocasMuda()
        {
            int? Escolher(params double[] mm) =>
                Indice("IndiceDaBocaMaisProxima", mm.Select(d => d / Medida.MmPorPe).ToArray());

            Assert.Null(Escolher(30, 12, 12));
            Assert.Null(Escolher(0, TracadoRamal.ToleranciaDeLigacaoMm));
            Assert.Null(Escolher(12.9, 12, 30));
            Assert.Equal(1, Escolher(30, 12, 13.1));
            Assert.Equal(2, Escolher(13.1, 30, 12));
        }

        [Fact]
        public void DesempataSomenteSistemasCompativeisComOUsoDaPecaSolta()
        {
            var nomes = new[] { "Gordura", "Esgoto", "Esgoto secundário", "Águas pluviais" };
            int? Escolher(TipoTrechoSanitario rede, bool pluvial, params bool[] usados) =>
                Indice("IndiceSanitario", nomes, usados, rede, pluvial);

            Assert.Null(Escolher(TipoTrechoSanitario.Esgoto, false, true, false, false, false));
            Assert.Null(Escolher(TipoTrechoSanitario.Esgoto, false, false, true, true, false));
            Assert.Equal(2, Escolher(TipoTrechoSanitario.Esgoto, false, true, false, true, false));
            Assert.Equal(0, Escolher(TipoTrechoSanitario.Gordura, false, true, true, true, false));
            Assert.Equal(1, Escolher(TipoTrechoSanitario.Servico, false, true, true, false, false));
            Assert.Equal(3, Escolher(TipoTrechoSanitario.Esgoto, true, true, true, false, false));
        }
    }
}
