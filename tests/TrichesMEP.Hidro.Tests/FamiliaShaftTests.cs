using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O plugin lê e grava os parâmetros da família pelo GUID. Dois GUIDs trocados só apareceriam dentro do Revit, com
    /// a largura no lugar da profundidade.</summary>
    public sealed class FamiliaShaftTests
    {
        [Fact]
        public void AEspecificacaoDaFamiliaTemOsGuidsONomeEAsSituacoesDoPlugin()
        {
            JObject especificacao = JObject.Parse(File.ReadAllText(
                Path.Combine(Repositorio.Raiz, "familias", "desenvolvimento", "especificacao.json")));
            JToken[] parametros = especificacao["parametros"].Where(p => (string)p["campo"] != null).ToArray();
            Assert.Equal(
                Campos().Where(c => c.FieldType == typeof(Guid)).Select(c => $"{c.Name} {c.GetValue(null)}").OrderBy(x => x),
                parametros.Select(p => $"{p["campo"]} {p["guid"]}").OrderBy(x => x));
            Assert.Equal(Constante("Nome"), (string)especificacao["familia"]);
            Assert.Equal(Path.GetFileName(Constante("Arquivo")), (string)especificacao["arquivo"]);
            Assert.Equal(Enum.GetNames(typeof(SituacaoDoShaft)),
                parametros.Single(p => (string)p["campo"] == "Situacao")["valoresAceitos"].Values<string>());
        }

        [Fact]
        public void ONomeEODoArquivoQueOEmpacotadorExige()
        {
            string arquivo = Constante("Arquivo");
            Assert.Contains($"'{arquivo}'", File.ReadAllText(Path.Combine(Repositorio.Raiz, "tools", "empacotar.ps1")));
        }

        private static string Constante(string nome) => (string)Campos().Single(c => c.Name == nome).GetRawConstantValue();

        private static FieldInfo[] Campos() => Repositorio.Produto("TrichesMEP.Hidro")
            .GetType("TrichesMEP.Hidro.Revit.Shafts.FamiliaShaft", true).GetFields(BindingFlags.Static | BindingFlags.NonPublic);
    }
}
