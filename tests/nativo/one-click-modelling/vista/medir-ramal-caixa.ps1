param(
    [Parameter(Mandatory)][string[]]$Evidencias,
    [string]$Referencia,
    [switch]$Carrara6006
)
$ErrorActionPreference='Stop'
$base = if ($Referencia) { @(Get-Content -Raw -Encoding UTF8 -LiteralPath $Referencia | ConvertFrom-Json) }
function Comprimento($t) {
    $a=$t.inicioMm; $b=$t.fimMm
    [Math]::Sqrt([Math]::Pow($b[0]-$a[0],2)+[Math]::Pow($b[1]-$a[1],2)+[Math]::Pow($b[2]-$a[2],2))
}
foreach ($arquivo in (Get-Item -Path $Evidencias)) {
    $e = Get-Content -LiteralPath $arquivo.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    $m=$e.montagem
    if (!$m.temporariosRevertidos -or !$e.fontesPreservadas -or !$m.tubos.Count) { throw "Recibo incompleto: $arquivo" }
    $esgoto=@($m.tubos | Where-Object {$_.afericaoNativa.sistema -eq 'Esgoto'})
    if ($Carrara6006) {
        # Na bancada r6006 os únicos aparelhos eram a Carrara DN100 e a caixa DN50.
        if ($e.estado.tipoCorpo -ne 'CaixaSifonada' -or (($esgoto.dnMm | Sort-Object -Unique) -join ',') -ne '50,100') {
            throw "Este recibo não corresponde à bancada Carrara/caixa 6006: $arquivo"
        }
        $ramal=@($esgoto | Where-Object dnMm -eq 50)
    } else {
        $caixas=@($m.aparelhos | Where-Object tipo -eq 'CaixaSifonada')
        if ($caixas.Count -ne 1) { throw "Este ensaio exige o recibo com a identificação de uma caixa: $arquivo" }
        $ramal=@($esgoto | Where-Object {$_.pecaId -eq $caixas[0].id})
    }
    $ids=@($ramal.id)
    if (!$ids.Count) { throw "Nenhum tubo nativo da caixa neste recibo: $arquivo" }
    $joelhos=@($m.conexoes | Where-Object {$_.classe -eq 'Elbow' -and
        @($_.portas | Where-Object {@($_.ligacoes | Where-Object {$_ -in $ids}).Count -gt 0}).Count -eq 2})
    $l=($ramal.afericaoNativa | Measure-Object -Sum comprimentoMm).Sum
    $total=($m.tubos.afericaoNativa | Measure-Object -Sum comprimentoMm).Sum
    $ventilacao=@($m.tubos | Where-Object {$_.afericaoNativa.sistema -eq 'Ventilacao'} | ForEach-Object id)
    $resultado=[ordered]@{opcao=$e.estado.nome; vista=$m.vista; segmentosCaixa=$ramal.Count; joelhosCaixa=$joelhos.Count;
        angulosCaixaGraus=@($joelhos | ForEach-Object anguloNativoGraus); tuboCaixaMm=$l; joelhosRede=$m.joelhos; tuboTotalMm=$total;
        tuboEsgotoMm=($esgoto.afericaoNativa|Measure-Object -Sum comprimentoMm).Sum;
        tomadasVentilacao=@($m.conexoes | Where-Object {$_.portas.Count -eq 3 -and
            @($_.portas.ligacoes | Where-Object {$_ -in $ventilacao}).Count -gt 0}).Count;
        completa=($m.tubosConceituais -eq 0 -and !$m.pendencias.Count); pendencias=@($m.pendencias);
        sha256=(Get-FileHash -LiteralPath $arquivo.FullName).Hash}
    if (!$Carrara6006) {
        $resultado.saidaCaixaMm=$caixas[0].saidaMm; $resultado.rotacaoCaixaGraus=$caixas[0].rotacaoGraus
        $resultado.eixoProjetadoCaixaMm=($m.eixos | Where-Object {$_.pecaId -eq $caixas[0].id -and $_.tipo -eq 'Esgoto'} |
            ForEach-Object {Comprimento $_} | Measure-Object -Sum).Sum
    }
    if ($Referencia) {
        $antiga=@($base | Where-Object opcao -eq $resultado.opcao)
        if ($antiga.Count -ne 1) { throw "A referência precisa identificar uma única ocorrência de $($resultado.opcao)." }
        $resultado.diferencaJoelhosCaixa=$resultado.joelhosCaixa-$antiga[0].joelhosCaixa
        $resultado.diferencaTuboCaixaMm=$l-$antiga[0].tuboCaixaMm
        $resultado.diferencaTuboTotalMm=$total-$antiga[0].tuboTotalMm
    }
    [pscustomobject]$resultado
}
