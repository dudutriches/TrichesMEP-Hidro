using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

internal static partial class Instalacao
{
    private const string Hidro = "TrichesMEP.Hidro";
    private const string Loader = "TrichesMEP.Hidro.Loader.dll";
    private const string Addin = "TrichesMEP.Hidro.addin";
    private const string Manifesto = "manifesto.sha256";
    private const string Guardada = "guardada-";
    private const string ShaAddinLegado =
        "F5BB6D81886D688D5E73F813C453D9C5C5974C12642A7ECEF8C3F78CD3651BCA";
    // O mesmo manifesto com CRLF, como saiu na release v0.2.0-r91.
    private const string ShaAddinR91Crlf =
        "A48F5B7E070A76AEA7BFCE273407FFB6632AFB6B703B0666412C266D8F7F6C93";
    private const string WebViewChave =
        @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
    private static readonly string AddinsDoUsuario = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Autodesk\Revit\Addins\2023");
    // Quem escolhe onde ficam é o Windows ou o dono da conta, que pode ter levado o AppData para outro disco.
    private static readonly string[] PastasDaConta =
    {
        AddinsDoUsuario, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Path.GetTempPath()
    };

    internal static string PastaDeTeste(string caminho)
    {
        string pasta = Path.GetFullPath(caminho);
        if (!Directory.Exists(pasta) || pasta.StartsWith(@"\\", StringComparison.Ordinal) ||
            Dentro(pasta, AddinsDoUsuario) || Dentro(AddinsDoUsuario, pasta))
            throw new ArgumentException("Escolha uma pasta local de ensaio fora do diretório real de suplementos.");
        SemRedirecionamento(pasta);
        SemRedirecionamento(Path.Combine(pasta, "Addins"));
        SemRedirecionamento(Path.Combine(pasta, "recibo.txt"));
        return pasta;
    }

