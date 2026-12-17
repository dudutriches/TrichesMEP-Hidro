# Ícones: peso igual no menu Ferramentas MEP e desenho próprio da Ventilação

Desenho curto aprovado pelo usuário em 17/12/2026 ("aprovo, mas qualquer coisa faz o menu em 3 colunas"). Ao escolher a execução, o usuário pediu também o menu em 3 colunas ("pode executar de forma nativa, e faça 3 colunas"). Ao ver o primeiro rascunho do ícone da Ventilação, visto de cima e com ondas, pediu "bota vista frontal e sem os traços verdes".

## Intenção

- O usuário vê tamanhos diferentes entre os 24 itens do menu Ferramentas MEP. O preparo encaixa o lado maior de cada desenho em 42,6 dos 44 DIP do menu. Por isso os desenhos largos e baixos (Conectar, Tê, Aparar, com cerca de 43 × 30 DIP) parecem menores. Os compactos (Girar, Cotovelos, Extensão, Apagar Sistema, com cerca de 40 × 43 DIP) chegam ao dobro de tinta: de 436 a 917 DIP².
- O botão Ventilação usa o mesmo desenho do item Ventilar Ramal. O usuário quer um desenho próprio, inspirado na foto de um terminal de ventilação (chapéu com aletas) que enviou.

## Objetivos e limites

- Objetivo: os itens do menu Ferramentas MEP com o mesmo peso visual.
- Objetivo: um ícone próprio para o botão Ventilação, no estilo dos ícones do Hidro.
- Objetivo: o menu Ferramentas MEP em 3 colunas.
- Fora do escopo:
  - as listas Ventilação e Criar Junções;
  - o quadro de 44 DIP e a altura das linhas;
  - os PNGs de 16 e 32 px dos itens do menu, porque o menu usa só a arte de 128 px.

## Abordagens

1. **Encolher os desenhos grandes.** É a escolhida pelo usuário. Cada desenho com mais tinta que o Tê encolhe até cerca de 600 DIP² no quadro do menu, e nenhum cresce. Cabe no quadro atual e muda só o PNG de 128 px.
2. **Aumentar os desenhos pequenos.** Exigiria um quadro de cerca de 56 DIP e linhas mais altas, e o menu cresceria uns 25%.
3. **Mesma bitola de tubo em todos os desenhos.** Exigiria recompor quase todas as artes.

O usuário tinha deixado as 3 colunas como plano B e, ao escolher a execução, pediu que entrassem já.

## Desenho

### Menu Ferramentas MEP

- **Fator de cada ícone:** min(1, √(600 / área de tinta)).
  - A área é medida nos PNGs de 128 px de 17/12, contando os pixels com alfa acima de 40, em DIP² no quadro do menu.
  - O quadro é de 44 DIP; nos cotovelos verticais, de 57,2 DIP.
  - Fatores de 0,99 ou mais ficam em 1.
- **Famílias com o fator da peça base:**
  - Tê, Alinhar Ramal e Aparar Ramal, junto com as versões de declividade;
  - Girar 45°, 90° e 180°;
  - Cotovelo para Cima e Cotovelo para Baixo, para a boca continuar registrada no mesmo ponto.
- **Fatores:**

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

- **Onde o fator é aplicado:** `tools/preparar-icones.ps1`, numa tabela, só no tamanho de 128 px.
- **Dica expandida:** ela mostra a mesma arte de 128 px, então o desenho também fica menor ali.

### Menu em 3 colunas

- **Divisão:** as colunas guardam grupos inteiros, na ordem do menu. Entre as divisões possíveis nos separadores, vale a que deixa a coluna mais alta com a menor altura. Hoje isso dá Conectar | Ramal | Conexões e Sistema: a coluna mais alta tem 10 linhas, contra 14 nas 2 colunas de hoje. A regra é escolha do construtor, não do usuário.
- **Falta de espaço:** se as 3 colunas não couberem na largura útil do monitor, o menu volta às 2 colunas de hoje, pela regra atual. Se nem 2 couberem, volta a 1 coluna com rolagem, como já acontece.
- **Código:** muda o Loader, no painel `ColunasMenuMep` (uma lista de quebras no lugar da quebra única) e no `OrganizarMenu` de `ImagensFaixa.cs`. A instalação precisa atualizar o Loader.

### Ícone da Ventilação

- **Peça:** o terminal da foto, com corpo cilíndrico, 4 aletas em disco com folga entre elas e o chapéu cônico no topo.
- **Material:** PVC azul do Tê, encaixado num tubo cinza curto que sobe.
- **Vista:** frontal, como a foto, sem ondas de ar (pedido do usuário no primeiro rascunho). A câmera fica a 8° de elevação, o ângulo medido na foto, e não a 28°, como no Conectar Prumada.
- **Traçador:**
  - O desenho sai do mesmo traçador 3D do Conectar Prumada.
  - O script passa a se chamar `tools/desenhar-icones-3d.ps1` e recebe o nome do ícone (`conectar-prumada` ou `ventilacao`).
  - A arte do Conectar Prumada tem de sair igual à atual.
- **Arte e tamanhos:** a arte fica em `src/TrichesMEP.Hidro/Icons/originais/ventilacao.png`. Os tamanhos de 16, 32 e 128 px saem de `tools/preparar-icones.ps1 -SomenteAmpliados`.
- **Faixa:** em `faixa.json` e `faixa-padrao.json`, o botão Ventilação passa a usar `ventilacao`. O item Ventilar Ramal continua com `ventilar-ramal`.

## Escolhas deixadas ao construtor

- As proporções do terminal e o enquadramento, conferidos a 52 DIP na faixa e a 16 px.
- Se 4 aletas ficarem ilegíveis a 52 DIP, usar 3 e avisar o usuário.

## Verificação

- Testes do Loader, inclusive a divisão em 3 colunas e a volta a 2 quando não cabem, e `tools/verificar.ps1`.
- Prancha antes e depois do menu, e prévia do botão para o usuário.
- No Revit, só com pacote novo e a pedido do usuário.
