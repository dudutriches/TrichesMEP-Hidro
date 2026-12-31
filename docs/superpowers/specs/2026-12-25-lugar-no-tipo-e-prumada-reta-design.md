# Analisar Shafts: lugar no tipo e prumada reta — desenho

25/12/2026. Completa a [especificação de 23/12/2026](2026-12-23-analise-de-shafts-design.md), que continua valendo em tudo o que este texto não muda. Projeto médio.

Origem de cada decisão: **[aprovado]** está no desenho de duas páginas que o usuário aprovou em 25/12/2026; **[chamada do Claude]** é detalhe decidido depois, sem perguntar; **[medido]** vem da conta em projetos reais do escritório, citados só pela ordem em que foram estudados; **[NBR]** vem da norma.

## Pedido e por quê

O usuário descreveu o raciocínio que a ferramenta tem de seguir:

1. identificar posições boas para shafts, que quase sempre ficam atrás dos chuveiros, na área de serviço e na cozinha;
2. manter a prumada o máximo possível sem desvios;
3. só então analisar as transições e prever o melhor lugar para o desvio.

Hoje a ferramenta faz só o terceiro passo, num pavimento por vez. Este desenho acrescenta os dois primeiros e liga os três na mesma janela.

## O que muda na especificação de 23/12/2026 [aprovado]

| Onde | Era | Fica |
|---|---|---|
| Não objetivos | Uma análise leva as prumadas a **um** shaft, num pavimento | Continua assim na transição. Na planta do tipo, uma análise dá **um lugar por aparelho** e segue os pavimentos até a saída |
| Não objetivos | Redes pluviais fora | O pluvial reserva lugar no shaft. A rota dele continua fora |
| Candidatos, item 3 | Sem pilar nem parede embaixo, só avisa | Encerra a prumada naquele pavimento. O lugar continua na lista |
| Candidatos, item 3 | Sobre pilar, parede estrutural, viga, vaga ou escada do pavimento de baixo, descarta | Com a saída informada, não descarta: a descida para no teto do pavimento de baixo, e o local continua na lista. Sem a saída, descarta como hoje |
| Candidatos, item 4 | Até 20 linhas | Sem limite na planta do tipo. Na transição, continuam 20 |
| Ordem da lista | Cabe no forro; depois, comprimento e sobra | Cabe no forro; depois, **desce reto dali até a saída**; depois, comprimento e sobra |
| Fica para depois | Sugerir vários shafts juntos e encadear pavimentos | Entram agora. Ler o nome dos ambientes continua para depois |

## Objetivos [aprovado]

1. Na planta do tipo, dar um lugar para cada chuveiro, pia e área de serviço, lidos do modelo ou clicados.
2. Dizer até que teto cada lugar desce reto e o que o faz parar.
3. Levar os tubos da prumada que parou para a análise de transição.
4. Na transição, entre os locais que cabem no forro, pôr na frente quem desce reto dali para baixo.

## Não objetivos [aprovado]

- Lavabo sem clique.
- Rota do pluvial e da ventilação na transição, e modelar tubos.
- Achar banheiro pelo nome do ambiente, pela forma do cômodo, pelo piso do box ou em DWG.
- Testar todas as combinações de shaft do prédio ou pesar comprimento contra desvio.
- Decidir furar viga. A ferramenta para e mostra a viga.

## Seria falha, mesmo funcionando [chamada do Claude]

- Dizer "reto" sem ter lido todos os pavimentos, ou calar que o tubo entra em parede.
- Inventar banheiro, ou calar o que não leu.
- Ignorar o shaft que a arquitetura já fechou, ou usar o do vizinho.
- Mudar a resposta com o prédio girado.

## Abordagens consideradas

- **A. Só a descida.** A lista de hoje passa a dizer até onde cada local desce reto. É a menor, mas não acha banheiro.
- **B. Os três passos em cadeia (escolhida).** [aprovado] Perto de 610 linhas de produto, 262 delas já em protótipo, e 330 de teste. É estimativa.
- **C. O prédio inteiro de uma vez.** Depende de pesos que ninguém mediu, como quantos metros de tubo valem um desvio a menos.

## Uso

O comando e a janela são os mesmos. O que foi escolhido decide a análise:

| Prumadas | Saída do esgoto | Analisar faz |
|---|---|---|
| Nenhuma | Informada | Um lugar por aparelho, com a descida de cada um |
| Escolhidas | Não informada | A análise de hoje |
| Escolhidas | Informada | A análise de hoje, com a descida de cada local e a ordem nova |
| Nenhuma | Não informada | Não roda: "Escolha as prumadas ou, para achar um lugar por aparelho, informe onde o esgoto sai." |

1. Abra a planta mais alta em que o banheiro se repete e escolha em **Esgoto sai em** o teto em que ele deixa de descer. [aprovado]
2. Clique em **Analisar** sem escolher prumada. [aprovado]
3. Confira quantos aparelhos ela leu. **Clicar aparelho** cobre o que faltou e o lavabo.
4. Marque os lugares e insira.
5. Selecione uma linha que parou e clique em **Levar para a transição**. A ferramenta troca os níveis e põe os tubos no lugar. Abra uma planta daquele pavimento, confira as alturas e clique em **Analisar**.
6. Repita em cada planta diferente, de cima para baixo. [aprovado]

```text
┌ Analisar Shafts ─ Tipo 12 ──────────────────────────────────────────┐
│ Esgoto sai em  [teto: Subsolo 01 ▾]                                  │
│ Aparelhos  [Chuveiro ▾] [Clicar aparelho] [Limpar]                   │
│ Lidos: 8 chuveiros, 4 pias. Clicados: 1 lavabo. Sem lugar: 0.        │
│ Tubos por shaft   Esgoto [1]   Pluvial [1]                           │
│ ────────────────────────────────────────────────────────────────── │
│    Local          Distância  Reto até                Motivo          │
│ ☑  Chuveiro 1     0,30 m     saída: teto Subsolo 01  chega reto      │
│ ☐  Chuveiro 4     0,20 m     teto: Intermediário     janela na frente│
│ ☐    outro canto  0,84 m     teto: Térreo            vaga            │
│ ☐ Mostrar 3 perto de shaft de banheiro                               │
│                          [Levar para a transição] [Inserir marcados] │
└──────────────────────────────────────────────────────────────────────┘
```

## Pavimentos e saída [chamada do Claude]

