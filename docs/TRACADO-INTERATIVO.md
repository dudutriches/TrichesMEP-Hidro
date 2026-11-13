# Traçado interativo

Estado desta revisão: branch `feat/tracado-robustez`, pacote r33 instalado, assembly `0.2.0.2543`. Implementação, testes offline e aceitação nativa dos cenários listados abaixo em 13/11/2026. A revisão anterior (R04, branch `feat/tracado-interativo`) segue registrada no fim deste arquivo.

## Uso

1. Abra uma planta de piso e clique em **TrichesMEP Hidro > Traçar Ramal**.
2. Selecione perto da ponta livre de um tubo sanitário. A janela de declividade abre com a sugestão para o DN da ponta (2% até DN 75, 1% a partir de DN 100) e aceita vírgula ou ponto.
3. Mova o cursor na planta. A prévia mostra o tubo em faixa na cor do sistema e, em cada desvio, a curva que o tipo de tubo realmente cria. As rotas não escolhidas aparecem em tracejado. Nada é criado.
4. Um cartão acompanha o cursor com a rota (posição na lista e nome), comprimento, declividade, queda e DN. A faixa no topo da planta mostra os atalhos válidos no momento.
5. **Espaço** ou **Alternar rota** percorre as alternativas.
6. Perto da ponta livre de outro tubo, o ramal se prende a ela: um anel marca a ponta e o cartão diz em qual tubo. Só ficam as rotas que chegam alinhadas à ponta.
7. **Clique** fixa o destino (a ponta capturada, quando houver). **Botão direito** fixa o ponto do clique sem prender em ponta. **Ajustar destino** retoma a prévia móvel.
8. **Enter** ou **Confirmar** cria o ramal e encerra. **Confirmar e continuar** cria o ramal e usa a ponta final real como origem seguinte; não se aplica quando o ramal foi ligado a uma ponta.
9. **Esc/Encerrar** retira a prévia. Os trechos confirmados permanecem; cada confirmação é um passo de Desfazer no Revit.

Roda e botão central mantêm a navegação. O clique no modelo nunca cria tubos.

## Rotas e precisão

Quando alinhado até 25 mm do eixo, o destino é projetado sobre a reta. Fora dessa faixa, as opções são desvio a 45° no final, no início ou central. Todas chegam ao mesmo ponto, com o DN da origem e a declividade informada. Quando nenhuma rota cabe, o cartão e a barra dizem o motivo com a medida: destino atrás da saída, trecho reto curto, desvio lateral pequeno demais para a diagonal ou falta de avanço antes do desvio.

A posição do cursor fica congelada em coordenadas do modelo ao clicar. Se pan, zoom, rotação ou tamanho da vista mudarem entre a prévia e o processamento do clique, a fixação é recusada para evitar um destino diferente do indicado.

A curva da prévia é lida de uma montagem de ensaio feita e revertida ao abrir a sessão, com as preferências de roteamento do tipo de tubo da origem. Se o ensaio falhar, o motivo fica visível durante a sessão e a prévia usa a curva nominal.

## Captura de ponta livre

A captura é só visual: escolhe a ponta livre mais próxima do cursor (12 px lógicos ou um diâmetro, o que for maior) entre os tubos retos visíveis na planta e valida, nesta ordem, sistema, DN, posição, direção, cota e inclinação. Incompatibilidade vira recusa com o motivo; DN, declividade e cota nunca são alterados para encaixar.

| Situação | Resposta |
|---|---|
| Outro sistema de tubulação | Recusa |
| DN diferente | Recusa com os dois diâmetros; o traçado não insere redução |
| Ponta a menos de 25 mm do eixo, mas fora dele | Recusa com o afastamento |
| Ponta virada para outro lado | Recusa; a ponta precisa estar de frente para a chegada, em linha com a saída ou a 45° dela |
| Cota diferente da que a declividade produz | Recusa com a diferença e a declividade que chegaria na ponta |
| Inclinação da ponta diferente, além da tolerância da luva | Recusa com as duas inclinações |
| Inclinação diferente dentro da tolerância | Liga, com aviso antes de confirmar: a luva acompanha a ponta e o último tubo se ajusta em menos de 0,5 mm |

