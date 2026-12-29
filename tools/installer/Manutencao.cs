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
                    ExigirLivre(item, FileAccess.ReadWrite);
            }
            var prova = Path.Combine(pasta, Path.GetRandomFileName());
            using (new FileStream(prova, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
        }
        finally
        {
            if (nova && !Directory.EnumerateFileSystemEntries(pasta).Any()) Directory.Delete(pasta);
        }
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
                Remover(addins, executar);
                return executar ? "Suplemento removido." : "Instalação conferida.";
            }
            finally { trava.ReleaseMutex(); }
        }
    }

    private static void Remover(string addins, bool executar)
    {
        var raiz = Path.Combine(addins, Hidro);
        var versoes = Path.Combine(raiz, "versoes");
        var pasta = Path.Combine(versoes, PacoteInfo.Versao);
        var addin = Path.Combine(addins, Addin);
        var atual = Path.Combine(raiz, "current.txt");
        // Quem voltou a outra versão continua com ela no Revit: o Loader, o .addin e o current.txt são dela.
        var comuns = OutraAtiva(atual, versoes) ? new string[0] : new[] { addin, atual, Path.Combine(raiz, "loader", Loader) };
        foreach (var arquivo in comuns.Concat(ArquivosDaVersao().Keys.Select(nome => CaminhoInterno(pasta, nome))))
            SemRedirecionamento(arquivo);
        foreach (var arquivo in comuns.Where(File.Exists)) ExigirLivre(arquivo, FileAccess.Read);
        if (Directory.Exists(pasta)) ExigirPastaLivre(pasta);
        if (!executar) return;

        var originais = comuns.Select(arquivo => new Retrato(arquivo)).ToArray();
        // Se a energia cair daqui em diante, a próxima instalação ou remoção limpa a pasta pelo nome.
        var retirada = NovaGuardada(raiz);
        if (Directory.Exists(pasta)) Directory.Move(pasta, retirada);
        try
        {
            // O Revit lê só *.addin: o personalizado sai de uso sem perder o que foi escrito nele.
            if (comuns.Contains(addin) && File.Exists(addin) && Hash(addin) != PacoteInfo.ShaAddin)
            {
                var copia = addin + ".personalizado";
                for (int n = 2; File.Exists(copia) && Hash(copia) != Hash(addin); n++) copia = addin + ".personalizado-" + n;
                File.Copy(addin, copia, true);
            }
            foreach (var arquivo in comuns) Apagar(arquivo);
        }
        catch
        {
            if (Directory.Exists(retirada)) Directory.Move(retirada, pasta);
            foreach (var original in originais) original.Restaurar();
            throw;
        }

        try { if (Directory.Exists(retirada)) ApagarDaVersao(retirada); }
        finally { if (Directory.Exists(retirada)) Directory.Move(retirada, pasta); }
        ApagarSobras(raiz);
    }

    private static bool OutraAtiva(string atual, string versoes)
    {
        if (!File.Exists(atual) || !Directory.Exists(versoes) || Ativa(atual)) return false;
        var nome = File.ReadAllText(atual).Trim();
        return Directory.GetDirectories(versoes).Any(v => Path.GetFileName(v).Equals(nome, StringComparison.OrdinalIgnoreCase));
    }
}
