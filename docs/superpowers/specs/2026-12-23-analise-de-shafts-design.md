# Analisar Shafts — desenho

> A [especificação de 25/12](2026-12-25-lugar-no-tipo-e-prumada-reta-design.md) atualiza o uso no pavimento tipo, a descida até a saída e a transição entre pavimentos.

23/12/2026, branch `feat/analise-de-shafts`, a partir da `main` `6ba45b9`. Projeto médio.

Origem de cada decisão: **[usuario]**, **[chamada do Claude]**, **[NBR]** ou **[pendente]**.

## Pedido e por quê

- Ferramenta nova que analisa locais para shafts, a partir do aprendizado de um estudo real do escritório. [usuario]
- O estudo mediu rotas e colisões com scripts, mas os candidatos, as cotas e o núcleo do prédio foram digitados à mão. A ferramenta procura os locais e lê as alturas.
- Resultado esperado: chegar cedo a uma proposta de shaft que possa ser defendida diante da arquitetura (ARQ) e da estrutura (EST). [chamada do Claude]

## Objetivos

1. Achar locais encostados em parede ou pilar no pavimento de transição. [usuario]
2. Ler entreforro e pé-direito dos pavimentos e mostrar a origem de cada medida. [usuario]
3. Medir rota, vigas no caminho e sobra de queda, e explicar cada descarte.
4. Comparar, na mesma lista, os locais achados com pontos clicados pelo usuário.
5. Inserir nos locais escolhidos uma família de shaft sugerido, como as de furação do TrichesMEP. [usuario]

## Não objetivos da primeira versão

- Modelar tubos, conexões, caixas ou furos de laje.
- Otimizar vários pavimentos ou vários shafts numa rodada. Uma análise leva as prumadas escolhidas a **um** shaft; outro grupo pede outra análise.
- Detectar conflito com outras redes ou entre os tubos do próprio grupo.
- Ler paredes, forro ou uso de ambientes em DWG.
- Reconhecer sozinha antecâmara, circulação ou elevador.
- Redes pluviais e de água.
- Dimensionar prumadas ou verificar a ventilação do desvio.

## Seria falha, mesmo funcionando

- Dizer "sem viga no caminho" com vínculo descarregado ou geometria não lida.
- Inventar cota de forro ou esconder que ela foi informada.
- Sugerir shaft solto no ambiente como se fosse opção normal.
- Mover ou apagar um shaft já inserido.
- O comando Laje ou o Detalhar do TrichesMEP tratar uma sugestão como furo.
- Travar o Revit durante o cálculo.

## Abordagens consideradas

- **A. Direto na planta, com pontos do usuário na mesma lista (seguida).** Mantém ARQ, DWG e EST visíveis e usa a base de prévia do plugin. O usuário recebeu a recomendação e autorizou a escrita com ela.
- **B. Janela com mapa.** Melhor para comparar muitas opções, mas exige redesenhar a planta e perde o DWG.
- **C. Só conferir um ponto.** Menor, mas não procura locais. Entra dentro da A.

Para marcar o resultado, a hachura do estudo original dá lugar à família. [usuario]

## Uso

O comando roda numa planta de piso do **pavimento analisado**: onde o shaft fica. As prumadas chegam pela laje de cima, correm no entreforro desse pavimento até o shaft e descem para o pavimento de baixo, onde seguem até o destino.

```text
 pavimento de cima      │ prumada
 ═══════════════════════╪═══════════ laje de cima
   entreforro           └────trecho 1────┐
 - - - - - - - - - - - - - - forro - - - │ - -
   pavimento analisado                 ┌─┴─┐ shaft
 ══════════════════════════════════════╪═══╪══ laje do pavimento
   entreforro de baixo     destino ◄───┘ trecho 2
```

1. **Analisar Shafts** abre uma janela ao lado da planta. Ela não bloqueia o Revit e abre sem ler o modelo: mostra os níveis, as fontes e o papel sugerido para cada uma. Chamar o comando de novo traz a mesma janela, com as escolhas dentro. [chamada do Claude]
2. **Prumadas:** o usuário seleciona tubos verticais ou clica em pontos de chegada, com DN e rede. Tubos da mesma rede com os eixos a menos de meio diâmetro externo, o do menor, são pedaços de uma prumada só, também quando é um terceiro pedaço que liga os dois. A prumada que termina mais de 100 mm abaixo do nível de cima recebe um aviso. As escolhas na vista se somam, e cada grupo tem o seu botão Limpar. [chamada do Claude]
3. **Áreas:** o usuário escolhe regiões preenchidas já desenhadas na vista e dá um papel a cada uma:
   - *Sem shaft*: circulação, ou vaga que o modelo não traz. O tubo pode passar. A vaga da ARQ entra sozinha. [usuario]
   - *Sem shaft e sem tubo*: escada, antecâmara e o duto dela, e elevador. Sala e dormitório podem entrar, pelo ruído. [NBR 8160, 4.1.8] Sem nenhuma área dessas marcada, a análise avisa: "Nenhuma área sem tubo foi marcada: a rota pode passar por elevador, antecâmara e o duto dela. Só a escada modelada bloqueia sozinha: marque os outros em Sem shaft e sem tubo." [chamada do Claude]
   - *Destino*: aonde o trecho 2 chega. É opcional.
