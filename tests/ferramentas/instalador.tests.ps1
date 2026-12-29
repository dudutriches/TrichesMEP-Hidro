# Gera o instalador de ensaio a partir da arvore atual e o roda em perfis temporarios, sem registro e sem a pasta do Revit.
# Codigo 3: pulado, porque falta na maquina uma ferramenta que so quem gera a versao precisa ter.
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tests\ferramentas\instalador.tests.ps1
param(
    [string]$DotNet = 'dotnet',
    [string]$PastaInno = '',
    [string]$BaseTemporaria = [IO.Path]::GetTempPath()
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$programas = ${env:ProgramFiles(x86)}

$pastas = if ($PastaInno) { $PastaInno } else { "$env:LOCALAPPDATA\Programs\Inno Setup 6", "$programas\Inno Setup 6", "$env:ProgramFiles\Inno Setup 6" }
$inno = $pastas | ForEach-Object { Join-Path $_ 'ISCC.exe' } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (!$inno) { Write-Host 'PULADO: o Inno Setup 6 nao esta nesta maquina.'; exit 3 }
# O Edge traz o mesmo instalador da Microsoft que o gerador aceita.
$webView2 = Get-ChildItem -Path "$programas\Microsoft\EdgeUpdate\*\MicrosoftEdgeUpdateSetup.exe" -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime | Select-Object -Last 1
if (!$webView2) { Write-Host 'PULADO: o instalador do Microsoft Edge WebView2 nao esta nesta maquina.'; exit 3 }

# Nome curto: o caminho dos perfis precisa caber em 260 caracteres.
$dir = (New-Item -ItemType Directory -Path (Join-Path $BaseTemporaria ('hi' + [Guid]::NewGuid().ToString('N').Substring(0, 4)))).FullName
Write-Host "Ensaio em $dir. A pasta fica se algo falhar."
$gerado = "$dir\g"
& "$repo\tools\installer\gerar-instalador.ps1" -Versao 0.0.2 -RevisaoAssembly 1 -WebView2 $webView2.FullName -CompiladorInno $inno -DotNet $DotNet -Saida $gerado -Desenvolvimento
$exe = (Get-Item -Path "$gerado\ensaio\*.exe").FullName
$versao = (Get-ChildItem -LiteralPath "$gerado\compilacao\conteudo" -Directory | Where-Object Name -ne 'loader').Name

# A versao anterior e o mesmo pacote com outro nome e outro Loader.
$anterior = '0.0.1_20200101_r01'
Copy-Item -LiteralPath "$gerado\compilacao\conteudo" -Destination "$dir\a" -Recurse
Rename-Item -LiteralPath "$dir\a\$versao" -NewName $anterior
[IO.File]::WriteAllText("$dir\a\loader\TrichesMEP.Hidro.Loader.dll", 'loader da versao anterior')
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory("$dir\a", "$dir\a.zip")

& "$repo\tools\installer\testar-executavel.ps1" -Inno -Exe $exe -Zip "$gerado\pacote.zip" -Versao $versao -ZipAnterior "$dir\a.zip" -VersaoAnterior $anterior -PastaResultados $dir
Remove-Item -LiteralPath $dir -Recurse
exit 0
