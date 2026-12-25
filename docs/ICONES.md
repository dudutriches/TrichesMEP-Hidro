# Ícones e botões do Hidro

## Ícone do Analisar Shafts

O botão Analisar Shafts tem desenho próprio: um piso cinza e, sobre ele, o shaft no verde da família `Shaft_Sugerido_TrichesMEP`, aberto na frente, com dois tubos dentro, o de esgoto e o de ventilação, cada um com uma luva azul.

- **Script:** `tools/desenhar-icones-3d.ps1 -Icone analisar-shafts` desenha a cena com o traçador, a câmera e as rampas de azul e de cinza do Conectar Prumada. O verde tem rampa própria, em torno da cor da família (RGB 0, 150, 70). Para gerar os três tamanhos, siga o [README dos ícones](../src/TrichesMEP.Hidro/Icons/README.md).
- **Peso:** a arte de 128 px tem 977 DIP² de tinta no quadro de 45,6 DIP. Estudos, ao lado, tem 938 no mesmo quadro. A diferença equivale a 2% no tamanho do desenho, e o preparo não precisa de fator.
- **Tamanho na faixa:** o nome do botão pede duas linhas, porque numa só não cabe nos 80 DIP de largura. Com elas, a imagem de 48 DIP não cabe na altura do botão e deve aparecer a 32 DIP, como a do One Click Modelling. Nesse quadro, a tinta cai para 481 DIP². Ainda não conferido no Revit.
- **Leitura:** a 32 px, os dois tubos, as luvas e as paredes aparecem separados. A 16 px, ficam os dois tubos entre as paredes verdes.

O botão exige o Loader novo, então a instalação precisa de `tools\instalar.ps1 -AtualizarLoader`, com o Revit fechado.

## Vão igual entre os desenhos da Modelagem

Na conferência da r04 no Revit, o usuário pediu para padronizar o espaço entre Ventilação, Ferramentas MEP e Criar Junções.

- **A medição.** A automação de interface do Windows deu o quadro de cada ícone, e a tinta veio dos PNGs (alfa acima de 40). De Traçar Ramal a Criar Junções, os vãos entre os desenhos eram de 55, 47, 59 e 55 DIP. O conteúdo da Ventilação, alinhado à esquerda, ficava colado no One Click, 8 DIP à esquerda do ponto de equilíbrio. Os rótulos ficavam a 22,5, 14,5, 22 e 23,5 DIP uns dos outros.
- **A regra.** O vão entre os desenhos é o mesmo em toda a Modelagem: o de Traçar Ramal a One Click, 55 DIP. O passo entre os centros não serve de regra. O desenho da Ventilação é estreito, e passos iguais abririam 66 DIP depois dela.
- **A correção.** Em `EspacamentoFaixa.cs`, a Ventilação ganha 8 DIP de margem antes dela (`EspacoAntesDaVentilacao`) e passa a 77 DIP de largura (`LarguraVentilacao`). `AfastarDoBotaoAnterior`, em `ImagensFaixa.cs`, aplica a margem sempre a partir da original. Os vãos esperados são de 55, 55, 56 e 55 DIP, e os rótulos ficam a 22,5, 22,5, 19 e 23,5 DIP. Ferramentas MEP e Criar Junções andam 5 DIP para a direita, e o painel fica 5 DIP mais largo.
- **Os testes.** `BotaoCompactoTemLarguraCorrespondenteAoComandoNaFaixa` confere as larguras, e `VentilacaoGanhaOitoDipAntesSemAcumularAoReaplicar` confere a margem.
- **Ao mudar um ícone ou um rótulo da Modelagem**, meça de novo no Revit. Os dois valores dependem da tinta dos desenhos e da largura dos rótulos.

## Ventilação na faixa: largura e peso

Na conferência da r03 no Revit, o usuário achou o ícone da Ventilação grande demais. Ele também viu um vão entre Ventilação e Ferramentas MEP.