4. **Alturas:** o modelo é lido no botão Ler alturas ou na primeira análise. A leitura vale até o modelo, um nível ou o papel de uma fonte mudar. A janela mostra o que leu e pede o que faltou. Nos outros campos, vazio vale o padrão, dito ao lado: o tamanho sugerido, a descida de 80 mm e a declividade mínima de cada DN. A declividade digitada vale para todas as prumadas. [chamada do Claude]
5. **Analisar:** a lista mostra os locais em ordem e, à parte, os descartados. Selecionar uma linha desenha o shaft e as rotas na planta do pavimento analisado e na do de baixo.
6. **Meu ponto:** um clique na planta entra na mesma lista.
7. **Inserir marcados:** cria as famílias dos locais marcados. A linha de cada um passa a "já inserido" e desmarca, para o segundo clique não repetir o shaft. [chamada do Claude]

```text
┌ Analisar Shafts ─ Pavimento 2 ───────────────────────────┐
│ Prumadas 3   Sem shaft 2   Sem tubo 1   Destino 1        │
│ Entreforro 0,45 m (lido)   Pé-direito 2,60 m (informado) │
│ Shaft 0,55 × 0,25 m                          [Analisar]  │
│ ─────────────────────────────────────────────────────── │
│ ☑ Pilar 1234, face norte   12,4 m   0 vigas  sobra 15 cm │
│ ☐ Meu ponto                16,8 m   1 viga   sobra  3 cm │
│ ▸ Descartados (41)                                       │
│ ⚠ Vínculo "EST" descarregado: vigas não conferidas       │
│                                     [Inserir marcados]   │
└──────────────────────────────────────────────────────────┘
```

Fechar a janela encerra a sessão e apaga a prévia. O Esc na janela cancela o cálculo em curso; sem cálculo, fecha. Trocar de vista cancela o cálculo e apaga a prévia, mas a sessão continua, porque o destino pode estar na planta de baixo. Trocar de documento encerra a sessão. [chamada do Claude] O modelo só muda em **Inserir marcados**.

## Leitura do modelo

- **Fontes:** modelo atual e vínculos RVT/IFC carregados. Cada fonte tem um papel na janela: **ARQ**, **EST**, **ARQ e EST** ou **Ignorar**. A ferramenta sugere o papel pela quantidade de elementos de cada categoria, sem ler a geometria, e o usuário confirma. O vínculo descarregado sai como ARQ e EST, com uma pendência, até ser recarregado ou ignorado. De duas revisões da mesma disciplina, uma fica em Ignorar. A janela lembra isso com uma frase e não cobra, porque torre e embasamento podem ser dois vínculos de estrutura. [chamada do Claude] Vínculos aninhados seguem a regra de `VigasDaPrevia` (sobreposição não entra).
- **O papel decide a leitura.** [chamada do Claude] Laje, rampa, viga, pilar estrutural e parede estrutural vêm da EST. Piso acabado, forro, parede leve, porta e janela vêm da ARQ. O pilar arquitetônico e a escada vêm das duas, porque o tubo não passa em escada, venha ela de onde vier. Em "ARQ e EST", vale o que o elemento diz: o parâmetro Estrutural do piso e da parede do Revit ou, no IFC, a propriedade `LoadBearing`, lida na instância e depois no tipo. A parede só é estrutural quando o modelo diz que é. Se ele não diz, ela conta como leve, e a fonte ganha uma pendência. O piso conta sempre como piso acabado. Ele conta também como laje quando o modelo o diz estrutural e ele tem 70 mm ou mais, a menor laje maciça da NBR 6118 (13.2.4.1). Com só uma das duas coisas, é laje suposta: vale onde nenhuma laje certa o cobre, e uma pendência diz quais são esses pisos. O "não" do modelo vale como quem não diz, porque o Revit exporta assim todo piso de arquitetura. A vaga vem da ARQ. [usuario]
- **Categorias:** vigas, pilares estruturais e arquitetônicos, paredes, pisos, forros, portas, janelas e escadas. Parede cortina conta como janela, nunca como apoio. A laje de fundação conta como laje, e a sapata e o bloco não são lidos. Viga, pilar estrutural e rampa numa fonte ARQ, e telhado, borda de laje e massa numa EST, não são lidos, e a fonte ganha um aviso. [chamada do Claude] Modelo genérico da EST é classificado pelo tipo IFC; sem tipo legível, vira obstáculo e gera pendência. Vaga é o elemento da categoria de estacionamento ou, em vínculo IFC, o modelo genérico com a palavra "vaga" inteira no nome da família. O menor retângulo em volta dela tem 800 mm ou mais no lado menor, o que deixa de fora a placa de sinalização, e a base está a até 500 mm do nível, com qualquer altura. Cada vaga vira uma área sem shaft: o menor retângulo que envolve todas as partes dela, alinhado aos lados e recuado 20 mm. O shaft pode entrar até 20 mm na borda da vaga, qualquer que seja o tamanho dele. [usuario]
- **Fase:** a da planta em que a sessão abriu, também na inserção e com outra vista à frente, com a regra de `VigasDaPrevia`. **Opção de projeto:** modelo principal e opções primárias; elemento de opção secundária fica fora, com aviso. O trecho comum fica em `LeituraDeVinculos`; o One Click continua com o mesmo resultado.
- **Níveis:** o analisado é o da vista. Os de cima e de baixo são os níveis de pavimento vizinhos. Nível de pavimento tem 10 m² ou mais de piso ou laje, com o topo a até 500 mm dele. A área é a do retângulo que envolve cada piso, sem descontar recorte nem furo. De dois níveis a menos de 1,5 m um do outro, fica o de mais área. O da vista conta sempre e tira os que estão a menos de 1,5 m dele. A janela mostra os três e deixa trocar por outro nível do projeto. [chamada do Claude]
- **Geometria:** cada elemento vira um ou mais prismas: contorno com furos em planta, fundo e topo. Cada face virada para baixo dá um. A face inclinada mantém o contorno e os furos reais, com o fundo na cota mais baixa dela; a face curva e a malha usam a envoltória em planta. As duas geram aviso. A envoltória de uma laje em L cobriria o recorte e aprovaria um shaft fora dela. Elemento ilegível gera pendência com id e fonte. [chamada do Claude]

