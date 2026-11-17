param(
    [Parameter(Mandatory = $true)][ValidateSet('armar', 'estado', 'desarmar')][string]$Acao,
    [Parameter(Mandatory = $true)][ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]{0,95}\.json$')][string]$Recibo,
    [ValidateRange(1, 55)][int]$TimeoutSeconds = 55
)

# Executor do observador: nao injeta teclado/mouse; o C# conserva o estado no AppDomain do Revit.
$ErrorActionPreference = 'Stop'

function Resolve-ObservadorPath([string]$Root, [string]$Relative) {
    if ([IO.Path]::IsPathRooted($Relative) -or $Relative.Contains(':') -or
        ($Relative -split '[\\/]') -contains '..') { throw "Caminho relativo invalido: $Relative" }
    $base = [IO.Path]::GetFullPath($Root).TrimEnd([char[]]'\/')
    $path = [IO.Path]::GetFullPath((Join-Path $base $Relative))
    if (-not $path.StartsWith($base + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Caminho fora da raiz: $path" }
    $ancestor = $path
    while ($ancestor) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Juncao/link nao permitido: $ancestor"
        }
        $ancestor = Split-Path -Parent $ancestor
    }
    return $path
}

function Read-PonteResult([string[]]$Lines) {
    $statuses = @($Lines | Where-Object { $_ -like 'status=*' })
    if ($statuses.Count -ne 1 -or $statuses[0] -cne 'status=complete') {
        throw 'A Ponte nao confirmou status=complete; veja a saida completa no recibo.'
    }
    $results = @($Lines | Where-Object { $_ -like 'result=*' })
    if ($results.Count -ne 1) { throw 'Resposta da Ponte sem result JSON unico.' }
    $value = $results[0].Substring(7) | ConvertFrom-Json
    if ($null -eq $value -or $null -eq $value.PSObject.Properties['ok'] -or $value.ok -isnot [bool]) {
        throw 'Resultado do harness precisa conter ok booleano.'
    }
    return $value
}

$receiptStream = $null
$lockStream = $null
$lockPath = $null
$attemptedSend = $false
$definitiveReply = $false
$failure = $null
$bridgeLines = New-Object 'System.Collections.Generic.List[string]'
$utf8 = New-Object Text.UTF8Encoding $false
$record = [ordered]@{
    ok = $false
    iniciadoUtc = [DateTime]::UtcNow.ToString('o')
    acao = $Acao
    recibo = $null
    enviado = $false
    ponte = @()
    resultado = $null
    bloqueioRetido = $false
}

