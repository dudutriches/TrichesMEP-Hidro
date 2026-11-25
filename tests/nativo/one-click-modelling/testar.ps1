param(
    [Parameter(Mandatory)][string]$PastaBuild,
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$PastaQa,
    [Parameter(Mandatory)][string]$Evidencias,
    [string]$Revit = 'C:\Program Files\Autodesk\Revit 2023'
)
$ErrorActionPreference = 'Stop'
$execucao = Join-Path $PastaQa ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $execucao | Out-Null
$core = Join-Path $execucao 'TrichesMEP.Hidro.Core.dll'
$addin = Join-Path $execucao 'TrichesMEP.Hidro.dll'
foreach ($dll in @($core, $addin)) {
    Copy-Item -LiteralPath (Join-Path $PastaBuild (Split-Path -Leaf $dll)) -Destination $dll
}
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$refs = @($core, $addin, (Join-Path $Revit 'RevitAPI.dll'), (Join-Path $Revit 'RevitAPIUI.dll'),
    (Join-Path $wpf 'PresentationFramework.dll'), (Join-Path $wpf 'PresentationCore.dll'),
    (Join-Path $wpf 'WindowsBase.dll'), 'System.Xaml.dll', 'System.Web.Extensions.dll')
$bibliotecas = $refs | ForEach-Object { "/r:$_" }
$sonda = Join-Path $execucao ('QaOneClick_' + (Split-Path -Leaf $execucao) + '.dll')
& (Join-Path $framework 'csc.exe') /nologo /target:library /codepage:65001 /platform:x64 "/out:$sonda" @bibliotecas (Join-Path $PSScriptRoot 'TaskCommand.cs')
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o ensaio nativo.' }
$resposta = @(& (Join-Path $Ponte 'send.ps1') -Dll $sonda -Root $execucao -TimeoutSeconds 60)
$linha = $resposta | Where-Object { $_ -like 'result=*' } | Select-Object -Last 1
if (!($resposta -contains 'status=complete') -or !$linha) { throw ($resposta -join [Environment]::NewLine) }
$dados = $linha.Substring(7) | ConvertFrom-Json
if (!$dados.ok) { throw $linha }
$dados | Add-Member -NotePropertyName sha256 -NotePropertyValue @{
    core = (Get-FileHash -LiteralPath $core).Hash; addin = (Get-FileHash -LiteralPath $addin).Hash
}
New-Item -ItemType Directory -Force $Evidencias | Out-Null
$dados | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Evidencias 'qa-one-click-urbita.json') -Encoding UTF8
foreach ($nome in 'planta','isometrica','cozinha') {
    Copy-Item -LiteralPath (Join-Path $execucao ($nome + '.png')) -Destination (Join-Path $Evidencias ("qa-urbita-$nome.png"))
}
$dados | ConvertTo-Json -Depth 12