### Alturas

As medidas valem por região, porque a laje e o forro mudam dentro do pavimento.

| Medida | Leitura | Se faltar |
|---|---|---|
| Piso acabado | Topo do piso da ARQ; sob parede, o mais próximo até 30 cm | Cota do nível, com aviso |
| Fundo da laje | Face inferior da laje da EST acima | Em abertura, a laje mais próxima até 1 m; depois disso, o tubo só passa se o usuário informar a altura do piso acabado até a laje |
| Altura sob viga | Fundo da viga − piso acabado | Não se aplica |
| Forro | Faces do forro modelado; fora dele, o mais próximo até 30 cm. Com o pé-direito informado, o mais próximo só vale sob parede ou pilar | Usuário informa o pé-direito |
| Entreforro | Fundo da laje − topo do forro | Calculado com o informado |
| Pé-direito | Fundo do forro − piso acabado | Usuário informa |

- Cada valor aparece como **lido** ou **informado**. Se variar, a janela mostra mínimo e máximo de uma amostra a cada 50 cm; o cálculo usa o valor de cada ponto.
- O valor informado preenche só os pontos sem leitura. A opção "Usar em todo o pavimento" troca também os lidos, para corrigir um modelo errado. Há uma para o pé-direito e outra para a altura até a laje, e cada uma troca só a leitura da sua altura.
- Se faltar forro sob a laje em qualquer parte do pavimento (abertura e viga fora de laje não contam, porque elevador, escada e viga aparente não têm forro), a janela mostra a altura livre até a laje e só libera **Analisar** com o pé-direito informado. O topo do forro passa a ser piso + pé-direito + 5 cm de espessura e fixação. O informado vale em todo o ambiente sem forro, mesmo ao lado de um forro lido, e o tubo que alcança a borda do lido conta com o mais alto dos dois. [chamada do Claude]
- Sem nenhuma laje lida no teto, a análise pede a altura do piso acabado até a laje, e todos os resultados ficam "não conferido". O contorno do prédio passa a vir dos pisos e forros da ARQ, para a rota não sair dele. Sem laje, piso nem forro lidos, não há contorno, e a análise não roda. [chamada do Claude]
- O pavimento de baixo usa as mesmas regras quando há destino.

## Cálculo

Tudo no Core, em milímetros, sem Revit.

### Tamanho do shaft

Sugestão editável, com os tubos em fila: largura = soma dos diâmetros externos + 50 mm entre tubos e nas pontas; profundidade = maior diâmetro externo + 100 mm. Vale o DN do desvio (abaixo), porque a descida não pode ser menor que ele. A largura acompanha a face. Tamanho em que os tubos não cabem é recusado. Prumada de ventilação só ocupa espaço no shaft: não tem rota, não soma comprimento e não descarta locais. A janela avisa que ela não foi traçada. [chamada do Claude]

### Candidatos

1. Tomar cada face vertical de parede ou pilar do pavimento analisado com comprimento para o shaft. O apoio vai do piso ao teto: mureta e pilar que nasce numa viga não contam. Sem nenhuma face assim, a análise avisa, com a maior face e a largura pedida: "A maior face de pilar ou parede tem 300 mm, e o shaft pede 370 mm: diminua a largura do shaft ou use Meu ponto." Quando nem os tubos encostados cabem nela, diminuir não resolve, e o aviso diz: "só os tubos encostados já pedem 330 mm. Use Meu ponto ou analise menos prumadas por shaft." Sem nenhum apoio lido, ele manda conferir os vínculos e o papel de cada um. [chamada do Claude] Parede leve de até 60 mm não gera sugestão, porque costuma ser o fechamento de um shaft. A espessura é a largura dela na perpendicular ao lado mais longo; parede em L ou em U conta como grossa. [usuario]
2. Encostar o retângulo na face: nas duas pontas, rente a cada obstáculo que corta a frente dela (parede, pilar, área sem shaft, frente de porta, viga do piso, estrutura de baixo), rente à borda de um furo da área e a cada 250 mm entre eles. Assim, no canto entre duas paredes o shaft fica encostado nas duas, e todo vão em que ele cabe tem um local. Cada face é a de um elemento: em parede partida em pedaços mais curtos que o shaft, use Meu ponto. [chamada do Claude]
3. Descartar com o primeiro motivo que valer:
   - fora do contorno externo da laje do pavimento ou da laje do teto, como do lado de fora da fachada (dentro de uma abertura vale; na da laje do pavimento, que o shaft atravessa, com o aviso "abertura existente"); viga entre painéis de laje e a faixa de menos de 5 cm junto à borda de cada painel contam como dentro;
   - em área sem shaft, ou sobre escada modelada, do pavimento ou do de baixo;
   - sobre parede, pilar ou shaft "Aprovado". A parede leve de até 60 mm não reprova: o local recebe o aviso "Sobre parede fina: " com a referência dela; [usuario]
   - na frente de porta ou janela, até 600 mm da face;
   - sobre viga da laje do pavimento, que impediria a descida;
   - sobre pilar ou parede estrutural do pavimento de baixo (parede leve de baixo só gera aviso). Viga do piso e estrutura de baixo podem avançar sob o shaft até os tubos, em fila e centrados, guardarem os 30 mm de folga. A conta é uma na largura e outra na profundidade. São 20 mm no tamanho sugerido, em que os tubos ficam a 50 mm da borda; mais num shaft maior e menos num mais justo. O texto da viga do piso, da estrutura de baixo e da viga no meio do pavimento manda mudar o shaft de lugar. Encostado num apoio, ele manda também aumentar a profundidade para o valor que a análise conferiu, até 800 mm a mais, e só quando algum resolve: os tubos vão para a frente da peça que está junto à face. Mais largura não resolve. [chamada do Claude] Sem destino, o local sem pilar nem parede embaixo, a até 100 mm da borda do shaft, só recebe aviso, porque a prumada desceria solta; [usuario]
   - sem rota;
   - sem queda suficiente.
