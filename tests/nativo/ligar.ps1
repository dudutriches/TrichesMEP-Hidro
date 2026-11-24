param(
    [Parameter(Mandatory = $true)][string]$Recibo,    # prefixo dos recibos
    [Parameter(Mandatory = $true)][int]$Tubo,         # tubo de origem (porta 1)
    [Parameter(Mandatory = $true)][int]$Alvo,         # tubo cuja ponta 0 deve receber o ramal
    [Parameter(Mandatory = $true)][int]$X,            # pixel fisico junto da ponta alvo
    [Parameter(Mandatory = $true)][int]$Y,
    [int]$Processo = 0,                               # PID do Revit; sem ele, o unico Revit aberto
    [ValidatePattern('^[a-z0-9-]*$')][string]$Doc = '' # modelo de local.json; vazio = copia QA principal
)
# Ensaio completo de ligacao: inicia na origem, aproxima o cursor da ponta alvo, clica, confirma com Enter e confere a rede.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
. (Join-Path $PSScriptRoot 'Local.ps1')
# Cada entrada real so sai se o passo anterior deu certo: senao o clique e o Enter iriam para o documento ativo.
$d = if ($Doc) { ',"doc":"' + $Doc + '"' } else { '' }
$e = (& .\ponte.ps1 -Pedido ('{"modo":"estado"' + $d + '}') -Recibo "$Recibo-00-antes") | ConvertFrom-Json
if (-not $e.ok) { throw "Estado falhou; nenhuma entrada enviada: $($e.erro)" }
$antes = $e.contagem
$j = (& .\ponte.ps1 -Pedido ('{"modo":"iniciar","tubo":' + $Tubo + ',"porta":1,"declividade":1' + $d + '}') -Recibo "$Recibo-01-iniciar") | ConvertFrom-Json
"iniciar ok=$($j.ok) $(if ($j.erro) { $j.erro.Substring(0, [Math]::Min(300, $j.erro.Length)) })"
if (-not $j.ok) { throw 'Iniciar falhou; nenhuma entrada enviada.' }
"cursor junto da ponta alvo:"
$s = & .\passo.ps1 -Recibo "$Recibo-02-captura" -Processo $Processo -Doc $Doc -Passos "frente; espera 400; move $($X - 60) $($Y + 14); espera 250; move $($X - 5) $($Y + 4); espera 900"
$s
if ($s -match 'ABORTADO') { throw 'Entrada abortada; clique e Enter nao enviados.' }
"clique:"
$s = & .\passo.ps1 -Recibo "$Recibo-03-clique" -Processo $Processo -Doc $Doc -Passos "frente; clique; espera 900"
$s
$c = Get-Content -LiteralPath (Join-Path $Registros "recibos\$Recibo-03-clique-estado.json") -Raw -Encoding UTF8 | ConvertFrom-Json
if ($s -match 'ABORTADO' -or -not ($c.ok -and $c.qaAtiva -and $c.sessao.ativa -and $c.sessao.fixado)) { throw 'Clique abortado ou destino nao fixado na QA; Enter nao enviado.' }
"Enter:"
& .\entrada.ps1 -Passos "frente; espera 300; tecla 13; espera 2500" -Processo $Processo -Recibo "$Recibo-04-enter" | Where-Object { $_ -match 'ABORTADO' }
$k = (& .\ponte.ps1 -Pedido ('{"modo":"estado","desdeId":' + $antes.maiorId + $d + '}') -Recibo "$Recibo-05-depois") | ConvertFrom-Json
"  sessao: ativa={0} montagens={1} erro={2}" -f $k.sessao.ativa, $k.sessao.montagens, $k.sessao.erro
"  modelo: {0}/{1} -> {2}/{3}" -f $antes.elementos, $antes.tubos, $k.contagem.elementos, $k.contagem.tubos
$k.tubosDesde | ForEach-Object { "    tubo {0}: {1}" -f $_.id, (($_.portas | ForEach-Object { "[{0}] ({1}) DN{2} conectada={3}" -f $_.id, ($_.xyzMm -join ' '), $_.dnMm, $_.conectada }) -join '  ') }
$l = (& .\ponte.ps1 -Pedido ('{"modo":"levantamento"' + $d + '}') -Recibo "$Recibo-06-levantamento") | ConvertFrom-Json
"  pontas ainda livres de {0} e {1}: {2}" -f $Tubo, $Alvo, (($l.pontasLivres | Where-Object { $_.tubo -eq $Tubo -or $_.tubo -eq $Alvo } | ForEach-Object { "$($_.tubo):$($_.porta)" }) -join ', ')
