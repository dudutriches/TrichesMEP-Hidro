# Confere os scripts do harness sem Revit e sem entrada real, numa copia em pasta temporaria (caminho com acento):
# ponte.ps1 chama um send.ps1 falso; passo.ps1 e ligar.ps1 chamam um entrada.ps1 falso; o entrada.ps1 verdadeiro so
# roda passos que nao geram evento ('espera', e 'tecla 0', que aborta antes); o teste do Esc compila o C# do
# entrada.ps1 com SendInput trocado por um contador. Uso: & .\testar-offline.ps1 (sai com o numero de falhas).
$ErrorActionPreference = 'Stop'
$fonte = $PSScriptRoot
$S = Join-Path ([IO.Path]::GetTempPath()) ('hidro-nativo-offline-' + $PID)
$repo = Join-Path $S (([char]0xC1) + 'rea de Testes\repo')
$nat = Join-Path $repo 'tests\nativo'
$falhas = 0
try {
    New-Item -ItemType Directory -Force $nat | Out-Null
    & git -C $repo init -q
    foreach ($n in 'Local.ps1', 'ponte.ps1', 'passo.ps1', 'ligar.ps1', 'compilar.ps1', 'QaCommon.cs', 'TaskCommand.Robustez.cs') { Copy-Item -LiteralPath (Join-Path $fonte $n) -Destination $nat }
    Copy-Item -LiteralPath (Join-Path $fonte 'entrada.ps1') -Destination (Join-Path $nat 'entrada-real.ps1')
    $utf8 = New-Object Text.UTF8Encoding $false
    [IO.File]::WriteAllText((Join-Path $nat 'entrada.ps1'), @'
param([string]$Passos, [int]$Processo = 0, [string]$Recibo = '')
$S = $env:HIDRO_NATIVO_OFFLINE
Add-Content -LiteralPath (Join-Path $S 'log.txt') -Value "entrada recibo=$Recibo passos=$Passos" -Encoding UTF8
$c = (Get-Content -LiteralPath (Join-Path $S 'cenario.txt') -Raw).Trim()
# Como o entrada.ps1 verdadeiro: o log inteiro numa string so, com CRLF entre as linhas.
if ($c -eq 'captura-aborta') { "     5 ms  frente                 cursor=0,0`r`nABORTADO: falso`r`n" }
if ($c -eq 'soltura-recusada') { "     5 ms  td 16                  cursor=0,0`r`nSOLTURA RECUSADA: falso`r`n" }
if ($c -notin 'captura-aborta', 'soltura-recusada') { "     5 ms  frente                 cursor=0,0`r`n" }
'@, $utf8)
    New-Item -ItemType Directory -Force (Join-Path $S 'ponte') | Out-Null
    [IO.File]::WriteAllText((Join-Path $S 'ponte\send.ps1'), @'
param([string]$Dll, [string]$Root, [int]$TimeoutSeconds)
$S = $env:HIDRO_NATIVO_OFFLINE
$pedido = Get-Content -LiteralPath (Join-Path $Root 'pedido.json') -Raw -Encoding UTF8
Add-Content -LiteralPath (Join-Path $S 'log.txt') -Value ("send dll=" + (Split-Path -Leaf $Dll) + " root=$Root pedido=$pedido") -Encoding UTF8
$c = (Get-Content -LiteralPath (Join-Path $S 'cenario.txt') -Raw).Trim()
$modo = ($pedido | ConvertFrom-Json).modo
$ok = -not (($modo -eq 'estado' -and $c -eq 'estado-falha') -or ($modo -eq 'iniciar' -and $c -eq 'iniciar-falha'))
$r = @{ ok = $ok; modo = $modo; qaAtiva = $true; sessao = @{ ativa = $true; fixado = ($c -ne 'sem-fixar'); montagens = 0 };
        contagem = @{ elementos = 10; tubos = 2; maiorId = 100 }; detalhe = @{ indice = 0; quantidade = 1 }; pontasLivres = @() }
if (-not $ok) { $r.erro = 'falso: falha pedida' }
'linha qualquer'
'result=' + ($r | ConvertTo-Json -Depth 5 -Compress)
'@, $utf8)
    $exec = Join-Path $S 'exec\robustez'
    New-Item -ItemType Directory -Force $exec | Out-Null
    foreach ($n in 'R9', 'R18', ('R18 - C' + [char]0xF3 + 'pia'), 'R18.antiga') { [IO.File]::WriteAllText((Join-Path $exec "HidroQaRobustez20261113$n.dll"), '') }
    New-Item -ItemType Directory -Force (Join-Path $repo '.local\ensaios-revit') | Out-Null
    # execucao com barras normais e barra final: Local.ps1 precisa normalizar.
    $json = @{ ponte = (Join-Path $S 'ponte'); execucao = (($S -replace '\\', '/') + '/exec/'); vistaId = 1; tuboDeReferencia = 2 } | ConvertTo-Json
    [IO.File]::WriteAllText((Join-Path $repo '.local\ensaios-revit\local.json'), $json, $utf8)
    $recibos = Join-Path $repo '.local\ensaios-revit\robustez\recibos'
    $env:HIDRO_NATIVO_OFFLINE = $S

    # Cada caso roda num PowerShell novo, a partir de um arquivo (processos com -EncodedCommand travaram na partida).
    function Rodar([string]$cenario, [string]$comando) {
        [IO.File]::WriteAllText((Join-Path $S 'cenario.txt'), $cenario)
        Remove-Item -LiteralPath (Join-Path $S 'log.txt') -ErrorAction SilentlyContinue
        $arquivo = Join-Path $S 'caso.ps1'; $out = Join-Path $S 'caso.out'
        [IO.File]::WriteAllText($arquivo, "`$ErrorActionPreference = 'Stop'; try { $comando; 'FIM-OK' } catch { 'ERRO: ' + `$_.Exception.Message }",
            (New-Object Text.UTF8Encoding $true))
        # -NonInteractive: parametro obrigatorio ausente vira erro, nao pergunta que trava.
        $proc = Start-Process -FilePath powershell -ArgumentList @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', "`"$arquivo`"") `
            -RedirectStandardOutput $out -NoNewWindow -PassThru
        if ($proc.WaitForExit(90000)) { $saida = Get-Content -LiteralPath $out -Raw } else { Stop-Process -Id $proc.Id -Force; $saida = 'TEMPO ESGOTADO' }
        $log = @(); if (Test-Path -LiteralPath (Join-Path $S 'log.txt')) { $log = @(Get-Content -LiteralPath (Join-Path $S 'log.txt') -Encoding UTF8) }
        [pscustomobject]@{ saida = ($saida | Out-String); log = $log; entradas = @($log | Where-Object { $_ -like 'entrada *' }).Count }
    }
    function Conferir([string]$nome, [bool]$cond, $r) {
        if ($cond) { "OK    $nome" } else { $script:falhas++; "FALHA $nome"; if ($r) { "      saida: $($r.saida.Trim())"; $r.log | ForEach-Object { "      log: $_" } } }
    }
    $estado = "'{""modo"":""estado""}'"

    $r = Rodar 'ok' "& '$nat\ponte.ps1' -Pedido $estado -Recibo po1"
    Conferir 'ponte escolhe R18 e ignora R9 e nomes fora do padrao' (($r.log -join "`n") -match 'send dll=HidroQaRobustez20261113R18\.dll ') $r
    Conferir 'caminho com acento e execucao normalizada' (($r.log -join "`n").Contains("root=$S\exec\robustez pedido=")) $r
    $r = Rodar 'ok' "& '$nat\ponte.ps1' -Pedido $estado -Recibo po1"
    Conferir 'ponte recusa recibo repetido' ($r.saida -match 'Recibo ja existe') $r
    # Console na pagina 850 (padrao pt-BR): o caminho com acento que o git escreve precisa chegar inteiro.
    $r = Rodar 'ok' ("`$o = [Console]::OutputEncoding; try { [Console]::OutputEncoding = [Text.Encoding]::GetEncoding(850); . '$nat\Local.ps1'; " +
        "'registros-ok=' + (Test-Path -LiteralPath (Split-Path `$Registros)) + ' execucao=' + `$Local.execucao } finally { [Console]::OutputEncoding = `$o }")
    Conferir 'acento com o console na pagina 850' ($r.saida -match 'registros-ok=True' -and $r.saida.Contains("execucao=$S\exec`r")) $r
    # execucao na raiz de uma unidade: a DLL juntaria 'C:' e 'robustez' como 'C:robustez' e recusaria todo pedido.
    $arquivoLocal = Join-Path $repo '.local\ensaios-revit\local.json'
    [IO.File]::WriteAllText($arquivoLocal, (@{ ponte = (Join-Path $S 'ponte'); execucao = 'C:\'; vistaId = 1; tuboDeReferencia = 2 } | ConvertTo-Json), $utf8)
    $r = Rodar 'ok' ". '$nat\Local.ps1'; 'execucao=' + `$Local.execucao"
    [IO.File]::WriteAllText($arquivoLocal, $json, $utf8)
    Conferir 'Local recusa execucao na raiz de uma unidade' ($r.saida -match 'raiz de uma unidade') $r

    $r = Rodar 'ok' "& '$nat\passo.ps1' -Recibo p1"
    Conferir 'passo so com estado' ($r.saida -match 'FIM-OK' -and (Test-Path -LiteralPath (Join-Path $recibos 'p1-estado.json'))) $r
    $r = Rodar 'ok' "& '$nat\passo.ps1' -Recibo p1 -Passos 'espera 1'"
    Conferir 'passo recusa recibo repetido antes da entrada' ($r.saida -match 'Recibo ja existe: p1-estado\.json' -and $r.entradas -eq 0) $r
    $r = Rodar 'ok' "& '$nat\passo.ps1' -Recibo 'p_1' -Passos 'espera 1'"
    Conferir 'passo recusa nome invalido antes da entrada' ($r.saida -match 'ERRO' -and $r.entradas -eq 0) $r
    # Tecla que so o fim do passo solta: a soltura recusada vem sem ABORTADO e precisa aparecer (a tecla pode ter ficado presa).
    $r = Rodar 'soltura-recusada' "& '$nat\passo.ps1' -Recibo p2 -Passos 'td 16'"
    Conferir 'passo mostra soltura recusada sem ABORTADO' ($r.saida -match 'SOLTURA RECUSADA: falso') $r
    $r = Rodar 'ok' "& '$nat\passo.ps1' -Recibo p4 -Passos 'frente'"
    Conferir 'passo esconde o log de uma entrada normal' ($r.saida -match 'FIM-OK' -and $r.saida -notmatch ' ms  ') $r

    $lig = "& '$nat\ligar.ps1' -Tubo 1 -Alvo 2 -X 100 -Y 100 -Recibo"
    $r = Rodar 'estado-falha' "$lig l1"
    Conferir 'ligar para se o estado falha' ($r.saida -match 'ERRO: Estado falhou' -and $r.entradas -eq 0) $r
    $r = Rodar 'iniciar-falha' "$lig l2"
    Conferir 'ligar para se iniciar falha' ($r.saida -match 'ERRO: Iniciar falhou' -and $r.entradas -eq 0) $r
    $r = Rodar 'captura-aborta' "$lig l3"
    Conferir 'ligar para se a entrada aborta' ($r.saida -match 'ERRO: Entrada abortada' -and $r.entradas -eq 1) $r
    $r = Rodar 'sem-fixar' "$lig l4"
    Conferir 'ligar nao manda Enter sem destino fixado' ($r.saida -match 'ERRO: Clique abortado ou destino nao fixado' -and $r.entradas -eq 2) $r
    $r = Rodar 'ok' "$lig l5"
    Conferir 'ligar completo manda o Enter' ($r.saida -match 'FIM-OK' -and $r.entradas -eq 3 -and
        ($r.log -join "`n") -match 'entrada recibo=l5-04-enter passos=frente; espera 300; tecla 13') $r

    # -Doc dirige cada pedido a outra copia QA (modelo de local.json).
    $r = Rodar 'ok' "& '$nat\passo.ps1' -Recibo p3 -Doc esgoto-x"
    Conferir 'passo leva -Doc ao pedido de estado' ($r.saida -match 'FIM-OK' -and ($r.log -join "`n") -match 'pedido=\{"modo":"estado","doc":"esgoto-x"\}') $r
    $r = Rodar 'ok' "$lig l6 -Doc esgoto-x"
    $envios = @($r.log | Where-Object { $_ -like 'send *' })
    Conferir 'ligar leva -Doc a todos os pedidos' ($r.saida -match 'FIM-OK' -and $envios.Count -eq 6 -and
        @($envios | Where-Object { $_ -notmatch '"doc":"esgoto-x"' }).Count -eq 0) $r

    # Modelos extras de local.json: so copias .rvt dentro de execucao; compilar leva cada um para a DLL.
    $cfg = @{ ponte = (Join-Path $S 'ponte'); execucao = (Join-Path $S 'exec'); vistaId = 1; tuboDeReferencia = 2; modelos = $null }
    foreach ($ruim in '..\fora.rvt', 'modelos\..\..\fora.rvt', 'C:\fora.rvt', 'modelos\x.txt') {
        $cfg.modelos = @{ 'esgoto-x' = @{ arquivo = $ruim; vistaId = 0; tuboDeReferencia = 0 } }
        [IO.File]::WriteAllText($arquivoLocal, ($cfg | ConvertTo-Json -Depth 4), $utf8)
        $r = Rodar 'ok' ". '$nat\Local.ps1'; 'carregou'"
        Conferir "Local recusa modelo com arquivo $ruim" ($r.saida -match 'arquivo do modelo esgoto-x') $r
    }
    $cfg.modelos = @{ 'qa2' = @{ arquivo = 'modelos\x.rvt'; vistaId = 0; tuboDeReferencia = 0 } }
    [IO.File]::WriteAllText($arquivoLocal, ($cfg | ConvertTo-Json -Depth 4), $utf8)
    $r = Rodar 'ok' ". '$nat\Local.ps1'; 'carregou'"
    Conferir 'Local recusa modelo com o nome reservado qa2' ($r.saida -match 'nome de modelo invalido \(qa2\)') $r
    $revitApi = 'C:\Program Files\Autodesk\Revit 2023\RevitAPI.dll'
    if (Test-Path -LiteralPath $revitApi) {
        $cfg.modelos = @{ 'esgoto-x' = @{ arquivo = 'modelos\x\X-QA.rvt'; vistaId = 11; tuboDeReferencia = 22 } }
        [IO.File]::WriteAllText($arquivoLocal, ($cfg | ConvertTo-Json -Depth 4), $utf8)
        $dll = Join-Path $S 'exec\robustez\HidroQaRobustez20261113R1.dll'
        # Processo proprio: a DLL carregada fica presa a ele, nao a este script.
        $r = Rodar 'ok' ("& '$nat\compilar.ps1' -Revisao R1 | Out-Null; [Reflection.Assembly]::LoadFile('$dll').GetType('Local')." +
            "GetField('Modelos', [Reflection.BindingFlags]'NonPublic,Static').GetValue(`$null) | ForEach-Object { 'modelo=' + (`$_ -join '|') }")
        Conferir 'compilar leva os modelos de local.json para a DLL' ($r.saida -match [regex]::Escape('modelo=esgoto-x|modelos\x\X-QA.rvt|11|22')) $r
    } else { "PULADO  compilar com modelos: falta $revitApi" }
    [IO.File]::WriteAllText($arquivoLocal, $json, $utf8)

    # Bancada: os nomes de terceiros saem de local.json; sem a secao, ou com pasta que sai da raiz, nao ha fonte.
    $r = Rodar 'ok' ". '$nat\Local.ps1'; Get-FonteLocalBancada"
    Conferir 'bancada exige a secao em local.json' ($r.saida -match 'sem a secao bancada') $r
    $cfg.modelos = $null
    $boa = @{ pasta = 'b-x'; arquivo = 'B.rvt'; pastaUi = 'b-ui'; arquivoUi = 'B-UI.rvt'; fabricante = 'Fab "X"'; tipoDeTubo = 'T'; familiaDoVaso = 'V'; parametroGeometria3d = 'P' }
    # Um campo ruim por vez: pasta e arquivo que saem da raiz ou levam a outro lugar, tipo errado, campo vazio ou ausente.
    foreach ($ruim in @(@('pasta', '..\fora'), @('pasta', '..'), @('pastaUi', '..'), @('pastaUi', 'a\b'), @('arquivo', '..\B.rvt'),
            @('arquivo', 'C:\fora\B.rvt'), @('arquivoUi', 'sub/B.rvt'), @('arquivoUi', 'B.txt'), @('fabricante', ''), @('parametroGeometria3d', $null))) {
        $cfg.bancada = $boa.Clone(); $cfg.bancada[$ruim[0]] = $ruim[1]
        [IO.File]::WriteAllText($arquivoLocal, ($cfg | ConvertTo-Json -Depth 4), $utf8)
        $r = Rodar 'ok' ". '$nat\Local.ps1'; Get-FonteLocalBancada"
        Conferir "bancada recusa $($ruim[0]) = '$($ruim[1])'" ($r.saida -match "ERRO: local\.json: bancada(\.| sem o campo )$($ruim[0])[ .]" -and
            $r.saida -notmatch 'const string') $r
    }
    $cfg.bancada = $boa
    [IO.File]::WriteAllText($arquivoLocal, ($cfg | ConvertTo-Json -Depth 4), $utf8)
    $r = Rodar 'ok' ". '$nat\Local.ps1'; Get-FonteLocalBancada"
    Conferir 'bancada gera as constantes, com aspas dobradas' ($r.saida.Contains('const string BancadaPasta = @"b-x";') -and
        $r.saida.Contains('const string BancadaFabricante = @"Fab ""X""";') -and $r.saida.Contains("const string Execucao = @`"$S\exec`";")) $r
    [IO.File]::WriteAllText($arquivoLocal, $json, $utf8)

    $r = Rodar 'ok' ". '$nat\Local.ps1'; Resolve-Revit `$PID"
    Conferir 'Resolve-Revit recusa PID que nao e o Revit' ($r.saida -match 'nao e o Revit') $r
    # Sem -Recibo a entrada real nao deixaria recibo para o gerador do resumo: recusada antes de rodar.
    $r = Rodar 'ok' "& '$nat\entrada-real.ps1' -Passos 'espera 1'"
    Conferir 'entrada exige -Recibo' ($r.saida -match 'ERRO: .*Recibo') $r
    $revit = @(Get-Process -Name Revit -ErrorAction SilentlyContinue)
    if ($revit.Count -eq 1) {
        $id = $revit[0].Id
        $r = Rodar 'ok' ". '$nat\Local.ps1'; 'pid=' + (Resolve-Revit $id) + ' unico=' + (Resolve-Revit 0)"
        Conferir 'Resolve-Revit aceita o Revit' ($r.saida -match "pid=$id unico=$id") $r
        New-Item -ItemType Directory -Force $recibos | Out-Null
        [IO.File]::WriteAllText((Join-Path $recibos 'e1.entrada.txt'), 'original')
        $r = Rodar 'ok' "& '$nat\entrada-real.ps1' -Passos 'espera 1' -Recibo e1 -Processo $id"
        Conferir 'entrada recusa recibo repetido' ($r.saida -match 'Recibo ja existe: e1' -and [IO.File]::ReadAllText((Join-Path $recibos 'e1.entrada.txt')) -eq 'original') $r
        $r = Rodar 'ok' "& '$nat\entrada-real.ps1' -Passos 'espera 1' -Recibo e2 -Processo $id"
        Conferir 'entrada grava recibo novo' ($r.saida -match 'FIM-OK' -and [IO.File]::ReadAllText((Join-Path $recibos 'e2.entrada.txt')).StartsWith('passos: espera 1')) $r
        # O log vai para o fim do recibo. 'tecla 0' aborta antes de qualquer evento (primeiro plano ou VK fora de 1 a 254).
        $r = Rodar 'ok' "& '$nat\entrada-real.ps1' -Passos 'espera 1; tecla 0' -Recibo e5 -Processo $id"
        Conferir 'entrada acrescenta o log ao recibo' ($r.saida -match 'FIM-OK' -and
            [IO.File]::ReadAllText((Join-Path $recibos 'e5.entrada.txt')) -match '\Apassos: espera 1; tecla 0\r\nABORTADO: [^\r\n]+\r\n\z') $r
        $r = Rodar 'ok' "& '$nat\entrada-real.ps1' -Passos 'espera 1' -Recibo 'e_3' -Processo $id"
        Conferir 'entrada recusa nome invalido' ($r.saida -match 'ERRO' -and -not (Test-Path -LiteralPath (Join-Path $recibos 'e_3.entrada.txt'))) $r
        # Processo morto no meio da entrada ('espera' nao gera evento): o recibo ja existe, com os passos.
        $e4 = Join-Path $recibos 'e4.entrada.txt'; $caso = Join-Path $S 'e4.ps1'
        [IO.File]::WriteAllText($caso, "& '$nat\entrada-real.ps1' -Passos 'espera 60000' -Recibo e4 -Processo $id", (New-Object Text.UTF8Encoding $true))
        $proc = Start-Process -FilePath powershell -ArgumentList @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', "`"$caso`"") -NoNewWindow -PassThru
        for ($i = 0; $i -lt 300 -and -not (Test-Path -LiteralPath $e4); $i++) { Start-Sleep -Milliseconds 100 }
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        Conferir 'entrada grava o recibo antes do primeiro evento' ((Test-Path -LiteralPath $e4) -and [IO.File]::ReadAllText($e4).StartsWith('passos: espera 60000')) $null
    } else { "PULADO  seis casos do entrada.ps1 e do Resolve-Revit: pedem um unico Revit aberto ($($revit.Count) abertos)" }

    # Esc: o C# do entrada.ps1 com SendInput trocado por um contador. As checagens de primeiro plano e da janela sob o
    # cursor passam com o PID dono da janela da frente; nenhuma tecla nem botao sai.
    $cs = [regex]::Match([IO.File]::ReadAllText((Join-Path $fonte 'entrada.ps1')), "(?s)Add-Type -TypeDefinition @'\r?\n(.*?)\r?\n'@").Groups[1].Value
    $sendInput = '[DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);'
    $sobCursor = 'Dono(WindowFromPoint(cursor))'
    # Confere antes de trocar: depois do Replace o texto procurado some de qualquer jeito.
    if (-not $cs.Contains($sendInput) -or -not $cs.Contains($sobCursor)) {
        throw 'Nao achei o SendInput ou a checagem do cursor no entrada.ps1 para trocar; teste do Esc nao roda.' }
    $cs = $cs.Replace('public static class EntradaQa', 'public static class EntradaQaOffline').Replace($sendInput,
        ('public static int Enviados, Tentados, Limite = int.MaxValue; public static List<string> Eventos = new List<string>(); ' +
        'static uint SendInput(uint n, INPUT[] inputs, int size) { foreach (INPUT e in inputs) Eventos.Add(e.type == 0 ? "m" + e.mi.dwFlags.ToString("X4") : ' +
        '"k" + e.ki.wVk + ((e.ki.dwFlags & 2) != 0 ? "^" : "v")); Tentados += (int)n; if (Enviados >= Limite) return 0; Enviados += (int)n; return n; } ' +
        'public static uint DonoDaFrente() { return Dono(GetForegroundWindow()); }')).Replace(
        $sobCursor, 'Dono(GetForegroundWindow())')
    if ($cs.Contains('extern uint SendInput') -or $cs.Contains('WindowFromPoint(cursor)')) {
        throw 'O entrada.ps1 tem outro SendInput ou outra checagem do cursor; teste do Esc nao roda.' }
    Add-Type -TypeDefinition $cs
    foreach ($p in 'tecla 27', 'td 27', 'ts 27', 'tecla 027') {
        [EntradaQaOffline]::Enviados = 0
        $o = [EntradaQaOffline]::Executar($p, [int][EntradaQaOffline]::DonoDaFrente())
        Conferir "Esc recusado: $p" ($o -match 'ABORTADO: Esc so pelo modo tecla' -and [EntradaQaOffline]::Enviados -eq 0) ([pscustomobject]@{ saida = $o; log = @() })
    }
    # SendInput recebe (ushort)vk: 65563 e -65509 virariam 27. Fora de 1 a 254 nenhuma tecla sai.
    foreach ($p in 'tecla 65563', 'td 65563', 'ts -65509', 'tecla 0', 'tecla 255') {
        [EntradaQaOffline]::Enviados = 0
        $o = [EntradaQaOffline]::Executar($p, [int][EntradaQaOffline]::DonoDaFrente())
        Conferir "VK fora de 1 a 254 recusado: $p" ($o -match 'ABORTADO: VK fora de 1 a 254' -and [EntradaQaOffline]::Enviados -eq 0) ([pscustomobject]@{ saida = $o; log = @() })
    }
    [EntradaQaOffline]::Enviados = 0
    $o = [EntradaQaOffline]::Executar('tecla 13', [int][EntradaQaOffline]::DonoDaFrente())
    Conferir 'outra tecla segue: Enter = 2 eventos' ($o -notmatch 'ABORTADO' -and [EntradaQaOffline]::Enviados -eq 2) ([pscustomobject]@{ saida = $o; log = @() })
    # SendInput passa a recusar no meio (UIPI, por exemplo): o botao e as duas teclas presos ainda tem a soltura tentada,
    # cada um por si (aqui as tres sao recusadas), e o log volta.
    [EntradaQaOffline]::Enviados = 0; [EntradaQaOffline]::Tentados = 0; [EntradaQaOffline]::Limite = 3; [EntradaQaOffline]::Eventos.Clear()
    try { $o = [EntradaQaOffline]::Executar('le; td 65; td 66; tecla 67', [int][EntradaQaOffline]::DonoDaFrente()) } catch { $o = 'EXCECAO: ' + $_.Exception.Message }
    [EntradaQaOffline]::Limite = [int]::MaxValue
    # As tres ultimas tentativas sao as solturas: botao esquerdo para cima (0x0004) e cada tecla para cima (^).
    $ev = @([EntradaQaOffline]::Eventos)
    Conferir 'SendInput recusado: tenta soltar o botao e as duas teclas e devolve o log' ($o -match 'ABORTADO: SendInput recusado' -and
        [regex]::Matches($o, 'SOLTURA RECUSADA').Count -eq 3 -and [EntradaQaOffline]::Tentados -eq 7 -and $ev.Count -eq 7 -and
        (@($ev[4..6] | Sort-Object) -join ' ') -ceq 'k65^ k66^ m0004') ([pscustomobject]@{ saida = $o + ' eventos=' + ($ev -join ' '); log = @() })
}
finally { Remove-Item -LiteralPath $S -Recurse -Force -ErrorAction SilentlyContinue }
"falhas: $falhas"
exit $falhas