4. Percorrer os locais na ordem da lista e manter um por face, sem que um se sobreponha a outro. No canto de duas paredes, uma fica com ele, e a outra, com o próximo lugar livre. O local achado no lugar de um Meu ponto não repete a linha dele. A lista mostra até 20. [usuario]
5. Local que coincide com shaft "Sugerido" continua na lista, marcado "já inserido: SH-01", e não pode ser inserido de novo. O que só sobrepõe um sugerido recebe aviso e pode ser inserido. Os dois entram mesmo que a face já tenha um local, e não tiram dela o próximo lugar livre. O marcado entra antes dos outros: o vizinho que só sobrepõe o shaft não tira a linha dele. Shaft "Descartado" é ignorado.

**Meu ponto** encosta na face mais próxima até 300 mm da borda do shaft; além da ponta da face, os 300 mm contam do clique. Se ali ele bater em outra parede, pilar ou shaft aprovado, vai para o lugar livre mais próximo, rente ao obstáculo ou na face seguinte ao alcance, sem atravessar parede: clicar perto de um canto põe o shaft no canto. [chamada do Claude] Encosta também na parede fina, que não o desloca. Tenta antes os lugares que cobrem o clique, para não ir ao outro lado dela, e pula os que caem em área sem shaft; se todos caem, fica no mais próximo sem obstáculo, com o motivo. [usuario] Mais longe, fica onde foi clicado, paralelo à face mais próxima, com o aviso "Solto no ambiente: pede aval da ARQ". Ele passa pelas mesmas verificações e, se reprovado, continua na lista com o motivo.

### Rota

- Grade de 100 mm com passos retos e a 45°, portada do roteador do estudo. Entre caminhos iguais, vale o de menos curvas, e a quina sai em duas curvas de 45° quando a folga deixa. Ainda assim, o menor caminho não garante o menor número de curvas; a rota é estudo, não traçado executivo. Ela termina numa célula livre dentro do shaft ou, se ele for estreito e nenhuma couber, a até 100 mm dele. [chamada do Claude]
- Pilar, parede estrutural, área sem tubo e escada modelada bloqueiam. Parede da ARQ no entreforro não bloqueia, mas é contada como travessia.
- A rota fica sob o edifício: dentro do contorno externo da laje do teto, com a mesma tolerância entre painéis, e a até 100 m das prumadas. [chamada do Claude]
- Área sem shaft e sem tubo vale nos dois trechos, porque escada e elevador atravessam pavimentos. Área sem shaft vale só no pavimento analisado. A vaga vale no analisado e, sem destino, também no de baixo, por onde a prumada continua descendo; com destino, o tubo corre no teto de baixo, e a vaga de lá não atrapalha. [usuario]
- **Prumada em célula bloqueada**, por estar junto a pilar ou parede: a rota começa na célula livre mais próxima, até 500 mm, com aviso. Vale a mais próxima a que o tubo chega sem atravessar nada, e os 500 mm contam pelo caminho (24/12/2026, a pedido dele na auditoria). O aviso sai quando, onde a prumada está, falta ao tubo a folga de 30 mm de algo que não deixa altura sobre o forro (pilar, parede estrutural, escada, área sem tubo, viga ou laje baixa demais), e não quando só o centro da célula é bloqueado (decisão da auditoria, a confirmar). Ele diz depois de quantos milímetros de rota a folga vale (com mais de uma partida, vale a mais distante) e manda afastar a prumada do obstáculo ou conferir o começo da rota no lançamento. Se não houver célula assim, nem com o forro 300 mm mais baixo, a análise para antes das rotas e nomeia todas as prumadas presas. [usuario] Ela também para quando nenhum destino tem espaço livre para o tubo.
- **Da prumada à primeira célula**, o tubo guarda de cada obstáculo os 30 mm de folga ou, do que já está mais perto da prumada, a distância que ela tem: ele segue ao lado ou se afasta, e nunca chega mais perto. De dentro de um obstáculo, sai uma vez só, ou por baixo quando sobra altura. Num nicho, pode virar uma vez. A regra é a mesma para tudo o que bloqueia ou limita a altura. (24/12/2026, a pedido dele na auditoria) Esse trecho também fica sob o edifício, salvo quando a prumada já está fora da laje. A rota parte da célula mais próxima. Parte também de outra, dentro dos mesmos 500 mm, quando a grade não leva das já escolhidas a ela tão bem quanto a saída direta e com até 200 mm a mais: há uma parede, uma viga ou um forro alto no caminho. Se falta à prumada a folga de 30 mm, entra no lugar dessa outra a mais próxima de onde a grade leva até ela. [chamada do Claude]
- Todo obstáculo cresce o raio externo do tubo mais 30 mm de folga. A conta vale para o tubo inteiro, e não só no centro das células: também entre dois centros e da última célula ao lugar do tubo no shaft ou à borda do destino. (24/12/2026, a pedido dele na auditoria)
- **Chegada ao shaft:** os tubos descem em fila, centrados, e a ordem só se decide no lançamento. A célula só serve quando o tubo alcança com folga todos os lugares que pode ter na fila, e a viga ou a laje mais baixa sobre eles limita a altura já nessa célula, onde o forro ainda conta. No shaft mais justo, a folga até a escada e a área sem tubo é a distância do tubo à borda, menor que 30 mm. [chamada do Claude]
- A viga limita a altura do tubo. Ela só bloqueia quando não sobra altura entre o fundo dela e o forro. Pilar, parede estrutural ou elemento não classificado que não desce até o forro segue a mesma regra e entra na contagem de vigas. [chamada do Claude]
- Na partida, a viga, a laje mais baixa e o que não desce até o forro só limitam o eixo quando encostam no tubo da prumada ou quando ele não se afasta delas, porque a prumada já desce ao lado. [chamada do Claude]
- Trecho 1: uma rota de cada prumada ao shaft. Trecho 2: uma rota do shaft ao destino, com o maior DN e a maior declividade do grupo. Se as prumadas são de redes diferentes, segue um tubo por rede: o comprimento do trecho 2 conta uma vez por rede, com a rota e a sobra de um tubo só, e a análise pede para conferir se eles cabem lado a lado no entreforro. [usuario] Com mais de uma prumada com rota, ela avisa que cada rota é calculada sozinha e diz quantos milímetros os tubos pedem lado a lado: os diâmetros externos e 30 mm entre eles e nas pontas. [chamada do Claude]
- Para não ficar preso ao caminho curto e apertado, a busca guarda em cada ponto mais de uma chegada: a mais curta e as mais longas que ganham mais de 10 mm de altura, de sobra ou de quanto o tubo ainda pode baixar. Vale a rota viável mais curta; entre rotas com até 20 cm de diferença, que a grade não distingue, vale a de maior sobra, em degraus de 10 mm, e, no mesmo degrau, a que termina mais perto do centro do shaft. A grade e o ganho mínimo não esgotam todas as combinações: em prédios sorteados, 7 de cada 10.000 pares de prumada e shaft saem sem queda com rota na própria grade, de até 13,2 mm de sobra. Por isso, o descarte diz "nenhuma rota com queda encontrada". [chamada do Claude]

