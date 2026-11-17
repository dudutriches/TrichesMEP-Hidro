# Ligação de caixa sifonada e ralo a uma tubulação — desenho

Rascunho de 14/11/2026, atualizado em 17/11/2026 com as respostas do usuário sobre a rotação da junção, a ordem dos ajustes, o aviso de profundidade da caixa e o ângulo das peças; branch `feat/tracado-robustez`, para aprovação do usuário. Complementa o [traçado interativo](2026-11-13-tracado-interativo-design.md) e o [traçado contínuo](2026-11-14-tracado-continuo-design.md). Três leituras conferiram o rascunho em 14/11/2026, sem abrir o Revit: a de quem vai construir, a da norma e a da API do Revit. O que elas resolveram já está no texto. As decisões que tomei sem o usuário estão marcadas "(escolha minha)". As perguntas 1 e 3 foram respondidas. Nas perguntas 2 e 4 o texto segue a minha proposta até o usuário confirmar ou derrubar: ver [Perguntas ao usuário](#perguntas-ao-usuário).

## Pedido

O usuário quer que o Traçar Ramal ligue a saída de uma caixa sifonada ou de um ralo a uma tubulação existente, com ensaios desse tipo. O caso que ele descreve: ligar a saída DN 50 da caixa ao tubo DN 100 que sai da bacia. Hoje isso é trabalho braçal, porque o ramal a 2% muitas vezes não chega na cota do tubo de 100. Ele pede uma "conexão inteligente", que pode "subir ou abaixar o prolongador da caixa sifonada" para atender e, quando só isso não basta, combina com "uma leve rotação" da junção: "uma analise combinada". Em 17/11/2026 ele explicou a rotação: quando o ramal não fecha na declividade mínima adotada, a junção inclina um pouco e o ramal entra com declividade um pouco maior que a mínima, nunca acima de 5%. E escolheu a ordem dos ajustes: a declividade muda antes da caixa. No mesmo dia pediu mais duas coisas: um aviso quando a caixa sifonada fica com mais de 50 cm de profundidade, e que nenhuma conexão criada venha com ângulo que não existe na peça, como um joelho de 45° com mais ou menos que 45° no parâmetro de ângulo da família. Ele também pediu ensaios em projetos com outros tipos de tubulação, a começar pelo esgoto de um projeto real (cópias próprias `esgoto-a` e `drenagem-a`).

Hoje o traçado só parte da ponta livre de um tubo e só liga à ponta livre de outro tubo, por luva, com o mesmo DN. Ligar a caixa ao tubo da bacia exige cortar o tubo, pôr a junção, girá-la e acertar as cotas à mão.

## Objetivos

1. A origem também pode ser a saída livre de uma caixa sifonada ou de um ralo sifonado: o conector de esgoto sanitário com sentido de saída, redondo e horizontal.
2. O destino também pode ser o meio de um tubo de esgoto sanitário existente, reto e horizontal. O traçado corta o tubo e põe uma junção 45° a favor do escoamento, com redução quando o DN do ramal é menor.
3. **Etapa 1:** com a declividade pedida e sem mexer na peça, a prévia diz se o ramal fecha na junção e, se não fecha, quantos milímetros faltam ou sobram.
4. **Etapa 2:** quando a Etapa 1 não fecha, a busca segue a ordem que o usuário escolheu. Primeiro muda a declividade do ramal, até 5%, com o giro que essa declividade pede na junção. Quando só isso não basta, sobe ou desce a saída da peça, com a grelha parada. A prévia explica cada ajuste.
5. Um só passo de Desfazer para tudo: ajuste da peça, tubos, curvas, corte do tubo, junção e redução.
6. Testes offline do cálculo e ensaios nativos em cópias QA próprias.
7. Toda conexão criada que tem ângulo sai com o ângulo nominal da peça (nesta entrega, 45° exatos no joelho e na junção), e a caixa que termina com mais de 50 cm de profundidade gera um aviso.

## Não objetivos

- Ligar a origem à entrada livre de uma caixa sifonada (ralo seco na caixa, por exemplo). O destino seria o conector de uma peça, e não um tubo.
- Ligar a peça à ponta livre de um tubo. Com origem em peça, o destino é sempre o meio de um tubo (escolha minha: a ponta livre pediria outra regra de fechamento e outra conferência da inspeção da curva da bacia).
- Junção em tubo vertical (tubo de queda).
- Mover a junção ao longo do tubo por conta própria: ela fica onde o usuário aponta.
- Trecho vertical ou íngreme para absorver queda que sobra.
- Pedir a próxima origem depois de ligar. O traçado contínuo deixou esse item para este pedido, e ele fica para depois (escolha minha). Os dois caminhos possíveis, postar de novo o comando do botão ou pedir a origem dentro do ExternalEvent, ainda não têm mecanismo seguro nem prova no harness. Depois de ligar, a sessão encerra, como hoje.
- Conferir ventilação, distância à inspeção, zonas de sobrepressão, rede enterrada, UHC do ramal e colisão com a laje. O traçado não confere nada disso, e o Diagnóstico de Rede e as outras revisões do plugin também não. Ligar a caixa no ramal da bacia tira a dispensa de ventilação do item 4.3.18 da NBR 8160, e o cartão não avisa disso, como o traçado de hoje não avisa (escolha minha).
- Mudar o Diagnóstico de Rede para atravessar a junção nova.
- Ralo no pluvial. Esta entrega é só de esgoto sanitário (escolha minha).

## Antiobjetivos (falham mesmo que funcione)

- A grelha sair do piso quando a peça sobe ou desce.
- Ramal ligado a uma entrada da caixa, acima do fecho hídrico (NBR 8160, 4.2.2.1).
- Caixa ou ralo ligado a tubo de outro sistema: pluvial, ventilação ou gordura (NBR 8160, 4.1.3.1, 4.2.4.4 e 4.3.8).
- Junção contra o escoamento (NBR 8160, 4.2.3.3).
- Ramal entrando abaixo do eixo do tubo (regra do traçado, sem item na norma).
- Ligação na inspeção da curva da bacia (NBR 8160, 4.2.3.5).
- Redução com a ponta menor a jusante (NBR 8160, 4.2.5.4).
- Conexão criada com ângulo fora do nominal da peça, como um joelho ou uma junção de 45° que não fica com 45° no modelo. Essa peça não existe no catálogo. Vale para qualquer peça criada na ligação que tenha ângulo: joelho, curva, junção, tê (pedido do usuário, 17/11/2026).
- O modelo mudar além do que a prévia mostrou: outro ramal ligado à peça mudar de declividade, um vizinho andar ou o Revit criar uma peça que a montagem não pediu.
- Ligação pela metade. Qualquer falha reverte tudo.
- Nome de terceiro ou de cliente no repositório, na interface ou nos commits, inclusive nome de família ou de parâmetro.

Os itens da NBR 8160 vêm de um resumo da norma, não do texto dela. Eles só entram em texto da interface depois de conferidos no PDF.

## Restrições

- O hook de entrada não chama a API do Revit. A sessão usa ExternalEvent e a prévia usa DirectContext3D. Ensaios e montagem rodam no ExternalEvent ou no Idling, nunca no hook. Nenhuma transação fica aberta durante a navegação. Os conectores são reobtidos por ID depois de cada commit e de cada regeneração.
- Ensaios só em cópias QA próprias. Nunca salvar, fechar ou alterar projetos existentes. Ensaio nativo só com o Revit livre.
- Pacote novo com revisão e identidade de assembly novas (r51 / 2561 em diante: os pacotes até o r50 já existem), sem sobrescrever o instalado e com rollback pelo `current.txt`.
- Só esgoto sanitário. O conector de origem e o tubo de destino têm classificação sanitária, e ventilação, pluvial ou outra classificação são recusados com o motivo. Se a peça já está num sistema por outro conector, o destino é desse sistema. Um sistema de ventilação criado com a classificação sanitária não se distingue sem o nome, e esse caso fica sem trava.
- Teste offline é do Core e não prova o Revit. A prova funcional é nativa.

## Abordagens consideradas

- **Só a Etapa 1.** A prévia diz o que falta, e o usuário ajusta a peça à mão. É a menor, mas o ajuste continua braçal: não é a conexão inteligente pedida.
- **Só a altura da peça.** Resolve o caso comum, mas falha quando o prolongador chega ao limite. O usuário pediu para combinar com o giro da junção.
- **Busca combinada em duas etapas (escolhida pelo usuário em 14/11/2026).** A Etapa 1 roda na declividade pedida e diz o que falta. A Etapa 2 muda primeiro a declividade, com o giro que ela pede, e depois a altura da peça. Essa ordem é do usuário, de 17/11/2026: a caixa fica mais rasa e só muda quando a declividade não basta. O rascunho de 14/11 punha a altura primeiro.

## O que as leituras mostraram

Leitura do código, da documentação da API do Revit 2023, da receita de junção já usada no escritório e de um resumo da NBR 8160, em 14/11/2026, sem abrir o Revit.

1. **O giro da junção vem da declividade do ramal.** Num tubo a 1%, o braço de uma junção 45° sem giro fica a cerca de 0,71%. Para o ramal entrar a 2%, a junção gira em torno do eixo do tubo. Com s_t a declividade do tubo e s_r a do ramal, sen φ ≈ √2·s_r − s_t. Cada declividade do ramal pede um giro só:

   | Tubo | Ramal | Giro |
   |---|---|---|
   | 1% | 2% | 1,05° |
   | 1% | 3% | 1,86° |
   | 1% | 5% | 3,47° |
   | 2% | 2% | 0,48° |

   O giro só é positivo com s_r ≥ s_t/√2. Com o ramal até 5%, nada fecha em tubo acima de √2 × 5% ≈ 7,07%, e em tubo acima de 2,83% o ramal a 2% já pediria giro negativo. O giro quase não muda a altura: cerca de 1 mm com braço de 10 cm e 1° de giro. A análise combinada é, então, altura da peça × declividade do ramal, com o giro que a declividade pede. O usuário confirmou essa leitura em 17/11/2026.
2. **Mover a junção ao longo do tubo rende pouco.** Com a saída perpendicular ao tubo, o fechamento muda cerca de 0,2 mm a cada 100 mm. A altura da peça muda 1:1, e a declividade muda o comprimento × a variação (1 m com +0,5% dá 5 mm).
3. **Na prática a Etapa 1 quase nunca fecha exatamente.** Pelo item 2, mover o cursor não acerta a cota. Quase toda ligação passa pela Etapa 2, com ajustes pequenos.
4. **A saída horizontal da peça com o ramal a 2% quebra 1,15°.** A luva medida une até 0,80°, então a saída liga direto ao tubo (`ConnectTo`). Isso só vale com "Permitir ajuste de declividade" (`AllowsSlopeAdjustments`) ligado no conector da família. A conferência de hoje recusaria essa ligação (`Ligados` aceita 1° e `SaidaAlinhada`, 0,81°), então a saída precisa de conferência própria. Não há curva abaixo de 2°: se o Revit recusar a ligação, não há outra montagem. Quanto o Revit aceita não está medido.
5. **`NewTeeFitting` só cria o tê com o ramal a 90°.** A receita já usada no escritório, completada pela leitura da API:
   1. corta o tubo (`BreakCurve`);
   2. cria um toco provisório a 90°, no DN do tubo, no plano do tubo e do ramal;
   3. cria o tê de bocas iguais, com as metades de montante e de jusante na ordem que a medição 1 fixar, e apaga o toco;
   4. grava π/4 no ângulo do conector do braço;
   5. gira a peça em torno do eixo do tubo e confere o alinhamento a 0,5° e o sentido: o braço aponta para montante (produto com o sentido de jusante perto de −0,707) e não fica abaixo do eixo; com o braço aberto ao contrário, desfaz e troca a ordem das metades;
   6. cria o ramal e o liga ao braço com `NewTransitionFitting` (primeiro o conector do tubo, depois o do braço), que põe a redução quando o DN é menor.

   Se a preferência do tipo tiver junção de redução, o toco é do DN do ramal, e a conferência exige que não venha redução separada. A receita depende de a família de junção ter o ângulo ligado a um parâmetro de instância. As peças novas são achadas por diferença de IDs, porque o `NewTeeFitting` não devolve a redução que põe sozinho.
6. **A família da junção e a da redução vêm das preferências de roteamento do tipo de tubo** (grupos Junctions e Transitions). A consulta (`GetMEPPartId`) usa `RoutingPreferenceErrorLevel.None`, para não postar erro, com a condição 0 no DN do tubo e a seguinte no DN do ramal. Tipo com junção preferida do tipo derivação (Tap) ou sem regra de Transitions é recusado com o motivo. A família consultada é só uma previsão: vale a peça criada no ensaio.
7. **Ajustar a peça sem mexer na grelha** depende de onde fica a origem da família. Com a origem na saída, como na caixa do `esgoto-a`, a cota desce Δ e o comprimento entre a grelha e a saída sobe Δ. Com a origem na grelha, comum em ralo hospedado no piso, só o comprimento sobe Δ. Esse comprimento é um parâmetro de instância de nome próprio da família, que não pode entrar no repositório. A API não dá a faixa de um parâmetro, e a falha de restrição só aparece na regeneração.
8. **O sistema instantâneo de um conector solto é indefinido, mas a classificação e o sentido gravados na família são lidos** (`GetMEPConnectorInfo`, `AssignedFlowDirection`). O tipo e o sistema do ramal vêm do tubo de destino. O sentido do escoamento do tubo vem da declividade dele.
9. **O traçado de hoje vira 45° em planta, não no espaço.** Com os dois trechos inclinados, o ângulo real entre eles fica um pouco abaixo de 45°: cos θ = (cos 45° + s²)/(1 + s²), isto é, 44,998° a 1%, 44,991° a 2% e 44,941° a 5%. Os recibos do r41 mostram os trechos a 0°, 45° e 0° em planta, a 1%. Para o joelho sair com 45° exatos, a virada em planta é um pouco maior: cos β = cos 45°·(1 + s²) − s², isto é, 45,002° a 1%, 45,009° a 2% e 45,059° a 5%. O giro da junção em torno do eixo do tubo não muda o ângulo dela, que continua 45° no espaço; em planta o braço fica a frações de grau de 45° (44,96° com o tubo a 1% e o ramal a 5%).
10. **A luva com comprimento gira o tubo ligado a ela.** Nos recibos do r28 e do r35, com o tipo padrão do Revit, a luva fica no eixo do tubo existente e a ponta do tubo novo vai ao conector dela, 26 mm antes da ponta; o tubo novo sai até 0,26 mm do eixo previsto. Pela conta, isso tira a curva vizinha de 45° em milésimos de grau: 0,0012° a 2% com 250 mm de tubo e 0,008° a 5% com 200 mm. Com luva sem comprimento, como as da bancada, não há efeito. Para zerar esse resto, a rota teria de mirar o conector da luva, e não a ponta do tubo; isso espera a medição 10.

## Comportamento

### Origem

- O usuário escolhe a origem no modelo, como hoje: a ponta livre de um tubo ou uma peça. Numa peça, vale a saída: o conector livre de tubulação, com classificação sanitária e sentido de saída gravado na família. Sem sentido gravado, vale o conector sanitário livre mais baixo, e empate de 1 mm é recusado. Conector com sentido de entrada é recusado com o motivo "entrada da caixa, não saída" (escolha minha).
- A saída precisa ser redonda, horizontal e com "Permitir ajuste de declividade" ligado. Saída vertical ou sem ajuste de declividade é recusada com o motivo.
- O diálogo de declividade continua igual: o DN vem do conector, e a sugestão é 2% até DN 75 e 1% a partir de DN 100.
- Com origem em peça, o destino é sempre o meio de um tubo. O tipo de tubo, o sistema, a cor e o nível de referência vêm desse tubo. Para um ponto livre ou uma ponta livre, a faixa diz "Ligue no meio de um tubo de esgoto: ele define o tipo e o sistema".
- O DN da saída precisa existir nos segmentos do tipo do tubo de destino. Se não existir, a captura recusa o tubo com o motivo.
- Ralo: ver a pergunta 4.

### Destino no meio de um tubo

- Sem ponta livre capturada, o cursor perto do eixo de um tubo captura esse tubo, se ele for de esgoto sanitário, reto e não fixado. Com origem em tubo, a ponta livre vence o meio do tubo. O botão direito continua sem captura.
- O tubo precisa ter DN maior ou igual ao do ramal e declividade entre 0,1% e 7,07% (√2 × 5%). Abaixo de 0,1% o sentido do escoamento fica indefinido (é também o erro da revisão de rede). Acima de 7,07%, nenhum ramal até 5% fecha com giro positivo. A captura recusa os dois casos com o motivo.
- A captura também recusa, com o motivo (escolha minha):
  - tubo em contradeclividade, cuja ponta baixa chega a uma peça sanitária direto ou por uma só conexão;
  - tubo ligado à boca de inspeção de uma curva ou de um joelho, isto é, a um conector que não é o principal nem o secundário da conexão;
  - com origem em tubo, tubo de outro sistema, como na ponta livre de hoje.
- O ponto da junção é a projeção do cursor no eixo, limitada ao trecho em que a junção cabe e em que a rota fecha em planta. As duas metades que sobram têm pelo menos o comprimento mínimo de tubo de hoje, e a junção não encosta em conexão existente.
- O último trecho do ramal chega alinhado ao braço da junção, do lado da origem, apontando a jusante. O braço faz 45° exatos com o tubo no espaço; em planta fica a frações de grau de 45°. Cada joelho da rota também tem 45° exatos no espaço (item 9 das leituras). O resíduo, de frações de grau, fica na ligação da saída da peça ou na luva da origem, que não têm ângulo de catálogo. A rota usa só as curvas de 45° de hoje, então servem três saídas: paralela ao tubo e apontando a jusante, a 45° ou perpendicular a ele, apontando para ele (escolha minha). As outras são recusadas com o motivo "gire a peça: a saída não chega à junção a 45°". O Espaço só alterna entre as rotas que chegam a 45°.

### Etapas 1 e 2

- **Etapa 1:** a prévia calcula o fechamento com a declividade pedida e a peça como está. Fecha quando o ramal chega ao conector da junção a 0,5 mm. Cartão verde: "Junção 45° DN 100×50 no tubo 123 · fecha a 2%".
- **Etapa 2:** quando a Etapa 1 não fecha, a busca tenta, nesta ordem, escolhida pelo usuário em 17/11/2026:
  1. mudar a declividade do ramal, com o giro que ela pede, sem mexer na peça;
  2. com a declividade no limite, ajustar a altura da peça só no que ainda falta.
- Quando sobra queda (o ramal na declividade pedida chega acima da junção), a declividade sobe até 5%. No teto, a saída da peça desce o resto (escolha minha: assim a caixa desce o mínimo).
- Quando falta queda (o ramal chega abaixo da junção), a declividade só desce se o valor pedido estava acima do mínimo do DN, e só até esse mínimo. Depois a saída da peça sobe o resto.
- A declividade muda em valores contínuos e aparece no cartão com uma casa decimal (escolha minha). Como a Etapa 1 quase nunca fecha exatamente, a declividade deixa de ser a pedida em quase toda ligação em que sobra queda, e a peça só muda quando a declividade não basta.
- A faixa de declividade vai do menor entre o mínimo do DN (2% até DN 75, 1% a partir de DN 100) e o valor confirmado no diálogo até 5%, o teto dado pelo usuário. Se o valor confirmado no diálogo já passa de 5%, a busca não o aumenta (escolha minha). Ela é cortada pela quebra que a saída aceitar (medição 2) e, com origem em tubo, pela luva da origem (0,80°, cerca de 1,4 ponto para cada lado da declividade do tubo de origem). Com o tubo acima de √2 vezes o mínimo, ela começa em s_t/√2, para o giro não ficar negativo.
- Limites da altura: a saída desce até o comprimento máximo da família e sobe até o mínimo dela. Não há teto fixo: quando a caixa termina com mais de 50 cm de profundidade, do topo da grelha ao fundo da peça, o cartão e a faixa do resultado avisam (pedido do usuário; ver a pergunta 3). Ao subir, o topo do corpo não passa da face de baixo do piso que hospeda a peça, quando o hospedeiro é um piso. Sem piso lido, a peça sobe até o mínimo da família, com o alerta "confira a laje" (escolha minha). O limite da família é achado por bisseção no ensaio revertido, cerca de 8 regenerações para 1 mm em 250 mm, e a saída que não anda o previsto conta como fora do limite.
- Com solução, o cartão fica âmbar e lista os ajustes. Exemplos: "Ramal a 2,4% · junção girada 1,37°"; "Ramal a 5% · junção girada 3,47° · saída desce 12 mm, grelha parada"; "Ramal a 5% · junção girada 3,47° · saída desce 180 mm, grelha parada · caixa com 53 cm de profundidade: acima de 50 cm".
- Sem solução, o cartão fica vermelho com a medida e o limite que parou a busca. Exemplos: "Não fecha: faltam 23 mm de queda com a saída no comprimento mínimo da família e o ramal a 2%"; "Não fecha: sobram 40 mm de queda com a saída no comprimento máximo da família e o ramal a 5%".
- O giro nunca é negativo: o braço fica no plano do eixo do tubo ou acima dele.
- O ajuste de altura fica desligado, com o motivo no cartão, quando:
  - a origem é tubo;
  - a peça está fixada, está num grupo ou pertence a outro usuário no compartilhamento de trabalho;
  - a peça tem outro conector ligado (ver a pergunta 2);
  - a peça está numa face inclinada ou numa face de vínculo;
  - o ensaio não acha exatamente um parâmetro que baixe a saída sem mover o topo, ou recebe falha de regeneração.
- Espaço continua trocando a rota, e cada rota tem o próprio fechamento.

### Criação

- Com o destino fixado, o clique, Enter ou "Confirmar" criam tudo num só grupo de transação: ajuste da peça, tubos e curvas a partir da saída, ligação da saída, corte do tubo, junção, redução e ligação do ramal.
- Antes do commit, tudo é conferido por ID:
  - a saída andou o valor previsto, a 1 mm, só em Z (0,5 mm em planta), e o topo da peça não andou (0,5 mm);
  - a saída está ligada ao primeiro tubo nos dois sentidos (`IsConnectedTo`), com as origens a 1 mm e a quebra dentro do ângulo medido na medição 2;
  - as duas metades do tubo seguem no eixo original, e as pontas distantes continuam ligadas aos mesmos vizinhos;
  - a junção tem as três bocas ligadas, as principais no DN do tubo; o braço tem o DN do ramal, ou a redução fica no braço, com a ponta menor do lado da origem;
  - o ramal está alinhado ao braço, que aponta para montante e não fica abaixo do eixo;
  - toda conexão criada que tem ângulo (joelho, curva, junção, tê) fica com o ângulo nominal a 0,005°, o que o Revit ainda mostra como 45,00°, pelo ângulo entre os conectores. A geometria calculada é exata; a folga cobre o giro de milésimos de grau que a luva com comprimento dá ao tubo ligado a ela; a medição 10 confere que o parâmetro de ângulo da família mostra o mesmo valor. As juntas retas (luva, redução, saída da peça) ficam só com a deflexão que a bolsa aceita: a da medição 2 na saída e os 0,80° medidos na luva;
  - peça nova é ID novo no fim da transação, e qualquer peça fora das previstas reverte a montagem;
  - nada mais a até 3 m andou mais de 1 mm. Andar é mudar a origem de um conector ou a posição do elemento. Ficam fora dessa regra a peça e as subpeças dela, as metades do tubo (conferidas à parte) e as peças novas.
- Depois do commit, a mesma conferência roda de novo, relendo tudo por ID.
- Qualquer falha reverte o grupo inteiro, mantém o destino fixado e mostra o motivo.
- Fica um passo de Desfazer, e a faixa mostra o resultado por 5 s.
- Ligado à junção, não sobra ponta livre, e a sessão encerra, como na ligação a uma ponta.

## Escolhas do implementador (o usuário pode corrigir)

- O ponto da junção é onde o usuário aponta, e a busca não o desloca (item 2 das leituras).
- O giro não é uma alavanca separada: ele sai da declividade (item 1 das leituras; leitura confirmada pelo usuário).
- O parâmetro que mantém a grelha no piso é achado por ensaio revertido, sem nome no código. Para cada parâmetro de comprimento de instância, gravável e sem fórmula, o ensaio prova as duas combinações do item 7 das leituras (só o comprimento +Δ; a cota −Δ e o comprimento +Δ), com Δ de +10 mm e de −10 mm. Vale só um par (parâmetro, combinação) em que a saída anda Δ e o topo fica parado, a 0,5 mm. Com nenhum par ou com mais de um, o ajuste fica desligado com o motivo.
- O ensaio da altura não prova o fecho hídrico. Vale a premissa de que o comprimento ajustado fica acima do corpo da peça, como o prolongador da caixa.
- O ensaio do parâmetro roda ao escolher a origem, antes da navegação, numa transação com Regenerate, leitura e RollBack, sem commit. O resultado fica guardado por tipo da peça na sessão, e o tempo vai para o log.
- A cota da peça muda por `ElementTransformUtils.MoveElement` com vetor vertical, que não depende da hospedagem. O ensaio confere que a saída anda só em Z.
- O topo da peça é o maior Z dos sólidos visíveis da peça e das subpeças (`GetSubComponentIds`, recursivo), lidos em detalhe Fine depois do Regenerate. O BoundingBox não serve: ele inclui geometria que não aparece e deixa as subpeças compartilhadas de fora. O fundo da peça, para o aviso de profundidade, é o menor Z dos mesmos sólidos.
- O traçado de hoje, com origem em tubo, tem o defeito do item 9 das leituras em todo joelho. A correção da virada entra antes desta entrega, como mudança própria, com pacote e prova nativa próprios.
- A regra do ângulo vale para as peças que têm ângulo. Nas juntas retas (luva, redução, saída da peça) fica a deflexão pequena da bolsa: é ela que deixa o ramal ter declividade diferente da do tubo ou da saída a que se liga. Sem essa deflexão, o ramal teria de seguir a declividade da origem.
- A geometria real da junção e da redução (posição do braço, comprimentos) é lida por ensaio revertido, uma vez por trio (tipo de tubo, DN do tubo, DN do ramal), na primeira captura do trio e fora do hook. O ensaio usa um tubo provisório, com o mesmo tipo, DN, sistema e declividade, criado e revertido no próprio ensaio, e nunca o tubo do usuário. O giro é aplicado por conta sobre a geometria lida a 0°. Até o ensaio terminar, a prévia mostra a junção nominal. Com origem em peça, o ensaio da curva real também passa para a primeira captura, porque o tipo de tubo só se conhece aí.
- Os ensaios que precisam de commit, como o da junção, usam um pré-processador que apaga os avisos e reverte em caso de erro. Todos rodam com a sessão marcada como ocupada e montando, para o DocumentChanged deles não invalidar a sessão.
- O que a criação faz tem de bater com a prévia a 1 mm em cota. Se não bater, reverte.
- A junção também vale com origem em tubo. Nesse caso só a declividade se ajusta, dentro do que a luva da origem aceita.
- O Diagnóstico de Rede não muda.

## Medições nativas antes de implementar a montagem

Em cópia QA de `esgoto-a`, que já tem caixas, ralos e bacias. A [bancada do esgoto-a](../../../tests/nativo/BANCADA-ESGOTO-A.md), de 16/11/2026, já tem dois postos com caixa sifonada, vaso, lavatório, caixa de inspeção, junção e reduções. Ordem por risco:

1. **Junção pela receita.** Tubo DN 100 a 0,5%, 1% e 2%; ramal DN 50 a 2%, com giro de 0,5° a 1,6°. Medir:
   - se a junção é criada, e com qual família (comparar com `GetMEPPartId`);
   - para que lado o braço abre nas duas ordens das metades, e o sinal do ângulo;
   - se fica a 45°;
   - as duas sequências da redução (tê de bocas iguais com `NewTransitionFitting`, e junção de redução) e se a redução acompanha o ângulo e o giro;
   - se o tubo fica no eixo e as pontas distantes continuam ligadas;
   - os avisos do commit.
2. **Saída da peça.** `AllowsSlopeAdjustments` da saída da caixa e do ralo; `ConnectTo` com o ramal a 1%, 2%, 3% e 5%, com o ajuste ligado e desligado; o maior ângulo aceito; se o Revit põe peça sozinho.
3. **Cota e comprimento.**
   - as duas combinações do ensaio, com +10 mm e −10 mm;
   - se a saída anda exatamente o valor pedido, só em Z, e se o topo fica parado;
   - o topo pelos sólidos, comparado com o BoundingBox e com a face de cima da grelha;
   - o limite da família por bisseção, e o tempo;
   - onde fica a origem da família;
   - o sentido e a classificação gravados nos conectores da caixa e do ralo;
   - o efeito nos tubos ligados às entradas.
4. **`BreakCurve`.** Qual metade fica com o ID; se as ligações das pontas se mantêm; se as pontas novas ficam soltas ou com luva; o resultado em tubo inclinado; a distância mínima até pontas e peças.
5. **Geometria real** da junção e da redução por par de DN, e o tempo de um ensaio.
6. **Avisos e eventos.** Os avisos que aparecem na tela durante os ensaios, com o pré-processador de falhas atual; quantos DocumentChanged cada ensaio dispara; se um RollBack sem commit dispara DocumentChanged.
7. **PartType** da junção e da redução.
8. **Salvar e reabrir.** Numa cópia descartável aberta em segundo plano (`OpenDocumentFile`), nunca na cópia QA ativa: criar a ligação, salvar, fechar, reabrir e reler por ID a 1 mm. Outra ferramenta do escritório já viu uma junção da mesma receita andar 2,9 cm entre a criação e a releitura, com salvar, fechar e reabrir no meio.
9. **Sistemas de `drenagem-a`.** A classificação do sistema pluvial, para saber se a recusa por classificação funciona.
10. **Ângulo das peças.** Joelho criado com a virada de hoje, a 45° em planta, e com a virada exata no espaço, a 1%, 2% e 5%: ler o ângulo entre os conectores e o parâmetro de ângulo da família, e ver em qual dos dois casos a família mostra a peça de catálogo. O mesmo na junção girada e em qualquer outra peça com ângulo que a montagem criar.

Se a medição 1, a 2 ou a 8 falhar, a montagem muda de forma, e o desenho volta ao usuário antes de seguir.

## Provas

- **Offline (Core):**
  - fecha na declividade pedida;
  - não fecha, com a medida e o limite que parou a busca, tanto para falta quanto para sobra de queda;
  - cada ajuste sozinho e a ordem escolhida (declividade primeiro, altura só no que falta);
  - limites de altura, de declividade (inclusive a quebra da saída e a luva da origem), de giro (nunca negativo), de DN e de tubo (0,1% e 7,07%), e a declividade começando em s_t/√2;
  - cota mais comprimento constante (o topo da peça não anda);
  - 45° exatos no espaço entre trechos consecutivos e no braço da junção, a 1%, 2% e 5%;
  - aviso de caixa com mais de 50 cm de profundidade, e nenhum aviso até 50 cm;
  - saída a 0°, 30°, 45°, 60°, 90° e 135° do sentido de jusante, dos dois lados do tubo, e o cursor a montante da saída;
  - escolha da saída: sentido de saída, entrada recusada, sem sentido gravado (a mais baixa) e empate recusado;
  - tubo girado em planta e o sentido do escoamento;
  - coordenadas grandes;
  - textos do cartão e da faixa.
- **Nativo, com entrada real, em cópias QA de `esgoto-a`:**
  1. caixa ligada ao tubo da bacia, fechando na declividade pedida;
  2. ligação que fecha só mudando a declividade, com o giro medido e a caixa sem mexer;
  3. declividade no teto e caixa que desce o resto, e caixa que precisa subir, com a grelha no mesmo lugar;
  4. ligação que não fecha: medida no cartão e modelo idêntico;
  5. caixa com uma entrada ligada, com o comportamento da pergunta 2;
  6. ralo sifonado ligado a um tubo;
  7. reversão com um tipo de tubo sem junção: modelo idêntico;
  8. um Desfazer desfaz tudo;
  9. clique numa entrada livre da caixa: recusado com o motivo, modelo idêntico;
  10. ângulo de 45,00° lido em cada joelho e na junção criados;
  11. caixa que termina com mais de 50 cm de profundidade: aviso no cartão e na faixa.
- **Em `drenagem-a`:** tubo pluvial recusado, sem mudança no modelo. Se a medição 9 mostrar o pluvial com classificação sanitária, a recusa não pode vir da classificação, e o desenho volta ao usuário.
- **Harness (R19):**
  - levantamento de conectores de peça (sentido, classificação, ajuste de declividade) e de tubos de destino;
  - modo `peca`, que grava a cota e o comprimento de uma peça da QA por ID e devolve a saída, o topo e os valores;
  - `fixar` no meio de um tubo;
  - início por peça pelo botão, com entrada real, além do `iniciar`;
  - campo ausente no recibo conta como falha;
  - `ligar.ps1` com porta, declividade e alvo por parâmetro;
  - número e tempo dos ensaios no recibo;
  - leitura das regras de Junctions e Transitions, e modos de tipo de tubo sem junção e sem redução;
  - contagem que inclui conexões e o estado das peças: cota, comprimento, origem dos conectores, topo e ângulo dos conectores das conexões;
  - abrir, salvar, fechar e reabrir em segundo plano uma cópia descartável (medição 8).

## Perguntas ao usuário

1. **A "leve rotação" da junção. Respondida em 17/11/2026.** O giro acompanha a declividade do ramal: 2% dá 1,05° e 5% dá 3,47°, e a altura vem da declividade, até 3 cm por metro de ramal entre 2% e 5%. Nas palavras do usuário, a junção inclina um pouco e o ramal entra com declividade um pouco maior que a mínima, nunca acima de 5%. Ele também escolheu a ordem dos ajustes: a declividade primeiro, a caixa depois. A outra leitura, girar a junção de 10° a 30° para cima com uma curva vertical, fica fora.

As perguntas 2 e 4 seguem abertas. Até a resposta, o desenho adota a proposta de cada uma.

2. **Caixa com entrada já ligada.** O desenho trava a altura quando a peça tem outro conector ligado, porque o ramal da entrada mudaria. Se no escritório as entradas costumam ser ligadas antes da saída, a alavanca principal quase nunca vale. A alternativa é os ramais das entradas acompanharem a caixa, mostrados na prévia, o que muda outros tubos. Proposta: travar e dizer no cartão qual conector está ligado.
3. **Quanto a caixa pode descer. Respondida em 17/11/2026.** O usuário pediu um aviso quando a caixa sifonada fica com mais de 50 cm de profundidade. Leitura adotada (minha, ele pode corrigir): é aviso, e não bloqueio, então a busca desce até o limite da família; a profundidade vai do topo da grelha ao fundo da peça, lidos pelos sólidos; o aviso vale sempre que a caixa da origem termina acima de 50 cm, mesmo sem a busca ter mexido nela.
4. **Ralo seco.** Direto num tubo de esgoto primário só vai desconector, isto é, caixa sifonada ou ralo sifonado; o ralo seco vai à caixa. O traçado não distingue um do outro sem o nome. A saída vertical, comum no ralo seco, já é recusada. Proposta: com origem em peça de um só conector, o cartão mostra o alerta "Só ralo sifonado liga direto ao esgoto".

## Deixado ao implementador

- Onde fica o cálculo da Etapa 2: classe nova no Core, testada sem o Revit.
- Como a junção entra nas alternativas e na captura.
- O desenho da junção e da redução na prévia (contorno lido do ensaio ou nominal).
- O limite de tempo do ensaio da junção e o que a prévia mostra quando ele estoura.
- Com origem em peça, a lista de IDs da montagem não tem a luva da origem na posição 0. Quem lê essa lista (o ensaio da curva lê a posição 1) muda junto.