- **O vão.** O Revit alinha à esquerda o conteúdo das listas, e toda lista tinha 116 DIP de largura. Essa medida foi pensada para o rótulo longo de Ferramentas MEP. A Ventilação ocupa 60 DIP, então sobravam 56 DIP à direita dela. Somavam-se 8 DIP de margem antes de Ferramentas MEP, criada para o antigo botão Ventilar Ramal. A automação de interface do Windows mediu 64 DIP vazios nesse ponto, contra 20 DIP entre Ferramentas MEP e Criar Junções.
- **A correção do vão.** A Ventilação passa a ter 80 DIP, como os botões grandes, e a margem de 8 DIP sai de `ImagensFaixa.cs`. O vão fica com 20 DIP, igual ao que separa Ferramentas MEP de Criar Junções. Essas duas listas continuam com 116 DIP. Depois da r04, a Ventilação passou a 77 DIP, com 8 DIP de margem antes dela (seção anterior).
- **O peso.** Como a dos vizinhos, a arte de 128 px da Ventilação ocupava o quadro inteiro. Só que o terminal é um cilindro alto e cheio, e somava 1.663 DIP² de tinta no quadro de 52 DIP. Os vizinhos de mesmo quadro somam 926 (Traçar Ramal), 1.069 (Ferramentas MEP) e 803 DIP² (Criar Junções).
- **A correção do peso.** O fator 0,746 leva a tinta à mediana dos vizinhos: √(926 / 1.663). Fica em `$fatorFaixa`, de `tools/preparar-icones.ps1`, e vale só para a arte de 128 px. Depois do preparo, a Ventilação tem 937 DIP², e o desenho visível passa de 38 × 51 para 29 × 38 DIP. A dica expandida usa a mesma arte e também mostra o desenho menor.
- **O teste.** `DesenhoDaVentilacaoNaoPesaMaisQueOsVizinhosNaFaixa` falha se a Ventilação tiver mais tinta que o vizinho mais pesado.

A largura está no Loader, então a instalação precisa de `tools\instalar.ps1 -AtualizarLoader`, com o Revit fechado.

## Ícone da lista Ventilação

A lista Ventilação tem desenho próprio: um terminal de ventilação azul sobre um toco de tubo cinza, inspirado na foto de referência do usuário. Antes, a lista usava o mesmo desenho do item Ventilar Ramal, que continua com `ventilar-ramal`.

- **Peça:** corpo cilíndrico, 4 aletas em disco, nervuras verticais e chapéu cônico. O núcleo escuro aparece nas frestas e separa as aletas.
- **Vista:** frontal, sem ondas de ar, como o usuário pediu. A câmera fica a 8° de elevação, o ângulo da foto, e deixa ver um fio do topo das aletas.
- **Script:** `tools/desenhar-icones-3d.ps1 -Icone ventilacao` desenha a cena com o traçador e as rampas de cor do Conectar Prumada. Depois, rode `tools/preparar-icones.ps1 -SomenteAmpliados`.
- **Leitura:** a 52 DIP na faixa, as 4 aletas aparecem separadas a 200% e a 100% de escala. A 16 px, fica o vulto listrado do terminal.

## Menu Ferramentas MEP em 3 colunas

O menu Ferramentas MEP abre em 3 colunas quando há espaço. Conectar fica na primeira coluna, Ramal na segunda, e Conexões e Sistema na terceira. A coluna mais alta tem 10 comandos, contra 14 nas duas colunas da R87.

- **A divisão.** As colunas guardam grupos inteiros, na ordem do menu. Entre as divisões possíveis nos separadores, `OrganizarMenu`, em `ImagensFaixa.cs`, escolhe a que deixa a coluna mais alta com a menor altura. Um grupo novo entra nessa conta sem mudança no código.
- **Falta de espaço.** As 3 colunas exigem 3 vezes a largura da lista em uma coluna, mais 2 intervalos de 8 DIP. Essa largura tem de caber na faixa e na área útil do monitor. Sem ela, o menu usa as 2 colunas da R87. Sem espaço nem para 2, usa 1 coluna com rolagem.
- **Depois de montado.** Se as 3 colunas ainda passarem da tela, o menu tenta as 2 colunas da R87; se elas também passarem, volta a 1 coluna. Nas duas trocas, o foco do teclado fica no comando.
- **Antes do primeiro quadro.** Até a r05, as colunas eram montadas em prioridade `Loaded`, depois de o Revit desenhar o popup. Numa gravação da tela, a lista nativa, em 1 coluna, ficou visível por uns 67 ms antes das 3 colunas. Agora `MenuAberto` espera o `CompositionTarget.Rendering`. Antes do quadro, o Loader força o layout do popup, monta as colunas e refaz o layout, e o primeiro quadro já sai em colunas. Se o popup não aparecer em 30 quadros, o menu fica com a lista nativa.
- **O painel.** `ColunasMenuMep` recebe a lista de quebras em `QuebrasProperty`. Cada número é o índice do primeiro item de uma coluna nova. Nas 3 colunas, `ReservaProperty` e `LarguraReservaProperty` guardam as quebras e a largura das 2 colunas usadas nessa volta.