A ligação física pertence à montagem: luva entre o último tubo e a ponta, conferência dos conectores reais antes e depois do commit (reobtidos por IDs) e reversão da montagem inteira em qualquer divergência. A ligação só é declarada depois dessa conferência.

A luva do Revit só une tubos quase alinhados. Medido no Revit 2023 com o tipo Standard, DN 100: une a 0,80° e recusa a 0,92°. O limite adotado é 0,81° e vale também para a ponta de origem: uma ponta que sobe no sentido do ramal, ou plana com declividade de 1,6% ou mais, é recusada ao abrir a sessão, com as duas inclinações na mensagem.

## Limites

- A origem é uma ponta livre, circular e aproximadamente horizontal de tubo sanitário reto, alinhada com a declividade pedida dentro da tolerância da luva.
- O destino capturável é só ponta livre de tubo reto. Não conecta aparelhos, junções em tubo existente, reduções ou ventilação; não verifica colisões.
- Mudar de documento ou de vista, fechar o documento ou editar o modelo encerra a sessão com aviso. A confirmação revalida a origem, o destino e a conectividade física.
- Uma falha de montagem reverte toda aquela montagem. A continuação usa IDs reobtidos após commit, não conectores antigos.
- O hook de entrada pertence à thread e à janela da vista e não chama a API do Revit. O timer só solicita contexto da API; desenho e transações ficam fora do callback de entrada. Cartão e faixa não recebem foco nem clique.
- O cartão fica acima e à direita do cursor e não inverte de lado junto das bordas da planta.

## Evidência

Verificações offline: build Release sem erros nem avisos; 329 testes Core, 48 Loader e 87 da interface aprovados. Cobrem rota, projeção em planta girada, congelamento de câmera, política de teclas e botões, escoamento de tecla mantida, contorno da faixa e das curvas, captura e recusas, textos do cartão e da faixa, motivo sem rota e alinhamento da origem.

Testes de matemática e estado não provam DPI, captura de cursor, famílias de conexão, Undo/Redo nem interação dentro do Revit. Essas provas são nativas e estão na seção seguinte.

## Aceitação nativa r20 a r33

Os ensaios usaram a cópia própria de QA no Revit 2023, a 200% de escala (192 DPI). O [resumo de evidência](testes/tracado-robustez-r33-20261113.json) lista 27 cenários com os nomes e SHA-256 de 336 recibos locais; os recibos completos ficam fora do repositório. "Entrada real" é mouse e teclado enviados ao Windows; "pela API" são os mesmos métodos da sessão chamados por um harness, sem entrada real. Modelo "idêntico" significa hash igual dos IDs de todos os elementos e da rede canônica de tubos.

