<#
  Instala um pacote gerado pelo empacotar.ps1 em %APPDATA%\Autodesk\Revit\Addins\2023:
    TrichesMEP.Hidro.addin                       preserva manifestos personalizados; -AtualizarLoader migra o manifesto legado conhecido
    TrichesMEP.Hidro\loader\TrichesMEP.Hidro.Loader.dll  -AtualizarLoader permite atualizar o loader
    TrichesMEP.Hidro\versoes\<versao>\            nunca sobrescrita; conferida por SHA-256 antes e depois da copia
    TrichesMEP.Hidro\current.txt                  gravado por ultimo, de forma atomica
  O manifesto.sha256 so aceita caminhos relativos simples, com extensao de $ExtensoesPermitidas ou .rfa direto em familias\.
  Loader e .addin sao gravados como <nome>.novo e trocados com File.Replace. Qualquer falha antes de
  current.txt mudar apaga a pasta de versao criada nesta execucao (so arquivos do manifesto) e deixa a
  versao ativa; loader e .addin ja trocados ficam (servem a qualquer versao) e a mensagem os cita.
  O instalador EXE (tools\installer) restaura tambem esses dois.
  Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tools\instalar.ps1 -Versao 1.0.0_20261014
  Tambem aceita revisao interna _r01.._r99, mantendo cada pasta instalada imutavel.
  Este arquivo usa apenas ASCII: o Windows PowerShell 5.1 le .ps1 sem BOM como ANSI.
#>
param(
    [Parameter(Mandatory = $true)][string]$Versao,
    [string]$Artefatos = '',
    [string]$Addins = '',
    [switch]$AtualizarLoader
)

$ErrorActionPreference = 'Stop'

function Falhar([string]$mensagem) {
    Write-Host "ERRO: $mensagem"
    exit 1
}

function Hash([string]$arquivo) {
    return (Get-FileHash -Algorithm SHA256 -LiteralPath $arquivo).Hash.ToLowerInvariant()
}

function Completo([string]$caminho) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($caminho)
}

# Mesma lista do empacotar.ps1 (tests\ferramentas\scripts.tests.ps1 confere que as duas sao iguais).
$ExtensoesPermitidas = @('.css', '.dll', '.html', '.json', '.md', '.mjs', '.png', '.ttf', '.txt', '.webp', '.woff2')