A mudança está no Loader, então a instalação precisa de `tools\instalar.ps1 -AtualizarLoader`, com o Revit fechado.

## Peso igual no menu Ferramentas MEP

Os desenhos compactos do menu Ferramentas MEP foram encolhidos até a quantidade de tinta do Tê, para que todos os itens tenham o mesmo peso visual.

**O problema.** O preparo encaixava o lado maior de cada desenho em 42,6 dos 44 DIP do quadro. Com isso, os desenhos largos e baixos, como Conectar, Tê e Aparar Ramal, pareciam menores. Os compactos, como Girar, Cotovelos, Extensão e Apagar Sistema, chegavam ao dobro de tinta: de 436 a 917 DIP².

**A regra.** O fator de cada ícone é min(1, √(600 / área de tinta)).
- A área conta os pixels com alfa acima de 40 na arte de 128 px. Ela é medida em DIP² no quadro do menu, que tem 44 DIP, ou 57,2 DIP nos cotovelos verticais.
- Alguns ícones usam o fator de outro: as versões com % usam o da peça base, e os giros de 45°, 90° e 180° compartilham um só fator. O mesmo vale para o par de cotovelos verticais.
- Os fatores ficam na tabela `$fatorMenuMep` de `tools/preparar-icones.ps1`.
- Só a arte de 128 px recebe o fator, porque é a única que o menu usa. Os PNGs de 16 e 32 px não mudam.

| Ícones | Fator |
|---|---|
| girar-45, girar-90, girar-180 | 0,830 |
| girar-livre | 0,855 |
| apagar-sistema | 0,809 |
| extensao | 0,851 |
| cotovelo-cima, cotovelo-baixo | 0,889 |
| cotovelo-esquerda | 0,893 |
| cotovelo-direita | 0,888 |
| alinhar-3-d | 0,950 |
| desconectar-tudo | 0,957 |
| te, te-declividade | 0,978 |

**O resultado.**
- Depois do preparo, cada item tem entre 436 e 624 DIP² de tinta. A conta não inclui o sinal de % das versões com declividade.
- O teste `DesenhosDoMenuMepNaoPassamDaTintaDoTe` falha se algum item passar de 640 DIP².
- A dica expandida mostra a mesma arte de 128 px, então o desenho nela também ficou menor.

## Botões principais 5% menores

Os ícones dos sete botões principais da aba ficam 5% menores que o tamanho que cabe no botão. O fator é `EscalaBotoesPrincipais`, em `ImagensFaixa.cs`.

- **Estudos, Analisar Shafts e One Click Modelling:** a imagem ampliada passa de 48 para 45,6 DIP. Quando nem 48 DIP cabem, o Revit mantém o tamanho nativo, como antes.
- **Traçar Ramal e as listas Ventilação, Ferramentas MEP e Criar Junções:** esta redução soma-se à de 5% que esses botões já tinham. Com o encaixe de 58 DIP do Revit 2023, a imagem passa de cerca de 55 para 52 DIP.

A largura dos botões continua em 80 DIP, e a das listas em 116 DIP. Os itens dentro das listas continuam com 44 DIP, e os cotovelos verticais com 57,2 DIP. A largura ficou porque, com 5% a menos nas listas, o rótulo "Ferramentas MEP" (de 88 a 95 DIP, conforme a fonte) e a seta ficariam no limite dos 110 DIP. Ainda não conferido no Revit.