| Cenário | Critério | Resultado | Prova |
|---|---|---|---|
| Enter mantido | A repetição da tecla que confirmou não chega ao Revit nem reabre a ferramenta. | Defeito demonstrado na R04, corrigido na r20 | Entrada real |
| Cliques rápidos | Clique triplo fixa uma vez; duplo em "Confirmar e continuar" monta uma vez. | Aprovado, r20 | Entrada real |
| Esc logo após "Confirmar e continuar" | O trecho confirmado fica, só a prévia sai, a sessão encerra. | Dois defeitos corrigidos; aprovado na r24 com o foco na barra e na vista | Pela API; Esc por mensagem na fila da thread |
| Pan com botão central | A sessão sobrevive; depois do pan o clique fixa o ponto do modelo indicado. | Aprovado, r24 | Entrada real |
| Zoom durante o clique | Roda e clique com 0 a 14 ms, nas duas ordens: fixação recusada, nenhum destino trocado. | Aprovado, r24 | Entrada real |
| Foco na barra | A prévia segue o cursor e o clique na planta fixa. | Defeito corrigido; aprovado na r21 | Entrada real |
| Foco em outro painel do Revit | Com o foco no Navegador, a prévia segue o cursor, Espaço alterna, o primeiro clique fixa e nada fica desenhado ao encerrar. | Defeito demonstrado na r25/r26 (a planta não repintava), corrigido na r27 | Entrada real |
| Campo de Propriedades em edição | A sessão pausa sem tomar foco nem teclas e retoma depois. | Aprovado, r27 | Entrada real |
| Outro aplicativo na frente | O destino não muda; ao voltar, a prévia retoma. | Aprovado, r27 | Entrada real |
| Diálogo nativo durante a sessão | O lembrete de salvamento do Revit abriu duas vezes; cancelado sem salvar, a sessão continuou. | Aprovado, r27 e r32 | Entrada real |
| Troca de vista | Encerra com aviso; prévia, entrada e eventos liberados; modelo idêntico. | Aprovado, r27 | Pela API |
| Edição externa do modelo | Encerra com aviso; só os elementos da edição externa entram no modelo. | Aprovado, r27 | Pela API |
| Troca de documento | Encerra com aviso; a sessão encerrada não reage ao voltar. | Aprovado, r27 | Pela API |
| Fechamento do documento | Encerra sem diálogo e sem erro no log; o Revit segue aberto. | Aprovado, r29 | Comando nativo Fechar numa segunda cópia de QA |
| Curva real por tipo de tubo | A prévia desenha a curva do tipo de tubo; o ensaio deixa o modelo idêntico. | Aprovado em dois tipos, r24; comparação visual | Pela API e tela |
| Captura de ponta compatível | O destino vira a ponta; só rotas alinhadas. | Aprovado, r28 | Entrada real |
| Recusas | Outro sistema, DN, cota e direção: sem rota, motivo na tela, modelo idêntico. | Aprovado, r28 | Entrada real |
| Botão direito | Fixa o ponto do clique sem prender; o esquerdo prende. | Aprovado, r28 | Entrada real |
| Ligação paralela, em linha e a 45° | Todas as portas novas ligadas; as duas pontas deixam de estar livres. | Aprovado, r28 | Entrada real |
| Desfazer e refazer a ligação | Um Ctrl+Z restaura IDs e rede exatos; Ctrl+Y devolve o estado ligado. | Aprovado, r28 | Entrada real |
| Falha com reversão | Ponta em tubo curto demais para a luva: montagem revertida, modelo idêntico, motivo na tela. | Aprovado, r28 | Entrada real |
| Inclinação diferente | Ramal a 1% em ponta plana liga com ajuste de 0,26 mm, avisado antes de confirmar. | Aprovado, r29 e r32 | Entrada real |
| Tolerância da luva | Une a 1%, 1,2% e 1,4%; falha a 1,6%, 1,8% e 2% em ponta plana. | Medido, r32 | Pela API |
| Origem desalinhada | A sessão não abre; a mensagem traz as duas inclinações. | Aprovado, r33 | Pela API |
| Cartão, faixa e alternativas | Cartão segue o cursor em três estados; o clique atravessa o cartão; faixa muda com o estado; alternativas tracejadas. | Aprovado, r30 a r33 | Entrada real |
| Comando pela faixa | Botão instalado, escolha da ponta, declividade sugerida e "1.5" com ponto. | Aprovado, r32 | Entrada real |

### Limites desta aceitação

- Só a escala de 200% foi ensaiada. Cartão e faixa não foram vistos a 100% e 150% nem em segundo monitor.
- O limite exato da luva fica entre 0,80° e 0,92°; foi medido com um tipo de tubo e um DN.
- A coincidência entre o contorno da curva na prévia e a peça criada foi conferida na tela, não medida.
- Os cenários "pela API" não passam pelo mouse e teclado reais; os de entrada real não cobrem toda combinação de tempo.
- Com uma sessão aberta numa versão antiga do pacote, instalar outra versão e clicar no botão abre uma segunda sessão; a antiga encerra com aviso na primeira alteração do modelo.
- Nenhum documento foi salvo. A cópia de QA ficou aberta e modificada, com 22.303 elementos e 542 tubos, incluindo os tubos de ensaio e as ligações confirmadas.

