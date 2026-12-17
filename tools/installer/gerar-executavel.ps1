<#
.SYNOPSIS
Compila o instalador x64 do TRICHESMEP Hidro para Revit 2023.
.DESCRIPTION
Versao identifica a pasta imutavel do ZIP. VersaoPublica e RevisaoPublica definem o nome
do EXE e seus metadados PE. Quando omitidas, valem o numero e a revisao do pacote.
A saida padrao fica em artifacts/instaladores/gerados, em uma pasta nova por compilacao.
Para um pacote de distribuicao, use um certificado de assinatura ja provisionado no
armazenamento My. SemAssinaturaParaEnsaio so produz um binario para ensaio.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ZipOficial,
    [Parameter(Mandatory=$true)][string]$ShaZip,
    [Parameter(Mandatory=$true)][string]$WebView2,
    [string]$ShaWebView2 = '45769D66809A9652050F8A91AB5329881B65CC4123FE7C733841DEEFBEF91BF6',
    [Parameter(Mandatory=$true)][Alias('VersaoPacote')][string]$Versao,
    [string]$VersaoPublica,
    [ValidateRange(1, 65534)][int]$RevisaoPublica,
    [Alias('PastaSaida')][string]$Saida,
    [Alias('Thumbprint')][string]$ThumbprintCertificado,
    [ValidateSet('CurrentUser','LocalMachine')][string]$ArmazenamentoCertificado = 'CurrentUser',
    [string]$SignTool,
    [string]$ServidorCarimbo = 'https://timestamp.digicert.com',
    [switch]$SemAssinaturaParaEnsaio
)
$ErrorActionPreference = 'Stop'
$runtimeFixado = '45769D66809A9652050F8A91AB5329881B65CC4123FE7C733841DEEFBEF91BF6'

function ConferirArquivo([string]$arquivo, [string]$hash) {
    if ($hash -notmatch '^[0-9A-Fa-f]{64}$') { throw 'SHA-256 invalido.' }
    $pasta = (Get-Item -LiteralPath $arquivo).FullName
    if ((Get-FileHash -LiteralPath $pasta -Algorithm SHA256).Hash -ine $hash) {
        throw "SHA-256 divergente: $pasta"
    }
    return $pasta
}

function LocalizarSignTool([string]$caminho) {
    if ($caminho) {
        if (-not (Test-Path -LiteralPath $caminho -PathType Leaf)) { throw "SignTool nao encontrado: $caminho" }
        return (Get-Item -LiteralPath $caminho).FullName
    }
    $comando = Get-Command 'signtool.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($comando) { return $comando.Source }

    $chave = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue
    $kits = @($chave.KitsRoot10, $chave.KitsRoot81)
    $programas = [Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFilesX86)
    if ($programas) { $kits += (Join-Path $programas 'Windows Kits/10') }
    foreach ($pasta in ($kits | Where-Object { $_ } | Select-Object -Unique)) {
        $bin = Join-Path $pasta 'bin'
        $versoes = Get-ChildItem -LiteralPath $bin -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
            Sort-Object { [version]$_.Name } -Descending | Select-Object -ExpandProperty FullName
        foreach ($diretorio in (@($versoes) + $bin)) {
            foreach ($arquitetura in 'x64','x86') {
                $ferramenta = Join-Path $diretorio "$arquitetura/signtool.exe"
                if (Test-Path -LiteralPath $ferramenta -PathType Leaf) { return $ferramenta }
            }
        }
    }
    throw 'SignTool nao encontrado. Informe -SignTool com o caminho do Windows SDK local.'
}

