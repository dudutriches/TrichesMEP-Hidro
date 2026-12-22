# Ventilar Ramal — desenho

25/11/2026, branch `feat/ventilar-ramal` (a partir da `main`, `9641c6b`).

## Pedido e por quê

O usuário quer um botão novo no painel **Modelagem** da aba TrichesMEP Hidro para ventilar um **ramal de esgoto traçado à mão que ficou sem ventilação**. Você clica no tubo e o plugin monta, nesse ponto, a saída de ventilação que hoje dá trabalho fazer à mão no Revit: um tê com a boca girada 45° para cima, um joelho e um trecho curto de tubo em aclive. A ligação até a coluna de ventilação continua manual.

## Objetivos, não objetivos e o que seria falha

- Objetivo: em um clique, a saída de ventilação montada com as peças reais das preferências de roteamento do tipo do tubo clicado, do lado escolhido, pronta para o projetista continuar à mão.
- Não objetivo: levar a ventilação até a coluna, conferir as distâncias da NBR 8160 (2 DN e Tabela 1), dimensionar a ventilação pela UHC, ou trabalhar em cortes, elevações e vistas 3D em perspectiva.
- Seria falha, mesmo funcionando: deixar o ramal cortado ou com peças soltas depois de um erro; trocar o tipo, o sistema, o DN ou o eixo do ramal; usar peça que não está nas preferências de roteamento do tipo.

## Abordagens consideradas

