# Changelog

Este arquivo registra as mudanças relevantes do TrichesMEP Hidro. O formato segue o [Keep a Changelog 1.1.0](https://keepachangelog.com/pt-BR/1.1.0/).

## [Não lançado]

### Adicionado

- Em **Planejar transições do pavimento**, a janela avisa quando o desvio passa pelo lugar do pluvial ou da ventilação, do próprio shaft ou do vizinho. O plano inicial dá a quantidade. Depois de **Refinar soluções**, a sugestão diz qual é o tubo, de quem é e o que fazer. **Ver desvios em 3D** e a planta mostram esse tubo na cor de aviso. O aviso não muda as propostas nem a ordem delas. Antes, nada avisava.

### Alterado

- Em **Refinar soluções**, quando as curvas não cabem no desvio escolhido, o cálculo tenta as outras posições já comparadas para a mesma origem, sem baixar mais o forro e sem somar mais de 1 m de percurso àquele desvio. A posição nova pode ficar em outro andar, até antes da parada da prumada: o motivo da proposta diz de onde o desvio sai, para onde vai e quais avisos surgem com a troca. O contorno com curvas de 45° também ganhou tentativas próprias. No prédio medido, os desvios sem montagem caíram de 12 em 58 para 9 em 62, com um tubo de esgoto, e de 24 para 15 em 57, com esgoto e pluvial. O refinamento mais demorado ficou mais lento.
- A janela de **Refinar soluções** mostra quantos desvios continuam sem montagem e o nome de cada um.
- Na classificação do refinamento, o desvio que o cálculo tentou montar e não conseguiu mostra o motivo **Sem montagem com curvas de 45° e 90°** e pede para refazer o traçado. Antes, aparecia outro motivo, como a parede leve, que agora fica nos detalhes.
- **Buscar alternativas** também separa aparelhos do mesmo tipo presos no mesmo shaft, como dois chuveiros ou duas pias de banheiros geminados. A proposta traz uma descida reta para cada um, e todas entram ou saem juntas. Antes, só separava dois aparelhos de tipos diferentes e dizia que não havia reserva livre mesmo quando havia.
- Em **Refinar soluções** e **Buscar alternativas**, o box modelado desde o piso, como parede fina, também conta como divisória, e a reserva do chuveiro pode ficar além dele. A divisória que chega à laje ou à viga do teto não conta como box. Antes, só valia o box que começava acima do piso.
- Em **Refinar soluções**, a reserva com dois tubos em laje nervurada também tenta um tubo em cada ponta, com a nervura no meio. Antes, essa posição só era testada com três tubos ou mais.
- Em **Planejar transições do pavimento**, o cálculo ficou mais rápido, principalmente em plantas com muitos furos de laje: no estudo medido mais pesado, o trabalho do processador caiu para cerca de um terço. As propostas são as mesmas de antes.
- **Inserir marcados** recusa um segundo shaft para o aparelho que já tem um e diz o código do que existe. Para trocar de lugar, marque o antigo como Descartado. Para um shaft a mais, use **Meu ponto**.
- Em **Planejar transições do pavimento**, a reserva já inserida entra no plano com o lugar e a descida dela. O resumo separa as **Já inseridas**, com o código, das que faltam, e as novas propostas desviam das inseridas. Um aviso diz quais reservas foram feitas a partir de outro andar que se repete. O shaft do tipo pode entrar antes ou depois da reserva: ela guarda de onde os tubos saem, e a linha do aparelho fica nesse lugar. Quando alguma origem fica sem proposta, as que ainda não entraram podem trocar de lugar para o plano atender mais origens. Antes, o plano propunha outra reserva para a mesma prumada.
- Em **Planejar transições do pavimento**, a prumada desce reta até onde para antes de contar o percurso. Um desvio antecipado só vence quando atende mais origens, reduz alertas de montagem, o maior rebaixo do plano ou avisos, ou quando evita baixar um forro que pode ficar como está. O maior rebaixo conta de 10 em 10 mm. Antes, um percurso menor bastava para desviar a prumada em um pavimento de cima, e o plano não contava quantos forros baixava. No prédio medido, os desvios antes da parada caíram de 28 para 16 em 57, os forros a baixar de 21 para 19 e o percurso somado de 204 para 200 m.
- Com outras peças de tubulação selecionadas, **Conectar**, **Conectar e Alinhar** e **Alinhar 3D** perguntam, antes de mover, se elas vão junto. Dá para mover só o elemento escolhido, mover também as outras ou cancelar. Quando o **Conectar** também oferece o giro, a pergunta é uma só. Antes, as outras peças giravam e andavam com o móvel sem aviso.
- O **One Click Modelling** estuda as posições da caixa e do ralo ao mesmo tempo, em vários núcleos do processador, e a prévia aparece em bem menos tempo. As opções, a ordem e os avisos são os mesmos. Antes, uma posição esperava a outra.
- Enquanto calcula, o **One Click Modelling** mostra uma janela com o andamento e o botão **Cancelar**, que também para o cálculo. Antes, o Revit ficava parado sem dizer nada.

### Corrigido

- Em **Analisar Shafts**, dois aparelhos de costas, um de cada lado da parede, contam como dois. Cada chuveiro, pia, tanque ou lavadora ganha o próprio lugar na lista, e clicar um deles não apaga o do vizinho. Antes, com parede de até uns 25 cm, os dois viravam um e faltava um shaft sem aviso.
- Em **Analisar Shafts**, o aparelho sem vão no próprio ambiente usa o vão mais próximo. Antes, na cozinha aberta para a varanda, um vão mais longe e sem ambiente dono passava à frente do que está atrás da pia.
- Em **Analisar Shafts**, o canto livre encostado em duas paredes vem antes da face solta de um pilar e do fundo de armário, que ficam para onde esse canto falta. Antes, um pilar escondido na parede tirava o shaft da cozinha do canto e o deixava no meio da parede.
- Em **Analisar Shafts**, **Evita desvio em** só troca o canto por outro lugar encostado em duas paredes. O deslocamento solto na mesma parede fica na linha de baixo. O outro canto a até 1 m que chega à saída volta a aparecer.
- Em **Analisar Shafts**, quando uma viga toma metade de um vão fundo, os tubos descem junto da outra face. Antes, a fila só era testada no meio da profundidade e o vão saía como **Inviável**.
- Em **Analisar Shafts**, o vão cercado por lajes e vigas em toda a volta conta como abertura existente, como o furo numa laje só. O desvio que sai dela é calculado como o que sai do furo. **Fora da laje** fica para a borda e para os vazios maiores, como pátio, escada e elevador. Antes, a passagem entre painéis saía como borda do prédio e, no pavimento analisado, o shaft nem entrava na lista.
- Em **Refinar soluções**, o trecho entre duas curvas reserva o comprimento das duas peças inteiras, conforme o diâmetro e o ângulo. Antes, o cálculo usava a mesma medida para qualquer ângulo e podia propor um trecho em que os joelhos não cabiam.
- Em **Planejar transições do pavimento**, o resumo diz que a contagem vale para esgoto, gordura e serviço quando o pluvial ou a ventilação ainda precisam de rota até o shaft novo. Diz também quantas origens ficaram fora do plano por ter tubo de fora do shaft. A sugestão avisa quando ocupa o lugar da prumada de uma origem sem proposta. O mesmo aviso em vários andares sai em uma linha só. Antes, a contagem parecia valer para todos os tubos, e essas origens sumiam dela sem explicação.
- Em **Planejar transições do pavimento**, o cálculo confere no fim se a troca de uma das escolhas melhora o conjunto. Antes, a busca podia descartar cedo uma proposta melhor e entregar um plano com mais avisos ou percurso.
- Em **Analisar Shafts**, ao comparar um shaft comum com shafts separados, a recomendação de separar não junta mais desvios que se cruzam. Sem outro par, a janela diz que não há combinação separada. Antes, a recomendação podia trazer um tubo atravessando o outro.
- Em **Analisar Shafts**, o tubo horizontal contorna o lugar dos shafts marcados como **Aprovado** no andar, na análise, no plano e em **Refinar soluções**. Antes, só a nova reserva evitava esse lugar, e o desvio podia passar por dentro dele. O shaft por onde a própria prumada já desce não a impede de sair.
- Em **Planejar transições do pavimento**, a sugestão avisa quando a prumada desce encostada ou por dentro de um pilar, viga ou escada e o desvio começa ali. O aviso pesa na escolha, como os outros. O plano também passa a mostrar, uma vez e com o nome dos pavimentos, os avisos de altura de piso e forro. Antes, só a análise de um pavimento dava esses avisos.
- Em **Planejar transições do pavimento**, analisar de novo com áreas ou vagas marcadas na planta aproveita os desvios já calculados. Antes, a janela lia as marcas outra vez e o cálculo recomeçava do zero, mesmo sem mudança.
- Em **Analisar Shafts**, cada shaft inserido guarda os aparelhos que atende. A nova análise mostra o shaft na linha do aparelho, no lugar em que está, mesmo movido, refinado ou trocado por uma alternativa, e avisa quando dois shafts atendem o mesmo aparelho ou quando o aparelho mudou de lugar. Dois aparelhos de costas, um de cada lado da parede, ficam cada um com o próprio shaft. Os shafts da 1.0.5 continuam reconhecidos pela sobreposição. A pia ou o serviço que já tem shaft próprio não fica mais escondido em **Mostrar**. Antes, a análise podia oferecer outro lugar para um aparelho que já tinha shaft.
- Em **Refinar soluções**, a classe, os detalhes e a comparação dizem quanto o forro precisa baixar, em que pavimento e a folga que ainda falta para as abraçadeiras. Antes, o motivo dizia só "Faltam até 20 mm", mesmo quando o forro precisava descer 300 mm.
- Depois de **Refinar soluções**, a coluna **Motivo** da lista mostra o que decidiu a classe e, quando há desvio, o percurso em planta e o pavimento. Antes, ela juntava a classe ao motivo da parada da prumada, que era outro, e o desvio só aparecia ao escolher a linha.
- Em **Analisar Shafts**, trocar de vista não cancela mais o cálculo, e **Cancelar** devolve a lista anterior, com as marcas e as propostas aceitas. Antes, as duas ações apagavam a lista e as marcas.
- Em **Planejar transições do pavimento**, o detalhe da linha escolhida vem antes dos avisos gerais, e **Usar sugestão do pavimento** fica à vista também depois de refinar. O mesmo aviso em vários pavimentos sai numa frase só, com os nomes deles. As origens sem saída e as prumadas presas vêm primeiro.
- Em **Analisar Shafts**, o arquivo em **Ignorar** que tem louças que nenhum outro trouxe, como o projeto hidrossanitário aberto, sai em aviso, com a quantidade e o que trocar em **Fontes**. Sem nenhum lugar para mostrar, a lista conta os aparelhos lidos e aponta o motivo. Antes, a janela dizia só que nenhum aparelho foi lido.
- Em **Refinar soluções**, **Antes** e **Depois** mostram só o que muda, um assunto por linha, e dizem quantos metros a reserva andou. O título da comparação é o do botão clicado. Antes, eram duas descrições longas quase iguais, e o título ficava em **Buscar alternativas** depois de uma busca aceita.
- Em **Analisar Shafts**, mudar **Rede do ponto** ou **DN do ponto** não desatualiza mais a análise, porque só vale para o próximo ponto.
- Em **Refinar soluções**, o desvio que leva a uma reserva já inserida volta a encontrar as curvas de 45° e 90°, ajustando os tubos dentro dela. Os motivos separam o que não montou do que ficou sem rota e do que o projetista não aceitou. Quando o lugar está com uma reserva inserida, a origem sem proposta diz o código dela.
- O guia do **Analisar Shafts** diz o que já foi conferido no Revit, manda refinar antes de inserir e explica a troca de vista durante o cálculo.
- O log do **Analisar Shafts** traz a quantidade de transições, as propostas aceitas e o nível de destino de **Levar para a transição**.
- Em **Planejar transições do pavimento**, cada origem sem proposta sai com o nome, a causa em cada andar e o que mudar, como face curta, área marcada, falta de forro, caminho fechado, nova parada, tubos que se cruzam, shaft já inserido no lugar, ou lugar ou caminho usado por outra origem. "Prumada presa" só aparece para a origem que ficou sem proposta. Antes, a janela dizia só "Sem combinação até a saída" e citava a prumada presa sem dizer de quem era.
- Nos **Estudos Preliminares**, "Consolide novamente os ambientes" só aparece quando consolidar de novo muda a população. O ambiente que a consolidação recusou, por falta de uso, de área ou de revisão, tem só a própria pendência, e a população dos outros continua na tela. Quando ele é corrigido e revisado, a população espera a nova consolidação. Antes, um ambiente incompleto pedia para consolidar logo depois de consolidar e apagava o resultado de todos.
- Nos **Estudos Preliminares**, o título do ambiente não repete o número que já está no fim do nome, como em "Dormitório 101". O ambiente sem nome mostra só o número. As mensagens da revisão, os rótulos dos campos e a descrição da parcela de ocupação no memorial dizem o mesmo nome e número, e a mensagem diz também o pavimento quando os dois se repetem no estudo, e o elemento quando o pavimento também se repete. Num estudo já salvo, as pendências da última consolidação e a descrição da parcela só mudam ao consolidar de novo. Antes, apareciam "Dormitório 101 101" e uma identificação interna, e as mensagens diziam, no máximo, o nome.
- Nos **Estudos Preliminares**, o ambiente com uso "Outra ocupação" e sem critério mostra "Escolher…" no lugar do critério, e a consolidação diz o que falta: o critério, a quantidade ou os dois. Antes, a linha mostrava "Residência multifamiliar" sem que o estudo tivesse esse critério, e a consolidação pedia uma escolha que a tela dava como feita.
- Nos **Estudos Preliminares**, o ambiente que passa a dormitório larga o critério que só existe em "Outra ocupação" e fica com "Residência multifamiliar" até a escolha de outro. Antes, o critério aparecia em branco, e a conta seguia com o antigo: 2 dormitórios num ambiente que era escritório davam 2 pessoas e 100 L/dia, no lugar de 4 pessoas e 800 L/dia.
- Nos **Estudos Preliminares**, o estudo já salvo com dormitório e critério de outra ocupação abre com "Escolher…" no critério, e a estimativa, o cálculo e a consolidação pedem a escolha. Com a população informada à mão, o critério não entra em conta nenhuma e não é cobrado. Nos resíduos, o dormitório conta mesmo antes da escolha. Antes, o critério aparecia em branco, e a conta seguia com ele sem pendência: dois dormitórios com "Escritório" davam 2 pessoas e 100 L/dia, no lugar de 4 pessoas e 800 L/dia.
- Nos **Estudos Preliminares**, depois de **Usar contagem do modelo**, os resíduos continuam acompanhando a arquitetura: ao consolidar de novo ou trocar a origem, a contagem de unidades é a da torre escolhida. A contagem digitada continua sendo a do responsável. Antes, a consolidação seguinte tomava a contagem do botão por uma edição, e a população de resíduos ficava presa à primeira torre. No estudo salvo já com a contagem presa, use **Usar contagem do modelo** mais uma vez.
- Nos **Estudos Preliminares**, reler a arquitetura conserva a revisão e as correções do ambiente que não mudou no modelo. Vale também na primeira releitura do estudo salvo numa versão anterior, que lia menos do IFC, e ao escolher outro parâmetro de unidade: a área e a unidade que ninguém digitou acompanham a leitura, e o resto fica como o responsável deixou. O ambiente ainda sem uso que o nome agora diz ser dormitório recebe esse uso e espera a revisão. A autorização só é pedida quando há ambiente alterado ou retirado, e a recusa diz quantos são e qual caixa marcar. Ambiente novo entra sem autorização. Com a leitura nova ainda por aplicar, a população reconhecida já conta com essas correções. Antes, um ambiente alterado apagava a revisão de todos os da origem, e a população reconhecida ignorava as correções até a leitura ser aplicada. Se a duplicidade de um GUID IFC muda entre as leituras, a prévia avisa, reavalia a inclusão dos ambientes afetados e pede nova revisão deles, sem incluir de volta o que o responsável desmarcou.
- Nos **Estudos Preliminares**, a caixa **Autorizar substituir correções adotadas** vale para uma releitura só: ela desmarca ao aplicar, ao trocar a origem e ao carregar outro estudo. Antes, continuava marcada.
- Os **Estudos Preliminares** leem a área do ambiente IFC também quando o conjunto vem depois do nome da propriedade, como em `NetFloorArea(BaseQuantities)`. É assim que o vínculo IFC do Revit 2023 a grava. Antes, a área ficava em branco, e a janela pedia à mão um valor que estava no modelo.
- Os **Estudos Preliminares** leem o pavimento do ambiente IFC também quando o conjunto vem depois do nome da propriedade, como em `Nível(Restrições)`. Sem propriedade de nível, vale o nome do elemento que contém o ambiente no IFC, desde que o vínculo tenha um nível com esse nome. Antes, o ambiente aparecia com "Nível não informado", mesmo com o pavimento no modelo.
- Os **Estudos Preliminares** leem o nome e o número do ambiente IFC, cada um no seu campo, e passam a reconhecer pelo nome os dormitórios do vínculo. Antes, o nome mostrava o número, como "101" no lugar de "Dormitório", e o número ficava em branco.
- Nos **Estudos Preliminares**, o ambiente lido só entra como dormitório quando o nome começa por "Dormitório", "Dorm.", "Quarto" ou "Suíte", também com "Demi", "Semi", "Master" ou o número na frente, como "1º Dormitório" e "01 - Quarto". "Banho Suíte", "Closet da Suíte", "Varanda Quarto 2" e "Apto 101 - Dormitório 1" ficam em "Classificar…". Antes, bastava citar o quarto em qualquer parte do nome, e "DORM. 01" não era reconhecido.
- Nos **Estudos Preliminares**, o Room não posicionado entra desmarcado na tabela de ambientes, com o motivo na linha, e não conta na população, no consumo nem nos resíduos. Quem quiser contá-lo marca a linha. No estudo já lido antes desta versão, a releitura conserva a linha como estava: o Room continua marcado até alguém desmarcar, e a linha mostra o motivo. Se ainda não foi revisada, ela pede revisão; se já foi, continua na conta. Antes, ele entrava marcado: contava na estimativa e, depois de revisado, no resultado.
- Nos **Estudos Preliminares**, a leitura não aponta mais a falta de unidade em todo ambiente. Só o dormitório, que conta nos resíduos, precisa dizer de qual unidade é, e a consolidação o pede pelo nome. Antes, cada circulação e cada loja sem unidade ganhava essa pendência, de novo a cada releitura.
- Nos **Estudos Preliminares**, a "Área lida" de cada ambiente aparece em m², como a área adotada ao lado. O texto que a leitura não converte, como "1.250 m²", aparece como está no modelo, para quem vai informar a área à mão. Antes, o Room mostrava o número interno do Revit, em pés quadrados.
- Nos **Estudos Preliminares**, o tanque e o contentor que ninguém escolheu aparecem como sugestão do cálculo, ainda não adotada pelo responsável, no resumo da janela e nos memoriais em PDF. A aba **Reservatórios** diz quando usa a sugestão e qual botão adota um tanque. Depois de calcular, diz também qual reservatório não tem volume a reservar, como o inferior com parcela de 0%. Com tudo adotado, os memoriais continuam dizendo "Configuração adotada". Antes, eles diziam "Configuração adotada" e "Adotar 2 × 240 L" sem ninguém ter escolhido.
- Nos **Estudos Preliminares**, remover o último tanque de um reservatório devolve a escolha ao cálculo, que volta a sugerir, e a aba **Reservatórios** diz isso. Um estudo já salvo com o reservatório sem nenhum tanque abre como estava. Antes, quem adicionava um tanque e o removia ficava com uma adoção vazia e não tinha como voltar à sugestão.
- Nos **Estudos Preliminares**, a sugestão de tanque respeita o limite de células: 10 no inferior, 3 no superior e 3 no único. A alternativa que passa do limite continua na lista e diz qual é o limite. Quando nenhum tanque do catálogo cabe nele, a sugestão também diz que passa, e uma pendência diz o que ela tem e o botão em que se adota a configuração do projeto, que não tem limite de células. Antes, a sugestão podia sair com 4 × 20.000 L havendo 3 × 30.000 L de outra marca, ou com 20 × 20.000 L sem nenhum aviso.
- Nos **Estudos Preliminares**, as memórias de cálculo da janela usam a mesma notação do memorial, com vírgula decimal e ponto de milhar, e a memória de cada parcela aparece uma vez só. O memorial escreve o coeficiente do critério com as casas que ele tem, como 0,1333. Antes, 617,18 L/dia aparecia na janela como "617.179 L/dia", que se lê como seiscentos mil, e o memorial dizia "× 0,13", que não dava o resultado da linha, e "4.100,599999999999 L" no lugar de 4.100,6 L.
- Nos **Estudos Preliminares**, cada pendência chama o campo pelo nome que ele tem na janela e diz de quem é: "Informe Autonomia (dias)", "Suíte 104: Informe Pessoas por unidade", "Tanque superior 1: escolha o volume", "Reservatório superior: capacidade insuficiente, faltam 41.252 L". O tanque sem volume gera uma pendência só, o consumo por adotar também, e 1,5 dormitório pede número inteiro. Antes, a janela e o memorial mostravam o endereço interno do campo, como "populacao.parcelas.0.perBed", e o déficit não dizia de qual reservatório ou fração era.
- Nos **Estudos Preliminares**, o campo de número em branco gera só a pendência que o pede. Antes, sem o vidro comercial, a lista dizia também "O resultado excede a faixa numérica segura.".
- Nos **Estudos Preliminares**, com a população pelo modelo e mais de uma origem lida, a janela e o memorial integrado dizem qual origem a conta usa e quais ficam guardadas, fora da população, do consumo e dos resíduos. A confirmação de que as origens são ocorrências distintas fica só no estudo antigo, que soma todas. Antes, a janela pedia essa confirmação e, depois dela, duas torres lidas de dois vínculos davam a população de uma, sem aviso.
- Nos **Estudos Preliminares**, quando os resíduos usam o modelo e há mais de uma origem lida, a aba **Resíduos sólidos** e os dois memoriais dizem qual origem o cálculo deles usa e quais ficam guardadas. Antes, com a população informada à mão, só a origem selecionada contava, sem aviso.
- Nos **Estudos Preliminares**, a parcela sai com o que o critério conta, como "40 habitantes" ou "149 refeições", e a população de água soma só pessoas, na janela e no memorial integrado. Refeição, veículo, animal, quilo de roupa e máquina ficam fora do total. O consumo não muda. Antes, 149 refeições apareciam como "149 pessoas" na tabela do memorial e entravam na população de água.
- Nos **Estudos Preliminares**, a situação do reservatório e do contentor separa três casos, na janela e nos memoriais: "Não adotado", "Capacidade insuficiente" e "Configuração com pendência". Antes, os três saíam como "Insuficiente / não adotado", mesmo na linha que dizia "Configuração adotada".
- Nos **Estudos Preliminares**, o consumo adotado abaixo do estimado gera um aviso no resumo da janela, na seção do consumo e no resumo do memorial integrado: "Consumo adotado (8.000 L/dia) abaixo do estimado (16.000 L/dia)". A escolha continua do responsável: não é pendência, e o estudo segue completo. Antes, quem mudava a população depois de aplicar o consumo ficava com o reservatório do valor antigo, sem nenhum aviso.
- Nos **Estudos Preliminares**, a medida que falta sai sem a unidade, na janela e nos memoriais: "População das parcelas = não informada", "Consumo estimado = não informado". Sem os dados da reserva, as contas dos reservatórios dizem "Cálculo pendente". Antes, saía "Não informado pessoas", "Não informado L/dia" e "Não informado%".
- Nos **Estudos Preliminares**, o resumo da janela diz de quem é cada conta: "Inferior", "Superior" ou "Único" no reservatório, e o nome do complemento, como "Zeladoria". Na tabela de ambientes, a área lida diz "líquida", "bruta", "Room do Revit" ou "natureza não identificada". Antes, a conta do reservatório começava por "inf:", a do complemento não tinha nome, e a área mostrava "liquida" e "ambiente_revit".
- Nos **Estudos Preliminares**, sem o volume ou a quantidade do tanque ou do contentor, a situação é "Configuração com pendência", e o total e a sobra saem como não informados. Antes, a janela e os memoriais diziam que a capacidade era insuficiente, como se faltasse o volume todo.
- Nos **Estudos Preliminares**, o ambiente com uso "Ignorar" não entra na conta nem é cobrado de revisão, com a linha incluída ou não, e o memorial o conta entre os excluídos. Antes, a consolidação passava, e o cálculo pedia "Revise o ambiente", o que deixava o estudo como preliminar.
- Nos **Estudos Preliminares**, editar um campo e clicar em seguida em **Calcular estudo**, em **Adicionar tanque**, em **Usar contagem do modelo** ou numa caixa, como **Região Norte da ilha**, funciona no primeiro clique. Antes, ao sair do campo, a página se redesenhava com o mouse ainda apertado: o controle saía do lugar ou era trocado por outro, e era preciso clicar de novo. Agora a página só se redesenha depois do clique.
- No **One Click Modelling**, quando falta queda até o coletor, o aviso só manda baixar o coletor ou subir a caixa se o cálculo refeito com a cota nova fechar, inclusive com a cozinha e a lavanderia da seleção. Quando um dos dois não serve, o aviso diz por quê. Antes, subir a caixa na medida pedida podia deixar a bacia sem os 200 mm de descida e apagar todas as opções.
- O **One Click Modelling** diz qual peça não chega à caixa sifonada e quantos milímetros faltam. Também avisa quando o tubo escolhido como destino está quase plano. Antes, a recusa trazia uma lista geral do que conferir, e o tubo sem caimento passava sem aviso.
- No **One Click Modelling**, o tubo que chega à caixa sifonada com mais de 5% de queda passa a descer com dois joelhos de 45° ou vai a outra entrada livre. Onde não cabe, o tubo fica como está, e a barra da prévia diz a peça, a declividade e quantos milímetros subir ou baixar a saída dela. Antes, o tubo chegava torto à boca da caixa, a quase 20%, sem aviso.
- No **One Click Modelling**, a alça de ventilação que passa dentro de uma coluna só continua na lista quando nenhuma outra saída cabe, com a distância entre os eixos e o mínimo em **Pendências**. Antes, ela podia aparecer sem aviso.
- O **One Click Modelling** aceita a coluna de ventilação com até 0,5 mm de desvio entre as pontas e a boca vertical a até 0,81° do prumo. Antes, um desvio que não se vê na tela tirava a coluna da busca ou apagava todas as opções.
- No **One Click Modelling**, com a junção a 45° e o tê já medidos no projeto, a caixa sifonada vai à boca lateral da junção sempre que uma posição fecha a queda e o encaixe. Antes, o comando testava só algumas medidas de tubo e podia dar por impossível uma ligação que existe.
- No **One Click Modelling**, ao clicar em um tubo de queda sem espera livre, a junção desce até caber em um trecho sem emenda, dentro do pavimento. Se não couber, a recusa diz o comprimento de tubo que falta e entre que alturas. Antes, uma emenda perto da altura pedida bastava para recusar.
- Quando a cozinha ou a lavanderia da seleção tira opções do banheiro, o **One Click Modelling** diz em **Pendências** quantas saíram e por quê, inclusive quando saem todas, e acrescenta as rotas montadas junto com essas redes. Antes, as opções sumiam da lista sem explicação.
- No **One Click Modelling**, a geometria de reserva de cada opção é sempre diferente da primeira. Antes, ela quase sempre era a mesma: quando a montagem falhava, o Revit repetia o mesmo ensaio antes de passar adiante.
- O **One Click Modelling** lê uma vez só a arquitetura que está vinculada direto no projeto e também dentro de outro vínculo, no mesmo lugar. Antes, ela contava como dois ambientes, e as posições novas da caixa e do ralo sumiam da lista.
- No **One Click Modelling**, a junção nova no tubo de queda só é oferecida depois que o cálculo confirma que o ramal chega a ela. O comando tenta a junção a 45°, descendo de 25 em 25 mm, e depois o tê, nos rumos em que o traçado sai das peças. Se o Revit não montar a junção a 45° na primeira altura, tenta de novo 1 DN abaixo antes de recusar. Antes, a junção apontava para o meio das peças, numa altura só, e o clique em um tubo de queda sem espera acabava em recusa.
- Quando a instalação ou a remoção falha, a janela do **instalador** mostra o motivo inteiro, com o arquivo ou a pasta que impediu a operação e a confirmação de que a versão anterior continua ativa. Antes, mostrava só "O instalador oficial encontrou um erro."
- Executar o **instalador** de novo conserta uma instalação danificada: arquivo que sumiu, arquivo a mais, versão anterior em uso ou queda de energia no meio. Se o conserto falhar, tudo volta como estava. A família que você editou dentro da pasta da versão fica em uma pasta `guardada-`. Antes, o assistente recusava e mandava consultar o suporte.
- A remoção em **Aplicativos instalados** termina mesmo com a pasta danificada ou já apagada. Tira só o que está como veio no pacote: a família editada e os seus arquivos ficam. Se você voltou a uma versão anterior, ela continua no Revit. Antes, a remoção recusava e o Hidro ficava preso na lista do Windows.
- O **instalador** deixa de recusar um perfil do Windows que o administrador levou para outro disco por uma junção de pastas. A pasta do Hidro continua precisando ser uma pasta comum. Uma junção criada sem permissão de administrador ainda é recusada pelo Windows.

## [1.0.5] - 2026-12-28

### Adicionado

- O **instalador para Revit 2023** permite instalar o Hidro por usuário e removê-lo em **Aplicativos instalados** do Windows. O assistente atualiza o Loader e preserva os estudos, as preferências e as revisões anteriores. Antes, a remoção era manual.
- Em **Analisar Shafts**, a conferência das lajes identifica as redes que ainda encontram material e sinaliza ventilação e pluvial em projeção, considerando a saliência da bolsa conforme o diâmetro de cada tubo e o espaço das curvas junto a prumadas retas. Em **Refinar soluções**, quando as rotas simples encontram paredes, pilares ou regiões bloqueadas, o cálculo também procura contornos com curvas comerciais de 45°. Preserva o recuo reto de chegada na face do shaft quando exigido, mantém a folga das bolsas junto às paredes e descarta traçados equivalentes repetidos.
- Em **Analisar Shafts**, use **Buscar alternativas** para comparar outras posições quando uma prumada não passa da primeira laje, inclusive afastando a chegada da parede dentro da própria reserva. Confira a distância até cada aparelho, a necessidade de desvio e os avisos antes de aceitar. As escolhas anteriores de refinamento são preservadas e cada mudança pode ser desfeita.
- **Refinar soluções** é uma etapa opcional depois de **Planejar transições do pavimento**. Compare as propostas, aplique só as escolhidas e reveja a seleção antes de inserir os shafts. Mudanças que dependem uma da outra aparecem juntas.
- **Refinar soluções** classifica as posições principais como Compatível, Compatibilizar, Revisar ou Inviável. A contagem e os motivos acompanham a seleção. Consulte os detalhes técnicos e as propostas disponíveis antes de aplicar.
- Em **Refinar soluções**, a compatibilização verifica lajes e possíveis capas, travessias de paredes, bancadas, boxes e folga de montagem. O cálculo testa outras posições de tubos para afastar as curvas das paredes. A lista de pendências acompanha a seleção.
- O refinamento pode deslocar ou girar a reserva do tipo junto a paredes e pilares para aproveitar vazios de laje. Se necessário, ajusta as curvas de um desvio vizinho. A posição anterior fica disponível para comparação.
- O refinamento procura espaço para as bolsas dentro das reservas escolhidas. Dá preferência a retas e giros de 45° em 3D e indica as lajes que ainda precisam de conferência. O resumo soma os percursos até os tubos. Ao reabrir a sugestão, a janela avisa se o contorno se repetir com outra montagem.
- Se faltar uma saída em **Planejar transições do pavimento**, o cálculo testa outros cantos do tipo. A sugestão precisa atender a origem pendente e preservar o atendimento das demais. A posição anterior continua na lista para comparação.
- **Planejar transições do pavimento** compara posições e níveis de desvio para as prumadas do mesmo estudo. A janela indica as origens sem solução, permite levar uma sugestão à planta indicada e mostra curvas, cotas e interferências estimadas em **Ver desvios em 3D**.
- Em **Analisar Shafts**, selecione origens próximas que param no mesmo nível para comparar um shaft comum com as escolhas individuais. A janela mostra sobreposição de reservas, percurso, rebaixo, coincidência de eixos em planta e o avanço estimado sobre bancadas retangulares alinhadas.
- Em **Analisar Shafts**, informe onde o esgoto sai e deixe as prumadas vazias para estudar o pavimento tipo. A lista agrupa aparelhos que dividem o shaft, permite completar a leitura com cliques e mostra onde a descida para. **Levar para a transição** reaproveita os tubos no próximo desvio.
- O **One Click Modelling** inclui a opção **Junção na boca do coletor** para uma bacia e uma caixa sifonada DN 50 num coletor DN 100: a caixa entra a 45° numa junção no eixo do coletor, só com curvas de 45°, e o tê da caixa ventila também a bacia. Quando o ramal da caixa fica entre 2% e 5%, ela vem antes das outras opções.
- Quando falta queda para esse traçado, em até 50 mm, o **One Click Modelling** o desenha com os 2% do DN 50 e informa quantos milímetros baixar o coletor ou subir a saída da caixa. Antes, só mostrava as outras rotas ou, sem nenhuma, a recusa.
- O comando **Analisar Shafts**, no painel **Estudos Preliminares**, procura locais para um shaft junto a pilar ou parede, a partir das prumadas e das áreas marcadas na planta, e mede a rota, as vigas no caminho e a sobra de queda. Os locais marcados entram no modelo com a família `Shaft_Sugerido_TrichesMEP`, e um Ctrl+Z desfaz a inserção. Antes, esse estudo era feito à mão. O botão exige o Loader novo, que o instalador atualiza com o Revit fechado.

### Alterado

- O **instalador** passou a incluir o instalador leve do WebView2. Se o componente estiver ausente, será preciso conectar a estação à internet. Antes, o EXE incluía o instalador offline completo.
- Em **Ferramentas MEP** e no instalador, a chave fica na vertical, à direita do joelho, com a boca para cima. Antes, a chave cobria parte da conexão.
- Nos 30 primeiros casos de `lista163.txt`, o tempo mediano de cálculo das rotas sanitárias com curvas de 45° no **One Click Modelling** caiu 58,2%, de 2.675,43 ms para 1.117,65 ms. O cálculo descarta direções e chegadas inviáveis antes de repetir as verificações de interferência e topologia.
- Em **Planejar transições do pavimento**, se faltar trecho reto para uma curva, o cálculo testa outra saída da prumada ou outra chegada à face do shaft. O plano compara os percursos até os tubos de descida e mostra o aviso quando as curvas continuam sem espaço.
- Em **Planejar transições do pavimento**, as prumadas independentes são calculadas em paralelo. Ao alterar um ponto na mesma leitura, o comando reaproveita os desvios que continuam válidos e confere novamente o conjunto. Mudanças no pé-direito refazem a verificação da queda e das rotas.
- Em **Analisar Shafts**, o pluvial reserva espaço. Com a saída informada e sem destino, a falta de apoio encerra a descida naquele pavimento, os obstáculos inferiores mantêm o local na lista com o motivo da parada e os locais que chegam retos à saída ganham preferência entre os que cabem no forro.
- **Meu ponto** reúne cliques coincidentes e a inserção confere novamente os shafts no nível. A leitura reconhece também o vão de uma parede em U.
- A **Junção Ortogonal a 45°** também oferece descer o tubo de chegada quando ele está um pouco acima do encaixe, e propõe o menor ajuste que monta, para cima ou para baixo. A declividade não muda, e a montagem que cabe sem mover o tubo continua com a preferência. Antes, só propunha subir: numa altura entre o nível do subcoletor e a montagem elevada, o tubo subia mais do que o necessário ou o comando recusava.
- Os quatro comandos de cotovelo aceitam vários tubos selecionados antes do comando e criam todos de uma vez, desde que cada tubo tenha uma só ponta livre. Se algum não tiver ponta livre ou tiver as duas, o comando diz qual é e não cria nenhum. Antes, com mais de um tubo selecionado, o comando ignorava a seleção e pedia um tubo.
- A **Extensão de Tubo** sem seleção prévia aceita um ou mais elementos, até **Concluir**. Antes, sem seleção, prolongava um elemento por vez.
- **Conectar**, **Conectar e Alinhar** e **Alinhar 3D** dizem se falta conector livre no elemento fixo, no móvel ou nos dois. Antes, o aviso era o mesmo nos três casos.
- No **Traçar Ramal**, a janela que pede a inclinação na ponta de um tubo horizontal confere se a luva aceita o valor e mostra o motivo no próprio campo, para corrigir ali. Antes, a janela fechava, o comando recusava e o tubo precisava ser escolhido de novo.

### Corrigido

- Em **Analisar Shafts**, a verificação de pisos considera onde o tubo realmente cruza a faixa de altura do piso e a distância até suas bordas. Os contornos em planta também deixam de repetir vértices extremos. Antes, um piso baixo podia gerar um aviso em um desvio que passava acima dele.
- No **One Click Modelling**, a leitura de paredes e ambientes percorre vínculos aninhados do tipo Anexo, respeitando as fases e transformações de cada nível. A verificação de interferências também considera trechos de comprimento nulo. Antes, o cálculo podia omitir um recinto ou uma colisão.
- Em **Tê**, uma junção de 22,5° pode ser usada quando o projeto permite qualquer ângulo e a peça existe no catálogo. Antes, ela só entrava na lista com a configuração de ângulos específicos.
- Em **Estudos Preliminares**, espaços nas extremidades da identificação da unidade não dividem a população entre duas unidades. O programa também recusa com aviso os inteiros grandes demais para a conversão. Antes, esses valores podiam interromper a abertura do estudo ou a geração do memorial.
- Em **Planejar transições do pavimento** com shaft compartilhado, o cálculo descarta opções que interferem nas descidas retas antes de formar os pares. Para alinhar os tubos ao lado de chegada de cada desvio, pode trocar as posições de tubos com o mesmo DN e o mesmo diâmetro externo, inclusive entre esgoto, serviço e gordura. Cada tubo mantém a identidade da sua rede. Ventilação e pluvial não participam da permuta. Antes, um conflito com uma descida reta podia esconder um par válido e, dependendo da ordem das origens, os desvios podiam se cruzar na entrada do shaft.
- No **One Click Modelling**, incluir pontos de serviço ou gordura na mesma seleção não descarta mais as alternativas válidas do banheiro. Cada rede independente é combinada sem choque entre os trechos, e os destinos atendidos continuam registrados quando falta queda apenas no esgoto. A conferência de ventilação também passa a reconhecer a bacia sanitária pelo tipo da peça, usando o diâmetro da boca só quando falta essa identificação e mantendo a exigência quando há duas bacias. Antes, outra rede na seleção fazia restar uma só opção e uma bacia com boca fora de DN 100 podia passar como ramal comum.
- No **Tê** e no **Tê com Declividade**, quando as configurações de tubulação exigem endireitar um ramal ortogonal para 45° ou 22,5°, o giro acompanha o sentido de queda do coletor ou, em coletor em nível, o lado clicado no tubo principal, qualquer que seja o sentido em que os dois tubos foram desenhados. Antes, num ramal a 90°, inverter os extremos do desenho trocava o lado da junção e podia montar a entrada a 135°, contra o escoamento.
- No **Conectar em Cadeia** e no **Conectar e Alinhar em Cadeia**, elementos da seleção que já estão ligados entre si andam e giram juntos como um único conjunto rígido, deixando suas pontas livres disponíveis para os próximos elementos da cadeia. Antes, só o primeiro elemento do conjunto girava, os demais elementos soltos a jusante ficavam sem par válido e outra ponta livre do mesmo conjunto podia voltar para a extremidade oposta do elemento fixo.
- O **Diagnóstico de Rede** reconhece junções a 45° e segue pelos conectores até os trechos seguintes. Os tampões finais marcam as terminações da rede. Antes, o diagnóstico parava na primeira junção a 45° sem percorrer os trechos seguintes.
- Em **Estudos Preliminares**, editar ou reclassificar um ambiente da arquitetura selecionada exige consolidar novamente antes de calcular a população pelo modelo ou aplicar o consumo estimado. A leitura de áreas em texto aceita separadores de milhar inequívocos, como em `1.250,50 m²`, `1,250.50 sq ft` e `1.250.000 mm²`. Quando um único separador seguido de três dígitos pode indicar milhar ou três casas decimais, como em `1.250 m²` ou `15,000 sq ft`, as áreas não são adotadas automaticamente e ficam para revisão manual. Antes, reclassificar um dormitório para área comum sem reconsolidar somava os dois usos no consumo estimado, e áreas em texto com milhar não eram lidas ou eram divididas por mil sem aviso.
- **Girar 45°**, **Girar 90°**, **Girar 180°** e **Girar Conexão…** deixam selecionada a conexão clicada, e os cliques seguintes no botão somam o ângulo, como a dica promete. Antes, sem seleção prévia, cada giro pedia a conexão de novo.
- Na **Criar Inspeção Horizontal** com ajuste de cota, o lado mantido do ramal inclinado é sempre o do clique. Antes, com o cruzamento no meio do ramal e o clique a poucos milímetros dele, subir ou descer o ramal podia trocar o lado depois da confirmação.
- A **Criar Inspeção Horizontal** recusa a ponta já ocupada por outra peça antes de perguntar se deve subir ou descer o ramal. Antes, perguntava e só depois recusava.

## [1.0.4] - 2026-12-23

### Alterado

- O **Conectar** com bocas desalinhadas mostra o ângulo e oferece girar o elemento móvel para alinhar e conectar, com os mesmos dois elementos. Antes, o comando recusava e pedia para usar o **Conectar e Alinhar**, com os cliques de novo.
- No **Traçar Ramal**, um clique em ponto livre cria o trecho e a prévia seguinte já sai da ponta nova. O botão direito fixa o destino sem criar, para conferir antes. A ligação a outro tubo continua com dois cliques. Antes, todo trecho pedia um clique para fixar e outro para criar.
- A **Criar Inspeção Horizontal** oferece subir ou descer o ramal quando os eixos dos dois tubos se cruzam em cotas diferentes, e mostra a medida e o trecho que acompanha o ajuste. A declividade do ramal não muda, e o ajuste para na primeira prumada ou ponta livre. Antes, acima de 0,5 mm o comando recusava sem dizer a diferença.
- No **Traçar Ramal** com **Manter inclinação do tubo selecionado**, a ponta de um tubo horizontal abre o campo de inclinação, e a ponta alta de um tubo com queda oferece desenhar contra o escoamento. Antes, o comando recusava as duas. O tubo horizontal até DN 75 continua recusado, porque a luva não aceita a quebra até os 2% usuais.

### Corrigido

- O **Traçar Ramal** trata como ponta o clique a menos de dois diâmetros da extremidade, onde a derivação não cabe. Antes, entre um e dois diâmetros, como de 10 a 20 cm num DN 100, o clique era sempre recusado.
- No **One Click Modelling**, o ramal que termina num joelho de 45° encostado na boca de um coletor com a declividade mínima ou mais chega agora no eixo do tubo existente, e a diferença de queda fica nos trechos anteriores. Antes, o ramal chegava com outra inclinação, o joelho era recusado na montagem e a opção de tronco reto, igual à montagem original do escritório, não aparecia.
- Quando o modelo já tem o joelho de 45° do tipo de tubo, as alternativas do **One Click Modelling** com joelho antes da boca não terminam mais num trecho menor que ele, que nunca montava. O ramal da caixa sifonada tem uma pequena folga de queda até a junção, para não ficar abaixo da declividade mínima depois do encaixe.

## [1.0.3] - 2026-12-22

### Alterado

- O **Tê** e o **Aparar Ramal**, com e sem declividade, aceitam ramal com uma ponta já ligada. Essa ponta fica como âncora, mesmo com o clique do outro lado, e o ramal anda inteiro até o eixo do principal, levando junto a peça ligada a ela. Antes, o comando recusava o ramal quando a ponta ligada precisava sair do lugar ou ficava do lado não clicado. Continuam recusados o ramal com as duas pontas ligadas, o ramal cuja ponta ligada é a que receberia a conexão e, no **Tê**, o ramal ligado que está fora do ângulo da conexão por mais que a tolerância do conector do projeto: endireitá-lo arrastaria a peça ligada.
- O **Tê**, com e sem declividade, endireita o ramal em planta até o ângulo exato da conexão, como 90° ou 45°, também quando o desvio está dentro da tolerância do conector do projeto. O ramal gira em torno da ponta já ligada ou, com as duas pontas livres, da mais perto do principal, e o tê sai em frente a ela. Com uma tomada no corpo do ramal e o desvio dentro da tolerância, ele fica como está, porque o giro tiraria a tomada do lugar. Antes, dentro da tolerância, a conexão saía torta, como um tê a 85°; fora dela, o ramal girava em torno da ponta mantida.
- O **Aparar Ramal**, com e sem declividade, não gira mais o ramal em planta: o cotovelo é montado no ângulo que o ramal já tem com o principal, como 45°, 60° ou 88°. Antes, o comando girava o ramal em torno da ponta mantida até ficar a 90° do principal, mesmo quando ele estava a 45°. O Revit não monta curva muito fechada, como a de 120° que aparece quando um ramal a 60° volta sobre a parte clicada do principal: nesse caso, o comando desfaz e pede para clicar na outra parte ou acertar o ângulo.
- O **Aparar Ramal** e o **Tê** aceitam em planta o clique no tubo vertical que vão aparar ou prolongar, como a prumada. As duas partes dele ficam no mesmo ponto da vista, e o comando mantém a de cima, salvo no ramal já ligado embaixo, em que fica a parte ligada; para manter a de baixo nos outros casos, trabalhe em corte ou em 3D. Antes, o comando recusava o clique e pedia uma dessas vistas.
- O **Alinhar Ramal** e o **Alinhar Ramal com Declividade** movem o ramal que já tem uma ponta ligada: ele anda inteiro e leva junto a peça ligada a ela. Antes, o comando recusava porque um conector vizinho mudaria de posição. O ramal com as duas pontas ligadas continua recusado. A ajuda e as dicas também passaram a descrever o movimento real: o ramal anda pela menor distância entre os eixos e, com um dos tubos inclinado ou vertical, pode andar também na horizontal. Antes, o texto dizia que só a altura mudava.
- O **Alinhar 3D** gira o elemento móvel para alinhar as bocas, como o **Conectar e Alinhar**, e depois o desloca até elas coincidirem, sem ligá-las. Com as bocas já opostas, só desloca. Antes, ele só deslocava o móvel.
- O **Conectar** e o **Conectar em Cadeia** aceitam o par de bocas com até cerca de 18° de desvio, em qualquer projeto. Com diâmetros diferentes, as bocas precisam estar alinhadas, porque entra uma redução. Antes, valia a tolerância do conector do projeto, de 5° de fábrica: acima dela, o Conectar recusava os conectores como desalinhados, e a cadeia deixava o elemento de fora.
- No **Conectar**, no **Conectar e Alinhar**, nas duas cadeias e no **Alinhar 3D**, quando o Revit não consegue manter uma ligação, aparece o diálogo de erro do próprio Revit, com a solução que ele oferece, como **Desconectar**. A solução escolhida é aplicada; **Cancelar** desfaz o comando e avisa que o Revit reverteu a operação. Fora das cadeias, o comando ainda desfaz a solução que deixe as bocas sem a ligação pedida ou que altere o elemento fixo; quando entra redução num tubo fixo, só a ligação é conferida. Antes, o comando desfazia tudo e mostrava a pergunta do Revit num aviso só com **Fechar**; o **Conectar e Alinhar** continua assim quando uma mangueira Haenke é o elemento móvel ou quando o fixo é a mangueira de cinco pontos.

### Corrigido

- No **Aparar Ramal** com um tubo vertical, como a prumada, o cotovelo não sai mais virado: a luva e o anel das peças de PVC ficam no principal. Antes, ficavam no ramal.
- A prumada até 1° fora do prumo, como a que o desenho deixa com centésimos de milímetro de desvio, vale como vertical no **Tê**, no **Aparar Ramal** e no **Alinhar Ramal**. Antes, o desvio contava como a direção dela em planta: conforme o lado, o comando recusava os tubos como paralelos, girava o ramal, não montava o tê ou mantinha a parte de baixo da prumada.
- Quando o encontro cai além da extremidade do principal, o aviso do **Tê** diz isso e a distância. Antes, mostrava uma sobra negativa, como "Restam -10 cm até a extremidade".
- O **Tê**, o **Tê com Declividade** e a **Junção Ortogonal a 45°** passam a aceitar a fusão das redes quando o principal e o ramal têm o mesmo tipo de sistema, como o **Conectar Prumada** já fazia. Nesse caso, o Revit funde as duas redes e pode ficar com a do ramal, por exemplo quando ela é a mais antiga; os tubos do principal podem então passar a mostrar o nome dela. Antes, se o Revit ficasse com a rede do ramal, a montagem era desfeita. Com tipos de sistema diferentes, nada muda.

## [1.0.2] - 2026-12-21

### Adicionado

- A lista **Ventilação** ganhou ícone próprio: um terminal de ventilação em vista frontal, com aletas e chapéu cônico. Antes, ela repetia o ícone do item Ventilar Ramal. O desenho tem o mesmo peso visual dos botões vizinhos.
- Verificações automáticas de arquitetura e complexidade (`tests/arquitetura`), compatibilidade de API pública (`tests/api-publica`), desempenho do roteamento (`tests/desempenho`) e sonda nativa de integração no Revit 2023 (`tests/nativo/integracao`), integradas ao `tools/verificar.ps1` e ao CI.

### Alterado

- O menu **Ferramentas MEP** abre em 3 colunas quando há espaço: Conectar, Ramal, e Conexões com Sistema. Em telas estreitas, volta a 2 colunas e depois a 1. A mudança está no Loader, então a instalação precisa atualizá-lo (`-AtualizarLoader`, com o Revit fechado).
- Os itens do menu **Ferramentas MEP** passaram a ter o mesmo peso visual. Os desenhos compactos, como Girar, Cotovelos, Extensão e Apagar Sistema, encolheram até a tinta do Tê, com 81% a 98% do tamanho anterior.
- No memorial em PDF dos **Estudos Preliminares**, os quadros de cálculo e os cartões de fração trocaram a barra lateral colorida por um contorno fino. O cartão do PEV fica com contorno âmbar.
- A janela dos **Estudos Preliminares** usa a Bricolage Grotesque em todo o texto, como as janelas WPF do plugin. Antes, só o título usava; o restante era Hanken Grotesk. O texto do memorial em PDF continua em Hanken Grotesk. No resumo, as colunas ficaram mais justas e, com a janela estreita, os cabeçalhos quebram linha: as tabelas cabem no painel sem rolagem lateral. Com o menu estreito, a aba **Reservatórios** quebra em duas linhas, como a de **Resíduos sólidos**.
- A janela dos **Estudos Preliminares** abre mais rápido, também quando reabre depois de ler o modelo. Antes, cada abertura esperava uns 1,3 s para carregar a página, por causa do endereço `.local` em que ela era servida. Agora o endereço é `trichesmep-hidro.localhost`.
- O **One Click** encontra a primeira alternativa mais rápido quando outras são recusadas. A alternativa já recusada pela montagem, pelas vigas ou pelos destinos não copia mais a vista nem exporta as conexões, o que custava cerca de 1,5 s por alternativa. Na lista de motivos da recusa, a falta de representação de uma conexão na vista não aparece mais para essas alternativas, porque o desenho delas não é feito.
- Código interno do Core, da camada Revit e dos Estudos Preliminares reorganizado para eliminar dependências entre camadas e unificar prévias 3D, captura de Esc na viewport, leitura de tubos, grupos de transação, despacho JSON do WebView2 e impressão do memorial em PDF.

### Corrigido

- Com a barra do **One Click** ou do **Traçar Ramal** aberta, o **Ventilar Ramal** e o **Conectar Prumada** não perdem mais o Enter nem o Esc. Antes, a sessão aberta tomava o Esc: o Enter não virava o lado e o Esc não encerrava a seleção. Agora todo comando do Hidro que pede seleção fecha antes a sessão aberta. Isso vale para o Traçar Ramal, o One Click, o Diagnóstico de Rede e as Ferramentas MEP. Ao fechar o One Click por outro comando, as peças dele não voltam à seleção. Assim, o **Apagar Sistema** pede o clique em vez de apagar os sistemas delas.
- O menu **Ferramentas MEP** abre direto em colunas. Antes, a lista nativa do Revit, em 1 coluna, aparecia por uns 67 ms e só então virava 3 colunas. A mudança está no Loader, então a instalação precisa atualizá-lo (`-AtualizarLoader`, com o Revit fechado).
- Os desenhos do painel **Modelagem** ficaram com o mesmo vão entre si. A lista **Ventilação** estava colada no One Click e longe de **Ferramentas MEP**. Ela ganhou largura própria e uma margem de 8 DIP antes dela, e saiu a margem extra antes de Ferramentas MEP. A mudança está no Loader, então a instalação precisa atualizá-lo (`-AtualizarLoader`, com o Revit fechado).
- Nos memoriais integrado e de resíduos dos **Estudos Preliminares**, as cotas de profundidade do croqui do depósito não se sobrepõem mais em depósitos largos. O rótulo que não cabe no trecho sai para fora, no prolongamento da linha de cota. Em trecho curto, as setas também saem, e entre dois trechos curtos a emenda vira um ponto. Antes, a partir de uns 10 m de largura, as linhas de extensão cortavam o rótulo da manobra. A partir de uns 14 m, ele se misturava com o das fileiras. Acima de uns 27 m, as setas da manobra também se cruzavam.
- Nos mesmos memoriais, o nome **ESPAÇO DE MANOBRA** do croqui não encosta mais na parede do depósito. Quando não cabe na faixa de manobra, ele sai para baixo do depósito, ligado à faixa por uma linha de chamada. Antes, a partir de uns 28 m de largura, o Ç encostava na parede; a partir de uns 41 m, a tracejada e a parede cortavam o nome.
- Em **Estudos Preliminares**, botão desabilitado, como **Ler modelo selecionado** antes da escolha do modelo de arquitetura, não muda mais de cor sob o mouse. As notas pequenas das tabelas de ambientes, parcelas e critérios passaram de cerca de 10,8 px para 12 px.

## [1.0.1] - 2026-12-16

Primeira versão com o mesmo número no pacote, no instalador e na tag. As releases 1.0.0 R91 a R96 usaram as tags `v0.2.0-r91` a `v0.2.0-r96`.

### Adicionado

- Comando **Criar Inspeção Horizontal** para ligar dois tubos ortogonais no mesmo nível com junção, joelho de 45° e acesso com tampão. O prolongamento começa em 15 cm.
- Comando **Criar Inspeção** para encaixar o joelho de 45° na saída oblíqua da junção e tampar o prolongamento da saída reta no pé da coluna. O prolongamento inicia em 150 mm e pode ser alterado a cada montagem. Aceita os tubos em qualquer ordem, tipos de sistema diferentes e até 0,5 mm de afastamento lateral entre os eixos.
- Verificação local de compilação, testes e scripts PowerShell em `tools/verificar.ps1`.
- Suporte a conectar, alinhar e medir mangueiras Haenke nas Ferramentas MEP.
- Instrumento de regressão para comparar resultados do Core entre duas revisões sem abrir o Revit. [Roteiro de regressão](tests/regressao/README.md)
- Comando **Conectar Prumada** na lista **Ventilação**, para ligar a ponta livre de um tubo de ventilação à prumada com um L a 1%, joelho e junção de 45° na altura informada.
- Ícone próprio do **Conectar Prumada**: prumada, junção e joelho de 45° e ventilação descendo paralela, no material do Tê das Ferramentas MEP.

### Alterado

- Novo menu **Criar Junções** ao lado de **Ferramentas MEP**, com **Criar Inspeção** e **Junção Ortogonal a 45°**.
- A Junção Ortogonal a 45° permite elevar o trecho de chegada para encaixá-lo no subcoletor, com confirmação da subida em centímetros e preservação das inclinações.
- README reorganizado com guias próprios para as Ferramentas MEP e a instalação.
- Node.js 24 definido no `.nvmrc`, em linha com o CI.
- **Ventilar Ramal** passou a ser um item da lista **Ventilação**. Os atalhos de teclado e a barra de acesso rápido que apontavam para o botão antigo precisam ser refeitos.
- Os ícones dos seis botões principais da aba ficaram 5% menores. A largura dos botões e os itens dentro das listas mantêm o tamanho.
- A interface de Estudos Preliminares passa pela checagem estrita do TypeScript (JSDoc com `checkJs`) no CI e no `tools/verificar.ps1`.

### Corrigido

- A Junção Ortogonal confere o encaixe antes de propor uma subida e preserva o topo de prumadas com até 0,5 mm de desvio lateral. Criar Inspeção mantém o novo joelho nas seleções salvas em que estava o anterior.
- No One Click Modelling, a verificação dos comprimentos mínimos do ramal da caixa considera a geometria das peças até a junção. As verificações de interferência do tê da alça e de quebra de declividade também foram ajustadas.
- Estudos Preliminares recusa número com ponto de milhar e mantém a fase e a opção escolhidas quando a leitura é cancelada ou falha e ao listar parâmetros de unidade. O critério do catálogo sem coeficiente vira pendência em vez de sumir do total, e o estudo salvo sem a contagem de unidades de resíduos adota a do modelo.

## [0.2.0-r96] - 2026-12-01

### Alterado

- Rótulos de campos, mensagens de validação e organização visual nas janelas WPF. A prévia 3D de bocas ganhou rolagem e as dicas da faixa foram revisadas.

## [0.2.0-r95] - 2026-12-01

### Alterado

- A janela de Estudos Preliminares abre sem percorrer os elementos dos vínculos. A leitura da origem e a listagem de parâmetros de unidade passam a ocorrer sob demanda.
- Estudos Preliminares pede confirmação ao fechar a janela com alterações pendentes e indica quando falta selecionar uma origem carregada para leitura.

## [0.2.0-r94] - 2026-12-01

### Adicionado

- Comando Recalcular declividade nas Ferramentas MEP.
- Alternativa de giro da caixa no One Click Modelling quando o planejamento precisa tentar outra orientação.

### Corrigido

- A atualização preserva manifestos `.addin` personalizados e aceita o manifesto padrão da R91 com quebras de linha CRLF.
- O instalador valida os nomes e extensões do pacote e preserva a versão ativa se a troca de `current.txt` falhar.

## [0.2.0-r91] - 2026-11-26

### Adicionado

- Traçar Ramal interativo, com prévia sob o cursor, alternativas de rota e continuação pela ponta da montagem. [Traçado interativo](docs/TRACADO-INTERATIVO.md)
- One Click Modelling com prévias de interligações sanitárias e comparação de alternativas na vista do Revit. [One Click Modelling](docs/ONE-CLICK-MODELLING.md)
- Ventilar Ramal para modelar alças de ventilação.
- Menu Ferramentas MEP com operações de conexão, alinhamento, giro, extensão e derivação de tubulações, além de exclusão de sistemas.

### Alterado

- Estudos Preliminares passou a oferecer leitura de ambientes do projeto ativo, além da arquitetura vinculada.

### Removido

- O botão Diagnóstico saiu da faixa na revisão R86, anterior ao lançamento da R91. [Registro de validação](docs/VALIDACAO.md#faixa-compacta-sem-diagnóstico-na-r86)

## Entrega inicial de desenvolvimento - 2026-11-13

### Adicionado

- Extração do TrichesMEP Hidro para um repositório próprio, com assemblies, faixa e caminhos de instalação independentes. [Origem e separação](docs/ORIGEM.md)
- Estudos Preliminares com cálculos de população, consumo de água, reservação e resíduos, leitura revisável de arquitetura vinculada e memoriais em PDF.
- Diagnóstico de redes com leitura das redes conectadas aos tubos selecionados e geração de relatório.
- Protótipo de Traçar Ramal reto e a 45°, mantido em uma branch própria na entrega inicial. [Entrega da separação](docs/ENTREGA.md)

[Não lançado]: https://github.com/dudutriches/TrichesMEP-Hidro/compare/v1.0.5...main
[1.0.5]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v1.0.5
[1.0.4]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v1.0.4
[1.0.3]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v1.0.3
[1.0.2]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v1.0.2
[1.0.1]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v1.0.1
[0.2.0-r96]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v0.2.0-r96
[0.2.0-r95]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v0.2.0-r95
[0.2.0-r94]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v0.2.0-r94
[0.2.0-r91]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v0.2.0-r91
