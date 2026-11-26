# Validação da separação

Este registro trata da extração de TrichesMEP Hidro em 13/11/2026. Provas históricas do TrichesMEP não substituem testes da nova distribuição.

A revisão visual posterior está em [ICONES.md](ICONES.md): botões de 104 DIP, imagens de 48 DIP, 48 testes do Loader aprovados e conferência nativa de troca de abas/recolhimento. O pacote R07 está preparado; a instalação permanente aguarda o fechamento do Revit por escolha do usuário.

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
| Desconectar e Desconectar tudo | E08, E09, E34 | iguais |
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
