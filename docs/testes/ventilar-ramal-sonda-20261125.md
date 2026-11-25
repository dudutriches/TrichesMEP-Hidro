# Ventilar Ramal: ensaio no Revit pela Ponte (25/11/2026)

O ensaio rodou no Revit 2023 (23.0.10.18) pela Ponte Claude, com a sonda `tests/nativo/ventilar-ramal/Sonda.cs` e o executor `rodar.ps1`.

- **Modelo:** cópia nova de `qa-hidro-20261120/leitura-urbita/Urbita-base.rvt`, aberta em segundo plano e fechada sem salvar.
- **Isolamento:** os casos rodam dentro de um `TransactionGroup`, que é desfeito no fim.
- **Restauração:** confirmada em todas as rodadas (`restaurado=true`, 26974 → 26974 elementos).
- **Recibos:** ficam em `.local/ensaios-revit/ventilar-ramal/`, pasta ignorada pelo git.

## O que a cópia tinha

- **Tipo do ramal:** `UnMEP - PVC Esgoto Série Normal`.
- **Junções, nesta ordem:** `SN_Te_Juncao`, `SN_Te`, `SN_Juncao`, `SN_Te de Inspecao`, `SN_Juncao Invertida`, `SN_Juncao Dupla`.
- **Curva usada:** `SN_Joelho 45_90`.
- **Sistema de ventilação:** um só, `1.4_Esg. Ventilação`.

## Resultado da rodada 0.3.0.2 (final)

| Caso | Resultado |
|---|---|
| DN 100 a 1%, planta | `Te_Juncao` (Tee), joelho 45,000°, aclive 1,000%, DN 50, sistema Vent, 3 ligações |
| Troca de lado, ida e volta | igual, lado −1 e depois +1 |
| DN 100 a 1%, 3D ortográfica | igual ao de planta |
| DN 50 a 2%, desenhado subindo | boca a 45,561°, joelho 45°, aclive 1%, DN 50 |
| Clique a 60 mm da ponta | recusado, modelo intacto |
| Clique a 80 mm de um joelho existente | recusado (folga da ponta), modelo intacto |
| Junção Y (`SN_Juncao`) promovida a 1ª regra | monta com `Te_Juncao`; ordem das regras igual à de antes |
| Tipo sem nenhuma junção | recusado com o motivo, modelo intacto |
| Dois sistemas Vent | recusado com o motivo, modelo intacto |

Medidas:
- Tubo final: 134 mm de tubo, o que dá 150 mm do centro do joelho até a ponta.
- Trecho a 45°: 84 mm de tubo visível.

As duas medidas provisórias não precisaram de ajuste: a folga do clique e o trecho de 2·DN.

## Defeito achado e corrigido

Na rodada 0.3.0.1 com a `SN_Juncao` em primeiro, o Revit montou essa família forçada a 90°. Ela tem PartType Tee e a lateral a 90°, então passou na conferência geométrica. Isso contraria a decisão de nunca usar junção Y.

Correção: o montador agora recusa a peça cuja família é junção Y e não é tê (`SaidaVentilacaoRamal.EhJuncaoY`, com teste), e tenta a próxima regra. Na rodada 0.3.0.2 o caso passou.

## Fica para o usuário

- Conferir pelo botão, com o pacote instalado: clique, Enter, Tab e Esc em planta e em 3D. A Ponte não aperta teclas.
- Ver como as peças ficam na vista.
