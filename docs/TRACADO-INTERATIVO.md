# Traçado interativo

Consulte o [uso atual](#uso) para escolher a origem, [ligar a uma ponta ou boca livre](#captura-de-ponta-livre) e [desfazer trechos](#desfazer-trecho).

## Histórico de ensaios

Estado em 16/11/2026: pacote **r39 instalado**, assembly `0.2.0.2549`, baseado em `feat/tracado-robustez`. O traçado contínuo foi exercitado no Revit 2023: clique, Enter e Confirmar criam e continuam pela ponta real; a ligação a outra ponta encerra. Também passaram reversão após falha, ajuste, nova tentativa, Esc após criar e Desfazer/Refazer. O [relatório R39](testes/tracado-robustez-r39-20261116.md) distingue entrada UI, chamadas API e limites, com [33 recibos e hashes](testes/tracado-robustez-r39-20261116.json). As matrizes r20–r37 e R04 abaixo permanecem históricas; não foram repetidas integralmente.

Correção de 15/11/2026 incluída na R39: **Ajustar destino** invalida o cursor do último quadro. O ensaio API síncrono dentro do Revit comprovou a recaptura no mesmo pixel sem criar elementos. O gesto completo por mouse continua pendente, conforme o [roteiro de regressão](../tests/nativo/LEIA-ME.md#regressão-ajustar-destino-no-mesmo-pixel). Também faltam clique triplo, Esc no instante exato da montagem e pedidos pendentes pelo caminho de mensagens Windows, com controle após processar o primeiro pedido.

Pacotes seguintes, todos de 16/11/2026: o r40 corrige o primeiro clique depois de arrastar a barra ([R40](testes/tracado-robustez-r40-20261116.md)); o r41 corrige o Esc logo depois do Confirmar da barra ([R41](testes/tracado-esgoto-a-ui-r41-20261116.md)). Uma [bancada na cópia do esgoto-a](testes/bancada-esgoto-a-20261116.md) recebeu dez ensaios pela API no r40. Do r42 ao r49 mudaram só os Estudos Preliminares e os ícones da faixa ([Estudos R49](testes/estudos-arquitetura-populacao-20261116.md)). O instalado em 17/11/2026 é o r49, assembly `0.2.0.2559`.

Em 17/11/2026 o branch passou a criar cada curva com 45° exatos entre os dois tubos, e não 45° em planta, e a montagem passou a conferir esse ângulo (seções "Rotas e precisão" e "Captura de ponta livre"). Essa mudança entra no pacote r51 e ainda não tem prova nativa.

Em 19/11/2026 entraram as correções da análise de remendos (achados 21 a 29): o Esc no escopo encerra também com a entrada suspensa, e o portão dos pedidos passou ao Core (`EstadoTracadoRamal.Pedir`); o motivo sem rota sai de `TentarCalcular`; as recusas da captura têm ordem fixa; só a recusa da montagem de ensaio tira as rotas a 45°; a recusa da origem cita o limite de 0,81°; o aviso da montagem recusada depois do Esc só fecha pelo botão. O harness nativo foi ajustado aos nomes novos sem ser compilado.

Pacote de 19/11/2026: **r52 montado, não instalado**, `0.2.0_20261119_r52`, assembly `0.2.0.2562`, de `34cc00f` com `-Desenvolvimento` (ângulo exato de 17/11 e correções de 19/11). Manifesto com 71 arquivos conferido por SHA-256; versão informativa `0.2.0+34cc00f`; loader sem mudança de fonte desde o r38. O número r51 ficou de fora porque pode existir no outro computador, montado de `01dc3f3`, e cada pasta de versão é imutável. A instalação continua só na hora da prova nativa ([plano de 17/11](superpowers/plans/2026-11-17-angulo-exato-das-conexoes.md), Task 5, com r52 no lugar do r51), que deve cobrir também o Esc com a entrada suspensa e a ponta desalinhada em planta dentro dos 0,81°.

Em 22/11/2026, o pacote **r53 instalado** (`0.2.0_20261120_r53`, assembly `0.2.0.2563`, de `3b47e97`) passou pelos ensaios de traçado na cópia QA deste computador. Na planta "Toilet Room", o cursor capturou a ponta livre, o clique fixou o destino e Enter ligou os tubos e encerrou a sessão. Pela API, a primeira pressão antes de desenhar a prévia fixou o destino. Uma segunda pressão enquanto a primeira estava pendente preservou o primeiro ponto e, após o desenho da prévia, a confirmação criou uma única montagem e continuou pela ponta nova. Uma mensagem de Esc durante a montagem preservou o trecho e encerrou a sessão. A troca para a vista 3D e a edição externa encerraram o traçado com o aviso de cada caso e zero montagens. Pela faixa, a seleção de uma ponta de DN 100 abriu a janela de declividade no centro da tela com 1% sugerido e iniciou a sessão pela ponta escolhida. Recibos locais `h53-71` a `h53-113`.

Pela API do Revit, também passaram a continuação em ponto livre, as recusas por diâmetro e sistema e a recusa de origem desalinhada. O tipo sem curva permitiu apenas a reta. A conferência dos 45° entre tubos montados e a do Esc com a entrada suspensa seguem pendentes do plano de 17/11.

## Uso

### Escolher a origem

Abra uma planta de piso em um projeto editável e clique em **Modelagem → Traçar Ramal**. Use elementos sem fixação das redes de esgoto sanitário, águas pluviais ou ventilação. Se você pré-selecionar um único elemento com apenas uma ponta ou boca livre compatível, o comando parte dela.

- **Ponta de tubo.** Clique perto da extremidade livre de um tubo reto com nível de referência. O ramal mantém o DN do tubo. Na ponta alta, o traçado começa contra o escoamento.
- **Boca de peça.** Clique perto da boca horizontal livre de uma conexão, acessório, caixa sifonada, ralo ou aparelho. O ramal mantém o DN dessa boca. Com várias bocas circulares livres, vale a mais próxima em planta. Se houver empate, aproxime o clique da boca desejada. Bocas sobrepostas em planta não se distinguem pelo clique.
- **Corpo da principal.** Clique onde o tubo tem queda definida e há espaço para a derivação dos dois lados. Na barra, ajuste o DN do ramal para um valor igual ou inferior ao da principal.

Ao partir de uma **saída** de peça, desenhe a favor do escoamento. Uma **entrada** exige **Contra o escoamento** e o traçado sobe em direção ao cursor. Em uma boca bidirecional, o sentido inicial acompanha a inclinação da boca. Se estiver nivelada, o desenho começa subindo na ventilação e descendo no esgoto ou nas águas pluviais. Confira a inclinação sugerida antes de iniciar a prévia.

### Ligar ou continuar

Aponte para uma [ponta ou boca livre](#captura-de-ponta-livre), para o corpo de outra principal ou para uma [prumada vertical](#chegada-na-prumada-vertical) do mesmo sistema. Confira o destino e as peças na prévia. O primeiro clique fixa a ligação. Um segundo clique, **Enter** ou **Confirmar** conclui a montagem e encerra a sessão.

Em ponto livre, o clique esquerdo cria o trecho e continua pela nova ponta. Para fixar um ponto sem capturar um destino próximo, clique com o botão direito. Use **Ajustar destino** para voltar à prévia móvel.

### Desfazer trecho

Com a sessão aberta, **Desfazer trecho** remove o último lance e as conexões criadas com ele. A prévia retoma a origem, a inclinação e o sentido anteriores. O botão vale desde o primeiro lance quando você parte da ponta livre de um tubo ou da boca livre de uma peça. Ao desfazer, a boca volta a ficar livre, sem mover a peça nem desligar as outras bocas.

Quando o primeiro lance divide a principal, o botão só vale a partir do segundo. Para desfazer a própria derivação, encerre a sessão e use **Ctrl+Z** no Revit até voltar ao estado desejado.

## Uso nos pacotes anteriores

### Captura e janela na r56

Ao apontar para o corpo de uma principal, uma ponta incompatível de outro tubo pode estar dentro do mesmo raio do cursor. Quando o eixo da principal está mais perto e oferece um encaixe, a prévia mostra a junção. Uma ponta compatível continua com prioridade. No empate ou quando o cursor está sobre a própria ponta, o traçado conserva a escolha da extremidade. O botão direito permite traçar até um ponto livre.

O cartão azul acompanha a junção conferida pelo Revit. Quando a rota esbarra em uma diferença de cota, a orientação começa pelo ajuste estimado em centímetros e identifica a referência da medida. Em uma vista baixa, a rolagem alcança tanto o motivo quanto as ações da janela.

Na cópia do Canteiro Urbitá, o cursor estava sobre a principal DN 75 e havia uma ponta incompatível de outro tubo a 1,5 cm do eixo. A r55 recusava a ponta e ocultava a junção. Na r56, o Revit prolongou o mesmo DN 50 em 3,8 cm e montou uma junção de 45°. As três bocas estavam ligadas, a ligação de montante ficou no lugar e a ponta vizinha continuou livre. A reversão do ensaio restaurou a rede. A janela também passou pela conferência de cinco tamanhos a 100% e 200% de escala.

### Janela flutuante da r55

A barra e o cartão apresentam comprimentos, quedas, cotas e ajustes em centímetros. O corte usa a mesma unidade e o nível do tubo de origem como referência. Por exemplo, uma diferença de 15 mm aparece como **1,5 cm**. Inclinações continuam em porcentagem e giros em graus. No campo **DN do ramal**, digite **50** para DN 50. Ao ligar a uma principal, a barra identifica os dois diâmetros, por exemplo **Ramal DN 50 · Principal DN 75**. A próxima ação aparece no topo. O azul identifica o estado do traçado e o botão Confirmar. Um aviso em âmbar explica o ajuste quando a conexão precisa de revisão.

Na cópia do Canteiro Urbitá, a prévia fixada da r55 mostrou um ramal DN 50 chegando à principal DN 75 com 145 cm em planta, queda de 2,9 cm e cota final de −27,4 cm. A leitura pela Ponte conferiu a janela e seus botões, encerrou a prévia e verificou que a rede continuou idêntica. A renderização WPF também foi conferida em seis estados.

### No pacote r54 de desenvolvimento

A versão em desenvolvimento abre a escolha de inclinação antes da seleção do tubo. Em 22/11/2026, uma cópia do Canteiro Urbitá passou por ensaios com a família UnMEP_CON_ESGPLUV_SN_Te_Juncao. O Revit montou derivações no corpo de uma principal DN 75 já ligada nas duas pontas, com saída e chegada a 45° e 90°, e chegada de DN 50 nos dois ângulos. A conferência mediu a inclinação do braço e verificou as três ligações físicas e as ligações anteriores da principal. Outra chegada DN 50 usou uma afluente a 2%. A prévia indicou 1,28° de giro na junção e o trecho montado atingiu 3%, preservando os 2% da afluente. Um único ramal também foi ligado entre os corpos de duas principais, por duas junções de 45°. Em um cenário com a afluente baixa, a prévia indicou a elevação necessária em milímetros. Os nove ensaios rodaram pela API em cópia descartável. O pacote r54 de desenvolvimento está ativo no Revit 2023 deste computador, com identidade de assembly 0.2.0.2564.

Na prova nativa do desvio vertical em 22/11, a cópia reproduziu o último DN 50 do Urbitá com o mesmo sistema, cotas, direção e família do joelho de montante. Faltavam 38,43 mm até o eixo da DN 75 em planta e havia 109,44 mm de excesso de cota. O Revit confirmou dois joelhos de 45°, uma diagonal útil de 122,80 mm entre as bolsas e as três bocas da junção. O tubo de entrada conservou o ID e a ligação fixa. A prova de prévia conferiu as faces trianguladas e as arestas das instâncias reais antes de reverter a montagem. Pelo botão Traçar Ramal da r54, após confirmar a inclinação e selecionar a extremidade do DN 50, o contato do cursor com o DN 75 exibiu as duas famílias e o perfil antes de fixar o destino. O quadro desenhado continha 1.717 triângulos de peças e a cópia tinha zero elementos novos. Um clique fixou a rota. Enter executou uma única montagem, com duas curvas e a junção fisicamente conectadas, preservando a extremidade fixa. Em ensaio separado pela API da r54 instalada, o traçado partiu do corpo da DN 75 em direção ao aparelho. O Revit ligou o DN 50 a 45°, com queda de 2% para a principal, e deixou a ponta alta livre para continuar o traçado. O próximo gesto de 600 mm partiu dessa ponta. Os dois vizinhos da principal permaneceram no lugar, e a reversão do ensaio restaurou a rede da cópia.

1. Abra **Traçar Ramal** na planta. **Manter inclinação do tubo selecionado** usa a queda real do tubo. **Escolher inclinação** permite digitar o percentual com vírgula ou ponto. Deixe **DN do ramal (mm)** em branco para usar o diâmetro do tubo selecionado ou informe um DN menor para uma derivação no corpo. Para desenhar da principal em direção ao aparelho, marque **Desenhar contra o escoamento**. O desenho sobe em direção ao cursor e a água escoa de volta para a principal. Clique em **Selecionar tubo**. Após a seleção, o comando pede confirmação se a inclinação informada estiver abaixo da usual para o DN.
2. Clique perto de uma ponta livre para prolongar o tubo no sentido dessa ponta. Para começar uma derivação, clique no corpo de um tubo reto e mova o cursor para o lado desejado. A cota do corte vem do eixo do tubo. Deixe espaço entre o corte e as duas extremidades para a peça e os trechos mínimos. O clique a menos de dois diâmetros da extremidade vale como ponta. Um tubo plano precisa de inclinação informada para sair pela ponta: com **Manter inclinação do tubo selecionado**, o comando pede o valor. Na ponta alta de um tubo com queda, ele oferece desenhar contra o escoamento. Para derivar no corpo, a principal precisa ter queda suficiente para definir o sentido do escoamento.
3. Aponte para o destino. A ponta livre tem prioridade na captura. Com DNs diferentes, a prévia ensaia uma transição se o DN aumentar no sentido do escoamento. No corpo de outro tubo, a prévia procura uma junção de 45° ou um tê de 90° a favor do escoamento. A principal precisa pertencer ao mesmo sistema e ter DN igual ou maior que o do ramal. A montagem depende das conexões disponíveis para esses diâmetros no tipo de tubo.
4. Ao tocar a principal em planta, leia o cartão junto ao cursor. Uma junção solta em âmbar indica uma **proposta de contato**. O cartão identifica a família candidata e o motivo que impede fechar a rota. Se o tipo de tubo não fornecer uma peça compatível, o cartão informa a falta. Nesse contato, **Confirmar** fica desabilitado. Mova o cursor ao longo da principal ou escolha outro destino.
5. Quando o cartão mostrar o **nome e as medidas da rota**, confira a inclinação, a queda e o giro indicado para a conexão. A prévia usa a geometria das famílias do Revit, incluindo os joelhos e a junção que o tipo de tubo cria. Na ligação a uma principal, o Revit faz e reverte uma montagem de ensaio para conferir o encaixe. **Espaço** alterna as rotas disponíveis. Em ponto livre, um clique cria o trecho e o traçado continua pela ponta nova. O **botão direito** fixa o destino sem criar, para conferir antes. Ao ligar a outra tubulação, o primeiro clique fixa e o segundo, ou **Enter**, liga e encerra a sessão. **Ajustar destino** volta à prévia e **Esc** encerra a sessão.

#### Ligação do último tubo à principal

Selecione a ponta livre do último tubo e aponte para o corpo da principal a jusante. Quando a rota permite reaproveitar o tubo, o cartão identifica seu número e quanto ele será encurtado ou prolongado em planta. A ponta de montante fica no lugar. O cálculo começa pela inclinação pedida e pode aumentar a queda até 5%, respeitando o alinhamento com a ligação de montante. Se a inclinação pedida já for maior que 5%, ela é o limite.

Se a principal estiver mais baixa do que a reta consegue alcançar, procure a opção **Desvio vertical com dois joelhos de 45°**. O primeiro joelho vira 45° para baixo em relação ao tubo de entrada. O trecho diagonal vence o desnível e o segundo joelho restabelece a inclinação pedida antes da junção. O cartão mostra o comprimento da diagonal entre eixos e sua queda. A opção depende de alinhamento em planta, de espaço para as bolsas e de peças compatíveis no tipo de tubo.

O corte esquemático do cartão mostra as cotas em milímetros, referidas ao nível do tubo de origem. Com a rota de reaproveitamento ensaiada, o perfil acompanha os trechos entre a ponta fixa e a boca da conexão. Se houver só um contato e a chegada não fechar, o cartão compara a cota prevista do ramal com a da boca da peça candidata. Quando a boca não puder ser medida, o rótulo passa a **Eixo da principal**. Em uma recusa por desnível, use a indicação de quanto elevar ou baixar a afluente para avaliar uma alteração no projeto. Alterar a cota da rede é uma decisão do projetista.

### Uso histórico no pacote r53

1. Abra uma planta de piso e clique em **TrichesMEP Hidro > Traçar Ramal**.
2. Selecione perto da ponta livre de um tubo sanitário. A janela de declividade abre com a sugestão para o DN da ponta (2% até DN 75, 1% a partir de DN 100) e aceita vírgula ou ponto. Abaixo do mínimo usual para o DN ela avisa e só segue se você confirmar de novo o mesmo valor; segurar o Enter não conta como segunda confirmação. Se a ponta for recusada (já ligada, desalinhada com a declividade), o motivo aparece e a escolha se repete até acertar ou Esc.
3. Mova o cursor na planta. A prévia mostra o tubo em faixa na cor do sistema e, em cada desvio, a curva que o tipo de tubo realmente cria. As rotas não escolhidas aparecem em tracejado. Nada é criado.
4. Um cartão acompanha o cursor com a rota (posição na lista e nome), comprimento, declividade, queda e DN. Junto das bordas da vista o cartão troca de lado e, em vista estreita, quebra em mais linhas para caber nela. A faixa no topo da planta mostra os atalhos válidos no momento e quebra em linhas quando a vista é estreita; a barra e a faixa acompanham a vista quando a janela muda de tamanho. A barra que você arrastou fica onde foi deixada.
5. **Espaço** ou **Alternar rota** percorre as alternativas.
6. Perto da ponta livre de outro tubo, o ramal se prende a ela: um anel marca a ponta e o cartão diz em qual tubo. Só ficam as rotas que chegam alinhadas à ponta.
7. **Clique** fixa o destino (a ponta capturada, quando houver). **Botão direito** fixa o ponto do clique sem prender em ponta. **Ajustar destino** retoma a prévia móvel.
8. Com o destino fixado, um novo **clique**, **Enter** ou **Confirmar** cria o ramal, e a sessão segue da ponta final real, com a prévia móvel; o que foi criado (tubos, comprimento, família e tipo das peças) fica no rodapé da barra. Ligado à ponta de outro tubo, não sobra ponta livre: a sessão encerra e a faixa fica cinco segundos com o que foi criado. O botão direito com o destino fixado não cria, e o segundo toque de um clique duplo também não. No clique triplo, o terceiro toque é um clique novo: cria se a fixação do primeiro já foi processada. Quando o clique liga e encerra a sessão, a soltura dele e o segundo toque de um clique duplo não chegam ao Revit.
9. **Esc/Encerrar** retira a prévia e encerra. Os trechos confirmados permanecem; cada confirmação é um passo de Desfazer no Revit.

Roda e botão central mantêm a navegação. O primeiro clique só fixa o destino; tubos só são criados pelo clique esquerdo com o destino fixado, pelo Enter ou pelo botão Confirmar.

Com o cursor na planta, Espaço, Enter e Esc pertencem à sessão, com o destino fixado ou não, mesmo depois de um clique no Navegador, em Propriedades ou na barra. A exceção é um campo em edição (Propriedades, caixa de texto de outro painel ou painel web): a sessão espera sem tomar o foco e retoma com um clique na planta. Depois do Esc nenhuma outra tecla ou clique é aceito: um Enter ou clique que chegue antes de a sessão fechar não cria ramal.

## Rotas e precisão

Quando alinhado até 25 mm do eixo, o destino é projetado sobre a reta. Fora dessa faixa, as opções são desvio a 45° no final, no início ou central. Todas chegam ao mesmo ponto, com o DN da origem e a declividade informada. Cada curva fica com 45° exatos entre os dois tubos: como eles são inclinados, a virada em planta passa um pouco de 45° (45,009° a 2% e 45,059° a 5%). Uma curva de 45° com outro ângulo não existe no catálogo. Quando nenhuma rota cabe, o cartão e a barra dizem o motivo com a medida: destino atrás da saída, trecho reto curto, desvio lateral pequeno demais para a diagonal ou falta de avanço antes do desvio.

A posição do cursor fica congelada em coordenadas do modelo ao clicar. Se pan, zoom, rotação ou tamanho da vista mudarem entre a prévia e o processamento do clique, a fixação é recusada para evitar um destino diferente do indicado, e a prévia é reavaliada no enquadramento novo. O alcance da captura é medido em pixels: quando o zoom muda com o cursor parado, a prévia refaz a captura na hora, de modo que o clique sempre fixa o que a tela mostra.

A curva da prévia é lida de uma montagem de ensaio feita e revertida ao abrir a sessão, com as preferências de roteamento do tipo de tubo da origem. Se o ensaio falhar, o motivo fica visível durante a sessão, a prévia usa a curva nominal e só o ramal reto é oferecido, porque confirmar uma rota com curva falharia pelo mesmo motivo. Nessa sessão, um destino fora do eixo da saída mostra o motivo do ensaio; no eixo, o motivo continua sendo o da reta, com a medida.

## Chegada na prumada vertical

Em tubos classificados como `OtherPipe`, o comando reconhece a rede quando o nome do sistema, inteiro ou após o último hífen, é **Pluvial** ou **Águas pluviais**. O prefixo **Pluv** sozinho também aparece em drenos de ar-condicionado e não basta para liberar a origem.

Em esgoto sanitário e águas pluviais, deixe **Contra o escoamento** desmarcado. Aponte para a coluna do mesmo sistema, com DN igual ou maior que o do ramal. Para aproveitar uma espera horizontal livre, aponte para a boca dela. Uma ponta ou boca compatível tem prioridade. Entre o corpo da principal e a prumada, vale o eixo mais próximo em planta. No empate, a preferência é pelo encaixe viável. Para ventilação, use **Conectar Prumada** e escolha a altura da junção.

A leitura começa nas prumadas visíveis e segue as conexões axiais do mesmo sistema na fase e opção de projeto ativas. Assim o corte pode cair no segmento sob a laje, fora da faixa de vista. O tubo deve estar desafixado, fora de grupo e com nível de referência. Do centro do corte até cada extremidade ou emenda, reserve **2 × DN** da coluna. Mantenha **3 × DN** até cada tomada no corpo desse tubo.

A prévia mede a entrada no catálogo do tipo de tubo da prumada, inclusive a redução quando necessária. A posição depende da rota escolhida e da inclinação informada.

- **Junção de 45°**. O ramal mantém a inclinação até o joelho e desce em diagonal a 45° até a boca da junção. O centro do corte fica abaixo da boca.
- **Tê de 90°**. O ramal chega diretamente à boca lateral. A diferença de inclinação na bolsa pode chegar a 2°. Essa opção pode caber quando falta espaço para a diagonal.

Confira as cotas em centímetros no corte junto ao cursor, relativas ao nível da origem. A cota final corresponde à boca que recebe o ramal. Se faltar altura ou folga, o corte compara a chegada com a referência mais próxima na coluna. Use **Espaço** para alternar entre opções disponíveis. O primeiro clique fixa a ligação. Outro clique ou **Enter** confirma e encerra o traçado.

A montagem de ensaio é revertida. Na confirmação, o comando confere as duas metades da coluna, a ligação do ramal, as tomadas e os vizinhos antes e depois de confirmar a transação. A homologação interativa desta chegada no Revit 2023 ainda está pendente.

## Captura de ponta livre

A captura considera as pontas de tubos retos e as bocas horizontais livres de peças visíveis na planta, exceto as do próprio elemento de origem. Escolhe a mais próxima do cursor em um raio de 12 px lógicos ou um diâmetro, o que for maior. Valida sistema, sentido do fluxo, DN, posição, direção, cota e inclinação. Entre pontas compatíveis na mesma posição em planta, dá preferência à de mesmo DN. Se nenhuma serve, mostra a recusa que chegou mais longe na validação.

Para **chegar** a uma peça, mire uma entrada ao desenhar a favor do escoamento ou uma saída ao desenhar contra ele. Uma boca bidirecional aceita ambos os sentidos. A montagem confere a posição e o eixo da boca e preserva as ligações das demais portas.

O ramal conserva seu DN. Desenhar de DN 50 para DN 100 a favor do escoamento e desenhar de DN 100 para DN 50 contra o escoamento permitem a mesma ampliação física. A captura procura primeiro os eixos alinhados. Se os fundos coincidirem, a prévia pode ensaiar uma transição excêntrica. Nesse exemplo, o centro do DN 100 fica 25 mm acima do centro do DN 50. Só o último trecho ajusta sua inclinação à cota de encaixe, dentro da tolerância de 0,5 mm.

| Situação | Resposta |
|---|---|
| Outro sistema de tubulação | Recusa |
| Mesmo DN entre tubos, com tolerância de 0,1 mm | Ensaia uma luva |
| Mesmo DN na boca de uma peça, com tolerância de 0,1 mm | Ensaia o encaixe direto na bolsa |
| DN maior a jusante | Avisa os dois DNs e ensaia uma transição |
| DN menor a jusante | Recusa a redução e informa os dois DNs |
| Ponta a menos de 25 mm do eixo, mas fora dele | Recusa com o afastamento |
| Ponta virada para outro lado | Recusa; a ponta precisa estar de frente para a chegada, em linha com a saída ou a 45° dela |
| Ponta de frente para a saída, sem avanço para o desvio em S até o eixo dela | Recusa por trechos mínimos de tubo e conexão |
| Diferença superior a 0,5 mm em relação às cotas de encaixe possíveis | Recusa com indicação do desnível |
| Com a curva exata, um trecho ficaria abaixo do mínimo ou sem queda | Recusa por trechos mínimos de tubo e conexão |
| Inclinações fora da tolerância angular | Recusa com as duas inclinações |
| Ajuste angular dentro da tolerância | Informa as inclinações da ponta e do último tubo junto do eventual aviso de transição |

A prévia usa a montagem do Revit em um ensaio revertido. A transição depende da família configurada no tipo de tubo e do espaço para a peça. A montagem confere as duas portas, seus DNs e suas ligações antes e depois de confirmar a transação. Recusa uma transição que eleve o fundo da passagem no sentido do escoamento. Cada curva em planta precisa manter 45° no espaço com tolerância de 0,005°. Em caso de divergência, a montagem inteira é revertida.

Na origem e no destino, o limite de desalinhamento é **0,81°** na luva entre tubos e **2°** no encaixe direto na bolsa de uma peça. Por exemplo, um ramal DN 50 a 2% forma cerca de 1,15° com uma boca nivelada. Esse ângulo cabe na bolsa da peça e excede a tolerância da luva. Na janela de inclinação, ajuste o valor antes de iniciar a prévia. No ensaio de luva no Revit 2023 com o tipo Standard, DN 100, a união funcionou a 0,80° e falhou a 0,92°.

## Limites

Os limites abaixo descrevem o pacote r53 ensaiado no Revit. O fluxo com derivação no corpo está descrito em [No pacote r54 de desenvolvimento](#no-pacote-r54-de-desenvolvimento).

- A origem é uma ponta livre, circular e aproximadamente horizontal de tubo sanitário reto, alinhada com a declividade pedida dentro da tolerância da luva.
- O destino capturável é só ponta livre de tubo reto. Não conecta aparelhos, junções em tubo existente, reduções ou ventilação; não verifica colisões.
- Mudar de documento ou de vista, fechar o documento ou editar o modelo, inclusive com Desfazer no meio da sessão, encerra a sessão com aviso. A confirmação revalida a origem, o destino e a conectividade física.
- Uma falha de montagem reverte toda aquela montagem. A continuação usa IDs reobtidos após commit, não conectores antigos.
- O hook de entrada pertence à thread e à janela da vista e não chama a API do Revit. O timer só solicita contexto da API; desenho e transações ficam fora do callback de entrada. Cartão e faixa não recebem foco nem clique.
- Com a aba da vista destacada da janela principal do Revit o comando recusa antes de pedir o tubo e diz para encaixar a aba de volta.
- O tracejado das rotas não escolhidas tem no máximo 400 traços por trecho; com a planta muito afastada os traços ficam mais longos.
- A curva de 45° exatos e a conferência do ângulo ainda não têm prova nativa. Com tipo de tubo cuja luva tem comprimento, a luva leva a ponta do tubo ligado a ela ao próprio conector e gira esse tubo em milésimos de grau; a folga de 0,005° da conferência cobre esse resto na maioria dos casos, não em todos (ramal a 5% com último tubo de 200 mm).
- Pendente de medição (dedução de 19/11/2026): o mesmo giro cresce com a quebra na luva. Uma ponta desalinhada em planta dentro dos 0,81°, que a captura aceita sem aviso, giraria o último tubo no plano da curva (pela conta, 0,045° com 0,3° de quebra, 26 mm de recuo e 200 mm de tubo), e a montagem reverteria. O Core não conhece o recuo da luva; recusar antes exigiria lê-lo no ensaio.

## Evidência

Verificações offline: build Release sem erros nem avisos; 378 testes Core, 48 Loader e 128 da interface aprovados. Em 19/11/2026, build Debug com 409 testes Core e 62 Loader aprovados; a interface não foi rodada de novo. Cobrem rota, curva de 45° exatos no espaço, ligação que termina na cota da ponta, projeção em planta girada, congelamento de câmera, política de teclas e botões, criação pelo clique com o destino fixado e estado da continuação, escoamento de tecla mantida e do resto do clique que encerra, contorno da faixa e das curvas, captura e recusas, textos do cartão e da faixa, motivo sem rota (inclusive junto dos limites), empate de pontas na mesma posição e alinhamento da origem.

Testes de matemática e estado não provam DPI, captura de cursor, famílias de conexão, Undo/Redo nem interação dentro do Revit. Essas provas são nativas e estão na seção seguinte.

## Aceitação nativa r20 a r37

Os ensaios usaram a cópia própria de QA no Revit 2023, a 200% de escala (192 DPI). O [resumo de evidência](testes/tracado-robustez-r37-20261113.json) lista 54 cenários com os nomes e SHA-256 de 575 recibos locais (626 referências, pois há recibos usados em mais de um cenário); os recibos completos ficam fora do repositório. O harness que os produz e o gerador do resumo estão em [`tests\nativo`](../tests/nativo/LEIA-ME.md). Onde a tabela diz "demonstrado na r34", "na r35" ou "na r36", o mesmo roteiro rodou primeiro no pacote anterior, com o defeito reproduzido, e depois no pacote corrigido. "Entrada real" é mouse e teclado enviados ao Windows; "pela API" são os mesmos métodos da sessão chamados por um harness, sem entrada real. Modelo "idêntico" significa hash igual dos IDs de todos os elementos e da rede canônica de tubos.

A tabela é histórica: até r37, "Confirmar e continuar" era um botão separado, enquanto Enter e "Confirmar" criavam e encerravam. O ensaio "Resultado com as peças" provou a faixa de cinco segundos nesse encerramento. Desde r38, sem ligação, a confirmação continua e o resultado fica no rodapé; a faixa de cinco segundos aparece quando a ligação encerra a sessão. A continuação e o encerramento por ligação foram exercitados na R39. O resultado antigo "clique triplo fixa uma vez" não valida o comportamento atual: o terceiro toque pode criar, como descrito no Uso; esse gesto permanece pendente na R39.

| Cenário | Critério | Resultado | Prova |
|---|---|---|---|
| Enter mantido | A repetição da tecla que confirmou não chega ao Revit nem reabre a ferramenta. | Defeito demonstrado na R04, corrigido na r20 | Entrada real |
| Cliques rápidos | Clique triplo fixa uma vez; duplo em "Confirmar e continuar" monta uma vez. | Aprovado, r20 | Entrada real |
| Esc logo após "Confirmar e continuar" | O trecho confirmado fica, só a prévia sai, a sessão encerra. | Dois defeitos corrigidos; aprovado na r24 com o foco na barra e na vista | Pela API e entrada real: Esc por mensagem na fila da thread, foco na barra e na vista por clique real. Exceção: em r22-13, clique real e Esc pelo teclado global |
| Pan com botão central | A sessão sobrevive; depois do pan o clique fixa o ponto do modelo indicado. | Aprovado, r24 | Entrada real |
| Zoom durante o clique | Roda e clique com 0 a 14 ms, nas duas ordens: fixação recusada, nenhum destino trocado. | Aprovado, r24 | Entrada real |
| Foco na barra | A prévia segue o cursor e o clique na planta fixa. | Defeito corrigido; aprovado na r21 | Entrada real |
| Foco em outro painel do Revit | Com o foco no Navegador, a prévia segue o cursor, Espaço alterna, o primeiro clique fixa e nada fica desenhado ao encerrar. | Defeito demonstrado na r25/r26 (a planta não repintava), corrigido na r27 | Entrada real |
| Campo de Propriedades em edição | A sessão pausa sem tomar foco nem teclas e retoma depois. | Aprovado, r27 | Entrada real |
| Outro aplicativo na frente | O destino não muda; ao voltar, a prévia retoma. | Aprovado, r27 | Entrada real |
| Diálogo nativo durante a sessão | O lembrete de salvamento do Revit abriu cinco vezes; cancelado sem salvar, a sessão continuou. | Aprovado, r27, r32, r34 e r36 | Entrada real |
| Troca de vista | Encerra com aviso; prévia, entrada e eventos liberados; modelo idêntico. | Aprovado, r27 | Pela API e entrada real: cursor e Enter que fecha o aviso |
| Edição externa do modelo | Encerra com aviso; só os elementos da edição externa entram no modelo. | Aprovado, r27 | Pela API e entrada real: cursor e Enter que fecha o aviso |
| Troca de documento | Encerra com aviso; a sessão encerrada não reage ao voltar. | Aprovado, r27 | Pela API e entrada real: cursor e Enter que fecha o aviso |
| Fechamento do documento | Encerra sem diálogo e sem erro no log; o Revit segue aberto. | Aprovado, r29 | Comando nativo Fechar numa segunda cópia de QA; cursor por entrada real |
| Curva real por tipo de tubo | A prévia desenha a curva do tipo de tubo; o ensaio deixa o modelo idêntico. | Aprovado em dois tipos, r24; comparação visual | Pela API e tela. De r24-11 a r24-16 o cursor foi movido fora do harness e a sessão encerrou; refeito com o cursor parado fora da planta |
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
| Nova tentativa de origem | Ponta recusada: o motivo aparece e a escolha se repete, sem voltar ao botão. | Aprovado, r34 | Entrada real |
| Declividade abaixo do mínimo | "0.5" em DN 100 avisa e só segue na segunda confirmação. | Aprovado, r34 | Entrada real |
| Resultado com as peças | A faixa fica 5 s com tubos, comprimento, família e tipo das peças criadas. | Aprovado, r34 | Entrada real |
| Esc seguido de Enter | Depois de encerrar, um Enter que chega antes de a sessão fechar não cria ramal. | Defeito demonstrado na r34 (ramal criado após o cancelamento), corrigido na r35 | Encerrar pelos métodos da sessão; Enter por mensagem na fila da thread do Revit. Entrada real só no preparo: Revit à frente, cursor em 1500, 700 e clique em Cancelar no lembrete de salvamento |
| Foco com destino fixado | Clique no Navegador e cursor de volta à planta, sem clicar: Espaço alterna e Enter confirma. | Defeito corrigido; aprovado na r35 | Entrada real |
| Zoom com o cursor parado | A prévia refaz a captura quando o alcance em pixels muda; o clique fixa o que a tela mostra. | Defeito demonstrado na r34 (o clique fixou um ponto a 110 mm da ponta mostrada), corrigido na r35 | Entrada real |
| Clique durante o zoom | Fixação recusada com aviso, captura reavaliada no enquadramento novo; o aviso fica até o cursor se mover. | Aprovado, r35 | Entrada real |
| Pontas na mesma posição | Tubo vertical solto sobre a ponta compatível: a captura prende na que serve e o Enter liga os dois tubos. | Defeito demonstrado na r34, corrigido na r35 | Entrada real |
| Ponta 0,3 mm fora da cota | Dentro da tolerância da captura a luva liga; as duas portas do tubo novo ficam conectadas. | Aprovado, r35 | Entrada real |
| Caixa de texto em edição | Foco no campo de busca do Revit e cursor na planta: a sessão espera e não toma o foco. | Defeito demonstrado na r34 (foco tomado), corrigido na r35 | Entrada real |
| Motivo da falha ao alternar | Depois de uma montagem recusada, a rota seguinte aparece sem o motivo da anterior. | Aprovado, r35 | Entrada real |
| Janela redimensionada | Barra e faixa acompanham a vista; a faixa quebra em três linhas numa vista de 489 px. | Aprovado, r35 | Entrada real; posição da janela pelo Windows |
| Espaço sem destino, Esc, botão da faixa e continuação | Espaço sem destino não muda a barra; Esc encerra sem criar; o botão da faixa abre a sessão com a vista encaixada; "Confirmar e continuar" segue da ponta nova. | Aprovado, r35 | Pela API e entrada real |
| Ensaio da curva reprovado | Tipo de tubo sem curva nas preferências: só o ramal reto é oferecido; no eixo da saída o motivo traz a medida, fora dele vale o texto do ensaio. | Defeito demonstrado na r35 (o texto do ensaio cobria o motivo da reta), corrigido na r36 | Pela API |
| Declividade com Enter mantido | O aviso de declividade baixa não é confirmado pela repetição da tecla; valor trocado depois do aviso avisa de novo. | Aprovado, r36 | Entrada real |
| Barra com o resultado | O rodapé com o resultado faz a barra crescer para cima; a base continua dentro da vista. | Aprovado, r36 | Entrada real |
| Barra arrastada | A barra arrastada pelo título fica onde foi deixada quando a janela muda; a não arrastada acompanha a vista. | Aprovado, r36 | Entrada real; posição da janela pelo Windows |
| Cartão em vista estreita | Sem caber de nenhum lado do cursor, o cartão encosta na borda esquerda da vista e fica na tela. | Aprovado, r36 | Entrada real; posição da janela pelo Windows |
| Captura e ligação na r36 | Ponta compatível capturada, confirmada e ligada. | Aprovado, r36 | Pela API |
| Primeiro Enter da declividade | Na segunda abertura da janela um Enter basta; Enter mantido não confirma o aviso, mesmo com outra tecla solta no meio. | Defeito demonstrado na r36 (primeiro Enter ignorado), corrigido na r37 | Entrada real |
| Barra com seis linhas | Com aviso de inclinação, a barra cresce para cima e acompanha a vista estreitada; com resultado no rodapé, a base permanece no lugar. A janela só foi devolvida após soltar o destino, com a barra já curta. | Defeito demonstrado na r36 (barra deixada para trás), corrigido na r37 | Pela API: fixar, ajustar, continuar, confirmar, abrir a terceira sessão e encerrar a da r36. Posição da janela pelo Windows. Entrada real: abrir as duas primeiras sessões pela faixa, tubo e Enter, cancelar o lembrete e mover o cursor antes de devolver a janela |
| Cartão que cabe na vista | Em vista de 489 px o cartão quebra em mais linhas e fica inteiro dentro dela. | Aprovado, r37 | Entrada real; posição da janela pelo Windows |

### Limites desta aceitação

- Só a escala de 200% foi ensaiada. Cartão e faixa não foram vistos a 100% e 150% nem em segundo monitor.
- Em vista larga, a troca de lado do cartão foi vista só junto do topo da vista: nesta máquina a borda direita da planta fica sob a janela de outro aplicativo.
- Não foram ensaiados no Revit: a recusa com a aba da vista destacada (só o caminho com a vista encaixada), o teto de traços do tracejado, a dica do botão Alternar e um painel web de outro add-in com o foco.
- O limite exato da luva fica entre 0,80° e 0,92°; foi medido com um tipo de tubo e um DN.
- A coincidência entre o contorno da curva na prévia e a peça criada foi conferida na tela, não medida.
- Os cenários só "pela API" não passam pelo mouse e teclado reais; os de entrada real não cobrem toda combinação de tempo.
- Com uma sessão aberta numa versão antiga do pacote, instalar outra versão e clicar no botão abre uma segunda sessão; a antiga encerra com aviso na primeira alteração do modelo.
- Nenhum documento foi salvo. A cópia de QA ficou aberta e modificada, com 22.421 elementos e 571 tubos, incluindo os tubos de ensaio e as ligações confirmadas.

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
