#Requires -Version 5.1
# Exercita o mesmo comando da verificacao com tres versoes compiladas de uma DLL minima.
$ErrorActionPreference = 'Stop'
$base = (Get-Item -LiteralPath ([IO.Path]::GetTempPath())).FullName.TrimEnd('\')
$nome = 'trichesmep-api-' + [Guid]::NewGuid().ToString('N')
$raiz = Join-Path $base $nome
$teste = Join-Path $raiz 'tests\api-publica'
$bin = Join-Path $raiz 'src\TrichesMEP.Hidro.Core\bin\Release\net48'
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

function Compilar-Exemplo([string]$Codigo) {
    $fonte = Join-Path $raiz 'Exemplo.cs'
    [IO.File]::WriteAllText($fonte, $Codigo)
    & $csc /nologo /target:library "/out:$bin\TrichesMEP.Hidro.Core.dll" $fonte
    if ($LASTEXITCODE) { throw 'Falha na compilacao da DLL de exemplo.' }
}

function Testar-Contrato([int]$Codigo, [string[]]$Linhas, [string[]]$Argumentos) {
    $saida = & "$PSHOME\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$teste\verificar.ps1" -SemRevit @Argumentos
    if ($LASTEXITCODE -ne $Codigo) { throw "Esperado codigo $Codigo, obtido $LASTEXITCODE. $saida" }
    foreach ($linha in $Linhas) {
        if ($saida -cnotcontains $linha) { throw "Faltou a linha '$linha'. Saida obtida = $saida" }
    }
}

New-Item -ItemType Directory -Path $raiz | Out-Null
try {
    New-Item -ItemType Directory -Path $teste, $bin | Out-Null
    Copy-Item -LiteralPath "$PSScriptRoot\verificar.ps1", "$PSScriptRoot\ContratoPublico.cs" -Destination $teste
    $original = @'
public interface ILeitor { void Ler(); }
public enum Formato { Pdf = 2 }
public class Leitor {
    public bool Retrato { get; set; }
    public const double Fator = 0.5;
    public static void Medir(string nome = "hidro") {}
    public void Somar(ref int valor) {}
    protected void Fechar() {}
    internal void Auxiliar() {}
}
'@
    Compilar-Exemplo $original
    Testar-Contrato 0 @() @('-GerarEm', "$teste\referencia")

    $compativel = $original.Replace('internal void Auxiliar()', 'public static void Medir(int id)')
    Compilar-Exemplo $compativel
    Testar-Contrato 0 @('+ Leitor method public static System.Void Medir(System.Int32 id)')

    # A adicao da base nao consta na referencia. Remover apenas esse membro deve falhar.
    Testar-Contrato 0 @() @('-GerarEm', "$teste\publicada")
    $comparar = @('-ApiCoreBase', "$teste\publicada\TrichesMEP.Hidro.Core.txt")
    Testar-Contrato 0 @() $comparar
    Compilar-Exemplo $original
    Testar-Contrato 1 @('- Leitor method public static System.Void Medir(System.Int32 id)') $comparar

    Compilar-Exemplo @'
public interface ILeitor { void Ler(); void Salvar(); }
public enum Formato { Pdf = 3 }
public class Leitor {
    public bool Retrato { get; private set; }
    public const double Fator = 0.75;
    public static void medir(string nome = "hidro") {}
    public void Somar(out int valor) { valor = 0; }
    internal void Fechar() {}
}
'@
    Testar-Contrato 1 @(
        '- ILeitor abstract slots 1',
        '- Formato field public static Formato Pdf = 2',
        '- Leitor method public special System.Void set_Retrato(System.Boolean value)',
        '- Leitor field public static System.Double Fator = 0.5',
        '- Leitor method public static System.Void Medir(System.String nome = "hidro")',
        '- Leitor method public System.Void Somar(System.Int32& valor)',
        '- Leitor method protected System.Void Fechar()'
    )
    # A DLL e o contrato foram reduzidos juntos. A base do PR ainda precisa detectar a quebra.
    $contratos = Join-Path $raiz 'base'
    Copy-Item -LiteralPath "$teste\referencia" -Destination $contratos -Recurse
    Testar-Contrato 0 @() @('-GerarEm', "$teste\proposta")
    Copy-Item -LiteralPath "$teste\proposta\TrichesMEP.Hidro.Core.txt" -Destination "$teste\referencia"
    Testar-Contrato 0 @()
    Testar-Contrato 1 @(
        'Removida da referencia TrichesMEP.Hidro.Core.txt - Leitor method public special System.Void set_Retrato(System.Boolean value)'
    ) @('-ContratosBase', $contratos)
    Write-Host 'OK - adicao aceita e quebras detectadas inclusive com alteracao simultanea do contrato.'
}
finally {
    $pasta = Get-Item -LiteralPath $raiz
    if ($pasta.Parent.FullName -cne $base -or $pasta.Name -cne $nome -or
        ($pasta.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Pasta de teste inesperada em $raiz."
    }
    Remove-Item -LiteralPath $pasta.FullName -Recurse -Force
}
