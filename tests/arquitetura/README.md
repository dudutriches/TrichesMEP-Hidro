# Revisão de arquitetura

Na raiz do Hidro, use o SDK .NET 8. O verificador usa o Roslyn do SDK para ler o código C# e os arquivos de projeto, inclusive em máquinas sem Revit.

```powershell
dotnet run --project tests/arquitetura -c Release
```

O comando devolve código 1 quando encontra uma violação. O resumo em `.local/arquitetura/resumo.md` mostra os métodos com mais decisões e as falhas. O arquivo `.local/arquitetura/medidas.tsv` lista os casos acima dos limites gerais. O [fluxo de CI](../../.github/workflows/verificar.yml) inclui o resumo na execução e guarda os dois arquivos com a medição de desempenho em `qualidade-hidro`.

## Dependências

- O Core mantém os cálculos independentes das bibliotecas do Revit, da interface e dos outros projetos do Hidro.
- O Loader carrega a versão escolhida em tempo de execução. Referenciar diretamente o Core ou o add-in criaria uma dependência da versão instalada.
- O add-in pode referenciar o Core. Os adaptadores da pasta `Revit` não devem importar comandos.

A verificação lê as referências explícitas dos três arquivos `.csproj` e as diretivas `using`. A revisão humana deve conferir também referências indiretas, nomes totalmente qualificados e chamadas por reflexão.

## Tamanho e decisões

O limite inicial por método ou construtor é de **140 linhas e 25 decisões**. As linhas vão da declaração ao fim do corpo, incluindo comentários e espaços internos. Contam como decisões os testes `if`, laços, condições ternárias, blocos `catch`, casos de `switch`, braços de expressões `switch`, `&&` e `||`. Funções locais e lambdas contam dentro do método que as declara. Propriedades e operadores ficam fora dessa medição.

Os 40 métodos legados que ainda ultrapassavam pelo menos um dos limites receberam tetos individuais em [limites.tsv](limites.tsv). Para cada medida vale o maior entre o teto geral e o valor registrado para aquele método. Um novo excesso ou crescimento acima do teto falha na verificação.

## Revisão mensal

O GitHub agenda a execução do dia 1 às 10h17 UTC quando o fluxo está na branch padrão. Em cada revisão, examine o relatório, priorize os métodos mais difíceis de alterar e confira os testes que cobrem o comportamento. Compare os tempos do roteamento entre execuções e investigue aumentos reproduzíveis numa mesma máquina.

Ao reduzir um método, diminua os tetos correspondentes ou remova a linha se ele já atende aos dois limites. Confira a diferença antes de atualizar a referência. Uma exceção nova precisa de justificativa no pull request.

```powershell
git diff --no-index -- tests/arquitetura/limites.tsv .local/arquitetura/medidas.tsv
```

O código de saída 1 do `git diff` indica que as medidas e a referência diferem. O verificador nunca regrava a referência automaticamente.