- **Esgoto sai em** começa em "Não informado". As opções são o teto de cada pavimento, do escolhido em "De baixo" ao mais baixo, e "solo, sob <o mais baixo>", para prédio sem subsolo ou com o esgoto enterrado. Com "De baixo" em "Nenhum", como na casa térrea, a única opção é "solo, sob <o analisado>". Os pavimentos vêm da regra que já existe (nível com 10 m² de piso ou mais, a 1,5 m ou mais do vizinho), com os papéis escolhidos na janela. O que fica a menos de 1,5 m do analisado ou do de baixo escolhidos é o mesmo pavimento que eles.
- A lista é refeita quando o usuário troca um papel ou um nível. Se a saída escolhida sai dela, volta a "Não informado", com "Escolha de novo onde o esgoto sai."
- **A descida confere** a laje do pavimento analisado e, de cima para baixo, cada pavimento entre ele e o teto da saída, com a laje de cada um. No pavimento da saída nada é conferido, porque ali o tubo já corre no teto; por isso as pendências dele só contam quando ele é o "De baixo". Com a saída no solo, entram todos os de baixo, com a laje do último. Nessa laje, a viga só avisa, com a medida: é a baldrame, e não há desvio que a evite. A tela manda conferir a fundação, que não é lida.
- **"teto: X":** X é o primeiro pavimento em que os tubos não passam. A viga da laje de piso do X também para no teto do X, porque o desvio tem de ser feito acima dela.
- **O primeiro pavimento da descida** é o escolhido em "De baixo", mesmo que a regra não o conte. Um nível entre ele e o analisado que a regra não conta, como um de forro, fica de fora. Se a regra conta um pavimento entre os dois, a análise não roda: "Há pavimento entre <analisado> e <de baixo>: <nome>. Escolha-o em De baixo." Com "De baixo" em "Nenhum" e pavimento contado embaixo do analisado, também não: "Há pavimento abaixo de <analisado>: <nome>. Escolha-o em De baixo." Senão, a tela diria "reto até o solo" sem ler esses pavimentos.
- **Região marcada:** com a saída informada, "Sem shaft" vale no pavimento da planta em que foi desenhada. O nível a menos de 1,5 m de um pavimento é ele mesmo, como o osso e o acabado. Na planta de um pavimento que não está na descida, a região não conta, e um aviso diz qual é: senão, a do tipo tiraria lugares do Térreo depois de levar os tubos. Se a planta não é de pavimento nenhum, ela vale no analisado. "Sem shaft e sem tubo" vale em todos, porque elevador, escada e duto atravessam o prédio. Sem nenhuma dessas, a tela avisa que um lugar pode descer por dentro de elevador, antecâmara ou duto.
- **Parede em camadas:** em 4 das 32 arquiteturas do escritório, parte das paredes vem dividida em três ou mais partes: o miolo e o revestimento dos dois lados. As partes da mesma parede que se encostam e juntas formam um contorno só, convexo, contam como uma parede. Os dois lados de uma porta e a verga em cima dela continuam separados. Isso vale também para a análise de hoje. [chamada do Claude] [medido]
- **Uma leitura só** para todos os pavimentos, com progresso e Cancelar. Ela vale enquanto os níveis pedidos estiverem entre os lidos e as fontes e os papéis forem os mesmos: levar para a transição e voltar ao tipo não leem de novo. Lê de novo quando o modelo muda, como hoje; inserir pela janela não conta. A estimativa é de 6 a 11 s para 15 pavimentos, só com parede, laje, viga e pilar. O roteiro do Revit mede com e sem as peças novas.

## Leitura das peças

O nome diz o que a peça é; a categoria, não. Pela tabela do importador do Revit, o chuveiro de vínculo IFC chega como modelo genérico em 24 dos 27 projetos que o desenham. [medido]

- **De onde:** só das fontes com papel ARQ ou ARQ e EST. Peças hidrossanitárias, modelos genéricos, mobiliário, sistemas de mobiliário, armários, equipamentos especiais e mecânicos; para o box, também porta, janela, parede cortina e painel. Em EST nada muda: lá o modelo genérico é obstáculo com qualquer nome.
- **Que nome:** o parâmetro `IfcName` do elemento e o do tipo dele, que é de onde a vaga já é lida, e, em arquitetura RVT, o da família e o do tipo. Em um de cada quatro projetos, só o do tipo serve. [medido] O nome vem antes de duas coisas: da regra que hoje tira da leitura a peça de rede (`IfcDistribution…`), porque há lavatório, pia e tanque com essa classe; e da geometria, porque a peça que o nome não reconhece não precisa ser medida. Ambiente e vazio do IFC continuam fora antes do nome. [chamada do Claude]
- **O que o nome reconhece:** o texto vai em minúsculas, sem acento, com "_" e quebra de linha como espaço, e vale a primeira linha que serve:

| # | É | Palavras | Menos quando tem |
|---|---|---|---|
| 1 | nada | assento; caixa para bacia ou acoplada avulsa; coluna para ou suspensa; sifão; válvula; papeleira; barra; porta-toalha; registro; ponto de; tirante; abrigo | bacia ou vaso com caixa; o nome que começa pela peça, como "lavatório com sifão" |
| 2 | nada | cama box; hobby box; food box; pingadeira; montante; viga; moldura; reservatório; caixa d'água; tanque de água; contrapiso; ralo | |
| 3 | box | palavra que termina em box; porta ou cabine de chuveiro | |
| 4 | nada | ducha higiênica | |
| 5 | nada | monocomando de chuveiro ou de banho; misturador de banho; termostato | ducha; chuveiro com |
| 6 | chuveiro | chuveiro; ducha; shower | sprinkler; automatic |
| 7 | banheira | banheira; jacuzzi; whirlpool; bath | |
| 8 | nada | torneira; misturador; monocomando; faucet; bica | cuba; com torneira; lavatório e torneira |
| 9 | nada | mictório | |
| 10 | bacia | bacia; vaso; toilet; privada | cabine; cachepô; planta; flor; decor |
| 11 | lavadora | lava-roupa; lavadora; máquina de lavar; lava e seca; washing machine | louça; dishwasher |
| 12 | nada | lava-louça; lavadora ou máquina de lavar louça | cuba; pia |
| 13 | tanque | tanque | |
| 14 | pia | pia; cuba de cozinha, de embutir, inox ou aço; kitchen sink | lavatório; pia de banheiro, de canto ou de parede |
| 15 | lavatório | lavatório; lavabo mural; cuba; sink; basin | |
| 16 | nada | fogão; cooktop; geladeira; refrigerador; frigobar | cozinha completa |
| 17 | bancada | bancada; cozinha completa; leiaute cozinha | |

  O que não cai em nenhuma linha não é nada. A tabela não tem nome de escritório, de fabricante nem de cliente; jacuzzi e whirlpool entram como nome comum de banheira, e sem eles 60 peças de 4 projetos ficariam sem nome. Nos nomes reais de 32 arquiteturas, ela acha todos os chuveiros, tanques, lavadoras e bacias; 114 das 2.746 pias saem como lavatório, em 3 projetos. Num deles sobra 1 pia de 24: ali a cozinha pede clique. [medido]
