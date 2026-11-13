using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using TrichesMEP.Hidro.Core.Servicos;
using TrichesMEP.Hidro.Core.Tests.Apoio;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Servicos
{
    /// <summary>
    /// Review Focus 1: runtime do WebView2 ausente ou perfil sem permissão de escrita viram o diálogo certo.
    /// A JanelaWeb (WPF + WebView2) não tem teste unitário; ela delega estas decisões ao núcleo.
    /// </summary>
    public sealed class DiagnosticoWebView2Tests : IDisposable
    {
        /// <summary>Mesmo nome simples da exceção do SDK do WebView2: o núcleo reconhece pelo nome.</summary>
        private sealed class WebView2RuntimeNotFoundException : Exception
        {
            public WebView2RuntimeNotFoundException() : base("Couldn't find a compatible Webview2 Runtime installation.")
            {
            }
        }

        private readonly PastaTemporaria _pasta = new PastaTemporaria();

        public void Dispose() => _pasta.Dispose();

        [Fact]
        public void Classificar_RuntimeAusente()
        {
            Assert.Equal(FalhaWebView2.RuntimeAusente, DiagnosticoWebView2.Classificar(new WebView2RuntimeNotFoundException()));
        }

        [Fact]
        public void Classificar_RuntimeAusenteDentroDeOutraExcecao()
        {
            var embrulhada = new InvalidOperationException("falha ao criar o ambiente", new WebView2RuntimeNotFoundException());
            var agregada = new AggregateException(new TimeoutException(), new WebView2RuntimeNotFoundException());

            Assert.Equal(FalhaWebView2.RuntimeAusente, DiagnosticoWebView2.Classificar(embrulhada));
            Assert.Equal(FalhaWebView2.RuntimeAusente, DiagnosticoWebView2.Classificar(agregada));
        }

        [Fact]
        public void Classificar_AcessoNegado_PerfilSemPermissao()
        {
            Assert.Equal(FalhaWebView2.PerfilSemPermissao,
                DiagnosticoWebView2.Classificar(new UnauthorizedAccessException("Acesso negado.")));
            Assert.Equal(FalhaWebView2.PerfilSemPermissao,
                DiagnosticoWebView2.Classificar(new COMException("Acesso negado.", unchecked((int)0x80070005))));
        }

        [Fact]
        public void Classificar_OutrasFalhas()
        {
            Assert.Equal(FalhaWebView2.Outra, DiagnosticoWebView2.Classificar(new InvalidOperationException("outra")));
            Assert.Equal(FalhaWebView2.Outra, DiagnosticoWebView2.Classificar(null));
        }

        [Fact]
        public void PastaGravavel_PastaNova_CriaENaoDeixaArquivos()
        {
            string pasta = Path.Combine(_pasta.Caminho, "local", "WebView2");

            Assert.True(DiagnosticoWebView2.PastaGravavel(pasta));
            Assert.True(Directory.Exists(pasta));
            Assert.Empty(Directory.GetFileSystemEntries(pasta));
        }

        [Fact]
        public void PastaGravavel_CaminhoOcupadoPorArquivo_False()
        {
            string pasta = Path.Combine(_pasta.Caminho, "ocupado");
            File.WriteAllText(pasta, "não é pasta");

            Assert.False(DiagnosticoWebView2.PastaGravavel(pasta));
        }

        [Fact]
        public void PastaGravavel_SemPermissaoDeEscrita_False()
        {
            DirectoryInfo info = Directory.CreateDirectory(Path.Combine(_pasta.Caminho, "bloqueada"));
            var regra = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, FileSystemRights.WriteData, AccessControlType.Deny);
            DirectorySecurity seguranca = info.GetAccessControl();
            seguranca.AddAccessRule(regra);
            info.SetAccessControl(seguranca);
            try
            {
                Assert.False(DiagnosticoWebView2.PastaGravavel(info.FullName));
            }
            finally
            {
                seguranca.RemoveAccessRule(regra);
                info.SetAccessControl(seguranca);
            }
        }

        [Fact]
        public void PastaGravavel_CaminhoVazio_False()
        {
            Assert.False(DiagnosticoWebView2.PastaGravavel(""));
            Assert.False(DiagnosticoWebView2.PastaGravavel(null));
        }
    }
}
