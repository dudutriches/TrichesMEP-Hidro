# Traçado contínuo — desenho aprovado

14/11/2026, branch `feat/tracado-robustez`. Complementa o [escopo do traçado interativo](2026-11-13-tracado-interativo-design.md), cuja regra "o clique no modelo fixa o ponto; só a confirmação explícita cria" muda aqui.

## Pedido

O usuário quer que o Traçar Ramal continue ativo depois de criar o trecho, seguindo da ponta nova, para não reabrir o comando e escolher o tubo de novo a cada trecho. Hoje Enter e "Confirmar" criam e encerram; só o botão "Confirmar e continuar" segue. No log do plugin de 14/11 o usuário fixa, confirma pela barra e a sessão fecha.

## Abordagens consideradas

- **Só Enter e "Confirmar" criam e seguem.** Menor mudança; o clique continua só fixando. Recusada pelo usuário: o fluxo dele é de clique.
- **O segundo clique também cria (escolhida pelo usuário).** Fluxo só com o mouse. Entre os dois cliques a rota fica congelada e visível, e Espaço ainda troca a rota. Custo: um clique a mais por engano cria um trecho.
- **Um clique cria direto, sem fixar.** Mais rápida, mas some a conferência da rota fixada e o "Ajustar destino". Não oferecida.

## Comportamento

- Destino móvel: igual a hoje. Clique esquerdo fixa e prende na ponta capturada; botão direito fixa o ponto sem prender.
- Destino fixado: clique esquerdo na planta, Enter ou "Confirmar" criam o trecho. Sem ligação a uma ponta, a sessão segue da ponta final real (reobtida por ID), com a prévia móvel. Ligado a uma ponta capturada, não sobra ponta livre: a sessão encerra como hoje e a faixa mostra o que foi criado.
- Só Esc e "Encerrar" saem sem criar. Os trechos criados ficam; cada um é um passo de Desfazer.
- O botão "Confirmar e continuar" sai da barra, e a ação `Continuar` sai do código.

## Escolhas do implementador (o usuário pode corrigir)

- Só o clique esquerdo cria. O direito, com o destino fixado, não faz nada: no Revit o botão direito abre o menu com "Cancelar", e criar um tubo nesse gesto surpreenderia.
- O segundo toque de um clique duplo não cria: a mensagem de clique duplo continua ignorada, e um clique duplo só fixa. O terceiro toque de um clique triplo é um clique novo e cria, se a fixação já foi processada.
- Um clique que chega com outra ação ainda pendente continua descartado: dois cliques mais rápidos que o processamento do primeiro só fixam.
- A faixa diz "Clique ou Enter cria e segue" e, com ponta capturada, "Clique ou Enter liga e encerra". A barra diz "Destino fixado · clique de novo ou Enter para criar".
- Ctrl+Z durante a sessão continua encerrando o traçado com aviso, porque o modelo muda. Desfazer o último trecho sem sair fica fora.

## Fora do escopo

- Escolher uma nova origem sem sair depois de ligar a uma ponta. Entra no pedido seguinte, ligar caixa sifonada e ralo a uma tubulação, onde a ligação vira o caso comum.
- Ligar aparelhos, junções em tubo existente e reduções.

## Provas

- Offline: teste Core da regra do clique e dos textos da faixa.
- Nativo, com entrada real, no pacote r38: dois cliques criam e a sessão segue da ponta nova; Enter e "Confirmar" criam e seguem; ligação a ponta capturada encerra; clique duplo só fixa; botão direito com destino fixado não cria; Esc depois de criar mantém os trechos; um passo de Desfazer por trecho.

## Deixado ao implementador

- A regra que converte o clique em confirmação fica no estado do traçado, em Core, para ser testada sem o Revit.
