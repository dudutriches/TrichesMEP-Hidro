# Menu Ventilação e Conectar Prumada — desenho

16/12/2026, branch `feat/conectar-prumada` (a partir da `main`, `5a553b3`).

## Pedido e por quê

O usuário quer "destrinchar" o Ventilar Ramal. O botão grande **Ventilar Ramal** do painel Modelagem vira um menu **Ventilação**, no formato das Ferramentas MEP, com:

1. **Ventilar Ramal**: o comando de hoje, sem mudança.
2. **Conectar Prumada**, novo: conecta o ramal de ventilação à prumada (coluna) de ventilação com junção, a uma altura do piso acabado que vem por padrão em 1,20 m.

O ícone do Conectar Prumada se baseia numa imagem enviada pelo usuário, no padrão dos ícones do plugin. A imagem mostra uma prumada com junção a 45°, um joelho de 45° e o tubo de ventilação subindo ao lado.

Por quê (leitura minha): o Ventilar Ramal de 25/11 deixou "levar a ventilação até a coluna" como não objetivo, e essa é a parte trabalhosa no Revit. É preciso cortar a prumada na altura certa, encaixar junção e joelho, subir ao lado dela e trazer o horizontal em aclive desde a ponta.

## Regras do escritório que a forma segue

Do plugin The Plumber (`analise/regras-decisao.md`):

- **VENT-L02:** a ventilação horizontal sobe pelo menos 1% em direção à coluna.
- **VENT-L03:** o ventilador que sai sob o piso sobe isolado, ao lado da coluna, até z ≥ NT máx + 0,15 m. Só então ele liga.
- **VENT-L04:** a ligação do ramal à coluna fica a z = máx(1,20 m; NT máx + 0,15) acima do piso. Foi decidido em 07/10/2026. O NT de pia e tanque é de cerca de 0,90 m, por isso quase sempre vale 1,20 m.

## Objetivos, não objetivos e o que seria falha

Objetivos:

- Menu Ventilação com os dois itens. O Ventilar Ramal continua igual.
- Em dois cliques (tubo de ventilação e prumada), a ventilação sai da ponta e corre em L subindo a 1%. Depois sobe ao lado da prumada e liga com joelho e junção de 45° na altura escolhida. Todas as peças vêm das preferências de roteamento.
- Se a prumada já tiver uma espera livre que sirva, ligar nela em vez de cortar (decidido com o usuário em 16/12).

Não objetivos:

- Desviar de vigas, paredes ou outros tubos. O plugin não os enxerga: o usuário troca o L com Enter ou desenha à mão.
- Conferir o NT dos aparelhos ou a VENT-L04. A altura é a que o usuário informa.
- Ligar um ventilador em outro (a VENT-L03 permite isso acima de NT + 0,15).
- Prévia antes de criar.
- Cortes, elevações e vistas 3D em perspectiva.
- Dimensionar a ventilação.
- Gerar aqui a arte final do ícone, que depende do ImageGen do Codex.

Seria falha, mesmo funcionando:

- Deixar a prumada cortada, peças soltas ou preferências de roteamento alteradas depois de um erro, uma recusa ou uma troca de L.
- Mudar o tipo, o DN ou o eixo da prumada. O sistema só pode mudar no caso de sistemas diferentes, descrito em "Regras".
- Mudar o tipo, o sistema ou o DN do tubo clicado. Esticá-lo na própria direção é permitido.
- Fazer um horizontal que desça em direção à prumada, ou uma subida fora da vertical.
- Pôr a junção abaixo da altura pedida. A altura só sobe.
- Cortar a prumada quando há uma espera que serve.
- Usar peça fora das preferências de roteamento, ou junção cheia com redução no lugar da junção de redução.
- Quebrar outro botão da faixa ou o Ventilar Ramal.

## Abordagens consideradas

