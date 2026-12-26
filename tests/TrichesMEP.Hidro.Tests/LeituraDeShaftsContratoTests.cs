using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O que a leitura do pavimento pergunta ao Revit. Sem ele aberto não há elemento para ler: confere o código-fonte e a
    /// tabela das categorias.</summary>
    public sealed class LeituraDeShaftsContratoTests
    {
        private static readonly string Leitura = string.Concat(Directory.GetFiles(
            Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "Shafts"), "*.cs").Select(File.ReadAllText));

        /// <summary>O IFC guarda LoadBearing num conjunto por classe, com um nome por importador. A regra e os testes dela ficam no
        /// Core, e um nome escrito aqui passaria por fora deles.</summary>
        [Fact]
        public void NomesDoParametroEstruturalDoIfcVemDoCore()
        {
            Assert.Contains("RegrasDaLeitura.ParametrosEstruturais(", Leitura);
            Assert.DoesNotContain("Pset_", Leitura);
        }

        /// <summary>O Revit não expande o que está em conjunto de trabalho fechado, e a busca pode não o devolver.</summary>
        [Fact]
        public void ConfereOsConjuntosDeTrabalhoFechados() => Assert.Contains("WorksetKind.UserWorkset", Leitura);

        /// <summary>A mensagem da exceção pode vir em inglês, e a do Core traz o nome do vínculo, que o log não leva.</summary>
        [Fact]
        public void AMensagemDaExcecaoDoElementoVaiSoParaOLog()
        {
            Assert.Contains("não lido. {SeForObstaculo}\");", Leitura); // com o fecho: nada vem depois
            Assert.Contains("motivo.Replace($\" ({origem.Nome})\", \"\")", Leitura);
        }

        /// <summary>O Revit não avisa a sessão do vínculo recarregado ou descarregado: Inserir compara as fontes com as do pedido.
        /// A leitura só vira a do pedido depois de a janela aceitar: antes, a que parou por falta do pé-direito valeria para o
        /// resultado antigo, e Inserir passaria.</summary>
        [Fact]
        public void InserirPerguntaSeOModeloAindaEODoPedido()
        {
            Assert.Matches(@"_saidas\.Clear\(\);\s+_doPedido = _leitura;\s+return \(pedido,", Leitura);
            Assert.Single(Regex.Matches(Leitura, Regex.Escape("_doPedido = _leitura;")).Cast<Match>());
            Assert.Contains("MesmasFontes(FontesDoModelo.Ler(_doc, Planta), _leitura.Fontes)", Leitura);
            Assert.Contains("if (_pedidos.AindaVale()) return true;", Leitura);
        }

        /// <summary>A leitura só avisa do que chega a ela, e a busca filtra por esta tabela.</summary>
        [Theory]
        [InlineData("OST_Roofs")]
        [InlineData("OST_EdgeSlab")]
        [InlineData("OST_Mass")]
        public void TelhadoBordaDeLajeEMassaChegamALeitura(string categoria)
        {
            Type elemento = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts.ElementoDoModelo", true);
            var tabela = (IDictionary)elemento.GetField("TipoPelaCategoria", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            object chave = tabela.Keys.Cast<object>().Single(c => c.ToString() == categoria);
            Assert.Equal("Telhado", tabela[chave].ToString());
        }
    }
}