- **Forma:** um contorno em volta dos sólidos ou, sem sólido, a caixa do elemento, como a vaga e a porta de hoje. As peças não entram no aviso de "elementos inclinados ou curvos". A que não tem nem caixa entra num aviso com a contagem e os ids, e não numa pendência, que marcaria tudo como "não conferido". [chamada do Claude]
- **De que pavimento:** o que tem o meio da altura da peça entre 10 cm abaixo do nível dele e 10 cm abaixo do nível de cima. Há arquitetura que desenha o chuveiro na altura do piso, com metade do corpo para baixo: num andar do terceiro prédio, são 11 dos 23. O que está preso no teto fica mais longe que isso do nível de cima, porque há laje e piso no meio. [chamada do Claude] [medido]
- **O ponto do aparelho** é o meio do lado do corpo que fica mais perto de uma parede. O corpo é o menor retângulo em planta. Com dois lados à mesma distância, vale o meio entre os pontos deles. Com esse ponto, o canto mais perto é o do projeto em 94 de 104 chuveiros; com o centro do corpo, em 81. Se ele fica a menos de 2 cm de uma parede, dentro dela, em vão fechado ou em outro ambiente que não o do centro do corpo, anda em linha reta pelo corpo, do lado da parede para o lado oposto, e para no primeiro lugar a 2 cm de toda parede no ambiente do centro. Se o centro também cai em parede ou em vão, vale o primeiro ambiente que ele achar. Quando o corpo inteiro está em parede ou em vão, e no clique, vale o ambiente mais próximo, a até 40 cm, 2 cm para dentro. [medido; andar pelo corpo é chamada do Claude: há chuveiro com o braço dentro do forro da parede ou atravessando o shaft, e o ambiente mais próximo do ponto era o de trás]
- **Repetido:** dois do mesmo tipo com os pontos a menos de 30 cm, no mesmo ambiente e sem parede entre eles, na mesma fonte ou em duas, contam como um. Dois de costas na mesma parede são dois. [chamada do Claude]
- **Serviço:** tanque e lavadora no mesmo ambiente, a até 1,5 m um do outro, são um só. O ponto dele é o do tanque; o da lavadora só vale quando não há tanque. Contando dos dois, com 0,10 m de fundo, o canto atrás da lavadora passava na frente, e só 7 dos 18 serviços saíam certos na primeira linha. [medido]
- **Nomes na lista:** "Chuveiro 4", "Pia 2", "Serviço 1", "Lavabo 1", numerados por X e Y dentro de cada tipo.
- **Clicar aparelho** acrescenta um do tipo escolhido: chuveiro, pia, serviço ou lavabo. **Limpar** tira só os clicados. Eles ficam guardados com o nível em que foram clicados e só contam quando esse é o analisado. [chamada do Claude]
- **Nenhum aparelho lido nem clicado:** a lista fica vazia, com "Nenhum chuveiro, pia, tanque nem lavadora foi lido neste pavimento. Escolha o tipo em Aparelhos e use Clicar aparelho."
- **Vidro de box** é a peça com "box" no nome, em qualquer categoria. Ele não conta como porta nem janela. [aprovado] O painel ou a parede cortina sem esse nome só é box a até 1 m de um chuveiro e quando não separa dois ambientes: com ele no lugar, os dois lados ainda são o mesmo ambiente, ou o lado do chuveiro fica sem porta própria. Vidro entre dois ambientes com porta, ou que dá para fora, continua janela. [chamada do Claude; o 1 m não foi medido e entra no roteiro do Revit]

## Lugar

Tudo no Core, em milímetros, sem Revit. "Mesmo ambiente", neste texto, é sempre o da malha do pavimento: paredes de qualquer espessura que cortam o plano a 1,5 m do piso, pilares, portas e janelas separam; box e mureta, não.

### Shaft que a arquitetura já fechou

Vem antes de qualquer canto. [aprovado] É a região livre, cercada por parede ou pilar, com:

- área de 0,012 a 0,6 m², lado maior de até 2 m, e nenhuma porta ou janela na borda. Nos onze projetos com a rede lida, quase todo vão com tubo tem até 0,6 m²: de 0,6 a 1,5 m² são 156 vãos, 3 com tubo e 12 que são o box com o chuveiro dentro. O mais comprido com tubo tem 1,91 m; dos 31 de mais de 2 m, que são parede dupla, nenhum tem. O que tem porta é duto de antecâmara. [chamada do Claude] [medido]
- lugar para um tubo, pelo menos, fora de área marcada, vaga e escada. Marcar um vão como Sem shaft é o jeito de dizer que ele é elevador ou duto; [chamada do Claude]
- até 2 m do aparelho. Com 1,5 m, faltavam 2 das 15 cozinhas de cada andar do quarto prédio. [chamada do Claude] [medido]

**De quem é o vão** [chamada do Claude]: do ambiente que o vê pela parede mais fina. Com paredes parecidas, até 20 mm de diferença, é também de quem vê pelo menos 2/3 do que o outro vê: os aparelhos de um e de outro dividem a linha, com o aviso "vão dividido com o ambiente ao lado: confira". Num prédio, 8 dos 32 vãos são assim. [medido] A região ligada ao lado de fora do prédio, como varanda aberta e terraço, nunca é dona de vão. A regra acertou o dono de 232 vãos em 232, em oito plantas de dois prédios. São três plantas repetidas, com 84 vãos distintos. [medido]

**A quem mais ele serve** [chamada do Claude]: o aparelho sem vão no próprio ambiente usa o mais próximo dos que ficam atrás da parede do ambiente dele, também a até 2 m. É o caso de dois banheiros com um shaft só entre eles, da cozinha aberta para a varanda, da área de serviço atrás do banheiro e do shaft que abre para o corredor, como os 108 de banheiro de um projeto. [medido] O bloco, logo abaixo, só serve ao ambiente ao lado quando há chuveiro, bacia, lavatório, pia, tanque ou lavadora no ambiente dono, a até 2 m do bloco. Sem isso, um pedaço de parede do hall viraria shaft do banheiro que fica atrás dele.

A linha avisa "vão do ambiente ao lado: confira", porque o acesso pode ser por outra unidade. O canto livre do próprio ambiente aparece logo abaixo quando desce tanto quanto o vão. Nos onze projetos com a rede lida, 132 aparelhos a mais caem no tubo do projeto, 106 deles num projeto só. [medido]

- O retângulo do vão segue a direção da parede ao lado dele, e as medidas vão até as faces dela.
- A ferramenta não sabe se o vão é shaft, duto ou sobra: a linha avisa "vão fechado na arquitetura: confira se é shaft". [chamada do Claude]
- **Cabe só parte dos tubos:** descem os que cabem, nesta ordem: o esgoto do aparelho, a ventilação e o pluvial. O motivo começa por "confira: cabe 1 de 2 tubos; ficou de fora o pluvial". No quarto prédio, os 11 shafts de cozinha que a arquitetura fechou têm 0,15 a 0,16 m e um tubo. [chamada do Claude] [medido]
- **Viga ou pilar que toma o vão:** ele aparece com "não desce" e o motivo, e o canto livre vem na linha de baixo. [chamada do Claude]
- Vários vãos no mesmo ambiente: o mais próximo.

**Shaft desenhado cheio** [chamada do Claude: é o vão que a arquitetura fechou, só que sem o vazio dentro]. Em sete dos onze projetos com a rede lida, a arquitetura desenha no lugar do shaft uma parede curta e grossa, e não um vão. [medido] Esse bloco vale como vão fechado quando:

