param([Parameter(Mandatory = $true)][ValidatePattern('^R[1-9][0-9]{0,8}$')][string]$Revisao)
# Compila a bancada das ferramentas MEP (C# 5, sem Revit em execucao). Cada revisao tem arquivo e assembly proprios.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\Local.ps1')
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$revit = 'C:\Program Files\Autodesk\Revit 2023'
# A DLL sai na pasta de execucao da bancada: a Ponte so executa DLLs de pastas autorizadas.
$pasta = Join-Path $Local.execucao 'ferramentas-mep'
New-Item -ItemType Directory -Force $pasta | Out-Null
$saida = Join-Path $pasta "HidroQaFerramentasMep$Revisao.dll"
if (Test-Path -LiteralPath $saida) { throw "Ja existe: $saida (use revisao nova)" }
# A raiz de execucao entra na DLL e fica fora do repositorio; QaCommon.Guard recusa rodar em outra pasta.
$gerado = Join-Path ([IO.Path]::GetTempPath()) "HidroQaFerramentasMepLocal.$Revisao.$PID.cs"
$fonte = "internal static class Local`r`n{`r`n    internal const string Execucao = @`"" + ([string]$Local.execucao).Replace('"', '""') + "`";`r`n}`r`n"
[IO.File]::WriteAllText($gerado, $fonte, (New-Object Text.UTF8Encoding $false))
try {
    & $csc /nologo /target:library /platform:x64 /warnaserror+ /codepage:65001 "/out:$saida" `
        "/r:$revit\RevitAPI.dll" "/r:$revit\RevitAPIUI.dll" "/r:$revit\AdWindows.dll" `
        '/r:System.Web.Extensions.dll' '/r:System.Xaml.dll' `
        "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" `
        (Join-Path $PSScriptRoot '..\QaCommon.cs') (Join-Path $PSScriptRoot 'TaskCommand.cs') $gerado
    if ($LASTEXITCODE -ne 0) { throw 'Compilacao falhou' }
}
finally { Remove-Item -LiteralPath $gerado -ErrorAction SilentlyContinue }
"{0}  {1}" -f (Get-FileHash -LiteralPath $saida -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path -Leaf $saida)
