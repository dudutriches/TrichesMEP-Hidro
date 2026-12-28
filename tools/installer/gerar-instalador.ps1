# Inno Setup 6. A pasta publicar recebe apenas o EXE e SHA256SUMS.txt.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Versao,
    [Parameter(Mandatory)][ValidateRange(1,65535)][int]$RevisaoAssembly,
    [Parameter(Mandatory)][string]$WebView2,
    [ValidateRange(1,99)][int]$RevisaoPacote = 1,
    [string]$CompiladorInno = 'ISCC.exe',
    [string]$DotNet = 'dotnet',
    [string]$Saida,
    [switch]$Desenvolvimento
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
function Hash([string]$arquivo) { (Get-FileHash -LiteralPath $arquivo -Algorithm SHA256).Hash }

# O desenho e o mesmo do botao Ferramentas MEP. O assistente usa as proporcoes do TrichesDoc.
function MontarIdentidade([string]$pasta) {
    Add-Type -AssemblyName System.Drawing
    $icones = "$repo/src/TrichesMEP.Hidro/Icons"
    $fonte = [Drawing.Image]::FromFile("$icones/originais/ferramentas-mep.png")
    try {
        foreach ($painel in @(@('lateral',240,459,201), @('cabecalho',140,140,111))) {
            $nome,$largura,$altura,$lado = $painel
            $tela = [Drawing.Bitmap]::new($largura,$altura)
            $g = [Drawing.Graphics]::FromImage($tela)
            try {
                $g.Clear([Drawing.Color]::White)
                $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $g.DrawImage($fonte,[int](($largura-$lado)/2),[int](($altura-$lado)/2),$lado,$lado)
                $tela.Save("$pasta/$nome.png",[Drawing.Imaging.ImageFormat]::Png)
            } finally { $g.Dispose(); $tela.Dispose() }
        }
    } finally { $fonte.Dispose() }

    # ICO com as tres resolucoes PNG presentes no repositorio.
    $tamanhos = 16,32,128
    $ico = [IO.BinaryWriter]::new([IO.File]::Create("$pasta/Hidro.ico"))
    try {
        $ico.Write([uint16]0); $ico.Write([uint16]1); $ico.Write([uint16]$tamanhos.Count)
        $inicio = 6 + 16 * $tamanhos.Count
        foreach ($lado in $tamanhos) {
            $bytes = (Get-Item -LiteralPath "$icones/ferramentas-mep_$lado.png").Length
            $ico.Write([byte]$lado); $ico.Write([byte]$lado); $ico.Write([uint16]0)
            $ico.Write([uint16]1); $ico.Write([uint16]32)
            $ico.Write([uint32]$bytes); $ico.Write([uint32]$inicio)
            $inicio += $bytes
        }
        foreach ($lado in $tamanhos) { $ico.Write([IO.File]::ReadAllBytes("$icones/ferramentas-mep_$lado.png")) }
    } finally { $ico.Dispose() }
}

$runtime = (Get-Item -LiteralPath $WebView2).FullName
$assinatura = Get-AuthenticodeSignature -LiteralPath $runtime
if ($assinatura.Status -ne 'Valid' -or $assinatura.SignerCertificate.Subject -notmatch '(^|,\s*)CN=Microsoft Corporation(,|$)' -or
    (Get-Item -LiteralPath $runtime).VersionInfo.OriginalFilename -notmatch '^(MicrosoftEdgeUpdateSetup|MicrosoftEdgeWebview2Setup)\.exe$') {
    throw 'Informe o Evergreen Bootstrapper do WebView2 com assinatura Microsoft valida.'
}
$inno = (Get-Command $CompiladorInno -CommandType Application).Source
$commit = git -C $repo rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Commit de origem ausente.' }
$data = Get-Date -Format 'yyyyMMdd'
$revisao = $Versao + '_' + $data + '_r' + $RevisaoPacote.ToString('D2')
if (!$Saida) { $Saida = "$repo/artifacts/inno/$revisao" }
if (Test-Path -LiteralPath $Saida) { throw "Escolha uma pasta nova em -Saida: $Saida" }
$destino = (New-Item -ItemType Directory -Path $Saida).FullName
$pacote = "$destino/pacote"
$opcoes = @('-Versao',$Versao,'-Data',$data,'-RevisaoPacote',$RevisaoPacote,'-RevisaoAssembly',$RevisaoAssembly,
    '-DotNet',$DotNet,'-Saida',$pacote)
