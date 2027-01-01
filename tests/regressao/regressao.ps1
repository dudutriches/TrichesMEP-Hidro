# Regressao sem Revit do Core: mede dois Cores (base e novo) com as mesmas redes e compara as saidas linha a linha.
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tests\regressao\regressao.ps1
#          [-Base <ref git | .dll>] [-Novo <pasta de worktree | .dll>] [-CasosDeCliente <pasta>] [-SoGerados | -SoLayouts] [-Causa]
#          [-DotNet <dotnet.exe>]
# Grava em <worktree>\.local (rodada em .local\regressao\<data-hora>, com recibo.json); a pasta de -Novo (por padrao,
# este worktree) e compilada no proprio bin/obj. Nao fala com o Revit.
# Sai com 0 so quando nenhuma linha difere, nenhum arquivo falta, todo arquivo tem linha com rota nos dois lados e
# nada falha. O README.md desta pasta explica.
param(
    [string]$Base = 'origin/main',
    [string]$Novo,
    [string]$CasosDeCliente,
    [switch]$SoGerados,
    [switch]$Causa,
    [string]$DotNet,
    [switch]$SoLayouts
)
$ErrorActionPreference = 'Stop'
if ($SoLayouts -and ($SoGerados -or $Causa -or $CasosDeCliente)) {
    throw '-SoLayouts mede apenas os layouts publicos. Use sem -SoGerados, -Causa ou -CasosDeCliente.'
}
$comCliente = -not ($SoGerados -or $SoLayouts)
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$wt = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$area = Join-Path $wt '.local'

# O build, o csc e os caches http e de plugins do NuGet usam estas pastas so neste processo. O restore le o cache
# global de pacotes (%USERPROFILE%\.nuget\packages) e so grava nele quando falta um pacote.
$env:TEMP = Join-Path $area 'tmp-build'
$env:TMP = $env:TEMP
$env:NUGET_HTTP_CACHE_PATH = Join-Path $area 'nuget-http'
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $area 'nuget-plugins'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
[void](New-Item -ItemType Directory -Force -Path $env:TEMP)

if (-not $DotNet) {
    $doPerfil = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
    $DotNet = if (Test-Path -LiteralPath $doPerfil) { $doPerfil } else { 'dotnet' }
}
$relativoDaDll = 'src\TrichesMEP.Hidro.Core\bin\Release\net48\TrichesMEP.Hidro.Core.dll'
$falhas = New-Object System.Collections.Generic.List[string]

function Invoke-Git([string[]]$Argumentos) {
    $saida = & git @Argumentos
    if ($LASTEXITCODE -ne 0) { throw "git $($Argumentos -join ' ') saiu com o codigo $LASTEXITCODE." }
    $saida
}

function Add-Falha([string]$mensagem) {
    $falhas.Add($mensagem)
    Write-Host "FALHA $mensagem"
}

function Build-Core([string]$raiz, [bool]$semRestore) {
    $argumentos = @('build', (Join-Path $raiz 'src\TrichesMEP.Hidro.Core\TrichesMEP.Hidro.Core.csproj'),
        '-c', 'Release', '-nr:false', '-p:UseSharedCompilation=false', '-v:q')
    if ($semRestore) { $argumentos += '--no-restore' } else { $argumentos += '-p:NuGetAudit=false' }
    & $DotNet @argumentos | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "O build do Core falhou em $raiz (codigo $LASTEXITCODE). Nada foi medido." }
    $dll = Join-Path $raiz $relativoDaDll
    if (-not (Test-Path -LiteralPath $dll)) { throw "O build do Core nao gerou $dll." }
    $dll
}

function Get-Sha256([string]$arquivo) { (Get-FileHash -LiteralPath $arquivo -Algorithm SHA256).Hash }

