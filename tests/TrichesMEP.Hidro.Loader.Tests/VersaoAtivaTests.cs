using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using TrichesMEP.Hidro.Loader;
using Xunit;

namespace TrichesMEP.Hidro.Loader.Tests
{
    // Mesma coleção do RegistroLoaderTests: os dois trocam RegistroLoader.PastaLogs (estático) e não podem rodar juntos.
    [Collection("RegistroLoader")]
    public sealed class VersaoAtivaTests : IDisposable
    {
        readonly PastaTemporaria temp = new PastaTemporaria();
        readonly List<string> carregados = new List<string>();
        readonly Dictionary<string, Assembly> falsos = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        readonly string pastaLogsOriginal = RegistroLoader.PastaLogs;

        public VersaoAtivaTests()
        {
            RegistroLoader.PastaLogs = Path.Combine(temp.Caminho, "logs");
        }

        public void Dispose()
        {
            RegistroLoader.PastaLogs = pastaLogsOriginal;
            temp.Dispose();
        }

        /// <summary>Assembly em memória com nome e versão de assembly escolhidos (identidade própria, sem arquivo).</summary>
        static Assembly Dinamico(string nome, string versao)
        {
            var identidade = new AssemblyName(nome) { Version = new Version(versao) };
            return AppDomain.CurrentDomain.DefineDynamicAssembly(identidade, AssemblyBuilderAccess.Run);
        }

        string Raiz
        {
            get { return temp.Caminho; }
        }

        VersaoAtiva Nova()
        {
            return new VersaoAtiva(Raiz, CarregadorFalso);
        }

        Assembly CarregadorFalso(string caminho)
        {
            carregados.Add(caminho);
            Assembly assembly;
            return falsos.TryGetValue(caminho, out assembly) ? assembly : typeof(VersaoAtivaTests).Assembly;
        }

        void Ativar(string conteudo)
        {
            File.WriteAllText(Path.Combine(Raiz, "current.txt"), conteudo);
        }

        string CriarVersao(string nome, bool comPrincipal = true, bool comCore = true)
        {
            var pasta = Path.Combine(Raiz, "versoes", nome);
            Directory.CreateDirectory(pasta);
            if (comPrincipal) File.WriteAllText(Path.Combine(pasta, "TrichesMEP.Hidro.dll"), "conteúdo irrelevante");
            if (comCore) File.WriteAllText(Path.Combine(pasta, "TrichesMEP.Hidro.Core.dll"), "conteúdo irrelevante");
            return pasta;
        }

        void DefinirFalsos(string pasta, Assembly core, Assembly principal)
        {
            falsos[Path.Combine(pasta, "TrichesMEP.Hidro.Core.dll")] = core;
            falsos[Path.Combine(pasta, "TrichesMEP.Hidro.dll")] = principal;
        }

        [Fact]
        public void Resolver_NaoResolveAssembliesDoTrichesMEPOriginal()
        {
            var pasta = CriarVersao("0.1.0_20261113");
            DefinirFalsos(pasta, Dinamico("TrichesMEP.Hidro.Core", "0.1.0.1"), Dinamico("TrichesMEP.Hidro", "0.1.0.1"));
            Ativar("0.1.0_20261113");
            var versao = Nova();
            versao.Carregar();

            Assert.Null(versao.Resolver(null, new ResolveEventArgs("TrichesMEP.Core, Version=0.1.0.1")));
            Assert.Null(versao.Resolver(null, new ResolveEventArgs("TrichesMEP, Version=0.1.0.1")));
        }

        [Fact]
        public void LerNome_SemCurrentTxt_LancaVersaoNaoEncontrada()
        {
            var ex = Assert.Throws<VersaoNaoEncontradaException>(() => Nova().LerNome());
            Assert.StartsWith("Versão ativa não encontrada: current.txt ausente", ex.Message);
        }

        [Fact]
        public void LerNome_CurrentTxtSoComEspacos_LancaVersaoNaoEncontrada()
        {
            Ativar("   \r\n");
            var ex = Assert.Throws<VersaoNaoEncontradaException>(() => Nova().LerNome());
            Assert.StartsWith("Versão ativa não encontrada: current.txt vazio", ex.Message);
        }

        [Fact]
        public void LerNome_ComEspacosEQuebraDeLinha_DevolveNomeAparado()
        {
            Ativar("  1.0.0_20261014 \r\n");
            Assert.Equal("1.0.0_20261014", Nova().LerNome());
        }

