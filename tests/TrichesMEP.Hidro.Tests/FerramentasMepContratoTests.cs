using System;
using System.Collections.Generic;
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

        [Fact]
        public void SondaDeIntegracaoEncontraOsMembrosQueChamaPorReflexao()
        {
            const string mep = "TrichesMEP.Hidro.Revit.FerramentasMep.";
            const BindingFlags estatico = BindingFlags.NonPublic | BindingFlags.Static;
            Assembly plugin = Repositorio.Produto("TrichesMEP.Hidro");
            Assembly core = Repositorio.Produto("TrichesMEP.Hidro.Core");
            Assembly revit = Repositorio.Produto("RevitAPI");
            Type elemento = revit.GetType("Autodesk.Revit.DB.Element", true);
            Type elementId = revit.GetType("Autodesk.Revit.DB.ElementId", true);
            Type documento = revit.GetType("Autodesk.Revit.DB.Document", true);
            Type erros = plugin.GetType("TrichesMEP.Hidro.Revit.ErrosMontagem", true);

            MethodInfo ler = plugin.GetType(mep + "ConectoresRevit", true).GetMethod("Ler", estatico);
            Assert.NotNull(ler);
            Assert.Equal(new[] { elemento }, ler.GetParameters().Select(p => p.ParameterType).ToArray());
            Assert.True(ler.ReturnType.IsGenericType);
            Assert.Equal(core, ler.ReturnType.GetGenericArguments().Single().Assembly);

            MethodInfo transacao = plugin.GetType(mep + "OperacoesMep", true).GetMethod("EmTransacao", estatico);
            Assert.NotNull(transacao);
            Assert.Equal(new[] { documento, typeof(string), typeof(Action), erros },
                transacao.GetParameters().Select(p => p.ParameterType).ToArray());

            MethodInfo conectar = plugin.GetType(mep + "FluxoConectar", true).GetMethod("ExecutarElementos", estatico);
            Assert.NotNull(conectar);
            Assert.Equal(elementId, conectar.ReturnType);
            Type operacao = plugin.GetType(mep + "OperacaoDeConexao", true);
            Type acompanhantes = typeof(ICollection<>).MakeGenericType(elementId);
            Assert.Equal(new[] { documento, elemento, elemento, acompanhantes, operacao },
                conectar.GetParameters().Select(p => p.ParameterType).ToArray());
            Assert.True(operacao.IsEnum);
            Assert.True(Enum.IsDefined(operacao, "Conectar"));
            Assert.True(Enum.IsDefined(operacao, "ConectarAlinhar"));
        }

        [Fact]
        public void SoOConectarAsCadeiasEOAlinhar3DLevamOErroDoRevitAoDialogoNativo()
        {
            // Os outros usos de ErrosMontagem / OperacoesMep.EmTransacao seguem revertendo sozinhos.
            string pasta = Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro");
            string[] usos = Directory.EnumerateFiles(pasta, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains("\\bin\\") && !f.Contains("\\obj\\"))
                .SelectMany(arquivo => Regex.Matches(File.ReadAllText(arquivo), @"new\s+ErrosMontagem\(([^)]+)\)").Cast<Match>()
                    .Select(m => Path.GetFileName(arquivo) + ": " + m.Groups[1].Value.Trim()))
                .ToArray();
            Assert.Equal(new[] { "FluxoConectar.cs: dialogoDoRevit: mangueira == null", "FluxoConectar.cs: dialogoDoRevit: true" }, usos);
            Assert.Contains("ErrosMontagem(bool dialogoDoRevit = false)", File.ReadAllText(Path.Combine(pasta, "Revit", "ErrosMontagem.cs")));
        }

        [Fact]
        public void ApararNaoGiraORamalETeEndireitaAteOAnguloDaPeca()
        {
            // O Core aceita girar ou não; quem escolhe é a camada Revit, que só a bancada exercita (E97 a E111).
            string pasta = Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "FerramentasMep");
            Assert.DoesNotContain("anguloAlvoGraus", File.ReadAllText(Path.Combine(pasta, "FluxoApararRamal.cs")));
            string te = File.ReadAllText(Path.Combine(pasta, "FluxoTe.cs"));
            Assert.Contains("alvo, temTomada ? tolerancia : 0)", te);
            Assert.Contains("giroMaximoGraus: tolerancia)", te);
        }

        [Fact]
        public void TeAceitaJuncaoDe22MeioTambemComQualquerAngulo()
        {
            string te = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "FerramentasMep", "FluxoTe.cs"));
            Assert.Contains("(!especificos || ajustes.GetSpecificFittingAngleStatus(22.5))", te);
            Assert.DoesNotContain("especificos && ajustes.GetSpecificFittingAngleStatus(22.5)", te);
            Assert.Contains("Math.Abs(medido - 22.5) <= tolerancia", te);
            Assert.Contains("CatalogoJuncaoPrevia.NoReferencial(f, dn, dnRamal, 22.5) != null", te);
        }

        [Fact]
        public void ApararDaAoCotoveloABocaDoRamalAntesDaPrincipal()
        {
            // No plano horizontal o Revit normaliza a peça. No vertical, a ordem das bocas decide de que lado nascem a bolsa e a luva da família.
            string aparar = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "FerramentasMep", "FluxoApararRamal.cs"));
            Assert.Contains("NewElbowFitting(derivado.Boca, tronco.Boca)", aparar);
        }

        [Fact]
        public void TuboVistoDeTopoMantemAParteVoltadaParaQuemOlha()
        {
            // O Core recebe o ponto já escolhido, e a escolha em planta só a bancada exercita (E140 a E149 e E157).
            string selecao = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "FerramentasMep", "SelecaoMep.cs"));
            Assert.Contains("projetado.GetLength() <= d.GetLength() * Math.Sin(Math.PI / 180)", selecao);
            Assert.Contains("(eixo.GetEndPoint(1) - eixo.GetEndPoint(0)).DotProduct(ui.ActiveView.ViewDirection)", selecao);
            Assert.Contains("NoEixo(eixo, paraOObservador > 0 ? 1 : 0)", selecao);
        }

        [Fact]
        public void FolgaDaPontaNaoPassaDeUmQuartoDoTuboCurto()
        {
            // Com a folga inteira, de 2 mm, o clique mudava de lado em tubo com menos de 4 mm e saía da curva com menos de 2 mm.
            string selecao = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "FerramentasMep", "SelecaoMep.cs"));
            Assert.Contains("Math.Min(0.25, 2 * TracadoRamal.ToleranciaDeLigacaoMm / Medida.MmPorPe / eixo.Length)", selecao);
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
