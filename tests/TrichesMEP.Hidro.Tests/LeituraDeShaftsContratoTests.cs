using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O que a leitura do pavimento pergunta ao Revit. Sem ele aberto não há elemento para ler: confere o código-fonte e a
    /// tabela das categorias.</summary>
    public sealed class LeituraDeShaftsContratoTests
    {
        private const BindingFlags Interno = BindingFlags.Static | BindingFlags.NonPublic;

        private static readonly string Leitura = string.Concat(Directory.GetFiles(
            Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "Shafts"), "*.cs").Select(File.ReadAllText));

        /// <summary>Uma passada por fonte serve a todos: ler a torre de 15 pavimentos um a um percorreria cada vínculo 15 vezes.</summary>
        [Fact]
        public void LeitorRecebeVariosPavimentos()
        {
            MethodInfo ler = Tipo("ColetorDoPavimento").GetMethod("Ler", Interno);
            Type[] recebe = ler.GetParameters().Select(p => p.ParameterType).ToArray();

            Assert.Equal(4, recebe.Length);
            Assert.All(recebe.Take(2), lista => Assert.Equal(typeof(IReadOnlyList<>), lista.GetGenericTypeDefinition()));
            Assert.Equal(new[] { "FonteDoModelo", nameof(PapelDaFonte) }, DoPar(recebe[0]));
            Assert.Equal(new[] { "Level", "Level" }, DoPar(recebe[1]));
            Assert.Equal(new[] { typeof(Action<string>), typeof(CancellationToken) }, recebe.Skip(2));
            Assert.Equal(Tipo("LeituraDosPavimentos"), ler.ReturnType);

            IEnumerable<string> DoPar(Type lista) =>
                lista.GetGenericArguments().Single().GetGenericArguments().Select(tipo => tipo.Name);
        }

        /// <summary>Na estrutura, o modelo genérico é obstáculo com qualquer nome, e a louça não tem o que fazer lá.</summary>
        [Fact]
        public void CategoriasDePecaSaoLidas()
        {
            string[] dePeca =
            {
                "OST_PlumbingFixtures", "OST_GenericModel", "OST_Furniture", "OST_FurnitureSystems", "OST_Casework",
                "OST_SpecialityEquipment", "OST_MechanicalEquipment",
            };
            string[] daAnalise = Nomes(((IDictionary)Campo("TipoPelaCategoria")).Keys);

            Assert.Equal(dePeca, Nomes((IEnumerable)Campo("CategoriasDePeca")));
            Assert.Equal(daAnalise, Buscadas(PapelDaFonte.Est));
            foreach (PapelDaFonte papel in new[] { PapelDaFonte.Arq, PapelDaFonte.ArqEEst })
                Assert.Equal(daAnalise.Union(dePeca), Buscadas(papel));
            Assert.Contains("new ElementMulticategoryFilter(ElementoDoModelo.Categorias(papel))", Leitura);

            string[] Buscadas(PapelDaFonte papel) => Nomes((IEnumerable)Tipo("ElementoDoModelo").GetMethod("Categorias", Interno)
                .Invoke(null, new object[] { papel }));
            string[] Nomes(IEnumerable categorias) => categorias.Cast<object>().Select(categoria => categoria.ToString()).ToArray();
        }

        /// <summary>A peça não é obstáculo da rota nem entra nas alturas: sem geometria, ela não deixa o resultado por conferir. A parede
        /// cortina tem o corpo nos painéis, e não falta nada nela.</summary>
        [Fact]
        public void PecaSemGeometriaSaiEmAviso() => Assert.Matches(@"if \(!lida && !ElementoDoModelo\.PodeNaoTerCorpo\(elemento\)\)\s+" +
            @"Avisos\.Somar\(\$""\{origem\.Nome\}: peças sem geometria, não lidas"", elemento\.Id, _tocados\);", Leitura);

        /// <summary>A caixa da parede cortina em diagonal cobriria a sala: nem o vidro de box vira peça por ela.</summary>
        [Fact]
        public void ACaixaNaoEntraNoLugarDoCorpoQuePodeFaltar()
        {
            string[] comandos = Leitura.Split(';').Where(comando => comando.Contains("PrismaDoElemento.PelaCaixa(")).ToArray();

            Assert.NotEmpty(comandos);
            Assert.All(comandos, comando => Assert.Contains("ElementoDoModelo.PodeNaoTerCorpo(elemento)", comando));
        }

        /// <summary>A nota sem os pavimentos do elemento vale para todos, e a análise de dois mostraria as da torre inteira.</summary>
        [Fact]
        public void NotaDeElementoDizQuePavimentosEleToca()
        {
            string[] notas = Regex.Matches(Leitura, @"\b(?:Pendencias|Avisos)\.Somar\(.*?\);", RegexOptions.Singleline).Cast<Match>()
                .Select(m => m.Value).Where(nota => nota.Contains("elemento.Id")).ToArray();

            Assert.NotEmpty(notas);
            Assert.All(notas, nota => Assert.EndsWith(", _tocados);", nota));
        }

        /// <summary>Depois de <c>Prismas</c>, cada camada já teria uma referência, e o reboco seria uma parede fina solta.</summary>
        [Fact]
        public void LeitorJuntaAsCamadasDaParede()
        {
            string lerCorpo = Regex.Match(Leitura, @"private void LerCorpo\(.*?\r?\n        \}", RegexOptions.Singleline).Value;

            Assert.Matches(@"(?s)if \(tipo == TipoLido\.Parede\) blocos = PrismaDoElemento\.JuntarCamadas\(blocos\);.*\bPrismas\(", lerCorpo);
            Assert.Single(Regex.Matches(Leitura, @"\bJuntarCamadas\(blocos\)").Cast<Match>());
            Assert.Contains("CamadasDaParede.Juntar(", Leitura);
        }

        /// <summary>O log sai da máquina do usuário quando ele pede ajuda.</summary>
        [Fact]
        public void LogDaLeituraContaSemDizerNomes()
        {
            string linha = Regex.Match(Leitura, @"Log\.Info\(\$""Analisar Shafts: leitura de .*? avisos\.""\);",
                RegexOptions.Singleline).Value;

            Assert.Contains("lidos.Count} pavimentos", linha);
            Assert.Contains("PorTipo(", linha);
            Assert.DoesNotMatch(@"\.Name\b|\bnomes\b|\.Nome\b", linha);
        }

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
            Assert.Contains("não lido. {SeForObstaculo}\", null, _tocados);", Leitura); // com o fecho: nada mais vai ao texto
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
            var tabela = (IDictionary)Campo("TipoPelaCategoria");
            object chave = tabela.Keys.Cast<object>().Single(c => c.ToString() == categoria);
            Assert.Equal("Telhado", tabela[chave].ToString());
        }

        private static object Campo(string nome) => Tipo("ElementoDoModelo").GetField(nome, Interno).GetValue(null);

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
    }
}
