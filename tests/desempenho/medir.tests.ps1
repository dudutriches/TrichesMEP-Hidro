#Requires -Version 5.1
# Roda o comando real em uma pasta isolada, com tempos fixos no lugar do cronometro.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$temp = (Get-Item -LiteralPath ([IO.Path]::GetTempPath())).FullName.TrimEnd('\')
$nome = 'hidro-desempenho-' + [Guid]::NewGuid().ToString('N')
$raiz = Join-Path $temp $nome
$teste = Join-Path $raiz 'tests\desempenho'
$powershell = Join-Path $env:windir 'System32\WindowsPowerShell\v1.0\powershell.exe'

function New-Amostra([string]$NomeDll, [int]$Ms) {
    $csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    "public static class Amostra { public const int Ms = $Ms; }" | Set-Content -LiteralPath "$teste\Amostra.cs" -Encoding ASCII
    & $csc /nologo /target:library "/out:$teste\$NomeDll.dll" "$teste\Amostra.cs"
    if ($LASTEXITCODE) { throw "Falha ao compilar $NomeDll." }
}

function Testar-Medicao([string]$Base, [int]$Codigo, [string]$Estado, [switch]$Informativo) {
    $saida = Join-Path $raiz "$Estado-$Codigo.json"
    $opcoes = @('-Core', "$teste\atual.dll", '-Base', "$teste\$Base.dll", '-Saida', $saida, '-Repeticoes', 5)
    if ($Informativo) { $opcoes += '-Informativo' }
    & $powershell -NoProfile -ExecutionPolicy Bypass -File "$teste\medir.ps1" @opcoes | Out-Host
    if ($LASTEXITCODE -ne $Codigo) { throw "Esperado codigo $Codigo para $Estado, obtido $LASTEXITCODE." }
    $r = Get-Content -LiteralPath $saida -Raw | ConvertFrom-Json
    if ($r.estado -cne $Estado -or $r.atual.coletor.medianaMs -ne 14) { throw "Medicao incorreta em $Estado." }
    if ($Estado -eq 'identico') {
        if ($null -ne $r.base -or $null -ne $r.comparacao -or (Test-Path -LiteralPath "$raiz\.local\desempenho-bin\base")) {
            throw 'O Core identico deve ser medido apenas uma vez, sem comparacao.'
        }
    }
    elseif ($r.base.coletor.medianaMs -ne 10 -or !$r.comparacao.coletor.regressao -or $r.comparacao.livre.regressao) {
        throw 'Esperada regressao apenas no coletor.'
    }
}

New-Item -ItemType Directory -Path $raiz | Out-Null
try {
    New-Item -ItemType Directory -Path $teste | Out-Null
    Copy-Item -LiteralPath "$PSScriptRoot\medir.ps1", "$PSScriptRoot\metricas.ps1", "$PSScriptRoot\metricas.tests.ps1" -Destination $teste
    New-Amostra 'base' 10
    New-Amostra 'atual' 14
    Copy-Item -LiteralPath "$teste\atual.dll" -Destination "$teste\copia.dll"
    @'
using System;
using System.Web.Script.Serialization;
class Ensaio {
    static object Caso(int ms) {
        return new { amostras = new[] { 1, ms, ms, ms, 100 }, alternativas = 2, trechos = 12 };
    }
    static void Main() {
        Console.WriteLine(new JavaScriptSerializer().Serialize(new { livre = Caso(1), coletor = Caso(Amostra.Ms) }));
    }
}
'@ | Set-Content -LiteralPath "$teste\Roteamento.cs" -Encoding ASCII
    Testar-Medicao 'copia' 0 'identico'
    Testar-Medicao 'base' 1 'regressao'
    Testar-Medicao 'base' 0 'regressao' -Informativo
    Write-Host 'OK - Core identico, regressao bloqueante e diagnostico local.'
}
finally {
    $pasta = Get-Item -LiteralPath $raiz
    if ($pasta.Parent.FullName -cne $temp -or $pasta.Name -cne $nome -or
        ($pasta.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Pasta temporaria inesperada.' }
    Remove-Item -LiteralPath $pasta.FullName -Recurse -Force
}