- vai do piso ao teto, ocupa 75% ou mais do retângulo dele e tem de 0,40 a 1,20 m de comprimento, 0,1016 m ou mais de espessura e até 0,6 m². Os que têm tubo do projeto vão de 0,50 a 1,12 m; [medido]
- num dos lados compridos, a frente dá quase toda para um ambiente só, e uma das pontas está solta: há espaço livre ao lado dela;
- as costas encostam em outra parede ou em pilar, com até 10 cm de fresta, ou a parede que continua a linha dele é mais fina;
- não há pilar nem parede estrutural no meio dele: seria o revestimento da estrutura.

Parede de até 60 mm, como revestimento e vidro, não conta em nenhuma das três: não tapa a frente nem a ponta, e não serve de encosto. [medido]

Assim ficam de fora a parede inteira grossa, o toco que sai da parede, o pedaço de uma parede da mesma espessura e o forro de 0,10 m. O dono é o ambiente para onde a frente dá; se os dois lados servem, os dois ambientes, com o aviso "bloco dividido com o ambiente ao lado: confira". Diferente do vão, o bloco pode ter o lado de fora como dono: num projeto, 10 cozinhas ligadas ao lado de fora têm o shaft assim. [medido] A linha avisa "bloco de parede na arquitetura: confira se é shaft". No resto, ele segue as regras do vão. Um vão e um bloco no mesmo ambiente: o mais próximo. No ambiente ao lado, o texto é "bloco do ambiente ao lado: confira".

### Canto livre

- **Canto:** o retângulo encosta na face de uma parede de mais de 60 mm, e uma das pontas encosta em outra. Pilar e parede estrutural que vão do piso ao teto contam como parede. [chamada do Claude]
- **Mesmo ambiente e à vista:** o centro do shaft fica no ambiente do aparelho, e o segmento do aparelho ao centro não atravessa parede de mais de 60 mm que vá do piso ao teto. Nos 222 cantos certos medidos, nenhum ficou escondido. [medido]
- **Livre:** o retângulo inteiro passa pelas verificações de hoje que não dependem do tubo: laje do piso e do teto, área sem shaft, escada, parede de mais de 60 mm, pilar e 60 cm em frente a porta e janela, com 2 cm de tolerância na largura do vão. [aprovado] Três regras de hoje não valem no tipo, porque supõem os tubos em fila, centrados e a 30 mm da estrutura: "sem folga", viga do piso ou no meio do pavimento, e shaft Aprovado como obstáculo. Com 0,12 m de fundo, elas tirariam todo canto encostado em pilar ou em parede com viga embaixo. No lugar delas vale a regra da descida, aplicada à laje do pavimento analisado. [chamada do Claude]
- **Alcance:** 3 m do aparelho ao retângulo. Cantos com a quina a menos de 20 cm uma da outra são o mesmo: fica a posição que desce mais; depois, a que não está em cima de louça; depois, a de menos avisos; depois, a mais comprida.
- **Ordem:** o mais perto do aparelho, com a distância arredondada ao milímetro. O canto em cima de louça do próprio pavimento, que aqui é bacia, lavatório, pia, tanque ou lavadora, conta como se estivesse 1 m mais longe, e a linha avisa. Assim ele perde para outro canto por perto, e não para o do outro lado do cômodo: com o de louça sempre por último, só 3 das 15 cozinhas saíam certas. Só conta a louça que passa do meio do fundo do shaft; a que ele raspa, não. Bancada só avisa. [chamada do Claude] No empate, o que desce mais; depois, o de menos avisos; depois, o da esquerda de quem olha do ponto do aparelho para o meio das duas quinas. O mesmo desempate vale entre vãos.
- **Quanto a regra acerta:** nas plantas reais de três prédios, sem os shafts desenhados, a primeira linha traz a quina do projeto em 93 de 104 chuveiros, 14 de 15 cozinhas e 18 de 18 serviços. Em mais 8 chuveiros ela vem na linha de baixo, porque uma viga a toma. Na arquitetura antiga, às cegas: 46 de 46, 11 de 11 e 14 de 15. Com os shafts que a arquitetura fechou, o vão é o do projeto em 83 de 83. As mesmas plantas giradas em cinco ângulos dão as mesmas linhas nos 383 aparelhos. [medido no programa de prova]
- **Canto sem passagem:** o canto em que nenhuma posição dos tubos passa pela laje do pavimento, por viga ou pilar, não é o lugar do aparelho. [aprovado] Se ele era o mais perto, aparece logo abaixo do lugar, com "não desce" e a peça que o toma. Quando nenhum canto tem passagem, a linha do mais perto é a única do aparelho, e ele entra na conta "Sem lugar". [chamada do Claude]
- **Sem lugar:** o aparelho sem vão nem canto entra na conta "Sem lugar" e ganha uma linha nos avisos, com o motivo. Nunca some calado. A pia e o serviço a menos de 2,5 m do lugar de um chuveiro ganham só o aviso, que diz qual é o chuveiro e a que distância: o shaft do banheiro os atende. [chamada do Claude]
- **Em outros projetos:** em 56 plantas de 19 projetos, fora das de cima, acham lugar 725 de 729 chuveiros, 360 de 372 cozinhas e 193 de 198 serviços. Dos 4 chuveiros que faltam, um é ducha externa e três ficam entre vidros de box desenhados como parede. Das 12 cozinhas, 2 ficam a menos de 2,5 m do lugar de um chuveiro; as outras não têm vão nem canto livre ao alcance. A pior planta leva 4,5 s. Giradas a 30, 61 e 90°, as plantas dão os mesmos blocos, e a mesma linha em 1.298 dos 1.299 aparelhos; no outro, muda a distância, pelo arredondamento da exportação usada na prova. [medido no programa de prova]
- **Contra a rede desenhada:** em onze desses projetos, o lugar fica a até 2 cm de um tubo do projeto em 415 de 440 chuveiros, 43 de 155 cozinhas e 34 de 63 serviços. Sem a regra do bloco, seriam 287, 28 e 16. Dos 160 blocos usados, 148 têm tubo do projeto. As regras foram ajustadas nesses projetos, e em outro podem acertar menos. [medido no programa de prova]
- **Contra a mocheta desenhada:** quatro arquiteturas trazem a mocheta como objeto, que a regra não lê. A primeira linha cai nela em 157 de 161 chuveiros. [medido no programa de prova]
- **Às cegas:** seis projetos foram medidos com a regra que valia antes de cada um. Nos dois primeiros, ela acertou 81 de 92 chuveiros, 13 de 35 cozinhas e 9 de 12 serviços. Nos três seguintes, nenhum de 14 chuveiros, porque as paredes vinham em camadas; nenhum de 108, porque os shafts abrem para o corredor; e 6 de 29, porque o revestimento desenhado como parede tapa a frente. No sexto, a arquitetura não desenha shaft, e os 14 tubos ficam a menos de 24 cm do canto sugerido. Cada um corrigiu a regra, e por isso os 415 de 440 já não são às cegas: numa arquitetura desenhada de um jeito novo, o acerto pode ser baixo. [medido no programa de prova]

