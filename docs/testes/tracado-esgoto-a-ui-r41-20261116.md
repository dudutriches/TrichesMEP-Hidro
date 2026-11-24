# Traçar Ramal no esgoto-a — regressão UI R40/R41, 16/11/2026

**Rodada encerrada.** Evidências: recibos Robustez `esgoto-a-ui-001` a `030`, Observador `esgoto-a-ui-001` a `015`, diagnóstico visual R02, exportação A/B R01 e `ping-final.txt`. A cópia UI terminou restaurada, sem modificações pendentes e sem sessão ou hook ativo.

**Resultado comprovado: R41 corrige o Esc perdido imediatamente após clicar em Confirmar na barra.** O mesmo gesto, na mesma rota DN 150, passou a consumir Esc e encerrar a sessão após preservar uma montagem. O teste complementar por API confirmou o cancelamento durante a montagem. **A entrega de Esc pelo caminho Win32 com `_montando=true` não foi demonstrada nos cinco gestos UI monitorados.** A exportação nativa mostra o ramal completo; a apresentação interativa/captura tem uma divergência visual ainda sem causa isolada.

## Ambiente, artefatos e preservação

- Revit 2023; vista de planta `14350430`, a planta da bancada.
- Cópia exclusiva de interação: `<execucao>\<bancada.pastaUi>\<bancada.arquivoUi>`, com a pasta de execução e os nomes em `local.json` (seção `bancada`), fora do repositório. Neste relatório o projeto de origem aparece como `esgoto-a`, também nos nomes de recibos e de pastas locais, que nos arquivos trazem o nome do projeto; as famílias e os parâmetros de terceiros aparecem pela função, sem o nome.
- R40: `0.2.0_20261116_r40`, assembly `0.2.0.2550`, MVID `f36e78ff-604d-4a9c-b577-e4b2a312c795`.
- R41: `0.2.0_20261116_r41`, assembly `0.2.0.2551`, MVID `29007fde-d2ff-4c25-b30b-5d0007a2444f`.
- Correção R41: commit `6318dd78c4575c53394718ce97e9436398fc80f1`, cinco linhas em `SessaoTracadoRamal.PedirPelaBarra`.

A instalação R41 e seu manifesto de **70 arquivos** foram conferidos pelo operador. O harness separado `TaskCommand.ExportarVistaEsgotoA.cs`, com 64 linhas, fornece a exportação de diagnóstico; não integra a correção do produto.

Nenhuma montagem desta rodada foi salva na cópia UI. O estado em memória fica modificado após criar e volta à base após Desfazer, conforme os recibos abaixo. Isso é distinto do salvamento anterior da bancada preparada.

A conferência de SHA-256 em disco durante a redação, somente leitura, confirmou:

| Arquivo | Bytes | SHA-256 |
|---|---:|---|
| Modelo de esgoto de origem (esgoto-a), fora do repositório | 157.913.088 | `22dcc7d2310b9ae93835f3d678fd6de46139ce1a7e020e487e266d881ccbc629` |
| Bancada salva, `<bancada.pasta>\<bancada.arquivo>`, dentro da raiz QA da Ponte | 171.667.456 | `ba1ae96b60b75bdea1b09c4914af2275b8f2edcfbf32320a2619205871dd7a63` |

Ambos coincidem com os hashes registrados antes da rodada UI. O [relatório da bancada](bancada-esgoto-a-20261116.md) documenta sua preparação e persistência.

## Prova nativa e instrumentação

Os gestos desta rodada foram executados pelo operador via CUA. O observador é passivo: `WH_GETMESSAGE` local à thread do Revit, armado após o hook do produto. Registra a mensagem antes/depois da cadeia e flags da sessão; não altera `MSG`, não gera entrada, não chama ações do produto e não consulta a API Revit dentro do hook. `DocumentChanged` registra somente flags e IDs em contexto permitido. A origem humana/CUA de uma mensagem não é dedutível do hook isoladamente.

`_montando=true` identifica execução de `MontadorRamal.Montar`, não necessariamente o interior de `Transaction.Commit`. Os contadores `escDuranteMontagem` e `escCancelouDuranteMontagem` permaneceram em **0** nos cinco ensaios UI monitorados. Os recibos Observador `012` e `015` confirmam `limpezaCompleta=true` após as duas tentativas R41; o hook do produto também está em zero. O ensaio complementar por API descrito adiante não alimenta esses contadores de mensagens Win32.

