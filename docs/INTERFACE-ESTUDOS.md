# Interface de Estudos Preliminares — 13/11/2026

Refinamento solicitado a partir do aplicativo local Recalque, referência `recalque-potavel_49.html`.

## Direção aplicada

- Seções com superfície própria e cabeçalho delimitado; títulos de 23 px e números de 16 px em selo de 36 px.
- Bricolage Grotesque em todo o texto da janela desde 17/12/2026 (antes, só no título; o corpo era Hanken Grotesk), reutilizada do arquivo local já distribuído com os memoriais. Nos memoriais, o texto segue em Hanken Grotesk, e a Bricolage fica no título da capa, nos títulos dos grupos de reservatórios e nos volumes das frações de resíduos, a 600 e 700.
- Campos de 15 px, controles com altura mínima de 38 px, intervalo de 12 × 14 px entre campos, valores de resumo de 28 px e unidades menores.
- Navegação lateral com seção atual; abaixo de 850 px, navegação horizontal. Identificação retrátil, recolhida inicialmente; o atalho de navegação a expande sem apagar os campos.
- Azul para água e verde para resíduos. Temas escuro e claro; foco de teclado visível.
- Imagem de reservatório e documento de 72 px no cabeçalho (56 px em áreas menores que 520 px).
- Janela solicitada de 1280 × 860 DIP: o comando limita à área de trabalho e abre com 85% desse tamanho; redimensionável até 780 × 520 DIP (ou o tamanho de abertura, se menor).

O espaço nativo de `LargeImage` do Revit permanece em 32 px. O preparo remove margens transparentes mantendo a proporção: Estudos passa de 25 × 21 para 30 × 27 px visíveis, Diagnóstico de 27 × 28 para 29 × 30 e Traçar Ramal de 24 × 26 para 29 × 30. Originais preservados. A imagem da janela é copiada para dentro de `ui`, raiz publicada pelo WebView2.

## Limites da alteração

O esquema do estudo, os coeficientes, o motor de cálculo, a coleta e o conteúdo dos memoriais não foram modificados neste refinamento. `estudos-impressao.css` conserva as regras anteriores completas e é carregado somente em `print`; desde 17/12/2026, pelo `@import` no topo de `memorial.css`, antes das regras do memorial. A capa e a logo dos memoriais permanecem intactas.

## Consulta de consumo e imagens

- Tabela retrátil com os 37 critérios existentes no catálogo do Recalque, busca sem distinção de acentos, fonte, unidade e base populacional. O critério personalizado continua disponível no formulário.
- Consultar ou filtrar não altera dados. “Usar critério” acrescenta uma parcela sem quantidade informada e preserva as parcelas e o consumo adotado existentes.
- 27 fotos WebP, extraídas byte a byte do Recalque local, disponíveis offline; 65 correspondências entre marca e volume. Proveniência e hashes em `reservatorios-assets/proveniencia.json`.
- A legenda informa quando a foto representa a linha de catálogo. Volumes sem imagem apresentam mensagem explícita; não recebem imagem aproximada. Não houve nova verificação dos catálogos dos fabricantes.
- A mudança de volume atualiza apenas a figura, preservando foco do seletor, quantidade e volume útil.

## Revisão, cálculo e memoriais