function ConferirCertificado([string]$impressao, [string]$armazenamento) {
    $local = [Security.Cryptography.X509Certificates.StoreLocation]$armazenamento
    $loja = [Security.Cryptography.X509Certificates.X509Store]::new('My', $local)
    try {
        $loja.Open([Security.Cryptography.X509Certificates.OpenFlags]::ReadOnly)
        $certificados = $loja.Certificates.Find(
            [Security.Cryptography.X509Certificates.X509FindType]::FindByThumbprint, $impressao, $false)
        $cert = $certificados | Where-Object { $_.HasPrivateKey -and $_.NotBefore -le (Get-Date) -and $_.NotAfter -gt (Get-Date) } |
            Select-Object -First 1
        if (!$cert) { throw "Certificado $impressao ausente, sem chave privada ou fora da validade em $armazenamento/My." }
    } finally { $loja.Close() }
}

function AssinarExecutavel([string]$arquivo, [string]$ferramenta, [string]$impressao, [string]$armazenamento, [uri]$servidor) {
    $opcoes = @('sign','/sha1',$impressao,'/s','My','/fd','SHA256','/tr',$servidor.AbsoluteUri,'/td','SHA256','/v')
    if ($armazenamento -eq 'LocalMachine') { $opcoes += '/sm' }
    & $ferramenta @opcoes $arquivo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "SignTool nao concluiu assinatura e carimbo RFC 3161 (codigo $LASTEXITCODE)." }

    & $ferramenta verify /pa /all /tw /v $arquivo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "SignTool nao validou a assinatura ou o carimbo (codigo $LASTEXITCODE)." }
    $assinatura = Get-AuthenticodeSignature -LiteralPath $arquivo
    if ($assinatura.Status -ne 'Valid' -or $assinatura.SignatureType -ne 'Authenticode' -or
        $assinatura.SignerCertificate.Thumbprint -ine $impressao -or !$assinatura.TimeStamperCertificate) {
        throw "Authenticode nao confirmou o certificado esperado com carimbo de tempo ($($assinatura.Status))."
    }
    return $assinatura
}

if ($Versao -notmatch '^(?<numero>\d+\.\d+\.\d+)_\d{8}_r(?<revisao>0[1-9]|[1-9]\d)$') {
    throw 'Versao invalida. Use, por exemplo, 1.0.1_20261216_r01.'
}
if (!$PSBoundParameters.ContainsKey('VersaoPublica')) { $VersaoPublica = $Matches.numero }
if (!$PSBoundParameters.ContainsKey('RevisaoPublica')) { $RevisaoPublica = [int]$Matches.revisao }
$numeroPublico = $null
if ($VersaoPublica -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$' -or
    ![version]::TryParse($VersaoPublica, [ref]$numeroPublico) -or
    $numeroPublico.Major -gt 65534 -or $numeroPublico.Minor -gt 65534 -or $numeroPublico.Build -gt 65534 -or
    $RevisaoPublica -gt 65534) {
    throw 'VersaoPublica deve ter tres componentes numericos PE validos, por exemplo 1.0.0.'
}
$versaoPe = "$VersaoPublica.$RevisaoPublica"
$publicacao = "$VersaoPublica-R$($RevisaoPublica.ToString('00', [Globalization.CultureInfo]::InvariantCulture))"
$nome = "TrichesMEP-Hidro-Revit2023-$publicacao.exe"
if ($ShaWebView2 -ine $runtimeFixado) { throw 'O SHA-256 informado para WebView2 diverge do runtime offline fixado no gerador.' }

$impressao = ($ThumbprintCertificado -replace '[\s\u200E\u200F]', '').ToUpperInvariant()
$servidor = $null
if ($SemAssinaturaParaEnsaio) {
    if ($impressao -or $SignTool -or $PSBoundParameters.ContainsKey('ArmazenamentoCertificado') -or
        $PSBoundParameters.ContainsKey('ServidorCarimbo')) {
        throw 'Escolha entre assinar o EXE e usar -SemAssinaturaParaEnsaio.'
    }
} else {
    if ($impressao -notmatch '^[0-9A-F]{40}$') {
        throw 'Informe -ThumbprintCertificado (40 caracteres hexadecimais) ou -SemAssinaturaParaEnsaio.'
    }
    if (![uri]::TryCreate($ServidorCarimbo, [UriKind]::Absolute, [ref]$servidor) -or
        $servidor.Scheme -ne [uri]::UriSchemeHttps -or !$servidor.Host -or $servidor.UserInfo -or $servidor.Fragment) {
        throw 'ServidorCarimbo deve ser uma URL HTTPS absoluta de um servidor RFC 3161.'
    }
    ConferirCertificado $impressao $ArmazenamentoCertificado
    $SignTool = LocalizarSignTool $SignTool
}

