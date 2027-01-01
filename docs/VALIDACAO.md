# Validação da separação

## Estado atual

Consulte o [protocolo de engenharia](PROTOCOLO-DE-ENGENHARIA.md) para os controles incrementais dos PRs e os critérios de aprovação de referências.

As contagens de teste deste arquivo são retratos de cada data e revisão; não são atualizadas depois. A contagem atual é a que os comandos do [README](../README.md#desenvolvimento) imprimem; no GitHub, a do último run de [verificar.yml](../.github/workflows/verificar.yml). Cada seção datada abaixo vale para o commit ou pacote que ela cita, não para a `main` de hoje.

| Situação | O quê |
|---|---|
| Verificações do CI sem Revit | Core, API pública do Core, interface, arquitetura dos três projetos, medição do roteamento, sintaxe dos scripts no PowerShell 5.1, instalação e empacotamento com arquivos simulados, especificação da família de shaft comparada com o construtor |
| Estação com o Revit 2023 instalado, sem abrir o Revit | Compilação e API pública do Loader e do add-in, testes `TrichesMEP.Hidro.Loader.Tests` e `TrichesMEP.Hidro.Tests`, compilação das sondas de integração e de shafts e do construtor da família de shaft |
| [Integração em projeto temporário](../tests/nativo/LEIA-ME.md#integração-das-ferramentas-mep-sem-modelo-de-bancada) | A PonteRevit executa a criação de três tubos, a conexão, o alinhamento, a restauração após exceção e a reversão do grupo de transações. Exige recibo da execução com o Revit aberto. |
| Parcialmente comprovado | Comportamento dentro do Revit: só nos pacotes e cenários das seções datadas, cada um com seus recibos |
| Pendente a cada pacote | A matriz de [HOMOLOGACAO.md](HOMOLOGACAO.md) para o pacote em questão; sem registro, o pacote não está homologado |

Este registro trata da extração de TrichesMEP Hidro em 13/11/2026. Provas históricas do TrichesMEP não substituem testes da nova distribuição.

A revisão visual posterior está em [ICONES.md](ICONES.md): botões de 104 DIP, imagens de 48 DIP, 48 testes do Loader aprovados e conferência nativa de troca de abas/recolhimento. O pacote R07 está preparado; a instalação permanente aguarda o fechamento do Revit por escolha do usuário.

## Ferramentas MEP comparadas com o plugin de referência, em 22/12/2026

Branch `fix/ferramentas-mep-como-referencia`, sobre a `main` em `b4324cd`. A [bancada das Ferramentas MEP](../tests/nativo/ferramentas-mep/LEIA-ME.md) rodou no Revit 2023, build `23.0.10.18`, em duas cópias descartáveis: modelo padrão e modelo de esgoto. No mesmo dia passaram a referência, o Hidro 1.0.2 (`1.0.2_20261221_r01`) e o Hidro com as correções (`1.0.2_20261222_r05`); o Hidro sempre começou em cópias sem casos montados. Os pacotes foram trocados com o Revit aberto, e o log do Hidro registrou a versão em cada comando.

A tela do computador estava bloqueada: nos dois plugins, os cliques foram por mensagem à janela da vista (`entrada: mensagem` no `meta.json`), não pelo mouse. Nas execuções E01 a E49, menos o E10, a referência é a rodada de 25/11/2026, feita com o mouse.

O comparador confere posição e diâmetro dos tubos, peças criadas e alteradas, ligações e diálogos do Revit, com tolerância de 1 mm. A tabela conta as execuções com o mesmo resultado da referência, inclusive as que os dois recusam.

| Ferramenta | Execuções | Hidro 1.0.2 | Com as correções |
|---|---|---|---|
| Aparar Ramal | E71 a E73, E75, E77, E80, E81, E84, E97 a E100, E102 a E104, E114, E115, E121 | 3 de 15 | 16 de 18 (diferem E73, E75) |
| Tê | E78, E83, E85, E95, E105 a E111, E116, E123, E124 | 1 de 9 | 13 de 14 (diferem E108) |
| Alinhar Ramal | E74, E82, E101, E122, E125 | 2 de 3 | 5 de 5 |
| Alinhar 3D | E76, E86, E87 | 0 de 3 | 3 de 3 |
| Conectar | E79, E88 a E91, E96 | 2 de 6 | 5 de 6 (diferem E79) |
| Conectar e Alinhar, também em cadeia | E92 a E94 | 0 de 3 | 3 de 3 |
| Casos de novembro | E01 a E04, E06, E07, E10 a E16, E30 a E32, E35, E36, E40 a E46 | 1 de 1 | 24 de 25 (diferem E41) |
| **Total** | 74 | 9 de 40 | 69 de 74 |

E05, E33 e E49 também rodaram, mas não contam: a bancada cancelou os dois plugins, por falta de passo (E05 e E33) ou porque o clique no aparelho não pegou (E49).

A 1.0.2 não passou por E01 a E07, E11 a E16, E30 a E33, E35, E36, E40 a E46, E49, E110, E111, E114 a E116, E121 a E125. As de novembro foram conferidas nas [etapas de 26/11](#ferramentas-mep-etapa-1-em-26112026); as outras entraram depois da rodada dela.

Diferenças que ficaram, por escolha registrada no [design](superpowers/specs/2026-11-25-ferramentas-mep-design.md#escolhas-minhas-para-o-usuário-conferir):

| Execução | Referência | Hidro com as correções |
|---|---|---|
| E41, Tê com ramal a 45° | desiste | monta a junção a 45° |
| E73, Aparar com Declividade e ramal desenhado a partir da ponta ligada | o joelho desce 29 mm e o caimento sai invertido | repete o resultado do E72, sem inverter |
| E75, Aparar com o tubo seguinte fixado | deixa um cotovelo 8 mm fora do eixo do principal, com uma redução no meio | desfaz tudo e avisa |
| E79, Conectar a 12° com DN 100 e DN 75 | liga as bocas direto, sem redução | recusa |
| E108, Tê com o ramal cruzando o principal | mantém a ponta mais perto do clique, mesmo a da outra parte | mantém a parte clicada |

O ramal com tomada no corpo não foi medido: nenhum dos dois modelos tem família de tomada. Nos casos em que o Revit abre o diálogo dele (E87 e E92 a E94), os dois plugins mostraram o mesmo diálogo, com **Cancelar** e com **Desconectar**, conferido no journal.

Só no Hidro:

- **Junção Ortogonal a 45°** no modelo de esgoto: montou com o coletor criado antes do ramal (E112) e com o ramal criado antes (E113). No E113, a rede que ficou foi a do ramal, nas duas metades do coletor.
- **Conectar:** recusou o tubo fixado (E60), ligou a cadeia de três tubos ao lado de uma parede (E61) e montou com redução os colineares de DN 100 e DN 75 (E62).

A [integração em projeto temporário](../tests/nativo/LEIA-ME.md#integração-das-ferramentas-mep-sem-modelo-de-bancada) passou nos cinco casos com um build da mesma manhã, anterior aos últimos ajustes no Tê, no Aparar, no Alinhar Ramal e na seleção, que ela não exercita. O pacote ensaiado tem MVID `85ea1070-c18f-4e62-a52d-cd9ee6a44b5c` no Hidro e `effbde51-bc0d-4d63-912e-81b5c6651787` no Core. Depois dele mudaram textos e o que a próxima seção descreve.

### Projeto real e tubo vertical

Ainda em 22/12/2026, os dois plugins rodaram na cópia de um projeto real, com os cliques também por mensagem. Cada execução partiu da cópia recém-aberta, fechada depois sem salvar. Foram comparados os dois tubos, o que está ligado a eles até a quarta ligação (ao todo, 9 elementos no par de esgoto e 10 no de aço) e os tubos e peças que o comando criou.

O primeiro par é o dos dois tubos em que a 1.0.2 tinha recusado o **Aparar Ramal** no uso: uma prumada DN 75 de esgoto e um ramal com a ponta distante ligada, 7,9 mm fora do plano dela. O segundo é de aço rosqueado, com diâmetros diferentes: um tubo vertical DN 25 e um horizontal DN 20, os dois com uma ponta ligada; três peças que cobriam o par foram escondidas na vista da cópia.

| Par | Comando, na vista 3D | Referência | Hidro `r08` |
|---|---|---|---|
| Esgoto | Aparar Ramal, com dois cliques diferentes | leva o ramal 7,9 mm e monta o joelho | igual |
| Esgoto | Alinhar Ramal | leva o ramal 7,9 mm | igual |
| Esgoto | Alinhar 3D e Conectar e Alinhar | abrem o diálogo do Revit; com **Cancelar**, nada muda | igual |
| Esgoto | Tê, Conectar, e Tê, Aparar e Alinhar Ramal com Declividade | recusam | igual |
| Aço | Aparar Ramal, com cada tubo no papel de principal | monta o joelho DN 20 com a luva de redução | igual |
| Aço | Tê | monta o tê DN 25 com saída DN 20 | igual |

"Igual" é diferença de 0,000 mm.

Em planta, o mesmo clique do primeiro par no Aparar Ramal pegou outra prumada, a de cima, que fica no mesmo ponto da vista e já estava ligada embaixo. A referência desceu 746 mm a ponta dela, por cima das peças existentes, e a ligou ao joelho novo; a junção em que ela estava ficou com a boca solta. O Hidro recusou e mandou clicar em um corte ou em 3D, como no E147.

Com o `r05`, o joelho do Aparar ficava no lugar certo, mas virado: a luva e o anel saíam no ramal, não na prumada. A bancada não mostrava isso, porque só tinha tubos na horizontal nesse comando e o comparador não olhava as portas da peça. O comparador passou a conferir a porta e a direção de cada boca, e entraram as execuções E128 a E151, com tubo vertical e com diâmetros diferentes:

| Execução | Referência | Hidro `r05` | Hidro `r08` |
|---|---|---|---|
| E128, E129, E132 e E136, Aparar em 3D com um tubo vertical | monta | monta com o joelho virado | igual |
| E130 e E131, Tê em 3D com um tubo vertical | monta | igual | igual |
| E140 e E141, Aparar, e E142, Tê, em planta com um tubo vertical | monta | recusa o clique | igual |
| E143 a E146, E148 e E149, em planta, com o tubo vertical cortado (no E148, prolongado) | monta e, do tubo cortado, mantém a parte de cima | não rodou | igual |
| E147, em planta, com a ponta de baixo da prumada já ligada | mantém a parte de cima e deixa solto o joelho de baixo | não rodou | recusa |
| E137, Aparar com o ramal a 2% | recusa | recusa | recusa |
| E133 e E134, Aparar com principal DN 100 e ramal DN 50 | monta com redução, e a ponta do principal sai 25 mm do eixo | recusa | recusa |
| E150 e E151, Aparar com DN 100 e DN 75 no modelo padrão, de redução concêntrica | monta com redução | não rodou | igual |
| E135, Tê com principal DN 100 e ramal DN 50 | monta | igual | igual |
| E138 e E139, Cotovelo para Cima e para Baixo no esgoto | monta | igual | igual |

Das 24 execuções novas, 21 têm o mesmo resultado nos dois plugins; diferem E133, E134 e E147.

Com o `r08` foram repetidas também as 53 execuções de Aparar Ramal, Tê e Alinhar Ramal da primeira tabela, com o mesmo resultado: 49 iguais, e diferentes só E41, E73, E75 e E108. A Junção Ortogonal (E112 e E113) repetiu o que tinha montado com o `r05`, e os quatro Cotovelos (E21 a E24) saíram iguais aos da referência. O pacote tem MVID `eaaa8f01-58be-4de2-a58e-2276b63f29f7` no Hidro e `0c13e877-a7a8-4f3e-92a5-fd4842c24516` no Core.

Até aqui, os tubos verticais da bancada estavam no prumo exato. A revisão final do código apontou que um desvio de centésimos de milímetro já os tirava da regra. Mais oito execuções, em planta, mediram isso com o tubo vertical 0,5 mm fora do prumo; o E68, no prumo exato, é o controle do E155:

| Execução | Referência | Hidro `r08` | Hidro `r09` |
|---|---|---|---|
| E153, Aparar, com o desvio na direção do ramal | monta | recusa os tubos como paralelos | igual |
| E154, Tê, com o desvio a 80° do ramal | monta sem girar o ramal | gira o ramal 10°, e a ponta distante anda 261 mm | igual |
| E157, Aparar, com a vista ampliada e o clique a 30 mm do eixo | mantém a parte de cima | mantém a de baixo | igual |
| E159, Aparar, com o ramal vertical | monta | igual | igual |
| E160, Tê, com o ramal vertical | monta | recusa | igual |
| E161, Alinhar Ramal, com o desvio na direção do ramal | alinha | recusa os tubos como paralelos | igual |
| E155, Cotovelo para a Esquerda | sai a 90° do desvio em planta | igual | igual |
| E68, Cotovelo para a Esquerda no prumo exato | vira para −Y, para baixo na vista | vira para a esquerda da vista | vira para a esquerda da vista |

O E68 fica diferente por escolha registrada no design. O `r09` repetiu também E46 e E140 a E149, em planta, com o mesmo resultado do `r08`. As outras execuções e o projeto real não foram repetidos com ele: ali, cada tubo está no prumo exato ou a mais de 1° dele, e o cálculo é o mesmo. O pacote tem MVID `bf5bc637-8e1c-4a6b-a456-ef45c3e8ad76` no Hidro e `9d654f92-4550-4c72-a68e-7c8cdaf75a43` no Core.

As 16 etapas do `tools/verificar.ps1` passaram com o código final: 1434 testes, nenhuma falha.

Não coberto: clique com o mouse, outros tubos do projeto real, a sonda própria da Junção Ortogonal e o Tê com as duas pontas do ramal ligadas. **Conectar**, **Conectar e Alinhar** e **Alinhar 3D** não mudaram do `r05` para o `r09` e, na bancada, não foram repetidos. **Desconectar**, **Girar**, **Extensão de Tubo** e **Apagar Sistema** não mudaram e não foram repetidos.

## Verificação de 20/12/2026 na branch `refactor/desembaracar-hidro`

O build local posterior a `cc7a2b8` passou nos cinco casos de [integração em projeto temporário](../tests/nativo/LEIA-ME.md#integração-das-ferramentas-mep-sem-modelo-de-bancada) no Revit 2023, build `23.0.10.18`. O ensaio começou sem documento ativo. Conferiu os três tubos, a posição do elemento fixo, o alinhamento com preservação da primeira ligação, a recuperação após exceção e o inventário final. O projeto fechou sem salvar. A pasta temporária da sonda foi removida após a confirmação.

O recibo local `934b9aaccb904eb7b8e4587a4110165e` identificou os mesmos binários da compilação pelo MVID.

| Componente | MVID |
|---|---|
| Hidro | `94a767bb-6629-416e-8e38-00f27c606827` |
| Core | `5d0c5498-bdde-42a3-9bef-e6ba72347dd7` |

O WebView2 imprimiu quatro PDFs A4 a partir de uma página de teste isolada. A API anterior preservou paisagem por padrão e aceitou retrato. O memorial usou retrato mesmo com a preferência em paisagem. O ensaio conferiu restauração do fundo, bloqueio de impressão simultânea e nova exportação após a recusa de um recorte. A conferência visual do memorial completo em projeto real continua na homologação do pacote.

## Pendências funcionais preservadas

- **Projeto ativo:** a partir de 0.2.0, Estudos oferece o próprio projeto e vínculos diretos carregados. As origens podem ser lidas separadamente ou em conjunto, com fase/opção explícitas, IDs separados e prévia revisável. A prova nativa é registrada separadamente dos testes offline.
- **IFC:** aliases incompletos podem ocultar nomes e pavimentos; dados ausentes exigem revisão manual. Não inferir população zero de uma coleta vazia.
- **Diagnóstico:** leitura e relatório não equivalem à homologação automática da rede ou do dimensionamento.
- **Traçar Ramal:** protótipo; não oferece modelagem automática completa de banheiros. A extração inicial apresentava a prévia após a escolha do destino. A branch `feat/tracado-interativo` acrescenta prévia móvel e continuação; seu estado de validação está registrado abaixo.

## Homologação nativa necessária

Em uma sessão Revit 2023 de QA, instalar o Hidro e verificar coexistência com as outras disciplinas, carregamento da aba, abertura de Estudos, leitura dos vínculos e exportação dos memoriais. Na branch do ramal, repetir reta, 45°, cancelamento e falha com rollback. Preservar projetos de produção.

Nenhuma instalação na sessão de Revit aberta nem salvamento de projeto está incluído nesta separação.

## Verificações da extração

Resultados locais da `main`, em Release/.NET Framework 4.8:

| Verificação | Resultado |
|---|---|
| Build completo, inclusive RevitDir personalizado sem barra final | 0 erros e 0 avisos |
| Core | 216 aprovados |
| Loader | 40 aprovados |
| Interface Node | 74 aprovados |
| Instalação PowerShell 5.1 com arquivos simulados | 14 verificações aprovadas |
| Cálculos, catálogo, estado, memorial e CSS | SHA-256 idêntico à origem |
| Seis arquivos visuais dos memoriais | SHA-256 idêntico à origem |
| Revisão independente | Caminho das referências normalizado; botão ampliado para 74 DIP com teste de largura |

O teste de instalação verifica coexistência por sentinelas, preservação na reexecução, rejeição de SHA adulterado e rejeição do manifesto antigo renomeado. Não representa carga de assemblies dentro do Revit. O CI roda Core, interface e esse ensaio de instalação; Loader e build completo continuam locais porque precisam das referências do Revit.

## Branch feat/tracar-ramal

Após restaurar somente o protótipo nessa branch: build completo com zero erros/avisos, **230 testes Core e 40 Loader aprovados**. A interface permanece com os mesmos 74 testes e os arquivos de cálculo/memorial inalterados. O ramal acrescenta 14 testes geométricos; não foi homologado novamente no Revit com a identidade Hidro.

O pacote da main foi instalado em uma pasta temporária de QA, com os 30 arquivos do manifesto verificados por SHA-256. Essa cópia não é a pasta de Addins do Revit.

## Branch feat/tracado-interativo — R04

Implementação do commit `8326429`, com pacote R04 instalado e identidade de assembly `0.2.0.2514`. A instalação não comprova funcionamento do traçado dentro do Revit. Os registros anteriores permanecem como evidência das respectivas revisões.

O comando mantém uma sessão modeless: cursor acompanha a prévia, Espaço alterna rotas válidas, clique fixa o destino, ajuste retoma o cursor e confirmação cria a montagem. A continuação usa os IDs reais da ponta final após commit. O montador aceita até três tubos e dois cotovelos, conserva as verificações de DN, direção, declividade e conectividade e pode reverter a montagem inteira. Cada confirmação corresponde a um passo de Desfazer.

| Verificação offline da R04 | Resultado |
|---|---|
| Build Release | 0 erros e 0 avisos |
| Core | 298 aprovados |
| Loader | 40 aprovados |
| Interface Node | 87 aprovados |

**Validação nativa parcial em 13/11/2026, Revit 2023.** O harness R2 aprovou cinco casos: 45° final, início e central, continuação pela ponta real e falha provocada pela ausência de regra de cotovelo. As três alternativas chegaram ao destino com erro de 0 mm, DN 100 e declividade de 1%; início e central produziram três tubos e dois cotovelos, além da união à origem. Cada caso terminou com rollback, inventário e rede exatamente restaurados. A comparação ordena coleções; não arredonda valores nem acrescenta tolerância à igualdade.

Na interface foram observados movimento da prévia, zoom, clique que apenas fixa, alternância das três opções com Espaço, ajuste e Esc. Os snapshots de destino fixado e ajustado registraram o frame atual desenhado. Do movimento ao Esc, permaneceram os mesmos 22.102 elementos, 492 tubos, rede canônica, `IsModified=false` e SHA-256 do RVT QA. Após Esc, sessão, prévia e entrada estavam encerradas.

Em uma segunda sequência UI, **Confirmar e continuar** criou dois tubos e adotou a ponta real `892390:1`; a continuação reta foi confirmada por Enter, criando o terceiro tubo e encerrando a sessão. A auditoria dos snapshots confirmou DN 100, 1%, erro final máximo de `1,875 × 10⁻¹² mm`, preservação da ponta oposta e dos demais tubos existentes. Ctrl+Z retirou somente a última montagem; Ctrl+Y a restaurou. IDs e rede canônica coincidiram exatamente com os estados após a primeira e a segunda confirmação. A QA permaneceu aberta, `IsModified=true`, sem alteração do arquivo em disco.

O botão instalado no ribbon também foi exercitado: seleção da ponta `892401:1`, declividade de 1% e início da prévia. O snapshot registrou rota reta de 4.341,300 mm e frame atual desenhado. Esc encerrou essa nova sessão, preservando exatamente os 22.114 IDs e a rede de 495 tubos após Redo, inclusive as duas montagens anteriores. Os cinco casos de montagem e os cenários UI executados passaram; isso não elimina os limites abaixo.

Os três documentos originais conservaram suas descrições completas, versões, hashes de identidade, contagens e `IsModified=true` nos recibos comparados. O ensaio de montagem registrou zero evento `DocumentChanged` protegido. Nenhum salvamento foi solicitado; os snapshots UI não fornecem monitor contínuo nem hashes dos arquivos originais em disco.

Continuam pendentes repetição/tecla de confirmação mantida, Esc imediatamente após uma montagem na mesma sessão de continuação, pan com botão central, foco fora da vista, mudança de enquadramento durante o clique e outros ambientes de DPI. Esc em nova sessão após montagens existentes foi aprovado. A matriz distingue os critérios comprovados dos ainda pendentes em [TRACADO-INTERATIVO.md](TRACADO-INTERATIVO.md); o [resumo de evidência](testes/tracado-interativo-r04-20261113.json) contém resultados e SHA-256 dos 15 recibos locais, sem dados de produção.

## Branch feat/tracado-robustez — r37

Parte de `feat/icones-modelagem`. Este registro histórico refere-se ao pacote r37, identidade de assembly `0.2.0.2547`. O r38 (`0.2.0.2548`) foi instalado em 14/11/2026; em 16/11/2026 foi substituído pelo r39 (`0.2.0.2549`), cuja validação está registrada ao fim deste arquivo e no [estado do traçado](TRACADO-INTERATIVO.md). As versões anteriores permanecem disponíveis para rollback por `current.txt`.

O que mudou em relação à R04: escoamento da tecla mantida ao encerrar; Esc junto de uma confirmação pendente; barra posicionada no canto da vista; prévia em faixa com a curva real do tipo de tubo; prévia e clique sem depender do foco do teclado; redesenho com o foco em outro painel do Revit; log ligado no comando; captura assistida de ponta livre com ligação conferida; cartão no cursor, faixa de atalhos e alternativas tracejadas; motivo com medida quando não há rota; declividade sugerida pelo DN; conferência do alinhamento da ponta de origem; nova tentativa quando a origem é recusada; resultado da confirmação com família e tipo das peças; cartão que troca de lado nas bordas; barra e faixa que acompanham a vista. Uma revisão do código por camadas, com verificação cética de cada achado, apontou 14 defeitos corrigidos na r35: Enter depois do Esc, captura desatualizada depois do zoom, foco com o destino fixado, redesenho repetido sem rota, pontas na mesma posição, caixa de texto em edição, motivo de falha preso ao alternar, vista destacada, textos de motivo junto dos limites e teto do tracejado. Uma segunda revisão, sobre a r34 e essas correções, apontou 5 defeitos de gravidade baixa, corrigidos na r36: barra que voltava sozinha ao canto depois de arrastada, barra que crescia para fora da vista com o resultado, cartão fora da tela em vista estreita, aviso de declividade confirmado pelo Enter mantido e texto do ensaio reprovado cobrindo o motivo da reta. Uma terceira revisão, só sobre essas correções, apontou 4 defeitos, corrigidos na r37: o primeiro Enter da janela de declividade era ignorado a partir da segunda abertura, a barra com seis linhas era tomada por arrastada, o cartão podia passar da vista estreita e duas recusas empatavam na ordem de validação. Uma quarta revisão, sobre as correções da r37, não apontou defeito.

| Verificação offline da r37 | Resultado |
|---|---|
| Build Release | 0 erros e 0 avisos |
| Core | 336 aprovados |
| Loader | 48 aprovados |
| Interface Node | 87 aprovados |

**Validação nativa em 13/11/2026, Revit 2023, 200% de escala.** Os 54 cenários executados passaram: interação (Enter mantido, cliques rápidos, Esc após confirmar, pan, zoom durante o clique), foco (barra, Navegador, Propriedades, outro aplicativo, diálogo nativo), encerramento por troca de vista, troca e fechamento de documento e edição externa, curva real em dois tipos de tubo, captura com cinco recusas, três ligações com Desfazer e Refazer, uma falha com reversão exata, os textos sobre a planta e os achados da revisão do código. Dez defeitos foram demonstrados antes de corrigidos: Enter mantido reabria a ferramenta (R04), Esc logo após "Confirmar e continuar" perdia a montagem ou a tecla (r21), a planta não repintava com o foco em outro painel (r25/r26) e, na r34, um Enter depois do Esc ainda criava o ramal, o zoom com o cursor parado deixava na tela uma captura que o clique não aplicava, uma ponta recusada escondia a compatível na mesma posição e a vista tomava o foco de uma caixa de texto em edição; na r35, com o ensaio da curva reprovado, o texto do ensaio cobria o motivo do ramal reto; na r36, o primeiro Enter da segunda abertura da janela de declividade era ignorado e a barra com seis linhas ficava para trás quando a janela mudava.

A matriz por cenário, com o que foi entrada real e o que foi chamada pela API, está em [TRACADO-INTERATIVO.md](TRACADO-INTERATIVO.md); o [resumo de evidência](testes/tracado-robustez-r37-20261113.json) traz os SHA-256 dos 575 recibos distintos, em 626 referências. Nenhum documento foi salvo; a cópia de QA permaneceu aberta e modificada e o arquivo em disco não mudou.

Pendentes: outras escalas de tela e segundo monitor; vista destacada da janela principal, corrigida sem prova nativa; limite exato da luva e outros tipos e diâmetros; medição da coincidência da curva; captura de aparelhos, junção em tubo, reduções e ventilação.

## Revisão de código em 15/11/2026

Base revisada: `5865d7049609b8de90ee25db69149e28f5b81bc5`. As correções da confirmação de declividade por valor e do reposicionamento da barra estão presentes. A revisão de entrada, montagem e continuação não apontou outro defeito novo demonstrável.

Corrigida a retomada de **Ajustar destino**: o cursor armazenado é invalidado antes de retomar a prévia. Antes, um destino fixado pelo clique ou uma captura desligada pelo botão direito podia continuar na tela quando o cursor voltava ao mesmo pixel. O [roteiro de regressão](../tests/nativo/LEIA-ME.md#regressão-ajustar-destino-no-mesmo-pixel) verifica a recaptura sem depender de uma corrida entre clique e redesenho.

Na revisão de 15/11/2026, a verificação em cópia isolada teve build Release sem erros ou avisos; 352 testes Core, 48 Loader e 87 da interface aprovados. Naquela etapa não houve operação no Revit nem instalação. O rascunho da ligação de caixa sifonada/ralo permanece fora desta correção.

## Continuação e validação R39 em 16/11/2026

R39 instalada, assembly `0.2.0.2549`. Verificação offline final: **361 Core, 48 Loader e 87 interface**, total **496 aprovados**. O manifesto de 70 arquivos foi conferido. No Revit 2023, passaram continuação por clique/Enter/Confirmar, ajuste após falha com reversão exata, nova tentativa, Esc após criação, Desfazer por montagem, Refazer e ligação que encerra. A abertura pelo botão, seleção de ponta e declividade de 1% também foram exercitadas; os ícones permaneceram após reabrir o Revit.

A regressão do cursor no mesmo pixel e a preservação do primeiro pedido pendente passaram por chamadas API síncronas. Não comprovam o gesto físico completo nem o caminho de mensagens Windows. Permanecem pendentes clique triplo, Esc no instante exato da montagem e controle do segundo pedido após processar o primeiro. Um clique após arrastar a barra deixou captura móvel e o seguinte fixou; sem estado anterior, não se classificou defeito.

Foram comparados automaticamente 17 pares de inventário/rede em 33 recibos. Apenas a QA estava aberta na retomada: 492 tubos iniciais, quatro preparados e 498 finais, com duas montagens mantidas. A QA ficou modificada, sem traçado ativo; nenhum salvamento foi emitido. A data do RVT em disco é anterior ao ensaio; há hash final, mas não inicial para comparação. [Resultados e limites](testes/tracado-robustez-r39-20261116.md), [recibos e SHA-256](testes/tracado-robustez-r39-20261116.json).

## Pacotes r40 a r49 e entrada no repositório em 17/11/2026

Os pacotes r39 a r49 foram montados num clone de ensaio, fora deste repositório; os hashes de commit citados nos relatórios R39, R40 e R41 são desse clone. O mesmo código entrou neste branch em 17/11/2026, depois de conferido: build Release sem erros nem avisos, 362 testes Core, 48 Loader e 128 da interface aprovados; a interface e os ícones do branch são iguais, byte a byte, aos do r49 instalado (assembly `0.2.0.2559`). Em 17/11/2026 essas mudanças ainda não tinham passado por revisão adversarial. A imagem nova do cabeçalho de resíduos e o original do ícone de Estudos guardam, no próprio PNG, o registro de origem gravado pela ferramenta que os gerou; ele foi mantido, como nos originais dos outros ícones.

Relatórios: [R40](testes/tracado-robustez-r40-20261116.md), [R41](testes/tracado-esgoto-a-ui-r41-20261116.md), [bancada do esgoto-a](testes/bancada-esgoto-a-20261116.md), [preparação da retomada do Esc](testes/esgoto-a-preparacao-esc-visual-20261116.md) e [Estudos Preliminares R49](testes/estudos-arquitetura-populacao-20261116.md). Nesses relatórios o projeto de origem da bancada aparece como esgoto-a, e as famílias de terceiros, pela função.

## Ferramentas MEP, etapa 1, em 26/11/2026

Pacote de teste r79, assembly `0.2.0.7900`. É o r77 instalado (main + PR #6 + correção do joelho do Ventilar Ramal) mais a branch `feat/ferramentas-mep`, para não tirar do Revit diário o que ainda não está na main. A instalação atualizou o Loader com o Revit fechado. Na abertura, o Revit pediu confiança para o Loader do Hidro, e a escolha foi **Carregar uma vez**. Verificação offline: build Release sem erros; 841 testes Core e 72 Loader aprovados. Nos testes do add-in, 77 passaram e 33 falharam por ambiente, as mesmas falhas de antes da etapa: 30 carregam a API do Revit fora dele e 3 da Boca 3D dependem da escala da tela.

A [bancada das ferramentas MEP](../tests/nativo/ferramentas-mep/LEIA-ME.md) rodou com `-Alvo proprio` as execuções da etapa 1. O comando foi postado pela lista da faixa, com cliques reais guiados pelas linhas `pedido:` do log. `analisar.py --comparar` conferiu cada execução contra o recibo do plugin de referência medido em 25/11/2026: deslocamento de cada ponto e conector dos elementos do caso, com tolerância de 1 mm, peças criadas por categoria e tipo de peça, e ligações entre os papéis.

| Grupo | Execuções | Resultado |
|---|---|---|
| Conectar | E01–E04 | iguais: colineares; paralelos afastados (−500, −400, 0); fixo com 1% de declividade (−500, 0, −15); o L recusado com aviso |
| Conectar e alinhar | E06, E07 | iguais: paralelos afastados e móvel girado 15° em planta |
| Cadeias | E05, E33, E35, E36 | iguais; −300 e −600 mm em C32; E05 e E33 cancelados nos dois por falta de passos na bancada |
| Desconectar e Desconectar tudo | E08, E09, E34 | E08 e E34 iguais; no E09, a bancada cancelou os dois, por falta de passo |
| Alinhar 3D | E16 | igual: translada sem ligar |
| Girar | E17–E20, E27–E29, E47, E48 | iguais: 45°, 90° e 180° somando; recusa com as duas pontas ligadas; joelho de esgoto |
| Conectar no esgoto | E49 | inconclusivo: nos dois plugins o clique no aparelho não virou o elemento fixo |

Casos só do Hidro:
- **C60, tubo móvel fixado:** a ferramenta recusou com "O elemento está fixado. Desafixe e tente de novo." e o modelo ficou inalterado.
- **C61, pré-seleção com parede:** a parede foi ignorada e a cadeia ligou os três tubos (−300 e −600 mm).
- **C62, DN 100 e DN 75:** a ferramenta inseriu a redução do tipo de tubo e o tubo fixo encurtou 26 mm.

A tolerância angular foi lida de `PipeSettings.ConnectorTolerance` como 10° nos dois modelos. Isso confirma a leitura em radianos.

Não cobertos: Girar livre com valor digitado diferente de 90° e sentido horário; cadeia com peças já ligadas entre si dentro da seleção, corrigida na revisão final sem caso de bancada; outras escalas de tela. Nenhum documento foi salvo sobre a cópia QA. Para sair do Revit sem perguntas, `bancada.ps1 -Acao encerrar` gravou as duas cópias alteradas em `descartes`.

## Ferramentas MEP, etapa 2, em 26/11/2026

Uma sessão separada do Revit 2023 executou os comandos da etapa 2 em cópias dos modelos de bancada. Para cada tubo novo, o ensaio conferiu a ligação física, a direção do eixo, o comprimento reto a partir da saída e o diâmetro. Cada caso reverteu as alterações no modelo.

| Caso | Resultado no Hidro |
|---|---|
| E21–E24 · cotovelos | Na ponta voltada para −X, as quatro saídas seguiram +Z, −Z, −Y e +Y para cima, baixo, esquerda e direita. Cada cotovelo ligou o tubo existente a um trecho DN 100 de 500 mm. |
| E25 · extensão de tê | As duas bocas livres receberam um trecho DN 100 de 500 mm cada, nos sentidos +X e +Y. |
| E50 · extensão de aparelho | Na família de parede com uma boca DN 20 sem tubo ligado, o Hidro criou 500 mm de DN 20 em −X. O recibo de referência mostra a mesma direção e o mesmo comprimento com tubo DN 100. O requisito do Hidro é preservar o diâmetro da boca. |
| E67 e E70 · duas pontas livres | Em planta e na vista 3D ortográfica, os pontos projetados a 10% e 90% do comprimento escolheram extremidades opostas. A ponta livre oposta ficou na posição original. Um ensaio complementar acionou o prompt real de seleção do Revit por journal. No mesmo tubo, o clique em planta retornou o conector 0 e o clique em 3D ortográfica retornou o conector 1. As coordenadas de tela foram (541, 483) e (954, 582), respectivamente. |
| E68 e E69 · prumada | A saída lateral criou um trecho horizontal de 500 mm. O comando para cima recusou a ponta vertical e preservou os elementos e as ligações originais. |
| DN e roteamento | Um cotovelo DN 75 manteve o diâmetro e os 500 mm. A ausência de regra de cotovelo para o tipo de tubo resultou em recusa e preservou a geometria e as ligações. |
| Ponta de tubo e luva | A extensão em ponta livre criou uma ligação direta no tipo ensaiado. Em outro ensaio, a bancada montou uma união real DN 200 e verificou que o Hidro reconheceu as duas interfaces e a medida de 500 mm desde a saída da união. |

Os 14 ensaios nativos passaram. Para E21–E25, as seis origens, os vetores até as pontas livres, os comprimentos e os diâmetros medidos coincidiram com os recibos da referência.

Na compilação Release, passaram 920 testes do Core, 77 do Loader e 77 dos 110 testes do add-in, incluindo o contrato entre os itens da faixa e as classes de comando. As 33 falhas do add-in se reproduziram na R81 com os mesmos nomes e mensagens. Trinta ocorreram ao carregar a API nativa do Revit no processo de testes e três na verificação de pixels da janela de prévia 3D.

## Ferramentas MEP, etapa 3, em 26/11/2026

A bancada montou os tubos a partir das coordenadas, do tipo, do sistema e do DN registrados antes de cada comando da referência. Em cada uma das duas cópias de modelo, o Revit 2023 executou a operação com os pontos correspondentes aos cliques registrados. O ensaio conferiu todas as extremidades dos tubos, o DN, o tipo e a ligação física entre principal e ramal, e reverteu as alterações ao final de cada caso.

| Ferramenta | Ensaios | Resultado |
|---|---|---|
| Tê, com e sem declividade | E10, E11, E30, E40, E42, E43, E46 | Principal dividido em dois trechos e ramal ligado à junção. Inclui principal vertical, ramal inclinado e famílias de esgoto. |
| Tê a 45° em esgoto | E41 | O Hidro montou a junção de 45° e ligou os três tubos. A referência recusou a montagem nesse modelo. |
| Aparar ramal, com e sem declividade | E14, E15, E31, E44 | O cotovelo uniu os lados indicados, inclusive quando o ramal terminava antes da interseção. |
| Alinhar ramal, com e sem declividade | E12, E13, E32, E45 | O ramal chegou à altura prevista e continuou separado do principal. E32 reproduziu o desnível de 14 mm. |

Nos 15 ensaios com montagem de referência bem-sucedida, o maior desvio medido nos extremos foi de aproximadamente 0,001 mm, dentro do critério de 1 mm. A suíte local aprovou 935 testes do Core, 83 do Loader e 149 da interface web. Na suíte do add-in passaram 77 de 110. As outras 33 falhas coincidiram com a R81 nos nomes e nas mensagens.

Outros cinco ensaios passaram. A bancada verificou a integridade do modelo após as recusas por tubo fixado, eixos paralelos, ponta ocupada e deslocamento de conector vizinho. Verificou também que o tê preservou o vizinho ligado a uma extremidade da principal. Ao todo, foram 21 ensaios nativos aprovados. A preservação de uma tomada existente no corpo da principal segue sem ensaio físico porque os dois tipos de tubo usados na bancada não tinham regra de tomada.

## Ferramentas MEP, etapa 4, em 26/11/2026

O Revit 2023 passou em seis ensaios de Apagar sistema. A seleção vazia e a seleção de um tipo de sistema resultaram em zero exclusões. Selecionar uma instância de sistema diretamente removeu uma rede. Selecionar duas peças do mesmo sistema, com repetição de uma peça, também removeu uma rede. Três peças distribuídas entre dois sistemas removeram duas redes.

Um aparelho com bocas ligadas a dois sistemas também removeu as duas redes correspondentes. A bancada conferiu 151 membros e 349 referências físicas nesse cenário. Os tipos, as posições, as ligações e uma terceira rede permaneceram íntegros. O Revit excluiu com cada sistema um registro interno dependente. O comando verifica esses dependentes antes da exclusão e reverte uma cascata inesperada. Todos os cenários foram executados em cópias com reversão das alterações.

No sétimo ensaio, a bancada gravou um dado de usuário no registro dependente. O comando recusou a exclusão e a transação restaurou o sistema, os metadados e as ligações.

O instalador de teste R82 inclui o assembly `0.2.0.8200` do commit `f7cb2bb`. O instalador extraído do ZIP conferiu o manifesto com 167 arquivos e ativou os 23 itens da lista em um diretório simulado de suplementos. Uma sessão separada do Revit 2023 carregou os binários extraídos do pacote e aprovou os 21 cenários de ramal e os sete de exclusão de sistemas. O SHA-256 do ZIP é `0dc4481c18099729f0bc37329b97bfc72382c70a26e685efcc5fa9987641d648`.

## Tê com tomada lateral na R83 em 26/11/2026

Nos tubos Standard e UnMEP PVC Esgoto Série Normal, o Revit 2023 aprovou os seis casos do [roteiro de tomada etiquetada](../tests/nativo/ferramentas-mep/LEIA-ME.md#tê-em-principal-com-tomada-etiquetada). No caso Standard que falhava na R82, a tomada DN 50 conservou seu identificador, a etiqueta original e os dois membros da seleção salva. O desvio medido foi de 0 mm. A releitura das duas cópias após salvar, fechar e reabrir confirmou a documentação e as ligações físicas.

No ensaio adicional com uma tomada etiquetada em cada metade, o tipo Standard recusou o corte e preservou as duas etiquetas e a seleção. O UnMEP concluiu a montagem com ambas. A mesma DLL passou nas 21 regressões de ramal e nas derivações a 45° e 90° do Traçar Ramal.

O instalador de teste R83 contém a DLL `0.2.0.8300` ensaiada, MVID `513082dc-eac9-47f3-8f23-bffcca470c4d`. A atualização R81 → R83 em uma pasta isolada conferiu os 167 arquivos do manifesto e manteve a versão anterior. O SHA-256 do ZIP é `b43a8e0b51b2562a36e71535e429f9a36896ca0faca469c354ebd689a10108c8`.

## Identidade da rede no Tê e no Traçar Ramal na R84

Em 26/11/2026, o Revit 2023 executou os ensaios em cópias com a DLL `0.2.0.8400`, MVID `da1c81c6-fffa-4acb-9d11-272167cbe222`. Na cópia Standard reaberta, a rede original Sanitary 1 15 (894869) continha a principal 894867, a nova metade 894915, o ramal 894870 e o lateral 894873. A etiqueta 894904 continuava vinculada à tomada 894888, e a seleção salva tinha os mesmos membros. A variante com isolamento preservou seu tipo, espessura e comentários e passou no ensaio de desfazer e repetir. Foram exercitados o corte a 1.500 mm e as tomadas a 600, 1.500 e 2.400 mm. A bancada também aprovou 12 comparações de identidade e 21 regressões de geometria e ligações de ramal.

No Traçar Ramal, a rede selecionada permaneceu a mesma no término livre e nas duas direções de união entre redes distintas do mesmo tipo. Na partida do tubo isolado, a porta participante da caixa passou à rede de origem. As outras quatro portas preservaram suas atribuições e o acessório fisicamente separado permaneceu na antiga rede de destino. As chegadas no corpo da principal a 45° e 90° passaram tanto com trechos novos quanto com reaproveitamento da afluente. Os ensaios conferiram a rede das duas metades, os conectores, os vizinhos e a correspondência entre a prévia e a montagem. [Roteiro de verificação](../tests/nativo/ferramentas-mep/LEIA-ME.md#traçar-ramal-entre-redes-do-mesmo-tipo)

As curvas para cima, para baixo, para a esquerda e para a direita mantiveram o tipo de tubo, o tipo de sistema e a instância de rede da origem. O mesmo ocorreu nas extensões múltiplas e na extensão iniciada por uma conexão. Em um ensaio adicional do Traçar Ramal, origem e destino tinham tipos de tubo diferentes, e o trecho criado herdou o tipo da origem. Nas três alças de ventilação ensaiadas, os trechos de ventilação ficaram na rede de ventilação e a tubulação de esgoto manteve sua rede.

Na faixa do Revit 2023, Ferramentas MEP e Traçar Ramal exibiram a arte a 54 DIP. Nos dois cotovelos, a boca e o tubo de entrada ocupam o mesmo ponto. A saída do joelho aponta para cima ou para baixo. Os pixels nos controles coincidiram com os PNGs de 16, 32 e 128 px nas duas configurações ensaiadas. O instalador de conferência R84 passou na atualização da R83 em uma pasta isolada, com 170 arquivos no manifesto e 23 comandos no menu. O SHA-256 do ZIP é `c9ea30ea9515a86a62a3c6e8e9db9abfb11c7985896fea4e211d5b02c02edf31`.

## Faixa compacta e cotovelo para baixo na R85

No Revit 2023, a área de Modelagem passou de 444 para 384 DIP de largura. Traçar Ramal e Ventilar Ramal passaram de 104 para 80 DIP e Ferramentas MEP passou de 128 para 116 DIP. Os três exibiram imagens de 58 × 58 DIP. Em Ventilar Ramal, o desenho visível passou de 24 × 21 para 49 × 43 DIP e o nome passou a caber em uma linha. A seta de Ferramentas MEP acionou o menu com os 23 comandos.

O cotovelo para baixo segue a câmera do cotovelo para cima. A parede do tubo esconde o interior da saída inferior. Os controles da faixa exibiram os mesmos pixels dos PNGs aprovados para as duas direções nos três tamanhos. Os 90 testes do Loader passaram.

O instalador de conferência R85 passou na atualização da R84 em pasta isolada. Inclui o Loader ensaiado, MVID `440a2885-4a2c-4400-89c4-553a07d221f2`, e os mesmos binários funcionais da R84. O SHA-256 do ZIP é `da1436c3315dc29c3badc3b7970d55b15da1d6825f2d255f22178d430c0d8d76`.

## Faixa compacta sem Diagnóstico na R86

No Revit 2023, Estudos e One Click Modelling passaram de 104 para 80 DIP de largura. Os rótulos ficaram completos. A faixa apresentou cinco botões em dois painéis, e a seta abriu os 23 comandos de Ferramentas MEP. O botão Diagnóstico saiu tanto da configuração instalada quanto da definição de reserva. Os 90 testes do Loader passaram.

A atualização R85 para R86 passou em uma pasta isolada. A instalação ativou a faixa da R86, com o Loader de MVID `851f81c2-f4d1-4d1a-b2dc-1e18420a0665` e os mesmos binários funcionais e imagens dos botões que continuam na faixa. O SHA-256 do ZIP é `c9e445b3590569e47cb58b154342df52531b4b4651e497952539e41e94a736f0`.

## Menu Ferramentas MEP em duas colunas na R87

No Revit 2023 a 1920 × 1080, o menu exibe os 23 ícones de 40 × 40 DIP. Os grupos Conectar e Ramal ocupam a coluna esquerda com 13 comandos. Conexões e Sistema ocupam a direita com dez. O menu mediu 413,5 × 638 DIP. A bancada confirmou os 23 rótulos inteiros, os alvos do mouse, a navegação por teclado e a reabertura. Com uma área simulada de 300 × 540 DIP, a rolagem da coluna única mostrou por inteiro Apagar sistema.

Os 94 testes do Loader passaram. A atualização R86 para R87 passou em pasta isolada com o Loader de MVID `0a09b4be-7b4b-4260-b303-e5ff4ebffef7`. A configuração, as artes e os binários funcionais instalados conferem por SHA-256 com a R86. O SHA-256 do ZIP é `8e1be4de121417af524a82dd254cb7fcfadb03ed56acd15263efb8a658b59543`.

## Cotovelos e nomes do menu Ferramentas MEP na R88

O Revit 2023 exibiu os ícones de Cotovelo para Cima e Cotovelo para Baixo a 52 DIP de altura no menu. A largura visível passou de 25 para 32 DIP para ambos, com os quatro rótulos de cotovelo alinhados. A faixa ativa e o recurso de reserva concordam nos 23 títulos. Os 16 rótulos que precisavam de ajuste ganharam iniciais maiúsculas nas palavras principais.

O menu mostrou 13 comandos à esquerda e dez à direita, com os 23 nomes completos. Passaram os ensaios de clique, teclado, reabertura e rolagem em área estreita, além dos 103 testes do Loader. A atualização da R87 para a R88 passou em pasta isolada. O SHA-256 do ZIP é `bc706a2b2b433482100463982da18ca67b2102f899ce3764f80e646ecb237614`.

## Espaçamento do menu Ferramentas MEP na R89

No Revit 2023, as linhas do menu passaram a avançar 48 DIP dentro de cada grupo. As imagens dos dois cotovelos verticais ocupam quadros de 40 × 40 DIP e exibem 32 DIP de largura visível. A centralização dos desenhos reduziu o espaço branco entre os dois de 41 para 13 pixels na captura a 96 DPI. Os quatro rótulos dos cotovelos começam em X = 273,5 DIP.

A bancada conferiu os 23 comandos, os três separadores, a navegação, a reabertura e o modo com rolagem em janela estreita. Os 104 testes do Loader passaram. A atualização da R88 para a R89 passou em pasta isolada com o Loader de MVID `57d8448e-dddb-4438-a896-8fd7f24684d4`. O SHA-256 do ZIP é `182a1c1de3944cb0e9c19e325b6c009114ab3d0d3140c820761dbc5c518b7305`.

## Preservação de redes, etiquetas e foco do menu na R90

As dez rodadas funcionais passaram em cópias no Revit 2023. Entre as provas do Traçar Ramal, uma transferiu três terminais e preservou dez elementos na rede residual. Outra manteve o equipamento-base na rede do tubo selecionado. Uma recusa induzida no commit confirmou a reversão da tentativa de transferência.

No Tê Standard, a tomada, a etiqueta e a seleção salva permaneceram após reabrir a cópia. Uma sonda induziu a perda de uma tomada após o corte e confirmou sua classificação antes do commit. A conferência da etiqueta detectou a perda de um alvo, o deslocamento da cabeça e alterações de visibilidade, de cotovelo e de ponta livre nas linhas de chamada.

Ao limitar o popup real a 380 DIP, a lista passou para uma coluna e manteve o foco no comando. A seta para baixo continuou funcionando. Ao reabrir com espaço suficiente, o menu voltou às duas colunas.

Passaram 935 testes do Core, 105 do Loader e 107 da suíte do plugin. As três falhas de projeção em `JanelaBoca3DTests` também ocorrem na R83. A atualização da R89 para a R90 passou em pasta isolada. O SHA-256 do ZIP é `461a75386ce0db08a423e2c1f83d6b1a00b0d2c1a7ab8608e682e7980bf20f90`.

## Ajustes de proporção e espaçamento da faixa na R91

Os ícones de Traçar Ramal, Ventilar Ramal e Ferramentas MEP receberam uma redução de 5% sobre o tamanho calculado. Na sessão do Revit 2023, os quadros passaram de 58 para 55 DIP após arredondamento. O intervalo entre as áreas clicáveis de Ventilar Ramal e Ferramentas MEP passou de 0 para 8 DIP. A bancada confirmou os rótulos e a seta do menu.

Os 105 testes do Loader passaram. A atualização da R90 para a R91 passou em pasta isolada, com o mesmo conteúdo funcional e o Loader ensaiado, MVID `68622e73-f4e4-4440-b3dd-575dcb0f524b`. A instalação de conferência no Revit 2023 confirmou os 167 arquivos do manifesto. O SHA-256 do ZIP é `013f4451a24764dcb91925793e696a8a8a3a8cb51af55ea7872c204436909f8e`.

## Instalador, empacotador e CI em 01/12/2026

Base: `main` em `b1ae9c8`, mudanças sem commit na branch `chore/confiabilidade`. Nenhum pacote foi instalado na pasta do Revit e o Revit não foi aberto.

- `dotnet test` deixou de falhar em 30 casos de `PecasSanitariasTests` (`ModuleLoadException`): o xunit rodava o add-in num AppDomain próprio, onde a API do Revit não carrega. `tests/TrichesMEP.Hidro.Tests/xunit.runner.json` desliga o AppDomain.
- `instalar.ps1`: caminhos do manifesto com `/`, `:`, raiz, `..`, espaço, ponto no início ou no fim, nomes reservados (`NUL`, `COM1`...) e repetidos são recusados; extensões limitadas à lista também usada pelo `empacotar.ps1`. Loader e `.addin` gravados como `.novo` e trocados com `File.Replace`. A pasta da versão é conferida de novo depois de nomeada. Uma falha na troca de `current.txt` apaga a pasta nova e mantém a versão ativa. A limpeza apaga só arquivos do manifesto e recusa pastas com junctions.
- `empacotar.ps1`: recusa gerar pacote com nome ou extensão que o instalador recusaria; só apaga `_build`, `loader` e a própria pasta temporária, filhas diretas da saída.
- CI: acrescentados `scripts.tests.ps1`, `empacotar.tests.ps1` e o resumo do que fica fora do CI.

Resultados nesta estação (Revit 2023 instalado, fechado):

| Verificação | Resultado |
|---|---|
| `dotnet build` da solução | 0 erros; 4 avisos xUnit2031 já existentes |
| Core / Loader / add-in | 936, 106 e 111 aprovados |
| Interface | 149 aprovados |
| `scripts.tests.ps1` | 31 scripts lidos, 39 verificações |
| `instalar.tests.ps1` | 53 verificações (eram 17) |
| `empacotar.tests.ps1` | 10 verificações |
| `tests/nativo/testar-offline.ps1` | 0 falhas; 6 casos pulados por não haver Revit aberto |
| Pacote real de desenvolvimento | 167 arquivos, instalado em pasta temporária |

Não comprovado: o workflow alterado ainda não rodou no GitHub; instalação real com o Revit aberto (loader travado de verdade) e o instalador EXE (`testar-executavel.ps1`) não foram repetidos.

Depois do merge (`1126c0d`), o pacote `0.2.0_20261201_r94` (assembly `0.2.0.9401`, 167 arquivos) foi gerado sem `-Desenvolvimento` e instalado na estação do usuário com o Revit fechado, substituindo a r93 como versão ativa. A primeira tentativa foi recusada sem mudar nada: o `.addin` instalado pela release `v0.2.0-r91` tem CRLF (`a48f5b…`), e o instalador só conhecia a versão LF (`f5bb6d…`), que é a que todo pacote novo gera por causa do `eol=lf` do `.gitattributes`. `instalar.ps1` e `Instalacao.cs` passaram a aceitar os dois hashes; com isso a instalação trocou loader e `.addin` e manteve a r93. Abrir o Revit com a r94 (matriz de fumaça) fica com o usuário.
