# Traçado interativo

Estado desta revisão: branch `feat/tracado-interativo`, commit `8326429`, pacote R04 instalado, assembly `0.2.0.2514`. Implementação e testes offline concluídos; aceitação nativa parcial em 13/11/2026.

## Uso

1. Abra uma planta de piso e clique em **TrichesMEP Hidro > Traçar Ramal**.
2. Selecione perto da ponta livre de um tubo sanitário e informe a declividade em %.
3. Mova o cursor na planta. A prévia apresenta o eixo e a largura do tubo, sem criar elementos.
4. Pressione **Espaço** ou **Alternar rota** para percorrer as alternativas disponíveis.
5. Clique na planta para fixar o destino. **Ajustar destino** retoma a prévia móvel.
6. **Confirmar** cria o ramal e encerra. **Confirmar e continuar** cria o ramal e usa sua ponta final real como origem seguinte.
7. **Esc/Encerrar** retira a prévia. Os trechos já confirmados permanecem; cada confirmação é um passo de Desfazer no Revit.

Roda e botão central mantêm a navegação. Enter confirma somente um destino já fixado. O clique no modelo nunca cria tubos.

## Rotas e precisão

Quando alinhado até 25 mm do eixo, o destino é projetado sobre a reta. Fora dessa faixa, as opções são desvio a 45° no final, no início ou central. Todas chegam ao mesmo ponto, com o DN da origem e a declividade informada. Só aparecem alternativas distintas com espaço mínimo para os segmentos; as conexões reais ainda são conferidas durante a montagem.

O ponto do cursor é livre na planta, sem captura automática de conectores ou snap nativo de geometria. A posição fica congelada em coordenadas do modelo ao clicar. Se pan, zoom, rotação ou tamanho da vista mudarem entre a prévia e o processamento do clique, a fixação é recusada para evitar um destino diferente do indicado.

A barra informa percurso horizontal, queda e cota final relativa ao nível do tubo. A prévia é projetada no plano de corte para ficar visível; a tubulação usa as cotas hidráulicas calculadas.

## Limites

- A origem continua sendo uma ponta livre, circular e aproximadamente horizontal de tubo sanitário reto.
- Não conecta automaticamente aparelhos, tubos de destino, junções, reduções ou ventilação; não verifica colisões nesta etapa.
- Mudar de documento/vista ou editar o modelo invalida a sessão. A confirmação revalida a origem e a conectividade física.
- Uma falha de montagem reverte toda aquela montagem. A continuação usa IDs reobtidos após commit, não conectores antigos.
- O hook de entrada pertence somente à thread e ao viewport do Revit. O timer só solicita contexto da API; desenho e transações ficam fora do callback de entrada.

## Evidência

Verificações offline: build Release sem erros/avisos; 298 testes Core, 40 Loader e 87 da interface aprovados. Incluem rota, projeção em planta girada, congelamento de câmera, foco/teclas, cancelamento e estado da continuação.

Os ensaios nativos desta revisão são registrados separadamente. Testes de matemática e estado não provam DPI, captura de cursor, famílias de conexão, Undo/Redo nem interação dentro do Revit.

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
