<#
  Empacota uma versao do TrichesMEP.Hidro:
    artifacts\<versao>_<aaaammdd>\   arquivos da versao + manifesto.sha256
    artifacts\loader\                TrichesMEP.Hidro.Loader.dll + TrichesMEP.Hidro.addin
  Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tools\empacotar.ps1 -Versao 1.0.0
  Mesma versao publica: -RevisaoPacote 2 -RevisaoAssembly 2493 gera <versao>_<data>_r02,
  com identidade de assembly exclusiva, sem alterar o SemVer informado em -Versao.
  Exige arvore limpa num commit ja na origin/main do GitHub; -Desenvolvimento libera um pacote de teste,
  e -SemCompilar sem ele recusa o _build desse pacote.
  Este arquivo usa apenas ASCII: o Windows PowerShell 5.1 le .ps1 sem BOM como ANSI.
#>
param(
    [Parameter(Mandatory = $true)][string]$Versao,
    [string]$Data = (Get-Date -Format 'yyyyMMdd'),
    [string]$Raiz = '',
    [string]$Saida = '',
    [string]$PastaNuGet = '',
    [string]$DotNet = 'dotnet',
    [switch]$SemCompilar,
    [switch]$Desenvolvimento,
    [int]$RevisaoPacote = 0,
    [int]$RevisaoAssembly = -1
)

$ErrorActionPreference = 'Stop'
$VersaoWebView2 = '1.0.2903.40'
$ArquivosDaVersao = @(
    'TrichesMEP.Hidro.dll',
    'TrichesMEP.Hidro.Core.dll',
    'Microsoft.Web.WebView2.Core.dll',
    'Microsoft.Web.WebView2.Wpf.dll',
    'Newtonsoft.Json.dll',
    'faixa.json',
    # Pelo nome: ao salvar, o Revit cria copias .0001.rfa, que o csproj tambem leva para a compilacao.
    'familias\Shaft_Sugerido_TrichesMEP.rfa'
)

# Mesma lista do instalar.ps1: um pacote com outro nome ou extensao seria recusado na instalacao.
$ExtensoesPermitidas = @('.css', '.dll', '.html', '.json', '.md', '.mjs', '.png', '.ttf', '.txt', '.webp', '.woff2')

function Falhar([string]$mensagem) {
    Write-Host "ERRO: $mensagem"
    exit 1
}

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

# Apaga uma pasta gerada por este script: so filha direta de $Saida, com nome conhecido e sem redirecionamento.
function RemoverGerada([string]$pasta) {
    $item = Get-Item -LiteralPath $pasta -Force -ErrorAction SilentlyContinue
    if ($null -eq $item) { return }
    $nomeOk = $item.Name -ceq '_build' -or $item.Name -ceq 'loader' -or $item.Name -cmatch '^\.\d+\.\d+\.\d+_\d{8}(_r\d{2})?\.tmp$'
    if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or -not $nomeOk -or
        -not [string]::Equals($item.Parent.FullName.TrimEnd('\'), $Saida.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) {
        Falhar "pasta inesperada para apagar: $pasta"
    }
    Remove-Item -LiteralPath $item.FullName -Recurse -Force
}

function Hash([string]$arquivo) {
    return (Get-FileHash -Algorithm SHA256 -LiteralPath $arquivo).Hash.ToLowerInvariant()
}

function Completo([string]$caminho) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($caminho)
}

function LerGit([string]$raiz, [string[]]$argumentos) {
    # Continue: no PowerShell 5.1, o stderr de um executavel com Stop vira excecao.
    $ErrorActionPreference = 'Continue'
    $global:LASTEXITCODE = 1
    $linhas = @(& git -C $raiz @argumentos 2>$null)
    return [pscustomobject]@{ Codigo = $LASTEXITCODE; Linhas = $linhas }
}

