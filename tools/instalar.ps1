<#
  Instala um pacote gerado pelo empacotar.ps1 em %APPDATA%\Autodesk\Revit\Addins\2023:
    TrichesMEP.Hidro.addin                       preserva manifestos personalizados; -AtualizarLoader migra o manifesto legado conhecido
    TrichesMEP.Hidro\loader\TrichesMEP.Hidro.Loader.dll  -AtualizarLoader permite atualizar o loader
    TrichesMEP.Hidro\versoes\<versao>\            nunca sobrescrita; conferida por SHA-256
    TrichesMEP.Hidro\current.txt                  gravado por ultimo, de forma atomica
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

function LerManifesto([string]$pasta) {
    $arquivo = Join-Path $pasta 'manifesto.sha256'
    if (-not (Test-Path -LiteralPath $arquivo -PathType Leaf)) { Falhar "manifesto.sha256 ausente em $pasta" }
    $itens = New-Object System.Collections.Generic.List[object]
    foreach ($linha in [IO.File]::ReadAllLines($arquivo)) {
        if ($linha -eq '') { continue }
        if ($linha -notmatch '^([0-9a-f]{64})  (.+)$') { Falhar "linha invalida no manifesto: $linha" }
        $caminho = $Matches[2]
        if ([IO.Path]::IsPathRooted($caminho) -or $caminho -match '(^|\\)\.\.(\\|$)') { Falhar "caminho proibido no manifesto: $caminho" }
        $itens.Add([pscustomobject]@{ Hash = $Matches[1]; Caminho = $caminho })
    }
    if ($itens.Count -eq 0) { Falhar "manifesto vazio em $pasta" }
    return ,$itens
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
    $shaAddinLegadoR90R91 = 'f5bb6d81886d688d5e73f813c453d9c5c5974c12642a7ecef8c3f78cd3651bca'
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
        elseif ($eManifesto -and $shaInstalado -ne $shaAddinLegadoR90R91) {
            Falhar 'O manifesto TrichesMEP.Hidro.addin e a instalacao existente foram preservados. Consulte o suporte.'
        }
        elseif ($AtualizarLoader) { $par.Acao = 'atualizar' }
        else { Falhar "$($par.Nome) instalado e diferente do pacote; feche o Revit e rode de novo com -AtualizarLoader para substitui-lo" }
    }

    # Copia para uma pasta temporaria e confere por SHA-256 antes de qualquer outra mudanca.
    New-Item -ItemType Directory -Path $versoes -Force | Out-Null
    $temp = Join-Path $versoes ".$Versao.copiando"
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
    Copy-Item -LiteralPath $origem -Destination $temp -Recurse
    $erro = Divergencia $temp $itens
    if ($erro) {
        Remove-Item -LiteralPath $temp -Recurse -Force
        Falhar "copia divergente ($erro); nada foi instalado"
    }

    # Loader e manifesto do Revit antes de a versao ganhar o nome: se a gravacao falhar (loader
    # travado pelo Revit aberto), a pasta temporaria sai e e possivel rodar de novo.
    foreach ($par in $pares) {
        if ($par.Acao -eq 'manter') {
            Write-Host "$($par.Nome): igual ao instalado, mantido"
            continue
        }
        try {
            New-Item -ItemType Directory -Path (Split-Path -Parent $par.Destino) -Force | Out-Null
            Copy-Item -LiteralPath $par.Origem -Destination $par.Destino -Force
        }
        catch {
            Remove-Item -LiteralPath $temp -Recurse -Force
            Falhar "nao foi possivel gravar $($par.Destino): $($_.Exception.Message)"
        }
        if ((Hash $par.Destino) -ne (Hash $par.Origem)) {
            Remove-Item -LiteralPath $temp -Recurse -Force
            Falhar "$($par.Nome): copia divergente em $($par.Destino)"
        }
        if ($par.Acao -eq 'instalar') { Write-Host "$($par.Nome): instalado" } else { Write-Host "$($par.Nome): atualizado" }
    }

    Move-Item -LiteralPath $temp -Destination $destino
    Write-Host "Versao copiada e conferida (SHA-256): $destino"

    # current.txt por ultimo: grava ao lado e troca de uma vez.
    $atual = Join-Path $raiz 'current.txt'
    $novo = "$atual.tmp"
    $anterior = ''
    if (Test-Path -LiteralPath $atual) { $anterior = [IO.File]::ReadAllText($atual).Trim() }
    [IO.File]::WriteAllText($novo, $Versao, (New-Object System.Text.UTF8Encoding($false)))
    if (Test-Path -LiteralPath $atual) { [IO.File]::Replace($novo, $atual, [NullString]::Value) }
    else { [IO.File]::Move($novo, $atual) }
    if ($anterior) { Write-Host "current.txt: $anterior -> $Versao" } else { Write-Host "current.txt: $Versao" }
    Write-Host 'Instalacao concluida. O proximo clique usa a versao nova; icones e textos da faixa mudam ao reabrir o Revit.'
    exit 0
}
catch {
    Write-Host "ERRO: $($_.Exception.Message)"
    exit 1
}