# Casos: os gerados ficam no repositorio; os de cliente ficam fora de todos os worktrees e nunca entram no git.
$casos = [ordered]@{
    'principal'    = Join-Path $PSScriptRoot 'casos\entradas.json'
    'complementar' = Join-Path $PSScriptRoot 'casos\rumos-entradas.json'
}
if (-not $SoLayouts) { $casos['lista163'] = Join-Path $PSScriptRoot 'casos\lista163.txt' }
$recusados = @{}
if ($comCliente) {
    if (-not $CasosDeCliente) {
        $comum = [IO.Path]::GetFullPath((Invoke-Git @('-C', $wt, 'rev-parse', '--path-format=absolute', '--git-common-dir')))
        $CasosDeCliente = Join-Path (Split-Path -Parent (Split-Path -Parent $comum)) 'casos-de-cliente-hidro'
    }
    if (-not (Test-Path -LiteralPath $CasosDeCliente -PathType Container)) {
        throw "A pasta dos casos de cliente nao existe: $CasosDeCliente. Informe -CasosDeCliente ou rode com -SoGerados."
    }
    foreach ($nome in 'regressao13', 'banheiros-executivos', 'casos16') {
        $casos[$nome] = Join-Path $CasosDeCliente "$nome.json"
        if (-not (Test-Path -LiteralPath $casos[$nome])) { throw "Falta o caso de cliente $nome.json em $CasosDeCliente." }
    }
    $niveis = Join-Path $CasosDeCliente 'banheiros-executivos-niveis.json'
    if (Test-Path -LiteralPath $niveis) {
        $casos['banheiros-executivos-niveis'] = $niveis
        # Bacia e caixa em niveis diferentes: o One Click recusa a selecao no Revit.
        foreach ($c in (Get-Content -LiteralPath $niveis -Raw -Encoding UTF8 | ConvertFrom-Json).casos) {
            if (-not $c.mesmoNivel) { $recusados[$c.chave] = $true }
        }
    }
}

# Base: uma .dll como esta, ou a fonte de um commit, copiada e compilada uma vez em .local\regressao\base\<commit>.
$lados = [ordered]@{}
if ($Base -like '*.dll') {
    $dll = (Get-Item -LiteralPath $Base).FullName
    $lados['base'] = [ordered]@{ origem = (Split-Path -Leaf $dll); commit = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll).ProductVersion; dll = $dll }
}
else {
    $commit = [string](Invoke-Git @('-C', $wt, 'rev-parse', '--verify', "$Base^{commit}"))
    $raizBase = Join-Path $area "regressao\base\$commit"
    $dll = Join-Path $raizBase $relativoDaDll
    if (-not (Test-Path -LiteralPath $dll)) {
        [void](New-Item -ItemType Directory -Force -Path $raizBase)
        $tar = Join-Path $raizBase 'fonte.tar'
        Invoke-Git @('-C', $wt, 'archive', '--format=tar', '-o', $tar, $commit, 'src/TrichesMEP.Hidro.Core', 'Directory.Build.props', 'global.json')
        # O tar do Windows: o do Git Bash le "C:" como nome de maquina.
        & (Join-Path $env:windir 'System32\tar.exe') -xf $tar -C $raizBase
        if ($LASTEXITCODE -ne 0) { throw "Nao foi possivel abrir a copia da base em $raizBase." }
        Remove-Item -LiteralPath $tar
        $dll = Build-Core $raizBase $false
    }
    $lados['base'] = [ordered]@{ origem = $Base; commit = $commit; dll = $dll }
}