### Queda

- **DN do desvio:** no mínimo 100 para esgoto, gordura e serviço. [NBR 8160, 5.1.3.2 b e Tabela 7]
- **Declividade:** `DeclividadeRamal.MinimoUsual`, editável para cima, até 5%, o máximo da norma para subcoletor e coletor. [NBR 8160, 4.2.5.2] Ao desvio da prumada a norma não dá um máximo: ele usa o mesmo. [chamada do Claude]
- **Eixo na partida:** fundo da laje − (raio externo + 80 mm para a curva), ou mais baixo, se o caminho até a primeira célula pede: a laje rebaixada ou a viga que encosta no tubo já o limita ali. Os 80 mm são editáveis; abaixo de 30, valem os 30 mm de folga da laje. O trecho 2 parte da laje do pavimento analisado com a mesma regra: vale a laje mais baixa sobre a fila de tubos, e a queda até a primeira célula já conta. [chamada do Claude]
- **Eixo mais baixo permitido:** topo do forro + raio externo + 30 mm.
- **Perfil:** o eixo desce com a declividade e nunca volta a subir. Sob laje ou viga, fica no máximo em fundo do elemento − raio externo − 30 mm: o tubo já chega a essa altura um passo antes de entrar na folga do elemento, e só desce do forro mais alto um passo depois de sair de cima dele.
- **Sobra de queda:** menor distância, ao longo do tubo inteiro, entre o eixo e o eixo mais baixo permitido. Da última célula em diante, dentro do shaft, não há forro, e a queda dali não tira sobra. De 0 a 20 mm, o local recebe aviso. [chamada do Claude]
- **Rebaixo do forro:** a prumada que não chega a um local com o forro de hoje é traçada de novo até ele, com o forro do pavimento analisado, lido ou informado, 300 mm mais baixo. Entre as rotas que chegam, cada metro a mais tem de poupar 20 mm do forro: vale a de maior sobra menos 20 mm por metro de rota, em degraus de 10 mm, e, no empate, a mais curta. Em 500 prédios sorteados, 30 rotas ficam mais de 3 m mais longas que a mais curta, a pior 7,1 m, para pedir 208,6 mm a menos. [chamada do Claude] O local fica na lista com a sobra negativa, que é quanto falta, e com o aviso "O forro teria de baixar 136 mm.", arredondado para cima ao milímetro. Ele pode ser inserido. Se nem assim chega, o local é descartado. Quem já tem rota fica com ela. O forro do pavimento de baixo não baixa: sem queda até o destino, o local é descartado. [usuario]
- **Entreforro de baixo:** quando a saída do tubo não cabe no maior entreforro do pavimento de baixo, a análise avisa quanto falta e manda baixar o forro de lá ou tirar o destino. [chamada do Claude]

Exemplo que vira teste, com DN 100 (externo 110), laje a 3,000 m, topo do forro a 2,550 m e 1%:

