param(
    [Parameter(Mandatory = $true)][ValidatePattern('^[a-z0-9-]+$')][string]$Recibo,   # prefixo dos recibos deste passo
    [string]$Passos = '',                             # passos de entrada.ps1; vazio = so ler o estado
    [string]$Pedido = '',                             # pedido extra pela Ponte antes de ler o estado
    [int]$Processo = 0,                               # PID do Revit; sem ele, o unico Revit aberto
    [ValidatePattern('^[a-z0-9-]*$')][string]$Doc = '' # modelo de local.json para o pedido de estado (o -Pedido leva o seu)
)
# Um passo de ensaio: entrada real opcional, pedido opcional, e uma linha com o estado da sessao e da captura.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
. (Join-Path $PSScriptRoot 'Local.ps1')
# Recibo repetido para antes da entrada real: senao o clique sai de novo e fica sem leitura de estado.
$ja = @('-entrada.entrada.txt', '-pedido.json', '-estado.json' | Where-Object { Test-Path -LiteralPath (Join-Path $Registros "recibos\$Recibo$_") })
if ($ja) { throw "Recibo ja existe: $Recibo$($ja[0])" }
# Soltura recusada sai mesmo sem ABORTADO: a tecla ou o botao pode ter ficado preso para os passos seguintes.
if ($Passos) { & .\entrada.ps1 -Passos $Passos -Processo $Processo -Recibo "$Recibo-entrada" | Where-Object { $_ -match 'ABORTADO|SOLTURA RECUSADA' } }
if ($Pedido) {
    $j = (& .\ponte.ps1 -Pedido $Pedido -Recibo "$Recibo-pedido") | ConvertFrom-Json
    if (-not $j.ok) { "  PEDIDO FALHOU: " + $j.erro.Substring(0, [Math]::Min(500, $j.erro.Length)) }
    Start-Sleep -Milliseconds 700
}
$k = (& .\ponte.ps1 -Pedido ('{"modo":"estado"' + $(if ($Doc) { ',"doc":"' + $Doc + '"' }) + '}') -Recibo "$Recibo-estado") | ConvertFrom-Json
$d = $k.detalhe
$c = $d.captura
"  ativa={0} fixado={1} opcao={2} ({3}/{4}) destino=({5:N1};{6:N1}) desenhada={7} montagens={8}" -f $k.sessao.ativa, $k.sessao.fixado,
    $k.sessao.opcao, ($d.indice + 1), $d.quantidade, $(if ($d.destinoMm) { $d.destinoMm[0] }), $(if ($d.destinoMm) { $d.destinoMm[1] }),
    $k.previa.quadroAtualDesenhado, $k.sessao.montagens
if ($c) { "  captura: tubo={0}:{1} rotas=[{2}] recusa={3}" -f $c.tubo, $c.conector, ($c.rotas -join ','), $c.recusa } else { "  captura: nenhuma (candidatas=$($d.pontasCandidatas))" }
if ($k.sessao.erro) { "  erro: $($k.sessao.erro)" }
"  modelo: {0} elementos / {1} tubos" -f $k.contagem.elementos, $k.contagem.tubos
