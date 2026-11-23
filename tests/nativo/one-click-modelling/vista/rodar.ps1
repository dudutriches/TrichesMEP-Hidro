param(
    [Parameter(Mandatory)][ValidateSet('compilar','abrir','estado','evidencia','detalhesConexoes','enquadrar','enquadrarConexao','enquadrarJuncao','proxima','abrir3d','fechar','voltar','validarCad')][string]$Acao,
    [Parameter(Mandatory)][string]$PastaBuild,
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$PastaQa,
    [ValidateSet('caixa','ralo')][string]$Sonda = 'caixa',
    [string]$ArquivoRalo,
    [string]$ModeloFamilia,
    [string]$ArquivoBacia,
    [ValidateSet('piso','parede')][string]$ApoioBacia = 'piso',
    [switch]$MedirZoom,
    [string]$Revit = (Join-Path $env:ProgramFiles 'Autodesk/Revit 2023')
)
$ErrorActionPreference = 'Stop'
$fontes = @((Join-Path $PSScriptRoot 'Bancada.cs'), (Join-Path $PSScriptRoot 'Familias.cs'), (Join-Path $PSScriptRoot 'Conexoes.cs'), (Join-Path $PSScriptRoot 'DetalhesConexoes.cs'),
    (Join-Path $PSScriptRoot '../ralo/Ralo.cs'), (Join-Path $PSScriptRoot '../cad/Cad.cs'))