## Aceitação nativa R04

Os ensaios usaram cópia própria de QA no Revit 2023. O [resumo de evidência](testes/tracado-interativo-r04-20261113.json) registra resultados e hashes dos recibos locais; os recibos completos ficam fora do repositório por conterem inventários e caminhos de produção. A tabela separa observação visual, diagnóstico da sessão e montagem pela API.

| Cenário | Critério de aceitação | Resultado | Evidência |
|---|---|---|---|
| Entrada pelo ribbon instalado | O botão abre a seleção de origem e os parâmetros; iniciar mostra a prévia na vista. | Aprovado | Observação CUA do botão instalado, seleção `892401:1` e declividade 1%. `ribbon-live`: rota reta de 4.341,300 mm e frame atual desenhado. |
| Prévia e movimento | O eixo e a largura acompanham o cursor; mover ou fixar não cria elementos. A confirmação exige o quadro atual efetivamente desenhado. | Prévia, fixação e confirmação aprovadas no ambiente ensaiado | Observação CUA do movimento; `fixed-final`, `adjusted-central`, `before-continue` e `before-enter` com frame atual desenhado. Mover e fixar preservaram os IDs e a rede. |
| Alternativas | Quando há espaço, final/início/central são distintas, chegam ao mesmo destino e mantêm DN e declividade; alinhamento oferece a reta. Montagens de até três tubos e dois cotovelos ficam fisicamente conectadas. | Aprovado via API; alternância e reta observadas na UI | `native-mount-r2`: três alternativas, DN 100, 1%, erro final 0 mm. Espaço percorreu 1/3, 2/3 e 3/3; a continuação UI ofereceu reta 1/1. |
| Ajustar destino | Após fixar, o cursor não altera o destino. Ajustar retoma a prévia móvel e exige nova fixação antes de confirmar. | Aprovado | `fixed-final`: fixado e confirmação habilitada. `adjusted-central`: novo destino, móvel, frame desenhado e confirmação desabilitada. |
| Confirmar e continuar | Uma ação cria uma montagem; repetição não duplica. A continuação parte da ponta final livre reobtida por ID e exige outro destino. Cada montagem tem um passo de Desfazer. | Confirmação, continuação e Undo/Redo aprovados; repetição mantida pendente | `after-continue`: uma montagem, sessão móvel e origem `892390:1`. `after-enter`: duas montagens, sessão encerrada. Undo restaurou exatamente IDs/rede da primeira montagem; Redo, da segunda. |
| Esc e encerramento | Antes de confirmar, contagem e IDs dos elementos permanecem iguais. Encerrar mantém montagens existentes e remove desenho, barra e entrada. | Aprovado antes de confirmar e em nova sessão com montagens existentes | `after-esc`: nenhuma alteração. `final`: sessão, prévia e entrada encerradas; IDs e rede exatamente iguais ao Redo, preservando duas montagens. Esc após montar na mesma sessão de continuação não foi ensaiado diretamente. |
| Pan, zoom e foco | Roda e botão central navegam. A posição fixada permanece em coordenadas do modelo; mudança de enquadramento durante o clique recusa a fixação. Entrada fora da vista continua nativa. | Zoom observado; demais critérios pendentes | Observação CUA de zoom e prévia na vista. Ainda faltam pan, troca de foco e corrida entre clique e mudança de câmera. |
| Falha e rollback | Uma montagem provocada a falhar não deixa tubos/conexões parciais nem altera a origem. A falha é informada; dados e documentos originais permanecem preservados. | Aprovado para ausência de cotovelo via API | `native-mount-r2`: tipo privado sem regra de cotovelo; falha capturada e origem/conectores/inventário restaurados. Não cobre todos os pontos possíveis de falha. |

### Registro da execução