if ($Desenvolvimento) { $opcoes += '-Desenvolvimento' }
& "$env:SystemRoot/System32/WindowsPowerShell/v1.0/powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$repo/tools/empacotar.ps1" @opcoes
if ($LASTEXITCODE -ne 0) { throw 'Falha no empacotador do Hidro.' }
foreach ($nome in 'TrichesMEP.Hidro.dll','TrichesMEP.Hidro.Core.dll') {
    $binario = Get-Item -LiteralPath "$pacote/$revisao/$nome"
    if (!$Desenvolvimento -and $binario.VersionInfo.ProductVersion -cne "$Versao+$commit") {
        throw "O binario $nome diverge da versao e do commit."
    }
}
$stage = (New-Item -ItemType Directory -Path "$destino/compilacao").FullName
$conteudo = (New-Item -ItemType Directory -Path "$stage/conteudo").FullName
Copy-Item -LiteralPath "$pacote/loader","$pacote/$revisao" -Destination $conteudo -Recurse
Copy-Item -LiteralPath "$repo/tools/instalar.ps1" -Destination $conteudo
$zip = "$destino\pacote.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($conteudo,$zip)
$pe = "$Versao.$RevisaoPacote"
$info = @"
using System.Reflection;
[assembly: AssemblyCompany("Triches Engenharia")]
[assembly: AssemblyTitle("Manutencao do TrichesMEP Hidro para Revit 2023")]
[assembly: AssemblyVersion("$pe")]
[assembly: AssemblyFileVersion("$pe")]
[assembly: AssemblyInformationalVersion("$Versao+$commit")]
internal static class PacoteInfo
{
    internal static readonly string Versao = "$revisao";
    internal const string ShaZip = "$(Hash $zip)";
    internal const string ShaWebView2 = "$(Hash $runtime)";
    internal const string ShaAddin = "$(Hash "$conteudo/loader/TrichesMEP.Hidro.addin")";
    internal const string ShaLoader = "$(Hash "$conteudo/loader/TrichesMEP.Hidro.Loader.dll")";
    internal const string ShaManifesto = "$(Hash "$conteudo/$revisao/manifesto.sha256")";
}
"@
[IO.File]::WriteAllText("$stage/PacoteInfo.cs",$info,[Text.Encoding]::ASCII)
MontarIdentidade $stage
$motor = "$stage\Manutencao.exe"
$parametros = @('/nologo','/optimize+','/target:winexe','/platform:x64','/codepage:65001',
    '/reference:System.IO.Compression.dll',"/win32manifest:$PSScriptRoot\Instalador.manifest",
    "/resource:$zip,PacoteOficial.zip,private",("/resource:" + $runtime + ',WebView2EvergreenX64.exe,private'),
    "/out:$motor","$PSScriptRoot\Instalacao.cs","$PSScriptRoot\Manutencao.cs","$stage\PacoteInfo.cs")
& "$env:SystemRoot/Microsoft.NET/Framework64/v4.0.30319/csc.exe" @parametros
if ($LASTEXITCODE -ne 0) { throw 'Falha na compilacao do motor do Hidro.' }
& $inno '/Q' "/DVERSAO=$Versao" "/DVERSAO_PE=$pe" "/DPASTA=$stage" "$PSScriptRoot\TrichesMEP-Hidro.iss"
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o assistente Inno Setup.' }
$nomeExe = "TrichesMEP-Hidro-$Versao-Revit2023-x64.exe"
$exe = Get-Item -LiteralPath "$stage/$nomeExe"
if ($exe.VersionInfo.ProductVersion.Trim() -cne $Versao -or $exe.VersionInfo.FileVersion.Trim() -cne $pe) {
    throw 'Versao incorreta no instalador.'
}
if (!$Desenvolvimento -and ((git -C $repo rev-parse HEAD) -cne $commit -or (git -C $repo status --porcelain))) {
    throw 'A origem mudou durante a compilacao.'
}
$modo = if ($Desenvolvimento) { 'ensaio' } else { 'publicar' }
$saidaFinal = (New-Item -ItemType Directory -Path "$destino/$modo").FullName
Copy-Item -LiteralPath $exe.FullName -Destination $saidaFinal
$hash = (Hash "$saidaFinal/$nomeExe").ToLowerInvariant()
[IO.File]::WriteAllText("$saidaFinal/SHA256SUMS.txt","$hash  $nomeExe" + [Environment]::NewLine,[Text.Encoding]::ASCII)
Write-Host "$revisao ($commit) - $saidaFinal"
Write-Host "$hash  $nomeExe"
