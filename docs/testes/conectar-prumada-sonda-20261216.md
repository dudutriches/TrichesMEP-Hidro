# Conectar Prumada: ensaio no Revit pela Ponte (16/12/2026)

O ensaio rodou no Revit 2023 (23.0.10.18) pela Ponte Claude, com a sonda `tests/nativo/conectar-prumada/Sonda.cs` e o executor `rodar.ps1`.

- **Modelo:** cópia nova de `qa-hidro-20261120/leitura-urbita/Urbita-base.rvt`, aberta em segundo plano e fechada sem salvar. O projeto que já estava aberto no mesmo Revit não foi tocado.
- **Isolamento:** cada caso roda dentro de um `TransactionGroup`, que é desfeito no fim.
- **Restauração:** confirmada nas duas rodadas (`restaurado=true`, 26974 → 26974 elementos).
- **Recibos:** `.local/ensaios-revit/conectar-prumada/20261216-r1.json` e `20261216-r2.json`, numa pasta ignorada pelo git.

## O que a cópia tinha

- **Tipo do tubo e da prumada:** `UnMEP - PVC Esgoto Série Normal`.
- **Junções, nesta ordem:** `SN_Te_Juncao`, `SN_Te`, `SN_Juncao`, `SN_Te de Inspecao`, `SN_Juncao Invertida`, `SN_Juncao Dupla`.
- **Junção usada:** `SN_Te_Juncao`, com o braço 45° para baixo.
- **Joelhos:** `SN_Joelho 45_90`. O de 45° tem "Ligação em Conexão" na instância, e não no tipo.
- **Sistemas de ventilação:** um só da classe Vent, o `1.4_Esg. Ventilação`, que a sonda usou. O caso `outro-sistema` cria uma cópia dele, a `QA-2`. Pelo nome, o plugin também aceita o `UnMEP Aqua - Bypass/Ventilação/Barrilete` e o `UnMEP Slope - Ventilação`, mas a sonda não os usou.
- **Níveis perto do de ensaio:**

  | Nível | Posição |
  |---|---|
  | NÍVEL CANTEIRO - FASE 0 | o de ensaio |
  | NÍVEL ESTACIONAMENTO CANTEIRO - FASE 1 | 0,06 m acima, pavimento |
  | CANTEIRO - FASE 1 | 0,36 m acima, pavimento |
  | NÍVEL ESCRITÓRIO - FASE 0 | 2,16 m acima |

  Sem a regra de 16/12 (um nível abaixo da altura pedida não é teto), toda ligação nesse pavimento seria recusada.

## Resultado da rodada r2 (final, binários 0.3.1.1602 de `accf177`)

Passaram 21 casos e 1 ficou "não testado". Não houve nenhuma falha.

