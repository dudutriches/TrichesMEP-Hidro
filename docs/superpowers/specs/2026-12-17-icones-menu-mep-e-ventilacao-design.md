# Ícones: peso igual no menu Ferramentas MEP e desenho próprio da Ventilação

Desenho curto aprovado pelo usuário em 17/12/2026 ("aprovo, mas qualquer coisa faz o menu em 3 colunas").

## Intenção

- O usuário vê tamanhos diferentes entre os 24 itens do menu Ferramentas MEP. O preparo encaixa o lado maior de cada desenho em 42,6 dos 44 DIP do menu. Por isso os desenhos largos e baixos (Conectar, Tê, Aparar, com cerca de 43 × 30 DIP) parecem menores. Os compactos (Girar, Cotovelos, Extensão, Apagar Sistema, com cerca de 40 × 43 DIP) chegam ao dobro de tinta: de 436 a 917 DIP².
- O botão Ventilação usa o mesmo desenho do item Ventilar Ramal. O usuário quer um desenho próprio, inspirado na foto de um terminal de ventilação (chapéu com aletas) que enviou.

## Objetivos e limites

- Objetivo: os itens do menu Ferramentas MEP com o mesmo peso visual.
- Objetivo: um ícone próprio para o botão Ventilação, no estilo dos ícones do Hidro.
- Fora do escopo:
  - as listas Ventilação e Criar Junções;
  - o quadro de 44 DIP, a altura das linhas, o número de colunas e o código do Loader;
  - os PNGs de 16 e 32 px dos itens do menu, porque o menu usa só a arte de 128 px.

## Abordagens

1. **Encolher os desenhos grandes.** É a escolhida pelo usuário. Cada desenho com mais tinta que o Tê encolhe até cerca de 600 DIP² no quadro do menu, e nenhum cresce. Cabe no quadro atual e muda só o PNG de 128 px.
2. **Aumentar os desenhos pequenos.** Exigiria um quadro de cerca de 56 DIP e linhas mais altas, e o menu cresceria uns 25%.
3. **Mesma bitola de tubo em todos os desenhos.** Exigiria recompor quase todas as artes.

Plano B do usuário: se faltar espaço, o menu passa a 3 colunas. A abordagem 1 não muda a altura do menu, então o plano B não entra agora.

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

### Ícone da Ventilação

- **Peça:** o terminal da foto, com corpo cilíndrico, 4 aletas em disco com folga entre elas e o chapéu cônico no topo.
- **Material:** PVC azul do Tê, encaixado num tubo cinza curto que sobe.
- **Ar:** ondas verdes saindo entre as aletas, como no Ventilar Ramal.
- **Traçador:**
  - O desenho sai do mesmo traçador 3D do Conectar Prumada.
  - O script passa a se chamar `tools/desenhar-icones-3d.ps1` e recebe o nome do ícone (`conectar-prumada` ou `ventilacao`).
  - A arte do Conectar Prumada tem de sair igual à atual.
- **Arte e tamanhos:** a arte fica em `src/TrichesMEP.Hidro/Icons/originais/ventilacao.png`. Os tamanhos de 16, 32 e 128 px saem de `tools/preparar-icones.ps1 -SomenteAmpliados`.
- **Faixa:** em `faixa.json` e `faixa-padrao.json`, o botão Ventilação passa a usar `ventilacao`. O item Ventilar Ramal continua com `ventilar-ramal`.

## Escolhas deixadas ao construtor

- As proporções do terminal, o número de ondas e o enquadramento, conferidos a 52 DIP na faixa e a 16 px.
- Se 4 aletas ficarem ilegíveis a 52 DIP, usar 3 e avisar o usuário.

## Verificação

- Testes do Loader e `tools/verificar.ps1`.
- Prancha antes e depois do menu, e prévia do botão para o usuário.
- No Revit, só com pacote novo e a pedido do usuário.