### Segunda linha

- **Outro canto** do mesmo ambiente, a até 1 m do aparelho, aparece logo abaixo quando desce mais que o primeiro ou quando para no mesmo teto sem o aviso dele. Ser do ambiente ao lado conta como aviso. Entre vários, o que desce mais; depois, o de menos avisos; depois, o mais perto. [aprovado para o banheiro; estender aos outros ambientes e ao vão fechado é chamada do Claude]
- **O serviço sem vão fechado mostra os dois cantos mais próximos.** Numa arquitetura ainda sem shaft, o primeiro acertou 14 de 15, e os dois juntos, 15. [aprovado] [medido]

### Aparelhos no mesmo lugar e perto de um banheiro

- **Mesmo lugar** é o mesmo vão fechado ou dois retângulos que se sobrepõem. Os aparelhos dividem a linha: "Pia 2 e Serviço 1". Quando um é do ambiente dono do vão e outro é do ao lado, o aviso é o do vão dividido. Fica o retângulo do primeiro na ordem da lista, com a distância dele. Os tubos são a quantidade de "Esgoto" para cada rede diferente dos aparelhos da linha, mais o pluvial. A segunda linha de cada aparelho continua, com o nome dele. [chamada do Claude]
- **Pia e serviço a menos de 2,5 m de um shaft de banheiro** ficam recolhidos no fim, atrás de "Mostrar 41 perto de shaft de banheiro". Só 15 de 74 cozinhas e 18 de 68 áreas de serviço têm shaft próprio. [aprovado] A medida vai do aparelho ao primeiro lugar de qualquer chuveiro, porque a ferramenta não lê apartamento, e a linha diz qual é o chuveiro. O que tem vão fechado no próprio ambiente não é recolhido, porque a arquitetura deu um shaft a ele. O clicado também não. A linha dividida é recolhida quando todos os aparelhos dela o seriam. [chamada do Claude]

### Tamanho

- **Inicial:** 0,75 × 0,12 m no chuveiro e 0,45 × 0,12 m nos outros. [aprovado] Com 0,10, 0,12 e 0,15 m de fundo, o serviço acerta 18, 18 e 17 de 18, e chuveiro e cozinha não mudam; com 0,20 m, cai para 13. [medido] Quando os tubos não cabem no inicial, ele cresce no comprimento: quatro DN 100 pedem 0,46 m. [chamada do Claude]
- O tamanho digitado vale para todos os aparelhos. Vazio, vale o inicial. O digitado em que o esgoto e o pluvial escolhidos não cabem é recusado, com o mínimo escrito; a ventilação e o tubo a mais de uma linha dividida ficam de fora, com aviso.
- Onde o comprimento não cabe, ele encurta de 5 em 5 cm até 0,40 m ou até o que os tubos pedem, o que for maior. Vale o mais comprido que cabe.
- O vão fechado fica com o tamanho dele.

### Tubos

- **Padrão:** um esgoto e um pluvial DN 100, até a saída. O usuário muda a quantidade de cada um. [aprovado] No segundo projeto, 7 dos 8 banheiros têm os dois. [medido] O diâmetro externo é 101,6 mm. [chamada do Claude]
- **Posição livre:** os tubos ficam em qualquer posição do eixo do shaft. [aprovado] A 10 mm ou mais das pontas e um do outro, testando de 25 em 25 mm; no shaft justo escolhido pelo usuário, com a folga que houver. [chamada do Claude] A conta só para quando nenhuma posição passa. A tela e a prévia mostram a posição usada.

## Descida

Para cada pavimento da descida, de cima para baixo:

| Para | Só avisa: "confira" |
|---|---|
| Porta ou janela na frente: o tubo na faixa de 60 cm do vão. De cada ponta do vão sai o menor entre 6 cm e um terço da largura | Folga menor que 3 cm até viga, pilar, parede estrutural ou elemento da EST sem classificação |
| Vaga, escada ou área marcada no lugar do tubo | Tubo mais de 2 cm dentro de parede comum de mais de 6 cm, com a medida. A mais fina é fechamento de shaft, e não conta, como na análise de hoje. A que cabe inteira no retângulo do shaft, com até 5 cm a mais de cada lado, é o próprio shaft desenhado cheio, e também não |
| Pia, bacia, lavatório, tanque ou banheira no lugar do tubo | Bancada no lugar do tubo; vidro de box no lugar do tubo ou a até 60 cm na frente dele |
| Tubo tocando viga, pilar, parede estrutural ou elemento da EST sem classificação | Shaft fora da laje, onde há laje lida |
| Shaft a mais de 10 cm de qualquer pilar e de qualquer parede de mais de 60 mm que vá do piso ao teto | |

As duas colunas estão no desenho aprovado, que falava em pia, bacia ou tanque. São minhas a banheira e o lavatório do lado que para, a bancada do lado que avisa e o elemento sem classificação dos dois lados. [chamada do Claude] Lavadora e chuveiro embaixo não contam.
- A estrutura conta em qualquer altura do pavimento, da laje de piso dele à de cima, com capitel, mísula e viga baixa.

