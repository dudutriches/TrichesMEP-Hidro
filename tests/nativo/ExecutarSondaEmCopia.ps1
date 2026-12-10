# Compartilhado pelas sondas que abrem uma copia do RVT e publicam um recibo JSON.
function Ler-AssinaturaDaEvidencia($Caminho, $Modelo, [scriptblock]$Validar) {
    $arquivo = Get-Item -LiteralPath $Caminho -Force
    if ($arquivo.PSIsContainer -or ($arquivo.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $arquivo.LinkType -eq 'HardLink') {
        throw "A evidencia deve ser um arquivo regular sem links: $Caminho."
    }
    $bytes = [IO.File]::ReadAllBytes($arquivo.FullName)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $assinatura = [BitConverter]::ToString($sha.ComputeHash($bytes))
        # Inclui aliases do mesmo arquivo, por exemplo um caminho 8.3 ou uma pasta ligada por junction.
        if ($arquivo.Length -eq $Modelo.Length) {
            $fonte = $Modelo.Open([IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
            try {
                if ($assinatura -ceq [BitConverter]::ToString($sha.ComputeHash($fonte))) {
                    throw 'O arquivo de evidencia coincide com o modelo de origem.'
                }
            } finally { $fonte.Dispose() }
        }
    } finally { $sha.Dispose() }
    try { $r = [Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xfeff) | ConvertFrom-Json }
    catch { throw "O destino nao e um recibo JSON desta sonda: $Caminho." }
    if ($r.aprovado -isnot [bool] -or !(& $Validar $r)) { throw "O destino nao e um recibo desta sonda: $Caminho." }
    $assinatura
}

function Preparar-EvidenciaDaSonda($Evidencia, $ModeloBase, [scriptblock]$Validar) {
    $caminho = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Evidencia)
    if ([IO.Path]::GetExtension($caminho) -ine '.json' -or
        [IO.Path]::GetFileName($caminho).IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0) {
        throw 'Escolha um arquivo .json para a evidencia.'
    }
    if (![IO.Directory]::Exists([IO.Path]::GetDirectoryName($caminho))) { throw 'A pasta da evidencia nao existe.' }
    $modelo = Get-Item -LiteralPath $ModeloBase
    $assinatura = if (Test-Path -LiteralPath $caminho) { Ler-AssinaturaDaEvidencia $caminho $modelo $Validar }
    [pscustomobject]@{ Caminho=$caminho; Modelo=$modelo; Assinatura=$assinatura; Validar=$Validar }
}

function Publicar-EvidenciaDaSonda($Destino, [string]$Json) {
    $r = $Json | ConvertFrom-Json
    if ($r.aprovado -isnot [bool] -or !(& $Destino.Validar $r)) { throw 'Recibo da sonda sem o resultado esperado.' }
    $caminho = $Destino.Caminho
    $pasta = [IO.Path]::GetDirectoryName($caminho)
    $id = [Guid]::NewGuid().ToString('N')
    $temporario = Join-Path $pasta "$id.tmp"
    $stream = [IO.File]::Open($temporario, 'CreateNew', 'Write', 'None')
    try {
        try {
            $bytes = [Text.Encoding]::UTF8.GetBytes($Json)
            $stream.Write($bytes, 0, $bytes.Length)
        } finally { $stream.Dispose() }
        if ($Destino.Assinatura) {
            if ((Ler-AssinaturaDaEvidencia $caminho $Destino.Modelo $Destino.Validar) -cne $Destino.Assinatura) {
                throw "O recibo foi alterado durante o ensaio: $caminho."
            }
            $historico = Join-Path $pasta ([IO.Path]::GetFileNameWithoutExtension($caminho) + ".$id.anterior.json")
            [IO.File]::Move($caminho, $historico)
            try {
                # Valida o arquivo efetivamente movido, inclusive se algum processo trocou o destino entre os dois passos.
                if ((Ler-AssinaturaDaEvidencia $historico $Destino.Modelo $Destino.Validar) -cne $Destino.Assinatura) {
                    throw "O recibo foi alterado durante a publicacao: $caminho."
                }
                [IO.File]::Move($temporario, $caminho)
            } catch {
                try { [IO.File]::Move($historico, $caminho) }
                catch { Write-Warning "O destino mudou. O arquivo anterior foi preservado em $historico." }
                throw
            }
        } else {
            # File.Move nao substitui um arquivo criado durante a execucao.
            [IO.File]::Move($temporario, $caminho)
        }
    } finally { if ([IO.File]::Exists($temporario)) { [IO.File]::Delete($temporario) } }
    $r
}

function Executar-SondaEmCopia($ModeloBase, $Copia, $Ponte, $Sonda, $Destino) {
    $enviar = (Get-Item -LiteralPath (Join-Path $Ponte 'send.ps1')).FullName
    $pasta = [IO.Path]::GetDirectoryName($Copia)
    $fonte = (Get-Item -LiteralPath $ModeloBase).Open([IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    try {
        $arquivo = [IO.File]::Open($Copia, 'CreateNew', 'Write', 'None')
        try { $fonte.CopyTo($arquivo) } catch {
            $arquivo.Dispose()
            [IO.File]::Delete($Copia)
            throw
        } finally { $arquivo.Dispose() }
    } finally { $fonte.Dispose() }

    $podeRemover = $false
    try {
        $recibo = & $enviar -Dll $Sonda -Root $pasta -TimeoutSeconds 300 -AsJson | ConvertFrom-Json
        # Um timeout ainda pode anteceder a abertura da copia no Revit.
        $podeRemover = $recibo.status -in 'complete','withdrawn' -or
            $recibo.outcome -in 'rejected','returned','failed' -or $recibo.error_code -eq 'PREFLIGHT_FAILED'
        if ($recibo.status -ne 'complete') { throw "Ponte: $($recibo.status) $($recibo.id) $($recibo.exception)" }
        Publicar-EvidenciaDaSonda $Destino $recibo.result
    } finally {
        if ($podeRemover -and !(Test-Path -LiteralPath (Join-Path $pasta 'modelo-em-uso'))) {
            [IO.File]::Delete($Copia)
        } else {
            Write-Warning "Copia preservada em $Copia. Confirme o encerramento do pedido e o fechamento no Revit antes de remove-la."
        }
    }
}
