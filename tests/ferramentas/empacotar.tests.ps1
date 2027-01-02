# Empacota com uma compilacao simulada (-SemCompilar -Desenvolvimento) e instala o pacote gerado numa pasta
# temporaria com o instalar.ps1: confere o contrato entre os dois scripts sem Revit, sem dotnet e sem git.
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tests\ferramentas\empacotar.tests.ps1
param(
    [string]$BaseTemporaria = [IO.Path]::GetTempPath()
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$empacotador = Join-Path $repo 'tools\empacotar.ps1'
$instalador = Join-Path $repo 'tools\instalar.ps1'
$powershell = Join-Path $PSHOME 'powershell.exe'

$base = (Get-Item -LiteralPath $BaseTemporaria).FullName.TrimEnd('\')
$nomeTeste = 'trichesmep-hidro-empacotar-' + [Guid]::NewGuid().ToString('N')
$temporaria = Join-Path $base $nomeTeste
$saida = Join-Path $temporaria 'artifacts'
$nuget = Join-Path $temporaria 'nuget'
$addins = Join-Path $temporaria 'Addins'
$build = Join-Path $saida '_build\versao'
$data = '20261201'
$script:verificacoes = 0

function Conferir([bool]$Condicao, [string]$Descricao, [string]$Detalhe) {
    if (-not $Condicao) { throw "FALHOU: $Descricao. $Detalhe" }
    $script:verificacoes++
    Write-Host "OK $script:verificacoes - $Descricao"
}

function Escrever([string]$Caminho, [string]$Conteudo) {
    New-Item -ItemType Directory -Path (Split-Path -Parent $Caminho) -Force | Out-Null
    [IO.File]::WriteAllText($Caminho, $Conteudo)
}

function Hash([string]$Caminho) {
    (Get-FileHash -Algorithm SHA256 -LiteralPath $Caminho).Hash.ToLowerInvariant()
}

function Rodar([string]$Script, [string[]]$Argumentos) {
    $texto = & $powershell -NoProfile -ExecutionPolicy Bypass -File $Script @Argumentos
    [pscustomobject]@{ Codigo = $LASTEXITCODE; Saida = $texto -join [Environment]::NewLine }
}

function Empacotar([string]$Versao) {
    Rodar $empacotador @('-Versao', $Versao, '-Data', $data, '-Raiz', $repo, '-Saida', $saida, '-PastaNuGet', $nuget, '-SemCompilar', '-Desenvolvimento')
}

New-Item -ItemType Directory -Path $temporaria | Out-Null
try {
    # Compilacao simulada com os nomes que o csproj produz; faixa.json e o real, para os icones baterem.
    foreach ($dll in 'TrichesMEP.Hidro.dll', 'TrichesMEP.Hidro.Core.dll', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.Wpf.dll', 'Newtonsoft.Json.dll') {
        Escrever (Join-Path $build $dll) "Binario simulado $dll"
    }
    Copy-Item -LiteralPath (Join-Path $repo 'src\TrichesMEP.Hidro\faixa.json') -Destination $build
    Escrever (Join-Path $build 'ui\estudos-preliminares\index.html') '<!doctype html>'
    Escrever (Join-Path $build 'ui\estudos-preliminares\app.mjs') 'export {};'
    Copy-Item -LiteralPath (Join-Path $repo 'src\TrichesMEP.Hidro\ui\tutorial') -Destination (Join-Path $build 'ui') -Recurse
    foreach ($arquivo in 'ponte.mjs', 'numeros.mjs', 'tema.css') { Escrever (Join-Path $build "ui\comum\$arquivo") $arquivo }
    Escrever (Join-Path $build 'Fonts\Simulada-Regular.ttf') 'fonte'
    # O csproj leva para a compilacao tambem a copia .0001.rfa que o Revit cria ao salvar.
    $familia = 'familias\Shaft_Sugerido_TrichesMEP.rfa'
    Escrever (Join-Path $build $familia) 'familia'
    Escrever (Join-Path $build 'familias\Shaft_Sugerido_TrichesMEP.0001.rfa') 'copia do Revit'
    $faixa = Get-Content -LiteralPath (Join-Path $build 'faixa.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $icones = @(foreach ($botao in $faixa.botoes) { $botao.icone; foreach ($item in @($botao.itens)) { if ($item) { $item.icone } } }) | Where-Object { $_ } | Sort-Object -Unique
    foreach ($icone in $icones) { foreach ($tamanho in '16', '32', '128') { Escrever (Join-Path $build "Icons\${icone}_$tamanho.png") "$icone $tamanho" } }
    Escrever (Join-Path $saida '_build\loader\TrichesMEP.Hidro.Loader.dll') 'Loader simulado'
    Escrever (Join-Path $nuget 'microsoft.web.webview2\1.0.2903.40\runtimes\win-x64\native\WebView2Loader.dll') 'WebView2Loader simulado'

    $versao = "0.0.9_$data"
    $resultado = Empacotar '0.0.9'
    $pacote = Join-Path $saida $versao
    Conferir ($resultado.Codigo -eq 0 -and (Test-Path -LiteralPath $pacote -PathType Container)) 'Pacote e criado com a compilacao simulada' $resultado.Saida

    $linhas = @([IO.File]::ReadAllLines((Join-Path $pacote 'manifesto.sha256')))
    $prefixo = $pacote.TrimEnd('\') + '\'
    $arquivos = @(Get-ChildItem -LiteralPath $pacote -Recurse -File | Where-Object { $_.Name -cne 'manifesto.sha256' } |
        ForEach-Object { $_.FullName.Substring($prefixo.Length) })
    $conferem = @($linhas | Where-Object { $_ -match '^([0-9a-f]{64})  (.+)$' -and (Hash (Join-Path $pacote $Matches[2])) -ceq $Matches[1] })
    Conferir ($linhas.Count -eq $arquivos.Count -and $conferem.Count -eq $linhas.Count) 'Manifesto lista cada arquivo com o SHA-256 certo' "$($linhas.Count) linhas, $($arquivos.Count) arquivos, $($conferem.Count) conferem"
    Conferir ($arquivos -contains 'runtimes\win-x64\native\WebView2Loader.dll' -and @($arquivos | Where-Object { $_ -like 'licencas\*' }).Count -gt 0) 'Pacote leva o WebView2Loader e as licencas'
    $tutorial = @(Get-ChildItem -LiteralPath (Join-Path $build 'ui\tutorial') -Recurse -File |
        ForEach-Object { $_.FullName.Substring($build.Length + 1) })
    Conferir ($tutorial -ccontains 'ui\tutorial\index.html' -and $tutorial -ccontains 'ui\tutorial\capitulos\01.html' -and
        -not (Compare-Object $tutorial @($arquivos -clike 'ui\tutorial\*') -CaseSensitive)) 'Pacote inclui o tutorial completo, com todos os capitulos'
    $familias = @($arquivos -like '*.rfa') -join '|'
    Conferir ($familias -ceq $familia) 'Pacote leva a familia de shaft e nenhuma outra .rfa' "achei '$familias'"
    Conferir ((Hash (Join-Path $saida 'loader\TrichesMEP.Hidro.addin')) -ceq (Hash (Join-Path $repo 'tools\TrichesMEP.Hidro.addin'))) 'Pasta loader leva o manifesto .addin da arvore'

    $resultado = Rodar $instalador @('-Versao', $versao, '-Artefatos', $saida, '-Addins', $addins)
    Conferir ($resultado.Codigo -eq 0) 'Pacote gerado e aceito pelo instalar.ps1' $resultado.Saida
    Conferir (([IO.File]::ReadAllText((Join-Path $addins 'TrichesMEP.Hidro\current.txt'))) -ceq $versao) 'Instalacao ativa o pacote gerado'

    $resultado = Empacotar '0.0.9'
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'ja existe') 'Pacote existente nunca e sobrescrito' $resultado.Saida

    # Um arquivo que o instalador recusaria nao pode virar pacote.
    Escrever (Join-Path $build 'ui\estudos-preliminares\ferramenta.ps1') 'Write-Host 1'
    $resultado = Empacotar '0.0.10'
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'extensao nao permitida no pacote .+ui\\estudos-preliminares\\ferramenta\.ps1') 'Extensao inesperada e recusada no empacotamento' $resultado.Saida
    Conferir (-not (Test-Path -LiteralPath (Join-Path $saida "0.0.10_$data")) -and -not (Test-Path -LiteralPath (Join-Path $saida ".0.0.10_$data.tmp"))) 'Recusa nao deixa pacote nem pasta temporaria'
    Remove-Item -LiteralPath (Join-Path $build 'ui\estudos-preliminares\ferramenta.ps1')

    Escrever (Join-Path $build 'ui\estudos-preliminares\x.rfa') 'familia fora do lugar'
    $resultado = Empacotar '0.0.10'
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'extensao nao permitida no pacote .+ui\\estudos-preliminares\\x\.rfa') 'Familia fora de familias\ e recusada no empacotamento' $resultado.Saida
    Remove-Item -LiteralPath (Join-Path $build 'ui\estudos-preliminares\x.rfa')

    Escrever (Join-Path $build 'ui\estudos-preliminares\nome com espaco.png') 'imagem'
    $resultado = Empacotar '0.0.11'
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'caminho proibido no pacote') 'Nome com espaco e recusado no empacotamento' $resultado.Saida
    Remove-Item -LiteralPath (Join-Path $build 'ui\estudos-preliminares\nome com espaco.png')

    $capitulo = 'ui\tutorial\capitulos\01.html'
    Remove-Item -LiteralPath (Join-Path $build $capitulo)
    $resultado = Empacotar '0.0.12'
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'arquivo ausente na compilacao: ui\\tutorial\\capitulos\\01\.html') 'Recusa tutorial sem o primeiro capitulo' $resultado.Saida
    Copy-Item -LiteralPath (Join-Path $repo "src\TrichesMEP.Hidro\$capitulo") -Destination (Join-Path $build $capitulo)

    Remove-Item -LiteralPath (Join-Path $build $familia)
    $resultado = Empacotar '0.0.12'
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'arquivo ausente na compilacao: familias\\Shaft_Sugerido_TrichesMEP\.rfa') 'Compilacao sem a familia de shaft e recusada' $resultado.Saida

    Write-Host "$script:verificacoes verificacoes passaram."
}
finally {
    $pastaTeste = Get-Item -LiteralPath $temporaria
    if ($pastaTeste.Parent.FullName -cne $base -or $pastaTeste.Name -cne $nomeTeste -or
        ($pastaTeste.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Pasta de teste inesperada: $($pastaTeste.FullName)"
    }
    Remove-Item -LiteralPath $pastaTeste.FullName -Recurse -Force
}