$zip = ConferirArquivo $ZipOficial $ShaZip
$runtime = ConferirArquivo $WebView2 $runtimeFixado
$assinaturaRuntime = Get-AuthenticodeSignature -LiteralPath $runtime
if ($assinaturaRuntime.Status -ne 'Valid' -or $assinaturaRuntime.SignerCertificate.Subject -notmatch '(^|,\s*)CN=Microsoft Corporation(,|$)') {
    throw "A assinatura Microsoft do WebView2 nao foi validada: $($assinaturaRuntime.Status)"
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$instalarFonte = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '../instalar.ps1')).FullName
$shaInstalar = (Get-FileHash -LiteralPath $instalarFonte -Algorithm SHA256).Hash
$pacote = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $nomes = @($pacote.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
    foreach ($obrigatorio in 'instalar.ps1','loader/TrichesMEP.Hidro.addin','loader/TrichesMEP.Hidro.Loader.dll',"$Versao/manifesto.sha256","$Versao/TrichesMEP.Hidro.dll") {
        if ($obrigatorio -cnotin $nomes) { throw "Arquivo obrigatorio faltando no ZIP: $obrigatorio" }
    }
    $scripts = @($pacote.Entries | Where-Object { $_.FullName -ceq 'instalar.ps1' })
    if ($scripts.Count -ne 1) { throw 'O ZIP precisa conter exatamente um instalar.ps1 na raiz.' }
    $conteudo = $scripts[0].Open()
    try { $shaInstalarZip = (Get-FileHash -InputStream $conteudo -Algorithm SHA256).Hash }
    finally { $conteudo.Dispose() }
    if ($shaInstalarZip -cne $shaInstalar) {
        throw "instalar.ps1 do ZIP ($shaInstalarZip) diverge de tools/instalar.ps1 ($shaInstalar). Recrie o ZIP antes de compilar."
    }
} finally {
    $pacote.Dispose()
}

$compilador = Join-Path $env:SystemRoot 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compilador -PathType Leaf)) { throw 'Compilador C# local do .NET Framework nao encontrado.' }
foreach ($fonte in 'Programa.cs','Instalacao.cs','Instalador.manifest') {
    if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot $fonte) -PathType Leaf)) {
        throw "Fonte do instalador ausente em tools/installer: $fonte"
    }
}
if (!$Saida) { $Saida = Join-Path $PSScriptRoot '../../artifacts/instaladores/gerados' }
$raizSaida = (New-Item -Path $Saida -ItemType Directory -Force).FullName
$modo = if ($SemAssinaturaParaEnsaio) { 'ensaio-sem-assinatura' } else { 'assinado' }
$identificador = [datetime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8)
$pastaCompilacao = (New-Item -Path (Join-Path $raizSaida "$publicacao-$modo-$identificador") -ItemType Directory).FullName
$info = Join-Path $pastaCompilacao 'PacoteInfo.g.cs'
$dados = @"
using System.Reflection;
using System.Runtime.Versioning;
[assembly: TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyTitle("TRICHESMEP Hidro - Autodesk Revit 2023")]
[assembly: AssemblyDescription("Instalador oficial por usuario")]
[assembly: AssemblyCompany("Triches Engenharia")]
[assembly: AssemblyProduct("TRICHESMEP Hidro")]
[assembly: AssemblyVersion("$versaoPe")]
[assembly: AssemblyFileVersion("$versaoPe")]
[assembly: AssemblyInformationalVersion("$versaoPe")]
internal static class PacoteInfo
{
    internal const string Versao = "$Versao";
    internal const string VersaoPublica = "$VersaoPublica";
    internal const int RevisaoPublica = $RevisaoPublica;
    internal const string ShaZip = "$($ShaZip.ToUpperInvariant())";
    internal const string ShaWebView2 = "$runtimeFixado";
}
"@
[IO.File]::WriteAllText($info, $dados, [Text.Encoding]::ASCII)

