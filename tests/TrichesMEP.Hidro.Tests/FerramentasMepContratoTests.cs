using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>Os itens de Ferramentas MEP e Criar Junções abrem comandos pelo nome escrito em faixa.json: o Loader cria a classe
    /// por esse nome em TrichesMEP.Hidro.dll, e um nome sem classe só falharia ao clicar no item, dentro do Revit. O mesmo vale
    /// para a medição das mangueiras, que o Loader (fixo, um só para todas as versões) liga por reflexão e desliga por uma chave
    /// do AppDomain.</summary>
    public sealed class FerramentasMepContratoTests
    {
        private const string Espaco = "TrichesMEP.Hidro.Comandos.FerramentasMep";
        private const string Servico = "TrichesMEP.Hidro.Revit.FerramentasMep.ServicoMangueiras";

        [Fact]
        public void CadaItemDasListasTemClasseDeComandoNoPlugin()
        {
            string faixa = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "faixa.json"));
            string[] classes = Regex.Matches(faixa, @"""comando""\s*:\s*""" + Regex.Escape(Espaco) + @"\.([^""]+)""")
                .Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToArray();
            Assert.Equal(27, classes.Length);
            Assert.DoesNotContain("EmBreve", classes);

            var plugin = Repositorio.Produto("TrichesMEP.Hidro");
            string[] semClasse = classes.Where(nome => !EhComando(plugin.GetType(Espaco + "." + nome, false))).ToArray();
            Assert.True(semClasse.Length == 0, "faixa.json cita comandos de " + Espaco + " que não são classes públicas de comando, " +
                "com construtor sem parâmetros, em TrichesMEP.Hidro.dll:\n" + string.Join("\n", semClasse));
        }

        [Fact]
        public void ServicoDasMangueirasTemOIniciarQueOLoaderChama()
        {
            // A mesma busca de App.SincronizarServico, no Loader.
            Type addInId = Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.AddInId", true);
            MethodInfo iniciar = Repositorio.Produto("TrichesMEP.Hidro").GetType(Servico, false)?.GetMethod("Iniciar", new[] { addInId });
            Assert.True(iniciar != null && iniciar.IsStatic, "O Loader liga a medição das mangueiras chamando " + Servico
                + ".Iniciar(AddInId), público e estático, por reflexão. Sem ele a mangueira fica sem medição no Revit, sem erro.");
        }

        [Fact]
        public void LoaderEServicoDasMangueirasUsamAMesmaChaveDoEncerrar()
        {
            Assert.Equal(ChaveDoEncerrar("TrichesMEP.Hidro.Loader", "TrichesMEP.Hidro.Loader.App"), ChaveDoEncerrar("TrichesMEP.Hidro", Servico));
        }

        private static bool EhComando(Type tipo) => tipo != null && tipo.IsPublic && !tipo.IsAbstract
            && tipo.GetConstructor(Type.EmptyTypes) != null
            && tipo.GetInterfaces().Any(i => i.FullName == "Autodesk.Revit.UI.IExternalCommand");

        private static string ChaveDoEncerrar(string assembly, string tipo)
        {
            FieldInfo campo = Repositorio.Produto(assembly).GetType(tipo, true).GetField("Encerramento", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.True(campo != null && campo.IsLiteral, tipo + " não tem mais a constante Encerramento, a chave do Encerrar no AppDomain.");
            return (string)campo.GetRawConstantValue();
        }
    }
}
