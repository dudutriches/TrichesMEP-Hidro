param(
    [Parameter(Mandatory = $true)][ValidateSet('estado', 'preparar', 'fecharOutros', 'referencia', 'inventario', 'montar', 'layout', 'rodar', 'descartar', 'encerrar')][string]$Acao,
    [ValidatePattern('^[a-z0-9-]*$')][string]$Modelo = '',   # copia QA de outro modelo (secao modelos da configuracao local)
    [string]$Revisao = '',              # DLL da bancada (R1, R2...); vazio = a ultima compilada
    [string[]]$Execucoes = @(),         # ids de casos.json (E01,E02...); vazio = todas
    [int]$Processo = 0,                 # PID do Revit; sem ele, o unico Revit aberto
    [ValidateSet('referencia', 'proprio')][string]$Alvo = 'referencia',   # plugin observado: o de referencia ou o Hidro
    [switch]$PermitirOutrosSalvos,      # aceita outros documentos abertos, desde que salvos
    [switch]$PorMensagem,               # cliques por mensagem para a janela da vista: serve com a tela bloqueada
    [switch]$Vista3d                    # vista 3D ortografica (vista3dId) no lugar da planta: escolher o lado de um tubo vertical
)
# Bancada automatica das ferramentas MEP do plugin de referencia, numa copia QA propria (veja LEIA-ME.md).
#   preparar    copia o modelo base para a copia QA, se faltar, e abre a copia na vista de ensaio
#   referencia  le a faixa do plugin de referencia e grava o mapa chave -> id de comando
#   montar      monta os casos de casos.json na copia
#   rodar       por execucao: retrato, comando postado, cliques reais guiados pelo log, retrato e trecho do log
# Nada e salvo. Esc vai por mensagem para a janela da vista, nunca pelo teclado global.
$ErrorActionPreference = 'Stop'
# Com powershell -File, "E01,E02" chega como um texto so.
$Execucoes = @($Execucoes | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
. (Join-Path $PSScriptRoot '..\Local.ps1')
$RevitPid = Resolve-Revit $Processo
$Pasta = Join-Path $Local.execucao 'ferramentas-mep'
$Qa = Join-Path $Pasta $(if ($Modelo) { "Bancada-Ferramentas-MEP-$Modelo-QA.rvt" } else { 'Bancada-Ferramentas-MEP-QA.rvt' })
$arquivoCfg = Join-Path $LocalDir 'ferramentas-mep.json'
if (-not (Test-Path -LiteralPath $arquivoCfg)) { throw "Falta $arquivoCfg. Copie ferramentas-mep.exemplo.json para la e ajuste." }
$Cfg = Get-Content -LiteralPath $arquivoCfg -Raw -Encoding UTF8 | ConvertFrom-Json
# Perfil do plugin observado. O de referencia vem da configuracao local; o proprio e o Hidro, com nomes nossos.
# No proprio, cada comando e "classe da proxy|titulo do log" e o titulo ja e regex (o grau vira ".": arquivo ASCII).
$Perfil = $Cfg.referencia
if ($Alvo -eq 'proprio') {
    $Perfil = [pscustomobject]@{
        aba = 'TrichesMEP Hidro'; logs = '%APPDATA%\TrichesMEP.Hidro\logs'; logArquivo = '{data}.log'; janelas = '^(TrichesMEP Hidro|Girar conex)'
        prompts = [pscustomobject]@{ inicio = 'inicio {cmd}\r?\n'; fim = 'fim {cmd} (Succeeded|Cancelled|Failed)'
            fixo = 'pedido: Escolha(, entre os selecionados,)? o elemento fixo'; movel = 'pedido: Escolha o elemento que vai se mover'
            pedido = 'pedido: '; ponta = 'pedido: Clique no tubo perto da ponta'; dialogo = 'pedido: janela Girar' }
        comandos = [pscustomobject]@{ conectar = 'Cmd_ConectarElementos|Conectar'; conectarCadeia = 'Cmd_ConectarCadeia|Conectar em cadeia'
            conectarAlinhar = 'Cmd_ConectarAlinhar|Conectar e alinhar'; conectarAlinharCadeia = 'Cmd_ConectarAlinharCadeia|Conectar e alinhar em cadeia'
            desconectar = 'Cmd_Desconectar|Desconectar'; desconectarTudo = 'Cmd_DesconectarTudo|Desconectar tudo'; alinhar3d = 'Cmd_Alinhar3D|Alinhar 3D'
            girar = 'Cmd_GirarLivre|Girar livre'; girar45 = 'Cmd_Girar45|Girar 45.'; girar90 = 'Cmd_Girar90|Girar 90.'; girar180 = 'Cmd_Girar180|Girar 180.'
            cotoveloCima = 'Cmd_CotoveloCima|Cotovelo para cima'; cotoveloBaixo = 'Cmd_CotoveloBaixo|Cotovelo para baixo'
            cotoveloEsquerda = 'Cmd_CotoveloEsquerda|Cotovelo para a esquerda'; cotoveloDireita = 'Cmd_CotoveloDireita|Cotovelo para a direita'
            extensao = 'Cmd_Extensao|Extens.o de tubo'
            te = 'Cmd_Te|T.'; teDeclividade = 'Cmd_TeDeclividade|T. com declividade'
            alinharRamal = 'Cmd_AlinharRamal|Alinhar ramal'; alinharRamalDeclividade = 'Cmd_AlinharRamalDeclividade|Alinhar ramal com declividade'
            apararRamal = 'Cmd_ApararRamal|Aparar ramal'; apararRamalDeclividade = 'Cmd_ApararRamalDeclividade|Aparar ramal com declividade'
            apagarSistema = 'Cmd_ApagarSistema|Apagar sistema'; juncaoOrtogonal = 'Cmd_ComandoJuncaoOrtogonal45|Jun..o ortogonal a 45.' }
    }
}
$ArqComandos = $(if ($Alvo -eq 'proprio') { 'comandos-proprio.json' } else { 'comandos.json' })
$Mod = $Cfg
if ($Modelo) { $Mod = $Cfg.modelos.$Modelo; if (-not $Mod) { throw "Configuracao sem modelos.$Modelo." } }
$VistaId = [int]$(if ($Vista3d) { $Mod.vista3dId } else { $Mod.vistaId })
if ($Vista3d -and -not $VistaId) { throw 'Configuracao sem vista3dId (veja -Acao inventario, sem -Vista3d).' }
$TuboRef = [int]$Mod.tuboReferencia
$Base = [string]$Mod.modeloBase
$Def = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'casos.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$Saida = Join-Path $LocalDir 'ferramentas-mep'
$Recibos = Join-Path $Saida 'recibos'
New-Item -ItemType Directory -Force $Pasta, $Saida, $Recibos | Out-Null
$Entrada = Join-Path $PSScriptRoot '..\entrada.ps1'
$ArqLayout = Join-Path $Saida $(if ($Modelo) { "layout-$Modelo.json" } else { 'layout.json' })

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class JanelasQa
{
    delegate bool Visita(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct PONTO { public int X, Y; }
    [DllImport("user32.dll")] static extern bool EnumWindows(Visita f, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, Visita f, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref PONTO p);
    [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr h, PONTO p, uint pular);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    static string Texto(IntPtr h) { var s = new StringBuilder(1024); GetWindowText(h, s, 1024); return s.ToString(); }
    static string Classe(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
    // Janelas visiveis de primeiro nivel do processo, menos a principal: handle, classe, titulo e textos dos filhos.
    public static List<string[]> Extras(int pid, long principal)
    {
        var lista = new List<string[]>();
        EnumWindows(delegate (IntPtr h, IntPtr l)
        {
            uint p;
            GetWindowThreadProcessId(h, out p);
            if (p != pid || h.ToInt64() == principal || !IsWindowVisible(h)) return true;
            var textos = new List<string>();
            EnumChildWindows(h, delegate (IntPtr c, IntPtr l2) { string t = Texto(c); if (t.Length > 0) textos.Add(t); return true; }, IntPtr.Zero);
            lista.Add(new[] { h.ToInt64().ToString(), Classe(h), Texto(h), String.Join(" | ", textos) });
            return true;
        }, IntPtr.Zero);
        return lista;
    }
    public static bool Tecla(long h, int vk)
    {
        IntPtr w = new IntPtr(h);
        return PostMessage(w, 0x100, new IntPtr(vk), new IntPtr(1)) && PostMessage(w, 0x101, new IntPtr(vk), new IntPtr(unchecked((int)0xC0000001)));
    }
    public static bool Fechar(long h) { return PostMessage(new IntPtr(h), 0x10, IntPtr.Zero, IntPtr.Zero); }
    // Clique por mensagem (BM_CLICK) no botao filho com o texto pedido, sem o & do atalho; falso se nao houver.
    public static bool Clicar(long h, string texto)
    {
        IntPtr botao = IntPtr.Zero;
        EnumChildWindows(new IntPtr(h), delegate (IntPtr c, IntPtr l)
        {
            if (Classe(c) == "Button" && Texto(c).Replace("&", "") == texto) { botao = c; return false; }
            return true;
        }, IntPtr.Zero);
        return botao != IntPtr.Zero && PostMessage(botao, 0xF5, IntPtr.Zero, IntPtr.Zero);
    }
    // Janela mais interna da principal do Revit no ponto de tela (a vista), que passa a ser o ponto na area cliente dela.
    // Nao usa WindowFromPoint: com a tela bloqueada, ele acha a janela do bloqueio.
    static IntPtr NoPonto(long principal, ref PONTO p)
    {
        SetProcessDPIAware();
        IntPtr h = new IntPtr(principal);
        while (true)
        {
            PONTO c = p;
            ScreenToClient(h, ref c);
            IntPtr filha = ChildWindowFromPointEx(h, c, 5); // pula as invisiveis e as transparentes
            if (filha == IntPtr.Zero || filha == h) { p = c; return h; }
            h = filha;
        }
    }
    // Tecla por mensagem para a vista do Revit, sem teclado global.
    public static bool TeclaNoPonto(long principal, int x, int y, int vk)
    {
        var p = new PONTO();
        p.X = x; p.Y = y;
        return Tecla(NoPonto(principal, ref p).ToInt64(), vk);
    }
    // Mouse por mensagem para a vista do Revit: 0x200 move, 0x201 e 0x202 descem e soltam o botao esquerdo.
    public static bool MouseNoPonto(long principal, int x, int y, uint mensagem)
    {
        var p = new PONTO();
        p.X = x; p.Y = y;
        IntPtr h = NoPonto(principal, ref p);
        return PostMessage(h, mensagem, new IntPtr(mensagem == 0x201 ? 1 : 0), new IntPtr((p.Y << 16) | (p.X & 0xFFFF)));
    }
}
'@

function Dll {
    if ($Revisao) { $d = Join-Path $Pasta "HidroQaFerramentasMep$Revisao.dll" }
    else {
        $d = (Get-ChildItem -LiteralPath $Pasta -Filter 'HidroQaFerramentasMepR*.dll' | Where-Object { $_.BaseName -match '^HidroQaFerramentasMepR[1-9][0-9]{0,8}$' } |
            Sort-Object { [int]($_.BaseName -replace '.*R', '') } | Select-Object -Last 1).FullName
    }
    if (-not $d -or -not (Test-Path -LiteralPath $d)) { throw 'Nenhuma DLL da bancada. Rode compilar.ps1.' }
    return $d
}
$DllAtual = Dll

function PonteTexto([hashtable]$Pedido, [int]$Timeout = 90) {
    if ($Modelo) { $Pedido['doc'] = $Modelo }
    [IO.File]::WriteAllText((Join-Path $Pasta 'pedido.json'), ($Pedido | ConvertTo-Json -Depth 30 -Compress), (New-Object Text.UTF8Encoding $false))
    $linhas = @(& (Join-Path $Local.ponte 'send.ps1') -Dll $DllAtual -Root $Pasta -TimeoutSeconds $Timeout)
    $res = $linhas | Where-Object { $_ -like 'result=*' } | Select-Object -Last 1
    if (-not $res) { throw ('Ponte sem resultado (' + $Pedido.modo + '): ' + ($linhas -join ' | ')) }
    $texto = $res.Substring(7)
    $r = $texto | ConvertFrom-Json
    if (-not $r.ok) { throw ('Bancada recusou (' + $Pedido.modo + '): ' + $r.erro) }
    return $texto
}
function Ponte([hashtable]$Pedido, [int]$Timeout = 90) { return (PonteTexto $Pedido $Timeout | ConvertFrom-Json) }

function Conferir-Documentos($estado) {
    $outros = @($estado.documentos | Where-Object { -not $_.bancada })
    if ($outros.Count -and -not $PermitirOutrosSalvos) { throw ('Feche os outros documentos antes da bancada: ' + (($outros | ForEach-Object { $_.titulo }) -join ', ')) }
    $sujos = @($outros | Where-Object { $_.modificado })
    if ($sujos.Count) { throw ('Ha documento com alteracoes nao salvas: ' + (($sujos | ForEach-Object { $_.titulo }) -join ', ')) }
}

# ---------- log do plugin observado

function Arquivo-Log {
    $dir = [Environment]::ExpandEnvironmentVariables([string]$Perfil.logs)
    return Join-Path $dir (([string]$Perfil.logArquivo) -replace '\{data\}', (Get-Date -Format 'yyyy-MM-dd'))
}
function Tamanho($arq) { if (Test-Path -LiteralPath $arq) { return (Get-Item -LiteralPath $arq).Length } return 0 }
function Ler-Desde($arq, [long]$inicio) {
    if (-not (Test-Path -LiteralPath $arq)) { return '' }
    $fs = [IO.File]::Open($arq, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    try {
        [void]$fs.Seek($inicio, [IO.SeekOrigin]::Begin)
        $sr = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)
        return $sr.ReadToEnd()
    }
    finally { $fs.Dispose() }
}
function Padrao([string]$chave, [string]$curto) {
    $p = [string]$Perfil.prompts.$chave
    # Com o tubo pre-selecionado, o perfil de referencia confirma a selecao antes do PickPoint.
    if (-not $p -and $chave -eq 'ponta' -and $Alvo -eq 'referencia') {
        $p = '\[{cmd}\]\s+Sele..o: 1 elemento\(s\) \[\d+\], modo='
    }
    if (-not $p) { throw "Configuracao sem prompts.$chave." }
    $c = $(if ($Alvo -eq 'proprio') { $curto } else { [regex]::Escape($curto) })
    return $p.Replace('{cmd}', $c)
}
# Janelas extras do Revit (dialogos do plugin ou do Revit): registra cada uma; dialogo padrao do Windows leva Enter,
# ou, com "janela" na execucao, clique no botao com esse texto (Esc, se nao houver esse botao).
function Tratar-Janelas($lista) {
    $principal = Principal
    foreach ($j in [JanelasQa]::Extras($RevitPid, $principal)) {
        if ($j[2] -match [string]$Cfg.ignorarJanelas) { continue }
        if (-not ($lista | Where-Object { $_.handle -eq $j[0] })) {
            [void]$lista.Add([pscustomobject]@{ handle = $j[0]; classe = $j[1]; titulo = $j[2]; textos = $j[3]; quando = (Get-Date).ToString('HH:mm:ss.fff'); acao = '' })
            if ($j[1] -eq '#32770') {
                $resposta = 'enter'
                if ($script:JanelaBotao) { $resposta = $(if ([JanelasQa]::Clicar([long]$j[0], $script:JanelaBotao)) { $script:JanelaBotao } else { 'esc' }) }
                if ($resposta -in 'enter', 'esc') { [void][JanelasQa]::Tecla([long]$j[0], $(if ($resposta -eq 'esc') { 27 } else { 13 })) }
                ($lista | Where-Object { $_.handle -eq $j[0] }).acao = $resposta
            }
        }
    }
}
function Fechar-Janelas($lista) {
    $principal = Principal
    foreach ($j in [JanelasQa]::Extras($RevitPid, $principal)) {
        if ($j[2] -match [string]$Cfg.ignorarJanelas) { continue }
        if ($j[2] -match [string]$Perfil.janelas -or $j[1] -eq '#32770') {
            [void][JanelasQa]::Fechar([long]$j[0])
            $x = $lista | Where-Object { $_.handle -eq $j[0] }
            if ($x) { $x.acao = 'fechada' }
        }
    }
}
# Procura o padrao no log a partir da ultima linha achada ($script:PosLog), para que o segundo pedido de selecao
# nao case com o primeiro. Com $acordar, move o mouse sobre a vista em 1 s e a cada 5 s: sem entrada, o Revit demora a
# executar o comando postado.
function Esperar($arq, [long]$inicio, [string]$padrao, [int]$segundos, $janelas, $acordar = $null) {
    $limite = (Get-Date).AddSeconds($segundos)
    $proximo = (Get-Date).AddSeconds(1)
    while ((Get-Date) -lt $limite) {
        $texto = Ler-Desde $arq $inicio
        if ($texto.Length -gt $script:PosLog) {
            $m = [regex]::Match($texto.Substring($script:PosLog), $padrao)
            if ($m.Success) { $script:PosLog += $m.Index + $m.Length; return $true }
        }
        Tratar-Janelas $janelas
        if ($acordar -and (Get-Date) -ge $proximo) {
            $proximo = (Get-Date).AddSeconds(5)
            Entrar ("frente; move {0} {1}; espera 100; move {2} {1}" -f $acordar[0], $acordar[1], ($acordar[0] + 40)) (NomeRecibo 'acordar' 'm')
        }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

# ---------- entrada real ou por mensagem

function Principal { return (Get-Process -Id $RevitPid).MainWindowHandle.ToInt64() }
function NomeRecibo([string]$execucao, [string]$sufixo) { return ('fmep-' + $execucao.ToLowerInvariant() + '-' + $sufixo + '-' + (Get-Date -Format 'yyyyMMddHHmmssfff')) }
# Com -PorMensagem, os mesmos passos vao por mensagem para a janela da vista, sem foco, cursor nem recibo de entrada.
function Entrar([string]$passos, [string]$recibo) {
    if ($PorMensagem) {
        foreach ($passo in $passos -split ';') {
            $p = $passo.Trim() -split ' '
            if ($p[0] -eq 'espera') { Start-Sleep -Milliseconds ([int]$p[1]) }
            elseif ($p[0] -eq 'move') { $x = [int]$p[1]; $y = [int]$p[2]; [void][JanelasQa]::MouseNoPonto((Principal), $x, $y, 0x200) }
            elseif ($p[0] -eq 'clique') { foreach ($m in 0x201, 0x202) { [void][JanelasQa]::MouseNoPonto((Principal), $x, $y, $m) } }
            elseif ($p[0] -ne 'frente') { throw "Entrada abortada: passo sem versao por mensagem: $passo" }
        }
        return
    }
    $s = @(& $Entrada -Passos $passos -Processo $RevitPid -Recibo $recibo)
    if ($s | Where-Object { $_ -match 'ABORTADO|SOLTURA RECUSADA' }) { throw ('Entrada abortada: ' + ($s -join ' | ')) }
}

# ---------- casos

function Pontos-Do-Caso($caso) {
    $lista = @()
    foreach ($p in $caso.PSObject.Properties) {
        $e = $p.Value
        if ($e.deMm) { $lista += , @($e.deMm); $lista += , @($e.paraMm) }
        elseif ($e.pontoMm) { $lista += , @($e.pontoMm) }
    }
    return $lista
}
function Retangulo($caso, $margem) {
    $pts = Pontos-Do-Caso $caso
    $xs = $pts | ForEach-Object { [double]$_[0] }; $ys = $pts | ForEach-Object { [double]$_[1] }
    $m = $(if ($margem) { [double]$margem } else { 1200 })
    return @((($xs | Measure-Object -Minimum).Minimum - $m), (($ys | Measure-Object -Minimum).Minimum - $m),
        (($xs | Measure-Object -Maximum).Maximum + $m), (($ys | Measure-Object -Maximum).Maximum + $m))
}
function Ponto($caso, $clique) {
    $e = $caso.($clique.papel)
    if (-not $e) { throw "Papel ausente no caso: $($clique.papel)" }
    if ($e.deMm) { $t = [double]$clique.t; return @(0..2 | ForEach-Object { [double]$e.deMm[$_] + $t * ([double]$e.paraMm[$_] - [double]$e.deMm[$_]) }) }
    return @($e.pontoMm)
}

function Rodar($ex, $mapa, $layout) {
    $cmd = $mapa.($ex.comando)
    if (-not $cmd -or -not $cmd.id) { throw "Sem id de comando para $($ex.comando) (rode -Acao referencia)." }
    $caso = $layout.casos.($ex.caso)
    if (-not $caso) { throw "Caso $($ex.caso) nao montado (rode -Acao montar)." }
    $est = Ponte @{ modo = 'estado' }
    if (-not $est.qaAtiva -or [int]$est.vista.id -ne $VistaId) { throw 'A copia QA da bancada nao esta ativa na vista pedida (rode -Acao preparar, com o mesmo -Vista3d).' }
    Conferir-Documentos $est
    $v = $VistaId
    $dir = Join-Path $Recibos ($ex.id + $(if ($Alvo -eq 'proprio') { '-proprio' }) + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    New-Item -ItemType Directory -Force $dir | Out-Null
    $utf8 = New-Object Text.UTF8Encoding $false
    $antesTxt = PonteTexto @{ modo = 'retrato'; vistaId = $v; caso = $ex.caso } 120
    [IO.File]::WriteAllText((Join-Path $dir 'antes.json'), $antesTxt, $utf8)
    $antes = ($antesTxt | ConvertFrom-Json).retrato
    [void](Ponte @{ modo = 'enquadrar'; vistaId = $v; retanguloMm = (Retangulo $caso $ex.margemMm); pontosMm = @(Pontos-Do-Caso $caso); zMm = [double]$layout.zReferenciaMm })
    $cliques = @(@($ex.passos) | Where-Object { $_ -and $_.clique })
    $pontos = @($cliques | ForEach-Object { , (Ponto $caso $_.clique) })
    $vista = (Ponte @{ modo = 'pixels'; vistaId = $v; pontosMm = $pontos }).vista
    # Minimizada, a janela vai para perto de -32000: o clique se perde, e a execucao acaba como se o comando tivesse recusado.
    if ([int]$vista.ret[0] -lt -10000) { throw 'Revit minimizado: restaure a janela e repita.' }
    $esperados = @($cliques | ForEach-Object { [int]$caso.($_.clique.papel).id }) -join ','
    if ($Vista3d -and (@($vista.naFrente) -join ',') -ne $esperados) { throw ('Tubo encoberto na vista 3D: na frente ' + (@($vista.naFrente) -join ',') + '; esperado ' + $esperados) }
    $cx = [int](([double]$vista.ret[0] + [double]$vista.ret[2]) / 2); $cy = [int](([double]$vista.ret[1] + [double]$vista.ret[3]) / 2)
    if ($ex.preSelecao) { [void](Ponte @{ modo = 'selecionar'; vistaId = $v; ids = @($ex.preSelecao | ForEach-Object { [int]$caso.$_.id }) }) }
    else { [void](Ponte @{ modo = 'limparSelecao'; vistaId = $v }) }
    $arq = Arquivo-Log
    $ini = Tamanho $arq
    $janelas = New-Object Collections.ArrayList
    $t0 = Get-Date
    $script:PosLog = 0
    $script:JanelaBotao = [string]$ex.janela
    $l = Ponte @{ modo = 'lancar'; vistaId = $v; comando = [string]$cmd.id }
    # Esc antes do inicio ficaria na fila e cancelaria o comando, ou apagaria a pre-selecao: sem inicio, a bancada para.
    $iniciou = Esperar $arq $ini (Padrao 'inicio' $cmd.curto) 90 $janelas @($cx, $cy)
    if (-not $iniciou) { throw ("Comando nao iniciou em 90 s: " + $cmd.curto + ". Bancada interrompida.") }
    $feitos = @()
    $i = 0
    foreach ($p in @($ex.passos)) {
        if (-not $p) { continue }
        $ok = $true
        if ($p.espera) { $ok = Esperar $arq $ini (Padrao $p.espera $cmd.curto) 20 $janelas }
        $enviado = $false
        if ($p.clique) {
            $xy = $vista.pixels[$i]; $i++
            if ($ok) {
                Entrar ("frente; espera 150; move {0} {1}; espera 300; clique; espera 300" -f $xy[0], $xy[1]) (NomeRecibo $ex.id ('c' + $i))
                $enviado = $true
            }
        }
        if ($p.tecla -and $ok) { Entrar ("frente; espera 150; tecla {0}; espera 300" -f [int]$p.tecla) (NomeRecibo $ex.id ('t' + $i)) }
        $feitos += [pscustomobject]@{ espera = $p.espera; achou = $ok; clique = $enviado; tecla = $p.tecla
            destino = $p.clique; pontoMm = $(if ($p.clique) { ,$pontos[$i - 1] }); pixel = $(if ($p.clique) { ,$xy }) }
        if (-not $ok) { break }
    }
    $fim = Padrao 'fim' $cmd.curto
    $limite = 25
    if ($ex.explorar) { $limite = 12 }
    if ($ex.timeout) { $limite = [int]$ex.timeout }
    # Depois do ultimo passo, janela do plugin e o aviso final: fecha em 3 s, sem gastar o prazo.
    $terminou = Esperar $arq $ini $fim 3 $janelas
    $cancelado = -not $terminou -and -not $ex.explorar -and @($janelas | Where-Object { $_.titulo -match [string]$Perfil.janelas }).Count -gt 0
    if ($cancelado) { Fechar-Janelas $janelas }
    if (-not $terminou) { $terminou = Esperar $arq $ini $fim $limite $janelas }
    if (-not $terminou) {
        $cancelado = $true
        for ($k = 0; $k -lt 3 -and -not $terminou; $k++) { [void][JanelasQa]::TeclaNoPonto((Principal), $cx, $cy, 27); $terminou = Esperar $arq $ini $fim 3 $janelas }
        if (-not $terminou) { Fechar-Janelas $janelas; $terminou = Esperar $arq $ini $fim 6 $janelas }
    }
    Start-Sleep -Milliseconds 700
    $idsAntes = @($antes.elementos | ForEach-Object { [int]$_.id })
    $depoisTxt = PonteTexto @{ modo = 'retrato'; vistaId = $v; caso = $ex.caso; desdeId = [int]$l.maiorId; idsAntes = $idsAntes } 120
    [IO.File]::WriteAllText((Join-Path $dir 'depois.json'), $depoisTxt, $utf8)
    [IO.File]::WriteAllText((Join-Path $dir 'log.txt'), (Ler-Desde $arq $ini), $utf8)
    $meta = [ordered]@{ execucao = $ex.id; alvo = $Alvo; comando = $ex.comando; classe = $cmd.curto; texto = $cmd.texto; caso = $ex.caso
        descricao = ($Def.casos | Where-Object { $_.id -eq $ex.caso }).descricao; inicio = $t0.ToString('o'); fim = (Get-Date).ToString('o')
        entrada = $(if ($PorMensagem) { 'mensagem' } else { 'real' }); vista = $vista.tipo; iniciou = $iniciou; terminou = $terminou; canceladoPelaBancada = $cancelado; passos = $feitos; janelas = @($janelas)
        preSelecao = @($ex.preSelecao); selecaoNoLancamento = @($l.selecao); maiorIdAntes = [int]$l.maiorId; pixels = @($vista.pixels) }
    [IO.File]::WriteAllText((Join-Path $dir 'meta.json'), ($meta | ConvertTo-Json -Depth 8), $utf8)
    "{0} {1,-24} {2} iniciou={3} terminou={4} cancelado={5} janelas={6}" -f $ex.id, $ex.comando, $ex.caso, $iniciou, $terminou, $cancelado, $janelas.Count
}

# ---------- acoes

if ($Acao -eq 'estado') {
    $r = Ponte @{ modo = 'estado' }
    $r.documentos | ForEach-Object { '{0} | modificado={1} | bancada={2}' -f $_.titulo, $_.modificado, $_.bancada }
    'qaAberta={0} qaAtiva={1} vista={2}' -f $r.qaAberta, $r.qaAtiva, $r.vista.nome
}
elseif ($Acao -in 'encerrar', 'descartar') {
    # Os dois recusam com documento fora da bancada e gravam os alterados em <execucao>\ferramentas-mep\descartes.
    # encerrar sai do Revit pelo comando Sair, sem perguntas; descartar fica, para preparar reabrir a copia sem casos.
    $r = (Ponte @{ modo = $Acao } 300).$Acao
    @($r.salvos) | Where-Object { $_ } | ForEach-Object { "salvo em descartes: $_" }
    $(if ($Acao -eq 'encerrar') { 'Sair postado; ' }) + 'documentos abertos: ' + $r.documentos
}
elseif ($Acao -eq 'fecharOutros') {
    # Com alteracoes nao salvas, o documento vai para uma copia nova ao lado do original antes de fechar.
    $r = Ponte @{ modo = 'fecharOutros'; vistaId = $VistaId } 400
    @($r.fechados) | ForEach-Object { '{0} | fechado={1} | copia={2} | {3}' -f $_.titulo, $_.fechado, $_.copia, $_.motivo }
}
elseif ($Acao -eq 'preparar') {
    if (-not (Test-Path -LiteralPath $Qa)) {
        $base = Join-Path $Local.execucao $Base
        if (-not (Test-Path -LiteralPath $base)) { throw "Modelo base ausente: $base" }
        Copy-Item -LiteralPath $base -Destination $Qa
        (Get-Item -LiteralPath $Qa).IsReadOnly = $false
        "copia criada: $Qa"
    }
    $r = Ponte @{ modo = 'abrir'; vistaId = $VistaId } 300
    'aberta: qaAtiva={0} vista={1} maiorId={2}' -f $r.qaAtiva, $r.vista.nome, $r.maiorId
}
elseif ($Acao -eq 'referencia') {
    $texto = PonteTexto @{ modo = 'referencia'; aba = [string]$Perfil.aba }
    $ref = ($texto | ConvertFrom-Json).referencia
    [IO.File]::WriteAllText((Join-Path $Saida $(if ($Alvo -eq 'proprio') { 'referencia-proprio.json' } else { 'referencia.json' })), $texto, (New-Object Text.UTF8Encoding $false))
    if ($ref.erroApi) { "aviso (API): $($ref.erroApi)" }
    $mapa = [ordered]@{}
    foreach ($k in $Perfil.comandos.PSObject.Properties) {
        # Referencia: o valor e a classe e tambem o nome no log. Proprio: "classe|titulo".
        $partes = ([string]$k.Value).Split('|')
        $classe = $partes[0]; $curto = $partes[-1]
        $item = @($ref.itens | Where-Object { $_.classe -and ($_.classe -eq $classe -or $_.classe.EndsWith('.' + $classe)) }) | Select-Object -First 1
        $id = $null
        if ($item) { $id = @($ref.ids | Where-Object { $_.postavel -and $_.id -like ('*%' + $item.nome) }) | Select-Object -First 1 }
        $mapa[$k.Name] = [ordered]@{ curto = $curto; nome = $(if ($item) { $item.nome }); texto = $(if ($item) { $item.texto }); id = $(if ($id) { $id.id }) }
    }
    [IO.File]::WriteAllText((Join-Path $Saida $ArqComandos), ($mapa | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
    $mapa.GetEnumerator() | ForEach-Object { '{0,-24} {1}' -f $_.Key, $(if ($_.Value.id) { $_.Value.id } else { '(nao achado)' }) }
    'itens na faixa: {0}; ids postaveis: {1}' -f @($ref.itens).Count, @($ref.ids | Where-Object { $_.postavel }).Count
}
elseif ($Acao -eq 'inventario') {
    $i = (Ponte @{ modo = 'inventario' } 300).inventario
    'plantas: ' + ((@($i.plantas) | Select-Object -First 15 | ForEach-Object { '{0}={1} ({2})' -f $_.id, $_.nome, $_.nivel }) -join '; ')
    'vistas 3D: ' + ((@($i.vistas3d) | Select-Object -First 15 | ForEach-Object { '{0}={1} (corte {2})' -f $_.id, $_.nome, $_.corte }) -join '; ')
    @($i.tipos) | Where-Object { $_.tubos -gt 0 } | ForEach-Object { 'tipo {0} "{1}" juncao={2} [{3}] tubos={4} amostra={5}' -f $_.id, $_.nome, $_.juncao, (@($_.juncoes) -join ' / '), $_.tubos, $_.amostra }
    'aparelhos: ' + ((@($i.aparelhos) | Select-Object -First 25) -join '; ')
}
elseif ($Acao -eq 'montar') {
    $pm = @{ modo = 'montar'; vistaId = $VistaId; tuboReferencia = $TuboRef }; if ($Modelo -or $Vista3d) { $pm.origemGlobal = $true }
    $pm.casos = @($Def.casos | Where-Object { [string]$_.modelo -eq $Modelo })
    $texto = PonteTexto $pm 300
    $lay = ($texto | ConvertFrom-Json).layout
    [IO.File]::WriteAllText($ArqLayout, ($lay | ConvertTo-Json -Depth 12), (New-Object Text.UTF8Encoding $false))
    'casos montados: {0}; avisos: {1}; origem: {2}' -f @($lay.casos.PSObject.Properties).Count, @($lay.avisos).Count, ($lay.origemMm -join ', ')
    $lay.avisos | Select-Object -First 10
}
elseif ($Acao -eq 'layout') {
    # Rele os casos ja montados (ids e geometria) sem montar nada; origem e cota da montagem ficam as do arquivo.
    $lay = Get-Content -LiteralPath $ArqLayout -Raw -Encoding UTF8 | ConvertFrom-Json
    $lay.casos = (Ponte @{ modo = 'layout'; vistaId = $VistaId } 300).layout.casos
    [IO.File]::WriteAllText($ArqLayout, ($lay | ConvertTo-Json -Depth 12), (New-Object Text.UTF8Encoding $false))
    'casos no layout: {0}' -f @($lay.casos.PSObject.Properties).Count
}
elseif ($Acao -eq 'rodar') {
    $mapa = Get-Content -LiteralPath (Join-Path $Saida $ArqComandos) -Raw -Encoding UTF8 | ConvertFrom-Json
    $layout = Get-Content -LiteralPath $ArqLayout -Raw -Encoding UTF8 | ConvertFrom-Json
    # Sem lista: as execucoes do alvo (as marcadas "alvo": "proprio" so rodam no Hidro) cujo comando o alvo tem; em 3D, so as marcadas "vista": "3d".
    $lista = @($Def.execucoes | Where-Object { [string]$_.modelo -eq $Modelo -and
        ([string]$_.alvo -eq '' -or [string]$_.alvo -eq $Alvo) -and
        ([string]$_.vista -eq '' -or [string]$_.vista -eq $(if ($Vista3d) { '3d' } else { 'planta' })) -and
        $(if ($Execucoes.Count) { $Execucoes -contains $_.id } else { $mapa.($_.comando).id -and (-not $Vista3d -or $_.vista) }) })
    $ausentes = @($Execucoes | Where-Object { $_ -notin $lista.id })
    if ($ausentes.Count) { throw ('Execucao ausente para o modelo, o alvo e a vista selecionados: ' + ($ausentes -join ', ')) }
    foreach ($ex in $lista) {
        try { Rodar $ex $mapa $layout }
        catch { "{0} FALHOU: {1}" -f $ex.id, $_.Exception.Message; if ($_.Exception.Message -match 'Ponte sem resultado|Entrada abortada|nao esta ativa|Feche os outros|nao salvas|nao iniciou|minimizado') { 'Bancada interrompida.'; break } }
    }
}