- Na primeira e na terceira linha e nas vagas, escadas e áreas, o tubo entra com 9 mm de margem. Porta é o vão com o fundo a menos de 10 cm do nível; o resto é janela, e é isso que o motivo escreve. [medido]
- **Por que a parede comum só avisa:** no primeiro estudo, a rede executada desce dentro da parede que fecha o shaft. Parar ali reprovaria 162 dos 241 tubos reais. [medido]
- **Por que a bancada só avisa:** há shaft de verdade sob ela, e o pavimento de baixo repete a planta. Parar nela tiraria 4 dos 16 acertos do terceiro prédio e não mudaria os outros medidos. [medido]
- **Quanto a regra acerta:** em quatro prédios, ela parou no mesmo teto do projeto em 74 de 93 shafts. Chutar sempre o teto mais comum de cada prédio acertaria pelo menos 72. No quarto, o único fora do ajuste, ela perde do chute: 32 de 39, contra pelo menos 38. Só 3 dos 93 chegam retos ao fim, todos no prédio sem estrutura lida. Dos 19 erros, 11 são tubos do projeto que passam por dentro de viga. Por isso a tela sempre mostra o obstáculo. [medido]
- **Qual posição vale:** a combinação em que a prumada desce mais. Ela para no primeiro pavimento em que um dos tubos não passa; a ventilação conta como os outros, do analisado até onde termina. No empate, a que não para no pavimento seguinte; a de menos avisos; a de tubos mais perto do ponto do aparelho; e a mais à esquerda. O primeiro tubo da lista, o esgoto, fica com o lugar mais perto do aparelho. [chamada do Claude]
- **Ventilação:** um tubo DN 100 a mais, enquanto houver aparelho embaixo. [aprovado] A conta vai até o pavimento mais baixo da descida em que um aparelho ou uma louça foi lido a até 3 m do shaft. Sem nenhum, a tela diz: "Ventilação fora da conta: nenhum aparelho foi lido abaixo de <analisado>. Reserve o lugar dela no shaft." Na análise de hoje, ela só é somada quando nenhuma prumada escolhida é de ventilação; a escolhida segue a mesma regra. Quando ela não cabe no tamanho do shaft, os outros tubos descem sem ela, e a linha avisa, com o comprimento que resolve. [chamada do Claude] No desvio a mais de 45° com a vertical, a norma dá duas saídas: tratar como dois tubos de queda, ou levar a coluna de ventilação junto, com alívio acima e abaixo. A reserva cobre a segunda. [NBR 8160, 4.3.10]
- **Pavimento não lido:** é o que não tem parede leve, porta, janela nem forro da arquitetura, a regra da pendência que já existe. Se ele vem antes da parada, o valor é "não conferida", com o nome do pavimento, e nunca "reto". [aprovado] A parada nele mesmo por estrutura, escada, vaga ou área marcada vale, porque isso foi lido. [chamada do Claude]
- **Estrutura não lida:** é o pavimento sem viga, sem parede estrutural e sem laje que o modelo declara estrutural. Pilar e piso que só pode ser laje não contam, porque a arquitetura também os traz. A parada achada antes ou depois dele continua valendo, porque a arquitetura foi lida. Quem passa por ele e chega ao fim ganha "confira: estrutura não lida em 3 pavimentos". A pendência geral de hoje não troca o valor da coluna: a linha mostra o teto achado, com a marca "não conferido" que já existe. [chamada do Claude]
- **Direção:** a frente do vão e o quadrado do tubo seguem a direção da parede e do shaft, e não os eixos do modelo. É o que mantém a resposta com o prédio girado.
- **Na análise de hoje, com a saída informada**, o pavimento de baixo sai da verificação do local. Estrutura, elemento sem classificação, vaga, escada, parede leve e falta de apoio de lá passam a ser só da descida, com os tubos das prumadas escolhidas em posição livre. O que é do pavimento analisado continua descartando como hoje, inclusive a viga do piso dele e "sem folga". Com a saída logo abaixo do analisado, o tubo corre no teto do pavimento de baixo, e nada de lá conta. Com ela no solo, sem pavimento de baixo, a viga do piso do analisado continua descartando: a análise procura outro lugar, e não há por que oferecer o que cai na baldrame. Com região de Destino marcada, o tubo corre até ela, e a descida não é calculada, com aviso. [chamada do Claude]

## Lista e textos

- **Colunas no tipo:** marca, Local, Distância, Reto até, Motivo. Ordem: chuveiros, pias, serviços, lavabos e Meu ponto, cada um com a segunda linha embaixo. "Ordenar por" não aparece, porque separaria as duas. [chamada do Claude]
- **Na análise de hoje**, com a saída informada, a tabela ganha a coluna "Reto até".
- **Valores:** "teto: Intermediário" para quem para; "saída: teto Subsolo 01" ou "saída: solo" para quem chega; "não desce"; "não conferida". Sem nenhum tubo na conta, como na transição só com ventilação e nenhum aparelho embaixo, também é "não conferida". O nome do pavimento nunca vem com artigo, porque o gênero muda de um nível para outro.
- **Motivo:** primeiro o que para, com a peça e o id; em quem chega, "chega reto" ou "confira:" e o primeiro aviso. Os detalhes da linha mostram todos, com pavimento e medida, e a posição dos tubos. O mesmo aviso em vários pavimentos sai uma vez, com a contagem.
- **Meu ponto** funciona também aqui, com o tamanho digitado ou o do chuveiro.
- **Prévia:** o retângulo, os tubos e o ponto do aparelho, na planta de qualquer pavimento da descida. Assim, o usuário abre o pavimento em que parou e vê o shaft em cima do obstáculo. [chamada do Claude]
- **Alturas** não são pedidas para analisar o tipo. Só a inserção precisa delas, com a mensagem de hoje.

## Transição

**Levar para a transição** vale para a linha selecionada que parou num pavimento, na lista do tipo e na da própria transição, quando o local novo para de novo mais abaixo. Quem chega ao fim, não desce ou não foi conferido deixa o botão apagado, com o motivo na dica. [aprovado] O reprovado e a linha sem descida calculada, por falta da saída ou por Destino, também. [chamada do Claude]

1. Troca as prumadas escolhidas pelos tubos da linha, como pontos, na posição em que desceram e com o diâmetro externo da descida. Redes: esgoto do chuveiro e do lavabo, gordura da pia, serviço do tanque; mais o pluvial e, se ainda há aparelho embaixo, a ventilação. O tubo que não coube no shaft não tem posição e não vai: a mensagem diz qual é, menos a ventilação, que volta sozinha na análise seguinte.
2. Ajusta os níveis: analisado, o pavimento em que parou; de cima, o anterior da descida; de baixo, o seguinte; no último, o pavimento da saída ou, com ela no solo, Nenhum. Mantém a saída. Apaga o que era do outro pavimento: o tamanho e as alturas digitados, os Meu ponto e a região de Destino. A lista e a prévia somem. [chamada do Claude]
3. Não abre nem cria vista: o modelo só muda em Inserir marcados. A janela diz: "Abra uma planta de piso de <pavimento> e clique em Analisar." [chamada do Claude]

Quando o que parou a prumada ocupa o entreforro daquele pavimento, como escada ou pilar, vale a regra de hoje: a rota parte da célula livre mais próxima, até 500 mm, com aviso; mais longe, a análise recusa com "Prumada presa", e o desvio tem de sair um pavimento acima.

O pluvial é uma rede nova que, como a ventilação, só ocupa espaço no shaft: não tem rota, não soma comprimento e não descarta local. O aviso de hoje passa a dizer "A ventilação e o pluvial não foram traçados e só ocupam espaço no shaft: <nomes>." Com a saída informada, eles entram na descida, e o aviso diz só que não foram traçados até o shaft. Ele entra pelos tubos da linha levada ou por ponto clicado com a rede Pluvial.

**Ordem na transição:** quem cabe no forro continua na frente. Dentro de cada grupo, vem antes quem chega reto à saída; "não conferida" conta como quem não chega. Depois, a ordem de hoje. [aprovado] Em 13 transições medidas, das quais só 3 têm pavimento abaixo para conferir, ela melhorou 1 e não piorou nenhuma. [medido]

## Inserção [chamada do Claude]

- O lugar do tipo não tem rota: Comprimento da rota, Vigas no caminho e Sobra de queda ficam zerados, e Observações começa por "Sem rota: lugar de Chuveiro 4. Reto até o teto: Intermediário (janela 1234 na frente)." Prumadas atendidas leva as redes e os DN da linha.
- A família entra só no pavimento analisado, como hoje. Nos de baixo, a prévia mostra o shaft, e Observações diz até onde ele desce.
- Na planta do tipo, shaft já inserido, sugerido ou aprovado, não tira lugar de aparelho: o lugar que o sobrepõe aparece como "já inserido: SH-04" e não pode ser marcado. Assim, repetir a análise dá a mesma lista.
- Dois marcados que se sobrepõem são recusados pelo nome antes de inserir.

