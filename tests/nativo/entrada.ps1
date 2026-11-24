param(
    [Parameter(Mandatory = $true)][string]$Passos,
    [int]$Processo = 0,          # PID do Revit; sem ele, o unico Revit aberto
    [Parameter(Mandatory = $true)][ValidatePattern('^[a-z0-9-]+$')][string]$Recibo
)
<#
  Entrada real (SendInput) para o Revit de QA, em pixels fisicos. Passos separados por ';':
    frente            traz a janela principal do Revit para frente
    move X Y          cursor absoluto
    arrasta X Y N MS  N movimentos interpolados ate X Y, MS entre eles
    le / ls           botao esquerdo desce / sobe      clique = le + ls
    me / ms           botao central desce / sobe
    de / ds           botao direito desce / sobe      direito = de + ds
    roda N            N entalhes da roda (positivo aproxima)
    td VK / ts VK     tecla desce / sobe (VK decimal, 1 a 254)   tecla VK = td + ts
    espera MS
  Antes de cada evento confere que a janela em primeiro plano pertence ao processo do Revit;
  antes de botoes, que a janela sob o cursor tambem pertence. Caso contrario aborta e solta tudo.
  Esc (VK 27) e recusado: o app que conduz o ensaio trata Esc global como parada. Esc vai pelo modo tecla da ponte.
  Toda entrada grava o recibo <Recibo>.entrada.txt (o gerador do resumo depende dele) antes do primeiro evento e o
  completa com o log no fim; recibo repetido e recusado antes de qualquer entrada.
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Local.ps1')
$Processo = Resolve-Revit $Processo
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class EntradaQa
{
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public MOUSEINPUT mi; [FieldOffset(8)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int comando);
    [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr h);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);

    static int largura, altura;
    static uint Dono(IntPtr h) { uint pid; GetWindowThreadProcessId(h, out pid); return pid; }

    static void Enviar(INPUT entrada)
    {
        if (SendInput(1, new[] { entrada }, Marshal.SizeOf(typeof(INPUT))) != 1)
            throw new InvalidOperationException("SendInput recusado: " + Marshal.GetLastWin32Error());
    }
    static void Mouse(uint flags, int dx, int dy, int dados)
    {
        var e = new INPUT { type = 0 };
        e.mi.dx = dx; e.mi.dy = dy; e.mi.mouseData = unchecked((uint)dados); e.mi.dwFlags = flags;
        Enviar(e);
    }
    static void Mover(int x, int y)
    {
        Mouse(0x8001, (int)Math.Round(x * 65535.0 / (largura - 1)), (int)Math.Round(y * 65535.0 / (altura - 1)), 0);
    }
    static void Tecla(int vk, bool sobe)
    {
        var e = new INPUT { type = 1 };
        e.ki.wVk = (ushort)vk; e.ki.wScan = (ushort)MapVirtualKey((uint)vk, 0); e.ki.dwFlags = sobe ? 2u : 0u;
        Enviar(e);
    }

    public static string Executar(string passos, int processo)
    {
        SetProcessDPIAware();
        largura = GetSystemMetrics(0); altura = GetSystemMetrics(1);
        var log = new StringBuilder();
        var relogio = Stopwatch.StartNew();
        bool esquerdo = false, central = false, direito = false;
        var teclas = new HashSet<int>();
        IntPtr principal = Process.GetProcessById(processo).MainWindowHandle;
        try
        {
            foreach (string bruto in passos.Split(';'))
            {
                string[] p = bruto.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                string nome = p[0];
                if (nome == "espera") { Thread.Sleep(int.Parse(p[1], CultureInfo.InvariantCulture)); continue; }
                if (nome == "frente" || nome == "frentedialogo")
                {
                    // frentedialogo: o dialogo modal do Revit (ultima janela ativa da principal), nao a principal.
                    IntPtr alvo = nome == "frente" ? principal : GetLastActivePopup(principal);
                    IntPtr atual = GetForegroundWindow();
                    uint lixo, eu = GetCurrentThreadId(), outro = GetWindowThreadProcessId(atual, out lixo);
                    AttachThreadInput(eu, outro, true);
                    BringWindowToTop(alvo); SetForegroundWindow(alvo);
                    AttachThreadInput(eu, outro, false);
                    Thread.Sleep(300);
                }
                if (Dono(GetForegroundWindow()) != (uint)processo)
                    throw new InvalidOperationException("Primeiro plano nao e o Revit; abortado em: " + bruto.Trim());
                POINT cursor;
                if (nome == "frente" || nome == "frentedialogo") { }
                else if (nome == "maximiza") { ShowWindow(principal, 3); Thread.Sleep(600); }
                else if (nome == "move") Mover(int.Parse(p[1]), int.Parse(p[2]));
                else if (nome == "arrasta")
                {
                    GetCursorPos(out cursor);
                    int x = int.Parse(p[1]), y = int.Parse(p[2]), n = int.Parse(p[3]), ms = int.Parse(p[4]);
                    for (int i = 1; i <= n; i++)
                    {
                        Mover(cursor.X + (x - cursor.X) * i / n, cursor.Y + (y - cursor.Y) * i / n);
                        Thread.Sleep(ms);
                    }
                }
                else if (nome == "roda") Mouse(0x0800, 0, 0, 120 * int.Parse(p[1], CultureInfo.InvariantCulture));
                else if (nome == "td" || nome == "ts" || nome == "tecla")
                {
                    int vk = int.Parse(p[1]);
                    // SendInput recebe (ushort)vk: fora de 1 a 254 o valor truncado pode ser outra tecla (65563 vira Esc).
                    if (vk < 1 || vk > 254) throw new ArgumentException("VK fora de 1 a 254: " + p[1]);
                    if (vk == 27) throw new ArgumentException("Esc so pelo modo tecla da ponte (mensagem na fila da thread do Revit)");
                    if (nome != "ts") { Tecla(vk, false); teclas.Add(vk); }
                    if (nome != "td") { Tecla(vk, true); teclas.Remove(vk); }
                }
                else
                {
                    GetCursorPos(out cursor);
                    if (Dono(WindowFromPoint(cursor)) != (uint)processo)
                        throw new InvalidOperationException("Janela sob o cursor nao e do Revit; abortado em: " + bruto.Trim());
                    if (nome == "le" || nome == "clique") { Mouse(0x0002, 0, 0, 0); esquerdo = true; }
                    if (nome == "ls" || nome == "clique") { Mouse(0x0004, 0, 0, 0); esquerdo = false; }
                    if (nome == "me") { Mouse(0x0020, 0, 0, 0); central = true; }
                    if (nome == "ms") { Mouse(0x0040, 0, 0, 0); central = false; }
                    if (nome == "de" || nome == "direito") { Mouse(0x0008, 0, 0, 0); direito = true; }
                    if (nome == "ds" || nome == "direito") { Mouse(0x0010, 0, 0, 0); direito = false; }
                    if (nome != "le" && nome != "ls" && nome != "clique" && nome != "me" && nome != "ms" && nome != "de" && nome != "ds" && nome != "direito")
                        throw new ArgumentException("Passo desconhecido: " + bruto.Trim());
                }
                GetCursorPos(out cursor);
                log.AppendLine(relogio.ElapsedMilliseconds.ToString().PadLeft(6) + " ms  " + bruto.Trim().PadRight(22) + " cursor=" + cursor.X + "," + cursor.Y);
            }
        }
        catch (Exception ex) { log.AppendLine("ABORTADO: " + ex.Message); }
        finally
        {
            // Uma soltura recusada nao pode pular as outras nem perder o log.
            Action<Action> soltar = a => { try { a(); } catch (Exception ex) { log.AppendLine("SOLTURA RECUSADA: " + ex.Message); } };
            if (esquerdo) soltar(() => Mouse(0x0004, 0, 0, 0));
            if (central) soltar(() => Mouse(0x0040, 0, 0, 0));
            if (direito) soltar(() => Mouse(0x0010, 0, 0, 0));
            foreach (int vk in teclas) soltar(() => Tecla(vk, true));
        }
        return log.ToString();
    }
}
'@
$arquivo = Join-Path (Join-Path $Registros 'recibos') ($Recibo + '.entrada.txt')
if (Test-Path -LiteralPath $arquivo) { throw "Recibo ja existe: $Recibo" }
New-Item -ItemType Directory -Force (Split-Path $arquivo) | Out-Null
# Antes do primeiro evento: entrada interrompida (erro, processo morto) tambem deixa o recibo, so com os passos.
[IO.File]::WriteAllText($arquivo, "passos: $Passos`r`n", (New-Object Text.UTF8Encoding $false))
$saida = [EntradaQa]::Executar($Passos, $Processo)
[IO.File]::AppendAllText($arquivo, $saida, (New-Object Text.UTF8Encoding $false))
$saida
