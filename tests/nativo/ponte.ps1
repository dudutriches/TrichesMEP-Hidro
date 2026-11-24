param(
    [Parameter(Mandatory = $true)][string]$Pedido,   # JSON do pedido, ex.: '{"modo":"estado"}'
    [Parameter(Mandatory = $true)][ValidatePattern('^[a-z0-9-]+$')][string]$Recibo,
    [string]$Dll = '',
    [int]$TimeoutSeconds = 60
)
# Envia um pedido ao harness de robustez pela Ponte e guarda o recibo completo. Nao injeta entrada.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Local.ps1')
# DLLs compiladas, pedido e copias QA ficam na pasta de execucao (a Ponte so executa de pastas autorizadas).
# Recibos e logs ficam em .local, fora do git.
if (-not $Dll) { $Dll = (Get-ChildItem -LiteralPath $Execucao -Filter 'HidroQaRobustez20261113R*.dll' | Where-Object { $_.BaseName -match '^HidroQaRobustez20261113R[1-9][0-9]{0,8}$' } | Sort-Object { [int]($_.BaseName -replace '.*R', '') } | Select-Object -Last 1).FullName }
if (-not $Dll) { throw "Nenhuma DLL do harness em $Execucao. Rode compilar.ps1." }
$recibos = Join-Path $Registros 'recibos'
New-Item -ItemType Directory -Force $recibos | Out-Null
$arquivo = Join-Path $recibos ($Recibo + '.json')
if (Test-Path -LiteralPath $arquivo) { throw "Recibo ja existe: $Recibo" }
[IO.File]::WriteAllText((Join-Path $Execucao 'pedido.json'), $Pedido, (New-Object Text.UTF8Encoding $false))
$linhas = @(& (Join-Path $Local.ponte 'send.ps1') -Dll $Dll -Root $Execucao -TimeoutSeconds $TimeoutSeconds)
$resultado = $linhas | Where-Object { $_ -like 'result=*' } | Select-Object -Last 1
if (-not $resultado) { $linhas; throw 'Sem resultado nativo' }
$texto = $resultado.Substring(7)
[IO.File]::WriteAllText($arquivo, $texto, (New-Object Text.UTF8Encoding $false))
$texto