        [Fact]
        public void LerNome_ArquivoEmUtf16ComBom_DevolveNome()
        {
            // "1.0.0_20261014" > current.txt no PowerShell 5.1 grava UTF-16 com BOM.
            File.WriteAllText(Path.Combine(Raiz, "current.txt"), "1.0.0_20261014\r\n", Encoding.Unicode);
            Assert.Equal("1.0.0_20261014", Nova().LerNome());
        }

        [Fact]
        public void PastaDaVersao_PastaInexistente_LancaComONome()
        {
            var ex = Assert.Throws<VersaoNaoEncontradaException>(() => Nova().PastaDaVersao("1.0.0_20261014"));
            Assert.StartsWith("Versão ativa não encontrada: 1.0.0_20261014", ex.Message);
            Assert.Contains("não existe", ex.Message);
        }

        [Fact]
        public void PastaDaVersao_CopiaSemTrichesMEPHidroDll_Lanca()
        {
            CriarVersao("1.0.0_20261014", comPrincipal: false);
            var ex = Assert.Throws<VersaoNaoEncontradaException>(() => Nova().PastaDaVersao("1.0.0_20261014"));
            Assert.StartsWith("Versão ativa não encontrada: 1.0.0_20261014", ex.Message);
            Assert.Contains("falta TrichesMEP.Hidro.dll", ex.Message);
        }

        [Fact]
        public void PastaDaVersao_CopiaSemCoreDll_Lanca()
        {
            CriarVersao("1.0.0_20261014", comCore: false);
            var ex = Assert.Throws<VersaoNaoEncontradaException>(() => Nova().PastaDaVersao("1.0.0_20261014"));
            Assert.Contains("falta TrichesMEP.Hidro.Core.dll", ex.Message);
        }

        [Theory]
        [InlineData("..")]
        [InlineData("..\\fora")]
        [InlineData("a/b")]
        public void PastaDaVersao_NomeQueNaoEhPasta_Lanca(string nome)
        {
            var ex = Assert.Throws<VersaoNaoEncontradaException>(() => Nova().PastaDaVersao(nome));
            Assert.Contains("não é um nome de pasta válido", ex.Message);
        }

        [Fact]
        public void PastaDaVersao_VersaoCompleta_DevolveAPasta()
        {
            var pasta = CriarVersao("1.0.0_20261014");
            Assert.Equal(pasta, Nova().PastaDaVersao("1.0.0_20261014"));
        }

        [Fact]
        public void Carregar_SemCurrentTxt_LancaENaoCarregaNada()
        {
            var versao = Nova();
            Assert.Throws<VersaoNaoEncontradaException>(() => versao.Carregar());
            Assert.Empty(carregados);
            Assert.Null(versao.PastaCarregada);
        }

        [Fact]
        public void Carregar_CopiaPelaMetadeSemTrichesMEPHidroDll_LancaENaoCarregaNada()
        {
            CriarVersao("1.0.1_20261020", comPrincipal: false);
            Ativar("1.0.1_20261020");
            var ex = Assert.Throws<VersaoNaoEncontradaException>(() => Nova().Carregar());
            Assert.StartsWith("Versão ativa não encontrada: 1.0.1_20261020", ex.Message);
            Assert.Empty(carregados);
        }

        [Fact]
        public void Carregar_CarregaCoreAntesDoPrincipalEDevolveOPrincipal()
        {
            var pasta = CriarVersao("1.0.0_20261014");
            DefinirFalsos(pasta, typeof(object).Assembly, typeof(Uri).Assembly);
            Ativar("1.0.0_20261014");
            var versao = Nova();

            var assembly = versao.Carregar();

            Assert.Same(typeof(Uri).Assembly, assembly);
            Assert.Equal(new[] { Path.Combine(pasta, "TrichesMEP.Hidro.Core.dll"), Path.Combine(pasta, "TrichesMEP.Hidro.dll") }, carregados);
            Assert.Equal(pasta, versao.PastaCarregada);
            Assert.Equal("1.0.0_20261014", versao.NomeCarregado);
        }

        [Fact]
        public void Carregar_MesmaVersaoDuasVezes_UsaOCache()
        {
            CriarVersao("1.0.0_20261014");
            Ativar("1.0.0_20261014");
            var versao = Nova();

            var primeira = versao.Carregar();
            var segunda = versao.Carregar();

            Assert.Same(primeira, segunda);
            Assert.Equal(2, carregados.Count);
        }