| Caso | Eixo no fim | Mínimo | Sobra |
|---|---|---|---|
| Rota de 8 m sem viga | 2,865 − 0,080 = 2,785 | 2,635 | 150 mm |
| Viga com fundo a 2,800 no metro 3 | 2,715 − 0,050 = 2,665 | 2,635 | 30 mm |

### Ordem da lista

Primeiro vêm os locais viáveis com o forro de hoje; depois, na mesma ordem, os que pedem rebaixo. [usuario]

Comprimento total (soma do trecho 1 de cada prumada + trecho 2, uma vez por rede) em faixas fixas de 0,5 m: 0–0,5; 0,5–1,0; e assim por diante. Na mesma faixa, vence a maior sobra; depois, o menor comprimento e a posição (x, y). Não há nota composta: o usuário vê comprimento, vigas, travessias e sobra, e pode ordenar por qualquer coluna. [chamada do Claude]

### Pendências

Vínculo descarregado, elemento ilegível, nenhuma fonte com papel EST, nenhuma laje, nenhuma viga ou nenhuma arquitetura lida não impede a análise, mas todos os resultados ficam **"não conferido"**, com o motivo. A marca acompanha a família inserida. Prédio de laje plana não tem viga, e a análise não sabe a diferença: quem responde é o usuário. Também ficam "não conferido": piso contado como laje por falta de outra no lugar; forro sem laje lida em cima; e elemento num conjunto de trabalho fechado. Sem pavimento de baixo, a análise só avisa que a descida não foi conferida. A arquitetura falta quando não há parede leve, porta, janela nem forro lido no pavimento analisado: "Nenhuma parede, porta nem forro da arquitetura foi lido: os locais e as rotas não foram conferidos contra eles. Se o prédio tem arquitetura, confira o vínculo dela." [chamada do Claude]

## Família `Shaft_Sugerido_TrichesMEP`

- O nome não tem espaço porque o empacotador recusa espaço em nome de arquivo, e o Revit usa o nome do arquivo.
- Nome próprio, porque o TrichesMEP reconhece as famílias de furação pelo nome. Com a mesma família, a sugestão viraria furo manual, e os tubos que ela cobre ficariam sem furo automático.
- Modelo genérico, sem hospedeiro. Volume retangular translúcido verde (RGB 0, 150, 70), com contorno e diagonais em planta. Vai do piso acabado ao fundo da laje.
- Parâmetros de instância compartilhados, com GUID próprio. No Revit, os nomes levam o sufixo `(Shaft)`, como `(Furo)` e `(Laje)` nas famílias de furação: sem ele, repetiriam nomes de outras famílias com outro GUID. [chamada do Claude]

| Parâmetro | Conteúdo |
|---|---|
| Largura, Profundidade, Altura | Medidas do shaft |
| Código | `SH-01`, próximo número livre no projeto |
| Prumadas atendidas | Redes, DNs e ids |
| Comprimento da rota | Total; é um comprimento, na unidade do projeto |
| Vigas no caminho | Quantidade e ids |
| Sobra de queda | Em milímetros inteiros, para baixo; é um comprimento, na unidade do projeto. Negativa quando o forro teria de baixar |
| Situação | Sugerido, Aprovado ou Descartado |
| Observações | Avisos e pendências da análise |

- De tipo: Autor, Versão e o material. O volume e as linhas da planta ficam na subcategoria `Shaft sugerido`, para ter cor própria e desligar à parte. A família carregada nunca é substituída; por isso, a versão nasce nela. [chamada do Claude]
- Construída e verificada com a skill `revit-families`.
- Carregada da pasta da versão só quando falta no projeto. Família já carregada nunca é substituída, como em `FamiliasFuracao` do TrichesMEP.
- **Inserir marcados** usa um `TransactionGroup` com carga e inserção: um Ctrl+Z desfaz tudo. Se uma inserção falhar, nada fica.
- Nova análise nunca altera instância existente. O usuário muda a Situação nas propriedades.

## Arquitetura

O Core recebe um retrato do pavimento e devolve o resultado. O add-in lê, mostra e grava.

| Camada | Peça | Responsabilidade |
|---|---|---|
| `Core/Shafts` | `RegiaoEmPlanta`, `Prisma`, `PavimentoLido` | Retrato imutável do modelo |
| | `AlturasDoPavimento` | Alturas por ponto, com origem lida ou informada |
| | `GeradorDeCandidatos` | Retângulos nas faces e motivos de descarte |
| | `GradeDeRotas`, `BuscaDeRotas` | Obstáculos e menor caminho |
| | `PerfilDaRota` | Eixo, vigas e sobra de queda |
| | `AnaliseDeShafts` | Junta as etapas, ordena e reúne pendências |
| | `RegrasDaLeitura`, `ContornosEmPlanta` | O que cada elemento é, o que o papel lê dele, a vaga e o vão na parede |
| | `PrumadasDaSelecao` | Tubos escolhidos → prumadas |
| | `EstadoDeShafts`, `TextoDeShafts` | O que fica ligado em cada fase; textos da janela e da família |
| `Revit` | `LeituraDeVinculos` | Projeto e vínculos com posição e fase, também para o One Click |
| `Revit/Shafts` | `FontesDoModelo` | Nome curto e papel sugerido de cada fonte |
| | `ColetorDoPavimento` | Modelo e vínculos → `PavimentoLido` |
| | `SessaoShafts` | Janela, seleções e `ExternalEvent` |
| | `PreviaShafts` | Desenho sobre a planta, derivado de `ServidorDaPrevia` |
| | `InsercaoDeShafts` | Carga e criação da família |
| `Janelas` | `JanelaShafts` | WPF em código, como as outras janelas de sessão |
| `Comandos` | `AnalisarShafts` | Comando fino |