## Arquitetura

O add-in lê, mostra e grava; a conta fica no Core. Continuam valendo as regras de código limpo de 23/12. O teto combinado de 250 linhas por arquivo não é conferido por ferramenta, e `AnaliseDeShafts`, `GeradorDeCandidatos`, `SessaoShafts` e `JanelaShafts` já passam dele: neles só entra a chamada à peça nova.

| Camada | Peça | Responsabilidade |
|---|---|---|
| `Core/Shafts` | `PecaPeloNome` | O que a peça é, pelo nome |
| | `CaminhoDaDescida` | Os pavimentos da descida, de cima para baixo, com áreas, vagas e peças de cada um, e a saída |
| | `DescidaReta` | Até onde os tubos de um shaft descem, em que posição, por que param e o que avisam |
| | `TextoDaDescida` | Valores, motivos e avisos |
| | `Aparelho` | Tipo, pontos, número e se foi lido ou clicado |
| | `AmbientesDoPavimento` | Malha de 25 mm, só para separar as regiões: o ambiente de cada ponto, os vãos fechados e o dono de cada um. Espessura, trecho visto e área saem dos contornos, ao milímetro |
| | `BlocoDeParede` | O shaft que a arquitetura desenhou cheio, como parede curta e grossa |
| | `CamadasDaParede` | Junta numa só as partes da mesma parede |
| | `LugaresDoAparelho` | Vão fechado, canto livre e segunda linha de um aparelho |
| | `VidroDeBox` | Separa da porta e da janela o painel de vidro do chuveiro |
| | `AnalisePorAparelho` | Pedido da planta do tipo e o que é só da lista dela |
| | `TubosDaTransicao` | Da linha que parou: os tubos com rede, DN e posição, a ventilação e os três níveis |
| `Revit/Shafts` | `TransicaoDoShaft` | Põe na sessão o que `TubosDaTransicao` devolve |
| `Janelas` | `GrupoDeAparelhos`, `ListaDeLugares` | Campos e tabela do tipo |

- O resultado do tipo é um `ResultadoDaAnalise` comum: cada linha é um `LocalAnalisado` viável, sem trechos e com a `DescidaReta`. Na análise de hoje com a saída, o mesmo campo vem preenchido. Assim, a prévia, os detalhes e a inserção leem um tipo só.
- `GeradorDeCandidatos` não muda de assinatura. O tipo o monta sem pavimento de baixo e sem shafts existentes, com os tubos padrão, e usa `Gerar` e uma verificação nova, só com os impedimentos do retângulo inteiro.
- As peças vêm numa lista à parte, `PecaLida`, e não como `CategoriaDoPrisma`: rota, alturas e candidatos não as veem. `RedeDaPrumada` ganha pluvial.
- **Quatro coisas mudam na análise de hoje, mesmo sem a saída:** o vidro de box deixa de ser porta ou janela, e o lugar a menos de 60 cm dele deixa de ser descartado; a peça que o nome reconhece sai do aviso de modelo genérico não lido; "Rede do ponto" passa a oferecer Pluvial; e a parede exportada em camadas conta como uma só, e não como um miolo com fechamentos finos soltos.
- Mudam por dentro: `LocalAnalisado`, `PedidoDeAnalise`, `PrumadaDeEntrada`, `ShaftAInserir`, `AnaliseDeShafts`, `RegrasDaLeitura` e `TextoDeShafts`, no Core; `LeitorDoPavimento`, `ColetorDoPavimento`, `ElementoDoModelo`, `PedidoDaSessao`, `SessaoShafts`, `EscolhaNaVista`, `InsercaoDeShafts` e `PreviaShafts`, no add-in; `JanelaShafts`, `AjustesDaJanela`, `NiveisEFontes`, `ListaDeLocais` e `LinhaDeLocal`, na janela.

## Testes e aceite

**Core, no CI**, com um prédio fictício de vários pavimentos:

- cada motivo que para e cada um que só avisa, com a medida; a viga da laje de piso do X para no teto do X;
- pavimento não lido antes e depois do obstáculo; saída no solo, com baldrame; saída logo abaixo; estrutura não lida em parte dos pavimentos e em todos; nível pulado entre o analisado e o de baixo;
- vão fechado do próprio ambiente, do vizinho, com porta, com paredes de 70 e 100 mm dos dois lados (vale a mais fina), de 90 e 100 mm (empate), cruzado por viga, no limite de área e de comprimento, e com lugar para um tubo só, que desce com ele;
- bloco de parede encostado em outra parede, na linha de uma mais fina, com a ponta em meia-esquadria, com revestimento na frente e fresta atrás, com dois donos e aberto para fora; e o que não é bloco: toco, parede inteira grossa, pedaço da mesma parede, contorno recortado, ponta fechada, frente dividida, parede que não vai do piso ao teto;
- parede em três camadas, com porta, em meia-esquadria, com fresta entre as camadas e com o revestimento mais baixo que o miolo;
- canto em frente a porta, ao lado de janela que avança 1 cm sobre o retângulo, ao lado de vidro de box, em cima de bacia, em cima de louça com o outro canto longe, atrás de parede, tomado por viga; aparelho com o ponto dentro da parede ou na face dela, que acha os cantos dessa mesma parede; aparelho desenhado na altura do piso; aparelho no eixo do nicho, com dois cantos iguais;
- outro canto que desce mais, outro canto sem o aviso, os dois do serviço, a pia recolhida, a pia com vão próprio e a linha dividida;
- ventilação até o aparelho mais baixo; comprimento que encurta e que cresce; tamanho recusado;
- os quatro modos da tabela do Uso; as opções de "Esgoto sai em", com e sem pavimento abaixo, e a volta a "Não informado"; Levar, com os tubos por rede, com e sem aparelho embaixo, e o botão apagado;
- nomes: um exemplo por linha da tabela, sem nome de escritório, de fabricante nem de cliente;
- **prédio girado:** o mesmo prédio a 0, 30 e 90° dá os mesmos lugares, tetos, motivos e medidas, a até 1 mm. Os lugares são comparados pela posição girada de volta, porque a numeração muda com o giro;
- mesma entrada em qualquer ordem, mesmo resultado; com a saída não informada e sem box nem aparelho no modelo, nada muda na análise de hoje.

**Estudo de referência, só local**, em `.local/shafts/`, pulado quando a pasta não existe: os 8 banheiros do segundo projeto, na planta do tipo, com os 8 chuveiros clicados, shaft de 0,75 × 0,12 m, dois tubos DN 100 e saída no teto do subsolo. O projeto não tem estrutura: o resultado sai "não conferido".

| Arquitetura | Chegam retos à saída | Param no teto do térreo | Param no teto do intermediário |
|---|---|---|---|
| Com os shafts que ela já traz | 3 | 3 | 2 |
| Sem eles, no canto mais próximo | 4 | 2 | 2 |
| Sem eles, no melhor dos dois cantos da lista | 4 | 4 | 0 |