## Sequência observada

| Condição | Evidência | Resultado e limite |
|---|---|---|
| R40, SN DN 100, `45-central`, 1% | Robustez `004–006`; Observador `002` | Três tubos e uma montagem. Esc chegou 24,264 ms após Enter, com `Confirmar` pendente, `_montando=false`, `_ocupada=false`. `_cancelar` passou a true; a montagem pendente terminou e a sessão encerrou. Não é Esc durante a montagem. |
| R40, SR DN 100, `45-central`, 1% | Robustez `010–011`; Observador `005` | Três tubos, uma montagem e encerramento. Esc chegou cerca de 2,95 s após `DocumentChanged`, com `_montagens=1`; comprova Esc após montar. A mensagem posterior de destino atrás da saída pertence à prévia de continuação; não indica falha da montagem preservada. |
| R40, SN DN 150, Confirmar na barra seguido de Esc | Robustez `015–016`; Observador `008` | Defeito reproduzido: Esc com confirmação pendente não foi consumido; a sessão continuou ativa depois de criar uma montagem. |
| R41, mesmo gesto e mesma rota SN DN 150 | Robustez `020–021`; Observador `011–012` | Esc consumido, `_cancelar=false` → `true`; exatamente uma montagem, três tubos, sessão encerrada e limpeza do observador confirmada. Esc novamente chegou antes de começar a montagem. |
| R41, última tentativa com Enter seguido de Esc | Robustez `024–025`; Observador `014–015` | Esc chegou 31 ms após Enter pelos timestamps `MSG.time`, com `Confirmar` pendente e `_montando=false`. Uma montagem, três tubos e encerramento. Nenhuma entrega durante a montagem; observador desarmado com limpeza completa. |
| R41, cancelamento durante montagem por API | Robustez `027–029` | Um callback `DocumentChanged` com `_montando=true` e `_ocupada=true`; a chamada à política faz `_cancelar=false` → `true`. A montagem termina uma vez, cria dois tubos e a sessão encerra. Sem mensagem Win32 real. |

A rota DN 150 dos recibos `015` e `020` é idêntica: alternativa `45-central`, três segmentos, 1%, comprimento horizontal planejado **3.980,935813907477 mm**. A ponta inicial é `[133000; 17000; 990] mm` e a final `[136615,78674204415; 17881,5478415804; 950,1906418609252] mm`.

O recibo Robustez `018-redesenhar` retornou `ok=false` porque não havia sessão ativa. É uma recusa do pedido de diagnóstico, não evidência de erro de desenho do produto; não foi contado como aprovação.

## Defeito R40 e correção R41

No Observador `008`, os eventos do clique na barra mantêm a mensagem nativa e suspendem a entrada por estarem fora da vista. O `Click` WPF enfileira `Confirmar`, mas a entrada continuava desabilitada até o próximo processamento. O Esc seguinte apresenta:

| Campo no Esc | R40, Observador 008 | R41, Observador 011 |
|---|---|---|
| `_pendente` antes | `Confirmar` | `Confirmar` |
| `_montando` / `_ocupada` antes | `false` / `false` | `false` / `false` |
| `habilitada` antes | `false` | `true` |
| Mensagem após o hook | `256` (`WM_KEYDOWN`, não consumida) | `0` (`WM_NULL`, consumida) |
| `_cancelar` depois | `false` | `true` |
| Montagens ao final | 1 | 1 |
| Sessão descartada ao final | `false` | `true` |

A R41 chama `HabilitarSeDisponivel` depois de enfileirar Confirmar pela barra e antes de solicitar o `ExternalEvent`, somente com confirmação pendente e sessão não descartada, invalidada ou cancelada. Nesse caminho de mouse, o botão já recebeu a soltura; o ajuste não captura o próprio clique como entrada da vista.

O contrato existente preserva uma confirmação já aceita, mesmo que ainda aguarde execução. Esc marca encerramento e bloqueia pedidos posteriores; a confirmação pendente é processada uma vez e a sessão encerra. Portanto, criar uma montagem após esse Esc é o comportamento previsto. A frase resumida “trechos confirmados permanecem” não explicita essa distinção entre pedido aceito e montagem já executada.

