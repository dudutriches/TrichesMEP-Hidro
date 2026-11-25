param(
    [Parameter(Mandatory)][string]$PastaQa,
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$PastaBuild,
    [Parameter(Mandatory)][ValidateSet('caixa','ralo')][string]$Sonda
)
$ErrorActionPreference = 'Stop'
$executor = Join-Path $PSScriptRoot 'rodar.ps1'
$argumentos = @{PastaQa=$PastaQa; Ponte=$Ponte; PastaBuild=$PastaBuild; Sonda=$Sonda}
$tag = (Get-Content -Raw -LiteralPath (Join-Path $PastaQa 'one-click-vista-ativa.txt')).Trim()
if ($tag -notmatch "^$Sonda-[0-9A-F]{24}$") { throw "A bancada aberta não corresponde a $Sonda." }
$recibos = Join-Path (Join-Path $PastaQa "vista-$tag") 'recibos'

function Etapa([string]$acao) {
    for ($tentativa=0; ; $tentativa++) {
        try { return ((& $executor @argumentos -Acao $acao) | ConvertFrom-Json) }
        catch {
            # A ponte só autoriza repetir uma ação quando confirmou que a retirou antes da execução.
            if ($tentativa -ge 2 -or "$_" -notmatch 'retirado da fila|não será executado') { throw }
            Start-Sleep -Milliseconds 500
        }
    }
}
function Quadro([int]$indice=-1) {
    $limite = [DateTime]::UtcNow.AddSeconds(40)
    do {
        $estado = Etapa 'estado'
        if (!$estado.ativa) { throw 'A sessão de comparação foi encerrada.' }
        if (($indice -lt 0 -or $estado.indice -eq $indice) -and $estado.revisao -gt 0 -and $estado.revisao -eq $estado.revisaoPreparada) {
            return $estado
        }
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $limite)
    throw "A vista não desenhou a alternativa esperada ($indice)."
}

$resultados = [Collections.Generic.List[object]]::new()
try {
    $arquivo = Get-ChildItem -LiteralPath $recibos -Filter '*-abrir.json' | Sort-Object Name | Select-Object -Last 1
    $abertura = Get-Content -Raw -Encoding UTF8 -LiteralPath $arquivo.FullName | ConvertFrom-Json
    $total = if ($Sonda -eq 'ralo') { [int]$abertura.matriz.opcoes } else { [int]$abertura.matriz.total }
    if ($total -lt 2 -or !$abertura.rollback -or !$abertura.fontesPreservadas) { throw 'O recibo de abertura da bancada é inválido.' }
    foreach ($vista in 'planta','3d') {
        if ($vista -eq '3d') { $null = Etapa 'abrir3d' }
        $estado = Quadro
        if ($vista -eq 'planta') { $vistaPlanta = $estado.vista }
        elseif ($estado.vista -eq $vistaPlanta) { throw 'A vista de desenho permaneceu na planta após abrir3d.' }
        $primeiro = [int]$estado.indice
        for ($passo=0; $passo -lt $total; $passo++) {
            $indice = ($primeiro+$passo) % $total
            if ($passo -gt 0) { $null = Etapa 'proxima'; $estado = Quadro $indice }
            $e = Etapa 'evidencia'
            $m = $e.montagem
            if ($m.indice -ne $indice -or $e.estado.vista -ne $estado.vista -or !$e.fontesPreservadas -or !$m.temporariosRevertidos) {
                throw "Alternativa $indice ($vista) sem confirmação de vista, opção ou rollback."
            }
            foreach ($tubo in $m.tubos) {
                if ($tubo.sistemaId -le 0 -or $tubo.dnMm -le 0 -or $tubo.afericaoNativa.comprimentoMm -le 0) {
                    throw "Tubo $($tubo.id) sem sistema, DN ou aferição nativa no índice $indice ($vista)."
                }
            }
            $arquivo = Get-ChildItem -LiteralPath $recibos -Filter '*-evidencia.json' | Sort-Object Name | Select-Object -Last 1
            $resultados.Add([pscustomobject]@{vista=$vista; indice=$indice; nome=$e.estado.nome; tubos=@($m.tubos).Count;
                joelhos=$m.joelhos; derivacoes=$m.derivacoes; pendencias=$m.pendencias; evidencia=$arquivo.Name})
        }
    }
}
finally {
    $fechamento = Etapa 'fechar'
    if (!($fechamento.vistaRestaurada -and $fechamento.selecaoRestaurada -and $fechamento.fontesPreservadas -and
          $fechamento.montagemRevertida -and $fechamento.mesmoModelo)) { throw 'O fechamento não confirmou a restauração da bancada.' }
}
$saida = Join-Path $recibos ("{0}-matriz.json" -f [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'))
[ordered]@{sonda=$Sonda; alternativasPorVista=$total; resultados=$resultados.ToArray(); fechamento=$fechamento} |
    ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 -LiteralPath $saida
$saida