$exe = Join-Path $pastaCompilacao $nome
$emCompilacao = (New-Item -Path (Join-Path $pastaCompilacao 'em-compilacao') -ItemType Directory).FullName
$temporario = Join-Path $emCompilacao $nome
$opcoes = @(
    '/nologo','/optimize+','/target:winexe','/platform:x64','/codepage:65001',
    '/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.IO.Compression.dll',
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'Instalador.manifest')),
    ('/resource:' + $zip + ',PacoteOficial.zip,private'),
    ('/resource:' + $runtime + ',WebView2EvergreenX64.exe,private'),
    ('/out:' + $temporario), (Join-Path $PSScriptRoot 'Programa.cs'), (Join-Path $PSScriptRoot 'Instalacao.cs'), $info
)
try {
    & $compilador @opcoes
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar o executavel: $LASTEXITCODE" }
    $pe = [Diagnostics.FileVersionInfo]::GetVersionInfo($temporario)
    if ($pe.FileVersion -cne $versaoPe -or $pe.ProductVersion -cne $versaoPe -or $pe.OriginalFilename -cne $nome) {
        throw "Metadados PE divergentes: FileVersion=$($pe.FileVersion), ProductVersion=$($pe.ProductVersion), OriginalFilename=$($pe.OriginalFilename)"
    }
    $assinatura = if ($SemAssinaturaParaEnsaio) {
        $ensaio = Get-AuthenticodeSignature -LiteralPath $temporario
        if ($ensaio.Status -ne 'NotSigned') { throw "O EXE de ensaio deveria estar sem assinatura ($($ensaio.Status))." }
        $ensaio
    } else {
        AssinarExecutavel $temporario $SignTool $impressao $ArmazenamentoCertificado $servidor
    }
    $hash = (Get-FileHash -LiteralPath $temporario -Algorithm SHA256).Hash
    [IO.File]::Move($temporario, $exe)
} finally {
    if ([IO.File]::Exists($temporario)) { [IO.File]::Delete($temporario) }
    [IO.Directory]::Delete($emCompilacao)
}
$recibo = [ordered]@{
    Versao = $Versao
    VersaoPublica = $VersaoPublica
    RevisaoPublica = $RevisaoPublica
    FileVersion = $versaoPe
    Modo = $modo
    EXE = $exe
    SHA256_EXE = $hash
    SHA256_ZIP = $ShaZip.ToUpperInvariant()
    SHA256_instalar_ps1 = $shaInstalar
    SHA256_WebView2 = $runtimeFixado
    Assinatura_WebView2 = [string]$assinaturaRuntime.Status
    Assinatura_EXE = [string]$assinatura.Status
    Thumbprint_EXE = $assinatura.SignerCertificate.Thumbprint
    Thumbprint_Carimbo = $assinatura.TimeStamperCertificate.Thumbprint
    ServidorCarimbo = if ($servidor) { $servidor.AbsoluteUri } else { $null }
}
$recibo | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $pastaCompilacao 'compilacao.json') -Encoding UTF8
[IO.File]::WriteAllText((Join-Path $pastaCompilacao ($nome + '.sha256')), "$hash  $nome" + [Environment]::NewLine, [Text.Encoding]::ASCII)
[pscustomobject]$recibo