- A coleta roda na thread do Revit; o cálculo roda fora dela, sobre o retrato, com progresso e cancelamento.
- Se o modelo mudar depois da análise, exceto pelas inserções da própria ferramenta, a janela avisa que o resultado está desatualizado e pede nova análise antes de inserir. Do vínculo recarregado ou descarregado o Revit não avisa: **Inserir marcados** compara as fontes com as da análise e, se mudaram, recusa e pede nova análise.
- Abrir outro comando do Hidro ou fechar o documento encerra a sessão. Os comandos que já encerram as sessões atuais passam a encerrar esta; o de Estudos Preliminares, que hoje não encerra nenhuma, ganha a chamada.

### Código limpo [usuario]

- Uma responsabilidade por classe e nomes que dizem a unidade (`ComprimentoMm`, `SobraMm`).
- Tipos do Core imutáveis; nenhum estado estático gravável.
- Cada constante desta especificação aparece uma vez, com nome.
- Reusar `Medida`, `Ponto`, `DeclividadeRamal`, `Dialogos` e `ServidorDaPrevia` antes de criar equivalentes.
- Sem opção, interface ou camada para uso futuro.
- Limite do repositório: 140 linhas e 25 decisões por método, sem linha nova em `limites.tsv`.

## Faixa, pacote e instalação

- Botão grande **Analisar Shafts**, id `AnalisarShafts`, no painel Estudos Preliminares, depois de Estudos. Ícone próprio `analisar-shafts`; a arte está **[pendente]** e a release espera por ela.
- Mudam juntos: `faixa.json`, `faixa-padrao.json`, `Proxies.cs`, `FaixaDefTests` e a sequência de ids do `tools/empacotar.ps1`.
- O pacote ganha a pasta `familias/`, conferida por SHA-256. `empacotar.ps1` e `instalar.ps1` recusam `.rfa` hoje e mudam juntos, só para essa pasta. O `.gitignore` recusa `.rfa` e ganha exceção só para `src/TrichesMEP.Hidro/familias/Shaft_Sugerido_TrichesMEP.rfa`, pelo nome exato.
- O proxy novo exige instalar com o Revit fechado e `-AtualizarLoader`.
- Atualizar README, CHANGELOG, `docs/HOMOLOGACAO.md` e um guia curto da ferramenta.

## Testes e aceite

**Core, no CI**, com um prédio fictício:

- os dois casos de queda da tabela;
- cada motivo de descarte;
- desvio por rota mais longa quando a viga curta não deixa altura;
- lajes e forros de alturas diferentes na mesma rota;
- medida lida, informada e ausente;
- ponto solto, ponto reprovado e empate na ordem;
- pendência que marca todos os resultados como não conferidos;
- prumada em célula bloqueada, abertura na laje e forro só em parte do pavimento;
- nenhuma estrutura lida;
- mesma entrada, mesmo resultado.

**Estudo de referência, só local:** o roteador, os scripts e a leitura estrutural estão em `.local/shafts/` do worktree `TrichesMEP-Hidro-shafts`, fora do git, e o teste é pulado quando ela não existe. Aceite: os shafts mantidos no estudo não são descartados por viga e o arranjo com altura insuficiente é reprovado, com as alturas informadas.

**Desempenho:** pavimento de 30 × 30 m, 12 prumadas e 6 alturas de viga em até 10 s de cálculo, com a janela respondendo.

**Revit:** roteiro em `docs/HOMOLOGACAO.md`, só em cópia descartável e com autorização por ensaio. Cobre vínculo RVT e IFC, vínculo descarregado, projeto sem forro, inserção, Ctrl+Z e nova análise. Conferir também que o comando Laje do TrichesMEP ignora a família.

O repositório é público: código, testes e documentos não citam cliente nem projeto.

## Limites conhecidos