try {
    . (Join-Path $PSScriptRoot 'Local.ps1'); $fonteLocal = Get-FonteLocalBancada
    if ($Recibo.Contains('..') -or $Recibo -match '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\.') {
        throw 'Nome de recibo reservado ou invalido.'
    }
    $observerRoot = Resolve-ObservadorPath $Local.execucao 'observador-esc'
    $receipts = Resolve-ObservadorPath $LocalDir 'observador-esc/recibos'
    $receiptPath = Resolve-ObservadorPath $receipts $Recibo
    New-Item -ItemType Directory -Path $receipts -Force | Out-Null
    # CreateNew impede sobrescrever inclusive recibos de falha ou de outra execucao.
    $receiptStream = [IO.File]::Open($receiptPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    $record.recibo = $receiptPath
    if ((Test-Path -LiteralPath $observerRoot) -and -not (Test-Path -LiteralPath $observerRoot -PathType Container)) {
        throw "Raiz do observador nao e uma pasta: $observerRoot"
    }
    New-Item -ItemType Directory -Path $observerRoot -Force | Out-Null
    $record.raiz = $observerRoot
    $send = Resolve-ObservadorPath $Local.ponte 'send.ps1'
    if (-not (Test-Path -LiteralPath $send -PathType Leaf)) { throw "Ponte ausente: $send" }
    $lockPath = Resolve-ObservadorPath $observerRoot 'executor.lock'
    $lockStream = [IO.File]::Open($lockPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    $lockData = $utf8.GetBytes(([ordered]@{ iniciadoUtc=$record.iniciadoUtc; acao=$Acao; recibo=$receiptPath } | ConvertTo-Json -Compress))
    $lockStream.Write($lockData, 0, $lockData.Length)
    $lockStream.Flush()

    $harness = 'TaskCommand.ObservarEscEsgotoA.cs'
    $source = Resolve-ObservadorPath $PSScriptRoot $harness
    $common = Resolve-ObservadorPath $PSScriptRoot 'QaCommon.cs'
    foreach ($file in @($source, $common)) {
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Fonte ausente: $file" }
    }
    # Uma identidade nova por chamada evita reutilizar um assembly ja carregado pelo Revit.
    $identity = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfff') + '-' + [guid]::NewGuid().ToString('N')
    $runDir = Resolve-ObservadorPath $observerRoot ('execucoes/' + $identity)
    if (Test-Path -LiteralPath $runDir) { throw 'Pasta de execucao ja existe.' }
    New-Item -ItemType Directory -Path $runDir | Out-Null
    $dll = Resolve-ObservadorPath $runDir ('ObservadorEsc-' + $identity + '.dll')
    $generated = Resolve-ObservadorPath $runDir 'Local.cs'
    $compileLog = Resolve-ObservadorPath $runDir 'compilacao.log'
    [IO.File]::WriteAllText($generated, $fonteLocal, $utf8)
    $record.fontes = @(@($source, $common, $generated) | ForEach-Object {
        [ordered]@{ arquivo=$_; sha256=(Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash }
    })
    $csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $references = @(
        'C:\Program Files\Autodesk\Revit 2023\RevitAPI.dll',
        'C:\Program Files\Autodesk\Revit 2023\RevitAPIUI.dll'
    )
    foreach ($file in @($csc) + $references) {
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Compilador/referencia ausente: $file" }
    }
    $arguments = @('/nologo', '/target:library', '/platform:x64', '/langversion:5', '/warnaserror+', '/codepage:65001', "/out:$dll")
    $arguments += @($references | ForEach-Object { '/r:' + $_ })
    $arguments += @('/r:System.Web.Extensions.dll', $common, $source, $generated)
    $compilerOutput = @(& $csc @arguments 2>&1 | ForEach-Object { [string]$_ })
    $compilerExitCode = $LASTEXITCODE
    [IO.File]::WriteAllLines($compileLog, [string[]]$compilerOutput, $utf8)
    $record.compilacao = [ordered]@{ codigo=$compilerExitCode; log=$compileLog }
    if ($compilerExitCode -ne 0 -or -not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Compilacao falhou; veja $compileLog" }
    $record.dll = [ordered]@{ arquivo=$dll; sha256=(Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash }
    $request = [ordered]@{ modo=$Acao }
    $requestJson = $request | ConvertTo-Json -Compress
    $requestPath = Resolve-ObservadorPath $observerRoot 'pedido.json'
    [IO.File]::WriteAllText((Resolve-ObservadorPath $runDir 'pedido.json'), $requestJson, $utf8)
    [IO.File]::WriteAllText($requestPath, $requestJson, $utf8)
    $record.pedido = $request
    $attemptedSend = $true
    $record.enviado = $true
    & $send -Dll $dll -Root $observerRoot -TimeoutSeconds $TimeoutSeconds | ForEach-Object { $bridgeLines.Add([string]$_) }
    $record.ponte = @($bridgeLines.ToArray())
    # Status final, inclusive erro, libera o pedido. Timeout ambiguo conserva o bloqueio para revisao.
    $definitiveReply = @($record.ponte | Where-Object { $_ -match '^status=(complete|error|failed)$' }).Count -eq 1
    $native = Read-PonteResult $record.ponte
    $record.resultado = $native
    $record.ok = $native.ok
    if (-not $native.ok) { throw "Observador retornou ok=false: $($native.erroHarness)" }
}
catch {
    $record.ok = $false
    $record.erro = $_.Exception.Message
    $failure = $_
}
finally {
    $record.ponte = @($bridgeLines.ToArray())
    if ($null -ne $lockStream) {
        $lockStream.Dispose()
        $record.bloqueioRetido = $attemptedSend -and -not $definitiveReply
        $record.bloqueio = $lockPath
        if (-not $record.bloqueioRetido) {
            try { Remove-Item -LiteralPath $lockPath -ErrorAction Stop }
            catch {
                $record.bloqueioRetido = $true
                $record.ok = $false
                $record.erroLiberacao = $_.Exception.Message
                if ($null -eq $failure) { $failure = $_ }
            }
        }
    }
    $record.concluidoUtc = [DateTime]::UtcNow.ToString('o')
    if ($null -ne $receiptStream) {
        try {
            $bytes = $utf8.GetBytes(($record | ConvertTo-Json -Depth 100))
            $receiptStream.Write($bytes, 0, $bytes.Length)
            $receiptStream.Flush()
        }
        finally { $receiptStream.Dispose() }
    }
}
$record | ConvertTo-Json -Depth 100 -Compress
if ($null -ne $failure) { throw $failure }
