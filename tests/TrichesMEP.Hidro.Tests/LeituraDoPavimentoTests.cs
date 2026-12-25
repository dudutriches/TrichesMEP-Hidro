using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O que a leitura do pavimento decide sem perguntar nada ao Revit.</summary>
    public sealed class LeituraDoPavimentoTests
    {
        private const BindingFlags Interno = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;

        [Fact]
        public void MesaDeBaixoDoPerfilIEncobreADeCima()
        {
            Ponto[] mesa = Retangulo(0, 0, 5000, 100);

            Assert.True(Cobre(Bloco(14500, mesa), Bloco(14790, mesa)));
            Assert.False(Cobre(Bloco(14790, mesa), Bloco(14500, mesa)));
        }

        [Fact]
        public void ParedeSobAJanelaEncobreAVerga()
        {
            Assert.True(Cobre(Bloco(12000, Retangulo(0, 0, 5000, 150)), Bloco(14100, Retangulo(1000, 20, 2000, 130))));
        }

        [Fact]
        public void RebaixoDaLajeFicaPorqueALajeTemAliUmFuro()
        {
            Ponto[] rebaixo = Retangulo(1000, 1000, 2000, 2000);

            Assert.False(Cobre(Bloco(14600, Retangulo(0, 0, 3000, 3000), rebaixo), Bloco(14900, rebaixo)));
        }

        [Fact]
        public void VergaEntreAsPernasDoNucleoFicaEmboraOsCantosEncostemNele()
        {
            Ponto[] nucleo =
            {
                P(0, 0), P(2000, 0), P(2000, 2000), P(1800, 2000), P(1800, 200), P(200, 200), P(200, 2000), P(0, 2000),
            };

            Assert.False(Cobre(Bloco(12000, nucleo), Bloco(14100, Retangulo(200, 1800, 1800, 2000))));
        }

        [Fact]
        public void SoEncobreOBlocoQueDesceMaisDeUmMilimetro()
        {
            Ponto[] mesa = Retangulo(0, 0, 5000, 100);

            Assert.False(Cobre(Bloco(14500, mesa), Bloco(14500.5, mesa)));
            Assert.True(Cobre(Bloco(14500, mesa), Bloco(14501.5, mesa)));
        }

        [Fact]
        public void BlocoQueSaiMaisDeUmMilimetroDoOutroFica()
        {
            Ponto[] mesa = Retangulo(0, 0, 5000, 100);
            Ponto[] emL = { P(0, 0), P(5000, 0), P(5000, 1000), P(4000, 1000), P(4000, 100), P(0, 100) };

            Assert.False(Cobre(Bloco(14500, mesa), Bloco(14790, Retangulo(0, 0, 5001.5, 100))));
            Assert.False(Cobre(Bloco(14500, emL), Bloco(14790, Retangulo(0, 0, 3000, 101.5)))); // dentro da caixa do L
            Assert.True(Cobre(Bloco(14500, mesa), Bloco(14790, Retangulo(-0.5, -0.5, 5000.5, 100.5))));
        }

        [Fact]
        public void EntalheLongeDosCantosEDoMeioDoLadoNaoEscapa()
        {
            Ponto[] comEntalhe =
            {
                P(0, 0), P(600, 0), P(600, 300), P(700, 300), P(700, 0), P(5000, 0), P(5000, 1000), P(0, 1000),
            };

            Assert.False(Cobre(Bloco(14500, comEntalhe), Bloco(14790, Retangulo(0, 0, 5000, 100))));
        }

        [Fact]
        public void NotasIguaisViramUmTextoComAQuantidadeEAteCincoIds()
        {
            Type idDoRevit = Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.ElementId", true);
            Type classe = Tipo("NotasDaLeitura");
            object notas = Activator.CreateInstance(classe, true);
            MethodInfo comId = classe.GetMethod("Somar", Interno, null, new[] { typeof(string), idDoRevit }, null);
            MethodInfo semId = classe.GetMethod("Somar", Interno, null, new[] { typeof(string) }, null);
            for (int id = 1; id <= 6; id++)
            {
                comId.Invoke(notas, new[] { "Vigas inclinadas", Activator.CreateInstance(idDoRevit, id) });
                if (id <= 5) comId.Invoke(notas, new[] { "Lajes inclinadas", Activator.CreateInstance(idDoRevit, 10 * id) });
                semId.Invoke(notas, new object[] { "Fase incerta." });
            }

            string[] esperados =
                { "Vigas inclinadas: 6 (id 1, 2, 3, 4, 5…).", "Lajes inclinadas: 5 (id 10, 20, 30, 40, 50).", "Fase incerta." };
            Assert.Equal(esperados, (IReadOnlyList<string>)classe.GetMethod("Textos", Interno).Invoke(notas, null));
        }

        [Theory]
        [InlineData("Estrutura.rvt", "Estrutura")]
        [InlineData("Estrutura.ifc.RVT", "Estrutura")]
        [InlineData("Torre 1.2.ifc", "Torre 1.2")]
        [InlineData("Torre 1.2", "Torre 1.2")]
        public void NomeDoVinculoPerdeSoAExtensaoDoArquivo(string arquivo, string esperado)
        {
            var extensoes = (Regex)Tipo("FontesDoModelo").GetField("Extensoes", Interno).GetValue(null);

            Assert.Equal(esperado, extensoes.Replace(arquivo, ""));
        }

        /// <summary>Analisar relê o modelo e pode parar no que falta na janela: a lista ainda é a de antes, e a leitura já é outra. As
        /// fontes, só o Revit compara.</summary>
        [Fact]
        public void LeituraQueNaoEADoUltimoPedidoNaoValeParaInserir()
        {
            Type classe = Tipo("PedidoDaSessao"), leitura = classe.GetNestedType("Leitura", Interno);
            object pedidos = FormatterServices.GetUninitializedObject(classe);
            void Guardar(string campo) =>
                classe.GetField(campo, Interno).SetValue(pedidos, FormatterServices.GetUninitializedObject(leitura));
            bool AindaVale() => (bool)classe.GetMethod("AindaVale", Interno).Invoke(pedidos, null);

            Guardar("_doPedido");
            Assert.False(AindaVale()); // esquecida
            Guardar("_leitura");
            Assert.False(AindaVale()); // relida
        }

        private static bool Cobre(object outro, object bloco) =>
            (bool)Tipo("PrismaDoElemento").GetMethod("Cobre", Interno).Invoke(null, new[] { outro, bloco });

        private static object Bloco(double fundoMm, Ponto[] contorno, params Ponto[][] furos) => Activator.CreateInstance(
            Tipo("Bloco"), Interno, null, new object[] { new RegiaoEmPlanta(contorno, furos), fundoMm, 15000d, false }, null);

        private static Ponto[] Retangulo(double x0, double y0, double x1, double y1) =>
            new[] { P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1) };

        private static Ponto P(double x, double y) => new Ponto(x, y, 0);

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
    }
}