## Ícone do Conectar Prumada

O item Conectar Prumada da lista Ventilação tem desenho próprio: a prumada com a boca aberta, a junção de 45°, o joelho de 45° encaixado e a ventilação descendo paralela, como na imagem de referência do usuário. A arte não veio do ImageGen. O script `tools/desenhar-icones-3d.ps1 -Icone conectar-prumada` desenha a cena em 3D e tira as cores das rampas medidas no [Tê aprovado](../src/TrichesMEP.Hidro/Icons/originais/te.png). No fim, ele imprime os percentis de cor da arte, para comparar com os do Tê. Para regenerar, rode o script e depois `tools/preparar-icones.ps1 -SomenteAmpliados`.

## Espaçamento das linhas na R89

Os comandos de Ferramentas MEP usam o mesmo passo de 48 DIP dentro de cada grupo. No menu, os desenhos de Cotovelo para Cima e Cotovelo para Baixo foram centralizados verticalmente em quadros de 40 × 40 DIP. A escala da arte de 128 px conserva a largura visível de 32 DIP alcançada na R88.

## Cotovelos e títulos de Ferramentas MEP na R88

Cotovelo para Cima e Cotovelo para Baixo usam 52 DIP de altura no menu. O recorte das margens transparentes laterais mantém os nomes alinhados aos demais. No Revit 2023, a largura visível dos dois desenhos passou de 25 para 32 DIP, próxima à dos cotovelos laterais.

Os nomes dos comandos usam iniciais maiúsculas nas palavras principais. Preposições, artigos e conjunções permanecem em minúsculas, como em “Conectar e Alinhar em Cadeia” e “Extensão de Tubo”.

## Menu Ferramentas MEP da R87

Os 23 comandos do menu usam imagens de 40 × 40 DIP na lista, a partir da arte de 128 px. O menu abre em duas colunas quando há espaço. Conectar e Ramal ficam à esquerda. Conexões e Sistema ficam à direita. Em uma janela estreita, o menu usa uma coluna com rolagem.

## Faixa de modelagem da R86

Os botões Estudos e One Click Modelling passaram de 104 para 80 DIP de largura. Estudos exibe a imagem a 48 × 48 DIP, e One Click Modelling exibe a sua a 32 × 32 DIP, com o nome em duas linhas. O painel de Estudos conserva o título completo.

A faixa ativa e a definição de reserva têm dois painéis, Estudos Preliminares e Modelagem. A retirada do botão Diagnóstico deixou cinco botões e o menu Ferramentas MEP com 23 comandos.

## Faixa de modelagem da R85

Traçar Ramal e Ventilar Ramal ocupam 80 DIP de largura cada um. Ferramentas MEP ocupa 116 DIP, com espaço para o indicador de abertura ao lado do rótulo. Os três exibem imagens de 58 × 58 DIP na faixa do Revit 2023. Ventilar Ramal usa o original com menos margem transparente e o rótulo em uma linha. O desenho visível cresceu de 24 × 21 para 49 × 43 DIP.

Ventilar Ramal deixou de ser um botão grande: no lugar dele está a lista Ventilação, com os itens Ventilar Ramal e Conectar Prumada. A lista ocupa 116 DIP de largura, como Ferramentas MEP, e tem o enquadramento dos menus de modelagem. O item Ventilar Ramal usa o desenho do Ventilar Ramal. A lista e o Conectar Prumada têm desenhos próprios, descritos no início desta página.

No cotovelo para baixo, a parede do tubo encobre a abertura na vista de cima. A borda curva obedece à mesma perspectiva do cotovelo para cima, e os dois ícones têm a entrada no mesmo ponto. A [prancha do menu](ferramentas-mep-icones.png) mostra as três resoluções.

## Faixa de modelagem da R84

No Revit 2023, o botão Traçar Ramal passou de 48 × 48 para 54 × 54 DIP de imagem. O menu Ferramentas MEP passou de 32 × 32 para 54 × 54 DIP, com 128 DIP de largura para manter o rótulo e a seta de abertura em uma linha. O Loader mede a imagem e o rótulo no controle ativo e reduz a imagem quando falta espaço.