A primeira linha corrige o desenho aprovado, que dizia "com eles, o teto sai igual nos 8": vale para 7. No oitavo, o vão do próprio banheiro fica a 0,91 m do chuveiro e para no teto do térreo, longe de parede. O protótipo não tem a regra do dono do vão; quem confirma essa linha é a primeira execução do produto.

**Desempenho (meta, ainda sem medida):** planta com 70 aparelhos e 15 pavimentos em até 10 s de cálculo, com a janela respondendo e o Cancelar valendo dentro de cada etapa. O programa de prova levou 16 s em 8 chuveiros com um tubo e uns 140 s com dois, porque repete a descida para cada par de posições. Por isso é regra: a conta confere cada posição de tubo uma vez por pavimento e só depois combina os tubos. Se a meta não fechar, o tempo medido entra nos limites conhecidos.

**Revit:** roteiro em `docs/HOMOLOGACAO.md`, em cópia descartável e com autorização por ensaio. Além do que já está lá: em que categoria o box e os aparelhos chegam no vínculo; se o nome do tipo vem nas arquiteturas que não são do Revit; o 1 m do painel de box; se a parede em camadas chega como um elemento com vários sólidos; tempo de leitura de 15 pavimentos, com e sem as peças novas, e Cancelar no meio.

## Limites conhecidos

- A descida é a parte menos provada: nos 93 shafts medidos, ela ganha do chute pelo teto mais comum por 2, no máximo, e perde dele no único prédio fora do ajuste. "Chega reto" só tem 3 casos de prova. Ela aponta o obstáculo; quem decide é o projetista.
- Os tubos padrão vêm dos banheiros medidos. Cozinha e serviço entram com o mesmo esgoto e o mesmo pluvial: onde o shaft da cozinha não leva pluvial, a descida conta um tubo a mais. O shaft de banheiro que recebe a pia recolhida é conferido sem o tubo de gordura dela.
- O tubo entra na conta com 101,6 mm; a bolsa do DN 100 tem perto de 111 mm. Ela cabe no fundo de 0,12 m com uns 4 mm de cada lado, e não há folga para abraçadeira: confira no lançamento.
- A descida não sabe que cômodo atravessa. Onde o shaft não pode passar, como sala ou dormitório de um pavimento diferente, marque a área como Sem shaft na planta dele. Cobertura ou duplex acima do tipo costuma levar os ramais até os shafts do tipo, e a ferramenta não traça ramal.
- Shaft desenhado como modelo genérico ou abertura, sem parede em volta, não é visto como vão fechado, e vale o canto livre. Das 13 arquiteturas do escritório que escrevem "shaft" no nome da peça, 12 o fecham com parede. Onde a mocheta é um objeto, o canto livre costuma cair nela. Num andar do terceiro prédio, onde o shaft é modelo genérico, 7 áreas de serviço pegam um vão sem tubo a 1,46 m, e o shaft do projeto fica a 4,6 m. No segundo e no quarto, os 100 aparelhos que pegam um vão pegam um com tubo do projeto. [medido]
- Arquitetura exportada com as paredes como objeto genérico não tem ambiente, vão nem canto, e os aparelhos dela ficam sem lugar. São 3 das 32 do escritório. [medido]
- Vidro de box desenhado como parede fina não faz canto, e o chuveiro entre dois deles fica sem lugar: 3 dos 29 de um projeto. Use Meu ponto. [medido]
- Na parede em camadas, a abertura mais estreita que a espessura dela, em parede de três vezes a altura da abertura ou mais, conta como fechada; o peitoril num volume à parte, com 2/3 da altura da parede, também.
- Parede curva em camadas continua com uma parede por camada. O revestimento partido por outra parede, ou bem mais curto que o miolo, também fica solto: o lugar encosta no miolo, e a linha avisa que há parede fina ali. Num projeto, é metade das paredes. [medido]
- Fora do banheiro, o lugar é bem menos certo nos outros projetos: 43 de 155 cozinhas e 34 de 63 serviços caem no tubo do projeto. Em 56 das cozinhas, todas de um projeto, a gordura desce no shaft do banheiro, a 2,3 a 2,9 m da pia. O tubo dentro da parede que divide dois cômodos também não é sugerido. [medido]
- Parede curta e grossa que não esconde shaft vira lugar, com o aviso. Marcar Sem shaft nela traz o canto livre de volta.
- Viga rente à parede, no comprimento todo do shaft, tira o canto: num mezanino do terceiro prédio isso acontece em 8 dos 19 chuveiros, e o canto do projeto aparece na linha de baixo, com "não desce". [medido]
- Parede estrutural só é vista quando a fonte a declara. Em alvenaria estrutural sem isso, a prumada que entra em parede portante sai como reta, só com o aviso da parede.
- O lugar do lavabo clicado não tem regra provada: o canto mais perto acertou 1 de 13. Onde há shaft no pavimento de cima, use Meu ponto embaixo dele.
- Ducha de terraço ou de piscina ganha linha como chuveiro. A conta dos 104 não incluía chuveiro sem bacia nem lavatório no ambiente.
- Cuba com nome ambíguo pode sair como pia num banheiro ou como lavatório numa cozinha. A contagem na tela é o que denuncia.
- Na planta de baixo que é diferente, o shaft que vem de cima não é desenhado sozinho: ele entra como prumada escolhida.
- Aparelho só clicado no tipo não existe nos pavimentos de baixo: nesse caso, a ventilação e a louça de lá não são vistas.
- Fundação e bloco não são lidos. A viga baldrame só é vista quando a EST a traz como viga no piso do último pavimento, e só avisa.
- "Selecionar tubos" não aceita tubo pluvial do modelo: ele entra por ponto.
- Dentro do ambiente, a busca olha 3 m para o canto e 2 m para o vão. Shaft mais longe que isso pede Meu ponto.
- Depois de levar uma linha para a transição, a lista do tipo sai da tela. Para a próxima linha, limpe as prumadas, escolha de novo o nível do tipo em Nível analisado e analise: os aparelhos clicados continuam lá, e o modelo não é lido de novo.

## Fica para depois

Guardar a lista do tipo enquanto as transições são analisadas, tubos padrão por tipo de aparelho, lavabo sem clique, nome do ambiente, piso do box, rota do pluvial, combinar prumadas que param no mesmo teto, inserir o shaft em todos os pavimentos da descida e levar um shaft aprovado à furação.

## Ordem de entrega [aprovado]

1. Rodar no Revit do usuário, na hora que ele marcar, a análise de transição que já está escrita, e ver como o box e os aparelhos chegam no vínculo.
2. "Reto até" na análise de hoje, com a leitura das peças e a prévia em qualquer pavimento da descida.
3. Um lugar por aparelho na planta do tipo.
4. Levar para a transição e a ordem nova.

As partes 2, 3 e 4 podem ser programadas antes da 1. Só a publicação espera por ela. [chamada do Claude: o desenho aprovado põe o ensaio no Revit primeiro]

## A cargo de quem implementa

Estrutura interna da malha, disposição fina da janela, divisão das tarefas e textos que este desenho não escreve.
