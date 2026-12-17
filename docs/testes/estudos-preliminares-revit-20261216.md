# Homologação dos Estudos Preliminares no Revit 2023

**TrichesMEP Hidro · 16 de dezembro de 2026**

**Resultado funcional aprovado com ressalvas de apresentação nos casos ensaiados.** O comando concluiu os dois fluxos, os cálculos conferiram com os valores esperados e os quatro PDFs reproduziram os resultados. O modelo de ensaio permaneceu sem modificações.

## Ambiente e escopo

A execução usou o Autodesk Revit 2023, versão `23.0.10.18`, e o WebView2 `159.0.4402.55`. A compilação de teste `0.2.1.11616` foi feita a partir da cópia de trabalho local, com as alterações sobre `8d0425574e467eb8ad0846651f8208fb346e4dc5`. Os 70 arquivos de interface da compilação foram comparados com os fontes por SHA-256. A checagem estrita dos 28 módulos passou, assim como os 151 testes de interface.

Um comando de teste iniciado por um journal do Revit chamou `EstudosPreliminares.Execute` com o projeto ativo. A automação interagiu com os controles HTML no WebView2, confirmou o descarte de alterações de teste e preencheu os diálogos nativos de arquivo. O plugin realizou a coleta, a gravação e a impressão. A instalação local e os projetos do usuário ficaram fora das sessões de teste. A homologação cobre os fluxos descritos aqui. A instalação, a chamada pelo botão da faixa de opções, os vínculos IFC e a conformidade normativa estão fora do escopo.

## Estudo manual

Use [o JSON do ensaio](estudos-preliminares-revit-20261216.json) para repetir este caso em **Abrir estudo** e **Calcular estudo**. As populações de água e de resíduos usam premissas diferentes.

| Conferência | Premissa | Resultado no Revit e nos memoriais aplicáveis |
| --- | --- | --- |
| Consumo | 40 pessoas × 200 L por pessoa por dia | 8.000 L/dia |
| Reserva de consumo | 2 dias | 16.000 L |
| Conjunto inferior | 60% da reserva | 9.600 L necessários, 5 × 1.950 L adotados, sobra de 150 L |
| Conjunto superior | 40% da reserva + RTI informada de 5.000 L | 11.400 L necessários, 2 × 7.000 L adotados, sobra de 2.600 L |
| Total necessário | Reserva de consumo + RTI informada | 21.000 L |
| População de resíduos | 10 unidades de 2 dormitórios × 3 pessoas | 30 pessoas |
| Volumes por fração | 13, 5,8, 4 e 1,9 L por pessoa | Secos 390 L, rejeito 174 L, vidro 120 L e orgânicos 57 L |
| Contentores | 4 × 240 L + 1 × 120 L | 5 unidades, 1.080 L úteis |
| Depósito | Testada de 12 m | 2,62 × 2,22 m, área de 5,82 m² e bases de 2,03 m² |

O campo de consumo por pessoa rejeitou o valor −2 e o resultado ficou pendente, sem estimativa válida. Depois da correção, o estudo completo foi salvo. Alterar a população de 40 para 41 invalidou o cálculo na tela. Reabrir o JSON restaurou 40 e exigiu recálculo. Os valores de água e resíduos foram idênticos na primeira conta, após a reabertura e após cada impressão. A tela voltou a responder após as duas exportações.

Em uma variante com reservatório único, foram acrescentados 1,1 m² de áreas comuns, 7,51 m² de lojas com divisor 7,5, dois zeladores e uma máquina de lavanderia. Os acréscimos de 10, 100, 400 e 3.000 L/dia elevaram a estimativa a 11.510 L/dia para 46 pessoas. O consumo adotado permaneceu em 8.000 L/dia até a ação **Aplicar consumo estimado**. Depois dela, o reservatório único passou de 21.000 L para 28.020 L, incluindo os mesmos 5.000 L de RTI.

## Estudo com projeto e vínculo RVT

O projeto de ensaio e o vínculo continham um dormitório cada, no modelo principal, na fase Construção nova. O parâmetro Número identificou a unidade. As duas prévias mostraram as áreas esperadas, 12 m² para H101 e 16 m² para V201. Os dois ambientes compartilhavam o mesmo número interno de elemento em arquivos distintos. A aplicação preservou as duas ocorrências ao revisar, confirmar as origens distintas e consolidar.

