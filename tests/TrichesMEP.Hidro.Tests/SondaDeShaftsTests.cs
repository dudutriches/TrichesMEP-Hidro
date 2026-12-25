using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>A sonda de tests\nativo\shafts chama a leitura e a inserção pelo nome: sem isto, uma mudança só apareceria no
    /// Revit.</summary>
    public sealed class SondaDeShaftsTests
    {
        // Os mesmos da sonda: o membro que vira público continua servindo a ela.
        private const BindingFlags Estatico = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Instancia = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [Fact]
        public void SondaEncontraALeitura()
        {
            MethodInfo listar = Metodo("FontesDoModelo", "Ler"), ler = Metodo("ColetorDoPavimento", "Ler");
            Assert.Equal(new[] { "Document", "View" }, listar.GetParameters().Select(p => p.ParameterType.Name));

            Type[] doColetor = ler.GetParameters().Select(p => p.ParameterType).ToArray();
            Assert.Equal(new[] { "IReadOnlyList`1", "Level", "Level" }, doColetor.Take(3).Select(tipo => tipo.Name));
            Assert.Equal(new[] { typeof(Action<string>), typeof(CancellationToken) }, doColetor.Skip(3));
            Type par = doColetor[0].GetGenericArguments().Single();
            Assert.Equal(typeof(ValueTuple<,>), par.GetGenericTypeDefinition());
            Assert.Equal(new[] { "FonteDoModelo", nameof(PapelDaFonte) }, par.GetGenericArguments().Select(tipo => tipo.Name));

            // A sonda percorre as fontes, põe cada uma num par e abre a leitura pelas propriedades dela.
            Assert.True(typeof(IEnumerable).IsAssignableFrom(listar.ReturnType));
            Assert.Equal("FonteDoModelo", listar.ReturnType.GetGenericArguments().Single().Name);
            Assert.Equal(Tipo("LeituraDoPavimento"), ler.ReturnType);
            Assert.Equal(typeof(PavimentoLido), DaLeitura("Pavimento"));
            Assert.Equal(typeof(IReadOnlyList<RegiaoEmPlanta>), DaLeitura("Vagas"));
            Assert.Equal(typeof(IReadOnlyList<string>), DaLeitura("Pendencias"));
            Assert.Equal(typeof(IReadOnlyList<string>), DaLeitura("Avisos"));
        }

        [Fact]
        public void SondaEncontraAInsercaoEOsParametrosDaFamilia()
        {
            MethodInfo inserir = Metodo("InsercaoDeShafts", "Inserir");
            Type[] pedidos = inserir.GetParameters().Select(p => p.ParameterType).ToArray();
            Assert.Equal(new[] { "Document", "Level", "ElementId" }, pedidos.Take(3).Select(tipo => tipo.Name));
            Assert.Equal(new[] { typeof(IReadOnlyList<LocalAnalisado>), typeof(PedidoDeAnalise), typeof(ResultadoDaAnalise) },
                pedidos.Skip(3));
            Assert.Equal(typeof(IReadOnlyList<>), inserir.ReturnType.GetGenericTypeDefinition());
            Assert.Equal("ElementId", inserir.ReturnType.GetGenericArguments().Single().Name);

            string sonda = File.ReadAllText(Path.Combine(Repositorio.Raiz, "tests", "nativo", "shafts", "Insercao.cs"));
            Assert.Contains($"\"{Constante("InsercaoDeShafts", "Grupo")}\"", sonda);
            string[] textos = { "Nome", "Arquivo" };
            Assert.All(textos, nome => Assert.NotEmpty(Constante("FamiliaShaft", nome)));
            // Os dez que a sonda lê de volta e o que ela procura pelo nome: o que entrar, sair ou mudar de nome aqui muda lá também.
            string[] parametros = Tipo("FamiliaShaft").GetFields(Estatico).Where(campo => campo.FieldType == typeof(Guid))
                .Select(campo => campo.Name).ToArray();
            Assert.Equal(10, parametros.Length);
            Assert.All(parametros.Concat(textos).Concat(new[] { inserir.DeclaringType.Name, inserir.Name, Tipo("FamiliaShaft").Name }),
                nome => Assert.Contains($"\"{nome}\"", sonda));
            // Por este texto a sonda separa a recusa na gravação da falha ao refazer a geometria.
            Assert.Contains("\"não gravou\"", sonda);
            Assert.Contains("\"O Revit não gravou {", File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro",
                "Revit", "Shafts", "InsercaoDeShafts.cs")));
        }

        private static MethodInfo Metodo(string classe, string nome)
        {
            MethodInfo metodo = Tipo(classe).GetMethod(nome, Estatico);
            Assert.True(metodo != null, $"{classe}.{nome} não existe mais: a sonda o chama pelo nome.");
            return metodo;
        }

        private static string Constante(string classe, string nome) =>
            (string)Tipo(classe).GetField(nome, Estatico).GetRawConstantValue();

        private static Type DaLeitura(string propriedade) =>
            Tipo("LeituraDoPavimento").GetProperty(propriedade, Instancia)?.PropertyType;

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
    }
}
