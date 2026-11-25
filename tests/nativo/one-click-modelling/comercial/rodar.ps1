param(
    [Parameter(Mandatory)][string]$PastaBuild,
    [Parameter(Mandatory)][string]$PastaTrabalho,
    [string]$Ponte,[string]$PastaQa,
    [switch]$Compilar,
    [string]$Revit=(Join-Path $env:ProgramFiles 'Autodesk/Revit 2023')
)
$ErrorActionPreference='Stop'
$fonte=Join-Path $PSScriptRoot 'TaskCommand.cs'
$core=Get-Item (Join-Path $PastaBuild 'TrichesMEP.Hidro.Core.dll')
$addin=Get-Item (Join-Path $PastaBuild 'TrichesMEP.Hidro.dll')
$rev=[Reflection.AssemblyName]::GetAssemblyName($addin.FullName).Version.Revision
$id=(Get-FileHash $fonte).Hash.Substring(0,12)+(Get-FileHash $addin).Hash.Substring(0,8)
$dir=New-Item -ItemType Directory -Force -Path (Join-Path $PastaTrabalho "comercial-$rev-$id")
$fw=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$sonda=Join-Path $dir.FullName ('Comercial_'+$rev+'_'+$id+'.dll')
$manifesto=foreach($a in $core,$addin){
    $destino=Join-Path $dir.FullName $a.Name
    Copy-Item -LiteralPath $a.FullName -Destination $destino -Force
    $a.Name+'|'+[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($destino)).ManifestModule.ModuleVersionId
}
[IO.File]::WriteAllLines((Join-Path $dir 'build.txt'),[string[]]$manifesto)
$refs=@($core.FullName,$addin.FullName,(Join-Path $Revit 'RevitAPI.dll'),(Join-Path $Revit 'RevitAPIUI.dll'),'System.Web.Extensions.dll')|ForEach-Object {"/r:$_"}
& (Join-Path $fw 'csc.exe') /nologo /target:library /platform:x64 /codepage:65001 "/out:$sonda" @refs $fonte
if($LASTEXITCODE){throw 'Falhou a compilação da sonda comercial.'}
if($Compilar){$sonda;return}
if(!$Ponte -or !$PastaQa){throw 'Informe -Ponte e -PastaQa para enviar.'}
$dest=New-Item -ItemType Directory -Force -Path (Join-Path $PastaQa ($dir.Name+'-'+[DateTime]::UtcNow.ToString('HHmmssfff')))
Copy-Item -LiteralPath $sonda,(Join-Path $dir $core.Name),(Join-Path $dir $addin.Name),(Join-Path $dir 'build.txt') -Destination $dest
function Etapa([string]$acao){
    [IO.File]::WriteAllText((Join-Path $dest 'acao.txt'),$acao)
    $res=@(& (Join-Path $Ponte 'send.ps1') -Dll (Join-Path $dest (Split-Path -Leaf $sonda)) -Root $dest.FullName -TimeoutSeconds 90)
    $res|Set-Content -LiteralPath (Join-Path $dir ($acao+'.log')) -Encoding UTF8
    $linha=$res|Where-Object {$_ -like 'result=*'}|Select-Object -Last 1
    if($res -notcontains 'status=complete' -or !$linha){throw ($res -join [Environment]::NewLine)}
    $json=$linha.Substring(7)
    $json|Set-Content -LiteralPath (Join-Path $dir ($acao+'.json')) -Encoding UTF8
    $json|ConvertFrom-Json
}
function Quadro([int]$indice){
    $limite=[DateTime]::UtcNow.AddSeconds(35)
    do{$e=Etapa 'estado';if($e.indice -eq $indice -and $e.revisao -gt 0 -and $e.revisao -eq $e.preparada -and $e.familias -ge 4 -and $e.triangulos -gt 0){return $e};Start-Sleep -Milliseconds 400}while([DateTime]::UtcNow -lt $limite)
    throw "A vista não apresentou a alternativa $indice."
}
try{
    $a=Etapa 'abrir'
    $quadros=@(Quadro 0)
    if($a.alternativas -gt 1){$null=Etapa 'alternar';$quadros+=Quadro 1}
    $quadros|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $dir 'quadros.json') -Encoding UTF8
}finally{
    $f=Etapa 'fechar'
    if($f.PSObject.Properties['rollback'] -and !($f.rollback -and $f.selecao)){throw 'Fechamento divergiu no documento ou seleção.'}
}
$dir.FullName