# Novo: uma .dll como esta, ou uma pasta de fonte, compilada antes de medir.
if (-not $Novo) { $Novo = $wt }
if ($Novo -like '*.dll') {
    $dll = (Get-Item -LiteralPath $Novo).FullName
    $lados['novo'] = [ordered]@{ origem = (Split-Path -Leaf $dll); commit = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll).ProductVersion; dll = $dll }
}
else {
    $raizNovo = (Get-Item -LiteralPath $Novo).FullName.TrimEnd('\')
    $dll = Build-Core $raizNovo (Test-Path -LiteralPath (Join-Path $raizNovo 'src\TrichesMEP.Hidro.Core\obj\project.assets.json'))
    $lados['novo'] = [ordered]@{ origem = 'pasta'; commit = $null; dll = $dll }
    # So a raiz de um worktree tem commit proprio: uma copia dentro da .local herdaria o do worktree de fora.
    $topo = & git -C $raizNovo rev-parse --show-toplevel
    if ($LASTEXITCODE -eq 0 -and [IO.Path]::GetFullPath($topo).TrimEnd('\') -ieq $raizNovo) {
        $lados['novo'].origem = 'worktree'
        $lados['novo'].commit = [string](Invoke-Git @('-C', $raizNovo, 'rev-parse', 'HEAD'))
        $lados['novo'].modificado = [bool](Invoke-Git @('-C', $raizNovo, 'status', '--porcelain'))
    }
}

$rodada = Join-Path $area ('regressao\' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$bin = @{}
$fontes = $null
# O novo compila primeiro: um erro das proprias redes aparece com a mensagem original, sem a frase da base.
foreach ($lado in 'novo', 'base') {
    $lados[$lado].sha256 = Get-Sha256 $lados[$lado].dll
    Write-Host "$lado`: $($lados[$lado].origem) $($lados[$lado].commit) sha256 $($lados[$lado].sha256)"
    $bin[$lado] = Join-Path $rodada "$lado\bin"
    try { $fontes = @(& (Join-Path $PSScriptRoot 'compilar.ps1') -Core $lados[$lado].dll -Saida $bin[$lado]) }
    catch {
        if ($lado -ne 'base') { throw }
        throw ("O instrumento deste worktree nao compila contra a base ($($_.Exception.Message)) " +
            'A base precisa ter o retrato (RetratoAlternativaSanitaria, do merge do passo 5 em diante). ' +
            'Quando a API das redes muda de proposito, a base e medida com o instrumento da propria base.')
    }
}

# Cada rede roda nos dois lados, com os mesmos argumentos, e grava em <rodada>\<lado>\<secao>\<arquivo>.
function New-Tarefas([string]$secao, [string]$arquivo, [string]$exe, [string[]]$argumentos) {
    foreach ($lado in 'base', 'novo') {
        $pasta = Join-Path $rodada "$lado\$secao"
        [void](New-Item -ItemType Directory -Force -Path $pasta)
        [pscustomobject]@{ Lado = $lado; Secao = $secao; Arquivo = $arquivo; Exe = (Join-Path $bin[$lado] $exe)
            Argumentos = $argumentos; Saida = (Join-Path $pasta $arquivo); Processo = $null; Handle = $null
            Inicio = $null; ForaDoPrazo = $false }
    }
}

$prazoEmMinutos = 20
function Invoke-Tarefas($lista) {
    $limite =[Math]::Min(12, [Environment]::ProcessorCount)
    $fila = New-Object System.Collections.Queue
    foreach ($t in $lista) { $fila.Enqueue($t) }
    $ativos = @()
    while ($fila.Count -gt 0 -or $ativos.Count -gt 0) {
        while ($fila.Count -gt 0 -and $ativos.Count -lt $limite) {
            $t = $fila.Dequeue()
            # Start-Process grava os bytes crus da rede; o ">" do PowerShell 5.1 recodificaria a saida.
            $t.Processo = Start-Process -FilePath $t.Exe -ArgumentList $t.Argumentos -WorkingDirectory (Split-Path -Parent $t.Saida) `
                -NoNewWindow -PassThru -RedirectStandardOutput $t.Saida -RedirectStandardError ($t.Saida + '.err')
            # Sem guardar o handle antes de esperar, o PowerShell 5.1 devolve ExitCode nulo.
            $t.Handle = $t.Processo.Handle
            $t.Inicio = Get-Date
            $ativos += $t
        }
        Start-Sleep -Milliseconds 200
        $ativos = @($ativos | Where-Object { -not $_.Processo.HasExited })
        # A rodada inteira leva minutos: uma rede que passa do prazo travou, e sem isto o script nunca terminaria.
        foreach ($t in $ativos) {
            if (-not $t.ForaDoPrazo -and ((Get-Date) - $t.Inicio).TotalMinutes -gt $prazoEmMinutos) {
                $t.ForaDoPrazo = $true
                try { $t.Processo.Kill() } catch { }
            }
        }
    }
    foreach ($t in $lista) {
        $t.Processo.WaitForExit()
        $codigo = $t.Processo.ExitCode
        $erro = $t.Saida + '.err'
        if ($t.ForaDoPrazo) { Add-Falha "$($t.Lado)/$($t.Secao)/$($t.Arquivo): estourou o prazo de $prazoEmMinutos minutos." }
        elseif ($null -eq $codigo -or $codigo -ne 0) {
            Add-Falha "$($t.Lado)/$($t.Secao)/$($t.Arquivo): o processo saiu com o codigo $codigo."
            Get-Content -LiteralPath $erro -Encoding UTF8 -TotalCount 3 | ForEach-Object { Write-Host "      $_" }
        }
        elseif ((Get-Item -LiteralPath $erro).Length -eq 0) { Remove-Item -LiteralPath $erro }
    }
}

function Get-Aspas([string]$texto) { '"' + $texto + '"' }

$secoesRodadas = @('layouts')
$tarefas = @()
foreach ($nome in @('principal', 'complementar') + @('regressao13' | Where-Object { $comCliente })) {
    $n = (Get-Content -LiteralPath $casos[$nome] -Raw -Encoding UTF8 | ConvertFrom-Json).Count
    if ($n -lt 1) { throw "Layout $nome sem casos." }
    $tarefas += New-Tarefas 'layouts' "$nome.jsonl" 'Ensaio.exe' @((Get-Aspas $casos[$nome]), '0', "$n")
}
if ($comCliente) {
    $secoesRodadas += 'executivos', 'tomadas'
    foreach ($nome in 'banheiros-executivos', 'casos16') {
        foreach ($modo in 'fixo', 'livre') {
            $tarefas += New-Tarefas 'executivos' "$nome-$modo.jsonl" 'CompararBanheiros.exe' @((Get-Aspas $casos[$nome]), $modo)
            $tarefas += New-Tarefas 'tomadas' "$nome-$modo.jsonl" 'ConferirTomadasExecutivas.exe' @((Get-Aspas $casos[$nome]), $modo)
        }
    }
}
# Varredura: as 163 geometrias curtas em DN 50 e os sorteios por DN, fundo e semente. Sao 7.363 geometrias.
if (-not $SoLayouts) {
    $secoesRodadas += 'varredura'
    $grupos = @(, @('lista163.tsv', @('lista', (Get-Aspas $casos['lista163']), '50')))
    foreach ($dn in 50, 75, 40) {
        foreach ($fundo in 40, 500) {
            foreach ($semente in 701..705) {
                if ($dn -ne 50 -and $semente -gt 702) { continue }
                $grupos += , @("dn$dn-f$fundo-s$semente.tsv", @('amostras', "$semente", '400', "$fundo", "$dn"))
            }
        }
    }
    foreach ($g in $grupos) { $tarefas += New-Tarefas 'varredura' $g[0] 'Comparar.exe' $g[1] }
}
Write-Host "Rodando $($tarefas.Count) processos em $rodada"
Invoke-Tarefas $tarefas

function Read-Linhas([string]$arquivo) {
    if (-not (Test-Path -LiteralPath $arquivo)) { return $null }
    $linhas = [IO.File]::ReadAllLines($arquivo, [Text.Encoding]::UTF8)
    if ($linhas.Count -gt 0) { $linhas[0] = $linhas[0].TrimStart([char]0xFEFF) }
    , $linhas
}

function Get-Objeto([string]$linha) { try { $linha | ConvertFrom-Json } catch { $null } }
function Get-Corte([string]$texto) { if ($texto.Length -gt 200) { $texto.Substring(0, 200) + '...' } else { $texto } }

# Cada descricao devolve a chave e um resumo legivel de uma linha, para mostrar o que mudou.
$descricoes = @{
    'layouts'    = {
        param($o, $linha)
        if (-not $o) { return @('?', (Get-Corte $linha)) }
        $resumo = if ($o.ok) { "quant=$($o.quant) assinatura=$($o.assinatura) primeira=$($o.primeira) joelhos=$($o.joelhos) mm=$($o.mm)" } else { "ERRO: $($o.erro)" }
        @("caso $($o.caso) $($o.variante)", $resumo)
    }
    'executivos' = {
        param($o, $linha)
        if (-not $o) { return @('?', (Get-Corte $linha)) }
        $resumo = if ($o.recusa) { 'RECUSA: ' + $o.recusa } else {
            ($o.opcoes | ForEach-Object { "$($_.Nome) [$([Math]::Round($_.eixoCaixaMm)) mm, $($_.joelhosCaixa) joelhos]" }) -join ' | ' }
        @($o.chave, $resumo)
    }
    'tomadas'    = {
        param($o, $linha)
        if (-not $o) { return @('?', (Get-Corte $linha)) }
        $resumo = if ($o.recusa) { 'RECUSA: ' + $o.recusa } else {
            ($o.opcoes | ForEach-Object { "$($_.Nome) | def=$($_.deficitBolsasMm) | cx=$($_.caixa.aoLongoMm)/$($_.caixa.joelhosAntes)j/$($_.caixa.doVerticeMm)/$($_.caixa.ateProximoMm)/cos$($_.caixa.cosEsperaTrecho)/$($_.caixa.regra) | bc=$($_.bacia.aoLongoMm)/$($_.bacia.regra) | conf=$($_.conferirTomadas)" }) -join "`n        " }
        @($o.chave, $resumo)
    }
    'varredura'  = {
        param($o, $linha)
        $partes = $linha.Split("`t")
        @($partes[0], (Get-Corte (($partes | Select-Object -Skip 1) -join ' ')))
    }
}

# Contagens de um lado: nao entram na soma e ajudam a ler o que mudou. So o comRota vale como piso: com zero, a
# rede nao mediu nada, e as linhas iguais dos dois lados nao provam nada.
function Get-Contagens([string]$secao, [string]$arquivo, $linhas) {
    if ($secao -eq 'layouts') { return [ordered]@{ comRota = @($linhas | Where-Object { $_.Contains('"ok":true') }).Count } }
    if ($secao -eq 'varredura') { return [ordered]@{ comRota = @($linhas | Where-Object { $_.Split("`t")[1] -ceq 'COM' }).Count } }
    $objetos = @($linhas | ForEach-Object { Get-Objeto $_ })
    $comRota = @($objetos | Where-Object { $_ -and -not $_.recusa })
    $c = [ordered]@{ comRota = $comRota.Count }
    if ($secao -eq 'executivos' -and $recusados.Count -gt 0 -and $arquivo -like 'banheiros-executivos-*') {
        $c.casosDeMesmoNivel = @($objetos | Where-Object { $_ -and -not $recusados[$_.chave] }).Count
        $c.comRotaDeMesmoNivel = @($comRota | Where-Object { -not $recusados[$_.chave] }).Count
    }
    if ($secao -eq 'tomadas') {
        $opcoes = @($comRota | ForEach-Object { $_.opcoes })
        $c.opcoesForaDaRegra = @($opcoes | Where-Object { $_.conferirTomadas -or -not $_.caixa.regra -or -not $_.bacia.regra }).Count
        $c.opcoesComJoelhoAntesDoTe = @($opcoes | Where-Object { $_.caixa.joelhosAntes -ge 1 }).Count
    }
    $c
}

function Compare-Secao([string]$secao) {
    $detalhe = @()
    $comJson = $secao -ne 'varredura'
    foreach ($arquivo in @($tarefas | Where-Object { $_.Secao -eq $secao -and $_.Lado -eq 'novo' } | ForEach-Object { $_.Arquivo })) {
        $a = Read-Linhas (Join-Path $rodada "base\$secao\$arquivo")
        $b = Read-Linhas (Join-Path $rodada "novo\$secao\$arquivo")
        $faltando = 0
        foreach ($par in @('base', $a), @('novo', $b)) {
            if ($null -eq $par[1] -or $par[1].Count -eq 0) { $faltando++; Add-Falha "$($par[0])/$secao/$arquivo`: arquivo ausente ou vazio." }
        }
        $item = [ordered]@{ arquivo = $arquivo; linhas = 0; diferentes = 0; faltando = $faltando }
        if ($faltando -eq 0) {
            $item.linhas = $b.Count
            $diferentes = @(for ($i = 0; $i -lt [Math]::Max($a.Count, $b.Count); $i++) {
                    if ($i -ge $a.Count -or $i -ge $b.Count) { $i; continue }
                    $x = $a[$i]; $y = $b[$i]
                    # O tempo do planejador muda a cada rodada.
                    if ($secao -eq 'layouts') { $x = $x -replace '"ms":[^,}]*,?', ''; $y = $y -replace '"ms":[^,}]*,?', '' }
                    if (-not [string]::Equals($x, $y, [StringComparison]::Ordinal)) { $i }
                })
            $item.diferentes = $diferentes.Count
            $item.contagens = [ordered]@{ base = (Get-Contagens $secao $arquivo $a); novo = (Get-Contagens $secao $arquivo $b) }
            Write-Host "== $secao/$arquivo`: $($b.Count) linhas; diferentes: $($diferentes.Count)"
            foreach ($lado in 'base', 'novo') {
                Write-Host "   $lado`: $((@($item.contagens[$lado].GetEnumerator()) | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ', ')"
                if ($item.contagens[$lado].comRota -eq 0) { Add-Falha "$lado/$secao/$arquivo`: nenhuma linha com rota." }
            }
            foreach ($i in ($diferentes | Select-Object -First 20)) {
                $textos = foreach ($linhas in $a, $b) {
                    if ($i -ge $linhas.Count) { , @('?', '(sem linha)') }
                    else { , @(& $descricoes[$secao] $(if ($comJson) { Get-Objeto $linhas[$i] }) $linhas[$i]) }
                }
                $chave = if ($textos[1][0] -ne '?') { $textos[1][0] } else { $textos[0][0] }
                $marca = if ($secao -eq 'executivos' -and $recusados[$chave]) { ' [niveis diferentes: o Revit recusa a selecao]' } else { '' }
                Write-Host "[$secao/$arquivo #$i $chave]$marca"
                Write-Host "  base: $($textos[0][1])"
                Write-Host "  novo: $($textos[1][1])"
                if ($textos[0][1] -ceq $textos[1][1]) { Write-Host '  (o resumo e igual; a linha difere em outro campo)' }
            }
            if ($diferentes.Count -gt 20) { Write-Host "  ... e mais $($diferentes.Count - 20) linhas diferentes." }
        }
        $detalhe += $item
    }
    $soma = [ordered]@{ arquivos = $detalhe.Count; linhas = 0; diferentes = 0; faltando = 0; detalhe = $detalhe }
    foreach ($item in $detalhe) { foreach ($campo in 'linhas', 'diferentes', 'faltando') { $soma[$campo] += $item[$campo] } }
    $soma
}

$secoes = [ordered]@{}
foreach ($secao in $secoesRodadas) { $secoes[$secao] = Compare-Secao $secao }
if (-not $SoLayouts -and $secoes['varredura'].diferentes -gt 0) {
    Write-Host "Para classificar as diferencas da varredura:"
    Write-Host "  python -I -X utf8 `"$(Join-Path $PSScriptRoot 'analisar.py')`" `"$rodada\base`" `"$rodada\novo`" 5"
}

# Diagnostico: as diferencas do Causa nao entram na soma, mas erro de processo e falha.
if ($Causa) {
    $tarefasDaCausa = @(foreach ($g in $grupos) { New-Tarefas 'causa' $g[0] 'Causa.exe' $g[1] })
    Invoke-Tarefas $tarefasDaCausa
    $python = Get-Command python -ErrorAction SilentlyContinue
    if (-not $python) { Add-Falha 'causa: python nao encontrado no PATH.' }
    else {
        $errCausa = Join-Path $rodada 'causa.err'
        $explicacao = Start-Process -FilePath $python.Source -NoNewWindow -PassThru -RedirectStandardOutput (Join-Path $rodada 'causa.txt') `
            -RedirectStandardError $errCausa -ArgumentList @('-I', '-X', 'utf8',
            (Get-Aspas (Join-Path $PSScriptRoot 'causa.py')), (Get-Aspas "$rodada\base"), (Get-Aspas "$rodada\novo"), (Get-Aspas $rodada))
        $handle = $explicacao.Handle
        $explicacao.WaitForExit()
        if ($explicacao.ExitCode -ne 0) { Add-Falha "causa: causa.py saiu com o codigo $($explicacao.ExitCode) (veja causa.err na rodada)." }
        else {
            if ((Get-Item -LiteralPath $errCausa).Length -eq 0) { Remove-Item -LiteralPath $errCausa }
            Write-Host "Causa: $rodada\causa.txt e explicacao.tsv"
        }
    }
}

$total = [ordered]@{ diferentes = 0; faltando = 0; falhas = $falhas.Count }
foreach ($secao in $secoes.Keys) { $total.diferentes += $secoes[$secao].diferentes; $total.faltando += $secoes[$secao].faltando }
$codigo = if ($total.diferentes -eq 0 -and $total.faltando -eq 0 -and $total.falhas -eq 0) { 0 } else { 1 }

# O recibo vai para o PR: so nomes, commits, sha256 e contagens. Nada de caminho absoluto nem de linha dos casos.
foreach ($lado in 'base', 'novo') { $lados[$lado].Remove('dll') }
$instrumento = [ordered]@{ commit = $null; modificado = $null; fontes = $fontes }
$cabeca = & git -C $wt rev-parse HEAD
if ($LASTEXITCODE -eq 0) {
    $instrumento.commit = [string]$cabeca
    $instrumento.modificado = [bool](Invoke-Git @('-C', $wt, 'status', '--porcelain'))
}
$recibo = [ordered]@{
    data          = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ss')
    modo          = if ($SoLayouts) { 'layouts' } elseif ($SoGerados) { 'gerados' } else { 'todos' }
    secoesRodadas = $secoesRodadas
    causa         = [bool]$Causa
    base          = $lados['base']
    novo          = $lados['novo']
    instrumento   = $instrumento
    casos         = @($casos.Keys | ForEach-Object { [ordered]@{ nome = $_; sha256 = (Get-Sha256 $casos[$_]) } })
    secoes        = $secoes
    falhas        = @($falhas)
    total         = $total
    codigoDeSaida = $codigo
}
$json = $recibo | ConvertTo-Json -Depth 8
if ($json -match '[A-Za-z]:\\\\') { throw 'O recibo ficou com um caminho absoluto. Corrija o script antes de usar o recibo.' }
[IO.File]::WriteAllText((Join-Path $rodada 'recibo.json'), $json, (New-Object Text.UTF8Encoding $false))

Write-Host "Total: $($total.diferentes) linhas diferentes, $($total.faltando) arquivos faltando, $($total.falhas) falhas."
Write-Host "Rodada: $rodada"
exit $codigo