$preparar = $Acao -in 'compilar','abrir','validarCad'
$templateCad = $null
$qa = (New-Item -ItemType Directory -Force -Path $PastaQa).FullName
$marcador = Join-Path $qa 'one-click-vista-ativa.txt'
$trava = [IO.File]::Open((Join-Path $qa 'one-click-vista.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
try {
    if ($preparar) {
        $produto = @(Get-ChildItem -LiteralPath $PastaBuild -File |
            Where-Object { $_.Name -match '^TrichesMEP\.Hidro(\.OneClickQa_[0-9a-f]+)?\.dll$' })
        if ($produto.Count -ne 1) { throw 'A pasta de build deve conter exatamente um add-in One Click Modelling.' }
        $addin = $produto[0]
        $core = Get-Item -LiteralPath (Join-Path $PastaBuild ($addin.Name -replace '^TrichesMEP\.Hidro','TrichesMEP.Hidro.Core'))
        $recursos = @()
        if ($Acao -eq 'validarCad') {
            if (!$ModeloFamilia) { throw 'Informe o template métrico de peça hidrossanitária em -ModeloFamilia.' }
            $templateCad = Get-Item -LiteralPath $ModeloFamilia
            if ($templateCad.Extension -ne '.rft') { throw 'O template CAD precisa ser um arquivo .rft.' }
        }
        if ($Sonda -eq 'ralo' -and ($Acao -eq 'abrir' -or $ArquivoRalo -or $ModeloFamilia)) {
            if (!$ArquivoRalo -or !$ModeloFamilia) { throw 'Informe a família .rfa do ralo e o template .rft do chuveiro de ensaio.' }
            $recursos = @(Get-Item -LiteralPath $ArquivoRalo, $ModeloFamilia)
            if ($recursos[0].Extension -ne '.rfa' -or $recursos[1].Extension -ne '.rft') { throw 'Recursos da bancada de ralo incompatíveis.' }
        }
        $arquivos = @($core.FullName, $addin.FullName) + $fontes + @($recursos | ForEach-Object { $_.FullName })
        if ($templateCad) { $arquivos += $templateCad.FullName }
        if ($ArquivoBacia) {
            $bacia = Get-Item -LiteralPath $ArquivoBacia
            if ($bacia.Extension -ne '.rfa') { throw 'Informe uma família .rfa de bacia.' }
            $arquivos += $bacia.FullName
        }
        $hashes = @($arquivos | ForEach-Object { (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash })
        if ($ArquivoBacia) { $hashes += $ApoioBacia }
        if ($MedirZoom) { $hashes += 'comparar-zoom' }
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $digest = $sha.ComputeHash([Text.Encoding]::ASCII.GetBytes(($hashes -join '|'))) }
        finally { $sha.Dispose() }
        $tag = $Sonda + '-' + [BitConverter]::ToString($digest).Replace('-','').Substring(0,24)
        if ($Acao -eq 'validarCad') { $tag = 'cad-' + $tag }
    } else {
        if (!(Test-Path -LiteralPath $marcador -PathType Leaf)) { throw 'Nenhuma bancada foi aberta nesta pasta de QA.' }
        $tag = (Get-Content -LiteralPath $marcador -Raw).Trim()
        if ($tag -notmatch '^(caixa|ralo)-[0-9A-F]{24}$') { throw 'Marcador de bancada inválido.' }
    }
    $pasta = Join-Path $qa "vista-$tag"
    $dllSonda = Join-Path $pasta "Bancada_$tag.dll"
    if ($preparar) {
        New-Item -ItemType Directory -Path $pasta -Force | Out-Null
        $manifesto = foreach ($item in $core, $addin) {
            $destino = Join-Path $pasta $item.Name
            if (!(Test-Path -LiteralPath $destino)) { Copy-Item -LiteralPath $item.FullName -Destination $destino }
            if ((Get-FileHash -LiteralPath $destino).Hash -ne (Get-FileHash -LiteralPath $item.FullName).Hash) {
                throw "A cópia de $($item.Name) na bancada diverge do build."
            }
            $mvid = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($destino)).ManifestModule.ModuleVersionId
            '{0}|{1}' -f $item.Name, $mvid
        }
        [IO.File]::WriteAllLines((Join-Path $pasta 'build.txt'), [string[]]$manifesto)
        [IO.File]::WriteAllText((Join-Path $pasta 'sonda.txt'), $Sonda)
        if ($templateCad) { [IO.File]::WriteAllText((Join-Path $pasta 'template-cad.txt'), $templateCad.FullName) }
        if ($recursos.Count) {
            [IO.File]::WriteAllLines((Join-Path $pasta 'recursos-ralo.txt'), [string[]]@($recursos | ForEach-Object { $_.FullName }))
        }
        if ($ArquivoBacia) { [IO.File]::WriteAllLines((Join-Path $pasta 'bacia.txt'), [string[]]@($bacia.FullName, $ApoioBacia)) }
        if ($MedirZoom) { [IO.File]::WriteAllText((Join-Path $pasta 'medir-zoom.txt'),'1') }
        if (!(Test-Path -LiteralPath $dllSonda)) {
            $fw = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
            $refs = @((Join-Path $Revit 'RevitAPI.dll'), (Join-Path $Revit 'RevitAPIUI.dll'), 'System.Web.Extensions.dll',
                'System.Xaml.dll', (Join-Path $fw 'WPF/WindowsBase.dll'), (Join-Path $fw 'WPF/PresentationCore.dll'),
                (Join-Path $fw 'WPF/PresentationFramework.dll'), $core.FullName, $addin.FullName)
            $argRefs = $refs | ForEach-Object { "/r:$_" }
            & (Join-Path $fw 'csc.exe') /nologo /target:library /platform:x64 /codepage:65001 "/out:$dllSonda" @argRefs @fontes
            if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar a bancada de vista.' }
        }
        if ($Acao -eq 'compilar') { $dllSonda; return }
        if (Test-Path -LiteralPath $marcador) { throw 'Há uma bancada aberta. Execute fechar antes de iniciar outra.' }
    }
    $enviar = (Get-Item -LiteralPath (Join-Path $Ponte 'send.ps1')).FullName
    if (!(Test-Path -LiteralPath $dllSonda -PathType Leaf)) { throw "A sonda da bancada ativa está ausente: $dllSonda" }
    [IO.File]::WriteAllText((Join-Path $pasta 'acao.txt'), $Acao)
    if ($Acao -eq 'abrir') { [IO.File]::WriteAllText($marcador, $tag) }
    $linhas = @(& $enviar -Dll $dllSonda -Root $pasta -TimeoutSeconds 55)
    $linha = $linhas | Where-Object { $_ -like 'result=*' } | Select-Object -Last 1
    $recibos = New-Item -ItemType Directory -Force -Path (Join-Path $pasta 'recibos')
    $nome = '{0}-{1}' -f [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'),$Acao
    if ($linhas -notcontains 'status=complete' -or !$linha) {
        [IO.File]::WriteAllLines((Join-Path $recibos.FullName "$nome.txt"), [string[]]$linhas)
        throw ($linhas -join [Environment]::NewLine)
    }
    $json = $linha.Substring(7)
    $null = $json | ConvertFrom-Json
    [IO.File]::WriteAllText((Join-Path $recibos.FullName "$nome.json"), $json)
    if ($Acao -in 'fechar','voltar') { Remove-Item -LiteralPath $marcador }
    $json
}
finally {
    $trava.Dispose()
}
