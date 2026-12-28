using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

// Ponto de entrada do assistente Inno. O instalador offline continua usando Programa.cs.
internal static partial class Instalacao
{
    private static int Main(string[] args)
    {
        string recibo = null;
        string retorno = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "resultado.txt");
        try
        {
            bool ensaio = args.Length == 2 && args[0] == "/teste";
            if (!ensaio && (args.Length != 1 || (args[0] != "/instalar" && args[0] != "/conferir" && args[0] != "/remover")))
                throw new ArgumentException("Operação de manutenção inválida.");
            string teste = ensaio ? ConferirPerfil(args[1]) : args[0] == "/instalar" ? null : PerfilIsolado();
            if (teste != null) recibo = Path.Combine(teste, "recibo.txt");
            SemRedirecionamento(retorno);
            if (File.Exists(retorno)) File.Delete(retorno);
            bool instalar = args[0] == "/instalar" || ensaio;
            if (instalar) ConferirDestino(teste);
            string resultado = instalar ? Executar(teste, null) : Desinstalar(teste, args[0] == "/remover");
            if (recibo != null) File.WriteAllText(recibo, "OK\n" + resultado);
            return 0;
        }
        catch (Exception erro)
        {
            try
            {
                SemRedirecionamento(retorno);
                File.WriteAllText(retorno, erro.Message, Encoding.UTF8);
                if (recibo != null) File.WriteAllText(recibo, "ERRO\n" + erro.Message);
            }
            catch (Exception) { return 2; }
            return 1;
        }
    }

    // A remoção pelo Windows também recupera o perfil pelo local do próprio executável.
    private static string PerfilIsolado()
    {
        var pasta = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        SemRedirecionamento(pasta.FullName);
        if (pasta.Name != "Instalador-Revit2023" || pasta.Parent == null)
            throw new InvalidOperationException("Diretório de manutenção inválido.");
        var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Hidro);
        if (String.Equals(Prefixo(pasta.Parent.FullName), Prefixo(real), StringComparison.OrdinalIgnoreCase)) return null;
        return ConferirPerfil(pasta.Parent.FullName);
    }

    private static string ConferirPerfil(string caminho)
    {
        var teste = PastaDeTeste(caminho);
        var pai = Directory.GetParent(teste);
        var comum = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Autodesk\Revit\Addins");
        if (pai == null || !System.Text.RegularExpressions.Regex.IsMatch(pai.Name, "^hidro-qa-[a-f0-9]{8}$") ||
            Dentro(teste, comum) || Dentro(teste, Path.GetDirectoryName(AddinsDoUsuario)))
            throw new ArgumentException("Use um perfil criado pelo ensaio isolado do instalador.");
        return teste;
    }

    private static void ConferirDestino(string teste)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var pasta = Path.Combine(teste ?? Path.Combine(local, Hidro), "Instalador-Revit2023");
        SemRedirecionamento(pasta);
        bool nova = !Directory.Exists(pasta);
        Directory.CreateDirectory(pasta);
        try
        {
            foreach (var item in Directory.EnumerateFileSystemEntries(pasta))
            {
                SemRedirecionamento(item);
                if (Path.GetFileName(item).Equals("Manutencao.exe", StringComparison.OrdinalIgnoreCase) ||
                    Path.GetFileName(item).StartsWith("unins", StringComparison.OrdinalIgnoreCase))
                    ExigirLivre(item);
            }
            var prova = Path.Combine(pasta, Path.GetRandomFileName());
            using (new FileStream(prova, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
        }
        finally
        {
            if (nova && !Directory.EnumerateFileSystemEntries(pasta).Any()) Directory.Delete(pasta);
        }
    }

    private static void ExigirLivre(string arquivo)
    {
        using (File.Open(arquivo, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
    }

    private static string Desinstalar(string teste, bool executar)
    {
        using (var trava = new Mutex(false, @"Local\TrichesMEP.Hidro.Instalador.Revit2023"))
        {
            bool obteve;
            try { obteve = trava.WaitOne(0); }
            catch (AbandonedMutexException) { obteve = true; }
            if (!obteve) throw new InvalidOperationException("Já há uma manutenção do Hidro em andamento.");
            try
            {
                if (teste == null) ExigirRevitFechado();
                string addins = teste == null ? AddinsDoUsuario : Path.Combine(teste, "Addins");
                ConferirRemocao(addins, executar);
                return executar ? "Suplemento removido." : "Instalação conferida.";
            }
            finally { trava.ReleaseMutex(); }
        }
    }

    private static void ConferirRemocao(string addins, bool executar)
    {
        var raiz = Path.Combine(addins, Hidro);
        var pasta = Path.Combine(raiz, "versoes", PacoteInfo.Versao);
        var atual = Path.Combine(raiz, "current.txt");
        var loader = Path.Combine(raiz, "loader", Loader);
        var addin = Path.Combine(addins, Addin);
        foreach (var item in new[] { pasta, atual, loader, addin }) SemRedirecionamento(item);
        if (!Ativa(atual))
            throw new InvalidOperationException("A versão ativa mudou. A instalação atual foi preservada.");
        if (!File.Exists(addin) || Hash(addin) != PacoteInfo.ShaAddin ||
            !File.Exists(loader) || Hash(loader) != PacoteInfo.ShaLoader)
            throw new InvalidOperationException("O manifesto ou o Loader foi personalizado. A instalação foi preservada.");
        var manifesto = Path.Combine(pasta, Manifesto);
        SemRedirecionamento(manifesto);
        if (!File.Exists(manifesto) || Hash(manifesto) != PacoteInfo.ShaManifesto)
            throw new InvalidOperationException("O manifesto da versão foi alterado. A instalação foi preservada.");
        var arquivos = LerManifesto(pasta);
        if (ConferirVersao(pasta, pasta, arquivos) != null)
            throw new InvalidOperationException("Há arquivos extras ou alterados na versão. A instalação foi preservada.");
        foreach (var item in new[] { addin, atual, loader, manifesto }) ExigirLivre(item);
        foreach (var nome in arquivos.Keys) ExigirLivre(CaminhoInterno(pasta, nome));
        if (!executar) return;

        var originais = new[] { new Retrato(addin), new Retrato(atual), new Retrato(loader) };
        // Um nome mais longo que o original pode exceder o limite de caminho do .NET Framework.
        var retirada = Path.Combine(Path.GetDirectoryName(pasta), Path.GetRandomFileName());
        Directory.Move(pasta, retirada);
        try
        {
            File.Delete(addin);
            File.Delete(atual);
            File.Delete(loader);
        }
        catch
        {
            Directory.Move(retirada, pasta);
            foreach (var original in originais) original.Restaurar();
            throw;
        }

        // Limita a limpeza ao conteúdo conferido. Versões anteriores e arquivos alheios ficam intactos.
        foreach (var nome in arquivos.Keys.Concat(new[] { Manifesto }))
        {
            var arquivo = CaminhoInterno(retirada, nome);
            SemRedirecionamento(arquivo);
            File.Delete(arquivo);
            var dir = Path.GetDirectoryName(arquivo);
            while (Dentro(dir, retirada) && !Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
                if (dir == retirada) break;
                dir = Path.GetDirectoryName(dir);
            }
        }
    }
}