| Caso | Resultado |
|---|---|
| `l1-planta` | Forma SegueEVira (0 de 2). Junção a 1,20 m, medida no modelo. Topo a 45°, pé a 89,427°, subida no prumo. Tubo clicado esticado a 1%, sem luva. Prumada em 2 trechos, no mesmo eixo e DN. |
| `l2-planta` | ViraESegue. Os dois horizontais a 1%. |
| `troca-de-l` | Forma 0, forma 1 e forma 0 de novo. Mesmas contagens. A prumada voltou inteira depois de cada desfazer. |
| `reto-3d` | Reto, a única forma, em vista 3D. |
| `u-atras` | ViraESegue, com a junção do lado +u. |
| `segunda-mesma-prumada` | A 1ª junção a 1,20 m, no lado (0, −1). A 2ª subiu para 1,50 m, no lado livre (−1, 0). |
| `luva-perto` | Prumada com luva a 1,25 m. A junção subiu para 1,55 m. |
| `espera-serve` | O pedido de 1,40 m ligou na espera, sem corte novo. O de 1,30 m também ligou na espera, que fica a 1,40 m. |
| `espera-abaixo` | Aviso "Há uma espera livre na prumada a 0,90 m, abaixo da altura pedida. Para usá-la, informe 0,90 m.". Corte a 1,20 m. |
| `espera-sem-L` | Recusa "Nenhum L chega à espera livre a 1,20 m sem passar pela prumada.". O modelo ficou intacto. |
| `outro-sistema` | Ligou. Prumada e tubo ficaram cada um no seu sistema e na sua rede. |
| `recusas:prumada-dn40` | "A prumada (DN 40) é menor que a ventilação (DN 50).". Modelo intacto. |
| `recusas:ponta-descendo` | "A ponta livre está abaixo da outra ponta: a ventilação desceria até a prumada.". Modelo intacto. |
| `recusas:nada-cabe` (a = −30, b = 600) | "Nenhum L cabe entre a ponta e a prumada: afaste ou aproxime a ponta.". Modelo intacto. |
| `recusas:dn40-sem-y40` | Recusa citando a VENT-L01. Modelo intacto. |
| `recusas:ponta-alta` (ponta a 1,10 m) | "A ponta está alta demais para ligar a 1,20 m: aumente a altura.". Modelo intacto. |
| `diagonal` (tubo a 30°) | Montou como o `l1-planta`, sem a recusa "deslocaria o eixo". |
| `luva-na-ponta` (tubo a 0%) | Luva de Correr entre o tubo a 0% e o trecho a 1%. |
| `reto-2pc` (tubo a 2%) | Pé a 88,854°. |
| `l1-espelho` (b = −500) | Como o `l1-planta`, com a junção do outro lado (0, +1). |
| `nivel-auxiliar` | Com um pavimento criado 50 mm acima do piso, montou a 1,20 m. |
| `tomada-no-corpo` | Não testado: o tipo do Urbitá não tem preferência de roteamento para tomada. |

## Redes depois da ligação

Quando o tubo e a prumada são do mesmo tipo de sistema, o Revit funde as duas redes numa só:
- **Com corte:** ficou o id da rede do tubo, em todos os casos. Por isso, o nome da rede da prumada pode virar o do ramal.
- **Na espera:** ficou o id da rede da prumada.

Quando os tipos são diferentes, não há fusão, e cada lado mantém o seu sistema e a sua rede.

## Defeito achado e corrigido

Na r1 (binários 0.3.1.1601 de `c820138`), todo corte com tubo e prumada do mesmo tipo de sistema foi recusado: "O Revit não manteve as duas metades na rede original da principal.". A conferência veio da Junção Ortogonal e exigia que a prumada mantivesse o id da rede original. Com a fusão, isso não acontece.

Correção (`73ec89a`): com o mesmo tipo de sistema, a referência passa a ser a rede da metade mantida depois da ligação, e as duas metades têm de acabar nela. Com tipos diferentes, a referência continua a rede original.

A r1 também mostrou cinco calibragens da sonda, corrigidas em `accf177`:
- a ponta livre original da prumada contava como porta livre nova;
- a checagem de rede não aceitava a fusão;
- `Level.Create` usa a cota de `ProjectElevation`;
- a `ponta-alta` a 0,25 m esbarrava no pavimento a 0,36 m;
- `nada-cabe` com b = 100 cabia na forma Reto.

## Não testado

- **Modelo com "Ligação em Conexão" no tipo do joelho:** não foi separado nenhum para esta rodada.
- **Tomada no corpo da prumada:** o tipo do Urbitá não tem preferência de tomada.

## Fica para o ensaio interativo (Task 8)

Feito em 16/12 com a r14: [conectar-prumada-r14-20261216.md](conectar-prumada-r14-20261216.md).

- Pelo botão, com o pacote instalado:
  - clique, Enter, Esc e a mudança de vista;
  - um Desfazer por ligação;
  - o `PickObject` com o grupo aberto.
- Ver como as peças ficam na vista: bolsa e ponta do joelho de 45°.
