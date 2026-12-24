using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>A sonda de tests\nativo\shafts chama a leitura pelo nome: sem isto, uma mudança só apareceria no Revit.
    /// </summary>
    public sealed class SondaDeShaftsTests
    {
        // Os mesmos da sonda: o membro que vira público continua servindo a ela.
        private const BindingFlags Estatico = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Instancia = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [Fact]
        public void SondaEncontraALeitura()
        {
            MethodInfo listar = Ler("FontesDoModelo"), ler = Ler("ColetorDoPavimento");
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

        private static MethodInfo Ler(string classe)
        {
            MethodInfo ler = Tipo(classe).GetMethod("Ler", Estatico);
            Assert.True(ler != null, classe + ".Ler não existe mais: a sonda o chama pelo nome.");
            return ler;
        }

        private static Type DaLeitura(string propriedade) =>
            Tipo("LeituraDoPavimento").GetProperty(propriedade, Instancia)?.PropertyType;

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
    }
}
