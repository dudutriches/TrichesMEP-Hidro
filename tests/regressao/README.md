# Regressão sem Revit

Este instrumento mede dois Cores com as mesmas redes e compara as saídas linha a linha. A base é a referência (por padrão, `origin/main`). O novo é o Core deste worktree. Uma mudança que não devia alterar o planejador precisa dar 0 diferenças. Uma mudança de regra precisa mostrar só as diferenças que ela explica.

Nada aqui fala com o Revit. O script grava em `.local` do worktree; a pasta de `-Novo` (por padrão, este worktree) é compilada no próprio `bin` e `obj`.

## Uso

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\regressao\regressao.ps1
```

| Parâmetro | Padrão | O que faz |
|---|---|---|
| `-Base` | `origin/main` | Uma ref do git ou uma `.dll` do Core. A fonte da ref é copiada, compilada uma vez em `.local\regressao\base\<commit>` e reaproveitada nas rodadas seguintes. Uma `.dll` é medida como está. |
| `-Novo` | a pasta deste worktree | Uma pasta de fonte ou uma `.dll` do Core. A pasta é compilada em Release antes de medir. Uma `.dll` é medida como está. |
| `-CasosDeCliente` | `casos-de-cliente-hidro`, ao lado da pasta do clone principal | A pasta dos casos de cliente. Se ela não existir, o script para antes de medir. |
| `-SoGerados` | desligado | Roda só os casos gerados, que estão no repositório: layouts principal e complementar e a varredura. |
| `-SoLayouts` | desligado | Compara os dois conjuntos públicos de layouts, sem varredura ou leitura de dados de clientes. Use separadamente de `-SoGerados`, `-CasosDeCliente` e `-Causa`. |
| `-Causa` | desligado | Depois das seções, roda o `Causa.exe` nos grupos da varredura e chama o `causa.py`. |
| `-DotNet` | o `dotnet.exe` do perfil do usuário, se existir; senão, `dotnet` | O SDK que compila o Core. |

O script sai com o código 0 só quando nenhuma linha difere, nenhum arquivo falta e nada falha. Erro de build, erro de compilação das redes, processo com código diferente de zero, processo que passa de 20 minutos, arquivo de saída ausente ou vazio e arquivo sem nenhuma linha com rota num dos lados são falha.

Os dois Cores são medidos com as redes deste worktree. Se elas não compilarem contra a base, o script para e avisa: a base precisa ter o `RetratoAlternativaSanitaria`. Quando uma mudança altera de propósito a API que as redes leem, a base é medida com o instrumento da própria base.

## Verificação rápida de pull requests

Com as DLLs já compiladas, execute na raiz do repositório o mesmo comparativo de layouts do CI.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\regressao\regressao.ps1 -SoLayouts -Base .local\referencia\src\TrichesMEP.Hidro.Core\bin\Release\net48\TrichesMEP.Hidro.Core.dll -Novo src\TrichesMEP.Hidro.Core\bin\Release\net48\TrichesMEP.Hidro.Core.dll
```

Sem as DLLs prontas, use `-SoLayouts -Base origin/main` para compilar a base e o worktree atual. Os dois lados recebem os mesmos casos de `entradas.json` e `rumos-entradas.json`. A comparação inclui as assinaturas geométricas, os nomes, as pendências e as recusas. Só o tempo `ms` fica de fora. Uma diferença reprova a rodada. Consulte a chave do caso no console e anexe o recibo ao investigar uma mudança intencional.

O recibo deste modo cobre somente os layouts públicos. Para conferir a varredura, use `-SoGerados`. Para incluir os casos de cliente, rode a regressão completa na estação.

## Seções

1. **Layouts** (`Ensaio.cs`): roda o planejador em cada caso e variante de `casos/entradas.json` (principal), de `casos/rumos-entradas.json` (complementar) e, com os casos de cliente, de `regressao13.json`. O campo `ms` fica fora da comparação.
2. **Executivos** (`CompararBanheiros.cs`, em `tests/nativo/one-click-modelling/executivos`): roda o gerador de implantações em `banheiros-executivos.json` e `casos16.json`, nos modos fixo e livre. Informa quantos casos têm rota de cada lado. Com `banheiros-executivos-niveis.json`, informa também a contagem só dos casos em que a bacia e a caixa estão no mesmo nível, e marca as linhas diferentes dos outros casos.
3. **Tomadas** (`ConferirTomadasExecutivas.cs`): mede as tomadas de ventilação dos mesmos casos e modos. Informa, de cada lado, os casos com rota, as opções fora da regra e as opções com joelho antes do tê da caixa.
4. **Varredura** (`Comparar.cs`): 7.363 geometrias de caixa, bacia e destino. São as 163 de `casos/lista163.txt` em DN 50 e os sorteios de 400 amostras: DN 50 com as sementes 701 a 705, DN 40 e DN 75 com 701 e 702, cada um com os fundos 40 e 500.