| Seleção | Pessoas para água | Consumo diário | Inferior necessário | Superior necessário | Pessoas para resíduos |
| --- | ---: | ---: | ---: | ---: | ---: |
| Só o vínculo selecionado | 2 | 400 L | 480 L | 320 L | 2 |
| Parcelas das duas origens | 4 | 800 L | 960 L | 640 L | 4 |

Nos dois casos, o critério multifamiliar considerou duas pessoas por dormitório e 200 L por pessoa por dia. A reserva considerou dois dias com divisão 60/40 e RTI zero. Na soma das origens, a configuração adotada foi de 1.000 L e 750 L. Para resíduos, duas unidades de um dormitório resultaram em 52 L de secos, 23,2 L de rejeito, 16 L de vidro e 7,6 L de orgânicos. Os quatro contentores somaram 840 L úteis. O croqui mostrou 1,94 × 2,22 m e área de 4,31 m².

Ao reabrir o estudo salvo com vínculo, o plugin manteve as duas origens registradas, marcou ambas como desatualizadas e retirou as confirmações de revisão. Recalcular sem uma nova coleta retornou resultado incompleto e pediu nova leitura da arquitetura, revalidação e confirmação de que as origens são distintas.

## Memoriais emitidos pelo plugin

Os quatro arquivos locais vieram da impressão nativa do WebView2 e foram copiados sem edição, com conferência por SHA-256. São exemplos de teste com dados fictícios. Os PDFs ficam fora do Git.

| Caso | Memorial | Páginas A4 | Croqui | Verificações automáticas |
| --- | --- | ---: | ---: | ---: |
| Manual | [Integrado](../../output/pdf/estudos-preliminares-20261216/Manual-Integrado.pdf) | 10 | 9 | 76/76 |
| Manual | [Resíduos](../../output/pdf/estudos-preliminares-20261216/Manual-Residuos.pdf) | 6 | 5 | 49/49 |
| Projeto e vínculo | [Integrado](../../output/pdf/estudos-preliminares-20261216/RVT-Integrado.pdf) | 11 | 10 | 84/84 |
| Projeto e vínculo | [Resíduos](../../output/pdf/estudos-preliminares-20261216/RVT-Residuos.pdf) | 6 | 5 | 55/55 |

As 264 verificações cobriram formato, rotação, títulos, rodapés, numeração, legendas, cotas e valores de cálculo. As 33 páginas foram renderizadas e inspecionadas. Não foram observadas páginas vazias, sobreposições ou perda de conteúdo por corte. Os memoriais de resíduos omitiram as seções de dimensionamento dos reservatórios.

## Ressalvas para a revisão

- **Mensagens de validação.** A rejeição do consumo negativo funciona. A pendência do cálculo cita `populacao.parcelas.0.perCap` mesmo no modo manual. O campo interno correto é `populacao.manual.perCap`. Esse texto técnico já existia na versão de referência. Seria mais claro mostrar “Consumo por pessoa”.
- **Redação.** Há plurais depois do número 1, como “1 coletas/semana” e “1 repetições”. O memorial de resíduos do caso manual também cita a origem da população de água no texto introdutório.
- **Diagramação.** A palavra “Formato” se divide em duas linhas no quadro de origens dos PDFs com vínculo, na página 2.
- **Clareza do cálculo.** A seção 5.2 dos integrados apresenta a área comum em m² e o coeficiente em L por pessoa por dia. O motor arredonda a área para cima e usa o resultado como número de pessoas. Convém explicitar essa conversão e confirmar a premissa com o responsável técnico.

O código do produto não foi alterado durante esta homologação.

## Registro da execução

A rodada final foi a `r04`, no processo de teste 19400, de 17h00 a 17h01 no horário de Brasília. As duas chamadas retornaram `Succeeded`. As tentativas anteriores revelaram limitações da automação dos diálogos de arquivo. Um JSON de teste salvo na pasta anterior de ensaios foi identificado e movido para a pasta da primeira tentativa. A automação foi ajustada para conferir o caminho completo e localizar o controle de abertura. O fluxo completo foi repetido com sucesso.

O registro técnico local fica em `.local/qa-estudos-20261216-ts/r04/`. O arquivo `recibo.txt` contém o histórico. Os arquivos `calculo.json`, `reaberto.json`, `complementos.json`, `consolidado.json` e `recoleta.json` guardam os valores conferidos. A pasta de ensaios e os modelos de teste ficam fora do Git. A [solicitação de revisão ao Claude](../REVISAO-CLAUDE-ESTUDOS-PRELIMINARES.md) foi preparada antes da execução nativa.