        [Fact]
        public void Carregar_DepoisDeMudarCurrentTxt_CarregaANovaEVoltaParaAAntigaPeloCache()
        {
            var pastaA = CriarVersao("1.0.0_20261014");
            var pastaB = CriarVersao("1.0.1_20261020");
            DefinirFalsos(pastaA, typeof(object).Assembly, typeof(Uri).Assembly);
            DefinirFalsos(pastaB, typeof(Enumerable).Assembly, typeof(VersaoAtivaTests).Assembly);
            var versao = Nova();

            Ativar("1.0.0_20261014");
            Assert.Same(typeof(Uri).Assembly, versao.Carregar());

            Ativar("1.0.1_20261020");
            Assert.Same(typeof(VersaoAtivaTests).Assembly, versao.Carregar());
            Assert.Equal(4, carregados.Count);
            Assert.Equal(pastaB, versao.PastaCarregada);

            Ativar("1.0.0_20261014");
            Assert.Same(typeof(Uri).Assembly, versao.Carregar());
            Assert.Equal(4, carregados.Count);
            Assert.Equal(pastaA, versao.PastaCarregada);
        }

        [Fact]
        public void Carregar_VersaoNoCacheMasDllApagada_Lanca()
        {
            var pasta = CriarVersao("1.0.0_20261014");
            Ativar("1.0.0_20261014");
            var versao = Nova();
            versao.Carregar();

            File.Delete(Path.Combine(pasta, "TrichesMEP.Hidro.dll"));

            Assert.Throws<VersaoNaoEncontradaException>(() => versao.Carregar());
        }

        [Fact]
        public void Carregar_VersaoNoCacheMasPastaApagada_LancaComONome()
        {
            var pasta = CriarVersao("1.0.0_20261014");
            Ativar("1.0.0_20261014");
            var versao = Nova();
            versao.Carregar();

            Directory.Delete(pasta, true);

            var ex = Assert.Throws<VersaoNaoEncontradaException>(() => versao.Carregar());
            Assert.StartsWith("Versão ativa não encontrada: 1.0.0_20261014", ex.Message);
            Assert.Contains("não existe", ex.Message);
        }

        [Fact]
        public void Carregar_CarregadorPadrao_LePorBytesSemTravarOsArquivos()
        {
            var pasta = CriarVersao("1.0.0_20261014");
            var dllReal = typeof(VersaoAtiva).Assembly.Location;
            File.Copy(dllReal, Path.Combine(pasta, "TrichesMEP.Hidro.dll"), true);
            File.Copy(dllReal, Path.Combine(pasta, "TrichesMEP.Hidro.Core.dll"), true);
            Ativar("1.0.0_20261014");

            var assembly = new VersaoAtiva(Raiz).Carregar();

            Assert.Equal("TrichesMEP.Hidro.Loader", assembly.GetName().Name);
            Assert.Equal("", assembly.Location);
            File.Delete(Path.Combine(pasta, "TrichesMEP.Hidro.dll"));
            File.Delete(Path.Combine(pasta, "TrichesMEP.Hidro.Core.dll"));
            Assert.False(File.Exists(Path.Combine(pasta, "TrichesMEP.Hidro.dll")));
        }

        [Fact]
        public void Resolver_AntesDeCarregarQualquerVersao_DevolveNull()
        {
            var args = new ResolveEventArgs("TrichesMEP.Hidro.Core, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null");
            Assert.Null(Nova().Resolver(null, args));
        }

        [Fact]
        public void Resolver_TrichesMEPHidroCore_DevolveOCoreDaVersaoAtiva()
        {
            var pasta = CriarVersao("1.0.0_20261014");
            var core = Dinamico("TrichesMEP.Hidro.Core", "1.0.0.0");
            DefinirFalsos(pasta, core, typeof(Uri).Assembly);
            Ativar("1.0.0_20261014");
            var versao = Nova();
            versao.Carregar();

            var args = new ResolveEventArgs("TrichesMEP.Hidro.Core, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null");

            Assert.Same(core, versao.Resolver(null, args));
        }