- **Montar na hora (escolhida pelo usuário em 16/12).** No clique, as peças reais entram no modelo. Enter ou Espaço desfaz a ligação e monta o outro L. É o mesmo molde do Ventilar Ramal, que o usuário escolheu em 25/11.
- **Prévia antes de criar, como no One Click.** Os dois L seriam desenhados sobre a vista e criados no clique. Exige muito mais código de desenho, e a prévia já travou o Revit por 15 min em 24/11 (corrigido no PR #6). Recusada.
- **Reaproveitar o roteador de ventilação do One Click** (`EncaminhamentoVentilacao`). Ele sobe junto do aparelho e corre no alto até a coluna, ao contrário da imagem e da VENT-L03, e vive dentro da sessão do One Click. Descartada.

## Faixa (decidido com o usuário)

No painel Modelagem, a lista `Ventilacao` toma o lugar do botão grande `VentilarRamal`, na mesma posição:

> Estudos Preliminares · Traçar Ramal · One Click Modelling · **Ventilação** · Ferramentas MEP · Criar Junções

- Lista `Ventilacao`: texto "Ventilação", ícone `ventilar-ramal` e uma dica curta.
- Itens, num só grupo "Ventilação":
  - `VentilarRamal`: texto "Ventilar Ramal", ícone `ventilar-ramal`, o mesmo comando `TrichesMEP.Hidro.Comandos.VentilarRamal` e a dica atual.
  - `ConectarPrumada`: texto "Conectar Prumada", comando `TrichesMEP.Hidro.Comandos.ConectarPrumada` e o ícone próprio `conectar-prumada` quando a arte existir (até lá, `ventilar-ramal`). A dica descreve o uso em uma frase, com Enter e Esc.

*Escolhas minhas:*

- Os comandos dos dois itens ficam em `TrichesMEP.Hidro.Comandos`, e não em `Comandos.FerramentasMep`. A regra dos testes e do `empacotar.ps1` (item de lista = `Comandos.FerramentasMep.<id>`) ganha a exceção da lista Ventilação.
- A lista Ventilação recebe o tratamento visual dos menus de modelagem, como Criar Junções: enquadramento do ícone (`IconesDeModelagem.EhMenuDeModelagem`), largura de menu e imagens dos itens.

Pontos que citam o botão `VentilarRamal` e precisam mudar (levantados em 16/12):

- `src/TrichesMEP.Hidro/faixa.json`, com dicas, e `src/TrichesMEP.Hidro.Loader/faixa-padrao.json`, a reserva embutida, sem dicas.
- `src/TrichesMEP.Hidro.Loader/Proxies.cs`: `Cmd_ConectarPrumada` novo. `Cmd_VentilarRamal` fica.
- `IconesDeModelagem.cs` (`EhAlvo`, `EhMenuDeModelagem`), `EspacamentoFaixa.cs` (`RamalCompacto`) e `ImagensFaixa.cs` (`menuDepoisDeVentilar`, a margem antes do menu MEP).
- Testes:
  - `FaixaDefTests`: ordem dos ids, regra de comando dos itens e larguras com texto compacto.
  - `ImagensFaixaTests`: alvos do enquadramento, larguras e o texto "Ventilar Ramal".
  - `tests/nativo/faixa/AtualizarIcones.cs`.
- `tools/empacotar.ps1`: a sequência de ids aceita e a regra de comando dos itens de lista.
- `tools/preparar-icones.ps1`: a linha `$ventilacao` sai, e o ícone passa a vir dos itens dos menus.
- `src/TrichesMEP.Hidro/Icons/README.md` (o texto sobre o enquadramento do Ventilar Ramal) e `docs/HOMOLOGACAO.md` (uma linha para o Conectar Prumada).

**Instalação:** o proxy novo muda o Loader, que é um só para todas as versões. Instalar com o Revit fechado e `tools\instalar.ps1 -Versao <versão> -AtualizarLoader`.

**Efeito conhecido:** o Revit identifica um botão pelo caminho dele na faixa. Dentro da lista, o Ventilar Ramal deve ganhar outro ID interno (a confirmar no Revit). Um atalho de teclado ou um botão na barra de acesso rápido ligado a ele precisa ser refeito.

## Conectar Prumada: uso (decidido com o usuário em 16/12)

1. Ventilação → Conectar Prumada, numa planta ou numa 3D ortográfica. Nas outras vistas o comando recusa com o motivo, como o Ventilar Ramal.
2. Abre uma janela curta com a altura da junção, já em 1,20 m. A altura vale até o Esc.
3. Clique no tubo de ventilação: a ponta de 15 cm do Ventilar Ramal ou qualquer tubo de ventilação com ponta livre.
4. Clique na prumada: só tubo vertical de sistema de ventilação.
5. O plugin monta na hora: horizontal subindo a 1%, joelho, subida ao lado da prumada, joelho de 45° e junção. A prumada é cortada na altura, ou a ligação usa a espera livre que já estiver nela (ver "Espera já existente na prumada").
6. Enter ou Espaço troca o L, e a subida passa para o outro lado da prumada. Um novo Enter volta.
7. Clique em outro tubo de ventilação confirma a ligação e começa a próxima. Esc confirma e encerra.
8. Uma recusa mostra o motivo e não deixa nada no modelo. A sessão continua.

Em corte:

```
          prumada de ventilação
              │
  1,20 m ──── Y  junção 45°
              │╲
              │ ╲ joelho 45°, encaixado direto
              │  │
              │  │ subida ao lado da prumada
 ── piso ──── │ ─┼──────────────────────────────
              │  └─────────────────────────●  ponta (Ventilar Ramal)
              │    horizontal a 1%, subindo em direção à prumada
```

Em planta, os dois L:

```
  1º: segue a ponta e vira        2º: vira na ponta e segue

  ●──────────┐                    ●
             │                    │
             ◉ prumada            └──────────◉ prumada
```

## Regras (aprovadas com o uso, em 16/12)

- **Piso acabado:** o nível que a ponta ventila. O usuário aprovou "o nível mais próximo da ponta, acima ou abaixo". *Escolha minha, depois da revisão:*
  - vale o nível de referência do tubo clicado;
  - se a ponta já estiver acima da altura pedida, medida nesse nível, o tubo está referenciado ao nível de baixo, no forro. Aí vale o pavimento mais próximo acima da ponta;
  - só entram os níveis marcados como pavimento da edificação (Building Story). Se nenhum nível tiver essa marca, todos entram.

  - o nível seguinte, que limita a altura da junção, é o primeiro pavimento estritamente acima de piso + altura pedida; um nível na altura pedida ou abaixo dela não é teto (decidido com a usuária em 16/12).

  Nos casos comuns, isso dá o mesmo que "o mais próximo". Em modelos com níveis de setores sobrepostos, evita pegar o nível de outro setor. É a ordem que `PrumadaDeDescarga` já usa: primeiro o nível do elemento, depois o pavimento mais próximo.
- **Altura:** a do centro da junção, onde os eixos se cruzam, medida a partir do piso.
- **Outra ventilação na mesma prumada:**
  - a junção fica a pelo menos 3 DN da prumada de qualquer conexão dela, o espaçamento do One Click entre chegadas (`EncaminhamentoVentilacao.EspacamentoEntreChegadas`);
  - e a pelo menos 2 DN de ponta livre (`MargemNasPontas`);
  - se a altura pedida não atende, a junção sobe até a menor altura que atende, e o plugin diz qual usou. Nunca desce;
  - *escolha minha, depois da revisão:* a subida nova não pode cair num lado da prumada já ocupado por outra ligação do mesmo pavimento, onde a subida, o joelho e o braço da outra junção já estão. O plugin começa pelo L que chega a um lado livre. Se nenhum L chegar a um lado livre, recusa. Enter só troca para um L que chegue a um lado livre.
- **Peças:** vêm das preferências de roteamento. Os tubos novos têm o tipo, o sistema, o DN e o nível de referência do tubo clicado. A junção vem do tipo da prumada.
- **Sistemas diferentes (decidido com o usuário em 16/12):** se a prumada for de outro sistema que não o do tubo clicado, o plugin liga mesmo assim.
  - Os tubos novos ficam com o sistema do tubo clicado.
  - O que o Revit faz ao unir os dois sistemas é conferido no ensaio e registrado.
  - Nesse caso, a conferência de "sistema mantido" da prumada não vale.
- **Ponta:** é a ponta sem conexão do tubo clicado. Se as duas estiverem livres, vale a mais próxima do clique (*escolha minha*).
- **Recusas**, sempre com o motivo:
  - nenhum dos L cabe;
  - não há altura livre entre a pedida e o limite de cima, que é 2 DN abaixo do topo da prumada ou do nível seguinte, o que vier antes;
  - DN da prumada menor que o da ventilação;
  - tubo ou prumada fixados ou em grupo;
  - ponta livre abaixo da outra ponta, porque a ventilação desceria;
  - peça que não vem das preferências de roteamento.

## Espera já existente na prumada (decidido com o usuário em 16/12)

O plugin liga numa espera da prumada antes de cortar, como o One Click faz na prumada de esgoto (`PrumadaDeDescarga`).

- Se nenhum L chegar à espera, o plugin recusa com o motivo (decidido com o usuário).
- **Sem corte:** o joelho de 45° encaixa direto no braço da espera, e a prumada não muda.

*Escolhas minhas:*

- **O que serve como espera:** uma junção Y com o braço livre, no DN da ventilação e voltado para baixo a 45°, em qualquer tubo da prumada.
  - Não servem tê a 90°, braço voltado para cima e braço de outro DN. Essas peças contam como conexão na regra dos 3 DN, e o plugin avisa que estão livres.
- **Qual espera vale:** a mais baixa entre a altura pedida e o limite de cima do pavimento.
  - Espera abaixo da altura pedida não é usada, porque a altura só sobe. O plugin avisa a cota dela, e quem quiser usá-la informa essa altura na janela.
- **Altura e lado:** a espera fixa os dois. A subida fica a d do eixo, na direção do braço, com d medido nas peças da espera.
  - O L tem de chegar ao pé dessa subida sem passar pela prumada. Enter troca entre os L que chegam.

## Geometria (escolhas minhas, para o construtor confirmar)

Notação, em planta:

- P é a ponta livre do tubo clicado;
- u é a direção horizontal do tubo, de dentro para a ponta, e v é a perpendicular horizontal;
- C é o eixo da prumada;
- a = (C − P)·u é o avanço e b = (C − P)·v é o desvio lateral.

Regras:

- **Subida:** fica a uma distância d do eixo da prumada, do lado por onde o último trecho chega. A junção gira em torno da prumada para encarar a subida.
  - d sai das peças encaixadas: a junção (do centro até a boca do braço) mais o joelho de 45° (da boca até o vértice), vezes sen 45°.
  - Com a junção 100×50 e o joelho DN 50 do UnMEP, medidos em 02/12 (98,83 + 15,96 mm), d ≈ 81 mm. O vértice do joelho fica 81 mm abaixo do centro da junção.
- **1º L (segue e vira):** estica na direção u até Q = P + a·u, vira 90° em planta e segue por ±v até o pé da subida, a d de C. Pede a > 0 e |b| − d de pelo menos o mínimo de um trecho entre dois joelhos.
- **2º L (vira e segue):** vira 90° na ponta, segue por ±v até alinhar com C e então por ±u até o pé da subida.
  - Serve também com a prumada atrás da ponta (a < 0), em forma de U.
  - Pede |b| de pelo menos o mínimo entre dois joelhos e |a| − d de pelo menos o mínimo antes do joelho do pé.
- **Reto:** com |b| ≤ d e a > 0, a ventilação segue reto. O pé da subida fica na linha da ponta, a d de C, e a junção gira para encarar a subida.
- **Só uma forma cabe:** Enter não troca nada, e o plugin avisa.
- **Prumada no caminho:** nenhum trecho passa pela prumada. Um L que passaria por ela é descartado.
- **Aclive:** todo trecho horizontal novo sobe 1% no sentido da prumada, a partir da cota da ponta.
  - No 1º L e no reto, o primeiro trecho é o próprio tubo clicado, esticado, só se ele já subir pelo menos 1% em direção à ponta.
  - Se subir menos (uma ventilação nivelada desenhada à mão, por exemplo), o primeiro trecho é tubo novo a 1%, ligado por luva. A quebra fica abaixo dos 0,81° de `TracadoRamal.LimiteDeAlinhamentoGraus` (*escolha minha, depois da revisão*).
- **Joelhos:**
  - 90° na virada em planta;
  - no pé, entre o horizontal a 1% e a subida, o ângulo é de 89,43°. Conferir no ensaio que o joelho de 90° das preferências aceita esse ângulo, como já aceita nas alças do One Click (vertical para 1%);
  - no topo, 45° exatos, entre a vertical e o braço da junção.
- **Mínimos entre peças:** medidos nas peças reais, como no One Click (`MinimoAteJuncao`), ou deixados ao Revit, e então "A linha é muito curta" vira a recusa daquele L. A escolha fica com o construtor.

## Montagem e troca de L (escolhas minhas)

- Cada ligação roda num grupo de transações. A montagem é uma transação desfeita por inteiro se qualquer peça falhar, como no Ventilar Ramal.
- **Enter:**
  - desfaz o grupo e monta o outro L. Se o outro L não couber, remonta o atual e avisa;
  - sem ligação montada, não faz nada, como no Ventilar Ramal;
  - confirmar (clique no próximo tubo ou Esc) assimila o grupo. Depois de sair, o Ctrl+Z desfaz uma ligação por vez.
- Confirmar no ensaio que o `PickObject` funciona com o grupo aberto. Se não funcionar, usar outra forma que deixe a prumada inteira de novo.
- **Junção:**
  - é a junção Y de 45° das preferências de roteamento do tipo da prumada;
  - se a primeira regra de junção for um tê, o plugin procura a junção Y mais abaixo na lista e restaura as preferências no fim. É o que o Ventilar Ramal faz ao contrário, em `TeDasPreferencias`;
  - sem junção Y no par de DN (por exemplo 100 × 50), recusa. Não monta junção cheia com redução, a mesma regra do Ventilar Ramal, nem junção com bucha;
  - *escolha minha, depois da revisão:* uma ventilação DN 40 numa prumada sem junção Y no par ×40 é recusada, e o aviso lembra que a VENT-L01 pede ventilação Ø50. O One Click aceita a junção 100×50 com bucha 50×40 (`JuncaoAntecipadaSanitaria`), mas aqui isso fica fora;
  - o código reaproveitado (`JuncaoDaInspecao` e `PrincipalDividida`) aceita redução no braço. O construtor bloqueia isso neste comando.
- **Joelho de 45° direto na junção:** com "Ligação em Conexão" e "Inverter Sentido da Luva", como no Ventilar Ramal e na Criar Inspeção. Família sem esses parâmetros recebe um tubo curto entre as peças, e d cresce.
- **Guardas do Ventilar Ramal:** se a vista ativa mudar, a sessão encerra com aviso.
- **Retorno ao usuário:**
  - depois de cada montagem, a altura e o nível usados aparecem no texto da seleção, na barra de status;
  - as recusas usam `Dialogos.Aviso`, como no Ventilar Ramal.
- **Janela da altura:** no molde de `JanelaInspecao`. Aceita de 0,30 m a 3,00 m, com vírgula, e abre com 1,20 m a cada uso do comando.

## O que já existe e será reaproveitado

- **Cliques e recusas:** o laço de cliques, o gancho de Enter/Espaço e as recusas de `Comandos/VentilarRamal.cs` (`EnterNaSelecao`, `SessaoTracadoRamal.AreaDaVista`, `RecusaVentilacao`, `Dialogos.Aviso`).
- **Sistema de ventilação:** `MontadorVentilacaoRamal.EhDeVentilacao` (hoje privado) e `SistemasDeVentilacao`.
- **Junção a 45° e joelho encaixado direto:** `EncaixeDiretoDaInspecao.Preparar` → `JuncaoDaInspecao.Montar` → `MontadorRamal.PrincipalDividida.MontarEntreTrechos`, usados pela Criar Inspeção e pela Junção Ortogonal 45.
  - **Risco principal:** hoje o tubo que chega sai do vértice para cima (`subida`) e é perpendicular ao tronco. Aqui a subida sai do vértice para baixo e é paralela à prumada.
  - O construtor decide entre generalizar essa classe ou escrever uma irmã. O ensaio no Revit confirma.
- **Coluna vertical:** `PlanoInspecao.EhColuna`, no Core.
- **Espaçamentos:** `EncaminhamentoVentilacao.EspacamentoEntreChegadas` e `MargemNasPontas`, hoje `internal` no Core.
- **Corte da prumada:** `DerivacaoNaPrumada`, como modelo das conferências de tipo, sistema, DN e eixo.
- **Esperas na prumada:** `PrumadaDeDescarga`, por volta das linhas 130–138, onde o One Click usa as esperas da prumada de esgoto antes de cortar.
- **Ensaio nativo:** `tests/nativo/ventilar-ramal`, com sonda, executor e leitura do joelho.

## Ícone

- *Escolha minha:* o pedido para o ImageGen vai em `src/TrichesMEP.Hidro/Icons/originais/conectar-prumada.prompt.md`, no molde de `tracar-ramal.prompt.md`.
  - O Tê aprovado (`originais/te.png`) é a referência de material.
  - A geometria vem da imagem do usuário: prumada cinza com junção azul a 45° descendo para a direita, joelho de 45° encaixado e um tubo de ventilação cinza menor subindo paralelo, perto da prumada.
- A imagem do usuário fica fora do git, em `.local`, porque pode ter vindo de terceiros. O README dos ícones registra que não se extraem ícones de outro plugin.
- O usuário roda o pedido no Codex. O PNG vai para `originais/conectar-prumada.png`, e `tools/preparar-icones.ps1 -SomenteAmpliados` gera os tamanhos. Até lá, o item usa `ventilar-ramal`.

## Como conferir

- **Core, com testes:**
  - os três traçados (1º L, 2º L e reto);
  - prumada atrás da ponta;
  - desvio lateral menor que d;
  - trechos curtos, que dão recusa;
  - aclive de 1% em cada trecho;
  - escolha do nível;
  - subida da altura com conexões perto e com o topo perto;
  - lado ocupado por outra ligação;
  - escolha da espera: vale a mais baixa que serve. Não servem espera abaixo da altura pedida, de outro DN, com braço para cima e tê;
  - L que passaria pela prumada.
- **Loader:** a faixa com a lista Ventilação, os dois itens e o proxy; larguras e enquadramento; o `empacotar.ps1` aceitando a faixa nova.
- **Linha de base de 16/12:** Core 1061, Loader 114 e add-in 125, todos passando.
- **Ensaio no Revit 2023 pela Ponte,** numa cópia de QA, com recibo e depois da autorização do usuário para a sonda:
  - prumada DN 100 e ponta DN 50 do Ventilar Ramal: 1º L, 2º L e reto;
  - Enter de ida e de volta;
  - segunda ventilação na mesma prumada (sobe 3 DN);
  - prumada atrás da ponta (U);
  - recusas sem nada no modelo: contagem de elementos e prumada intacta;
  - planta e 3D ortográfica;
  - junção e joelho encaixados com a subida paralela, e o ângulo do joelho do pé;
  - um modelo cujo joelho tenha "Ligação em Conexão". A cópia do Urbitá usada em 25/11 não tinha esse parâmetro, e o encaixe direto não foi testado lá. Testar também uma família sem ele, com o tubo curto entre as peças;
  - segunda ventilação chegando pelo mesmo lado: começa pelo L do lado livre, ou recusa;
  - prumada de outro sistema de ventilação: liga, e o recibo registra o sistema de cada lado antes e depois;
  - espera livre que serve (liga sem cortar), espera abaixo da altura pedida (aviso com a cota) e espera do outro lado, sem L que chegue (recusa);
  - Ctrl+Z depois de sair.
- A prumada pode ser criada na transação desfeita da sonda, como na sonda das alças em 02/12.

## Fica para o construtor

- Generalizar `EncaixeDiretoDaInspecao` ou escrever uma irmã para a subida paralela.
- Como achar a prumada inteira (tubos verticais colineares ligados por conexões) e as conexões perto da altura.
- A medida das peças e os mínimos entre joelhos.
- Como achar as esperas na prumada, medir o braço da espera e identificar o lado ocupado por outra ligação.
- A troca de L, se o `PickObject` não aceitar o grupo aberto.
- Os ajustes da faixa, por analogia com Criar Junções.
- Os nomes e o lugar das classes novas: geometria no Core, montagem no add-in.
