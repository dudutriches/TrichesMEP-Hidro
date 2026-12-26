# Confere, sem Revit, se a especificacao e o construtor da familia Shaft_Sugerido_TrichesMEP dizem a mesma coisa: parametros
# (GUID, nome, dado, grupo, escopo, padrao e descricao), nomes, cores, casos e planos. Barra tambem caminho de perfil.
# So ASCII: os textos com acento vem dos arquivos, lidos em UTF-8.
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File conferir-offline.ps1
$ErrorActionPreference = 'Stop'
$script:n = 0; $script:falhas = 0
function Conferir([bool]$Condicao, [string]$Descricao, [string]$Detalhe = '') {
    $script:n++
    if ($Condicao) { Write-Host "OK $script:n - $Descricao" }
    else { $script:falhas++; Write-Host "FALHA $script:n - $Descricao. $Detalhe" }
}
$utf8 = New-Object Text.UTF8Encoding $false
$cs = @{}
foreach ($f in Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File) { $cs[$f.Name] = [IO.File]::ReadAllText($f.FullName, $utf8) }
$cmd = $cs['Comando.cs']; $con = $cs['Construir.cs']; $todos = $cs.Values -join "`n"
$spec = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'especificacao.json'), $utf8) | ConvertFrom-Json

# 1. A tabela de parametros compartilhados, coluna a coluna e na mesma ordem.
$t = '"([^"]*)"'
$noCodigo = @([regex]::Matches($cmd, "new Campo\((?:null|$t), $t, $t, $t, $t, $t, $t, $t\)") | ForEach-Object { ($_.Groups[1..8] | ForEach-Object { $_.Value }) -join ' | ' })
$daSpec = @($spec.parametros | Where-Object { $_.compartilhado })
Conferir ($noCodigo.Count -eq $daSpec.Count -and $daSpec.Count -eq 12) 'doze parametros compartilhados na especificacao e no construtor' "construtor $($noCodigo.Count), especificacao $($daSpec.Count)"
for ($i = 0; $i -lt $daSpec.Count; $i++) {
    $p = $daSpec[$i]
    $linha = ($p.campo, $p.nome, $p.guid, $p.dado, $p.grupo, $p.escopo, $p.padrao, $p.descricao) -join ' | '
    Conferir ($noCodigo[$i] -ceq $linha) "parametro $($p.nome)" "construtor: $($noCodigo[$i]); especificacao: $linha"
}
$guids = @($daSpec | ForEach-Object { $_.guid })
Conferir (@($guids | Where-Object { $_ -cnotmatch '\A[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\z' }).Count -eq 0 -and @($guids | Sort-Object -Unique).Count -eq 12) 'GUIDs validos e sem repeticao'
$repetidos = @($daSpec | Where-Object { [regex]::Matches($todos, [regex]::Escape($_.guid)).Count -ne 1 -or [regex]::Matches($todos, [regex]::Escape('"' + $_.nome + '"')).Count -ne 1 })
Conferir ($repetidos.Count -eq 0) 'GUID e nome de parametro escritos uma vez so no construtor' (($repetidos | ForEach-Object { $_.nome }) -join ', ')
$situacao = @($daSpec | Where-Object { $_.valoresAceitos })
Conferir ($situacao.Count -eq 1 -and $situacao[0].campo -ceq 'Situacao' -and $situacao[0].valoresAceitos -ccontains $situacao[0].padrao -and
    @($situacao[0].valoresAceitos | Where-Object { !$situacao[0].descricao.Contains($_) }).Count -eq 0) 'Situacao: padrao entre os valores aceitos, e todos na descricao'