        [Fact]
        public void Resolver_PedidoSemVersao_DevolveOCoreDoSolicitanteEDepoisODaVersaoAtiva()
        {
            var pastaA = CriarVersao("1.0.0_20261014");
            var pastaB = CriarVersao("1.0.1_20261020");
            var coreA = Dinamico("TrichesMEP.Hidro.Core", "1.0.0.0");
            var coreB = Dinamico("TrichesMEP.Hidro.Core", "1.0.1.0");
            DefinirFalsos(pastaA, coreA, typeof(Uri).Assembly);
            DefinirFalsos(pastaB, coreB, typeof(VersaoAtivaTests).Assembly);
            var versao = Nova();
            Ativar("1.0.0_20261014");
            versao.Carregar();
            Ativar("1.0.1_20261020");
            versao.Carregar();

            Assert.Same(coreA, versao.Resolver(null, new ResolveEventArgs("TrichesMEP.Hidro.Core", typeof(Uri).Assembly)));
            Assert.Same(coreB, versao.Resolver(null, new ResolveEventArgs("TrichesMEP.Hidro.Core")));
        }

        [Fact]
        public void Resolver_PedidoFeitoPelaVersaoAnterior_DevolveOCoreDaquelaVersao()
        {
            var pastaA = CriarVersao("1.0.0_20261014");
            var pastaB = CriarVersao("1.0.1_20261020");
            var coreA = Dinamico("TrichesMEP.Hidro.Core", "1.0.0.0");
            var coreB = Dinamico("TrichesMEP.Hidro.Core", "1.0.1.0");
            DefinirFalsos(pastaA, coreA, typeof(Uri).Assembly);
            DefinirFalsos(pastaB, coreB, typeof(VersaoAtivaTests).Assembly);
            var versao = Nova();
            Ativar("1.0.0_20261014");
            versao.Carregar();
            Ativar("1.0.1_20261020");
            versao.Carregar();
            const string pedidoA = "TrichesMEP.Hidro.Core, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null";
            const string pedidoB = "TrichesMEP.Hidro.Core, Version=1.0.1.0, Culture=neutral, PublicKeyToken=null";

            Assert.Same(coreA, versao.Resolver(null, new ResolveEventArgs(pedidoA, typeof(Uri).Assembly)));
            Assert.Same(coreA, versao.Resolver(null, new ResolveEventArgs(pedidoA)));
            Assert.Same(coreB, versao.Resolver(null, new ResolveEventArgs(pedidoB)));
        }

        [Fact]
        public void Resolver_TrichesMEPHidroPrincipalComVersao_DevolveOPrincipalDaquelaVersao()
        {
            var pastaA = CriarVersao("1.0.0_20261014");
            var pastaB = CriarVersao("1.0.1_20261020");
            var principalA = Dinamico("TrichesMEP.Hidro", "1.0.0.0");
            var principalB = Dinamico("TrichesMEP.Hidro", "1.0.1.0");
            DefinirFalsos(pastaA, Dinamico("TrichesMEP.Hidro.Core", "1.0.0.0"), principalA);
            DefinirFalsos(pastaB, Dinamico("TrichesMEP.Hidro.Core", "1.0.1.0"), principalB);
            var versao = Nova();
            Ativar("1.0.0_20261014");
            versao.Carregar();
            Ativar("1.0.1_20261020");
            versao.Carregar();

            Assert.Same(principalA, versao.Resolver(null, new ResolveEventArgs("TrichesMEP.Hidro, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null")));
            Assert.Same(principalB, versao.Resolver(null, new ResolveEventArgs("TrichesMEP.Hidro, Version=1.0.1.0, Culture=neutral, PublicKeyToken=null")));
        }

        [Fact]
        public void Resolver_PedidoComVersaoQueNaoEstaNoCache_DevolveNullEmVezDeOutraVersao()
        {
            var pasta = CriarVersao("1.0.0_20261014");
            DefinirFalsos(pasta, Dinamico("TrichesMEP.Hidro.Core", "1.0.0.0"), Dinamico("TrichesMEP.Hidro", "1.0.0.0"));
            Ativar("1.0.0_20261014");
            var versao = Nova();
            versao.Carregar();

            Assert.Null(versao.Resolver(null, new ResolveEventArgs("TrichesMEP.Hidro.Core, Version=9.9.9.9, Culture=neutral, PublicKeyToken=null")));
            Assert.Null(versao.Resolver(null, new ResolveEventArgs("TrichesMEP.Hidro, Version=9.9.9.9, Culture=neutral, PublicKeyToken=null")));
        }

        [Fact]
        public void Resolver_NomeComCaractereInvalidoEmCaminho_DevolveNullSemLancarELogaOErro()
        {
            CriarVersao("1.0.0_20261014");
            Ativar("1.0.0_20261014");
            var versao = Nova();
            versao.Carregar();
            Assembly resolvido = typeof(VersaoAtivaTests).Assembly;

            var ex = Record.Exception(() => resolvido = versao.Resolver(null, new ResolveEventArgs("Gerado<1>, Version=1.0.0.0")));

            Assert.Null(ex);
            Assert.Null(resolvido);
            Assert.Contains("[ERRO] [loader] Falha ao resolver Gerado<1>", File.ReadAllText(RegistroLoader.ArquivoDeHoje));
        }