    internal static string Executar(string teste, Action<string> progresso)
    {
        VerificarRequisitos();
        if (teste == null)
        {
            using (var identidade = WindowsIdentity.GetCurrent())
                if (new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new InvalidOperationException("Abra o instalador normalmente, sem a opção Executar como administrador.");
            ExigirRevitFechado();
        }
        string addins = teste == null ? AddinsDoUsuario : Path.Combine(teste, "Addins");
        using (var trava = new Mutex(false, @"Local\TrichesMEP.Hidro.Instalador.Revit2023"))
        {
            bool obteve;
            try { obteve = trava.WaitOne(0); }
            catch (AbandonedMutexException) { obteve = true; }
            if (!obteve) throw new InvalidOperationException("Já há uma instalação do TRICHESMEP Hidro em andamento.");
            try { return InstalarPacote(addins, teste, progresso); }
            finally { trava.ReleaseMutex(); }
        }
    }

    private static string InstalarPacote(string addins, string teste, Action<string> progresso)
    {
        string temporario = Path.Combine(teste ?? Path.GetTempPath(), "HidroInst-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporario);
        try
        {
            if (progresso != null) progresso("Verificando o pacote oficial…");
            ExtrairPacote(temporario);
            string raiz = Path.Combine(addins, Hidro);
            string pastaVersao = Path.Combine(raiz, "versoes", PacoteInfo.Versao);
            string atual = Path.Combine(raiz, "current.txt");
            string origemVersao = Path.Combine(temporario, PacoteInfo.Versao);
            string origemLoader = Path.Combine(temporario, "loader", Loader);
            string origemAddin = Path.Combine(temporario, "loader", Addin);
            string destinoLoader = Path.Combine(raiz, "loader", Loader);
            string destinoAddin = Path.Combine(addins, Addin);
            SemRedirecionamento(pastaVersao);
            SemRedirecionamento(atual);
            SemRedirecionamento(atual + ".tmp");
            SemRedirecionamento(destinoLoader);
            SemRedirecionamento(destinoAddin);
            ExigirManifestoConhecido(origemAddin, destinoAddin);
            var arquivos = LerManifesto(origemVersao);
            bool integra = false;

            if (Directory.Exists(pastaVersao))
            {
                integra = ConferirVersao(origemVersao, pastaVersao, arquivos) == null;
                if (integra && Ativa(atual) && Igual(origemLoader, destinoLoader) && Igual(origemAddin, destinoAddin))
                {
                    GarantirWebView2(temporario, teste != null, progresso);
                    ApagarSobras(raiz);
                    return "Esta revisão oficial já está instalada e ativa no Revit 2023.";
                }
            }

            // Reconfere junto à primeira escrita, após verificar a integridade.
            GarantirWebView2(temporario, teste != null, progresso);
            if (teste == null) ExigirRevitFechado();
            if (progresso != null) progresso("Instalando o TRICHESMEP Hidro…");
            Func<string> instalar = () => ExecutarInstalador(temporario, addins, pastaVersao, atual, arquivos,
                origemVersao, origemLoader, origemAddin, destinoLoader, destinoAddin, teste != null, integra);
            string resultado = Directory.Exists(pastaVersao) && !integra ? Consertar(pastaVersao, raiz, instalar) : instalar();
            ApagarSobras(raiz);
            return resultado;
        }
        finally
        {
            try
            {
                if (Dentro(temporario, teste ?? Path.GetTempPath()) && Directory.Exists(temporario))
                {
                    SemRedirecionamento(temporario);
                    Directory.Delete(temporario, true);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (InvalidOperationException) { }
        }
    }

    private static void ExigirManifestoConhecido(string oficial, string instalado)
    {
        if (!File.Exists(instalado) && !Directory.Exists(instalado)) return;
        if (File.Exists(instalado))
        {
            string sha = Hash(instalado);
            if (sha == Hash(oficial) || sha == ShaAddinLegado || sha == ShaAddinR91Crlf) return;
        }
        throw new InvalidOperationException("O manifesto TrichesMEP.Hidro.addin instalado é diferente dos arquivos " +
            "originais conhecidos. O manifesto e a instalação existente foram preservados. Para instalar, guarde este " +
            "arquivo em outra pasta e rode o instalador de novo:\n" + instalado);
    }

    // A pasta danificada fica guardada até a nova estar pronta: uma falha no meio devolve tudo como estava.
    private static string Consertar(string versao, string raiz, Func<string> instalar)
    {
        var guardada = NovaGuardada(raiz);
        try
        {
            ExigirPastaLivre(versao);
            Directory.Move(versao, guardada);
            return instalar();
        }
        catch (Exception erro)
        {
            try
            {
                if (Directory.Exists(guardada))
                {
                    if (Directory.Exists(versao)) Directory.Delete(versao, true);
                    Directory.Move(guardada, versao);
                }
            }
            catch (Exception recuperacao)
            {
                throw new InvalidOperationException(erro.Message + "\n\nOs arquivos que estavam na pasta da versão ficaram em:\n" +
                    guardada + "\n" + recuperacao.Message, erro);
            }
            throw new InvalidOperationException(erro.Message + "\n\nA pasta da versão ficou como estava.", erro);
        }
    }

    // Um nome mais longo que o da versão pode exceder o limite de caminho do .NET Framework.
    private static string NovaGuardada(string raiz)
    {
        return Path.Combine(raiz, Guardada + Guid.NewGuid().ToString("N").Substring(0, 8));
    }

    // Inclui o que sobrou de uma queda no meio. Se não der agora, sai na próxima vez: a operação já está pronta.
    private static void ApagarSobras(string raiz)
    {
        if (!Directory.Exists(raiz)) return;
        // A cópia pela metade é só do instalador e pode ter arquivo cortado, diferente do pacote.
        var copia = Path.Combine(raiz, "versoes", "." + PacoteInfo.Versao + ".copiando");
        foreach (var sobra in Directory.GetDirectories(raiz, Guardada + "*").Concat(new[] { copia }.Where(Directory.Exists)))
        {
            try
            {
                if (sobra == copia) Directory.Delete(copia, true);
                else ApagarDaVersao(sobra);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (InvalidOperationException) { }
        }
    }

    // Só sai o que está como veio no pacote. O que alguém mudou ou pôs na pasta fica.
    private static void ApagarDaVersao(string pasta)
    {
        foreach (var item in ArquivosDaVersao())
        {
            var arquivo = CaminhoInterno(pasta, item.Key);
            SemRedirecionamento(arquivo);
            if (File.Exists(arquivo) && Hash(arquivo) == item.Value) Apagar(arquivo);
            for (var dir = Path.GetDirectoryName(arquivo); Dentro(dir, pasta); dir = Path.GetDirectoryName(dir))
            {
                if (!Directory.Exists(dir)) continue;
                if (Directory.EnumerateFileSystemEntries(dir).Any()) break;
                Directory.Delete(dir);
            }
        }
    }

    private static void Apagar(string arquivo)
    {
        if (!File.Exists(arquivo)) return;
        File.SetAttributes(arquivo, FileAttributes.Normal);
        File.Delete(arquivo);
    }

    private static void ExigirLivre(string arquivo, FileAccess acesso)
    {
        using (File.Open(arquivo, FileMode.Open, acesso, FileShare.None)) { }
    }

    // O Windows recusa mover a pasta sem dizer qual arquivo está preso.
    private static void ExigirPastaLivre(string pasta)
    {
        foreach (var entrada in Entradas(pasta).Where(entrada => !Redirecionada(entrada))) ExigirLivre(entrada, FileAccess.Read);
    }

    // Arquivos e redirecionamentos da árvore, sem entrar no que aponta para fora dela.
    private static IEnumerable<string> Entradas(string pasta)
    {
        foreach (string entrada in Directory.EnumerateFileSystemEntries(pasta))
        {
            if (!Directory.Exists(entrada) || Redirecionada(entrada)) yield return entrada;
            else foreach (string interna in Entradas(entrada)) yield return interna;
        }
    }

    private static bool Redirecionada(string caminho)
    {
        return (File.GetAttributes(caminho) & FileAttributes.ReparsePoint) != 0;
    }

    // O SHA-256 vem do pacote embutido: o manifesto da pasta pode ter sumido ou mudado.
    private static Dictionary<string, string> ArquivosDaVersao()
    {
        var arquivos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string prefixo = PacoteInfo.Versao + "\\";
        using (var recurso = Assembly.GetExecutingAssembly().GetManifestResourceStream("PacoteOficial.zip"))
        using (var zip = new ZipArchive(recurso, ZipArchiveMode.Read))
            foreach (var item in zip.Entries.Where(item => item.Name.Length > 0))
            {
                string nome = item.FullName.Replace('/', '\\');
                if (!nome.StartsWith(prefixo, StringComparison.Ordinal)) continue;
                using (var conteudo = item.Open()) arquivos.Add(nome.Substring(prefixo.Length), Hash(conteudo));
            }
        return arquivos;
    }

    // A pasta já está certa e não é regravada: troca só o que a põe em uso, com current.txt por último.
    private static string Ativar(string atual, string origemLoader, string origemAddin, string destinoLoader, string destinoAddin)
    {
        Gravar(destinoLoader, File.ReadAllBytes(origemLoader));
        Gravar(destinoAddin, File.ReadAllBytes(origemAddin));
        Gravar(atual, Encoding.ASCII.GetBytes(PacoteInfo.Versao));
        return "current.txt: " + PacoteInfo.Versao;
    }

    private static string ExecutarInstalador(string pacote, string addins, string pastaVersao, string atual,
        Dictionary<string, string> arquivos, string origemVersao, string origemLoader, string origemAddin,
        string destinoLoader, string destinoAddin, bool teste, bool integra)
    {
        var originais = new[] { new Retrato(atual), new Retrato(destinoLoader), new Retrato(destinoAddin), new Retrato(atual + ".tmp") };
        try
        {
            foreach (var comum in new[] { atual, destinoLoader, destinoAddin }.Where(File.Exists))
                File.SetAttributes(comum, FileAttributes.Normal);
            string saida = integra ? Ativar(atual, origemLoader, origemAddin, destinoLoader, destinoAddin)
                : RodarPowerShell(pacote, addins);
            string erro = ConferirVersao(origemVersao, pastaVersao, arquivos);
            if (erro != null) throw new InvalidOperationException("A verificação final da versão falhou (" + erro + ").");
            if (!Ativa(atual) || !Igual(origemLoader, destinoLoader) || !Igual(origemAddin, destinoAddin))
                throw new InvalidOperationException("O Loader, o manifesto Revit ou a revisão ativa divergiu do ZIP oficial.");
            const string sucesso = "Instalação oficial concluída para a sua conta. Abra o Autodesk Revit 2023.";
            return teste ? sucesso + "\n\nRevisão: " + PacoteInfo.Versao +
                "\nSHA-256 do ZIP: " + PacoteInfo.ShaZip + "\n\n" + saida : sucesso;
        }
        catch (Exception erro)
        {
            try
            {
                foreach (var retrato in originais) retrato.Restaurar();
                if (!integra && Directory.Exists(pastaVersao) && ConferirVersao(origemVersao, pastaVersao, arquivos) == null &&
                    Dentro(pastaVersao, Path.Combine(addins, Hidro, "versoes")))
                    Directory.Delete(pastaVersao, true);
            }
            catch (Exception recuperacao)
            {
                throw new InvalidOperationException(erro.Message +
                    "\n\nA recuperação automática também falhou. Consulte o suporte.\n" + recuperacao.Message, erro);
            }
            throw new InvalidOperationException(erro.Message + "\n\nA revisão ativa anterior foi preservada.", erro);
        }
    }

    private sealed class Retrato
    {
        private readonly string caminho;
        private readonly byte[] bytes;
        private readonly FileAttributes atributos;
        internal Retrato(string caminho)
        {
            this.caminho = caminho;
            if (!File.Exists(caminho)) return;
            bytes = File.ReadAllBytes(caminho);
            atributos = File.GetAttributes(caminho);
        }
        internal void Restaurar()
        {
            SemRedirecionamento(caminho);
            if (bytes == null) { Apagar(caminho); return; }
            Gravar(caminho, bytes);
            File.SetAttributes(caminho, atributos);
        }
    }

    private static void Gravar(string caminho, byte[] bytes)
    {
        if (File.Exists(caminho) && File.ReadAllBytes(caminho).SequenceEqual(bytes)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(caminho));
        string temp = caminho + ".gravando-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(caminho)) File.Replace(temp, caminho, null);
            else File.Move(temp, caminho);
        }
        // O erro do Windows nesta troca não traz o nome do arquivo.
        catch (Exception erro) { throw new IOException("Não foi possível gravar " + caminho + "\n" + erro.Message, erro); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static string RodarPowerShell(string pacote, string addins)
    {
        string pastaPs = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0");
        var codificacao = Encoding.GetEncoding(CultureInfo.InstalledUICulture.TextInfo.OEMCodePage);
        var inicio = new ProcessStartInfo
        {
            FileName = Path.Combine(pastaPs, "powershell.exe"),
            Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File " +
                Argumento(Path.Combine(pacote, "instalar.ps1")) + " -Versao " + Argumento(PacoteInfo.Versao) +
                " -Artefatos " + Argumento(pacote) + " -Addins " + Argumento(addins) + " -AtualizarLoader",
            WorkingDirectory = pacote,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = codificacao,
            StandardErrorEncoding = codificacao
        };
        // Uma sessão do PowerShell 7 pode exportar caminhos de módulos incompatíveis com o 5.1.
        inicio.EnvironmentVariables["PSModulePath"] = Path.Combine(pastaPs, "Modules");
        using (var processo = Process.Start(inicio))
        {
            Task<string> stdout = processo.StandardOutput.ReadToEndAsync();
            Task<string> stderr = processo.StandardError.ReadToEndAsync();
            processo.WaitForExit();
            string saida = (stdout.Result.Trim() + "\n" + stderr.Result.Trim()).Trim();
            if (processo.ExitCode != 0)
                throw new InvalidOperationException("O instalador oficial encontrou um erro.\n\n" + saida);
            return saida;
        }
    }

    private static void ExtrairPacote(string pasta)
    {
        using (var recurso = Assembly.GetExecutingAssembly().GetManifestResourceStream("PacoteOficial.zip"))
        {
            if (recurso == null || !String.Equals(Hash(recurso), PacoteInfo.ShaZip, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("O SHA-256 do pacote embutido não confere.");
            recurso.Position = 0;
            using (var zip = new ZipArchive(recurso, ZipArchiveMode.Read, false))
            {
                foreach (var item in zip.Entries)
                {
                    string caminho = CaminhoInterno(pasta, item.FullName);
                    if (String.IsNullOrEmpty(item.Name)) { Directory.CreateDirectory(caminho); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(caminho));
                    using (var origem = item.Open())
                    using (var destino = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        origem.CopyTo(destino);
                }
            }
        }
    }

    private static void GarantirWebView2(string pasta, bool teste, Action<string> progresso)
    {
        if (TemWebView2()) return;
        if (teste)
            throw new InvalidOperationException("O WebView2 Evergreen está ausente. O modo de ensaio não altera pré-requisitos do Windows.");
        if (progresso != null) progresso("Instalando o Microsoft Edge WebView2 Runtime…");
        string runtime = Path.Combine(pasta, "MicrosoftEdgeWebView2RuntimeInstallerX64.exe");
        using (var recurso = Assembly.GetExecutingAssembly().GetManifestResourceStream("WebView2EvergreenX64.exe"))
        {
            if (recurso == null || !String.Equals(Hash(recurso), PacoteInfo.ShaWebView2, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("O SHA-256 do instalador Microsoft WebView2 embutido não confere.");
            recurso.Position = 0;
            using (var arquivo = new FileStream(runtime, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                recurso.CopyTo(arquivo);
        }
        var inicio = new ProcessStartInfo
        {
            FileName = runtime,
            Arguments = "/silent /install",
            WorkingDirectory = pasta,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        int codigo;
        using (var processo = Process.Start(inicio))
        {
            processo.WaitForExit();
            codigo = processo.ExitCode;
        }
        // O código de saída por si só não confirma que o runtime registrado está disponível.
        for (int tentativa = 0; tentativa < 10; tentativa++)
        {
            if (TemWebView2()) return;
            Thread.Sleep(300);
        }
        throw new InvalidOperationException("O Microsoft Edge WebView2 Runtime não foi detectado após a instalação " +
            "(código 0x" + codigo.ToString("X8") + "). Peça ao suporte para verificar o runtime Evergreen x64.");
    }

    private static Dictionary<string, string> LerManifesto(string raiz)
    {
        var arquivos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string linha in File.ReadLines(Path.Combine(raiz, Manifesto)))
        {
            if (linha.Length == 0) continue;
            var trecho = Regex.Match(linha, "^([0-9a-fA-F]{64})  (.+)$");
            if (!trecho.Success) throw new InvalidDataException("O manifesto oficial do pacote está inválido.");
            string arquivo = trecho.Groups[2].Value.Replace('/', '\\');
            var caminho = CaminhoInterno(raiz, arquivo);
            SemRedirecionamento(caminho);
            if (arquivos.ContainsKey(arquivo) || !File.Exists(caminho) ||
                !String.Equals(Hash(caminho), trecho.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Arquivo ausente, duplicado ou divergente no ZIP oficial: " + arquivo);
            arquivos.Add(arquivo, trecho.Groups[1].Value);
        }
        if (arquivos.Count == 0) throw new InvalidDataException("O manifesto oficial está vazio.");
        return arquivos;
    }

    private static string ConferirVersao(string origem, string instalada, Dictionary<string, string> manifestos)
    {
        if (!Directory.Exists(instalada)) return "pasta de versão ausente";
        string manifesto = Path.Combine(instalada, Manifesto);
        SemRedirecionamento(manifesto);
        if (!Igual(Path.Combine(origem, Manifesto), manifesto)) return "manifesto diferente";
        foreach (var arquivo in manifestos)
        {
            var caminho = CaminhoInterno(instalada, arquivo.Key);
            SemRedirecionamento(caminho);
            if (!File.Exists(caminho) || !String.Equals(Hash(caminho), arquivo.Value, StringComparison.OrdinalIgnoreCase))
                return arquivo.Key + " não confere";
        }
        var conhecidos = new HashSet<string>(manifestos.Keys, StringComparer.OrdinalIgnoreCase) { Manifesto };
        string prefixo = Prefixo(instalada);
        foreach (string entrada in Entradas(instalada))
        {
            if (Redirecionada(entrada)) return "arquivo redirecionado: " + Path.GetFileName(entrada);
            if (!conhecidos.Contains(entrada.Substring(prefixo.Length))) return "arquivo extra: " + Path.GetFileName(entrada);
        }
        return null;
    }

    // O nome é de pasta e pode ter sido escrito à mão: o Loader também aceita maiúsculas trocadas.
    private static bool Ativa(string atual)
    {
        return File.Exists(atual) && String.Equals(File.ReadAllText(atual).Trim(), PacoteInfo.Versao, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Igual(string origem, string destino)
    {
        return File.Exists(origem) && File.Exists(destino) && Hash(origem) == Hash(destino);
    }

    private static string Hash(string arquivo)
    {
        using (var entrada = File.OpenRead(arquivo)) return Hash(entrada);
    }

    private static string Hash(Stream entrada)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(entrada)).Replace("-", "");
    }

    private static string CaminhoInterno(string basePath, string relativo)
    {
        if (Path.IsPathRooted(relativo) || relativo.IndexOf(':') >= 0 ||
            relativo.Split('/', '\\').Any(t => t == ".."))
            throw new InvalidDataException("Caminho inválido no pacote.");
        string completo = Path.GetFullPath(Path.Combine(basePath, relativo));
        if (!Dentro(completo, basePath) || Prefixo(completo) == Prefixo(basePath))
            throw new InvalidDataException("Caminho fora do pacote.");
        return completo;
    }

    private static string Prefixo(string pasta)
    {
        return Path.GetFullPath(pasta).TrimEnd('\\', '/') + "\\";
    }

    private static bool Dentro(string filho, string pai)
    {
        return Prefixo(filho).StartsWith(Prefixo(pai), StringComparison.OrdinalIgnoreCase);
    }

    // Vai do caminho até a pasta da conta que o contém: daí para cima, um desvio não é do Hidro.
    private static void SemRedirecionamento(string caminho)
    {
        for (string atual = Path.GetFullPath(caminho); atual != null && !PastasDaConta.Any(pasta => Dentro(pasta, atual));
            atual = Path.GetDirectoryName(atual))
        {
            FileAttributes atributos;
            try { atributos = File.GetAttributes(atual); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((atributos & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("A pasta ou o arquivo não pode ser um redirecionamento: " + atual);
        }
    }

    private static string Argumento(string s)
    {
        if (s.IndexOf('"') >= 0) throw new ArgumentException("Caminho com aspas inválidas.");
        return "\"" + Regex.Replace(s, @"\\+$", "$&$&") + "\"";
    }

    private static void ExigirRevitFechado()
    {
        var processos = Process.GetProcessesByName("Revit");
        try
        {
            if (processos.Length != 0)
                throw new InvalidOperationException("O Autodesk Revit está aberto. Salve seu trabalho, feche todas " +
                    "as janelas do Revit e execute o instalador novamente.");
        }
        finally { foreach (var processo in processos) processo.Dispose(); }
    }

    private static void VerificarRequisitos()
    {
        if (!WindowsX64()) throw new InvalidOperationException("Use este instalador em um Windows x64.");
        if (!EnumeraRegistro(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release")
            .OfType<int>().Any(valor => valor >= 528040))
            throw new InvalidOperationException("Instale o Microsoft .NET Framework 4.8 ou superior e tente novamente.");
        if (!EncontrarRevit2023())
            throw new InvalidOperationException("O Autodesk Revit 2023 x64 não foi encontrado neste computador.");
        if (!File.Exists(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe")))
            throw new InvalidOperationException("O Windows PowerShell 5.1 não foi encontrado.");
    }

    private static bool TemWebView2()
    {
        return EnumeraRegistro(RegistryHive.LocalMachine, WebViewChave, "pv")
            .Concat(EnumeraRegistro(RegistryHive.CurrentUser, WebViewChave, "pv")).OfType<string>().Any(TemVersao);
    }

    private static bool TemVersao(string texto)
    {
        Version v;
        return Version.TryParse(texto, out v) && v > new Version(0, 0, 0, 0);
    }

    private static IEnumerable<object> EnumeraRegistro(RegistryHive hive, string caminho, string valor)
    {
        foreach (var visao in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        using (var raiz = RegistryKey.OpenBaseKey(hive, visao))
        using (var chave = raiz.OpenSubKey(caminho, false))
            if (chave != null) yield return chave.GetValue(valor);
    }

    private static bool EncontrarRevit2023()
    {
        string programa = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            @"Autodesk\Revit 2023\Revit.exe");
        if (Revit2023(programa)) return true;
        foreach (var visao in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        using (var raiz = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, visao))
        {
            using (var registros = raiz.OpenSubKey(@"SOFTWARE\Autodesk\Revit\2023"))
            {
                if (registros != null)
                {
                    foreach (var nome in registros.GetSubKeyNames().Where(n => n.StartsWith("REVIT-", StringComparison.OrdinalIgnoreCase)))
                    using (var chave = registros.OpenSubKey(nome))
                        if (chave != null && RevitNaPasta(chave.GetValue("InstallationLocation") as string)) return true;
                }
            }
            using (var chaves = raiz.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
            {
                if (chaves == null) continue;
                foreach (var nome in chaves.GetSubKeyNames())
                using (var chave = chaves.OpenSubKey(nome))
                {
                    if (chave == null) continue;
                    var titulo = chave.GetValue("DisplayName") as string;
                    var pasta = chave.GetValue("InstallLocation") as string;
                    if (titulo != null && titulo.StartsWith("Autodesk Revit 2023", StringComparison.OrdinalIgnoreCase) &&
                        RevitNaPasta(pasta)) return true;
                }
            }
        }
        return false;
    }

    private static bool RevitNaPasta(string pasta)
    {
        if (String.IsNullOrWhiteSpace(pasta)) return false;
        pasta = pasta.Trim().Trim('"');
        return Path.IsPathRooted(pasta) && (Revit2023(Path.Combine(pasta, "Revit.exe")) ||
            Revit2023(Path.Combine(pasta, @"Revit 2023\Revit.exe")));
    }

    private static bool Revit2023(string programa)
    {
        return File.Exists(programa) && FileVersionInfo.GetVersionInfo(programa).ProductMajorPart == 23;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DadosDoSistema
    {
        public ushort Arquitetura, Reservado;
        public uint TamanhoPagina;
        public IntPtr EnderecoMin, EnderecoMax, MascaraProcessadores;
        public uint Processadores, TipoDeProcessador, Granularidade;
        public ushort NivelProcessador, RevisaoProcessador;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern void GetNativeSystemInfo(out DadosDoSistema dados);

    private static bool WindowsX64()
    {
        if (!Environment.Is64BitOperatingSystem || !Environment.Is64BitProcess) return false;
        DadosDoSistema dados;
        GetNativeSystemInfo(out dados);
        return dados.Arquitetura == 9;
    }
}
