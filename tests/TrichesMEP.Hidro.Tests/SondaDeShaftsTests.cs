using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using Microsoft.CSharp;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>A sonda de tests\nativo\shafts chama a leitura e a inserção pelo nome: sem isto, uma mudança só apareceria no
    /// Revit. Cada envio precisa de autorização: o que dá para conferir sem ele é conferido aqui.</summary>
    public sealed class SondaDeShaftsTests
    {
        // Os mesmos da sonda: o membro que vira público continua servindo a ela.
        private const BindingFlags Estatico = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Instancia = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly XNamespace Xs = "http://www.w3.org/2001/XMLSchema";

        private static readonly string Pasta = Path.Combine(Repositorio.Raiz, "tests", "nativo", "shafts");
        private static readonly string PastaDoRevit = Path.GetDirectoryName(Assembly.Load("RevitAPI").Location);
        private static readonly Lazy<Type> Sonda = new Lazy<Type>(Compilar);

        [Fact]
        public void SondaEncontraALeitura()
        {
            MethodInfo listar = Metodo("FontesDoModelo", "Ler"), ler = Metodo("ColetorDoPavimento", "Ler");
            Assert.Equal(new[] { "Document", "View" }, listar.GetParameters().Select(p => p.ParameterType.Name));

            Type[] doColetor = ler.GetParameters().Select(p => p.ParameterType).ToArray();
            Assert.Equal(new[] { "IReadOnlyList`1", "IReadOnlyList`1" }, doColetor.Take(2).Select(tipo => tipo.Name));
            Assert.Equal(new[] { typeof(Action<string>), typeof(CancellationToken) }, doColetor.Skip(2));
            Type[] pares = doColetor.Take(2).Select(lista => lista.GetGenericArguments().Single()).ToArray();
            Assert.All(pares, par => Assert.Equal(typeof(ValueTuple<,>), par.GetGenericTypeDefinition()));
            Assert.Equal(new[] { "FonteDoModelo", nameof(PapelDaFonte), "Level", "Level" },
                pares.SelectMany(par => par.GetGenericArguments()).Select(tipo => tipo.Name));

            // A sonda percorre as fontes, põe cada uma num par e abre a leitura pelas propriedades dela e de cada pavimento.
            Assert.True(typeof(IEnumerable).IsAssignableFrom(listar.ReturnType));
            Assert.Equal("FonteDoModelo", listar.ReturnType.GetGenericArguments().Single().Name);
            Assert.Equal(Tipo("LeituraDosPavimentos"), ler.ReturnType);
            Assert.Equal(typeof(IReadOnlyList<>).MakeGenericType(Tipo("LeituraDoPavimento")),
                Propriedade("LeituraDosPavimentos", "Pavimentos"));
            Assert.Equal(typeof(IReadOnlyList<string>), Propriedade("LeituraDosPavimentos", "Pendencias"));
            Assert.Equal(typeof(IReadOnlyList<string>), Propriedade("LeituraDosPavimentos", "Avisos"));
            Assert.Equal(typeof(PavimentoLido), Propriedade("LeituraDoPavimento", "Pavimento"));
            Assert.Equal(typeof(IReadOnlyList<RegiaoEmPlanta>), Propriedade("LeituraDoPavimento", "Vagas"));
            Assert.Equal(typeof(IReadOnlyList<PecaLida>), Propriedade("LeituraDoPavimento", "Pecas"));
            Assert.Equal(typeof(IReadOnlyList<string>), Propriedade("LeituraDoPavimento", "Paineis"));

            // Monta também a sessão, com os níveis da análise, os lidos, as fontes e a leitura, e pede outros níveis a ela.
            Type nivel = pares[1].GetGenericArguments()[0], sessao = Tipo("LeituraDaSessao");
            Type daAnalise = typeof(ValueTuple<,,>).MakeGenericType(nivel, nivel, nivel);
            Assert.NotNull(sessao.GetConstructor(Instancia, null, new[] { daAnalise, doColetor[1], doColetor[0], ler.ReturnType }, null));
            Assert.Equal(sessao, sessao.GetMethod("Para", Instancia, null, new[] { daAnalise }, null)?.ReturnType);
            Assert.Equal(Tipo("LeituraDoPavimento"), Propriedade("LeituraDaSessao", "DoAnalisado"));
            Assert.Equal(Tipo("LeituraDoPavimento"), Propriedade("LeituraDaSessao", "DoAbaixo"));
            Assert.Equal(typeof(IReadOnlyList<string>), Propriedade("LeituraDaSessao", "Pendencias"));
            Assert.NotNull(Sonda.Value); // compila
        }

        [Fact]
        public void SondaEncontraAInsercaoEOsParametrosDaFamilia()
        {
            MethodInfo inserir = Metodo("InsercaoDeShafts", "Inserir");
            Type[] pedidos = inserir.GetParameters().Select(p => p.ParameterType).ToArray();
            Assert.Equal(new[] { "Document", "Level", "ElementId" }, pedidos.Take(3).Select(tipo => tipo.Name));
            Assert.Equal(new[] { typeof(IReadOnlyList<LocalAnalisado>), typeof(IReadOnlyList<PrumadaDeEntrada>), typeof(ResultadoDaAnalise),
                typeof(IdentidadeDoShaft) }, pedidos.Skip(3));
            Assert.Equal(typeof(IReadOnlyList<>), inserir.ReturnType.GetGenericTypeDefinition());
            Assert.Equal("ElementId", inserir.ReturnType.GetGenericArguments().Single().Name);

            MethodInfo existentes = Metodo("FamiliaShaft", "Existentes");
            Assert.Equal(pedidos.Take(2), existentes.GetParameters().Select(p => p.ParameterType));
            Assert.Equal(typeof(IReadOnlyList<ShaftExistente>), existentes.ReturnType);
            string sonda = File.ReadAllText(Path.Combine(Pasta, "Insercao.cs"));
            Assert.Contains($".GetMethod(\"{existentes.Name}\", Estatico)", sonda);
            Assert.Contains("inserir.Invoke(null, new object[] { doc, nivel, fase, locais, prumadas, resultado, null })", sonda);
            Assert.Contains($"\"{Constante("InsercaoDeShafts", "Grupo")}\"", sonda);
            string[] textos = { "Nome", "Arquivo" };
            Assert.All(textos, nome => Assert.NotEmpty(Constante("FamiliaShaft", nome)));
            // Os dez que a sonda lê de volta e o que ela procura pelo nome: o que entrar, sair ou mudar de nome aqui muda lá também.
            string[] parametros = Tipo("FamiliaShaft").GetFields(Estatico).Where(campo => campo.FieldType == typeof(Guid))
                .Select(campo => campo.Name).ToArray();
            Assert.Equal(10, parametros.Length);
            Assert.All(parametros.Concat(textos).Concat(new[] { inserir.DeclaringType.Name, inserir.Name, Tipo("FamiliaShaft").Name }),
                nome => Assert.Contains($"\"{nome}\"", sonda));
            Assert.Contains("A largura do shaft é menor que a tolerância do Revit.", sonda);
        }

        /// <summary>O recibo é lido com a tabela do LEIA-ME ao lado.</summary>
        [Fact]
        public void CadaCasoDaSondaEstaNoLeiaMe()
        {
            Assert.Equal(Citados("LEIA-ME.md", @"^\| `([a-z-]+)` \|").OrderBy(caso => caso),
                Citados("TaskCommand.cs", @"(?:\{ |Ensaiar\()""([a-z-]+)"", \w+").OrderBy(caso => caso));
        }

        [Fact]
        public void SondaLeOsArquivosQueOScriptGrava()
        {
            string[] arquivos = { "fase.txt", "pasta.txt" };
            Assert.Equal(arquivos, Citados("TaskCommand.cs", @"Combine\(root, ""(\w+\.txt)""\)"));
            Assert.Equal(arquivos, Citados("rodar.ps1", @"Join-Path \$execucao '(\w+\.txt)'"));
        }

        /// <summary>Por estes trechos a sonda reconhece cada nota da leitura.</summary>
        [Theory]
        [InlineData("conjuntos de trabalho fechados, ")]
        [InlineData("paredes que não dizem se são estruturais, lidas como leves")]
        [InlineData("a análise não lê telhado, borda de laje nem massa")]
        public void NotaQueASondaProcuraSaiDaLeitura(string trecho)
        {
            Assert.Contains(trecho, string.Concat(Directory.GetFiles(Pasta, "*.cs").Select(File.ReadAllText)));
            Assert.Contains(trecho, RegrasDaLeitura.NaoLido(PapelDaFonte.Est, TipoLido.Telhado) + File.ReadAllText(
                Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "Shafts", "LeitorDoPavimento.cs")));
        }

        /// <summary>Um IFC quebrado gastaria o envio. Os campos de cada entidade são os do esquema do IFC 2x3 que vem com o Revit.
        /// </summary>
        [Theory]
        [InlineData("IfcDoLoadBearing")]
        [InlineData("IfcDasClasses")]
        [InlineData("IfcDasPecas")]
        [InlineData("IfcDasCamadas")]
        public void IfcDaSondaSegueOEsquema(string arquivo)
        {
            IReadOnlyDictionary<string, (string Entidade, string[] Campos)> linhas = LinhasDoIfc(arquivo);
            XElement esquema = XElement.Load(Path.Combine(PastaDoRevit, "IFC", "IFC2X3_TC1.xsd"));
            var identificadores = new List<string>();
            foreach (var iguais in linhas.Values.GroupBy(linha => linha.Entidade, linha => linha.Campos))
            {
                List<string> doEsquema = CamposDoEsquema(esquema, iguais.Key).Distinct().ToList();
                Assert.All(iguais, campos => Assert.Equal(doEsquema.Count, campos.Length));
                if (doEsquema[0] == "GlobalId") identificadores.AddRange(iguais.Select(campos => campos[0]));
            }
            Assert.All(linhas.Values.SelectMany(linha => linha.Campos),
                campo => Assert.All(Regex.Matches(campo, @"#\d+").Cast<Match>(), citada => Assert.Contains(citada.Value, linhas.Keys)));
            Assert.All(identificadores, id => Assert.Matches("^'[0-3][0-9A-Za-z_$]{21}'$", id));
            Assert.Equal(identificadores.Count, identificadores.Distinct().Count());
        }

        /// <summary>O nome da peça traz o que a instância e o tipo dela declaram: T, F ou - (nada). Com um valor no lugar do outro,
        /// a sonda culparia a leitura.</summary>
        [Theory]
        [InlineData("IFCSLAB", "laje", "'Pset_SlabCommon'")]
        [InlineData("IFCWALL", "parede", "'Pset_WallCommon'")]
        public void CadaPecaDoIfcDeclaraOLoadBearingQueONomeDiz(string classe, string nome, string conjunto)
        {
            IReadOnlyDictionary<string, (string Entidade, string[] Campos)> linhas = LinhasDoIfc("IfcDoLoadBearing");
            // A relação cita a peça no quinto campo e, no sexto, o que vale para ela.
            string Ligado(string peca, string relacao) => linhas.Values
                .SingleOrDefault(linha => linha.Entidade == relacao && linha.Campos[4] == $"({peca})").Campos?[5];
            string Declarado(string noConjunto)
            {
                if (noConjunto == null) return "-";
                Assert.Equal(conjunto, linhas[noConjunto].Campos[2]);
                string[] propriedade = linhas[linhas[noConjunto].Campos[4].Trim('(', ')')].Campos;
                Assert.Equal("'LoadBearing'", propriedade[0]);
                return Regex.Match(propriedade[2], @"^IFCBOOLEAN\(\.([TF])\.\)$").Groups[1].Value;
            }

            var declarados = new List<string>();
            foreach (var peca in linhas.Where(par => par.Value.Entidade == classe))
            {
                string tipo = Ligado(peca.Key, "IFCRELDEFINESBYTYPE");
                if (tipo != null) Assert.Equal(classe + "TYPE", linhas[tipo].Entidade);
                declarados.Add(Declarado(Ligado(peca.Key, "IFCRELDEFINESBYPROPERTIES")) + "/" +
                    Declarado(tipo == null ? null : linhas[tipo].Campos[5].Trim('(', ')')));
                Assert.Equal($"'{nome} {declarados.Last()}'", peca.Value.Campos[2]);
            }
            Assert.Equal(new[] { "-/-", "-/F", "-/T", "F/-", "F/T", "T/-", "T/F" },
                declarados.OrderBy(declarado => declarado, StringComparer.Ordinal));
        }

        [Fact]
        public void CadaCamadaDoIfcTrazOsDoisLadosDaPortaEAVerga()
        {
            var linhas = LinhasDoIfc("IfcDasCamadas");
            var camadas = linhas.Values.Where(l => l.Entidade == "IFCBUILDINGELEMENTPART").ToList();
            Assert.Equal(3, camadas.Count);
            foreach (var camada in camadas)
            {
                var forma = linhas[camada.Campos[6]];
                var corpo = linhas[forma.Campos[2].Trim('(', ')')];
                string[] solidos = corpo.Campos[3].Trim('(', ')').Split(',');
                Assert.Equal(3, solidos.Length);
                Assert.All(solidos, id => Assert.Equal("IFCEXTRUDEDAREASOLID", linhas[id].Entidade));
            }
        }

        /// <summary>O caso ifc-classes prova que a categoria basta. Com um LoadBearing na laje de fundação, ele passaria sem essa
        /// regra.</summary>
        [Fact]
        public void NadaNoIfcDizQueALajeDeFundacaoEhEstruturalAlemDoBaseslab()
        {
            IReadOnlyDictionary<string, (string Entidade, string[] Campos)> linhas = LinhasDoIfc("IfcDasClasses");
            var laje = Assert.Single(linhas.Values, linha => linha.Campos.Contains("'laje de fundacao'"));
            Assert.Equal("IFCSLAB", laje.Entidade);
            Assert.Equal(".BASESLAB.", laje.Campos.Last());
            Assert.DoesNotContain(linhas.Values, linha => linha.Campos.Contains("'LoadBearing'"));
        }

        /// <summary>Como o rodar.ps1: o compilador do .NET Framework, que só conhece o C# 5, e o Core do build.</summary>
        private static Type Compilar()
        {
            var opcoes = new CompilerParameters(new[]
            {
                "System.dll", "System.Core.dll", "System.Web.Extensions.dll", typeof(PavimentoLido).Assembly.Location,
                Path.Combine(PastaDoRevit, "RevitAPI.dll"), Path.Combine(PastaDoRevit, "RevitAPIUI.dll")
            }) { GenerateInMemory = true, CompilerOptions = "/platform:x64 /warnaserror+ /codepage:65001" };
            using (var compilador = new CSharpCodeProvider())
            {
                CompilerResults resultado = compilador.CompileAssemblyFromFile(opcoes, Directory.GetFiles(Pasta, "*.cs"));
                Assert.True(resultado.Errors.Count == 0, string.Join("\n", resultado.Errors.Cast<CompilerError>()));
                return resultado.CompiledAssembly.GetType("Ensaio", true);
            }
        }

        /// <summary>As linhas do arquivo que a sonda grava, pela referência (<c>#12</c>). Nenhum texto dele tem vírgula nem
        /// parêntese.</summary>
        private static IReadOnlyDictionary<string, (string Entidade, string[] Campos)> LinhasDoIfc(string metodo)
        {
            MethodInfo escrever = Sonda.Value.GetMethod(metodo, Estatico);
            Assert.True(escrever != null, $"A sonda não tem {metodo}.");
            return Regex.Matches((string)escrever.Invoke(null, null), @"^(#\d+)=([A-Z0-9]+)\((.*)\);\r?$", RegexOptions.Multiline)
                .Cast<Match>().ToDictionary(m => m.Groups[1].Value, m => (m.Groups[2].Value, Regex.Matches(m.Groups[3].Value,
                    @"(?:[^,()]|\([^()]*\))+").Cast<Match>().Select(campo => campo.Value).ToArray()));
        }

        /// <summary>O primeiro grupo do padrão em cada lugar do arquivo da sonda em que ele aparece.</summary>
        private static IReadOnlyList<string> Citados(string arquivo, string padrao) =>
            Regex.Matches(File.ReadAllText(Path.Combine(Pasta, arquivo)), padrao, RegexOptions.Multiline).Cast<Match>()
                .Select(m => m.Groups[1].Value).ToList();

        private static IEnumerable<string> CamposDoEsquema(XElement esquema, string entidade)
        {
            XElement tipo = esquema.Elements(Xs + "complexType")
                .Single(t => entidade.Equals((string)t.Attribute("name"), StringComparison.OrdinalIgnoreCase));
            XElement heranca = tipo.Element(Xs + "complexContent").Elements().Single();
            string[] mae = ((string)heranca.Attribute("base")).Split(':'); // ex:Entity é a raiz de todas
            return (mae[0] == "ex" ? new string[0] : CamposDoEsquema(esquema, mae[1]))
                .Concat(heranca.Elements(Xs + "sequence").Elements(Xs + "element").Select(campo => (string)campo.Attribute("name")));
        }

        private static MethodInfo Metodo(string classe, string nome)
        {
            MethodInfo metodo = Tipo(classe).GetMethod(nome, Estatico);
            Assert.True(metodo != null, $"{classe}.{nome} não existe mais: a sonda o chama pelo nome.");
            return metodo;
        }

        private static string Constante(string classe, string nome) =>
            (string)Tipo(classe).GetField(nome, Estatico).GetRawConstantValue();

        private static Type Propriedade(string classe, string nome) => Tipo(classe).GetProperty(nome, Instancia)?.PropertyType;

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
    }
}
