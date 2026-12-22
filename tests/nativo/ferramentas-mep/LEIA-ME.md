# Bancada das ferramentas MEP

Observa, como caixa-preta, as ferramentas de modelagem MEP de um plugin de referência instalado no Revit 2023, para especificar as ferramentas próprias do Hidro. Não descompila nem lê o código do plugin: posta o comando da faixa, faz os cliques reais que ele pede, compara o modelo antes e depois e guarda o trecho do log que o próprio plugin grava.

Com `-Alvo proprio`, roda as mesmas execuções com as Ferramentas MEP do Hidro, guiada pelas linhas `inicio`, `pedido:` e `fim` do log do Hidro. `analisar.py --comparar` confere cada execução contra o recibo do plugin de referência.

Depende da Ponte, do harness de `tests\nativo` (`Local.ps1`, `entrada.ps1`, `QaCommon.cs`) e de uma cópia QA própria. Não roda no CI.

## Arquivos

| Arquivo | Função |
|---|---|
| `TaskCommand.cs` | Comando que a Ponte executa. Modos `estado`, `abrir`, `referencia`, `montar`, `layout`, `enquadrar`, `pixels`, `selecionar`, `limparSelecao`, `lancar`, `retrato`, `fecharOutros`, `descartar` e `encerrar`. |
| `compilar.ps1` | Compila uma revisão nova (`-Revisao R2`, `R3`...) na pasta de execução da bancada. |
| `bancada.ps1` | Conduz a bancada: `-Acao preparar`, `referencia`, `montar`, `rodar` (`-Execucoes E01,E02` para escolher), `descartar` e `encerrar`; `-Alvo proprio` troca o plugin observado pelo Hidro; `-PorMensagem` manda os cliques por mensagem. |
| `casos.json` | Casos geométricos e execuções. Comandos e esperas usam chaves neutras. Execuções com `"alvo": "proprio"` só rodam no Hidro. Casos aceitam `paredes`, `fixar` (tubos fixados) e ligações `cotovelo` e `te`. |
| `analisar.py` | Gera o resumo em Markdown a partir dos recibos; `--comparar` acrescenta a comparação Hidro × referência. |
| `ferramentas-mep.exemplo.json` | Modelo da configuração local. |

Os nomes do plugin de referência (aba da faixa, classes dos comandos, pasta e textos do log, títulos das janelas) ficam em `.local\ensaios-revit\ferramentas-mep.json`, no clone principal, fora do git. A cópia QA, as DLLs e o `pedido.json` ficam em `<execucao>\ferramentas-mep`; recibos, layout e mapa da faixa, em `.local\ensaios-revit\ferramentas-mep`.

## Segurança

