# Executado no checkout do merge de pull_request, com os dois pais disponiveis.
# O SHA aprovado e o do autor, nao o merge temporario que o GitHub recompila.
$ErrorActionPreference = 'Stop'
$evento = Get-Content -LiteralPath $env:GITHUB_EVENT_PATH -Raw -Encoding UTF8 | ConvertFrom-Json
$pr = $evento.pull_request
if ($pr.base.sha -cnotmatch '^[0-9a-f]{40}$' -or $pr.head.sha -cnotmatch '^[0-9a-f]{40}$') {
    throw 'Faltam os commits do pull request.'
}

$protegidos = @(
    'tests/arquitetura/limites.tsv'
    'tests/api-publica/referencia'
    'tests/regressao/casos'
    'tests/TrichesMEP.Hidro.Core.Tests/Shafts/predios-sorteados.txt'
    'tests/nativo/contrato-do-produto.txt'
)
$alterados = @(git diff --name-only --no-renames $pr.base.sha HEAD -- @protegidos)
if ($LASTEXITCODE) { throw 'Falha ao comparar referencias com a base do PR.' }
if (!$alterados.Count) { return }

Write-Host "Referencias alteradas: $($alterados -join ', ')"
$aceite = "/aprovar-referencias $($pr.head.sha)"
$url = "$env:GITHUB_API_URL/repos/$env:GITHUB_REPOSITORY/issues/$($pr.number)/comments?per_page=100"
$comentarios = Invoke-RestMethod -Uri $url -FollowRelLink -Headers @{ Authorization = "Bearer $env:GH_TOKEN" }
foreach ($pagina in $comentarios) {
    foreach ($item in $pagina) {
        if ($item.user.id -eq $evento.repository.owner.id -and $item.body -ceq $aceite) {
            Write-Host "Aprovacao das referencias conferida no comentario $($item.id)."
            return
        }
    }
}
throw "O proprietario deve revisar as referencias, comentar exatamente '$aceite' neste PR e repetir o job. A aprovacao nao dispensa os testes."