- **Consolidar.** Depois de consolidar, o ambiente que ficou de fora diz o que falta, e a população dos outros continua na tela. "Consolide novamente os ambientes" só aparece quando uma mudança posterior altera a conta. A unidade sem identificação ou com 5 dormitórios ou mais é cobrada até a população de resíduos ser adotada e justificada; aí o estudo fecha sem consolidar de novo.
- **Critério do dormitório.** O dormitório só aceita critérios contados por dormitório. O ambiente que era "Outra ocupação" volta a "Residência multifamiliar". O estudo salvo com o critério de outra ocupação mostra "Escolher…" e pede a escolha, menos com a população informada à mão, que não usa o critério.
- **Contagem de unidades.** **Usar contagem do modelo** devolve a contagem à arquitetura, que passa a ser seguida nas consolidações e trocas de origem. Digitar numa das faixas torna a contagem manual. **Aplicar população resíduos** não muda a contagem: ela continua a ser a da origem selecionada, na aba e nos memoriais.
- **Número recusado.** Digite sem ponto de milhar e sem sinal de menos: 2000 ou 7,5. O que a janela não aceita fica no campo, em vermelho, e o estudo sai preliminar até a correção, também no arquivo salvo e no memorial.
- **Valor adotado e modelo que muda.** O consumo e a população de resíduos adotados não acompanham o modelo. Quando ficam abaixo do estimado ou do que as unidades dão, a janela e os memoriais avisam, sem travar o estudo. Se a população veio de **Aplicar população resíduos** e a justificativa é a das unidades, eles avisam também quando ela fica acima, como ao trocar de torre ou ler um modelo menor. Com outra justificativa, o número maior é decisão do responsável e não gera aviso. Para atualizar, use **Aplicar consumo estimado** ou **Aplicar população resíduos** de novo, ou limpe a população adotada.
- **Ler de novo.** O ambiente que não mudou no modelo conserva a revisão e as correções, também no estudo salvo numa versão anterior e ao trocar o parâmetro de unidade. A área e a unidade que ninguém digitou acompanham a leitura. O ambiente sem uso que o nome diz ser dormitório recebe o uso e espera a revisão. A prévia diz quantos são novos, alterados e retirados. Só os alterados e os retirados pedem **Autorizar substituir correções adotadas**, a cada releitura.
- **Leitura do IFC.** A área, o nome, o número e o pavimento são lidos nas formas que o vínculo IFC do Revit 2023 grava. O ambiente só entra como dormitório quando o nome começa por "Dormitório", "Dorm.", "Quarto" ou "Suíte", com ou sem o número na frente; os outros ficam em "Classificar…".
- **Sugerido e adotado.** O tanque e o contentor que ninguém escolheu aparecem como sugestão do cálculo, na janela e nos memoriais. Para adotar, use **Adicionar tanque** ou **Adotar contentor manualmente**. A sugestão tem até 10 células no inferior e 3 no superior e no único; a configuração do responsável não tem limite.
- **Mais de uma origem.** Com a população pelo modelo, a conta usa só a origem selecionada. A janela e os memoriais dizem qual é e quais ficam guardadas. Só a selecionada pede revisão, consolidação ou releitura: a pendência da outra fica guardada e volta quando você a seleciona. Os memoriais listam só os avisos de leitura da selecionada. A conferência manual da leitura é uma só: ler ou reler qualquer origem pede para confirmar de novo quando a selecionada tem avisos. O estudo antigo, que soma as parcelas, continua a cobrar todas.
- **População de água.** Soma só pessoas. Refeição, veículo, animal, quilo de roupa e máquina aparecem na parcela com o próprio nome e contam no consumo.

## Verificação

- 87 testes Node aprovados, incluindo adoção explícita, preservação de dados manuais, inclusão pela tabela, correspondência das imagens, foco do seletor e emissão dos memoriais.
- Compilação Release sem erros ou avisos.
- Preparo dos ícones executado no PowerShell 5.1, determinístico; PNGs 16/32/128 com transparência.
- Inspeção em navegador: largura ampla e prévias reais em iframes de 1280, 780 e 390 px. Temas claro e escuro, navegação e cabeçalhos conferidos. Sem transbordamento horizontal da página; tabelas e navegação estreita têm rolagem própria.
- Contraste calculado sobre estilos renderizados: rótulos 9,52:1 no escuro e 5,83:1 no claro; ação principal 7,94:1 e 6,38:1. Avisos estáticos do detector misturavam regras de impressão e temas; as combinações renderizadas foram verificadas separadamente.
- Revisão independente corrigiu o caminho da imagem no host virtual e confirmou equivalência literal das regras de impressão anteriores.
- Revisão independente da tabela e das fotos corrigiu a substituição desnecessária do seletor ao mudar o volume. Sem demais regressões identificadas.
- Inspeção adicional: identificação abre, recolhe e conserva o texto; busca “residencial” retorna dois critérios; foto Fortlev 5.000 L carregada e legível na janela compacta. Tabela conferida no tema claro e reservatórios no escuro.

## Evidência nativa

Pacote R02 (`0.2.0.2512`, commit `3f87782`) carregado pelo loader instalado: três botões atualizados; clique no botão Estudos abriu a nova janela no Revit 2023. A fonte do projeto atual apareceu. Cinco documentos abertos foram preservados, sem salvar projetos. A inspeção da janela não equivale à validação do coletor de ambientes.

Pacote R03 (`0.2.0.2513`, commit `15d3bb6`) instalado com 70 arquivos conferidos por SHA-256 e `current.txt` apontando para `0.2.0_20261113_r03`. Loader e manifesto `.addin` idênticos foram mantidos. A abertura desta revisão no Revit ficou pendente: a inspeção da interface revelou seleção de origem de ramal em andamento num projeto do usuário, apesar de a Ponte informar janela livre. Nenhum comando foi enviado à Ponte e a operação em andamento não foi cancelada. O próximo clique em Estudos usa a revisão nova.

A prova de navegador não substitui o clique no botão instalado nem o teste do coletor dentro do Revit. Evidências nativas são registradas separadamente.