- Os modos que alteram a sessão só agem com a cópia QA da bancada ativa e na vista de ensaio. Nada é salvo nem fechado, exceto em `fecharOutros`, `descartar` e `encerrar`, e nos descartes já gravados, que o `preparar` fecha para liberar memória. O `fecharOutros` fecha os documentos de fora da bancada e, antes, grava os alterados numa cópia nova ao lado do original.
- `encerrar` sai do Revit pelo comando Sair, e só com documentos da bancada abertos. Antes, grava os alterados em `<execucao>\ferramentas-mep\descartes`, para a saída não perguntar nada. A cópia QA no disco fica como estava.
- `descartar` faz a mesma gravação sem sair do Revit: o documento alterado passa a ser o arquivo de `descartes` e o próximo `preparar` abre a cópia QA de novo, sem casos.
- `bancada.ps1` recusa rodar com outro documento aberto; com `-PermitirOutrosSalvos`, aceita outros documentos só se estiverem salvos.
- Os cliques vão pelo `entrada.ps1`, que confere que a janela da frente e a janela sob o cursor são do Revit. Esc nunca vai pelo teclado global: segue por mensagem para a janela da vista. Diálogo padrão do Windows recebe por mensagem Enter ou, quando a execução tem `janela`, o clique no botão com esse texto, como `"Cancelar"` ou `"Desconectar"` (Esc, se não houver esse botão). As janelas do próprio plugin que sobram recebem WM_CLOSE 3 s depois do último passo ou no fim do prazo.
- Durante `rodar`, o mouse e o teclado ficam com a bancada: não use o computador.
- Com `-PorMensagem`, os cliques vão por mensagem só para a janela da vista do Revit, sem mover o cursor nem trocar a janela da frente. Serve com a tela bloqueada, quando o `entrada.ps1` aborta por não achar o Revit na frente. O `meta.json` grava `entrada`: `real` ou `mensagem`.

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
& .\bancada.ps1 -Acao descartar     # guarda as cópias alteradas e fica no Revit; preparar reabre a cópia sem casos
& .\bancada.ps1 -Acao encerrar      # sai do Revit sem perguntas, guardando as cópias alteradas
```

Execuções com `"explorar": true` não têm passos conhecidos: a bancada posta o comando, espera o fim por 15 s e cancela com Esc. O log mostra o que o comando pediu. Com isso se escrevem os passos e se roda de novo numa cópia nova.

### Cotovelos e extensão

Depois de mapear os comandos de cada alvo, execute E21–E25 no modelo padrão e E50 com `-Modelo esgoto`. O comparador mede a posição da boca ligada em relação ao caso original e o vetor até a ponta livre, com tolerância de 1 mm. Ele confere também o comprimento e o DN de cada tubo novo, inclusive quando um tê dá origem a duas extensões.

E67 e E70 partem de tubos idênticos com ambas as pontas livres. Os cliques perto de extremos opostos devem produzir saídas para lados opostos. E68 exercita a esquerda numa prumada com uma única boca livre. E69 pede um cotovelo para cima numa prumada cuja ponta já está voltada para cima e permite conferir a recusa e a integridade do modelo. Rode cada alvo numa cópia QA com o caso no estado inicial.

### Tê, Aparar ramal e Alinhar ramal

No modelo padrão, execute E10–E15, E30–E32 e E95. No modelo de esgoto, execute E40–E46. Use `-Alvo proprio` para acionar os comandos do Hidro. Cada caso informa os dois pontos de seleção na ordem principal e ramal. No Aparar, os pontos indicam quais lados devem permanecer. Para o E41, verifique o ângulo de 45° e a ligação dos três tubos. O recibo da referência registra uma recusa nesse caso. O E95 repete o E10 com o ramal criado antes do principal, para a rede do ramal ser a mais antiga. Compile antes a DLL R11 (`./compilar.ps1 -Revisao R11`), que grava o `redeId`, e confira a rede dos dois tubos antes do comando e a das duas metades e do ramal depois, como na seção Ponta ligada, giro, ângulo, diálogo do Revit e rede.

### Tê em principal com tomada etiquetada

Em uma cópia do projeto, prepare uma principal reta Standard DN 100 com 3.000 mm e uma tomada física ligada a um tubo lateral DN 50. Coloque uma etiqueta de conexão na tomada, preencha marca e comentário e salve uma seleção contendo a tomada e outra peça. Registre os IDs, a posição da etiqueta, seus hospedeiros, os membros da seleção e as ligações físicas.

Insira o Tê a 1.500 mm do início. Repita em cópias com a tomada a 600 mm e a 2.400 mm. Nos dois casos o Tê deve ligar os três tubos e a tomada deve continuar na mesma posição, ligada à metade correta e ao tubo lateral. Confira a etiqueta original, todos os membros da seleção, a marca e o comentário após a confirmação do comando. No caso de 600 mm, salve, feche e reabra o RVT e repita a conferência.

Registre `tipoId`, `sistemaTipoId` e `redeId` da principal antes do corte. Após o comando e após a reabertura, confira `tipoId` e `sistemaTipoId` nas duas metades; o `redeId` deve ser o mesmo nas duas metades e no ramal: o original ou, na fusão com o mesmo tipo de sistema, o do ramal. Em `PipingSystem.PipingNetwork`, essa rede deve conter as duas metades. Se a principal tem isolamento, confira o tipo e a espessura em cada metade.

Com a tomada exatamente a 1.500 mm, o comando deve recusar o corte e manter o modelo íntegro. Com uma tomada etiquetada em cada metade, confira ambas as etiquetas e a seleção completa depois da montagem ou da recusa. Repita no tipo PVC Esgoto Série Normal quando disponível.

### Traçar Ramal entre redes do mesmo tipo

Em uma cópia, escolha um tubo de esgoto com ponta livre e registre seu ID, seu `PipeType.Id`, o tipo de sistema e o `MEPSystem.Id`. Trace dois trechos com uma mudança de direção. Repita em três situações: término livre, partida de uma rede existente até um tubo isolado de outra rede e partida do tubo isolado até a rede existente. Nos dois últimos casos, as redes devem ter IDs diferentes e o mesmo tipo de sistema.

Após confirmar o traçado, confira o tubo escolhido e cada trecho novo. Todos devem conservar os três IDs de referência. Quando houver destino, confira a ligação física, a participação do componente de destino na rede original da partida e as ligações dos vizinhos preexistentes. Caso haja um componente fisicamente separado na rede de destino, confira que ele preservou a rede que tinha antes do comando.

### Ponta ligada, giro, ângulo, diálogo do Revit e rede

Antes, compile uma revisão nova da DLL, porque as revisões até a R9 não gravam `redeId`.

- E80–E85: ramal com a ponta distante ligada a um joelho e a um tubo seguinte (papéis `joelho` e `seguinte`). O E80 é o controle no plano. No E81 (Aparar), no E82 (Alinhar ramal) e no E83 (Tê), o ramal fica 8 mm acima do principal. No E84 (Aparar) e no E85 (Tê), o ramal cruza o principal e a ponta ligada fica do lado não clicado. O comparador mede quanto o joelho e o tubo seguinte andaram. O E121 (Aparar), o E122 (Alinhar ramal) e o E123 (Tê) repetem o E81, o E82 e o E83 no modelo de esgoto, com as peças de PVC do projeto. O E124 (Tê com declividade) e o E125 (Alinhar ramal com declividade) têm o principal a 1%, como o E72.
- E71 e E74: o ramal do E81 com a ponta perto do principal também ligada, a um joelho e a um tubo anterior (papéis `joelho2` e `anterior`), no Aparar e no Alinhar ramal. Os dois alvos recusam os dois casos, e o modelo fica inalterado.
- E72 e E73: Aparar com declividade, como o E31 (principal a 1%, ramal nivelado), com a ponta distante ligada a joelho e tubo seguinte. No E72, o ramal começa na ponta perto do principal; no E73, na ponta ligada, e o clique cai no mesmo ponto. O ramal precisa girar 0,57° para tomar a declividade do principal, e a cota da ponta ligada já é a certa: medem se ela fica no lugar e o que acontece com o joelho. Em 22/12, no E72 ela desceu 0,6 mm nos dois alvos; no E73, a referência desceu o joelho 29 mm e inverteu o caimento, e o Hidro repetiu o resultado do E72.
- E75: o E81 com o tubo seguinte fixado. Mede o que cada alvo faz quando a peça que acompanharia o ramal não pode andar. Em 22/12, a referência deixou um cotovelo 8 mm acima do eixo do principal, com uma redução no meio; o Hidro desfez tudo e avisou.
- E77 e E78: ramal fora de 90°, com a ponta distante ligada: a 85° no Aparar e a 75° no Tê, fora da tolerância de 10° do modelo padrão. No Aparar, a referência não gira o ramal e monta o cotovelo a 85°. No Tê, ela recusa pelo ângulo; o Hidro recusa porque o giro da peça ligada passaria da tolerância.
- E97 a E100 e, no modelo de esgoto, E102 a E104: Aparar com o ramal fora de 90°. No padrão, a 85° (E97) e a 60° (E99) com as pontas livres, a 60° com a ponta distante ligada (E98) e a 60° com declividade (E100); no esgoto, a 45°, a 88° e a 60°. O cotovelo deve tomar o ângulo do ramal, sem giro. O E114, a 60° no padrão, e o E115, a 45° no esgoto, mantêm a parte do principal que fecha a curva: o Revit não monta o cotovelo, e os dois alvos recusam. O E101 é o Alinhar ramal a 60°, 200 mm acima.
- E105 a E109, E111, E116 e, no modelo de esgoto, E110: Tê com o ramal dentro da tolerância, a 85° (88° no esgoto). O ramal deve ser endireitado até 90° em torno da ponta ligada (E106) ou, com as duas livres, da mais perto do principal, com o clique perto dela (E105), perto da outra (E107) ou na própria ponta da outra (E116) e com o ramal desenhado ao contrário (E109). No E108, o ramal cruza o principal e o clique cai na parte maior, mas mais perto da ponta da outra parte: a referência mantém essa ponta; o Hidro, a parte clicada. O E111 é o Tê com declividade.
- E86, E87 e E76: Alinhar 3D com o móvel perpendicular ao fixo e as pontas livres, o mesmo com a ponta distante ligada e, no E76, o fixo a 1% com o móvel plano. Medem o giro do móvel antes da translação.
- E88–E91 e E96: Conectar com as bocas a 8°, 12°, 17° e 20° de opostas; o E96, a 12°, no modelo de esgoto. A referência filtra os pares pelo produto escalar −0,95, cerca de 18,19°. Em 22/12, ela ligou a 8°, 12° e 17° sem girar o móvel, sem recusa do Revit, e recusou a 20°. A tolerância do conector é 10° no modelo padrão e 5° no de esgoto.
- E79: o E89 com o móvel em DN 75. O Hidro recusa antes de mover, porque a redução é uma peça reta; a referência ligou as bocas de DN diferente direto, sem redução. Nas rodadas do Hidro, o bloco abaixo junta o E62: com as bocas alinhadas, a redução continua entrando.
- E87, E92 e E94: Alinhar 3D, Conectar e alinhar e a cadeia com pré-seleção, com o móvel ligado a joelho e tubo seguinte, como nos casos em que o Revit abriu o diálogo dele no uso real. Com `"janela": "Cancelar"`, a bancada aciona por mensagem o botão Cancelar do diálogo, como no uso real, ou manda Esc se não houver esse botão; o `meta.json` grava a ação usada (o texto do botão ou `esc`). O E93 repete o E92 com o botão Desconectar: a ligação nova fica e o joelho se solta do móvel. O Enter nesse diálogo aciona o Cancelar. O comparador acusa `dialogos do Revit: referencia N, proprio M` quando o número de diálogos do Revit muda entre os alvos.
- E112 e E113, só no Hidro e no modelo de esgoto: Junção ortogonal a 45° com o coletor criado antes do ramal e, no E113, o ramal criado antes, para a rede dele ser a mais antiga. No E113, a montagem deve ficar e as duas metades do coletor devem acabar na mesma rede.
- E95: Tê com o ramal criado antes do principal, para a rede do ramal ser a mais antiga; o E10, com o principal criado antes, é o controle. O comparador tira os sistemas de tubulação das peças criadas e mostra ao lado o número de sistemas novos de cada alvo, quando ele muda: o Tê da referência costuma deixar um sistema extra.

Rode E87, E92, E93 e E94 por último, cada um numa chamada `-Execucoes` própria: a bancada segue a ordem do `casos.json`, não a da lista, e um diálogo que não fecha interrompe a chamada.

```powershell
$alvo = 'referencia'                            # 'proprio' nas rodadas do Hidro
$ex = 'E10,E71,E72,E73,E74,E75,E76,E77,E78,E79,E80,E81,E82,E83,E84,E85,E86,E88,E89,E90,E91,E95,E97,E98,E99,E100,E101,E105,E106,E107,E108,E109,E111,E114,E116,E124,E125'
if ($alvo -eq 'proprio') { $ex += ',E62' }        # só existe para o Hidro
& .\bancada.ps1 -Acao estado
& .\bancada.ps1 -Acao preparar -Modelo esgoto
& .\bancada.ps1 -Acao referencia -Alvo $alvo
& .\bancada.ps1 -Acao montar -Modelo esgoto
& .\bancada.ps1 -Acao rodar -Alvo $alvo -Modelo esgoto -Execucoes E96,E102,E103,E104,E110,E115,E121,E122,E123    # no Hidro, mais E112,E113
& .\bancada.ps1 -Acao preparar
& .\bancada.ps1 -Acao montar
& .\bancada.ps1 -Acao rodar -Alvo $alvo -Execucoes $ex
& .\bancada.ps1 -Acao rodar -Alvo $alvo -Execucoes E87
& .\bancada.ps1 -Acao rodar -Alvo $alvo -Execucoes E92
& .\bancada.ps1 -Acao rodar -Alvo $alvo -Execucoes E93
& .\bancada.ps1 -Acao rodar -Alvo $alvo -Execucoes E94
& .\bancada.ps1 -Acao descartar                  # na última sessão, encerrar
```

Rode o bloco três vezes, com as cópias QA sem casos no começo de cada uma (o `preparar` só cria a cópia que falta; se a da pasta já tiver casos salvos, mova-a antes): referência; Hidro antes, com o pacote atual e `$alvo = 'proprio'`; Hidro depois, com o pacote dos ajustes e `$alvo = 'proprio'`. Com `descartar` no fim de cada rodada, as três cabem na mesma sessão do Revit: o Loader lê o `current.txt` a cada clique, então o pacote dos ajustes pode ser instalado com o Revit aberto, desde que a versão do assembly seja outra. Confira no log do Hidro a versão de cada rodada. Gere o `<antes.md>` assim que terminar a rodada do Hidro antes, porque o `analisar.py` usa o recibo mais recente de cada execução e alvo:

```powershell
python -I analisar.py <.local>\ensaios-revit\ferramentas-mep\recibos <antes.md> --comparar    # depois da rodada do Hidro antes
python -I analisar.py <.local>\ensaios-revit\ferramentas-mep\recibos <depois.md> --comparar   # depois da rodada do Hidro depois
```

Depois de cada rodada, confira no journal o botão registrado em `Dialog_Revit_DocWarnDialog`. Com o clique no Cancelar, deve aparecer `Cancelar, IDABORT`, como no uso real; no E93, `Desconectar, IDRETRY`; com Esc, anote o botão registrado.

```powershell
$j = Get-ChildItem "$env:LOCALAPPDATA\Autodesk\Revit\Autodesk Revit 2023\Journals" -Filter 'journal.*.txt' | Sort-Object LastWriteTime | Select-Object -Last 1
Select-String -LiteralPath $j.FullName -Pattern 'Dialog_Revit_DocWarnDialog' -Context 0,1
```

A troca de rede aparece em "Alterados", no resumo de cada recibo (`redeId a -> b`); a rede da metade nova do Tê aparece em "Criados" (`rede N`). O comando abaixo fica só para o estado de antes: no `antes.json`, o `redeId` do ramal deve ser menor que o do principal no E95 e maior no E10.

```powershell
python -I -c "import json,sys; [print(e.get('papel'), e['redeId']) for e in json.load(open(sys.argv[1], encoding='utf-8-sig'))['retrato']['elementos'] if 'redeId' in e]" <recibos>\E95-<data>\antes.json
```
