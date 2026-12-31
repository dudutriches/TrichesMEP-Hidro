# Analisar Shafts

Use **Analisar Shafts** no painel **Estudos Preliminares** para localizar os shafts do pavimento tipo e acompanhar as prumadas até a saída do esgoto. A mesma janela permite estudar um desvio no entreforro.

| Prumadas selecionadas | Esgoto sai em | O que a janela calcula |
|---|---|---|
| Nenhuma | Saída escolhida | Um lugar por aparelho ou grupo e a descida reta, sem traçar ramais |
| Uma ou mais | Em branco | Rotas no entreforro até o shaft e, se houver, até o destino |
| Uma ou mais | Saída escolhida | Rotas e descida reta de cada lugar. Com **Destino**, calcula as rotas até ele e deixa a descida de fora |
| Nenhuma | Em branco | Escolha as prumadas ou informe a saída para liberar a análise |

A leitura do pavimento e a inserção passaram nos [28 cenários de 26/12/2026](../tests/nativo/shafts/LEIA-ME.md) no Revit 2023, em projetos montados para o ensaio. A janela num projeto real, a prévia na planta, as transições, o refinamento e o que mudou depois disso ainda não têm registro no Revit. O que falta ver está no [roteiro de homologação](HOMOLOGACAO.md#analisar-shafts).

## Uso

1. Abra a planta de piso mais alta em que os banheiros se repetem. Confira **Nível analisado**, **De cima**, **De baixo** e **Fontes**. Atribua **ARQ**, **EST**, **ARQ e EST** ou **Ignorar** a cada arquivo. O projeto aberto só com tubos e louças começa em **Ignorar**. Se ele tem louças que nenhum outro arquivo trouxe, **Avisos da análise** diz quantas são: troque-o para **ARQ** e analise de novo. Em **Esgoto sai em**, indique onde termina a descida.
2. Marque as áreas que precisam ficar livres. Sem selecionar prumadas, clique em **Analisar**. A lista do tipo inclui todos os lugares encontrados. As alturas em branco não impedem esta análise. Durante o cálculo, você pode trocar de planta ou abrir um 3D: ele continua.
3. Confira as contagens de aparelhos lidos, clicados e sem lugar. A mesma peça lida duas vezes conta uma vez. Dois aparelhos de costas, um de cada lado da parede, contam como dois. Para completar a leitura ou incluir um lavabo, escolha o tipo em **Aparelhos**, use **Clicar aparelho** na planta analisada e termine com Esc. **Limpar** nesse grupo apaga os cliques desse nível. Ajuste **Tubos por shaft** e analise de novo.
4. Selecione cada linha para ver o shaft, as cruzes dos aparelhos e os tubos na planta. Em outra vista, a janela diz qual planta abrir e, com o plano, em qual está o desvio. Para comparar outra posição, use **Meu ponto**. **Marcar todos** marca o lugar principal de cada aparelho. A segunda linha, o **Meu ponto** e o que fica recolhido em **Mostrar** você marca à parte. Confira a altura até a laje antes de usar **Inserir marcados**. Se planejou as transições, [refine](#refinar-soluções) antes de inserir. Se dois marcados ocuparem o mesmo lugar, desmarque um deles e repita a inserção.
5. Selecione uma linha que parou num pavimento. Para estudar um shaft comum, marque também as outras origens nos detalhes da linha. Clique em **Levar para a transição**. A janela ajusta os níveis, leva os tubos com seus diâmetros e conserva a saída. Abra a planta indicada, use **Ler alturas**, complete as medidas e clique em **Analisar**. Se algum tubo ficou fora do shaft, confira se precisa incluir seu ponto.
6. Repita o passo anterior nos próximos desvios. Cada transição limpa a prévia, a lista, as dimensões e alturas digitadas, **Meu ponto** e **Destino**. Os aparelhos clicados, as áreas e os papéis das fontes ficam guardados. **Voltar ao tipo** traz de volta a lista de onde você saiu, sem analisar outra vez: as marcas, as propostas aceitas, os níveis, as alturas digitadas e a opção de planejar.

### Áreas e rotas

Em **Áreas**, use **Escolher** na planta que contém a região preenchida. **Sem shaft** vale naquele nível e permite a passagem de tubo. As vagas lidas entram automaticamente. **Sem shaft e sem tubo** vale ao longo da descida. Use essa opção nos elevadores, antecâmaras e dutos. A escada modelada já bloqueia. **Destino** indica a chegada da rota no entreforro inferior.

Para estudar uma transição diretamente, use **Selecionar tubos** em **Prumadas** ou informe a rede e o DN e use **Clicar ponto**. Mudar a rede ou o DN vale para o próximo ponto e não desatualiza a análise. Tubos no mesmo eixo e da mesma rede contam uma vez. Esgoto, gordura e serviço têm rota. Pluvial e ventilação reservam espaço. Confira as alturas e analise. A comparação automática mantém até 20 locais, um por face, além dos pontos do usuário.

### Planejar as transições do pavimento

1. Em **Aparelhos**, marque **Planejar transições do pavimento** antes de analisar o tipo. Deixe a lista de prumadas vazia e informe a saída do esgoto. O planejamento é opcional, leva mais tempo e pode ser cancelado. Confira os forros dos níveis inferiores. Onde faltar a leitura do forro, o cálculo usa o pé-direito digitado no tipo. Se faltar também essa medida, o nível fica pendente. Cada andar usa sua própria laje.
2. Na seção **Transições do pavimento**, confira quantas origens receberam uma proposta e quais ainda precisam de revisão. O total de percurso se refere às propostas encontradas, e o maior rebaixo inclui as reservas já inseridas. A contagem vale para esgoto, gordura e serviço. Quando há pluvial ou ventilação no desvio, o resumo diz que eles ainda precisam de rota até o shaft novo. Logo abaixo do resumo aparecem, com o nome, a origem sem combinação, com a causa em cada andar e o que mudar, e a origem com tubo de fora do shaft, que não entra na contagem. Para esta, aumente o shaft no tipo e analise de novo. Ali ficam também os desvios que se cruzam até uma reserva já inserida, com o código da que precisa mudar de lugar. Os outros avisos ficam em **Avisos do plano**, depois do detalhe da linha escolhida.
3. Selecione uma linha principal que parou. A sugestão mostra o pavimento, o apoio e o custo do desvio. Se ela ocupar o lugar da prumada de uma origem sem proposta, a janela avisa. Resolva essa origem antes de inserir. Abra **Ver desvios em 3D**, gire a vista e confira a chegada de cada rede e os avisos de montagem. A prévia também aparece nos detalhes das rotas com descida calculada. Na planta de cada andar, a prumada da linha aparece onde está naquele andar: no shaft do tipo até o desvio e, abaixo dele, no lugar novo. A planta do andar do desvio mostra os dois e a rota. A reserva que ainda é proposta tem o contorno tracejado, sem preenchimento.
4. Para inserir o tipo com as reservas do plano, marque os lugares, ligue **Inserir também os desvios** e clique em **Inserir marcados**. A opção aparece enquanto falta inserir alguma reserva do plano para os lugares que estão à vista na lista. Ela leva as reservas dos marcados e as dos shafts do tipo que já estão no modelo. Se o tipo entrou antes, sem os desvios, não marque nada: ligue a opção e o botão vira **Inserir reservas**, com a quantidade. O shaft da versão 1.0.5 e o de **Meu ponto** não guardam quem atendem: veja em **Quem cada shaft atende** quando a reserva deles fica de fora. Antes de gravar, uma pergunta mostra quantos shafts e quantas reservas entram, em que andares, e o que está pendente: os pavimentos com leitura incompleta, a conta por classe, o maior percurso de desvio, com o nome do lugar, o maior rebaixo do forro lido e, em separado, do que só tem o pé-direito informado e pede medida, a queda justa e o que ainda não passou por **Refinar soluções**. Cada andar é conferido de novo. Se algum lugar não puder entrar, nenhum entra, e a janela diz qual é. Se outro shaft ocupar o lugar da reserva de quem já está no modelo, marque-o como Descartado ou analise de novo. A reserva comum entra uma vez, com todas as origens dela marcadas ou já inseridas. A origem sem proposta entra só com o shaft do tipo, e a janela diz que falta o desvio. Cada reserva fica como ficaria pelo passo seguinte.
5. Para estudar um desvio à parte, marque **Usar sugestão do pavimento** e clique em **Levar para a transição**. A janela usa o nível sugerido e as origens da proposta. Abra a planta indicada, releia as alturas e clique em **Analisar**. O plugin confere a posição e o traçado do plano na nova leitura, com a volta em outros tubos, e avisa se eles não se repetirem. Se o traçado novo bater no que o plano propôs para outra origem, o aviso diz qual. Vale também depois de inserir a reserva: nesse caso, planeje as transições de novo. Confira as demais reservas antes de marcar a inserção. Para estudar outras combinações, deixe a sugestão desmarcada.
6. Depois de inserir uma reserva, clique em **Voltar ao tipo**. O resumo começa por **Já inseridas**, com a origem e o código de cada uma, e conta à parte as que faltam. As outras propostas continuam como estavam. A que perdeu o lugar para a reserva inserida sai do plano, e a janela diz qual é: analise de novo para procurar outra. Refinar também pede outra análise. A janela pede o mesmo se o modelo, as áreas ou o papel de uma fonte mudarem nesse meio-tempo.
7. Ao analisar o tipo de novo, a reserva inserida fica onde está no modelo: ocupa o lugar, e as propostas que faltam desviam dela e dos tubos que descem por ela. O caminho dos tubos até ela não está no modelo e é escolhido de novo, junto com os outros desvios: a rota mais curta ou, se ela cruzar outro tubo, uma volta até o mesmo lugar. Se a rota baixar o forro, o cálculo procura ali mesmo as curvas de 45° e 90° que baixem menos, como em **Refinar soluções**. Quando nenhuma rota serve, como depois de mover uma reserva para cima de outra, o alto da lista e as duas linhas dizem quem cruza com quem e qual reserva mover. **Refinar soluções** não esconde esse aviso. O shaft do tipo pode entrar antes ou depois dela. Enquanto ele não entra, a linha do aparelho mostra o lugar de onde os tubos da reserva saem, e um aviso diz quanto ele mudou. A outra posição fica na lista como **posição anterior**. As propostas que ainda não entraram podem mudar de lugar de uma análise para a outra, porque a busca recomeça em volta das inseridas. Se uma proposta bloquear a de outra origem, o plugin tenta outro lugar para ela e só aceita a troca que melhora o plano inteiro.

Para cada origem sem proposta, a frase começa por **Sem combinação até a saída para** e diz o nome dela. Depois traz a causa em cada andar por onde ela poderia sair. Andares com a mesma causa aparecem juntos. Vale o passo mais adiante a que alguma posição chegou:

| Causa na frase | O que mudar |
| --- | --- |
| Falta forro lido, laje do teto ou apoio | Informe o pé-direito ou confira os vínculos. |
| Prumada presa, sem espaço livre por perto | Confira ali as peças citadas e as áreas sem tubo. |
| Face curta ou nenhum lugar livre | Reveja as áreas marcadas ou teste **Meu ponto** no estudo do andar. |
| Nenhuma rota ou rota sem queda | Confira o que fecha o caminho ou aproxime a reserva da prumada. |
| A reserva nova para de novo | Resolva a parada citada ou faça outro desvio a partir dela. |
| O lugar já tem um shaft sugerido | Se ele já atende esta origem, mantenha-o. Se não, marque-o como **Descartado** e analise de novo. |
| Os tubos da origem se cruzam | Estude um tubo por shaft. |
| Outra origem, uma descida reta ou um shaft aprovado ocupa o lugar | Estude as duas origens juntas ou outro lugar. |
| O lugar ou o caminho é da reserva já inserida de outra origem | Estude outro lugar ou outro desvio. Se a reserva não vale mais, marque-a como **Descartado**. |
| O caminho bate na proposta de outra origem | Estude outro desvio para uma das duas. |

O estudo do andar é a análise que abre com **Levar para a transição**. A mesma causa aparece nos detalhes da origem em **Refinar soluções**.

O cálculo percorre os pavimentos entre o primeiro abaixo do tipo e a parada de cada origem. A ventilação acompanha a prumada enquanto houver aparelho atendido. Na parada, quando duas primeiras escolhas disputam espaço ou falta uma posição individual, são avaliados também pares compatíveis a até 4 m. O comando manual continua permitindo escolher mais origens.

O planejamento considera linhas principais com todos os tubos de entrada e rota de esgoto, gordura ou serviço. Só combina alternativas que chegam à saída sem outro desvio, com todos os tubos previstos. A conferência de volumes dentro de cada alternativa precede o limite de 20 posições. A seleção verifica as reservas das descidas retas, as posições já aprovadas e os encontros entre os desvios escolhidos. Entre posições independentes no mesmo nível, também evita trechos de eixo coincidentes e chegadas à mesma célula em planta.

Para limitar o tempo de cálculo, a busca conserva até 96 combinações parciais por etapa. Prioriza, nesta ordem: dar rota às reservas já inseridas, que só têm um lugar, enquanto a proposta nova ainda pode procurar outro; atender mais origens; reduzir alertas de montagem; reduzir o rebaixo máximo do plano, contado de 10 em 10 mm; reduzir os demais avisos; deixar como está o maior número de forros; manter a prumada reta até onde ela para; e só depois reduzir percurso e quantidade de reservas. Por isso, um desvio antes da parada não vence só por ter o percurso menor, mas vence quando evita mexer em um forro que pode ficar como está. A reserva comum a duas ou mais origens não muda os tubos de lugar nos shafts de origem, e não monta quando as bolsas não cabem em algum deles. Nesse caso, o plano prefere uma reserva para cada origem, antes mesmo de contar os alertas de montagem. A comum fica quando já está inserida ou quando é o único caminho de uma origem. No fim, o cálculo tenta pôr no plano cada opção que ficou de fora. A escolha que a bloqueia procura outro lugar, e a troca só vale quando melhora o conjunto nessa mesma ordem. A busca ainda pode deixar de encontrar uma combinação possível. Confira os grupos de pavimentos de origem diferentes em conjunto antes de aprovar.

A lista de cada origem é feita antes de o cálculo saber quais lugares as outras vão usar. Se alguma ficar sem proposta, ele procura de novo só para ela, com as reservas e os tubos das outras no lugar. O tubo passa em volta deles com 30 mm de folga. Só passa com menos folga quando não há outro caminho, e nunca por dentro de outro tubo. A queda é conferida no caminho novo. As propostas das outras origens não mudam. Se não houver volta, a origem passa pelo caminho dela e quem estava nele procura a volta. Essa troca só vale quando o plano atende mais origens. A busca também serve à reserva já inserida, que muda de rota e nunca de lugar. O contorno pode deixar o percurso longo ou baixar o forro. Confira essas medidas na sugestão antes de aceitar.

Quando cada tubo segue o caminho mais curto, os dois tubos de uma origem podem se cruzar em todos os lugares. Só nesse caso, um deles passa em volta do outro. O cálculo testa até seis lugares e aceita, em cada tubo, até 5 m a mais que o caminho mais curto até aquele lugar. Confere a queda no comprimento novo e o espaço entre os dois tubos no desvio inteiro, também nas curvas, onde a peça é mais larga. A volta garante que os dois passam, e não que cabem as curvas de 45° e 90°: em quase todas, **Refinar soluções** mostra **Sem montagem com curvas de 45° e 90°**, e o traçado precisa ser refeito. Se nenhuma volta couber, a origem continua sem proposta. A causa é **Os tubos da origem se cruzam** quando a volta não caberia nem sem as outras origens no andar. Quando caberia, a causa diz qual origem ocupa o lugar ou o caminho. Os dois tubos saem e chegam lado a lado. Confira nessas pontas o espaço para as conexões, principalmente quando a sugestão avisar que falta trecho para a curva. **Levar para a transição** repete a volta no lugar planejado, enquanto a leitura do andar ainda deixar o tubo passar por ali. A proposta a mais também ocupa o andar: em **Refinar soluções**, a melhoria de uma vizinha pode deixar de caber, e a vizinha fica como estava no plano.

### Refinar soluções

1. Para estudar apenas as posições iniciais, deixe **Planejar transições do pavimento** desmarcado. Para comparar desvios, marque a opção e clique em **Analisar**. O plano inicial já procura saída para as origens pendentes.
2. Com um plano válido e antes de inserir, clique em **Refinar soluções**. O cálculo usa a mesma leitura e compara cada proposta com a posição e o traçado iniciais. **Antes** e **Depois** mostram só o que muda, um assunto por linha: reserva, dimensões, percurso, curvas, ligação aos tubos, rebaixo, paredes e lajes em contato. Quando a reserva sai do lugar, a linha dela diz quantos metros. Se a mudança de uma prumada exigir a mudança de outra, as duas aparecem juntas. Se as curvas não couberem no desvio escolhido, o cálculo tenta as outras posições que o plano já comparou para a mesma origem, sem baixar mais o forro e sem somar mais de 1 m de percurso àquele desvio. A posição nova pode ficar em outro andar, até antes da parada da prumada. O motivo da proposta diz de que andar o desvio sai, para qual vai e quais avisos surgem com a troca. Para manter a prumada reta até a parada, deixe essa proposta desmarcada e refaça o traçado. Os desvios que continuam sem montagem aparecem no alto da janela, com a quantidade e os nomes. Refaça o traçado deles.
3. Marque as propostas que deseja aceitar. As demais mantêm a solução inicial. O resumo mostra o efeito da seleção no conjunto. **Aplicar seleção** atualiza a lista e as sugestões da janela. **Cancelar** ou **Esc** mantém a escolha anterior.
4. Reabra **Refinar soluções** para rever as decisões. Para voltar ao plano inicial, use **Desmarcar todas** e **Aplicar seleção**. Confira os avisos das rotas mantidas. Só **Inserir marcados** grava as famílias no modelo.
5. As marcas de inserir ficam nas linhas que continuam no mesmo lugar depois de **Aplicar seleção** e depois de inserir uma parte da lista. O lugar que mudou de posição perde a marca, e a janela diz quantos foram: confira o novo antes de marcar.

Refine antes de inserir os shafts do tipo. O shaft que já está no modelo não muda de lugar nem de tamanho. Para ele, o refinamento só ajusta a posição dos tubos dentro do shaft e o traçado do desvio. Se o modelo ou os dados da análise mudarem, analise de novo. Ao levar uma sugestão para outra planta, o cálculo respeita a escolha de manter o traçado inicial ou revalida a montagem aceita na nova leitura.

### Buscar alternativas

Use **Buscar alternativas** quando uma posição principal não passa da primeira laje ou quando o plano a deixou sem desvio, na linha **Sem combinação até a saída**. Busque depois de planejar as transições e antes de inserir. A busca usa a leitura do plano. Ela mantém as escolhas de refinamento que você já aplicou e apresenta as novas propostas desmarcadas no início da lista.

1. Compare o impedimento original, o novo apoio, as dimensões e a distância em planta até cada aparelho. A busca considera posições ao longo das paredes, enchimentos de pilares e recuos, com prioridade para descidas retas sem aviso. Quando uma proposta ocupa o lugar que serviria a outro aparelho, ele também é testado ao lado da reserva nova, no que sobra da parede. Se nenhuma reserva atende o grupo inteiro com descida reta, também pode propor uma reserva para cada aparelho, inclusive entre dois chuveiros ou duas pias, quando todas chegam retas à saída. Elas entram ou saem juntas. Se faltar a descida reta de um deles, nenhuma é proposta e o aviso diz o motivo.
2. Se for preciso desviar, o cálculo testa pelo menos dois lugares por grupo, em faces diferentes quando houver, e até oito opções de montagem por lugar. Depois segue por outros lugares até um limite que acompanha o tamanho do plano. O desvio já conta com as reservas e os tubos das outras origens no lugar. Verifica posições dos tubos, espaço para bolsas, curvas e conflitos com as rotas iniciais e refinadas. Se uma curva da melhor opção ainda atingir uma parede, testa até oito ajustes de chegada dentro da reserva. Preserva a partida e só troca a montagem se liberar pelo menos uma curva sem aumentar o rebaixo ou piorar as interferências verificadas. A descida reta que encosta em parede leve, bancada ou vidro de box fica por último, só para quem não achou outra saída. Uma posição sem proposta continua como estava, e o motivo aparece no alto da lista.
3. Leia o motivo da proposta. Quando o lugar não fica entre duas paredes, a proposta diz que a reserva encosta em uma parede só, fora do canto. **Aviso novo** é o que a posição anterior não tinha, como "folga de 2,4 cm até viga" ou "Sobreposição com Armário". O plano não faz essa troca sozinho: quem decide se o aviso cabe no projeto é você. O lugar proibido nunca é oferecido, como a área sem tubo, a porta, o pilar e a louça.
4. Marque uma alternativa para ver a classificação atualizada. Confira a parede e a passagem do ramal quando a reserva ficar no ambiente vizinho. As distâncias indicam a proximidade em planta, sem calcular o percurso completo ou a queda do ramal. Confirme também acesso, interferências com a marcenaria e aberturas com a estrutura.
5. Use **Aplicar seleção** para atualizar a lista. A posição anterior fica disponível para comparação. Para desfazer só uma substituição, reabra a comparação, desmarque a proposta e aplique novamente.

### Compatibilização da seleção

Em **Refinar soluções**, abra **Compatibilização da seleção**. A lista acompanha as caixas marcadas, inclusive quando você mantém uma posição original. Confira também os desvios sem proposta de melhoria. A troca de seleção reaproveita a conferência já calculada.

A contagem considera uma vez cada posição principal, inclusive as descidas retas e as posições bloqueadas. Um shaft que atende vários aparelhos conta uma vez. As alternativas e as posições anteriores ficam fora da contagem. A lista começa pelos casos que mais impedem o shaft. Cada um mostra o pior fato, com a medida, e quantos outros há, como em "E mais 2." Abra **Detalhes técnicos** para ver todos os fatos, do pior para o mais leve, os elementos e as medidas.

A classificação responde o que falta para o shaft existir. Ela é a do pior fato que é só daquele lugar. Conta a prumada inteira: a parte reta acima do desvio, o desvio e a descida abaixo dele, até a saída. Uma viga perto do tubo três andares abaixo pesa como a do andar do desvio.

| Classificação | O que leva a ela e o que fazer |
| --- | --- |
| **Sem saída** | O lugar foi reprovado, a prumada não passa da primeira laje, nenhum desvio chega à saída ou os tubos se cruzam no desvio. Mude o lugar do shaft. Se o desvio **cruza o de** outra origem ou **passa pela prumada** dela, mova a reserva que a linha indica pelo código. Se for **Sem rota até a reserva inserida**, nenhum caminho chega ao lugar em que ela está: confira o desvio em corte ou mude o shaft. Se for **O desvio não chega à saída**, a prumada para de novo embaixo da reserva inserida, como quando aparece uma viga depois dela: mude a reserva de lugar ou continue a descida em outra transição. |
| **Muda projeto de outro** | A classificação diz de quem é o projeto. Da estrutura: menos de 3 cm até a viga, viga no nível em que o tubo sai, ou reserva que passa da borda da laje. Da arquitetura: o forro lido precisa baixar, há contato com bancada ou box, a reserva fica sobre uma peça ou armário, ou não tem parede nem pilar de apoio. |
| **Falta conferir** | Meça ou desenhe o corte. O forro não foi lido no ponto crítico do desvio, as curvas não fecharam, uma curva ou bolsa toca uma parede no meio do caminho, falta folga para as abraçadeiras, a descida passa por um vazio grande da laje, algum tubo não coube na reserva inserida, ou a descida continua em outra reserva inserida mais abaixo: confira nela o caminho até a saída. Antes de refinar, todo desvio fica aqui: as bolsas e os ângulos do traçado inicial ainda não foram conferidos. Se o motivo for **Sem montagem com curvas de 45° e 90°**, o refinamento já tentou e não encontrou encaixe: refaça o traçado do desvio. |
| **Só pedir o furo** | Falta apenas a passagem: a laje no caminho da prumada, uma laje no meio do pé-direito ou uma parede leve que o tubo atravessa. Reúna os lugares numa lista só para a estrutura. |
| **Pronto** | A passagem já existe em todas as lajes e as verificações não apontaram interferência. Valide as dimensões reais e o uso das aberturas existentes. |

A curva que sai do shaft ou chega a ele junto da parede em que ele se apoia não conta como curva no meio do caminho. O forro que não foi lido usa o pé-direito informado e pede medida, sem mandar a arquitetura baixar. Laje sem furo, vão a confirmar como shaft e leitura incompleta valem para quase todos os lugares. Depois de **Planejar transições do pavimento**, eles viram uma linha cada, acima da lista, com a quantidade de lugares, abaixo da conta das classes, como em "3 sem saída · 8 mudam projeto de outro · 3 a conferir · 8 só pedem o furo". A mesma conta aparece em **Refinar soluções** e acompanha as caixas marcadas. Nos detalhes de cada lugar, aparecem como **Lembrete** e não mudam a classificação. Quando os tubos do mesmo shaft encontram coisas diferentes na laje, como um no vazio grande e outro na laje cheia, os detalhes trazem as duas.

O que impede a conferência, como a laje ou a estrutura de um pavimento que não veio na leitura, aparece primeiro, em negrito, com o nome dos pavimentos. Nenhum lugar sai como **Pronto** enquanto isso faltar. Se só um lugar passa pelo pavimento sem leitura, a falta conta como fato dele.

Cada proposta mostra a classificação e o pior fato **Antes** e **Depois**, com ela sozinha. As alternativas para descidas bloqueadas seguem o mesmo formato. Quando a classificação fica igual ou melhor em todos os lugares da proposta, a posição inicial indica qual proposta comparar. Quando piora em algum, mesmo no de outro desvio, a proposta traz **Não recomendada**, com o lugar e as duas classificações. Você ainda pode marcá-la. Marque o conjunto para ver o resultado, inclusive as pendências que permanecem. A coluna **Motivo** da lista mostra a classe, o pior fato e, quando há desvio, o percurso em planta e o pavimento, como em "Desvio de 2,40 m em Tipo 2". Ela já vem no plano, antes de refinar, e muda quando você aplica uma proposta. Ao inserir, a classe, o pior fato e os pavimentos com leitura incompleta também entram em **Observações** da família. Escolha a linha para ver o que fazer, até onde a prumada desce reto e o que a para. Se o pavimento tiver apenas descidas retas, também é possível abrir a conferência. A classificação orienta a revisão e mantém as regras de inserção do plano.

- **Partida e chegada** identificam as lajes em que a projeção das bolsas ainda encontra material, a espessura lida, a quantidade de eixos e as redes atingidas. **Em projeção** indica ventilação ou pluvial, redes para as quais o estudo não traça o desvio em 3D. Se a bolsa couber no vazio inferior e encontrar uma camada imediatamente acima, aparece **possível capa**. Uma passagem no teto e outra no piso podem depender de liberações diferentes. Valide cada furação com a estrutura. O plugin não corta o modelo.
- **Paredes leves** são contadas por eixo e por elemento do vínculo. A lista separa os trechos retos dos contatos estimados com curva ou bolsa. Um mesmo elemento pode receber dois eixos. O piso da arquitetura aparece à parte.
- **Bancadas e boxes** são conferidos com as reservas e os tubos verticais, inclusive nas descidas retas. A análise usa os contornos e as alturas das partes lidas. Uma divisória fina de altura parcial próxima ao chuveiro pode indicar um box. Verifique em corte os recortes das peças, as malhas importadas, a abertura das portas e o acesso à marcenaria.
- **Abraçadeiras e acesso** usam uma estimativa de 50 mm sob o tubo, considerando o rebaixo proposto e a folga já incluída na rota. A indicação mostra quanto falta. Se o desvio só couber com o forro mais baixo, ela traz as duas medidas e o pavimento, como em "Baixa o forro 120 mm em Tipo 2 e ainda pede 20 mm para abraçadeiras.". Verifique as dimensões dos suportes reais.

Após acomodar as bolsas, o cálculo testa até oito combinações das filas de partida e chegada. Pode afastar a chegada da parede dentro da reserva. Se a partida ainda atingir uma laje sem vazios ou houver interferência com uma peça de arquitetura, o cálculo também pode testar até quatro reservas próximas com quatro combinações cada. A busca respeita as posições fixadas, a declividade e o rebaixo. Admite um acréscimo total de percurso de até a soma dos diâmetros nominais dos eixos para reduzir interferências. Se nenhuma alternativa passar, mantém a montagem para conferência.

### Vazios das lajes e montagem

Se o traçado inicial de um vizinho impedir uma montagem, o refinamento tenta de novo depois que esse vizinho ganha uma montagem. A nova tentativa confere os tubos e as bolsas de todos os desvios já definidos.

Em lajes com vazios, o cálculo pode deslocar a fila inteira até as extremidades da reserva de partida quando há um pluvial junto dos outros tubos. Na chegada, pode testar a fila mais próxima da face do shaft. As bolsas precisam caber na reserva e a descida precisa manter o alcance e a ventilação. Confira em corte as passagens indicadas e o espaço para a fixação dos tubos.

Se o vão mais próximo aceita o tubo reto, mas falta profundidade para a bolsa de um desvio, a análise pode sugerir outro vão da arquitetura. Ele precisa permitir pelo menos a mesma descida, sem novos avisos de passagem. A preferência respeita os pontos manuais e as reservas já reconhecidas. Confira em planta se o vão é de fato um shaft e se o ramal do aparelho chega até ele.

Quando a laje muda de altura, o traçado pode começar mais baixo para passar sob o primeiro degrau da rota. A montagem ainda precisa respeitar a queda, o espaço das conexões e a altura do forro ao longo de todo o percurso.

O refinamento testa outras posições para a fila de tubos no mesmo contorno. Na partida, consulta os vazios da laje de teto do pavimento de transição. Na chegada, consulta os da laje de piso. Pode inverter a fila ou ocupar dois vazios separados por uma nervura, também quando a reserva tem só dois tubos: um em cada ponta. Mantém a identificação de cada rede e confere novamente a descida. As partidas de origens agrupadas e as posições já fixadas permanecem no lugar. Se o shaft do tipo já está no modelo, um pouco fora do lugar proposto, a fila nova continua inteira dentro dele. Se por isso as curvas não cabem, o desvio fica sem montagem, e os detalhes dizem qual é o shaft e a que distância ele está do lugar proposto: ajuste-o e analise de novo. Se os tubos do plano estavam fora do shaft e a fila nova entra nele, o aviso some e a reserva passa a entrar com **Inserir reservas**.

Se as bolsas ainda tocarem uma laje com vazios, o refinamento pode propor deslocar a reserva do tipo em até 2 m. Ele testa o encaixe nas faces de paredes e pilares, inclusive em outra orientação, e dá preferência ao aproveitamento de enchimentos. Respeita as dimensões informadas. Com profundidade automática, experimenta de 120 a 240 mm, em passos de 40 mm. Leva até oito posições por origem à montagem e conserva a posição anterior na lista.

A troca precisa liberar a passagem das redes ativas em pelo menos uma laje vazada, reduzir os contatos e manter a queda, o atendimento e o limite de rebaixo. Também precisa preservar as passagens nos andares acima do desvio. Quando só um desvio vizinho impede o encaixe, o cálculo pode deslocar seus pares de curvas de 45° em até seis tentativas, mantendo as pontas e o limite de percurso. O plano identifica o desvio ajustado.

Confira o ramal entre cada aparelho e a nova posição. Para chuveiros, a sugestão pode ficar além de uma divisória fina de altura parcial, no ambiente da bacia, mesmo que ela comece no piso. A divisória que chega à laje ou à viga do teto separa dois ambientes e não conta. A lista sinaliza essa situação. Verifique o box, o uso das louças e, junto às bancadas, o acesso às conexões e a marcenaria.

Para DN 100, o estudo reserva 120 mm de diâmetro para a bolsa, com base em um joelho de aproximadamente 115 mm medido no Revit. Dois desses tubos pedem pelo menos 130 mm entre centros, incluindo 10 mm de folga. Se o diâmetro externo for maior, vale o maior. Para outros diâmetros, o cálculo usa o externo do tubo. Confira as dimensões da família que será usada na obra.

Nos desvios, o cálculo testa ligações diretas, giros de 45° em 3D e chegadas escalonadas para várias redes. Verifica a queda, a passagem sob a estrutura e sobre o forro, as paredes leves e o espaço entre as redes. A bolsa de um desvio também não pode entrar no tubo nem na bolsa do vizinho: sem espaço para os dois, o desvio fica sem montagem, e o aviso diz o nome dele. Entre as montagens sem contorno que cabem num lugar, fica com a que não baixa o forro ou, se todas baixam, com a que baixa menos. O contorno de um obstáculo só é tentado nesse lugar quando nenhuma montagem sem contorno serve, mesmo que ele baixasse o forro um pouco menos. A conferência com paredes e lajes, que vem depois, ainda pode trocar a rota por outra de mesmo rebaixo que atinja menos parede ou laje. Entre duas curvas seguidas, reserva o comprimento das duas peças inteiras, do centro de cada joelho à face da bolsa:

| Diâmetro | Joelho de 45° | Joelho de 90° |
| --- | --- | --- |
| DN 100 | 82,7 mm | 109,8 mm |
| DN 150 | 104,6 mm | 146 mm |

As medidas são da linha de esgoto Série R do catálogo público da Tigre. As peças da Série Normal são menores e também cabem. O joelho de 90° entra só nas pontas do desvio, onde ele encontra as prumadas. O contorno com curvas de 45° tem as próprias tentativas, separadas das rotas simples. A busca tem limite de tentativas. Quando o encaixe falha, a proposta inicial permanece identificada para revisão. Uma conexão nominal de 90° na passagem para a vertical precisa admitir a inclinação do trecho.

Confira em corte as lajes indicadas no plano. Um vazio na laje nervurada pode ter uma capa contínua por cima. A conferência usa os contornos e furos lidos no modelo. O comando não abre furos nem autoriza cortes na estrutura.

Ao levar a sugestão para outra planta, **Analisar** mantém as partidas e verifica de novo a montagem com os dados atuais. A janela distingue uma mudança dos tubos dentro do mesmo contorno de uma mudança da própria reserva.

### Tempo de cálculo e reanálise

**Buscar alternativas** pode aproveitar até duas grades de passagem do último pavimento analisado na janela. Os caminhos são conferidos novamente. Alterar as áreas sem tubo, a altura livre ou a curva exige refazer a grade.

A primeira análise inclui a leitura dos vínculos. Na mesma janela, enquanto a leitura continuar válida, é possível ajustar **Meu ponto** e analisar de novo. O comando refaz a distribuição do tipo, aproveita os desvios cujas condições permaneceram iguais e a causa de quem ficou sem proposta, inclusive com as mesmas áreas marcadas na planta, e confere o conjunto das reservas, inclusive os shafts já inseridos abaixo. Uma mudança no pé-direito ou na curva exige recalcular a queda e o percurso. Ao reler o modelo, o comando descarta os resultados anteriores.

O cálculo das origens independentes roda em paralelo sobre a geometria já lida. A ordem usada nos empates é a mesma em todas as execuções. A busca mantém o passo de 100 mm e as verificações de folga. Trocar de planta não interrompe o cálculo. **Cancelar** ou **Esc** devolve a lista anterior, com as marcas e as propostas aceitas. Se o modelo ou uma escolha mudou, ela volta só para consulta e pede outra análise.

### Quando o plano sugere mudar o shaft no tipo

Se uma origem ficar sem combinação até a saída, o cálculo volta aos cantos do ambiente que estavam ao alcance dos aparelhos na análise do tipo. Para cada pendência, testa até três cantos, priorizando descida direta, menos avisos e menor distância ao aparelho. Se ainda precisar de desvio, recalcula as rotas individuais da nova posição nos níveis alcançáveis e refaz a seleção do pavimento com as opções das outras origens.

A primeira troca que atende a origem sem perder nenhuma das já atendidas passa à linha principal. O grupo de aparelhos permanece junto, as descidas retas ficam protegidas e a nova posição precisa comportar os tubos sem encurtar a ventilação nem introduzir avisos na descida. O cálculo preserva pontos manuais e posições já inseridas. Se os cantos disponíveis falharem, a pendência continua na lista.

Em **Transições do pavimento**, confira o deslocamento entre centros, o novo apoio e as distâncias do aparelho à borda do shaft. A linha **posição anterior** permite comparar as duas propostas. Confira o ramal no tipo, inclusive sua queda e eventuais travessias de parede. A distância exibida é geométrica e pode aumentar mais de 50 cm nesta revisão. O trajeto até o aparelho fica fora da simulação do desvio. Se a nova posição descer reta, ela conta no atendimento das origens e dispensa uma reserva de transição.

Para aproveitar o desvio recalculado, selecione a nova linha principal e marque **Usar sugestão do pavimento**. A posição anterior mantém os tubos originais e fica fora do plano. A análise não move elementos no modelo.

### Interpretar a prévia 3D

O cálculo estende cada rota até o tubo na reserva usando sua declividade, inclui os trechos verticais do andar e estima o raio do eixo da curva pela descida informada, com mínimo de metade do diâmetro externo. Pode eliminar uma pequena mudança de direção criada pela malha junto à ponta se a ligação direta preservar a queda e passar pelas verificações de espaço.

Quando falta reta entre curvas, o cálculo tenta realinhar a saída da prumada ou chegar ao tubo diretamente ou de frente para o shaft. Se houver mais de um tubo, pode antecipar a virada para dar espaço a cada curva. O ajuste mantém o raio, respeita a declividade mínima e verifica novamente a passagem pelos obstáculos dentro do rebaixo previsto. O forro termina na borda da reserva. A conferência da estrutura e das áreas sem tubo vai até a descida.

Em **Planejar transições do pavimento**, a comparação, a descrição e o total usam o percurso em planta até o tubo na reserva, medido entre os vértices antes de arredondar as curvas. O detalhe 3D indica **ponta ajustada** quando o eixo mudou. Na análise individual, a rota comum termina na célula de chegada. A montagem refinada de uma sugestão reaberta vai até o tubo.

O volume considera o diâmetro externo e as curvas são aproximadas por segmentos. Se não couber uma curva, a vista mantém os vértices teóricos e avisa. Não aprove a montagem com esse aviso sem conferir as conexões. Verifique as peças de catálogo, bolsas, abraçadeiras, inclinações e interferências das curvas com os sólidos reais em corte. Pluvial e ventilação ocupam espaço na reserva e ficam fora das rotas horizontais simuladas. A prévia não cria tubos nem conexões no modelo.

### Desvio no lugar do pluvial ou da ventilação

O estudo não traça o pluvial nem a ventilação, mas sabe onde eles sobem e descem no shaft de origem e no novo. Quando um desvio de esgoto passa por esse lugar em planta, a janela avisa. O plano inicial dá só a quantidade de desvios. Depois de **Refinar soluções**, cada sugestão diz qual é o tubo e de quem ele é, por exemplo, **pluvial do próprio shaft, na partida** ou **ventilação do shaft de Chuveiro 2, na chegada**.

- Troque a ordem dos tubos no shaft para tirar o pluvial ou a ventilação da frente do esgoto.
- Se a ordem não puder mudar, confira em corte. O desvio pode caber por baixo ou por cima do outro tubo.

**Ver desvios em 3D** e a planta do pavimento da transição mostram o tubo atingido na cor de aviso, do próprio shaft ou do vizinho. No 3D, a altura dele é só a do desenho. A conferência é em planta, com o diâmetro das bolsas do desvio, e não muda as propostas nem a ordem delas.

### Compartilhar uma transição

Em **Estudar um shaft comum**, a janela lista as posições principais do mesmo estudo que param no mesmo pavimento, com prioridade para a mesma barreira e depois para as mais próximas. Cada par de origens deve estar a até 4 m entre centros, sem sobrepor as reservas de origem nem repetir aparelhos. Esse raio limita a busca. Só entram linhas com todos os tubos e pelo menos uma rede com rota. Sem marcar outra origem, o comando leva apenas a linha selecionada. A escolha é independente das marcas de inserção e se desfaz ao trocar de linha.

Cada tubo conserva sua rede, posição e diâmetro. A ventilação segue até onde houver aparelho em cada descida. Na planta indicada, mantenha as prumadas trazidas e a saída de esgoto, sem **Destino** manual. O cálculo testa também os pontos médios entre as origens projetados nas faces de apoio e, com três ou mais origens, o centro médio do grupo.

**Compartilhamento na transição** compara a primeira posição comum com descida conferida e as primeiras posições individuais calculadas nas mesmas condições. O grupo usa as dimensões da janela. Cada posição individual usa o tamanho sugerido para seus tubos. Leia o percurso somado, o maior rebaixo necessário e quantas descidas chegam à saída sem nova parada. As primeiras escolhas individuais podem ocupar o mesmo espaço. Um alerta identifica essa sobreposição. O estudo faz uma análise adicional por origem e pode ser cancelado.

Para duas ou três origens cujas primeiras reservas se sobrepõem, a janela procura também uma combinação separada. Testa até 20 opções por origem que chegam à saída, exclui reservas sobrepostas, trechos de eixo coincidentes, tubos que se cruzam e chegadas no mesmo ponto. Prefere o menor rebaixo máximo e depois o menor percurso somado. Essa comparação vale dentro do grupo. Para adotar a alternativa, reanalise cada origem no apoio indicado e confira seus avisos.

Confira os avisos da linha antes de inserir. Se os eixos coincidem em planta, a janela indica o maior trecho reto em comum e procura uma alternativa que chegue à saída sem esse trecho. Uma chegada ao mesmo ponto também pede revisão. Confira em corte as cotas, as conexões e a folga de montagem. As rotas chegam à célula de cálculo junto ao shaft. A inserção cria somente a reserva marcada.

### Como comparar desvios

Quando há uma saída de esgoto e nenhum **Destino** manual, o cálculo testa também o alinhamento do centro do shaft com cada prumada que tem rota, mesmo entre os passos de 25 cm da parede ou do pilar. Cada posição passa pelas mesmas verificações de espaço, rota, queda e descida.

1. Entre as opções que vencem a primeira laje, vêm primeiro as que cabem no forro atual. Dentro de cada grupo, o cálculo prefere chegar à saída. Quando há outra transição pela frente, prefere atravessar mais pavimentos antes de parar. Uma descida sem conferência fica atrás das paradas conhecidas.
2. Se for preciso baixar o forro, o cálculo compara rebaixos em faixas de 20 mm antes de comparar comprimentos. Assim, pode sugerir um caminho mais longo que passa ao lado de uma viga e preserva mais pé-direito.
3. Dentro de cada faixa de 50 cm de rota, a preferência é pela maior folga estrutural até 30 mm, menos tubos de fora e menos alertas na descida. Depois contam as vigas e as paredes atravessadas. Os 30 mm são o critério de aviso do cálculo. Confira o espaço de montagem.
4. Em empate nesses critérios, o cálculo prefere o shaft que avança menos no ambiente. Com o mesmo avanço, prefere preservar os armários e depois aproveitar a face de um pilar. Por último compara a sobra de queda e o comprimento exato.

Se manter o forro atual levar a outra parada, veja abaixo da tabela se há uma alternativa que chega à saída com rebaixo. A nota indica a face, a rota e o rebaixo estimado. O cálculo preserva espaço na lista para uma alternativa compatível com a primeira sugestão, respeitando os locais já inseridos. Nenhum rebaixo é aplicado ao modelo.

Se optar por shafts separados, marque a primeira reserva como **Aprovado** antes de estudar a próxima. Uma mesma face pode aparecer em mais de um estudo.

O modelo só muda em **Inserir marcados**, e um Ctrl+Z desfaz a inserção inteira.

Na janela, Esc cancela o cálculo em andamento ou fecha a janela ociosa. Abrir outro comando do Hidro ou trocar de projeto também a fecha.

## Como ler a lista

### Enchimento junto ao pilar

Na análise por aparelho e nas transições com descida, o detalhe da linha identifica o pilar e sua face. No **enchimento frontal**, a largura do shaft acompanha a face. No **enchimento lateral**, a ponta do shaft encosta nela. Em um pilar isolado, o cálculo testa o prolongamento de um lado reto até o comprimento desse lado. O retângulo conserva as dimensões da fila de tubos.

O canto livre encostado em duas paredes vem primeiro. O canto em cima de louça, tanque ou lavadora conta como se estivesse 1 m mais longe. Uma quina alinhada ao pilar também pode receber o shaft onde falta uma segunda parede. O cálculo procura os limites do pilar na face acabada da parede, mesmo entre os passos de 25 cm. Para reconhecer o alinhamento, admite até 30 mm entre a borda da reserva e a face estrutural. Essa medida é uma hipótese de acabamento e não muda a folga exigida dos tubos. A parede, o pilar, as áreas proibidas e os vãos continuam sujeitos às verificações da análise.

O vão existente da arquitetura mantém a preferência no pavimento tipo. Ao comparar opções da mesma quina com o mesmo avanço, interferência com louças, quantidade de avisos e largura, o cálculo favorece o encaixe no pilar. Confira as bancadas, o espaço de montagem e os pavimentos em que a seção do pilar muda.

### Recuos e fundo de armário

Entre dois retornos de parede ou pilar, a análise testa as duas pontas do espaço livre. A profundidade útil vai até a lateral mais curta. A indicação **recuo de 140 mm, avança 61,6 mm** significa que a reserva tem 201,6 mm de profundidade e ultrapassa a boca do recuo em 61,6 mm. **Sem avanço** indica que ela cabe inteira em planta. Confira o fechamento e o acesso para manutenção.

Se a primeira opção já chega à saída, mas avança no ambiente, a nota abaixo da tabela pode indicar outra que cabe inteira num recuo. A nota mostra a rota e o efeito no forro quando essa alternativa leva todos os tubos à saída e pede no máximo 20 mm de rebaixo. Esse limite serve apenas para destacar uma opção na lista.

**Fundo de armário** sinaliza uma possibilidade a compatibilizar com a marcenaria, para onde falta um canto de duas paredes. A análise exige um móvel retangular encostado no apoio, com frente identificada e voltada para o ambiente, base até 20 cm do piso e espaço para toda a reserva na metade traseira. Confira prateleiras, gavetas e instalações antes de aprovar.

### No pavimento tipo

**Evita desvio em** identifica o pavimento em que a posição original parava. Compare a nova posição com o canto anterior, na linha de cima ou na de baixo. A distância exibida vai do aparelho à borda do shaft em planta. Confira o percurso e a queda do ramal antes de inserir.

Quando um canto vence a primeira laje e para antes da saída, o cálculo procura outro canto a até 1 m do aparelho. Se precisar, testa um deslocamento de até 1 m na mesma face, alinhado com as bordas do apoio ou do obstáculo no pavimento da parada. Só um lugar encostado em duas paredes toma a vez do canto. O deslocamento que encosta em uma parede só aparece na linha de baixo, como **na mesma parede**, quando nenhum canto a até 1 m chega à saída. Outro canto a até 1 m que chega à saída também aparece embaixo. A reserva continua no ambiente do aparelho. Vãos da arquitetura e reservas compartilhadas ou já inseridas mantêm sua posição.

A nova opção só passa à frente se chegar à saída com todos os tubos, preservar a ventilação considerada e não acrescentar interferências. Se o canto original aproveita um pilar, o substituto também precisa aproveitar um pilar. A troca de canto não pode aumentar o avanço no ambiente. O cálculo confere o fechamento inteiro diante das esquadrias nos andares inferiores.

A distância ao aparelho pode aumentar até 50 cm nessa comparação. Os limites de 50 cm e 1 m são critérios de seleção do programa. Confira o ramal e as folgas de montagem no modelo.

- **Local** junta os aparelhos que dividem um vão ou ocupam o mesmo lugar. A linha recuada permite comparar outro canto. **Distância** mede do aparelho ao retângulo do shaft. Em uma linha compartilhada vale o primeiro aparelho.
- **Reto até** mostra a saída ou o teto em que a descida parou. Veja **Motivo** e os detalhes antes de aceitar o lugar. Com um plano, **Motivo** diz também o desvio proposto, com o percurso e o pavimento. Quando o texto fica longo, sai o pavimento, que está nos detalhes, e o percurso continua. Um vão ou bloco pode ser apenas parte da parede. Se precisar descartá-lo, marque **Sem shaft** ali e repita.
- A fila de tubos desce no meio da profundidade do shaft. Se ela parar numa peça e o shaft for mais fundo que a fila, o cálculo também a testa junto de cada face e fica com a que desce mais. O detalhe da linha diz a que distância da parede do fundo ela ficou.
- A caixa **Mostrar** no fim da lista revela pias e áreas de serviço a menos de 2,50 m de um shaft de chuveiro. A dica indica qual. As que já têm shaft próprio aparecem sempre. Ao esconder as linhas, a janela desmarca essas opções. A proximidade sozinha não reserva lugar para a gordura.
- Se o botão de transição estiver desativado, veja a dica. Se a descida já chega à saída, encerre ali. Se não vence a laje inicial, tente outro lugar. Se faltou a descida, confira a saída, retire **Destino** e repita a análise. Reanalise também após mudar o modelo ou recarregar um vínculo.

### Na descida

| Efeito | O que conferir |
|---|---|
| A prumada para | Área bloqueada, escada, vaga, porta, janela, louça, interferência estrutural ou falta de apoio próximo. Confira o obstáculo na planta indicada e estude a transição |
| A prumada segue com aviso | Folga pequena, parede comum, vidro do box, bancada, trecho fora da laje ou viga no solo. Confira a posição e o espaço para montagem |
| O shaft passa por uma abertura da laje | Conta o furo na peça e também o vão cercado por lajes e vigas em toda a volta, até o tamanho de um shaft: 0,60 m² e 2 m de lado. O desvio também parte dela. Um pátio cortado por vigas em vãos pequenos pode cair aqui. Confira se a passagem está livre |
| O shaft fica fora da laje | É o lado aberto: a borda do prédio, ou um vazio maior entre as peças, como pátio, poço de luz, escada e elevador. Confira em corte |
| A leitura ficou incompleta | Confira níveis, vínculos, fontes e estrutura. Sem arquitetura suficiente, a descida pode ficar sem conferência. No solo, confira a fundação separadamente |

### Na lista com rota

- **Local** diz o pilar ou a parede e a face. "Face norte" é a que olha para o +Y do projeto, que pode não ser o norte verdadeiro.
- **Rota** soma o caminho de cada prumada até o shaft e, dali ao destino, um tubo por rede.
- **Vigas** conta as vigas que descem abaixo da laje e sob as quais a rota passa; a viga no nível da laje, ou da laje mais baixa ao lado do tubo, não conta. **Paredes** conta as da arquitetura que ela atravessa.
- **Sobra** é a menor distância entre o tubo, já com a queda, e o ponto mais baixo em que ele cabe sobre o forro.
- **Forro mais baixo:** pela rota calculada, o tubo só passa se o forro baixar o valor mostrado, de até 30 cm. Na lista, a sobra aparece negativa. Esses locais vêm depois dos outros.
- **Situação** diz por que um **Meu ponto** foi reprovado. O que fazer aparece abaixo da lista, com a linha escolhida.
- **Já inserido:** o lugar já tem um shaft sugerido, com o código dele. No tipo, é o shaft daquele aparelho, no lugar em que ele está agora.
- **Não conferido:** a leitura do modelo ficou incompleta. O motivo aparece em **Resultado não conferido**, abaixo da lista, como um vínculo descarregado ou a falta de parede, porta e forro da arquitetura no pavimento. Prédio sem viga também sai assim: a leitura não sabe se a viga faltou, e quem confirma é você.

## Avisos que pedem decisão

- **A prumada não tem espaço livre onde está:** ela desce encostada ou por dentro de um pilar, viga, escada, área sem tubo ou shaft aprovado, e o desvio começa ali. O aviso diz em quantos milímetros de rota a folga de 30 mm volta. Afaste a prumada ou confira o começo do desvio no lançamento. No plano das transições, o aviso sai na sugestão e pesa na escolha dela.
- No plano, o aviso que vale para o pavimento inteiro sai uma vez, com o nome dos pavimentos que têm desvio, como **2º PAVTO e 3º PAVTO · Onde não há piso acabado lido…**
- **Sobre parede fina:** a parede da arquitetura de até 6 cm, como a que só fecha um shaft, não impede o local. Ela muda com o shaft: combine com a arquitetura. Sozinha, ela não gera sugestão, mas **Meu ponto** encosta nela.
- **Sem pilar nem parede embaixo** indica falta de apoio próximo. Sem saída informada, combine o apoio com a arquitetura ou indique um destino. Com a descida calculada, confira o teto de parada e estude o desvio.
- **Solto no ambiente:** **Meu ponto** ficou a mais de 30 cm de pilar e parede. Pede aval da arquitetura.
- Se os tubos não couberem, confira o tamanho mínimo indicado. Aumente a largura ou a profundidade, ou apague a medida para voltar ao valor sugerido. Confira também as redes que ficaram de fora de um vão estreito.
- Quando faltar a laje do teto, confirme a altura do piso acabado ao fundo da laje antes de inserir. Se a seleção mudar enquanto o Revit estiver ocupado, selecione de novo a linha desejada e repita **Levar para a transição**.

## O que a conta não inclui

- O comprimento não inclui ventilação do desvio, inspeção nem dimensionamento do tubo. Também não inclui o pedaço entre a última célula da grade e o tubo no shaft.
- A coluna de sobra usa a folga da grade. Consulte a estimativa adicional de montagem em **Compatibilização da seleção**.
- As zonas de sobrepressão do desvio não são conferidas.
- A descida de 80 mm na partida serve a joelho ou curva curta. Curva longa pede perto de 145 mm: aumente o valor na janela.

## Depois de inserir

Em planta baixa, o shaft aparece com preenchimento verde claro e um X verde escuro. A hachura fica atrás das tubulações e acompanha as dimensões e o giro do shaft. Em 3D, aparece o volume translúcido. Se o projeto já contiver uma versão anterior da família, o plugin a preserva. Para atualizar o desenho, recarregue a [família do pacote](../src/TrichesMEP.Hidro/familias/Shaft_Sugerido_TrichesMEP.rfa) no projeto.

A família **Shaft_Sugerido_TrichesMEP** vai do piso acabado ao fundo da laje e guarda código, prumadas, comprimento, vigas, sobra e avisos. A linha passa a **já inserido**, com o código, como SH-01. Nas propriedades, escreva em **Situação (Shaft)** uma destas palavras:

- **Sugerido:** a nova análise mostra o shaft, com o código, na linha do aparelho que ele atende. As reservas de transição aparecem em **Já inseridas**, no resumo do plano.
- **Aprovado:** o lugar fica ocupado, e nenhum outro shaft é proposto ali. Vale também para o tubo horizontal, que contorna o shaft com a mesma folga de uma área sem tubo. Só a prumada que já desce por ele pode sair dali.
- **Descartado:** a nova análise o ignora, e o código dele não se repete.

O campo é de texto. Qualquer outra palavra, como "Aprovada", conta como Sugerido.

Nenhuma análise altera nem apaga um shaft que já está no modelo. Contam os shafts do nível analisado e, ao planejar as transições, também os dos pavimentos de baixo.

### Quem cada shaft atende

Ao inserir pela lista do tipo ou por **Levar para a transição**, o plugin grava no shaft os aparelhos que ele atende. Na reserva de transição, grava também o lugar do shaft no tipo de onde os tubos saem. Esse dado não aparece nas propriedades e não muda o desenho. Com ele, a nova análise mostra o shaft na linha do aparelho mesmo que você o mova, mude o tamanho ou tenha escolhido outro canto, e a descida é calculada a partir dali.

- **Para trocar de lugar**, mova o shaft no Revit e analise de novo. Para voltar a receber sugestões, marque-o como **Descartado**. O **Inserir marcados** recusa um segundo shaft para o mesmo aparelho e diz o código do que já existe. Se quiser mesmo um shaft a mais, use **Meu ponto**.
- **Dois shafts para o mesmo aparelho**, por exemplo depois de copiar um deles no mesmo banheiro: o aviso traz os dois códigos. Se a cópia ficou com o mesmo código, traz também o id de cada shaft. No Revit, use **Selecionar por ID** para achar o que sobra. Vale o Aprovado ou, sem Aprovado, o de menor código. Marque o outro como Descartado.
- **Shaft do tipo copiado para o banheiro vizinho:** com o original no modelo, a cópia passa a valer para o aparelho mais perto dela, na linha dele. Na transição, use **Levar para a transição** em cada origem em vez de copiar a reserva: a cópia continua sendo da origem do original.
- **Dois aparelhos iguais de costas**, um de cada lado da parede: cada um tem o próprio shaft. Se um deles sair da arquitetura, o shaft dele não passa para o vizinho, e o aviso diz qual ficou sem aparelho.
- **Shaft copiado para outro pavimento:** a cópia não atende os aparelhos do original. Ela conta só pelo lugar que ocupa.
- **Aparelho que mudou mais de 30 cm na arquitetura:** a distância é medida no centro da peça. Na área de serviço, basta um dos tanques ou lavadoras continuar no lugar. Se nenhum continuar, a linha dele volta a receber sugestão, e um aviso diz qual shaft ficou sem aparelho. O aparelho incluído com **Clicar aparelho** precisa ser clicado de novo ao reabrir a janela.
- **Reserva de transição sem o shaft do tipo:** a linha do aparelho segue o lugar gravado na reserva, também quando o plano ou o refinamento o mudou ou quando você levou outro canto da lista. Ela volta à sugestão de hoje se a arquitetura tomou aquele lugar, se outro shaft o ocupa ou se a reserva passou a Descartado.
- **Reserva de transição que deixou de servir**, porque a prumada agora desce reto ou para mais acima: ela sai do plano com aviso e continua ocupando o lugar. Se não vale mais, marque-a como Descartado.
- **Reservas feitas a partir de outro andar que se repete:** o plano parte só das reservas do pavimento analisado. Um aviso diz quais foram feitas a partir de outro, para aparelhos no mesmo lugar em planta. Se as prumadas são as mesmas, analise a partir daquele andar ou marque as antigas como Descartado antes de inserir outras.

Os shafts inseridos até a versão 1.0.5, os de **Meu ponto** no tipo e os de tubos escolhidos à mão não têm esse dado. No tipo, eles valem pelo lugar: a sugestão que se sobrepõe a um deles mostra o código, e, se houver vários, aparece o de maior área em comum. Se os tubos da proposta ficam fora do shaft, ou se ele foi inserido para outra descida, a linha passa a **Falta conferir** e os detalhes dizem o que conferir.

**Projeto com shafts da 1.0.5.** Como o shaft do tipo não diz quem atende, **Inserir também os desvios** deixa a reserva dele de fora quando:

- ele está fora do lugar proposto, ou foi inserido para outra descida; ou
- num andar por onde a prumada passa há um shaft que também não diz quem atende. Ele pode já ser a reserva. **Avisos do plano** e a pergunta dão os códigos.

Confira os códigos no Revit. Se já são as reservas destas prumadas, não insira outras. Se não são, selecione a linha e use **Levar para a transição**. Nos lugares que você marca, a reserva entra: leia antes os códigos na pergunta. Para a análise passar a reconhecer tudo, marque os shafts antigos, do tipo e das reservas, como **Descartado**, analise e insira de novo com **Inserir também os desvios**. Confira os novos antes de apagar os antigos.

Os campos de rota, vigas e sobra ficam em zero e as observações identificam o aparelho e a descida. Esses zeros indicam ausência de cálculo de rota.

## Limites

- A sugestão depende das paredes e dos nomes das peças lidas. Confira cubas, duchas externas, lavabos e áreas de serviço. Paredes genéricas, revestimentos separados e boxes estreitos podem ocultar um canto. Use **Meu ponto** onde a leitura falhar.
- O tamanho inicial é 750 × 120 mm para chuveiro e 450 × 120 mm para os demais aparelhos, sujeito ao espaço dos tubos. Confira bolsas e abraçadeiras antes do lançamento. A ventilação depende das peças lidas abaixo. O clique no tipo não cria peças nos andares inferiores.
- O cálculo não identifica o uso dos cômodos. Marque **Sem shaft** em salas e quartos que precisam ficar livres. Um vão desenhado apenas como objeto pode passar despercebido. Confira também se a fonte declara as paredes estruturais corretamente.

- A análise comum sinaliza interferências entre os tubos simulados. O planejamento exclui choques de volumes estimados na combinação escolhida. Confira as demais instalações, as origens pendentes e os desvios calculados em outros estudos.
- Quando a descida alerta para uma bancada retangular alinhada ao shaft, os detalhes estimam o avanço da reserva e dos tubos no contorno em planta. Verifique no corte se o tampo, a base ou as laterais ocupam essa faixa.
- A rota é de estudo. Ela ainda pode virar 90° onde a folga ou a altura não deixam a diagonal; a norma pede duas curvas de 45°.
- A busca pode não ver passagem de menos de 27 cm (32 no DN 150).
- A rota não passa por cima de pilar nem de parede estrutural que não chega à laje: vai por baixo ou dá a volta.
- Cada prumada tem a rota calculada sozinha, e duas podem passar pelo mesmo lugar.
- Fora do papel EST, o elemento genérico sem classe IFC não é lido. Em ARQ e EST, a análise avisa.
- Passagem sem porta não é reconhecida: a sugestão pode estreitá-la.
- Forro exportado como revestimento genérico não é lido, e a janela pede o pé-direito.
- Telhado, borda de laje, massa, bloco e sapata ficam fora. Dos três primeiros sai um aviso. Laje de fundação e rampa da estrutura contam como laje.
- Em **ARQ e EST**, o piso de 70 mm ou mais que o modelo não diz estrutural conta como laje onde não há outra, e o resultado sai não conferido.
- Em **ARQ**, viga, pilar estrutural, rampa e parede estrutural não contam como estrutura. Se o arquivo traz a estrutura do prédio, escolha **ARQ e EST**.
- Porta ou janela sem volume entra pela caixa que a envolve.
- Em vínculo IFC, o elemento genérico com a palavra "vaga" no nome da família e 800 mm ou mais no menor lado vira área sem shaft.
- Parede e pilar curvos, ou parede em pedaços, só entram na lista quando um trecho comporta o shaft. Nos outros, use **Meu ponto**.
- Sem laje lida, a rota pode passar até 300 mm fora do piso.