As seções 2 e 3 só rodam com os casos de cliente. As contagens não entram na soma. Só a de linhas com rota (`comRota`) vale como piso, em todo arquivo de toda seção: com zero num dos lados, a rede não mediu nada, e a rodada falha mesmo sem linha diferente. Tem rota a linha com `"ok":true` nos layouts, a linha sem recusa nos executivos e nas tomadas e a linha `COM` na varredura.

A comparação é ordinal, com o BOM tirado dos dois lados. Uma linha que existe só de um lado conta como diferente. Para cada linha diferente, o script mostra a chave do caso e um resumo de cada lado.

## Casos de cliente

Os casos de cliente são dado de cliente e nunca entram no git, em PR, em recibo nem em mensagem de commit. Eles ficam numa pasta fora de todos os worktrees. O script a acha sozinho ou a recebe por `-CasosDeCliente`. A pasta tem `regressao13.json`, `banheiros-executivos.json`, `casos16.json` e, opcional, `banheiros-executivos-niveis.json`. Os nomes dos arquivos são neutros de propósito.

A saída do console mostra a chave dos casos de cliente (ids de elemento do modelo) e resumos tirados deles: ela não vai para PR, commit nem issue. No PR vai só o `recibo.json`.

## Recibo

Cada rodada grava `.local\regressao\<data-hora>\recibo.json`, ao lado das saídas de `base` e de `novo`. O recibo vai no corpo do PR. O recibo só sai quando a medição roda. Erro antes de medir para o script com código 1 e sem recibo; a compilação que falha contra a base deixa só `<rodada>\novo\bin` e `<rodada>\base\bin`. Ele tem:

- a data, o modo (`todos`, `gerados` ou `layouts`) e as seções que rodaram;
- a origem, o commit e o sha256 do Core de cada lado;
- o commit do instrumento e o sha256 de cada fonte compilada, calculado com quebra de linha LF, como no blob do git;
- o nome e o sha256 de cada caso;
- em cada seção, os arquivos, as linhas, as diferentes, os arquivos que faltam e as contagens de cada lado;
- o total e o código de saída.

O recibo não tem caminho absoluto nem linha de caso. O sha256 do Core identifica só o binário medido (a DLL guarda o caminho do PDB). A fonte só fica identificada na origem por ref (commit exato) e na origem worktree (HEAD e modificado). Com `.dll`, o campo commit é a ProductVersion: o HEAD de quando a DLL foi compilada, sem marca de mudança sem commit. Na origem pasta, ele é nulo. O recibo do PR sai de `-Base <ref>` com o worktree limpo.

## Controle negativo

Uma rede que nunca acusa diferença não prova nada. Antes de confiar numa mudança do instrumento, rode-o contra uma cópia da fonte com um defeito plantado e confira que ele acusa:

- um erro de compilação no Core: o script para antes de medir, com código diferente de zero;
- uma mudança de valor numa regra do planejador: código diferente de zero, com diferença nas seções que a regra alcança. Uma seção que fica sem diferença pede uma mutação própria;
- uma saída com código diferente de zero na entrada do planejador (`Environment.Exit(3)`): os processos falham, e o código sai diferente de zero. Não use exceção não tratada: o Windows abre o relatório de erros, grava fora do worktree e pode prender o processo até o prazo;
- uma `ArgumentException` na entrada do planejador: as redes a tratam como recusa, o novo fica sem linha com rota e o piso reprova a rodada.

A cópia com o defeito fica na `.local` e entra por `-Novo <pasta>`.

## Explicar diferenças

Quando a varredura acusa diferença, o script imprime o comando do `analisar.py`. Ele classifica cada geometria: perdeu a rota que cabia, ganhou uma, a melhor ficou igual, pior ou melhor.

```powershell
python -I -X utf8 tests\regressao\analisar.py <rodada>\base <rodada>\novo 5
```

Com `-Causa`, o script roda também o `Causa.exe`, que repete os campos do `Comparar.exe` e acrescenta o que explica a mudança: a quebra de alinhamento, a chegada ao destino, a distância do tê à junção e as pendências da topologia. O `causa.py` cruza as duas saídas e grava `causa.txt` e `explicacao.tsv` na pasta da rodada. As diferenças do Causa não entram na soma. As constantes de regra no `causa.py` são cópias das do Core e precisam ser acertadas à mão quando o Core mudar.

## Compilar só as redes

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\regressao\compilar.ps1 -Core <dll> -Saida <pasta>
```

O `compilar.ps1` compila as cinco redes com o csc do .NET Framework (C# 5). O CI roda este passo depois dos testes do Core: um renome ou uma assinatura nova que quebre uma rede reprova a verificação. A regressão completa roda na estação.