# Caminho relativo seguro: segmentos separados por '\', cada um com letras, digitos, '.', '_' ou '-' e sem
# comecar por '.'; assim nao passam '/', ':', raiz, '..' nem nomes ocultos. Extensao da lista acima ou .rfa.
function MotivoDeRecusa([string]$caminho) {
    if ($caminho -cnotmatch '^[A-Za-z0-9]([A-Za-z0-9._-]*[A-Za-z0-9_-])?(\\[A-Za-z0-9]([A-Za-z0-9._-]*[A-Za-z0-9_-])?)*$') { return 'caminho proibido' }
    foreach ($segmento in $caminho.Split('\')) {
        if ($segmento -match '^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)') { return 'caminho proibido' }
    }
    # Familia do Revit: so direto em familias\.
    if ($caminho -cmatch '^familias\\[^\\]+\.rfa$') { return $null }
    if ($ExtensoesPermitidas -notcontains [IO.Path]::GetExtension($caminho).ToLowerInvariant()) { return 'extensao nao permitida' }
    return $null
}

function LerManifesto([string]$pasta) {
    $arquivo = Join-Path $pasta 'manifesto.sha256'
    if (-not (Test-Path -LiteralPath $arquivo -PathType Leaf)) { Falhar "manifesto.sha256 ausente em $pasta" }
    $itens = New-Object System.Collections.Generic.List[object]
    $vistos = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($linha in [IO.File]::ReadAllLines($arquivo)) {
        if ($linha -eq '') { continue }
        if ($linha -notmatch '^([0-9a-f]{64})  (.+)$') { Falhar "linha invalida no manifesto: $linha" }
        $caminho = $Matches[2]
        $motivo = MotivoDeRecusa $caminho
        if ($motivo) { Falhar "$motivo no manifesto: $caminho" }
        if (-not $vistos.Add($caminho)) { Falhar "caminho repetido no manifesto: $caminho" }
        $itens.Add([pscustomobject]@{ Hash = $Matches[1]; Caminho = $caminho })
    }
    if ($itens.Count -eq 0) { Falhar "manifesto vazio em $pasta" }
    return ,$itens
}

function EhRedirecionamento($item) {
    return [bool]($item.Attributes -band [IO.FileAttributes]::ReparsePoint)
}

# Remove so o que o manifesto lista (e o proprio manifesto) e as pastas que ficarem vazias. Devolve $null
# quando a pasta sumiu, ou o caminho dela quando sobrou algo: nada fora do manifesto e apagado.
# Percorre a arvore sem entrar em redirecionamentos (o -Recurse do 5.1 entra em junctions).
function TemRedirecionamento([string]$pasta) {
    $pendentes = New-Object System.Collections.Generic.Stack[string]
    $pendentes.Push($pasta)
    while ($pendentes.Count -gt 0) {
        foreach ($item in @(Get-ChildItem -LiteralPath $pendentes.Pop() -Force)) {
            if (EhRedirecionamento $item) { return $true }
            if ($item.PSIsContainer) { $pendentes.Push($item.FullName) }
        }
    }
    return $false
}

function RemoverCopia([string]$pasta, $itens) {
    $raizCopia = Get-Item -LiteralPath $pasta -Force -ErrorAction SilentlyContinue
    if ($null -eq $raizCopia) { return $null }
    if (-not $raizCopia.PSIsContainer -or (EhRedirecionamento $raizCopia) -or (TemRedirecionamento $pasta)) { return $pasta }
    foreach ($relativo in @(@($itens | ForEach-Object { $_.Caminho }) + 'manifesto.sha256')) {
        $arquivo = Get-Item -LiteralPath (Join-Path $pasta $relativo) -Force -ErrorAction SilentlyContinue
        if ($null -ne $arquivo -and -not $arquivo.PSIsContainer -and -not (EhRedirecionamento $arquivo)) {
            Remove-Item -LiteralPath $arquivo.FullName -Force
        }
    }
    $subpastas = @(Get-ChildItem -LiteralPath $pasta -Recurse -Directory -Force | Sort-Object { $_.FullName.Length } -Descending)
    foreach ($subpasta in $subpastas) {
        if (-not (EhRedirecionamento $subpasta) -and @(Get-ChildItem -LiteralPath $subpasta.FullName -Force).Count -eq 0) {
            Remove-Item -LiteralPath $subpasta.FullName -Force
        }
    }
    if (@(Get-ChildItem -LiteralPath $pasta -Force).Count -gt 0) { return $pasta }
    Remove-Item -LiteralPath $pasta -Force
    return $null
}

# Apaga um arquivo temporario de nome conhecido; nunca uma pasta nem um redirecionamento.
function RemoverArquivo([string]$arquivo) {
    $item = Get-Item -LiteralPath $arquivo -Force -ErrorAction SilentlyContinue
    if ($null -eq $item) { return }
    # throw, nao Falhar: quem chama esta dentro de try e precisa desfazer o resto antes de sair.
    if ($item.PSIsContainer -or (EhRedirecionamento $item)) { throw "caminho temporario inesperado: $arquivo" }
    Remove-Item -LiteralPath $arquivo -Force
}

# Loader e .addin ja trocados nesta execucao: nao voltam numa falha posterior (servem a qualquer versao).
$script:trocados = @()

# Falha depois da copia temporaria: apaga a copia e informa que nada foi ativado.
function Desistir([string]$temp, $itens, [string]$mensagem) {
    $sobra = RemoverCopia $temp $itens
    if ($sobra) { $mensagem += " (a pasta $sobra ficou: tem arquivos fora do manifesto ou redirecionamentos)" }
    if ($script:trocados.Count -gt 0) { $mensagem += " (ja atualizados nesta execucao: $($script:trocados -join ', '))" }
    Falhar $mensagem
}

# Devolve a primeira divergencia entre a pasta e o manifesto, ou $null se tudo confere.
function Divergencia([string]$pasta, $itens) {
    $listados = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($item in $itens) {
        [void]$listados.Add($item.Caminho)
        $arquivo = Join-Path $pasta $item.Caminho
        if (-not (Test-Path -LiteralPath $arquivo -PathType Leaf)) { return "arquivo ausente: $($item.Caminho)" }
        if ((Hash $arquivo) -ne $item.Hash) { return "SHA-256 diferente: $($item.Caminho)" }
    }
    $base = $pasta.TrimEnd('\') + '\'
    foreach ($f in Get-ChildItem -LiteralPath $pasta -Recurse -File) {
        $relativo = $f.FullName.Substring($base.Length)
        if ($relativo -ne 'manifesto.sha256' -and -not $listados.Contains($relativo)) { return "arquivo fora do manifesto: $relativo" }
    }
    return $null
}

try {
    if ($Versao -notmatch '^\d+\.\d+\.\d+_\d{8}(?:_r(?:0[1-9]|[1-9]\d))?$') { Falhar "nome de versao invalido '$Versao' (use 1.2.3_aaaammdd)" }
    # $PSScriptRoot fica vazio nos valores padrao do param() no PowerShell 5.1 com -File.
    if (-not $Artefatos) { $Artefatos = Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts' }
    if (-not $Addins) { $Addins = Join-Path $env:APPDATA 'Autodesk\Revit\Addins\2023' }
    $Artefatos = Completo $Artefatos
    $Addins = Completo $Addins

    $origem = Join-Path $Artefatos $Versao
    if (-not (Test-Path -LiteralPath $origem -PathType Container)) { Falhar "pacote nao encontrado: $origem" }
    $raiz = Join-Path $Addins 'TrichesMEP.Hidro'
    $versoes = Join-Path $raiz 'versoes'
    $destino = Join-Path $versoes $Versao
    if (Test-Path -LiteralPath $destino) { Falhar "a versao $Versao ja esta instalada em $destino; uma pasta de versao instalada nunca e sobrescrita" }

    $itens = LerManifesto $origem
    $erro = Divergencia $origem $itens
    if ($erro) { Falhar "pacote corrompido ($erro)" }

    $arquivoAddin = Join-Path $Artefatos 'loader\TrichesMEP.Hidro.addin'
    if (-not (Test-Path -LiteralPath $arquivoAddin -PathType Leaf)) { Falhar "manifesto do Hidro ausente: $arquivoAddin" }
    [xml]$registro = Get-Content -LiteralPath $arquivoAddin -Raw
    $entradas = @($registro.SelectNodes('/RevitAddIns/AddIn'))
    if ($entradas.Count -ne 1 -or
        $entradas[0].GetAttribute('Type') -cne 'Application' -or
        [string]$entradas[0].AddInId -ne '9DE761C4-777C-480D-98AC-B9611FEFCA91' -or
        [string]$entradas[0].FullClassName -cne 'TrichesMEP.Hidro.Loader.App' -or
        [string]$entradas[0].Assembly -cne 'TrichesMEP.Hidro\loader\TrichesMEP.Hidro.Loader.dll') {
        Falhar 'manifesto .addin do pacote nao pertence ao TrichesMEP Hidro'
    }

    # Loader e manifesto do Revit: decide tudo antes de mexer em qualquer arquivo.
    # Mesmo manifesto em LF (pacotes R90/R91 e posteriores) e em CRLF (release v0.2.0-r91, gerada num checkout
    # anterior ao eol=lf do .gitattributes). -AtualizarLoader troca qualquer um dos dois pelo do pacote.
    $shaAddinsConhecidos = @(
        'f5bb6d81886d688d5e73f813c453d9c5c5974c12642a7ecef8c3f78cd3651bca',
        'a48f5b7e070a76aea7bfce273407ffb6632afb6b703b0666412c266d8f7f6c93'
    )
    $pares = @(
        [pscustomobject]@{ Nome = 'TrichesMEP.Hidro.Loader.dll'; Origem = (Join-Path $Artefatos 'loader\TrichesMEP.Hidro.Loader.dll'); Destino = (Join-Path $raiz 'loader\TrichesMEP.Hidro.Loader.dll'); Acao = '' },
        [pscustomobject]@{ Nome = 'TrichesMEP.Hidro.addin'; Origem = (Join-Path $Artefatos 'loader\TrichesMEP.Hidro.addin'); Destino = (Join-Path $Addins 'TrichesMEP.Hidro.addin'); Acao = '' }
    )
    foreach ($par in $pares) {
        if (-not (Test-Path -LiteralPath $par.Origem -PathType Leaf)) { Falhar "arquivo do loader ausente: $($par.Origem)" }
        $instalado = Get-Item -LiteralPath $par.Destino -Force -ErrorAction SilentlyContinue
        if ($null -eq $instalado) { $par.Acao = 'instalar'; continue }
        $eManifesto = $par.Nome -eq 'TrichesMEP.Hidro.addin'
        if ($eManifesto -and ($instalado.PSIsContainer -or ($instalado.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            Falhar 'O manifesto TrichesMEP.Hidro.addin existente foi preservado. O caminho nao e um arquivo regular.'
        }
        $shaInstalado = Hash $par.Destino
        if ($shaInstalado -eq (Hash $par.Origem)) { $par.Acao = 'manter' }
        elseif ($eManifesto -and $shaAddinsConhecidos -notcontains $shaInstalado) {
            Falhar 'O manifesto TrichesMEP.Hidro.addin e a instalacao existente foram preservados. Consulte o suporte.'
        }
        elseif ($AtualizarLoader) { $par.Acao = 'atualizar' }
        else { Falhar "$($par.Nome) instalado e diferente do pacote; feche o Revit e rode de novo com -AtualizarLoader para substitui-lo" }
    }

    $atual = Join-Path $raiz 'current.txt'
    $itemAtual = Get-Item -LiteralPath $atual -Force -ErrorAction SilentlyContinue
    if ($null -ne $itemAtual -and ($itemAtual.PSIsContainer -or (EhRedirecionamento $itemAtual))) { Falhar "current.txt nao e um arquivo regular: $atual" }
    $anterior = ''
    if ($null -ne $itemAtual) { $anterior = [IO.File]::ReadAllText($atual).Trim() }

    # Copia para uma pasta temporaria e confere por SHA-256 antes de qualquer outra mudanca.
    New-Item -ItemType Directory -Path $versoes -Force | Out-Null
    $temp = Join-Path $versoes ".$Versao.copiando"
    # Sobra de uma execucao interrompida: sai so o que o manifesto lista.
    if (RemoverCopia $temp $itens) { Falhar "a pasta temporaria $temp tem arquivos fora do manifesto ou redirecionamentos; confira e apague-a antes de instalar" }
    Copy-Item -LiteralPath $origem -Destination $temp -Recurse
    $erro = Divergencia $temp $itens
    if ($erro) { Desistir $temp $itens "copia divergente ($erro); nada foi instalado" }

    # Loader e manifesto do Revit antes de a versao ganhar o nome. Cada um e gravado ao lado (.novo),
    # conferido e so entao trocado de uma vez: se a troca falhar (loader travado pelo Revit aberto), o
    # arquivo instalado fica intacto, o .novo e a pasta temporaria saem e e possivel rodar de novo.
    foreach ($par in $pares) {
        if ($par.Acao -eq 'manter') {
            Write-Host "$($par.Nome): igual ao instalado, mantido"
            continue
        }
        $novoArquivo = "$($par.Destino).novo"
        try {
            New-Item -ItemType Directory -Path (Split-Path -Parent $par.Destino) -Force | Out-Null
            RemoverArquivo $novoArquivo
            Copy-Item -LiteralPath $par.Origem -Destination $novoArquivo
            if ((Hash $novoArquivo) -ne (Hash $par.Origem)) { throw "copia divergente em $novoArquivo" }
            if ($par.Acao -eq 'instalar') { [IO.File]::Move($novoArquivo, $par.Destino) }
            else { [IO.File]::Replace($novoArquivo, $par.Destino, [NullString]::Value) }
        }
        catch {
            $motivo = $_.Exception.Message
            try { RemoverArquivo $novoArquivo } catch { }
            Desistir $temp $itens "nao foi possivel gravar $($par.Destino): $motivo; a versao ativa nao mudou"
        }
        if ((Hash $par.Destino) -ne (Hash $par.Origem)) { Desistir $temp $itens "$($par.Nome): copia divergente em $($par.Destino)" }
        $script:trocados += $par.Nome
        if ($par.Acao -eq 'instalar') { Write-Host "$($par.Nome): instalado" } else { Write-Host "$($par.Nome): atualizado" }
    }

    Move-Item -LiteralPath $temp -Destination $destino
    # Confere de novo com o nome final: so uma pasta integra pode virar a versao ativa.
    $erro = Divergencia $destino $itens
    if ($erro) { Desistir $destino $itens "a pasta $destino divergiu do pacote ($erro); nada foi ativado e a versao ativa continua '$anterior'" }
    Write-Host "Versao copiada e conferida (SHA-256): $destino"

    # current.txt por ultimo: grava ao lado, le de volta e troca de uma vez.
    $novo = "$atual.tmp"
    try {
        RemoverArquivo $novo
        [IO.File]::WriteAllText($novo, $Versao, (New-Object System.Text.UTF8Encoding($false)))
        if ([IO.File]::ReadAllText($novo) -cne $Versao) { throw "conteudo divergente em $novo" }
        if ($null -ne $itemAtual) { [IO.File]::Replace($novo, $atual, [NullString]::Value) }
        else { [IO.File]::Move($novo, $atual) }
    }
    catch {
        $motivo = $_.Exception.Message
        try { RemoverArquivo $novo } catch { }
        # A pasta nasceu nesta execucao e nunca ficou ativa: sai, para que rodar de novo funcione.
        Desistir $destino $itens "current.txt nao foi trocado ($motivo); a versao $Versao nao foi ativada e a versao ativa continua '$anterior'"
    }
    if ([IO.File]::ReadAllText($atual).Trim() -cne $Versao) { Falhar "current.txt nao aponta para $Versao depois da troca" }
    if ($anterior) { Write-Host "current.txt: $anterior -> $Versao" } else { Write-Host "current.txt: $Versao" }
    Write-Host 'Instalacao concluida. O proximo clique usa a versao nova; icones e textos da faixa mudam ao reabrir o Revit.'
    exit 0
}
catch {
    Write-Host "ERRO: $($_.Exception.Message)"
    exit 1
}
