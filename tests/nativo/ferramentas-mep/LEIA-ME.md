# Bancada das ferramentas MEP

Observa, como caixa-preta, as ferramentas de modelagem MEP de um plugin de referência instalado no Revit 2023, para especificar as ferramentas próprias do Hidro. Não descompila nem lê o código do plugin: posta o comando da faixa, faz os cliques reais que ele pede, compara o modelo antes e depois e guarda o trecho do log que o próprio plugin grava.

Com `-Alvo proprio`, roda as mesmas execuções com as Ferramentas MEP do Hidro, guiada pelas linhas `inicio`, `pedido:` e `fim` do log do Hidro. `analisar.py --comparar` confere cada execução contra o recibo do plugin de referência.

Depende da Ponte, do harness de `tests\nativo` (`Local.ps1`, `entrada.ps1`, `QaCommon.cs`) e de uma cópia QA própria. Não roda no CI.

## Arquivos

| Arquivo | Função |
|---|---|
| `TaskCommand.cs` | Comando que a Ponte executa. Modos `estado`, `abrir`, `referencia`, `montar`, `layout`, `enquadrar`, `pixels`, `selecionar`, `limparSelecao`, `lancar`, `retrato`, `fecharOutros` e `encerrar`. |
| `compilar.ps1` | Compila uma revisão nova (`-Revisao R2`, `R3`...) na pasta de execução da bancada. |
| `bancada.ps1` | Conduz a bancada: `-Acao preparar`, `referencia`, `montar`, `rodar` (`-Execucoes E01,E02` para escolher) e `encerrar`; `-Alvo proprio` troca o plugin observado pelo Hidro. |
| `casos.json` | Casos geométricos e execuções. Comandos e esperas usam chaves neutras. Execuções com `"alvo": "proprio"` só rodam no Hidro. Casos aceitam `paredes` e `fixar` (tubos fixados). |
| `analisar.py` | Gera o resumo em Markdown a partir dos recibos; `--comparar` acrescenta a comparação Hidro × referência. |
| `ferramentas-mep.exemplo.json` | Modelo da configuração local. |

Os nomes do plugin de referência (aba da faixa, classes dos comandos, pasta e textos do log, títulos das janelas) ficam em `.local\ensaios-revit\ferramentas-mep.json`, no clone principal, fora do git. A cópia QA, as DLLs e o `pedido.json` ficam em `<execucao>\ferramentas-mep`; recibos, layout e mapa da faixa, em `.local\ensaios-revit\ferramentas-mep`.

## Segurança

- Os modos que alteram a sessão só agem com a cópia QA da bancada ativa e na vista de ensaio. Nada é salvo nem fechado, exceto em `encerrar`.
- `encerrar` sai do Revit pelo comando Sair, e só com documentos da bancada abertos. Antes, grava os alterados em `<execucao>\ferramentas-mep\descartes`, para a saída não perguntar nada. A cópia QA no disco fica como estava.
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
& .\bancada.ps1 -Acao referencia -Alvo proprio   # mapa da lista Ferramentas MEP do Hidro
& .\bancada.ps1 -Acao rodar -Alvo proprio
python -I analisar.py <.local>\ensaios-revit\ferramentas-mep\recibos <saida.md> --comparar
& .\bancada.ps1 -Acao encerrar      # sai do Revit sem perguntas, guardando as cópias alteradas
```

Execuções com `"explorar": true` não têm passos conhecidos: a bancada posta o comando, espera o fim por 12 s e cancela com Esc. O log mostra o que o comando pediu. Com isso se escrevem os passos e se roda de novo numa cópia nova.

### Cotovelos e extensão

Depois de mapear os comandos de cada alvo, execute E21–E25 no modelo padrão e E50 com `-Modelo esgoto`. O comparador mede a posição da boca ligada em relação ao caso original e o vetor até a ponta livre, com tolerância de 1 mm. Ele confere também o comprimento e o DN de cada tubo novo, inclusive quando um tê dá origem a duas extensões.

E67 e E70 partem de tubos idênticos com ambas as pontas livres. Os cliques perto de extremos opostos devem produzir saídas para lados opostos. E68 exercita a esquerda numa prumada com uma única boca livre. E69 pede um cotovelo para cima numa prumada cuja ponta já está voltada para cima e permite conferir a recusa e a integridade do modelo. Rode cada alvo numa cópia QA com o caso no estado inicial.

### Tê, Aparar ramal e Alinhar ramal

No modelo padrão, execute E10–E15 e E30–E32. No modelo de esgoto, execute E40–E46. Use `-Alvo proprio` para acionar os comandos do Hidro. Cada caso informa os dois pontos de seleção na ordem principal e ramal. No Aparar, os pontos indicam quais lados devem permanecer. Para o E41, verifique o ângulo de 45° e a ligação dos três tubos. O recibo do ASCENT registra uma recusa nesse caso.

### Tê em principal com tomada etiquetada

Em uma cópia do projeto, prepare uma principal reta Standard DN 100 com 3.000 mm e uma tomada física ligada a um tubo lateral DN 50. Coloque uma etiqueta de conexão na tomada, preencha marca e comentário e salve uma seleção contendo a tomada e outra peça. Registre os IDs, a posição da etiqueta, seus hospedeiros, os membros da seleção e as ligações físicas.

Insira o Tê a 1.500 mm do início. Repita em cópias com a tomada a 600 mm e a 2.400 mm. Nos dois casos o Tê deve ligar os três tubos e a tomada deve continuar na mesma posição, ligada à metade correta e ao tubo lateral. Confira a etiqueta original, todos os membros da seleção, a marca e o comentário após a confirmação do comando. No caso de 600 mm, salve, feche e reabra o RVT e repita a conferência.

Registre `tipoId`, `sistemaTipoId` e `redeId` da principal antes do corte. Confira os três IDs nas duas metades após o comando e após a reabertura. Em `PipingSystem.PipingNetwork`, a rede original deve conter as duas metades. Se a principal tem isolamento, confira o tipo e a espessura em cada metade.

Com a tomada exatamente a 1.500 mm, o comando deve recusar o corte e manter o modelo íntegro. Com uma tomada etiquetada em cada metade, confira ambas as etiquetas e a seleção completa depois da montagem ou da recusa. Repita no tipo PVC Esgoto Série Normal quando disponível.

### Traçar Ramal entre redes do mesmo tipo

Em uma cópia, escolha um tubo de esgoto com ponta livre e registre seu ID, seu `PipeType.Id`, o tipo de sistema e o `MEPSystem.Id`. Trace dois trechos com uma mudança de direção. Repita em três situações: término livre, partida de uma rede existente até um tubo isolado de outra rede e partida do tubo isolado até a rede existente. Nos dois últimos casos, as redes devem ter IDs diferentes e o mesmo tipo de sistema.

Após confirmar o traçado, confira o tubo escolhido e cada trecho novo. Todos devem conservar os três IDs de referência. Quando houver destino, confira a ligação física, a participação do componente de destino na rede original da partida e as ligações dos vizinhos preexistentes. Caso haja um componente fisicamente separado na rede de destino, confira que ele preservou a rede que tinha antes do comando.