Validação offline: build sem erros ou avisos e **39/39 testes focados de entrada e estado**, sem falhas ou ignorados. Saída isolada em `.local/qa-r41-offline`; TRX `resultados/entrada-estado.trx`. Esses testes não substituem a regressão nativa da barra. A ativação do botão Confirmar por Enter é um caso diferente e não foi aprovada por esta correção de mouse.

O ensaio complementar `029-r41-api-esc-durante` retornou `ok=true`, `eventosDuranteMontagem=1`, `erroCallback=null` e `encerrada=true`. O harness chamou a política real de mensagens e o pedido da sessão no callback `DocumentChanged`, durante uma montagem DN 150 de dois segmentos, alternativa `45-final`. Os snapshots antes/depois mostram `_montando=true`, `_ocupada=true` e a transição de `_cancelar`; o resultado tem `_montagens=1` e `_descartada=true`. A contagem passou de 252 para 254 tubos. **Isso comprova o tratamento do pedido nessa etapa pela API, não a chegada física de Esc nem a entrega pelo hook Win32 durante essa etapa.**

## Geometria, conectividade e Desfazer

A análise offline dos recibos `001–006` confirmou três tubos DN 100 a 1%, correspondência aos três eixos da rota fixada `005` e **erro de 0 mm na ponta final**. As referências dos tubos identificam três conexões principais. Esse conjunto inicial de recibos não contém as portas das conexões e da origem; a limitação está expressa em `.local/ensaios-revit/esgoto-a-ui/analise-primeiro-ensaio.json`.

O diagnóstico nativo posterior **DN 150 R40**, `diagnostico-visual-r02.json`, contém também a origem e as conexões. A conferência offline encontrou **12 referências dirigidas, todas recíprocas**, equivalentes a seis pares físicos, com afastamento máximo entre portas referenciadas de **2,274 × 10⁻¹³ mm**. As três conexões principais são os joelhos de terceiros `14350900` e `14350911` e a luva de correr `14350921`. A cadeia inclui o tubo de origem `14350479` e os tubos novos `14350891`, `14350894`, `14350897`. Essa medição se refere à montagem R40 diagnosticada; não deve ser atribuída aos novos IDs da R41.

Os recibos Robustez `007-desfazer`, `012-desfazer-sr`, `017-r41-base`, `026-undo-timing` e `030-final-base-restaurada` restauram exatamente a mesma base, também presente nos estados anteriores às confirmações:

- **29.867 elementos; 252 tubos; `modificado=false`.**
- IDs SHA-256: `1aa60337ed17463984012ffdbc5260cbde12b844e2e7580f6ead906caae5ecdd`.
- Rede SHA-256: `ab033c2bf1b70e2ee9f04e0ee3ddff29bd9e398398a9eff2c969962aa0d0e595`.

Após a regressão R41, `021` registra 255 tubos, uma montagem e sessão encerrada. As montagens temporárias seguintes também foram desfeitas. O recibo final `030` confirma os hashes acima, 252 tubos, `modificado=false`, sessão inativa, `hook=0`, `limpezasPendentes=0` e nenhuma ação pendente.

`ping-final.txt` confirma a bancada salva e a cópia UI abertas com `modificado=false`. O documento anterior `Hidro-Tracado-Interativo-QA` permanece aberto com `modificado=true`, como antes; suas alterações não foram descartadas ou salvas por esta rodada.

## Exportação nativa e apresentação interativa

O diagnóstico R02 não encontrou erros de leitura. Ele confirma geometria e conectividade; por si só não comprova pixels visíveis na tela.

A exportação A/B `exportacao-ab-r01.json` retornou `ok=true`, `project_saved=false` e `contagemVistaZoomPreservados=true`. Antes/depois, permanecem iguais a vista `14350430`, os 255 tubos, o estado modificado e o enquadramento. Seu PNG nativo, `ab-native-r01-563b7a4cb3ce483c8ee12eb8f6f49d0c.png`, mostra os **três tubos novos R41, a origem e as três conexões completas**. Os IDs dos tubos novos são `14350952`, `14350955`, `14350958`.