        [Fact]
        public void Carregar_SegundaVersaoComCoreDeMesmaIdentidade_LancaENaoGuardaNoCache()
        {
            var pastaA = CriarVersao("1.0.0_20261014");
            var pastaB = CriarVersao("1.0.1_20261020");
            var core = Dinamico("TrichesMEP.Hidro.Core", "1.0.0.0");
            var principalA = Dinamico("TrichesMEP.Hidro", "1.0.0.0");
            DefinirFalsos(pastaA, core, principalA);
            DefinirFalsos(pastaB, core, Dinamico("TrichesMEP.Hidro", "1.0.1.0"));
            var versao = Nova();
            Ativar("1.0.0_20261014");
            versao.Carregar();
            Ativar("1.0.1_20261020");

            var ex = Assert.Throws<InvalidOperationException>(() => versao.Carregar());

            Assert.Equal(
                "A versão 1.0.1_20261020 tem a mesma identidade de assembly que a versão 1.0.0_20261014, já carregada ("
                + core.FullName + "). Gere o pacote com tools\\empacotar.ps1 (versão de assembly única) ou reinicie o Revit.",
                ex.Message);
            Assert.Equal("1.0.0_20261014", versao.NomeCarregado);
            Assert.Equal(pastaA, versao.PastaCarregada);
            Ativar("1.0.0_20261014");
            Assert.Same(principalA, versao.Carregar());
            Assert.Same(core, versao.Resolver(null, new ResolveEventArgs(core.FullName)));
        }

        [Fact]
        public void Carregar_SegundaVersaoComPrincipalDeMesmaIdentidade_Lanca()
        {
            var pastaA = CriarVersao("1.0.0_20261014");
            var pastaB = CriarVersao("1.0.1_20261020");
            var principal = Dinamico("TrichesMEP.Hidro", "1.0.0.0");
            DefinirFalsos(pastaA, Dinamico("TrichesMEP.Hidro.Core", "1.0.0.0"), principal);
            DefinirFalsos(pastaB, Dinamico("TrichesMEP.Hidro.Core", "1.0.1.0"), principal);
            var versao = Nova();
            Ativar("1.0.0_20261014");
            versao.Carregar();
            Ativar("1.0.1_20261020");

            var ex = Assert.Throws<InvalidOperationException>(() => versao.Carregar());

            Assert.Contains("A versão 1.0.1_20261020 tem a mesma identidade de assembly que a versão 1.0.0_20261014", ex.Message);
            Assert.Contains(principal.FullName, ex.Message);
            Assert.Equal("1.0.0_20261014", versao.NomeCarregado);
        }

        [Fact]
        public void Resolver_DllDaPastaJaCarregadaComMesmaIdentidade_Reaproveita()
        {
            var pasta = CriarVersao("1.0.0_20261014");
            var terceiro = typeof(Assert).Assembly;
            File.Copy(terceiro.Location, Path.Combine(pasta, terceiro.GetName().Name + ".dll"), true);
            Ativar("1.0.0_20261014");
            var versao = Nova();
            versao.Carregar();

            Assert.Same(terceiro, versao.Resolver(null, new ResolveEventArgs(terceiro.FullName)));
        }

        [Fact]
        public void Resolver_DllDaPastaComOutraVersao_DevolveNull()
        {
            var pasta = CriarVersao("1.0.0_20261014");
            var terceiro = typeof(Assert).Assembly;
            File.Copy(terceiro.Location, Path.Combine(pasta, terceiro.GetName().Name + ".dll"), true);
            Ativar("1.0.0_20261014");
            var versao = Nova();
            versao.Carregar();
            var pedido = terceiro.GetName();
            pedido.Version = new Version(99, 0, 0, 0);

            Assert.Null(versao.Resolver(null, new ResolveEventArgs(pedido.FullName)));
        }

        [Fact]
        public void Resolver_DllQueNaoEstaNaPastaDaVersao_DevolveNull()
        {
            CriarVersao("1.0.0_20261014");
            Ativar("1.0.0_20261014");
            var versao = Nova();
            versao.Carregar();

            var args = new ResolveEventArgs("Inexistente.Qualquer, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null");

            Assert.Null(versao.Resolver(null, args));
        }
    }
}