# 2. Nomes, aparencia, template e planos.
$doMaterial = @($spec.parametros | Where-Object { !$_.compartilhado })
$rgb = $spec.material.rgb
$fundo = $spec.planta.hachura.rgb
$constantes = @(
    "FundoR = $($fundo[0]), FundoG = $($fundo[1]), FundoB = $($fundo[2])",
    "Familia = `"$($spec.familia)`"", "TipoUnico = `"$($spec.tipo)`"", "NomeDoMaterial = `"$($spec.material.nome)`"", "ParametroDoMaterial = `"$($spec.material.parametro)`"",
    "DicaDoMaterial = `"$($doMaterial[0].descricao)`"", "NomeDaSubcategoria = `"$($spec.subcategoria.nome)`"", "TecnicaDasDiagonais = `"$($spec.planta.tecnica)`"",
    "Vermelho = $($rgb[0]), Verde = $($rgb[1]), Azul = $($rgb[2])", "Transparencia = $($spec.material.transparencia)", "Espessura = $($spec.subcategoria.espessuraDeProjecao)")
foreach ($c in $constantes) { Conferir ($todos.Contains(" $c;")) "constante $c" }
Conferir ($doMaterial.Count -eq 1 -and $doMaterial[0].nome -ceq $spec.material.parametro -and $doMaterial[0].padrao -ceq $spec.material.nome -and
    ($rgb -join ',') -ceq ($spec.subcategoria.rgb -join ',') -and $spec.subcategoria.espessuraDeCorte -eq $spec.subcategoria.espessuraDeProjecao -and
    $spec.arquivo -ceq "$($spec.familia).rfa") 'a especificacao concorda consigo: material, cor, espessura e nome do arquivo'
Conferir ($con.Contains("{ `"$($spec.template)`", `"$($spec.templateAlternativo)`" }")) 'template e alternativa, nesta ordem'
foreach ($p in $spec.planos | Where-Object { $_.origem -ceq 'novo' }) {
    Conferir ($con -cmatch ('Plano\(p, "' + [regex]::Escape($p.nome) + '", (true|false), -?[xy]0, \(int\)FamilyInstanceReferenceType\.' + $p.referencia + '\)')) "plano $($p.nome), referencia $($p.referencia)"
}

# 3. Os casos de flexao, na mesma ordem, com a conta do volume.
$noCodigo = @([regex]::Matches($cmd, "new Caso\($t, (\d+), (\d+), (\d+), (\d+)\)") | ForEach-Object { ($_.Groups[1..5] | ForEach-Object { $_.Value }) -join ' | ' })
$daSpec = @($spec.casos | ForEach-Object { ($_.nome, $_.larguraMm, $_.profundidadeMm, $_.alturaMm, $_.volumeCm3) -join ' | ' })
Conferir ($daSpec.Count -eq 4 -and ($noCodigo -join '; ') -ceq ($daSpec -join '; ')) 'quatro casos de flexao iguais' "construtor: $($noCodigo -join '; ')"
Conferir (@($spec.casos | Where-Object { $_.larguraMm * $_.profundidadeMm * $_.alturaMm / 1000 -ne $_.volumeCm3 }).Count -eq 0) 'volume = largura x profundidade x altura em cada caso'
$ultimo = $spec.casos[-1]
$medidas = foreach ($campo in 'Largura', 'Profundidade', 'Altura') { ($spec.parametros | Where-Object { $_.campo -ceq $campo }).padrao }
Conferir (($medidas -join ',') -ceq (($ultimo.larguraMm, $ultimo.profundidadeMm, $ultimo.alturaMm) -join ',')) 'a flexao termina nas medidas padrao'

# 4. Regras da skill revit-families que da para ler no codigo.
Conferir ($todos -notmatch 'catch\s*(\([^)]*\))?\s*\{\s*\}') 'nenhum catch vazio'
$candidatas = [regex]::Match($con, '(?s)private static List<ElementId> Candidatas\(.*?\n    \}').Value
Conferir ($candidatas -and !$candidatas.Contains('.Regenerate(')) 'Candidatas sem Regenerate (roda fora de transacao nas contagens)'
Conferir ($todos -notmatch 'OverwriteExistingFile = true|File\.(Copy|Move)\([^;]*, true\)|File\.Delete') 'nada e sobrescrito nem apagado em disco'

# 5. O repositorio e publico.
$comPerfil = @(Get-ChildItem -LiteralPath $PSScriptRoot -File | Where-Object { $_.Extension -in '.cs', '.json', '.ps1', '.md' -and
    [IO.File]::ReadAllText($_.FullName, $utf8) -match '[A-Za-z]:[\\/]+Users[\\/]' } | ForEach-Object { $_.Name })
Conferir ($comPerfil.Count -eq 0) 'nenhum caminho de perfil de usuario' ($comPerfil -join ', ')

Write-Host "$script:n verificacoes; $script:falhas falhas."
if ($script:falhas -gt 0) { exit 1 }
exit 0