Os 23 itens do menu continuam com os três tamanhos de imagem. Nos cotovelos verticais, a boca frontal e o tubo de entrada ficam na mesma posição. A saída do joelho gira em torno desse tubo e a seta indica o novo sentido. A [prancha do menu](ferramentas-mep-icones.png) mostra as variantes de 128, 32 e 16 px.

## Ampliação inicial da faixa

A branch `feat/icones-modelagem` amplia os três botões próprios de 76 para 104 DIP e o desenho visível de 32 para 48 DIP. A altura do botão permanece em 72 DIP. A margem vertical da imagem foi retirada para preservar o texto abaixo dela.

O ícone de Traçar Ramal reúne vaso com caixa acoplada, joelho, caixa sifonada e tubo de saída. A [arte original](../src/TrichesMEP.Hidro/Icons/originais/tracar-ramal.png) tem 1254 × 1254 pixels e transparência. Foi criada com `image_gen`; o [prompt](../src/TrichesMEP.Hidro/Icons/originais/tracar-ramal.prompt.md) acompanha o arquivo. O script existente prepara variantes de 16, 32 e 128 pixels.

A faixa carrega 128 pixels, com escala lógica inicial de 32 DIP. O controle visual local apresenta essa fonte em 48 DIP com proporção preservada. Isso evita o recorte observado ao fornecer diretamente uma imagem de 128 DIP ao botão nativo. A imagem pequena e a ilustração do tooltip permanecem independentes.

## Verificação em 13/11/2026

- A primeira tentativa de alta resolução foi reprovada visualmente por recorte. O instalador R05 foi bloqueado; seu pacote ficou preservado para rastreabilidade.
- A escala corrigida de 32 DIP passou nos 44 testes do Loader e na conferência visual dentro do Revit 2023.
- O ensaio nativo R8 ampliou as três imagens para 48 × 48 DIP. Cada imagem ficou dentro do botão de 104 × 72 DIP; todos os rótulos permaneceram dentro dele e abaixo da imagem, sem sobreposição.
- R8 preservou as fontes, os bindings, os comandos, a largura dos botões e os documentos. Nenhum documento emitiu `DocumentChanged`; nenhum salvamento foi solicitado.
- A conferência visual CUA aprovou os três desenhos de 48 DIP, completos e com rótulos legíveis. Sair para a aba Arquitetura e retornar ao Hidro preservou o tamanho ampliado.
- O ensaio R9 executou a fonte real de `ImagensFaixa.cs` do commit `3893d1e`, ligada a um helper da sessão. O controlador preserva 48 DIP também ao recolher para guias e expandir novamente. A conferência visual e o inspector somente leitura confirmaram 48 × 48 DIP nos três controles após esse ciclo. A preferência original de navegação da faixa foi restaurada.
- O Loader final passou em **48 testes**. O pacote R07 compilou sem erros; houve avisos NU1900 porque a consulta de vulnerabilidades do NuGet estava indisponível. Seus 70 arquivos foram verificados por SHA-256.

Esses ensaios aplicam o visual à sessão atual. Não substituem a instalação permanente nem comprovam a inicialização do novo Loader após reiniciar o Revit. Os recibos completos permanecem fora do Git por conterem inventários de documentos.

## Instalação

O usuário escolheu manter o Revit aberto. A instalação permanente exige fechar o Revit, pois o Windows mantém o Loader carregado e bloqueado. O instalador preparado faz backup do Loader, do manifesto e de `current.txt`, verifica os hashes e usa o instalador existente com atualização explícita do Loader. Ele não fecha nem salva documentos.

Pacote local: `artifacts/qa-0.2.0-r07/0.2.0_20261113_r07`, assembly `0.2.0.2517`. Executar `artifacts/qa-0.2.0-r07/Instalar-R07.ps1` somente com o Revit fechado. O controlador aplicado à sessão atual dura até o encerramento desse processo; a instalação em disco continua na R04 até executar o instalador.

O [resumo de evidência](testes/icones-48dip-20261113.json) registra medidas, hashes e limites. O carregamento do novo Loader no próximo início do Revit e outros ambientes de DPI permanecem pendentes.
