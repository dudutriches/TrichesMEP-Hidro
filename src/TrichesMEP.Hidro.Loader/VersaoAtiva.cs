using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>current.txt ausente ou vazio, pasta da versão inexistente ou cópia incompleta.</summary>
    public sealed class VersaoNaoEncontradaException : Exception
    {
        public VersaoNaoEncontradaException(string mensagem) : base(mensagem) { }
    }

    /// <summary>
    /// Lê current.txt, localiza a pasta da versão ativa e carrega TrichesMEP.Hidro.Core.dll e TrichesMEP.Hidro.dll
    /// em memória (por bytes, sem travar os arquivos). Guarda os assemblies por nome de versão.
    /// Todo pacote precisa ter uma versão de assembly única (tools\empacotar.ps1 cuida disso), porque o CLR
    /// guarda cada identidade resolvida pela sessão inteira do Revit.
    /// </summary>
    public sealed class VersaoAtiva
    {
        public const string ArquivoCurrent = "current.txt";
        public const string PastaVersoes = "versoes";
        public const string DllPrincipal = "TrichesMEP.Hidro.dll";
        public const string DllCore = "TrichesMEP.Hidro.Core.dll";

        sealed class Entrada
        {
            public string Nome;
            public string Pasta;
            public Assembly Core;
            public Assembly Principal;
        }

        readonly Func<string, Assembly> carregarBytes;
        readonly Dictionary<string, Entrada> cache = new Dictionary<string, Entrada>(StringComparer.OrdinalIgnoreCase);
        readonly object trava = new object();
        Entrada ativa;

        public VersaoAtiva(string pastaRaiz, Func<string, Assembly> carregarBytes = null)
        {
            if (string.IsNullOrWhiteSpace(pastaRaiz))
                throw new ArgumentException("A pasta raiz do TrichesMEP.Hidro não foi informada.", "pastaRaiz");
            PastaRaiz = pastaRaiz;
            this.carregarBytes = carregarBytes ?? CarregarPorBytes;
        }

        /// <summary>%APPDATA%\Autodesk\Revit\Addins\2023\TrichesMEP.Hidro (contém current.txt, loader\ e versoes\).</summary>
        public string PastaRaiz { get; private set; }

        /// <summary>Pasta da versão devolvida pelo último Carregar(); null antes do primeiro.</summary>
        public string PastaCarregada
        {
            get { lock (trava) return ativa == null ? null : ativa.Pasta; }
        }

        /// <summary>Nome (conteúdo de current.txt) da versão devolvida pelo último Carregar(); null antes do primeiro.</summary>
        public string NomeCarregado
        {
            get { lock (trava) return ativa == null ? null : ativa.Nome; }
        }

        /// <summary>Carregador padrão: lê o arquivo inteiro e carrega por bytes (o arquivo não fica travado).</summary>
        public static Assembly CarregarPorBytes(string caminho)
        {
            return Assembly.Load(File.ReadAllBytes(caminho));
        }

        public string LerNome()
        {
            var arquivo = Path.Combine(PastaRaiz, ArquivoCurrent);
            if (!File.Exists(arquivo))
                throw new VersaoNaoEncontradaException(
                    "Versão ativa não encontrada: current.txt ausente\nO arquivo " + arquivo + " não existe.");
            var nome = File.ReadAllText(arquivo).Trim();
            if (nome.Length == 0)
                throw new VersaoNaoEncontradaException(
                    "Versão ativa não encontrada: current.txt vazio\nO arquivo " + arquivo + " não indica nenhuma versão.");
            return nome;
        }

        public string PastaDaVersao(string nome)
        {
            if (string.IsNullOrWhiteSpace(nome) || nome == "." || nome == ".."
                || nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new VersaoNaoEncontradaException(
                    "Versão ativa não encontrada: " + nome + "\nO nome indicado em current.txt não é um nome de pasta válido.");
            var pasta = Path.Combine(PastaRaiz, PastaVersoes, nome);
            if (!Directory.Exists(pasta))
                throw new VersaoNaoEncontradaException(
                    "Versão ativa não encontrada: " + nome + "\nA pasta " + pasta + " não existe.");
            foreach (var dll in new[] { DllPrincipal, DllCore })
            {
                if (!File.Exists(Path.Combine(pasta, dll)))
                    throw new VersaoNaoEncontradaException(
                        "Versão ativa não encontrada: " + nome + "\nA cópia da versão está incompleta: falta " + dll + " em " + pasta + ".");
            }
            return pasta;
        }

        /// <summary>
        /// Lê current.txt a cada chamada. Versão nova: carrega Core e depois TrichesMEP.Hidro por bytes e guarda no cache.
        /// Versão já carregada nesta sessão: devolve o assembly do cache (a pasta ainda precisa estar completa).
        /// </summary>
        public Assembly Carregar()
        {
            lock (trava)
            {
                var nome = LerNome();
                var pasta = PastaDaVersao(nome);
                Entrada entrada;
                if (!cache.TryGetValue(nome, out entrada))
                {
                    var core = carregarBytes(Path.Combine(pasta, DllCore));
                    var principal = carregarBytes(Path.Combine(pasta, DllPrincipal));
                    VerificarIdentidadeUnica(nome, core, principal);
                    entrada = new Entrada { Nome = nome, Pasta = pasta, Core = core, Principal = principal };
                    cache[nome] = entrada;
                }
                ativa = entrada;
                return entrada.Principal;
            }
        }

        /// <summary>
        /// Uma versão nova não pode repetir a identidade (nome completo) de TrichesMEP.Hidro ou TrichesMEP.Hidro.Core de outra
        /// versão já carregada: o CLR resolve cada identidade uma só vez e a segunda versão passaria a rodar no Core
        /// da primeira. Chamado antes de guardar a versão no cache, para que ela não vire ativa.
        /// </summary>
        void VerificarIdentidadeUnica(string nome, Assembly core, Assembly principal)
        {
            foreach (var outra in cache.Values)
            {
                var repetida = outra.Core.FullName == core.FullName ? core.FullName
                    : outra.Principal.FullName == principal.FullName ? principal.FullName
                    : null;
                if (repetida != null)
                    throw new InvalidOperationException(
                        "A versão " + nome + " tem a mesma identidade de assembly que a versão " + outra.Nome
                        + ", já carregada (" + repetida + "). Gere o pacote com tools\\empacotar.ps1 "
                        + "(versão de assembly única) ou reinicie o Revit.");
            }
        }

        /// <summary>
        /// Manipulador de AppDomain.AssemblyResolve; nunca lança exceção (falha vira log e null).
        /// TrichesMEP.Hidro e TrichesMEP.Hidro.Core: com versão no pedido, o assembly da versão instalada com essa identidade
        /// (ou null, nunca o de outra versão); sem versão, o da versão de quem pediu ou da ativa. Outras DLLs: só quando
        /// o arquivo &lt;Nome&gt;.dll existe na pasta da versão com a mesma versão e chave pedidas; reaproveita um
        /// assembly já carregado com a mesma identidade, senão LoadFrom.
        /// </summary>
        public Assembly Resolver(object remetente, ResolveEventArgs args)
        {
            AssemblyName pedido;
            try { pedido = new AssemblyName(args.Name); }
            catch (Exception) { return null; }
            if (string.IsNullOrEmpty(pedido.Name) || pedido.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
                return null;

            try
            {
                bool core = string.Equals(pedido.Name, "TrichesMEP.Hidro.Core", StringComparison.OrdinalIgnoreCase);
                bool principal = string.Equals(pedido.Name, "TrichesMEP.Hidro", StringComparison.OrdinalIgnoreCase);
                Entrada entrada;
                lock (trava)
                {
                    if (core || principal) return DoCache(pedido, core, args.RequestingAssembly);
                    entrada = EntradaDe(args.RequestingAssembly) ?? ativa;
                }
                if (entrada == null) return null;

                var arquivo = Path.Combine(entrada.Pasta, pedido.Name + ".dll");
                if (!File.Exists(arquivo)) return null;
                var doArquivo = AssemblyName.GetAssemblyName(arquivo);
                if (!Atende(pedido, doArquivo)) return null;

                foreach (var carregado in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (MesmaIdentidade(carregado.GetName(), doArquivo)) return carregado;
                }
                return Assembly.LoadFrom(arquivo);
            }
            catch (Exception ex)
            {
                RegistroLoader.Erro("Falha ao resolver " + args.Name, ex);
                return null;
            }
        }

        // Chamado com a trava. Pedido com versão: só o assembly de mesmo nome e versão (o CLR guarda o resultado
        // por identidade; devolver o de outra versão envenenaria o cache). Pedido sem versão: solicitante, depois ativa.
        Assembly DoCache(AssemblyName pedido, bool core, Assembly solicitante)
        {
            if (pedido.Version != null)
            {
                foreach (var entrada in cache.Values)
                {
                    var assembly = core ? entrada.Core : entrada.Principal;
                    var identidade = assembly.GetName();
                    if (string.Equals(identidade.Name, pedido.Name, StringComparison.OrdinalIgnoreCase)
                        && identidade.Version == pedido.Version)
                        return assembly;
                }
                return null;
            }
            var escolhida = EntradaDe(solicitante) ?? ativa;
            if (escolhida == null) return null;
            return core ? escolhida.Core : escolhida.Principal;
        }

        Entrada EntradaDe(Assembly solicitante)
        {
            if (solicitante == null) return null;
            foreach (var entrada in cache.Values)
            {
                if (entrada.Core == solicitante || entrada.Principal == solicitante) return entrada;
            }
            return null;
        }

        static bool Atende(AssemblyName pedido, AssemblyName oferecido)
        {
            if (!string.Equals(pedido.Name, oferecido.Name, StringComparison.OrdinalIgnoreCase)) return false;
            if (pedido.Version != null && pedido.Version != oferecido.Version) return false;
            var token = pedido.GetPublicKeyToken();
            return token == null || token.SequenceEqual(oferecido.GetPublicKeyToken() ?? new byte[0]);
        }

        static bool MesmaIdentidade(AssemblyName a, AssemblyName b)
        {
            return string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase)
                && a.Version == b.Version
                && (a.GetPublicKeyToken() ?? new byte[0]).SequenceEqual(b.GetPublicKeyToken() ?? new byte[0]);
        }
    }
}
