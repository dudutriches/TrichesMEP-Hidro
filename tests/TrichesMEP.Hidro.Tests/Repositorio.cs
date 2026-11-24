using System;
using System.IO;
using System.Reflection;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>Acesso dos testes aos arquivos do repositório e aos assemblies do produto. A API do Revit não é copiada
    /// para a saída: quando um tipo do produto a cita, ela é carregada da pasta do Revit, só para ler assinaturas.</summary>
    internal static class Repositorio
    {
        internal static readonly string Raiz = LocalizarRaiz();

        static Repositorio()
        {
            string revit = null;
            foreach (AssemblyMetadataAttribute dado in typeof(Repositorio).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
                if (dado.Key == "RevitDir") revit = dado.Value;
            AppDomain.CurrentDomain.AssemblyResolve += (remetente, pedido) =>
            {
                string arquivo = Path.Combine(revit, new AssemblyName(pedido.Name).Name + ".dll");
                return File.Exists(arquivo) ? Assembly.LoadFrom(arquivo) : null;
            };
        }

        internal static Assembly Produto(string nome) => Assembly.Load(nome);

        private static string LocalizarRaiz()
        {
            var pasta = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (pasta != null && !File.Exists(Path.Combine(pasta.FullName, "TrichesMEP.Hidro.sln"))) pasta = pasta.Parent;
            return pasta?.FullName ?? throw new InvalidOperationException(
                "TrichesMEP.Hidro.sln não encontrado acima de " + AppDomain.CurrentDomain.BaseDirectory);
        }
    }
}
