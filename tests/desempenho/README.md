# Desempenho do roteamento One Click

O ensaio mede `PlanejadorSanitario.Gerar` no Core em dois cenários sintéticos fixos.

| Caso | Trabalho |
|---|---|
| `livre` | Duas bacias e duas caixas sifonadas com saída livre. |
| `coletor` | Uma bacia e uma caixa sifonada com chegada obrigatória a um coletor DN 100. |

O cronômetro inclui apenas a chamada ao planejador. O ensaio roda sem Revit e sem arquivos de cliente. Os números representam o cálculo das rotas e deixam de fora a leitura e a gravação do modelo.

## Rodar no Windows

Use o SDK .NET 8 para compilar o Core em Release para .NET Framework 4.8. O ensaio usa o mesmo `csc.exe` de `tests\regressao` e o Windows PowerShell 5.1. A partir da raiz do repositório, execute os comandos abaixo. Se o Core já estiver compilado, basta o segundo.

```powershell
dotnet build src\TrichesMEP.Hidro.Core\TrichesMEP.Hidro.Core.csproj -c Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\desempenho\medir.ps1
```

Para detectar regressões, informe em `-Base` a DLL Release de uma revisão de referência compilada com a mesma configuração. O exemplo usa uma cópia dessa DLL em `.local\base`. Se os hashes SHA-256 forem diferentes, o script mede as versões em processos x64 separados na mesma máquina, primeiro a referência e em seguida a versão atual. Se forem iguais, mede apenas a versão atual. Evite outras tarefas intensivas durante a medição.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\desempenho\medir.ps1 -Base .local\base\TrichesMEP.Hidro.Core.dll
```

| Parâmetro | Padrão |
|---|---|
| `-Core` | `src\TrichesMEP.Hidro.Core\bin\Release\net48\TrichesMEP.Hidro.Core.dll` |
| `-Base` | Ausente. Mede apenas o Core atual. |
| `-Saida` | `.local\desempenho\roteamento.json` |
| `-Repeticoes` | 21 amostras por cenário e versão, após quatro chamadas de aquecimento. |
| `-LimitePercentual` | 35% de aumento da mediana. |
| `-MargemMs` | 2 ms de aumento da mediana. |
| `-Informativo` | Desligado. Disponível em `medir.ps1` para diagnóstico local. Mantém os alertas de regressão no JSON e no console e devolve código 0 nesse caso. Erros de execução continuam reprovando a rodada. |

## Interpretar o resultado

O script reprova a rodada quando a mediana de pelo menos um caso supera **os dois limites** de aumento. Por exemplo, passar de 10 ms para 14 ms reprova. Passar de 1 ms para 2 ms fica dentro da margem absoluta. O p95 é a amostra na posição `ceil(0,95 × N)` em ordem crescente. Ele ajuda a identificar picos sem reprovar a rodada por uma pausa isolada do sistema.

Cada chamada, inclusive no aquecimento, precisa produzir alternativas com ramais de esgoto para todas as peças e, no caso com destino, alcançar o coletor. A quantidade de alternativas e trechos deve permanecer estável entre chamadas do mesmo caso e versão. Se as quantidades mudarem entre versões, confira as diferenças com `tests\regressao` antes de atribuir a variação de tempo a uma otimização.

O JSON inclui data UTC, parâmetros, SHA-256 das DLLs, estatísticas e contagens agregadas. Em CI, publique apenas esse arquivo. As cópias das DLLs e dos executáveis ficam em `.local\desempenho-bin`.

| `estado` | Saída | Significado |
|---|---|---|
| `medido` | 0 | Medição concluída sem referência. |
| `identico` | 0 | Os hashes coincidem. O campo `atual` contém a única medição. Os campos `base` e `comparacao` são nulos. |
| `aprovado` | 0 | Comparação dentro da tolerância. |
| `regressao` | 1 por padrão, 0 com `-Informativo` | O campo `comparacao` identifica os casos reprovados. |
| `erro` | 1 | Rodada incompleta. Veja a falha no console. |

## Verificar o ensaio

O script executa `metricas.tests.ps1` antes de medir. Esse teste confere a mediana, o p95, a rejeição de amostras inválidas e os limites de regressão. Para testar também o JSON e os códigos de saída, `medir.tests.ps1` usa DLLs de exemplo em uma pasta temporária. Ele compara uma cópia idêntica e simula uma piora de 10 para 14 ms no coletor nos modos padrão e informativo. O Core fica intacto.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\desempenho\metricas.tests.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\desempenho\medir.tests.ps1
```
