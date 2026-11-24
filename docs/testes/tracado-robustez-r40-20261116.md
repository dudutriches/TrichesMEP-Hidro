# Traçado interativo e Estudos Preliminares — R40, 16/11/2026

Pacote `0.2.0_20261116_r40`, assembly `0.2.0.2550`, commit `a509b4b77ec98e23ff5f83653f2b092981b881a4`. Instalado e exercitado no Revit 2023. O manifesto do pacote contém 70 arquivos. **361 testes Core, 48 Loader e 87 de interface passaram: 496 no total, sem falhas ou ignorados.** Core/Loader foram executados com `--no-build --no-restore`; os caminhos cobertos por essas suítes permaneciam iguais à base R39. O pacote foi compilado separadamente.

## Primeiro clique após arrastar a barra

A observação da R39 foi reproduzida. Antes do primeiro clique, a sessão ainda não tinha câmera de projeção (`camera=null`); o primeiro clique não fixou e o segundo fixou. O ensaio determinístico confirmou que a política recebia a pressão, mas a sessão não podia projetar o destino sem um quadro anterior. Isso substitui a hipótese anterior de suspensão até `Idling`: a causa demonstrada é a câmera ainda não preparada.

A R40 captura a câmera antes de habilitar a entrada e prepara novamente a câmera ao continuar pela última ponta. O hook permanece sem consultas à API Revit. A regressão passou tanto pelo harness como pelo primeiro clique após arrastar a barra por CUA.

## Provas desta execução

Os números abaixo identificam os arquivos locais `r40-NNN-*.json`. **UI/CUA** significa mouse ou teclado enviados à interface; **API** significa chamada determinística da política e da sessão reais dentro do Revit, sem reproduzir a entrega física das mensagens pelo Windows.

| Cenário | Prova e resultado |
|---|---|
| Reprodução na R39 | UI, 004–006: câmera ausente antes da primeira pressão; primeira pressão deixa prévia móvel e segunda fixa. IDs e rede permanecem iguais. API, 007: `fixou=false`, resultado esperado para a versão anterior. |
| Correção na R40 | API, 008: câmera pronta antes da pressão, `fixou=true`, sem modificar IDs/rede. UI, 011–012: após arrastar a barra, o primeiro clique fixa, com zero montagens e inventário/rede inalterados. |
| Clique triplo | UI, 013: a sequência tripla termina com **uma montagem**, dois tubos novos e continuação pela ponta final; não houve montagem duplicada. O recibo posterior não é um registro de cada toque. |
| Duas pressões pendentes e controle | API, 015–016: duas sequências `0x201/0x202`, sem `0x203`, passam pela política real. O segundo pedido preserva o primeiro ainda pendente; processar fixa sem criar. Outra pressão após o processamento cria uma montagem e continua; o harness então encerra. Isso cobre a política e a fila, não a entrega física das mensagens Windows. |
| Esc durante a montagem | API, 019: a política recebe `0x100/0x101`, tecla 27, durante o callback de commit, com `_montando=true` e `_ocupada=true`. `_cancelar` passa a `true`; a montagem termina uma vez e a sessão encerra, preservando o trecho confirmado. Não é prova de Esc físico durante esse intervalo. |
| Recaptura no mesmo pixel | Híbrida, 025–028: botão direito pela UI fixa ponto livre; **Ajustar destino** é solicitado pela API para não mover o cursor. Entre 025 e 027, cursor `[1414,659]` e enquadramento permanecem iguais; a prévia recaptura `892582:0` antes de outro clique. O clique esquerdo pela UI fixa essa ponta, com o mesmo `destinoPedidoMm` de A e zero montagens. IDs/rede são iguais entre 025, 027 e 028. O cursor do snapshot posterior 028 já está em outro local; não se declara imobilidade após esse clique. |

## Janela de Estudos Preliminares

Largura e altura iniciais foram reduzidas em **15%**, após limitar o tamanho à área útil da tela. O mínimo também respeita o tamanho reduzido, evitando que anule a redução em escala alta. Em área ampla, o pedido inicial é **1088 × 731 DIP**; para área útil de 960 × 520 DIP, é **816 × 442 DIP**. Fontes e CSS não foram reduzidos, e o redimensionamento manual continua disponível.

A inspeção visual nativa feita pelo operador conferiu cabeçalho, navegação e seção Reservatórios legíveis. Não há arquivo de screenshot anexado a este relatório; essa observação visual é separada dos recibos de estado do traçado.

## Limite no encerramento da última sequência

O recibo **029 não valida Esc pela UI nem ausência de elementos no encerramento**. Após a prova válida 025–028, uma tentativa de encerramento por CUA foi seguida de confirmação e de uma montagem adicional. Em 029 há `montagens=1`, `_cancelar=false` e `destinoPedidoMm` próximo de `[7329,48; -26410,40; 3800]`, diferente do ponto A. O log registra a criação às **11:46:12.508**. A origem dessa entrada não foi isolada; não se atribui a criação à tecla Esc nem se afirma que todo o encerramento ocorreu como pretendido.

Esse fato não altera os snapshots da recaptura e da primeira fixação até 028. O gesto completo de clicar fisicamente em **Ajustar destino** e retornar ao mesmo pixel continua sem prova isolada; a execução atual usa ajuste pela API. Também permanece sem validação física isolada o Esc no instante do commit. Os limites históricos de outros monitores, escalas, famílias e diâmetros não foram eliminados por esta rodada.

Somente a cópia QA foi usada. Ela já estava modificada antes dos ensaios; o recibo 001 começa com 498 tubos. O último recibo 029 registra **508 tubos**, incluindo os quatro tubos preparados e as montagens dos testes, inclusive a adicional descrita acima. `project_saved=false`: nenhum salvamento do projeto foi emitido nesta rodada. Não se declara modelo final sem alterações nem igualdade entre hashes do RVT em disco.

## Onde estão as evidências

- Recibos: `.local/ensaios-revit/robustez/recibos/r40-*.json`, relativos ao clone de ensaio do operador, fora do repositório. Uma cópia de entrega está em `.local/r40-20261116` do worktree de trabalho, também fora do repositório: `recibos`, `logs`, `offline/resultado.json` e `manifesto.sha256`.
- Log nativo: `.local/ensaios-revit/robustez/logs/2026-11-16.log` no mesmo clone.
- Resultado offline: `offline/resultado.json` na mesma cópia de entrega, junto dos logs e TRX.
- Resultado da etapa anterior: [R39](tracado-robustez-r39-20261116.md). A R40 complementa essa rodada; não repete integralmente toda a matriz histórica.
