using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O que a inserção dos shafts decide sem perguntar nada ao Revit.</summary>
    public sealed class InsercaoDeShaftsTests
    {
        private const BindingFlags Interno = BindingFlags.Static | BindingFlags.NonPublic;

        [Fact]
        public void CadaParametroDaFamiliaLevaOSeuValor()
        {
            var esperados = new Dictionary<string, object>
            {
                ["Largura"] = 530.0, ["Profundidade"] = 210.0, ["Altura"] = 2820.0, ["ComprimentoDaRota"] = 12400.0 + 5000,
                ["SobraDeQueda"] = -136.0, ["Codigo"] = "SH-02", ["Prumadas"] = "Esgoto 1001, DN 100",
                ["VigasNoCaminho"] = "1: Viga 11", ["Situacao"] = "Sugerido",
                ["Observacoes"] = "Não conferido: Pendência.\r\nDo local.\r\nDa análise.",
            };
            var pavimento = new PavimentoLido(12000, 15000, new[]
            {
                Placa("Piso 1", CategoriaDoPrisma.Piso, 12000, 12030), Placa("Laje 1", CategoriaDoPrisma.Laje, 14850, 15000),
            });
            var semRegiao = new RegiaoEmPlanta[0];
            var dimensoes = new DimensoesDoShaft(530, 210);
            var pedido = new PedidoDeAnalise(pavimento, null, null, null,
                new[] { new PrumadaDeEntrada("Esgoto 1001", RedeDaPrumada.Esgoto, new Ponto(0, 0, 0), 100, null, null) }, dimensoes,
                AnaliseDeShafts.DescidaPadraoMm, semRegiao, semRegiao, semRegiao, new ShaftExistente[0], new Ponto[0], new string[0]);
            var local = new LocalAnalisado(
                new LocalDeShaft(new Ponto(6000, 2000, 0), new Ponto(1, 0, 0), dimensoes, "Pilar 1", 0, doUsuario: false),
                new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]),
                new[] { new Rota(new Ponto[0], 12400, -135.8, new[] { "Viga 11" }, new string[0]) },
                new Rota(new Ponto[0], 5000, 90, new string[0], new string[0]), new[] { "Do local." }, redes: 1);
            var resultado = new ResultadoDaAnalise(new[] { local }, new LocalAnalisado[0], new[] { "Pendência." }, new[] { "Da análise." },
                new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma), null);
            ShaftAInserir shaft = ShaftAInserir.Preparar(resultado.Locais, new[] { "SH-01" }, pedido.Existentes,
                resultado.AlturasDoAnalisado).Single();

            Dictionary<Guid, string> campos = Tipo("FamiliaShaft").GetFields(Interno).Where(c => c.FieldType == typeof(Guid))
                .ToDictionary(c => (Guid)c.GetValue(null), c => c.Name);
            var gravados = new Dictionary<string, object>();
            foreach (var (guid, mm) in (IEnumerable<(Guid, double)>)Chamar("Medidas", shaft)) gravados.Add(campos[guid], mm);
            foreach (var (guid, texto) in (IEnumerable<(Guid, string)>)Chamar("Textos", shaft, pedido, resultado))
                gravados.Add(campos[guid], texto);

            Assert.Equal(esperados, gravados);
            Assert.Equal(campos.Count, gravados.Count); // nenhum parâmetro da família fica sem valor
        }

        /// <summary>O documento do teste é nulo: uma pergunta a ele derruba o teste.</summary>
        [Fact]
        public void SemNenhumMarcadoNadaSePerguntaAoRevit() =>
            Assert.Empty((IEnumerable<object>)Chamar("Inserir", null, null, null, new LocalAnalisado[0], null, null));

        [Fact]
        public void ConfereOsShaftsDoNivelNaHoraDeInserirAntesDeAbrirOGrupo()
        {
            string arquivo = Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "Shafts", "InsercaoDeShafts.cs");
            string fonte = File.ReadAllText(arquivo);
            int grupo = fonte.IndexOf("new TransactionGroup(", StringComparison.Ordinal);
            Assert.True(grupo >= 0);
            Assert.Contains("ShaftAInserir.Preparar(locais, codigosEmUso, FamiliaShaft.Existentes(doc, nivel),",
                Regex.Replace(fonte.Substring(0, grupo), @"\s+", " "));
        }

        private static Prisma Placa(string nome, CategoriaDoPrisma categoria, double fundoMm, double topoMm) => new Prisma(nome, categoria,
            new RegiaoEmPlanta(new[] { new Ponto(0, 0, 0), new Ponto(10000, 0, 0), new Ponto(10000, 8000, 0), new Ponto(0, 8000, 0) }),
            fundoMm, topoMm);

        private static object Chamar(string metodo, params object[] argumentos) =>
            Tipo("InsercaoDeShafts").GetMethod(metodo, Interno).Invoke(null, argumentos);

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
    }
}