PNG nativo da comparação A/B: `.local/r41-20261116/esgoto-a-ui/imagens/ramal-r41.png`, pasta local fora do repositório.

Na observação CUA antes/depois da exportação, os trechos horizontais continuaram incompletos na captura interativa. A comparação localiza a divergência no caminho de apresentação interativa/captura; **não demonstra falta de geometria no modelo nem isola a causa como defeito do plugin**. Não classificar a prévia ou apresentação visual interativa como aprovada. A origem de mudanças de zoom observadas em tentativas anteriores também não foi atribuída automaticamente ao produto.

## Evidências e hashes

Execução no clone de ensaio do operador, fora do repositório. Os caminhos abaixo são relativos a esse clone. Uma cópia de entrega está no repositório `TrichesMEP-Hidro-robustez`, em `.local/r41-20261116`, com subpastas `robustez/recibos`, `observador-esc-esgoto-a/recibos`, `esgoto-a-ui` e `offline`, além de manifesto de hashes e backup da fonte R40.

- `.local/ensaios-revit/robustez/recibos`: estados, rotas, montagens e Desfazer `esgoto-a-ui-*`.
- `.local/ensaios-revit/observador-esc-esgoto-a/recibos`: mensagens e limpeza do observador `esgoto-a-ui-*`.
- `.local/ensaios-revit/esgoto-a-ui`: análise offline, diagnóstico R02 e exportação A/B R01.

| Evidência | SHA-256 |
|---|---|
| Observador `esgoto-a-ui-008-dn150-apos-esc.json` | `07cd2c75c791c4f1c2c666f085adcf25c3a57ec3a7446f3efa967673007f8e97` |
| Observador `esgoto-a-ui-011-r41-regressao.json` | `c56660e2e6369f9c4ce03d17edbff323e9218ea83b34f2cf167b45e642ea51b9` |
| Observador `esgoto-a-ui-012-desarmar-r41.json` | `1bd28f35f9fafaefb344bd450807ead169cafbfda74486f2b8d2bf7e50966698` |
| Observador `esgoto-a-ui-014-r41-timing.json` | `8eac371d18e3a99c106099f7ae086f819d8aaac1fd62d09405be6af457f4bf7d` |
| Observador `esgoto-a-ui-015-desarmar-timing.json` | `1e72c1235b531e0f3eb087382667f6482ada39b354d4653760c51a6a0cb1a717` |
| Robustez `esgoto-a-ui-021-r41-regressao.json` | `f4e9966b9a4a8813538cafa9264c9050cb4e98c594c3bb9cd55ca35c7e7a9a49` |
| Robustez `esgoto-a-ui-029-r41-api-esc-durante.json` | `5a59a575ee323336840989940c0dc619850b54971dee88950d735e9df8cc64ab` |
| Robustez `esgoto-a-ui-030-final-base-restaurada.json` | `238e538996c197ecd93bd28ffdd1bb2fefd4de980bef9fa98ac47cbe707c9f1c` |
| `diagnostico-visual-r02.json` | `e0a9b4398343a3188613ee287cf4892cb83b9d1697b1136bd27722828bbcb363` |
| `exportacao-ab-r01.json` | `84755854ee937904af1cf2cd1deccaa46c5e32e2cb22b30a5854110f1b53fcf9` |
| TRX `entrada-estado.trx` | `0f9750374b2147084801fd0837b8cf3c7def2e9545f74f8d37f9d9ed2186be4f` |

## Limites e próximos passos

1. A política de cancelamento durante a montagem passou pelo ensaio API. A entrega pelo teclado/hook exatamente durante `Montar` permanece **não comprovada**: os cinco gestos UI monitorados chegaram antes ou depois. Uma futura prova estrita exige a mensagem observada com `_montando=true`, `_ocupada=true` e a transição de `_cancelar`, sem ampliar artificialmente o intervalo do produto.
2. A exportação A/B está concluída, assim como a limpeza e a restauração final. A causa da diferença entre PNG nativo completo e apresentação/captura interativa incompleta continua aberta; não declarar a apresentação visual interativa aprovada.
3. Os resultados não abrangem comandos de plugins de terceiros, ligação direta de aparelhos/caixas sifonadas, reduções automáticas, todas as alternativas de rota ou botão Confirmar acionado pelo teclado.
