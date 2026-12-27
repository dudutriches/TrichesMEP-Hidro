# Compila o comando da familia Shaft_Sugerido_TrichesMEP e, so com -Ponte, manda um pedido ao Revit 2023 aberto.
# Mesmo desenho de tests\nativo\integracao (testar.ps1 e enviar.ps1). Ordem dos modos e recibos: LEIA-ME.md.
# So ASCII: o PowerShell 5.1 le .ps1 sem BOM como ANSI.
[CmdletBinding(DefaultParameterSetName = 'Executar')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Executar')][string]$Ponte,
    [Parameter(Mandatory, ParameterSetName = 'Executar')][ValidateSet('preparar', 'construir', 'verificar')][string]$Modo,
    # preparar: a RFA irma, opcional.
    [Parameter(ParameterSetName = 'Executar')][string]$FamiliaIrma,
    # verificar: o construcao.json; a RFA fica ao lado dele.
    [Parameter(ParameterSetName = 'Executar')][string]$Construcao,
    # Outra pasta autorizada pela Ponte, para a execucao nao ficar no perfil do usuario. Padrao: a propria Ponte.
    [Parameter(ParameterSetName = 'Executar')][string]$Raiz,
    # construir: separa a saida da pasta autorizada de execucao da DLL.
    [Parameter(ParameterSetName = 'Executar')][string]$PastaSaida,
    [Parameter(Mandatory, ParameterSetName = 'Compilar')][switch]$SomenteCompilar,
    [string]$PastaLocal,
    [string]$PastaRevit = (Join-Path $env:ProgramFiles 'Autodesk\Revit 2023')
)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object Text.UTF8Encoding $false
if (!$PastaLocal) { $PastaLocal = Join-Path $PSScriptRoot '..\..\.local\ensaios-revit\familia-shaft' }

# O pedido e montado antes de compilar: caminho errado nao chega ao Revit.
if (!$SomenteCompilar) {
    $enviar = (Get-Item -LiteralPath (Join-Path $Ponte 'send.ps1')).FullName
    if (!$Raiz) { $Raiz = $Ponte }
    $base = Get-Item -LiteralPath $Raiz -Force
    if ($base.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'A pasta da execucao nao pode ficar num link.' }
    $pedido = [ordered]@{ modo = $Modo }
    if ($FamiliaIrma) { $pedido.familiaIrma = (Get-Item -LiteralPath $FamiliaIrma).FullName }
    if ($Modo -eq 'verificar') {
        if (!$Construcao) { throw 'Informe -Construcao, com o construcao.json da RFA a verificar.' }
        $feita = Get-Item -LiteralPath $Construcao
        $dados = [IO.File]::ReadAllText($feita.FullName, $utf8) | ConvertFrom-Json
        if (!$dados.ok) { throw 'A construcao foi reprovada: nao ha RFA para verificar.' }
        $pedido.rfa = (Get-Item -LiteralPath (Join-Path $feita.DirectoryName $dados.rfa)).FullName
        $pedido.sha256 = $dados.sha256
    }
}

# Nome novo a cada compilacao: o Revit nao recarrega na mesma sessao uma DLL de nome repetido.
$id = [Guid]::NewGuid().ToString('N')
if ($PastaSaida) {
    if ($Modo -ne 'construir') { throw '-PastaSaida so se aplica a construir.' }
    $destino = Get-Item -LiteralPath $PastaSaida -Force
    if (!$destino.PSIsContainer -or ($destino.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Use uma pasta de saida existente e sem link.' }
    $pedido.saida = Join-Path $destino.FullName "shaft-$id"
}
$local = (New-Item -ItemType Directory -Path (Join-Path $PastaLocal $id)).FullName
$dll = Join-Path $local "ShaftFamilia_$id.dll"
$fontes = 'Comando.cs', 'Preparar.cs', 'Construir.cs', 'Verificar.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:library /platform:x64 /warnaserror+ /codepage:65001 "/out:$dll" `
    "/r:$PastaRevit\RevitAPI.dll" "/r:$PastaRevit\RevitAPIUI.dll" /r:System.Web.Extensions.dll $fontes
if ($LASTEXITCODE) { throw 'A compilacao do comando da familia falhou.' }
if ($SomenteCompilar) { return $dll }

# Nada e apagado: a pasta guarda a DLL, o pedido e a saida do comando.
$execucao = (New-Item -ItemType Directory -Path $base.FullName -Name "shaft-$id").FullName
$copia = Join-Path $execucao "ShaftFamilia_$id.dll"
[IO.File]::Copy($dll, $copia)
[IO.File]::WriteAllText((Join-Path $execucao 'pedido.json'), ($pedido | ConvertTo-Json), $utf8)

# Sem -ExpectedDocument, send.ps1 fixa a sessao e o documento ativo do momento: o usuario pode ter documentos abertos.
$texto = (& $enviar -Dll $copia -Root $execucao -AsJson) -join "`r`n"
$arquivo = Join-Path $local 'recibo-da-ponte.json'
[IO.File]::WriteAllText($arquivo, $texto, $utf8)
Write-Host "Recibo da Ponte: $arquivo"
if ($PastaSaida) { Write-Host "Saida do comando: $($pedido.saida)" }
else { Write-Host "Saida do comando: $execucao\saida" }
$recibo = $texto | ConvertFrom-Json
if ($recibo.status -cne 'complete') { throw "Ponte: $($recibo.status) $($recibo.id) $($recibo.exception)" }
$resultado = $recibo.result | ConvertFrom-Json
if ($recibo.dll -ne $copia -or $recibo.root -ne $execucao -or $resultado.modo -cne $Modo) { throw 'O recibo nao e deste pedido.' }

foreach ($nota in $resultado.notas) { Write-Host "NOTA $nota" }
foreach ($c in $resultado.conferencias) {
    if ($c.resultado -cne 'OK') { Write-Host "FALHA $($c.conferencia): $($c.medido | ConvertTo-Json -Compress -Depth 6)" }
}
if ($Modo -eq 'preparar') { Write-Host "Tecnica indicada: $($resultado.tecnicaIndicada). No construtor: $($resultado.tecnicaDoConstrutor)." }
if ($resultado.ok -isnot [bool] -or !$resultado.ok) {
    throw "Reprovado no modo ${Modo}: $($resultado.reprovadas) conferencias, $(@($resultado.avisos).Count) avisos. $($resultado.erro)"
}
$recibo.result
