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

Parte de `feat/icones-modelagem`. Pacote r37, identidade de assembly `0.2.0.2547`. Desde 14/11/2026 o instalado é o r38 (`0.2.0.2548`), com o traçado contínuo ainda sem validação nativa ([estado](TRACADO-INTERATIVO.md)). A r37, a R04 e a r07 continuam na pasta de versões para rollback (basta gravar o nome da versão em `current.txt`).

O que mudou em relação à R04: escoamento da tecla mantida ao encerrar; Esc junto de uma confirmação pendente; barra posicionada no canto da vista; prévia em faixa com a curva real do tipo de tubo; prévia e clique sem depender do foco do teclado; redesenho com o foco em outro painel do Revit; log ligado no comando; captura assistida de ponta livre com ligação conferida; cartão no cursor, faixa de atalhos e alternativas tracejadas; motivo com medida quando não há rota; declividade sugerida pelo DN; conferência do alinhamento da ponta de origem; nova tentativa quando a origem é recusada; resultado da confirmação com família e tipo das peças; cartão que troca de lado nas bordas; barra e faixa que acompanham a vista. Uma revisão do código por camadas, com verificação cética de cada achado, apontou 14 defeitos corrigidos na r35: Enter depois do Esc, captura desatualizada depois do zoom, foco com o destino fixado, redesenho repetido sem rota, pontas na mesma posição, caixa de texto em edição, motivo de falha preso ao alternar, vista destacada, textos de motivo junto dos limites e teto do tracejado. Uma segunda revisão, sobre a r34 e essas correções, apontou 5 defeitos de gravidade baixa, corrigidos na r36: barra que voltava sozinha ao canto depois de arrastada, barra que crescia para fora da vista com o resultado, cartão fora da tela em vista estreita, aviso de declividade confirmado pelo Enter mantido e texto do ensaio reprovado cobrindo o motivo da reta. Uma terceira revisão, só sobre essas correções, apontou 4 defeitos, corrigidos na r37: o primeiro Enter da janela de declividade era ignorado a partir da segunda abertura, a barra com seis linhas era tomada por arrastada, o cartão podia passar da vista estreita e duas recusas empatavam na ordem de validação. Uma quarta revisão, sobre as correções da r37, não apontou defeito.

| Verificação offline da r37 | Resultado |
|---|---|
| Build Release | 0 erros e 0 avisos |
| Core | 336 aprovados |
| Loader | 48 aprovados |
| Interface Node | 87 aprovados |

**Validação nativa em 13/11/2026, Revit 2023, 200% de escala.** Os 54 cenários executados passaram: interação (Enter mantido, cliques rápidos, Esc após confirmar, pan, zoom durante o clique), foco (barra, Navegador, Propriedades, outro aplicativo, diálogo nativo), encerramento por troca de vista, troca e fechamento de documento e edição externa, curva real em dois tipos de tubo, captura com cinco recusas, três ligações com Desfazer e Refazer, uma falha com reversão exata, os textos sobre a planta e os achados da revisão do código. Dez defeitos foram demonstrados antes de corrigidos: Enter mantido reabria a ferramenta (R04), Esc logo após "Confirmar e continuar" perdia a montagem ou a tecla (r21), a planta não repintava com o foco em outro painel (r25/r26) e, na r34, um Enter depois do Esc ainda criava o ramal, o zoom com o cursor parado deixava na tela uma captura que o clique não aplicava, uma ponta recusada escondia a compatível na mesma posição e a vista tomava o foco de uma caixa de texto em edição; na r35, com o ensaio da curva reprovado, o texto do ensaio cobria o motivo do ramal reto; na r36, o primeiro Enter da segunda abertura da janela de declividade era ignorado e a barra com seis linhas ficava para trás quando a janela mudava.

A matriz por cenário, com o que foi entrada real e o que foi chamada pela API, está em [TRACADO-INTERATIVO.md](TRACADO-INTERATIVO.md); o [resumo de evidência](testes/tracado-robustez-r37-20261113.json) traz os SHA-256 dos 572 recibos. Nenhum documento foi salvo; a cópia de QA permaneceu aberta e modificada e o arquivo em disco não mudou.

Pendentes: outras escalas de tela e segundo monitor; vista destacada da janela principal, corrigida sem prova nativa; limite exato da luva e outros tipos e diâmetros; medição da coincidência da curva; captura de aparelhos, junção em tubo, reduções e ventilação.