try {
    if ($Versao -notmatch '^\d+\.\d+\.\d+$') { Falhar "versao invalida '$Versao' (use 1.2.3)" }
    if ($Data -notmatch '^\d{8}$') { Falhar "data invalida '$Data' (use aaaammdd)" }
    if ($RevisaoPacote -lt 0 -or $RevisaoPacote -gt 99) { Falhar 'revisao de pacote invalida (use 0..99)' }
    $revisaoExplicita = $PSBoundParameters.ContainsKey('RevisaoAssembly')
    if ($revisaoExplicita -and ($RevisaoAssembly -lt 0 -or $RevisaoAssembly -gt 65535)) { Falhar 'revisao de assembly invalida (use 0..65535)' }
    if ($RevisaoPacote -gt 0 -and -not $revisaoExplicita) { Falhar '-RevisaoPacote exige -RevisaoAssembly explicita (0..65535)' }

    # $PSScriptRoot fica vazio nos valores padrao do param() no PowerShell 5.1 com -File.
    if (-not $Raiz) { $Raiz = Split-Path -Parent $PSScriptRoot }
    $Raiz = Completo $Raiz
    if (-not $Saida) { $Saida = Join-Path $Raiz 'artifacts' }
    $Saida = Completo $Saida
    if (-not $PastaNuGet) {
        if ($env:NUGET_PACKAGES) { $PastaNuGet = $env:NUGET_PACKAGES } else { $PastaNuGet = Join-Path $env:USERPROFILE '.nuget\packages' }
    }
    $PastaNuGet = Completo $PastaNuGet

    # O rodape mostra o commit da compilacao, e o .addin vem da arvore, mesmo com -SemCompilar:
    # sem -Desenvolvimento, so arvore limpa de um commit ja na origin/main do GitHub.
    if (-not $Desenvolvimento) {
        $status = LerGit $Raiz @('status', '--porcelain')
        if ($status.Codigo -ne 0) { Falhar "nao foi possivel ler o git em $Raiz (use -Desenvolvimento para um pacote de teste)" }
        if ($status.Linhas.Count -gt 0) { Falhar 'arvore com alteracoes: empacote um clone limpo (ou use -Desenvolvimento)' }
        $origem = LerGit $Raiz @('remote', 'get-url', 'origin')
        if ($origem.Codigo -ne 0 -or ($origem.Linhas -join '') -notmatch 'github\.com[:/]') { Falhar 'origin nao e o GitHub: empacote um clone do GitHub (ou use -Desenvolvimento)' }
        if ((LerGit $Raiz @('merge-base', '--is-ancestor', 'HEAD', 'origin/main')).Codigo -ne 0) { Falhar 'HEAD fora da origin/main: empacote o commit de merge (ou use -Desenvolvimento)' }
    }

    $nome = "${Versao}_$Data"
    if ($RevisaoPacote -gt 0) { $nome += '_r' + $RevisaoPacote.ToString('D2', [Globalization.CultureInfo]::InvariantCulture) }
    $destino = Join-Path $Saida $nome
    if (Test-Path -LiteralPath $destino) { Falhar "o pacote $nome ja existe em $destino" }

    $buildVersao = Join-Path $Saida '_build\versao'
    $buildLoader = Join-Path $Saida '_build\loader'
    # Fora do _build\versao, entao fora do pacote: marca a compilacao de -Desenvolvimento.
    $marcaDesenvolvimento = Join-Path $Saida '_build\desenvolvimento.txt'
    if ($SemCompilar -and -not $Desenvolvimento -and (Test-Path -LiteralPath $marcaDesenvolvimento)) { Falhar '_build compilado com -Desenvolvimento: compile de novo sem ele' }

    if (-not $SemCompilar) {
        # Revisao = dias desde 01/01/2020: cada pacote tem identidade de assembly propria,
        # porque o loader mantem varias versoes carregadas em memoria na mesma sessao do Revit.
        # Com -RevisaoAssembly, usa a identidade interna explicita sem mudar a versao publica.
        $dia = [datetime]::ParseExact($Data, 'yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)
        $revisao = if ($revisaoExplicita) { $RevisaoAssembly } else { ($dia - (New-Object DateTime 2020, 1, 1)).Days }
        $pastaBuild = Join-Path $Saida '_build'
        RemoverGerada $pastaBuild
        # Marca antes de compilar: uma compilacao interrompida tambem fica marcada.
        New-Item -ItemType Directory -Path $pastaBuild | Out-Null
        if ($Desenvolvimento) { [IO.File]::WriteAllText($marcaDesenvolvimento, 'compilado com -Desenvolvimento') }
        # Aceita um SDK local explicito sem depender de outro plugin ou de instalador auxiliar.
        & $DotNet build (Join-Path $Raiz 'src\TrichesMEP.Hidro\TrichesMEP.Hidro.csproj') -c Release -o $buildVersao '-p:UseSharedCompilation=false' '-p:DebugType=none' "-p:Version=$Versao" "-p:AssemblyVersion=$Versao.$revisao" "-p:FileVersion=$Versao.$revisao" | Out-Host
        if ($LASTEXITCODE -ne 0) { Falhar 'dotnet build de src\TrichesMEP.Hidro falhou' }
        # O loader sai sem numero de versao, sem PDB (que guarda caminho e commit) e sem o hash
        # do commit na versao informativa: o mesmo codigo gera os mesmos bytes, e o instalar.ps1
        # so troca o loader instalado quando os bytes mudam.
        & $DotNet build (Join-Path $Raiz 'src\TrichesMEP.Hidro.Loader\TrichesMEP.Hidro.Loader.csproj') -c Release -o $buildLoader '-p:UseSharedCompilation=false' '-p:DebugType=none' '-p:IncludeSourceRevisionInInformationalVersion=false' | Out-Host
        if ($LASTEXITCODE -ne 0) { Falhar 'dotnet build de src\TrichesMEP.Hidro.Loader falhou' }
    }

    foreach ($arquivo in $ArquivosDaVersao) {
        if (-not (Test-Path -LiteralPath (Join-Path $buildVersao $arquivo) -PathType Leaf)) { Falhar "arquivo ausente na compilacao: $arquivo" }
    }
    foreach ($pasta in @('ui', 'Icons', 'Fonts')) {
        if (-not (Test-Path -LiteralPath (Join-Path $buildVersao $pasta) -PathType Container)) { Falhar "pasta ausente na compilacao: $pasta" }
    }
    if ($revisaoExplicita) {
        foreach ($arquivo in @('TrichesMEP.Hidro.dll', 'TrichesMEP.Hidro.Core.dll')) {
            $identidade = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $buildVersao $arquivo))
            if ($identidade.Name -cne [IO.Path]::GetFileNameWithoutExtension($arquivo) -or $identidade.Version.ToString() -cne "$Versao.$RevisaoAssembly") {
                Falhar "identidade de assembly diferente: $arquivo (esperada $Versao.$RevisaoAssembly)"
            }
        }
    }
    $loaderDll = Join-Path $buildLoader 'TrichesMEP.Hidro.Loader.dll'
    if (-not (Test-Path -LiteralPath $loaderDll -PathType Leaf)) { Falhar 'arquivo ausente na compilacao do loader: TrichesMEP.Hidro.Loader.dll' }
    $manifestoAddin = Join-Path $Raiz 'tools\TrichesMEP.Hidro.addin'
    if (-not (Test-Path -LiteralPath $manifestoAddin -PathType Leaf)) { Falhar 'manifesto ausente: tools\TrichesMEP.Hidro.addin' }
    $webView2Loader = Join-Path $PastaNuGet "microsoft.web.webview2\$VersaoWebView2\runtimes\win-x64\native\WebView2Loader.dll"
    if (-not (Test-Path -LiteralPath $webView2Loader -PathType Leaf)) { Falhar "WebView2Loader.dll nao encontrado em $webView2Loader" }

    $faixa = Get-Content -LiteralPath (Join-Path $buildVersao 'faixa.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $ids = @($faixa.botoes.id) -join '|'
    if ($faixa.aba -cne 'TrichesMEP Hidro' -or
        $ids -cnotin @('EstudosPreliminares|DiagnosticoRede', 'EstudosPreliminares|DiagnosticoRede|TracarRamal',
            'EstudosPreliminares|DiagnosticoRede|TracarRamal|OneClickModelling',
            'EstudosPreliminares|DiagnosticoRede|TracarRamal|OneClickModelling|VentilarRamal',
            'EstudosPreliminares|DiagnosticoRede|TracarRamal|OneClickModelling|VentilarRamal|FerramentasMep',
            'EstudosPreliminares|TracarRamal|OneClickModelling|VentilarRamal|FerramentasMep',
            'EstudosPreliminares|TracarRamal|OneClickModelling|VentilarRamal|FerramentasMep|CriarJuncoes',
            'EstudosPreliminares|TracarRamal|OneClickModelling|Ventilacao|FerramentasMep|CriarJuncoes',
            'EstudosPreliminares|AnalisarShafts|TracarRamal|OneClickModelling|Ventilacao|FerramentasMep|CriarJuncoes',
            'EstudosPreliminares|AnalisarShafts|TracarRamal|OneClickModelling|Ventilacao|FerramentasMep|CriarJuncoes|Tutorial')) {
        Falhar 'faixa.json deve conter apenas os comandos hidrossanitarios previstos'
    }
    # A lista nao tem comando; os itens dela tem comando proprio ou o EmBreve, e icone.
    $itens = @()
    foreach ($botao in $faixa.botoes) {
        if ($botao.formato -ceq 'lista') {
            if ($botao.comando) { Falhar "lista com comando: $($botao.id)" }
            foreach ($item in $botao.itens) {
                if ($botao.id -ceq 'Ventilacao') {
                    if ($item.comando -cne "TrichesMEP.Hidro.Comandos.$($item.id)") { Falhar "comando invalido: $($item.comando)" }
                } elseif ($item.comando -cne "TrichesMEP.Hidro.Comandos.FerramentasMep.$($item.id)" -and
                    $item.comando -cne 'TrichesMEP.Hidro.Comandos.FerramentasMep.EmBreve') { Falhar "comando invalido: $($item.comando)" }
                $itens += $item
            }
        } elseif ($botao.comando -cne "TrichesMEP.Hidro.Comandos.$($botao.id)") { Falhar "comando invalido: $($botao.comando)" }
    }
    $icones = @(foreach ($botao in @($faixa.botoes) + $itens) {
        if (-not $botao.icone) { continue }
        if ($botao.icone -cnotmatch '^[a-z0-9-]+$') { Falhar "nome de icone invalido: $($botao.icone)" }
        foreach ($tamanho in @('16', '32', '128')) {
            $arquivo = "Icons\$($botao.icone)_$tamanho.png"
            if (-not (Test-Path -LiteralPath (Join-Path $buildVersao $arquivo) -PathType Leaf)) { Falhar "icone ausente: $arquivo (botao $($botao.Id))" }
            $arquivo
        }
    })

    # Monta numa pasta temporaria e so no fim lhe da o nome do pacote.
    $temp = Join-Path $Saida ".$nome.tmp"
    RemoverGerada $temp
    New-Item -ItemType Directory -Path (Join-Path $temp 'familias') | Out-Null
    foreach ($arquivo in $ArquivosDaVersao) {
        Copy-Item -LiteralPath (Join-Path $buildVersao $arquivo) -Destination (Join-Path $temp $arquivo)
    }
    $pastaNativa = Join-Path $temp 'runtimes\win-x64\native'
    New-Item -ItemType Directory -Path $pastaNativa | Out-Null
    Copy-Item -LiteralPath $webView2Loader -Destination $pastaNativa
    $ui = Join-Path $temp 'ui'
    New-Item -ItemType Directory -Path $ui | Out-Null
    $estudosUi = Join-Path $buildVersao 'ui\estudos-preliminares'
    if (-not (Test-Path -LiteralPath (Join-Path $estudosUi 'index.html') -PathType Leaf)) { Falhar 'pagina de Estudos Preliminares ausente' }
    Copy-Item -LiteralPath $estudosUi -Destination $ui -Recurse
    if ($faixa.botoes.id -ccontains 'Tutorial') {
        $tutorial = 'ui\tutorial'
        $fonte = Join-Path $Raiz "src\TrichesMEP.Hidro\$tutorial"
        if (-not (Test-Path -LiteralPath (Join-Path $fonte 'index.html') -PathType Leaf)) { Falhar 'pagina do Tutorial ausente' }
        foreach ($item in Get-ChildItem -LiteralPath $fonte -File -Recurse) {
            $arquivo = $tutorial + $item.FullName.Substring($fonte.Length)
            if (-not (Test-Path -LiteralPath (Join-Path $buildVersao $arquivo) -PathType Leaf)) { Falhar "arquivo ausente na compilacao: $arquivo" }
        }
        Copy-Item -LiteralPath (Join-Path $buildVersao $tutorial) -Destination $ui -Recurse
    }
    $comumUi = Join-Path $ui 'comum'
    New-Item -ItemType Directory -Path $comumUi | Out-Null
    foreach ($arquivo in @('ponte.mjs', 'numeros.mjs', 'tema.css')) {
        Copy-Item -LiteralPath (Join-Path $buildVersao "ui\comum\$arquivo") -Destination $comumUi
    }
    $pastaIcones = Join-Path $temp 'Icons'
    New-Item -ItemType Directory -Path $pastaIcones | Out-Null
    foreach ($icone in $icones | Sort-Object -Unique) {
        Copy-Item -LiteralPath (Join-Path $buildVersao $icone) -Destination $pastaIcones
    }
    Copy-Item -LiteralPath (Join-Path $buildVersao 'Fonts') -Destination $temp -Recurse
    Copy-Item -LiteralPath (Join-Path $Raiz 'licencas') -Destination $temp -Recurse

    # manifesto.sha256: "<sha256 em minusculas><2 espacos><caminho relativo>", em ordem ordinal.
    $base = $temp.TrimEnd('\') + '\'
    $relativos = @(Get-ChildItem -LiteralPath $temp -Recurse -File | ForEach-Object { $_.FullName.Substring($base.Length) })
    [Array]::Sort($relativos, [StringComparer]::Ordinal)
    foreach ($relativo in $relativos) {
        $motivo = MotivoDeRecusa $relativo
        if ($motivo) { RemoverGerada $temp; Falhar "$motivo no pacote (o instalar.ps1 recusaria): $relativo" }
    }
    $linhas = @(foreach ($relativo in $relativos) { '{0}  {1}' -f (Hash (Join-Path $temp $relativo)), $relativo })
    [IO.File]::WriteAllLines((Join-Path $temp 'manifesto.sha256'), [string[]]$linhas, (New-Object System.Text.UTF8Encoding($false)))

    $pastaLoader = Join-Path $Saida 'loader'
    RemoverGerada $pastaLoader
    New-Item -ItemType Directory -Path $pastaLoader | Out-Null
    Copy-Item -LiteralPath $loaderDll -Destination $pastaLoader
    Copy-Item -LiteralPath $manifestoAddin -Destination $pastaLoader

    Move-Item -LiteralPath $temp -Destination $destino
    Write-Host "Pacote criado: $destino"
    Write-Host "Arquivos no manifesto: $($linhas.Count)"
    Write-Host "Loader: $pastaLoader"
    exit 0
}
catch {
    Write-Host "ERRO: $($_.Exception.Message)"
    exit 1
}
