using System;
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
        private const BindingFlags Interno = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        [Fact]
        public void SondaEncontraALeitura()
        {
            Assert.Equal(new[] { "Document", "View" }, Parametros("FontesDoModelo").Select(tipo => tipo.Name));

            Type[] doColetor = Parametros("ColetorDoPavimento");
            Assert.Equal(new[] { "IReadOnlyList`1", "Level", "Level" }, doColetor.Take(3).Select(tipo => tipo.Name));
            Assert.Equal(new[] { typeof(Action<string>), typeof(CancellationToken) }, doColetor.Skip(3));
            Type par = doColetor[0].GetGenericArguments().Single();
            Assert.Equal(typeof(ValueTuple<,>), par.GetGenericTypeDefinition());
            Assert.Equal(new[] { "FonteDoModelo", nameof(PapelDaFonte) }, par.GetGenericArguments().Select(tipo => tipo.Name));

            Assert.Equal(typeof(PavimentoLido), DaLeitura("Pavimento"));
            Assert.Equal(typeof(IReadOnlyList<RegiaoEmPlanta>), DaLeitura("Vagas"));
            Assert.Equal(typeof(IReadOnlyList<string>), DaLeitura("Pendencias"));
            Assert.Equal(typeof(IReadOnlyList<string>), DaLeitura("Avisos"));
        }

        private static Type[] Parametros(string classe)
        {
            MethodInfo ler = Tipo(classe).GetMethod("Ler", Interno);
            Assert.True(ler != null, classe + ".Ler não existe mais: a sonda o chama pelo nome.");
            return ler.GetParameters().Select(parametro => parametro.ParameterType).ToArray();
        }

        private static Type DaLeitura(string propriedade) =>
            Tipo("LeituraDoPavimento").GetProperty(propriedade, Interno)?.PropertyType;

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
    }
}
