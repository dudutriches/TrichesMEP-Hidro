param([Parameter(Mandatory = $true)][ValidatePattern('^R[1-9][0-9]{0,8}$')][string]$Revisao)
# Compila o harness de robustez (C# 5, sem Revit em execucao). Cada revisao tem nome de arquivo e de assembly proprio.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Local.ps1')
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
# A DLL sai na pasta de execucao: a Ponte so executa DLLs de pastas autorizadas.
$saida = Join-Path $Execucao "HidroQaRobustez20261113$Revisao.dll"
if (Test-Path -LiteralPath $saida) { throw "Ja existe: $saida (use revisao nova)" }
New-Item -ItemType Directory -Force $Execucao | Out-Null
# Constantes desta maquina, de local.json: entram na DLL e ficam fora do repositorio. A raiz fixa na DLL e a
# guarda do harness (QaCommon.Guard): ele recusa rodar em outra pasta.
$gerado = Join-Path ([IO.Path]::GetTempPath()) "HidroQaLocal.$Revisao.$PID.cs"
# Modelos extras (validados em Local.ps1): "doc" do pedido, arquivo relativo a execucao, planta e tubo de amostra.
$modelos = @(if ($Local.modelos) { foreach ($m in $Local.modelos.PSObject.Properties) {
    'new object[] {{ "{0}", @"{1}", {2}, {3} }}' -f $m.Name, $m.Value.arquivo, [int]$m.Value.vistaId, [int]$m.Value.tuboDeReferencia } }) -join ', '
$fonte = @"
internal static class Local
{
    internal const string Execucao = @"$($Local.execucao)";
    internal const string Logs = @"$(Join-Path $Registros 'logs')";
    internal const int VistaId = $([int]$Local.vistaId);
    internal const int TuboDeReferencia = $([int]$Local.tuboDeReferencia);
    internal static readonly object[][] Modelos = { $modelos };
}
"@
[IO.File]::WriteAllText($gerado, $fonte, (New-Object Text.UTF8Encoding $false))
try {
    & $csc /nologo /target:library /platform:x64 /warnaserror+ /codepage:65001 "/out:$saida" `
        '/r:C:\Program Files\Autodesk\Revit 2023\RevitAPI.dll' '/r:C:\Program Files\Autodesk\Revit 2023\RevitAPIUI.dll' `
        '/r:System.Web.Extensions.dll' '/r:System.Xml.dll' '/r:System.Xaml.dll' `
        "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" `
        (Join-Path $PSScriptRoot 'QaCommon.cs') (Join-Path $PSScriptRoot 'TaskCommand.Robustez.cs') $gerado
    if ($LASTEXITCODE -ne 0) { throw 'Compilacao falhou' }
}
finally { Remove-Item -LiteralPath $gerado -ErrorAction SilentlyContinue }
"{0}  {1}" -f (Get-FileHash -LiteralPath $saida -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path -Leaf $saida)