Os cinco casos de montagem passaram. A primeira execução do harness havia reprovado a comparação de rede pela ordem de enumeração de portas/referências. A revisão R2 ordenou tubos, extremidades, portas e referências, sem relaxar a igualdade dos IDs ou números; todos os casos tiveram rede e inventário exatamente restaurados após rollback.

Os snapshots UI foram comparados offline com a mesma normalização de ordem. `live-01` capturou um cursor sem rota válida e sem frame; não é usado como prova visual da prévia. `fixed-final` e `adjusted-central` registraram `currentEqualsDrawnReference=true`. A prova de movimento e zoom vem da observação visual CUA durante a execução.

Na confirmação UI, a rota a 45° criou os tubos `892387` e `892390`; a continuação reta criou `892401`. Os erros da ponta final foram 0 mm e `1,875 × 10⁻¹² mm`; o maior afastamento dos eixos planejados foi `7,95 × 10⁻¹² mm`. Os três tubos mantiveram DN 100 e declividade de 1%. As referências conectadas dos tubos formaram a sequência esperada de união/cotovelo; a geometria e o DN das portas dos acessórios não constam desses snapshots UI e foram verificados separadamente no harness de montagem.

Somente a ponta escolhida da origem foi ajustada para a união em cada montagem. A ponta oposta e os demais tubos existentes ficaram exatamente iguais. Fixar o segundo destino não mudou a rede. Ctrl+Z levou 22.114 elementos/495 tubos para 22.110/494; Ctrl+Y restaurou 22.114/495, com igualdade exata de IDs e rede canônica. O diagnóstico da sessão encerrada conserva o contador da última execução; a prova de Undo/Redo usa os elementos e a geometria, não esse contador.

O ensaio final iniciou uma nova sessão pelo botão realmente instalado no ribbon e usou a ponta livre da continuação. `ribbon-live` comprovou prévia móvel desenhada; `final`, após Esc, manteve exatamente IDs e rede do estado após Redo. A QA ficou aberta, modificada e sem salvar, com as duas montagens confirmadas. Todos os cenários executados passaram; repetição mantida, navegação/foco adicionais e os demais limites registrados continuam fora dessa prova.

| Campo | Registro |
|---|---|
| Data, sessão e processo Revit | 13/11/2026; Revit 2023; processo registrado no resumo JSON |
| Pacote/assembly efetivamente carregado | R04 / `0.2.0.2514` |
| RVT QA, vista e origem selecionada | Cópia própria `Hidro-Tracado-Interativo-QA.rvt`; vista `711900`; tubo `892383`, conector `1` |
| Inventário dos documentos antes/depois | Três originais com descrições completas idênticas: 103.625, 22.121 e 22.106 elementos. Todos conservaram `IsModified=true`, versão e hash de identidade. QA permaneceu ativa nos snapshots UI. |
| IDs/contagem de elementos e conexões antes/depois | Montagem: cinco rollbacks exatos, 22.102 elementos antes/depois. UI até Esc: 22.102/492 tubos. Confirmação: 22.110/494; Enter: 22.114/495; Undo: 22.110/494; Redo: 22.114/495. |
| Resultados da execução | Cinco casos de montagem e cenários UI executados aprovados. Quinze recibos, incluindo 12 snapshots UI: movimento, fixação, ajuste, Esc, duas confirmações, Undo/Redo e ribbon/final. Nomes e hashes no resumo JSON; observações CUA separadas. |
| Salvamento dos documentos originais e QA | Nenhum solicitado; recibos registram `project_saved=false` e `qa_saved=false`. Ensaio de montagem: zero `DocumentChanged` protegido. SHA do RVT QA igual nos 12 snapshots UI. QA aberta e `IsModified=true`, com duas montagens confirmadas. |
| Limites ou cenários não executados | Repetição/tecla de confirmação mantida, Esc imediatamente após montar na mesma sessão de continuação, pan, foco, corrida de câmera e outros DPIs pendentes. Snapshots não são monitor contínuo e não incluem hash de disco dos originais. |
