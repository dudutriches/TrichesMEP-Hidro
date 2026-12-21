[CmdletBinding(DefaultParameterSetName = 'Executar')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Executar')][string]$Ponte,
    [Parameter(Mandatory, ParameterSetName = 'Compilar')][switch]$SomenteCompilar,
    [string]$PastaBuild,
    [string]$PastaRevit = (Join-Path $env:ProgramFiles 'Autodesk\Revit 2023')
)
$ErrorActionPreference = 'Stop'
if (!$PastaBuild) { $PastaBuild = Join-Path $PSScriptRoot '..\..\..\src\TrichesMEP.Hidro\bin\Release\net48' }
$hidro = (Get-Item -LiteralPath (Join-Path $PastaBuild 'TrichesMEP.Hidro.dll')).FullName
$core = (Get-Item -LiteralPath (Join-Path $PastaBuild 'TrichesMEP.Hidro.Core.dll')).FullName
$id = [Guid]::NewGuid().ToString('N')
$nome = "HidroIntegracao_$id"
$local = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot "..\..\..\.local\ensaios-revit\integracao\$id")).FullName
$dll = Join-Path $local "$nome.dll"
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:library /platform:x64 /warnaserror+ /codepage:65001 "/out:$dll" `
    "/r:$PastaRevit\RevitAPI.dll" "/r:$PastaRevit\RevitAPIUI.dll" /r:System.Web.Extensions.dll `
    "/resource:$hidro,Hidro.dll" "/resource:$core,Core.dll" (Join-Path $PSScriptRoot 'TaskCommand.cs')
if ($LASTEXITCODE) { throw 'A compilacao da sonda falhou.' }
if ($SomenteCompilar) { return $dll }

& (Join-Path $PSScriptRoot 'enviar.ps1') -Ponte $Ponte -PastaLocal $local