- **Montar na hora (escolhida pelo usuário).** O clique já cria as peças reais. Enter troca o lado no próprio modelo. É menos código, e o que aparece na tela já são as conexões verdadeiras. O custo é cada Enter mexer em três ou quatro elementos.
- **Prévia antes de criar.** Desenho sobre a vista e confirmação no clique. Exige bem mais código de desenho, e a prévia do tê inclinado foi a que travou o Revit por 15 minutos (correção do PR #6 ainda não ensaiada). Recusada.
- **Clique seguido de uma janela "Virar lado / OK".** Troca o Enter que o usuário pediu por um botão. Não oferecida.

## Peça montada (decidido com o usuário)

Em corte transversal ao ramal:

```
                 tubo de 15 cm, subindo 1% → ponta livre
            ┌──────────────────→
   joelho  ╱
          ╱  boca do tê a 45°, de lado
      ( ● )  ramal de esgoto
```

- O tê fica **no ponto clicado**, projetado no eixo do tubo.
- A boca do tê é perpendicular ao ramal e fica girada para um dos lados.
- **Joelho de 45° exatos** no fim desse trecho, virando para quase horizontal, para o tubo final sair em **aclive de 1%**, subindo à medida que se afasta do tê. *Escolha minha:* o 1% vem do giro do tê, e não do joelho. A boca fica a cerca de 44,4° da vertical (45,6° acima da horizontal). Assim serve a curva de 45° de ângulo fixo das preferências de roteamento, e nenhum joelho precisa ser ajustado. A conferência do joelho exige 45° ± 0,5°.
- Tubo final de **15 cm**, perpendicular ao ramal em planta, com a ponta livre.
- **Diâmetro da ventilação:** DN 50 quando o ramal é DN 75 ou 100. Ramal DN 40 ou 50 recebe ventilação do mesmo DN. Ramal de outro DN: o plugin recusa com o motivo.
- **Peças:** tê e joelho saem das **preferências de roteamento do tipo do tubo clicado**. Se o tipo não tiver o tê no par de DN (por exemplo 100 × 50), o plugin avisa o motivo e não deixa nada no modelo. Ele não monta um tê cheio com uma redução no lugar do tê de redução.
- **Junção Y antes do tê (decidido com o usuário em 25/11):** se a primeira regra de junção do tipo que serve no DN for uma junção Y, e não um tê a 90°, o plugin procura um tê mais abaixo nas regras do mesmo tipo e usa esse. Se não houver nenhum, recusa com o motivo. Nunca monta a ventilação com junção Y. Ao final da montagem, as preferências de roteamento do tipo ficam exatamente como estavam. A forma de fazer isso fica com o construtor: reordenar dentro da própria transação e restaurar antes do commit, ou outra que não deixe cópia de `PipeType` no modelo.

- **Ajuste de 25/11:** o pedido original era "tê rotacionado + joelho 45º". Por isso o joelho fica em 45° e o 1% sai do giro do tê.

- **Ajuste de 25/11, depois do primeiro uso:** o joelho encaixa **direto na boca do tê**, sem tubo entre eles, com "Ligação em Conexão" e "Inverter Sentido da Luva" em Sim. Era o que o usuário fazia à mão, com o plugin de referência. *Escolha minha:* esses parâmetros são de tipo, então a ferramenta duplica uma vez por projeto o tipo do joelho como `<tipo> - Ligação em Conexão` e não mexe nos outros joelhos. Família sem os dois parâmetros mantém o tubo curto entre o tê e o joelho.

## Uso (decidido com o usuário)

1. Botão "Ventilar Ramal" no painel Modelagem, numa **planta ou numa vista 3D ortográfica** (pedido do usuário em 25/11). Em vista 3D em perspectiva, corte ou elevação, o plugin recusa com o motivo.
2. Clique num tubo de esgoto: a ventilação já entra no modelo.
3. **Enter ou Espaço** (Espaço pedido em 25/11, como no One Click) vira a saída para o outro lado (espelho em relação ao plano vertical do eixo do ramal). Um novo Enter volta.
4. **Clique em outro tubo** confirma a ventilação atual e monta a próxima.
5. **Esc** confirma a última e encerra.
6. Clique recusado (tubo inválido, ou o tê não cabe ali) mostra o motivo e a sessão continua esperando outro clique.

## Escolhas minhas (o usuário pode corrigir)

- **Como os cliques são lidos:** pelo `PickObject` do próprio Revit, num laço do comando, igual à indicação de saída do One Click (`IndicacaoSaida`), que já funciona em planta e em 3D ortográfica. O tubo fica destacado ao passar o mouse, e o Tab alterna entre elementos sobrepostos. Um gancho de teclado, no molde de `IndicacaoSaida.CliqueNaVista`, transforma o Enter num Esc marcado. Esse Esc encerra o `PickObject`, o comando troca o lado e volta a esperar o clique. Um Esc de verdade encerra. A sessão do Traçar Ramal (`ExternalEvent` e `Idling`) fica fora: ela só sabe converter pixel em ponto de planta.
- **Ponto do tê:** o ponto do clique projetado no eixo do tubo. Em 3D, a partir de `Reference.GlobalPoint`. Em planta, onde o Z desse ponto não vale, a projeção é feita em planta sobre o eixo (`ProjecaoCursorRamal.PontoNoEixoEmPlanta`, como em `IndicacaoSaida`).
- **Tipo e sistema dos tubos novos:** o mesmo tipo de tubo do ramal clicado (assim valem as mesmas preferências de roteamento). O sistema é um de ventilação (classificação Vent) do projeto. *Ajuste de 25/11, decidido pelo usuário depois do primeiro uso, num projeto com três sistemas Vent:* quando há mais de um, o comando abre uma lista ao iniciar e o escolhido vale até o Esc. Quando não há nenhum, o comando avisa e não abre.
- **Medidas:** os 15 cm são do centro do joelho até a ponta livre. O trecho a 45° tem o menor comprimento que deixe tubo visível entre o tê e o joelho, a definir no ensaio com as famílias do escritório.
- **Tubos aceitos:** classificação Sanitary, não fixados, fora de grupo, com eixo a menos de 45° da horizontal (a mesma condição de `SaidasDaAlca`). Recusa também quando o tê não cabe: perto demais da ponta do tubo ou de outra conexão.
- **Desfazer:** cada montagem e cada troca de lado é uma transação própria. O Ctrl+Z desfaz um passo por vez, depois de sair da sessão. Durante a seleção o Revit não oferece o Desfazer.
- **Falha no meio:** a montagem roda numa transação que é desfeita por inteiro se qualquer peça falhar. O ramal volta como estava.
- **Nome e ícone:** "Ventilar\nRamal", com o ícone do Traçar Ramal por enquanto. O desenho de um ícone próprio fica para depois.

## O que já existe e será reaproveitado

- Corte do tubo e tê com uma "sonda": `PlumbingUtils.BreakCurve` seguido de `NewTeeFitting` com um tubo provisório na boca, como em `DerivacaoNaPrumada.Criar`, incluindo as conferências de que o ramal manteve tipo, sistema, DN, eixo e vizinhos.
- O tê vem direto do `NewTeeFitting`, como em `DerivacaoNaPrumada.Criar`: a boca precisa sair no DN pedido, senão o plugin recusa. As tentativas de `JuncaoTemporaria` ficam fora (montam tê cheio com redução, copiam exemplares ou duplicam o `PipeType`).
- Joelho: `NewElbowFitting` e a conferência de ângulo no estilo de `ConexoesDaPrevia.ConferirAnguloDoJoelho`, com tolerância de 0,5°.
- Direção da boca perpendicular ao tronco, também em tubo com declividade: a conta de `SaidasDaAlca.Tracar` (ramo `TeInclinadoComJoelho45`) serve de base, com a inclinação de 45,6° acima da horizontal no lugar de 45°. A conferência do lado Revit segue `SaidasDeVentilacaoDaPrevia.Conferir`.
- Seleção em planta e em 3D ortográfica com o gancho de teclado: `IndicacaoSaida.Escolher` e `IndicacaoSaida.CliqueNaVista`, incluindo `SessaoTracadoRamal.AreaDaVista` e `EntradaViewportRamal.LocalizarVista`.
- Botão: `faixa.json`, `faixa-padrao.json` do Loader e o proxy `Cmd_VentilarRamal` em `Proxies.cs` (com os testes de faixa e proxies).

## Fica para o construtor

- O gancho do Enter: aproveitar a classe de `IndicacaoSaida` com um modo para o Enter, ou escrever uma irmã pequena. Só o Enter com o cursor na vista ativa conta, e o Esc do teclado continua encerrando.
- Como trocar o lado: girar o tê em torno do eixo do ramal (cerca de 88,9°, o dobro do giro da boca; não 90° exatos) e refazer o trecho a 45°, o joelho e o tubo de 15 cm, ou trocar o tê. O corte do ramal não deve ser refeito. Usar o que o Revit aceitar, confirmado em ensaio.
- A geometria (pontos e ângulo do joelho a partir do eixo, do ponto, do DN e do lado) vai no Core como função pura, com testes, incluindo ramal com declividade e os dois lados.

## Como conferir

- Testes do Core para a geometria. Testes da faixa e do proxy no Loader.
- Ensaio no Revit pela Ponte, numa cópia de QA, com recibo:
  - ramal DN 100 a 1% e DN 50 a 2%, em planta e em 3D ortográfica;
  - vista 3D em perspectiva (recusada);
  - troca de lado ida e volta;
  - clique perto da ponta (recusado);
  - tipo sem tê de redução (recusado, ramal intacto);
  - Esc;
  - Ctrl+Z depois de sair.