- Laje intermediária, como a de mezanino, não é lida como laje do teto nem do piso. O local em que ela entra recebe o aviso "Laje no meio do pavimento", com a referência dela. No pavimento de baixo, sem destino, ela não é conferida.
- Numa fonte ARQ, o piso e a parede contam como acabamento e como parede leve, mesmo que o modelo os diga estruturais.
- Em "ARQ e EST", o piso que o modelo não diz estrutural é lido como acabamento quando 90% dele, ou mais, fica sobre lajes certas, e menos da metade fica sobre uma abertura. Senão, é laje suposta. A medida é em pontos a cada 100 mm, com 50 mm de tolerância na borda da laje. Por isso o piso pode passar da borda em até 10% da largura dele mais 150 mm sem contar como laje, e o limite exato muda com a posição do modelo. A tampa de uma abertura de 1 m, com mais de 20 a 25 cm de apoio de cada lado, é lida como acabamento. O contrapiso inclinado que passa de 70 mm entre o ponto mais baixo e o mais alto pode virar laje suposta.
- Prédio sem viga nunca sai conferido, porque a leitura não sabe se a viga faltou.
- A frente da porta também vale do outro lado de uma parede vizinha, e a folga até a estrutura de baixo é uma conta na largura e outra na profundidade. As duas descartam locais a mais, do lado seguro.
- A sobra não conta os 50 mm de folga sob o tubo que a montagem costuma pedir.
- Passagem sem porta não é lida: uma sugestão pode estreitá-la. Modelo genérico fora da EST também não; em "ARQ e EST", a fonte ganha um aviso. O forro que o IFC traz como revestimento genérico fica de fora, e a janela pede o pé-direito.
- Com o pé-direito informado, a fresta sem forro e sem parede modelada entre dois forros lidos conta com o informado. Quando ele é o mais alto, a sobra sai menor do que é, do lado seguro. Se há parede ou pilar em cima, a conta só olha nos centros das células: a quina de parede que o tubo corta entre dois centros não puxa o forro lido do outro lado dela.
- Porta sem sólido e vaga sem sólido entram pela caixa do elemento. Giradas, saem maiores do que são.
- Porta de batente com até 50 mm, entre bonecas mais curtas que a espessura da parede e junto a um canto quadrado mais grosso, sai com o vão da guarnição, para mais. Janela de quadro com menos de 40 mm, e porta de batente com menos de 40 mm, só com montantes e de folha aberta, podem sair com o vão em outra parede.
- Escada antiga, por croqui, ou que o IFC traz num volume só entra com o poço dentro.
- Parede e pilar curvos só dão local na lista quando a corda da leitura comporta o shaft. Nos outros, use Meu ponto, que encosta neles.
- Pilar, parede e laje curvos entram na conta com cordas de até 5 mm de flecha: a folga até a curva pode ser de 25 mm, e não de 30. Com 1 mm de flecha, o cálculo fica 12% mais lento numa fachada em arco, e a lista pode perder os locais da parede curva.
- Abertura da laje a menos de 5 cm de outra laje ou de viga conta como laje: o shaft que passa até 5 cm da borda dessa laje ou viga, por cima da abertura, sai sem o aviso de abertura.
- Quando o limite da faixa de 5 cm corre por dentro do shaft (vão de quase 10 cm entre painéis, ou borda de laje a 5 cm da borda do shaft), conferir um local de 0,53 × 0,21 m custa perto de 0,3 ms por ponto do contorno da laje: 65 ms com 200 pontos, 0,8 s com 2000. Com 1 m de largura, o dobro.
- Pelo recuo de contato (encostar não é sobrepor), o tubo pode ficar até 1 mm mais perto da estrutura que os 30 mm de folga. Nessa faixa, a nota do shaft justo aparece e o local encostado ainda é aprovado.
- Sem laje lida, a rota pode passar até 300 mm fora do piso. Numa grade muito grande, o cálculo só cancela entre etapas.
- A sobra pode variar centímetros entre rotas que a grade não distingue.
- Dentro de um passo da grade, a conta não segue a queda do tubo. A folga de 30 mm fica inteira e a sobra mostrada nunca passa da exata; onde o teto baixa ou o forro sobe, ela fica até a queda de um passo abaixo, de cada lado: 1,41 mm para cada 1%, e 2,83 quando os dois ocorrem na mesma rota.
- A busca não guarda a chegada mais longa que ganha até 10 mm de altura, de sobra e de quanto o tubo ainda pode baixar. Em 98.775 pares de prumada e shaft de 3.000 prédios sorteados, 7 de cada 10.000 saem sem queda com rota na própria grade: a maior sobra perdida é de 13,2 mm. Em outros 13 de cada 10.000, a rota sai mais de 200 mm mais longa que a menor da grade, no pior caso 6,1 m. Um ganho mínimo menor custa tempo e quase não acha rota nova. Na saída da prumada vale a mesma tolerância, mais os 200 mm que a grade não distingue: com três de cada quatro prumadas junto de um obstáculo, outros 33 de cada 10.000 saem sem queda por isso, e a maior sobra perdida é de 7,8 mm.
- A busca pode não ver passagem de menos de 27 cm (32 no DN 150): são o tubo, a folga dos dois lados e uma célula da grade. O descarte por falta de rota diz o número.
- Num canto reentrante do prédio, girado em relação à grade, o eixo de um passo reto pode passar até 85 mm fora da laje, e não só os 50 mm da faixa (medido: até 77 mm, em 12 de 116 mil rotas). Já era assim antes.
- A rota não passa por cima de pilar, parede estrutural ou elemento não classificado que sobe além do forro e para antes da laje, mesmo quando sobra altura: ela vai por baixo dele ou dá a volta.
- Os passos na face partem do início dela. Alas espelhadas recebem locais deslocados de até 125 mm.
- A ordem da lista é mais fina que o ruído da grade. Um deslocamento do prédio de poucos centímetros pode trocar o primeiro lugar por outro parecido.
- A rota ainda pode virar 90 graus onde a folga ou a altura não deixam a diagonal; a norma pede duas curvas de 45.
- A rota não garante a montagem. As curvas, as conexões e as descidas curtas não são conferidas, e duas viradas podem ficar perto demais para as peças. O perfil é o mais alto possível: o tubo pode correr mais baixo dentro da sobra. Cada rota é calculada sozinha, e duas podem passar pelo mesmo lugar.
- O comprimento não inclui ventilação do desvio, inspeção nem o dimensionamento do tubo. Também não inclui o pedaço do centro da última célula ao lugar do tubo no shaft: nos três estudos reais, 112 mm na mediana e 1.015 mm no pior caso. Somar esse pedaço é decisão do dono, em aberto.

## Fica para depois

Ler ambientes da ARQ, sugerir vários shafts juntos, encadear pavimentos, conferir outras redes, redes pluviais e levar um shaft aprovado à furação.

## A cargo de quem implementa

Estruturas internas da grade, forma de cancelar o cálculo, disposição fina da janela, textos de aviso e divisão em PRs.
