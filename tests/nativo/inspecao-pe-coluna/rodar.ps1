param(
    [Parameter(Mandatory)][string]$ModeloBase,
    [Parameter(Mandatory)][string]$PastaQa,
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$Evidencia,
    [string]$PastaBuild,
    [int[]]$Pares,
    [double[]]$ComprimentosComInterferencia = @(),
    [switch]$SomenteCatalogo,
    [switch]$Horizontal,
    [string]$PastaRevit = (Join-Path $env:ProgramFiles 'Autodesk/Revit 2023')
)
# PastaQa deve estar em uma base permitida da Ponte. A cópia é aberta em segundo plano e fechada sem salvar.
# Em -Pares, informe coluna e coletor de cada rede. O modelo fonte precisa estar aberto para a leitura das ligações.
$ErrorActionPreference = 'Stop'
if ($Horizontal -and ($Pares -or $SomenteCatalogo)) { throw 'Use -Horizontal com a pasta do build para ensaiar as inspecoes em planta.' }
. (Join-Path $PSScriptRoot '../ExecutarSondaEmCopia.ps1')
$destino = Preparar-EvidenciaDaSonda $Evidencia $ModeloBase {
    param($r)
    ($r.catalogo.tipo -is [string] -and $r.catalogo.Junctions -is [array] -and $r.catalogo.Elbows -is [array] -and
        $r.catalogo.Caps -is [array] -and $r.catalogo.tampoesCarregados -is [array]) -or
        ($r.ensaiado -is [bool] -and $r.casos -is [array] -and $r.fontePreservada -is [bool] -and $r.copiaRestaurada -is [bool])
}
$id = [Guid]::NewGuid().ToString('N')
$pasta = (New-Item -ItemType Directory -Path (Join-Path $PastaQa "inspecao-$id")).FullName
$fontes = @((Join-Path $PSScriptRoot 'Sonda.cs'), (Join-Path $PSScriptRoot 'SondaSelecao.cs'), (Join-Path $PSScriptRoot 'SondaHorizontal.cs'))
$sonda = Join-Path $pasta "SondaInspecao_$id.dll"
$csc = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $csc /nologo /target:library /platform:x64 /codepage:65001 "/out:$sonda" "/r:$PastaRevit/RevitAPI.dll" "/r:$PastaRevit/RevitAPIUI.dll" /r:System.Web.Extensions.dll @fontes
if ($LASTEXITCODE) { throw 'Falha na compilação da sonda.' }
if (!$SomenteCatalogo) {
    if (!$PastaBuild) { throw 'Informe a pasta de build do Hidro.' }
    foreach ($nome in 'TrichesMEP.Hidro.Core.dll','TrichesMEP.Hidro.dll') {
        Copy-Item -LiteralPath (Join-Path $PastaBuild $nome) -Destination $pasta
    }
}
if ($Horizontal) { [IO.File]::WriteAllText((Join-Path $pasta 'horizontal.txt'), '1') }
$copia = Join-Path $pasta 'Inspecao-QA.rvt'
if ($Pares) {
    if ($Pares.Count -notin 4,6) { throw 'Informe dois pares coluna/coletor e, opcionalmente, o par da montagem manual de referência.' }
    @{ pares = $Pares; fonte = (Resolve-Path -LiteralPath $ModeloBase).Path; comprimentosComInterferencia = $ComprimentosComInterferencia } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $pasta 'pares.json') -Encoding utf8
}
$resultado = Executar-SondaEmCopia -ModeloBase $ModeloBase -Copia $copia -Ponte $Ponte -Sonda $sonda -Destino $destino
if (!$resultado.aprovado) { throw "Ensaio reprovado. Consulte $($destino.Caminho)." }
