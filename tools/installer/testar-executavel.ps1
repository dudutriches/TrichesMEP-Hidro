param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Zip,
    [Parameter(Mandatory=$true)][string]$Versao,
    [Parameter(Mandatory=$true)][string]$ZipAnterior,
    [Parameter(Mandatory=$true)][string]$VersaoAnterior,
    [string]$PastaResultados = '',
    [switch]$Inno
)
$ErrorActionPreference = 'Stop'
$exe = (Get-Item -LiteralPath $Exe).FullName
$zip = (Get-Item -LiteralPath $Zip).FullName
$anterior = (Get-Item -LiteralPath $ZipAnterior).FullName
$ps51 = Join-Path $env:SystemRoot 'System32/WindowsPowerShell/v1.0/powershell.exe'
if (!$PastaResultados) { $PastaResultados = Join-Path $PSScriptRoot '../../artifacts/ensaios-inst' }
$PastaResultados = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PastaResultados)
function ConferirCaminhoDeEnsaio([string]$caminho) {
    $completo = [IO.Path]::GetFullPath($caminho).TrimEnd('\') + '\'
    if ($completo.StartsWith('\\')) { throw 'Escolha uma pasta local para os ensaios.' }
    foreach ($perfil in 'ApplicationData','CommonApplicationData') {
        $reais = (Join-Path ([Environment]::GetFolderPath($perfil)) 'Autodesk\Revit\Addins') + '\'
        if ($completo.StartsWith($reais, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Escolha uma pasta de resultados fora da pasta de suplementos do Revit.'
        }
    }
    for ($p = [IO.Path]::GetFullPath($caminho); $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Caminho de ensaio redirecionado: $p"
        }
    }
}
ConferirCaminhoDeEnsaio $PastaResultados
$id = [Guid]::NewGuid().ToString('N').Substring(0,8)
if ($Inno) { $id = 'hidro-qa-' + $id }
$dir = (New-Item -ItemType Directory -Path (Join-Path $PastaResultados $id)).FullName
$silencioso = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Exigir($condicao, [string]$mensagem) { if (!$condicao) { throw $mensagem } }
function ConferirPerfil([string]$teste) {
    Exigir ((Get-Item -LiteralPath $teste).Parent.FullName -eq $dir) 'Perfil fora da pasta de ensaio.'
    ConferirCaminhoDeEnsaio (Join-Path $teste 'Addins')
    ConferirCaminhoDeEnsaio (Join-Path $teste 'Instalador-Revit2023/unins000.exe')
}
function Hash([string]$arquivo) { (Get-FileHash -LiteralPath $arquivo -Algorithm SHA256).Hash }
function Extrair([string]$arquivo, [string]$nome) {
    $pasta = Join-Path $dir $nome
    [IO.Compression.ZipFile]::ExtractToDirectory($arquivo,$pasta)
    return $pasta
}
function Inventario([string]$pasta) {
    $base = (Get-Item -LiteralPath $pasta).FullName.TrimEnd('\')+'\'
    Get-ChildItem -LiteralPath $pasta -File -Recurse -Force | ForEach-Object {
        (Hash $_.FullName) + '  ' + $_.FullName.Substring($base.Length)
    }
}
function Semear([string]$pasta, [string]$versao, [string]$teste) {
    ConferirPerfil $teste
    $mods = $env:PSModulePath
    try {
        $env:PSModulePath = Join-Path (Split-Path -Parent $ps51) 'Modules'
        & $ps51 -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $pasta 'instalar.ps1') -Artefatos $pasta -Versao $versao -Addins (Join-Path $teste 'Addins') -AtualizarLoader | Out-Null
        Exigir ($LASTEXITCODE -eq 0) "Falhou ao preparar a versao $versao na pasta de teste."
    } finally { $env:PSModulePath = $mods }
}
# O texto que o assistente poria na janela: em modo silencioso, ele vai para o log do Inno.
function TextoDaJanela([string]$log) {
    $aviso = [regex]::Match((Get-Content -LiteralPath $log -Raw -Encoding UTF8),
        '(?s)suppressed message box \([^)]*\):\r?\n(.+?)(?=\r?\n\d{4}-\d\d-\d\d |\z)')
    Exigir $aviso.Success "O assistente falhou sem mostrar o motivo. Log: $log"
    return $aviso.Groups[1].Value -replace '(?m)^ +',''
}
function Rodar([string]$destino, [int]$codigo, [string]$registro) {
    ConferirPerfil $destino
    $log = Join-Path $destino 'inno.log'
    $argumentos = if ($Inno) { $silencioso + ' /TESTE="' + $destino + '" /LOG="' + $log + '"' } else { '/teste "' + $destino + '"' }
    $p = Start-Process -FilePath $exe -ArgumentList $argumentos -WindowStyle Hidden -Wait -PassThru
    $recibo = Join-Path $destino 'recibo.txt'
    $texto = Get-Content -LiteralPath $recibo -Raw -Encoding UTF8
    $texto | Set-Content -LiteralPath (Join-Path $destino $registro) -Encoding UTF8
    if ($Inno -and $codigo -ne 0) {
        Exigir ($p.ExitCode -ne 0) "O instalador deveria recusar o ensaio $registro. $texto"
        Exigir (!(Test-Path -LiteralPath (Join-Path $destino 'Instalador-Revit2023/unins000.exe'))) 'A falha deixou desinstalador registrado.'
        $janela = TextoDaJanela $log
        foreach ($linha in ($texto -split '\r?\n' | Select-Object -Skip 1 | Where-Object { $_.Trim() })) {
            Exigir $janela.Contains($linha.Trim()) "A janela escondeu parte do motivo em $registro. Ela mostrou: $janela"
        }
        return $janela
    } else {
        Exigir ($p.ExitCode -eq $codigo) "Codigo=$($p.ExitCode). Esperado=$codigo. $texto"
    }
    return $texto
}
function ConferirInstalada([string]$teste, [string]$oficial) {
    if ($Inno) {
        Exigir (Test-Path -LiteralPath (Join-Path $teste 'Instalador-Revit2023/unins000.exe') -PathType Leaf) 'Faltou o desinstalador.'
    }
    $addins = Join-Path $teste 'Addins'
    $hidro = Join-Path $addins 'TrichesMEP.Hidro'
    $pasta = Join-Path $hidro ('versoes/' + $Versao)
    Exigir ((Get-Content -LiteralPath (Join-Path $hidro 'current.txt') -Raw).Trim() -ceq $Versao) 'current.txt nao esta ativo.'
    Exigir (-not (Compare-Object @(Inventario (Join-Path $oficial $Versao)) @(Inventario $pasta))) 'Arquivos da versao divergem.'
    Exigir ((Hash (Join-Path $hidro 'loader/TrichesMEP.Hidro.Loader.dll')) -eq (Hash (Join-Path $oficial 'loader/TrichesMEP.Hidro.Loader.dll'))) 'Loader divergente.'
    Exigir ((Hash (Join-Path $addins 'TrichesMEP.Hidro.addin')) -eq (Hash (Join-Path $oficial 'loader/TrichesMEP.Hidro.addin'))) 'Manifesto AddIn divergente.'
}

function PersonalizarManifesto([string]$addin) {
    $hashOriginal = Hash $addin
    [xml]$manifesto = Get-Content -LiteralPath $addin -Raw -Encoding UTF8
    $nome = $manifesto.SelectSingleNode('/RevitAddIns/AddIn/Name')
    $nome.InnerText += ' - manifesto personalizado de ensaio'
    $manifesto.Save($addin)
    Exigir ((Hash $addin) -cne $hashOriginal) 'A copia do manifesto nao foi personalizada.'
}
function ConferirRecusaDeManifesto([string]$origem, [string]$versao, [string]$pasta, [string]$caso) {
    $teste = [IO.Directory]::CreateDirectory((Join-Path $dir $pasta)).FullName
    Semear $origem $versao $teste
    $addins = Join-Path $teste 'Addins'
    $addin = Join-Path $addins 'TrichesMEP.Hidro.addin'
    $atual = Join-Path $addins 'TrichesMEP.Hidro/current.txt'
    PersonalizarManifesto $addin
    $hashPersonalizado = Hash $addin
    Exigir ((Get-Content -LiteralPath $atual -Raw).Trim() -ceq $versao) "Preparacao deixou a versao errada ativa em $caso."
    $hashAtual = Hash $atual
    $antes = @(Inventario $addins | Sort-Object)
    $antes | Set-Content -LiteralPath (Join-Path $teste 'antes.sha256') -Encoding UTF8

    try {
        $recusa = Rodar $teste 1 'manifesto.txt'
    } finally {
        $depois = @(Inventario $addins | Sort-Object)
        $depois | Set-Content -LiteralPath (Join-Path $teste 'depois.sha256') -Encoding UTF8
    }

    Exigir ($recusa -match 'manifesto' -and $recusa -match 'preservad') "A recusa nao informou a preservacao do manifesto em $caso."
    Exigir ((Hash $addin) -ceq $hashPersonalizado) "O manifesto personalizado mudou em $caso."
    Exigir ((Hash $atual) -ceq $hashAtual) "current.txt mudou em $caso."
    Exigir (-not (Compare-Object $antes $depois)) "Addins foi alterado em $caso."
    "APROVADO: manifesto personalizado preservado em $caso."
}

function InventarioDoMotor([string]$pasta) {
    # O unico arquivo gerado para comunicar a recusa ao assistente.
    Inventario $pasta | Where-Object { $_ -notmatch '  resultado\.txt$' }
}
function DesinstalarInno([string]$teste, [string]$recusa = '') {
    ConferirPerfil $teste
    $addins = Join-Path $teste 'Addins'
    $manutencao = Join-Path $teste 'Instalador-Revit2023'
    $remover = Join-Path $manutencao 'unins000.exe'
    $log = Join-Path $teste 'remocao.log'
    if ($recusa) {
        $antes = @(Inventario $addins)
        $motor = @(InventarioDoMotor $manutencao)
    }
    $p = Start-Process -FilePath $remover -WorkingDirectory $teste -ArgumentList ($silencioso + ' /LOG="' + $log + '"') -WindowStyle Hidden -Wait -PassThru
    if ($recusa) {
        Exigir ($p.ExitCode -ne 0) "A desinstalacao deveria recusar $recusa."
        Exigir (!(Compare-Object $antes @(Inventario $addins))) "A recusa por $recusa alterou os suplementos."
        Exigir (!(Compare-Object $motor @(InventarioDoMotor $manutencao))) "A recusa por $recusa alterou o desinstalador."
        return TextoDaJanela $log
    }
    Exigir ($p.ExitCode -eq 0) "Desinstalacao falhou com codigo $($p.ExitCode). Log: $log"
    Exigir (!(Test-Path -LiteralPath (Join-Path $manutencao 'Manutencao.exe'))) 'A desinstalacao deixou o motor.'
}
function ExigirSemSuplemento([string]$teste) {
    foreach ($nome in 'TrichesMEP.Hidro.addin','TrichesMEP.Hidro/current.txt','TrichesMEP.Hidro/loader/TrichesMEP.Hidro.Loader.dll') {
        Exigir (!(Test-Path -LiteralPath (Join-Path $teste "Addins/$nome"))) "A desinstalacao deixou $nome."
    }
}

# Uma pasta danificada, uma versao desligada ou uma queda no meio: rodar de novo conserta e remover conclui.
function NovoPerfil([string]$nome) { (New-Item -ItemType Directory -Path (Join-Path $dir $nome)).FullName }
function ConferirConserto([string]$teste, [string]$registro) {
    Rodar $teste 0 $registro | Out-Null
    ConferirInstalada $teste $oficial
}
function Guardadas([string]$teste) { @(Get-ChildItem -LiteralPath (Join-Path $teste 'Addins/TrichesMEP.Hidro') -Directory -Filter 'guardada-*') }

# Um arquivo do pacote somente leitura, a familia editada e um arquivo a mais. Devolve os dois que sao do usuario.
function MexerNaPasta([string]$pasta) {
    [IO.File]::SetAttributes((Join-Path $pasta 'faixa.json'), [IO.FileAttributes]::ReadOnly)
    Add-Content -LiteralPath (Join-Path $pasta 'familias/Shaft_Sugerido_TrichesMEP.rfa') -Value 'editada'
    [IO.File]::WriteAllText((Join-Path $pasta 'familias/meu.txt'), 'do usuario')
    return Inventario $pasta | Where-Object { $_ -match 'meu\.txt$|\.rfa$' }
}
# Segura o arquivo como outro programa faria e exige que a recusa diga o nome dele, sem mudar nada.
function ExigirRecusaComNome([string]$teste, [string]$arquivo, [scriptblock]$acao) {
    $antes = @(Inventario (Join-Path $teste 'Addins'))
    $trava = [IO.File]::Open($arquivo, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $aviso = & $acao } finally { $trava.Dispose() }
    $nome = Split-Path -Leaf $arquivo
    Exigir ($aviso -match [regex]::Escape($nome)) "A recusa nao disse que $nome esta preso. $aviso"
    Exigir (!(Compare-Object $antes @(Inventario (Join-Path $teste 'Addins')))) "A recusa com $nome preso nao deixou tudo como estava."
    return $aviso
}

function ConferirArquivosDanificados {
    $teste = NovoPerfil 'c danos'
    $pasta = Join-Path $teste "Addins/TrichesMEP.Hidro/versoes/$Versao"
    Semear $oficial $Versao $teste
    Remove-Item -LiteralPath (Join-Path $pasta 'TrichesMEP.Hidro.Core.dll')
    ConferirConserto $teste 'dll-sumida.txt'
    Exigir (!(Guardadas $teste)) 'O conserto deixou a pasta danificada.'

    $doUsuario = MexerNaPasta $pasta
    ConferirConserto $teste 'arquivo-a-mais.txt'
    Exigir (!(Compare-Object $doUsuario @(Guardadas $teste | ForEach-Object { Inventario $_.FullName }))) 'O conserto nao guardou so o que e do usuario.'
    if (!$Inno) { return }

    Remove-Item -LiteralPath (Join-Path $pasta 'TrichesMEP.Hidro.Core.dll'), (Join-Path $pasta 'manifesto.sha256')
    $doUsuario = MexerNaPasta $pasta
    # O Windows nao distingue maiusculas, e o guia manda escrever este nome a mao.
    [IO.File]::WriteAllText((Join-Path $teste 'Addins/TrichesMEP.Hidro/current.txt'), $Versao.ToUpperInvariant())
    $addin = Join-Path $teste 'Addins/TrichesMEP.Hidro.addin'
    PersonalizarManifesto $addin
    $personalizado = Hash $addin
    [IO.File]::WriteAllText("$addin.personalizado", 'de outra remocao')
    DesinstalarInno $teste
    ExigirSemSuplemento $teste
    Exigir (!(Compare-Object $doUsuario @(Inventario $pasta))) 'A desinstalacao nao deixou so o que e do usuario.'
    Exigir ([IO.File]::ReadAllText("$addin.personalizado") -ceq 'de outra remocao') 'A desinstalacao apagou o manifesto personalizado de outra remocao.'
    Exigir ((Hash "$addin.personalizado-2") -ceq $personalizado) 'A desinstalacao perdeu o manifesto personalizado.'
}

function ConferirVersaoDesligada {
    $teste = NovoPerfil 'd volta'
    $hidro = Join-Path $teste 'Addins/TrichesMEP.Hidro'
    $atual = Join-Path $hidro 'current.txt'
    Semear $antiga $VersaoAnterior $teste
    Semear $oficial $Versao $teste
    [IO.File]::WriteAllText($atual, $VersaoAnterior)
    $loader = Join-Path $hidro 'loader/TrichesMEP.Hidro.Loader.dll'
    [IO.File]::WriteAllText($loader, 'loader de outra versao')
    ExigirRecusaComNome $teste $loader { Rodar $teste 1 'desligada-loader-preso.txt' } | Out-Null
    ExigirRecusaComNome $teste $atual { Rodar $teste 1 'desligada-current-preso.txt' } | Out-Null
    foreach ($comum in $loader, $atual) { [IO.File]::SetAttributes($comum, [IO.FileAttributes]::ReadOnly) }
    $pasta = Get-Item -LiteralPath (Join-Path $hidro "versoes/$Versao")
    ConferirConserto $teste 'versao-desligada.txt'
    Exigir ((Get-Item -LiteralPath $pasta.FullName).CreationTimeUtc -eq $pasta.CreationTimeUtc) 'O instalador recriou uma pasta de versao integra.'
    if (!$Inno) { return }

    [IO.File]::WriteAllText($atual, $VersaoAnterior)
    $outra = @(Inventario (Join-Path $teste 'Addins') | Where-Object { $_ -notmatch [regex]::Escape("versoes\$Versao\") })
    DesinstalarInno $teste
    Exigir (!(Compare-Object $outra @(Inventario (Join-Path $teste 'Addins')))) 'A desinstalacao mexeu na outra versao, que esta ativa.'
}

function ConferirQuedaNoMeio {
    $teste = NovoPerfil 'e queda'
    $hidro = Join-Path $teste 'Addins/TrichesMEP.Hidro'
    $pasta = Join-Path $hidro "versoes/$Versao"
    Semear $oficial $Versao $teste
    # A energia caiu com a pasta antiga guardada e a copia nova pela metade.
    Copy-Item -LiteralPath $pasta -Destination (Join-Path $hidro "versoes/.$Versao.copiando") -Recurse
    Remove-Item -LiteralPath (Join-Path $hidro "versoes/.$Versao.copiando/TrichesMEP.Hidro.Core.dll")
    Move-Item -LiteralPath $pasta -Destination (Join-Path $hidro 'guardada-00000000')
    ConferirConserto $teste 'queda.txt'
    Exigir (!(Guardadas $teste)) 'O conserto deixou a pasta guardada antes da queda.'
    Exigir (@(Get-ChildItem -LiteralPath (Join-Path $hidro 'versoes') -Force).Count -eq 1) 'O conserto deixou a copia pela metade.'
    if (!$Inno) { return }

    Remove-Item -LiteralPath (Join-Path $teste 'Addins') -Recurse
    DesinstalarInno $teste
}

function ConferirConsertoInterrompido {
    $teste = NovoPerfil 'j preso'
    $hidro = Join-Path $teste 'Addins/TrichesMEP.Hidro'
    $loader = Join-Path $hidro 'loader/TrichesMEP.Hidro.Loader.dll'
    Semear $oficial $Versao $teste
    Remove-Item -LiteralPath (Join-Path $hidro "versoes/$Versao/TrichesMEP.Hidro.Core.dll")
    [IO.File]::WriteAllText($loader, 'loader de outra versao')
    [IO.File]::SetAttributes($loader, [IO.FileAttributes]::ReadOnly)
    ExigirRecusaComNome $teste (Join-Path $hidro "versoes/$Versao/faixa.json") { Rodar $teste 1 'faixa-presa.txt' } | Out-Null
    $falha = ExigirRecusaComNome $teste $loader { Rodar $teste 1 'loader-preso.txt' }
    Exigir ($falha -match 'como estava') "A falha no conserto nao disse o estado. $falha"
    Exigir (Get-Item -LiteralPath $loader).IsReadOnly 'A falha no conserto mudou o atributo do Loader.'
    Exigir (!(Guardadas $teste)) 'A falha no conserto deixou uma pasta guardada.'
    ConferirConserto $teste 'loader-livre.txt'
}

function ConferirDesinstalacao([string]$teste) {
    $versoes = Join-Path $teste 'Addins/TrichesMEP.Hidro/versoes'
    $pasta = Join-Path $versoes $Versao
    $meu = Join-Path $pasta 'familias/meu.txt'
    [IO.File]::WriteAllText($meu, 'do usuario')
    foreach ($preso in (Join-Path $pasta 'TrichesMEP.Hidro.dll'), $meu) {
        ExigirRecusaComNome $teste $preso { DesinstalarInno $teste 'arquivo preso por outro programa' } | Out-Null
    }
    Remove-Item -LiteralPath $meu
    # Uma janela de comando parada na pasta so aparece na hora de mover: nenhum arquivo esta preso.
    $antes = [Environment]::CurrentDirectory
    [Environment]::CurrentDirectory = Join-Path $pasta 'familias'
    try { $aviso = DesinstalarInno $teste 'pasta em uso' } finally { [Environment]::CurrentDirectory = $antes }
    Exigir ($aviso.Contains($Versao) -and $aviso -notmatch 'Runtime error') "A janela mostrou um texto tecnico. $aviso"

    # A energia caiu no meio da remocao, depois de outra queda no meio de um conserto.
    $motor = Start-Process -FilePath (Join-Path $teste 'Instalador-Revit2023/Manutencao.exe') -ArgumentList '/remover' -WindowStyle Hidden -PassThru
    while ((Test-Path -LiteralPath $pasta) -and !$motor.HasExited) { }
    if (!$motor.HasExited) { $motor.Kill() }
    $motor.WaitForExit()
    $copia = Join-Path $versoes ".$Versao.copiando"
    Copy-Item -LiteralPath (Join-Path $oficial $Versao) -Destination $copia -Recurse
    [IO.File]::WriteAllText((Join-Path $copia 'faixa.json'), 'pela metade')
    DesinstalarInno $teste
    ExigirSemSuplemento $teste
    Exigir (!(Guardadas $teste)) 'A desinstalacao deixou uma pasta guardada.'
    Exigir ((@(Get-ChildItem -LiteralPath $versoes -Force).Name -join ',') -ceq $VersaoAnterior) 'A desinstalacao deixou sobras em versoes.'
}

# O motor roda sem o Inno, que recusa sozinho uma juncao criada por usuario comum (RedirectionGuard).
function RodarMotor([string]$motor, [string]$teste, [string]$temp) {
    ConferirPerfil $teste
    $antes = $env:TEMP, $env:TMP
    try {
        $env:TEMP = $env:TMP = $temp
        $p = Start-Process -FilePath $motor -ArgumentList ('/teste "' + $teste + '"') -WindowStyle Hidden -Wait -PassThru
    } finally { $env:TEMP, $env:TMP = $antes }
    return $p.ExitCode
}
function ConferirPerfilEmOutroDisco([string]$motorInstalado) {
    $teste = NovoPerfil 'k disco'
    $alvo = NovoPerfil 'l alvo'
    $juncao = Join-Path $dir 'm'
    New-Item -ItemType Junction -Path $juncao -Value $alvo | Out-Null
    try {
        $temp = (New-Item -ItemType Directory -Path (Join-Path $juncao 'Temp')).FullName
        $motor = Join-Path $temp 'Manutencao.exe'
        Copy-Item -LiteralPath $motorInstalado -Destination $motor
        Exigir ((RodarMotor $motor $teste $temp) -eq 0) 'O motor recusou um perfil que o Windows guarda em outro disco.'
        Exigir (Test-Path -LiteralPath (Join-Path $teste "Addins/TrichesMEP.Hidro/versoes/$Versao/manifesto.sha256")) 'O motor nao instalou com o perfil em outro disco.'
    } finally { [IO.Directory]::Delete($juncao) }

    # Da pasta do Hidro para dentro, nada pode apontar para fora.
    $hidro = Join-Path $teste 'Addins/TrichesMEP.Hidro'
    Move-Item -LiteralPath $hidro -Destination (Join-Path $alvo 'Hidro')
    New-Item -ItemType Junction -Path $hidro -Value (Join-Path $alvo 'Hidro') | Out-Null
    try {
        Exigir ((RodarMotor $motorInstalado $teste $env:TEMP) -eq 1) 'O motor aceitou a pasta do Hidro redirecionada.'
        $recusa = Get-Content -LiteralPath (Join-Path $teste 'recibo.txt') -Raw -Encoding UTF8
        Exigir ($recusa -match 'redirecionamento') "A recusa nao falou do redirecionamento. $recusa"
    } finally { [IO.Directory]::Delete($hidro) }
}

function ConferirAtualizacaoBloqueada([string]$origem) {
    $teste = NovoPerfil 'i preso'
    Semear $origem $VersaoAnterior $teste
    $addins = Join-Path $teste 'Addins'
    $hidro = Join-Path $addins 'TrichesMEP.Hidro'
    $antes = @(Inventario $addins)
    $trava = [IO.File]::Open((Join-Path $hidro 'current.txt'), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $erro = Rodar $teste 1 'falha-atualizacao.txt' } finally { $trava.Dispose() }
    Exigir ($erro -match 'current\.txt') "A falha nao chegou ao bloqueio de current.txt. $erro"
    Exigir (!(Compare-Object $antes @(Inventario $addins))) 'A falha nao restaurou o Loader, o manifesto e a revisao anterior.'
    Exigir (!(Test-Path -LiteralPath (Join-Path $hidro "versoes/$Versao"))) 'A falha deixou a pasta da nova revisao.'
}

$oficial = Extrair $zip 'origem'
$antiga = Extrair $anterior 'anterior'
$nova = NovoPerfil 'a nova'
$subida = NovoPerfil 'b sobe'
Rodar $nova 0 'instalacao.txt' | Out-Null
ConferirInstalada $nova $oficial
$arvoreNova = @(Inventario (Join-Path $nova 'Addins'))
$repete = Rodar $nova 0 'repeticao.txt'
Exigir ($repete -match 'oficial j.+ est.+ instalada e ativa') 'Repeticao deixou de reconhecer a instalacao oficial.'
Exigir (-not (Compare-Object $arvoreNova @(Inventario (Join-Path $nova 'Addins')))) 'Repeticao alterou arquivos.'

Semear $antiga $VersaoAnterior $subida
$antigaInstalada = Join-Path $subida ('Addins/TrichesMEP.Hidro/versoes/' + $VersaoAnterior)
$historico = @(Inventario $antigaInstalada)
Rodar $subida 0 'atualizacao.txt' | Out-Null
ConferirInstalada $subida $oficial
Exigir (-not (Compare-Object $historico @(Inventario $antigaInstalada))) 'Atualizacao alterou a revisao anterior.'

ConferirArquivosDanificados
ConferirVersaoDesligada
ConferirQuedaNoMeio
ConferirConsertoInterrompido
$recusasDeManifesto = @()
$recusasDeManifesto += ConferirRecusaDeManifesto $antiga $VersaoAnterior 'g man' 'atualizacao da versao anterior'
$recusasDeManifesto += ConferirRecusaDeManifesto $oficial $Versao 'h man' 'reinstalacao da versao oficial'
if ($Inno) {
    ConferirAtualizacaoBloqueada $antiga
    ConferirPerfilEmOutroDisco (Join-Path $nova 'Instalador-Revit2023/Manutencao.exe')
    ConferirDesinstalacao $subida
    Exigir (!(Compare-Object $historico @(Inventario $antigaInstalada))) 'A desinstalacao alterou a revisao anterior.'
}

$linhas = @(
    'APROVADO: instalacao limpa, repeticao idempotente, atualizacao da versao anterior.'
    'APROVADO: conserto de DLL sumida, arquivo a mais, versao desligada e queda no meio, e volta ao estado anterior com o Loader preso.'
    $recusasDeManifesto
    if ($Inno) {
        'APROVADO: atualizacao com current.txt bloqueado restaurou a instalacao anterior.'
        'APROVADO: perfil do Windows em outro disco aceito e pasta do Hidro redirecionada recusada.'
        'APROVADO: desinstalacao de versao integra, danificada, desligada e apagada a mao. Outra versao e arquivos alheios preservados.'
    }
    "EXE SHA256: $(Hash $exe)"
    "ZIP SHA256: $(Hash $zip)"
    "Pasta de testes isolada: $dir"
)
$linhas | Tee-Object -FilePath (Join-Path $dir 'resumo.txt')
