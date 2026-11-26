# Bancada das ferramentas MEP

Observa, como caixa-preta, as ferramentas de modelagem MEP de um plugin de referência instalado no Revit 2023, para especificar as ferramentas próprias do Hidro. Não descompila nem lê o código do plugin: posta o comando da faixa, faz os cliques reais que ele pede, compara o modelo antes e depois e guarda o trecho do log que o próprio plugin grava.

Depende da Ponte, do harness de `tests\nativo` (`Local.ps1`, `entrada.ps1`, `QaCommon.cs`) e de uma cópia QA própria. Não roda no CI.

## Arquivos

| Arquivo | Função |
|---|---|
| `TaskCommand.cs` | Comando que a Ponte executa. Modos `estado`, `abrir`, `referencia`, `montar`, `layout`, `enquadrar`, `pixels`, `selecionar`, `limparSelecao`, `lancar` e `retrato`. |
| `compilar.ps1` | Compila uma revisão nova (`-Revisao R2`, `R3`...) na pasta de execução da bancada. |
| `bancada.ps1` | Conduz a bancada: `-Acao preparar`, `referencia`, `montar` e `rodar` (`-Execucoes E01,E02` para escolher). |
| `casos.json` | Casos geométricos e execuções. Comandos e esperas usam chaves neutras. |
| `analisar.py` | Gera o resumo em Markdown a partir dos recibos. |
| `ferramentas-mep.exemplo.json` | Modelo da configuração local. |

Os nomes do plugin de referência (aba da faixa, classes dos comandos, pasta e textos do log, títulos das janelas) ficam em `.local\ensaios-revit\ferramentas-mep.json`, no clone principal, fora do git. A cópia QA, as DLLs e o `pedido.json` ficam em `<execucao>\ferramentas-mep`; recibos, layout e mapa da faixa, em `.local\ensaios-revit\ferramentas-mep`.

## Segurança

- Os modos que alteram a sessão só agem com a cópia QA da bancada ativa e na vista de ensaio. Nada é salvo nem fechado.
- `bancada.ps1` recusa rodar com outro documento aberto; com `-PermitirOutrosSalvos`, aceita outros documentos só se estiverem salvos.
- Os cliques vão pelo `entrada.ps1`, que confere que a janela da frente e a janela sob o cursor são do Revit. Esc nunca vai pelo teclado global: segue por mensagem para a janela da vista. Diálogo padrão do Windows recebe Enter. No fim do prazo, as janelas do plugin de referência recebem WM_CLOSE.
- Durante `rodar`, o mouse e o teclado ficam com a bancada: não use o computador.

## Uso

```powershell
& .\compilar.ps1 -Revisao R1
& .\bancada.ps1 -Acao preparar      # cria a cópia (se faltar) e abre a vista de ensaio
& .\bancada.ps1 -Acao referencia    # mapa chave -> id de comando da faixa
& .\bancada.ps1 -Acao montar        # monta os casos numa cópia ainda sem casos
& .\bancada.ps1 -Acao rodar -Execucoes E01,E21
python -I analisar.py <.local>\ensaios-revit\ferramentas-mep\recibos <saida.md>
```

Execuções com `"explorar": true` não têm passos conhecidos: a bancada posta o comando, espera o fim por 12 s e cancela com Esc. O log mostra o que o comando pediu. Com isso se escrevem os passos e se roda de novo numa cópia nova.
