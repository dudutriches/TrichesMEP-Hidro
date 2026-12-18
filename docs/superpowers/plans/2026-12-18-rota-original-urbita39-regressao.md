# Regressão sem Revit da montagem original (Urbitá #39)

Data: 18/12/2026. Branch `fix/rota-original-urbita39`, HEAD `c08004e` (Tasks 1–4 e correções da revisão final).
Base de comparação: `origin/main` `f0e0c2b`, a base do branch.

**Situação: falta a decisão do usuário sobre o tempo e as 5 perdas do último trecho.**
- Executivos: nenhum caso perde rota e nenhuma 1ª opção fica pior; 9 casos ganham rota. Layouts oficiais sem diferença.
- Tempo: a mediana de `GeradorImplantacoes.Gerar` nos 69 executivos (fixo) fica 41,5× a da base. O limite do design é 1,5×.
- Último trecho: 5 das 7.363 geometrias perdem a rota, desde o Task 1 (`c61de91`). As correções da revisão não as devolvem.

## Como rodou

- Cores compilados com `dotnet build -c Release`:
  - base: `git archive f0e0c2b`, sha256 `90f303f8…`;
  - novo: este worktree em `c08004e`, sha256 `80384633…`.
- Instrumentos fora do git, em `.local/regressao/`. Entradas lidas da pasta do Codex, sem escrita lá.
  - `regressao-core.ps1`: partes A (layouts oficiais) e C (tomadas).
  - Parte B (executivos): `executivos/CompararT.cs`, cópia de
    `tests/nativo/one-click-modelling/executivos/CompararBanheiros.cs` com o `Stopwatch` em volta de `Gerar` (5 execuções
    por caso, vale a mediana, com aquecimento) e os critérios da ordem de cada opção lidos por reflexão.
    Base e novo rodam em sequência, na mesma sessão.
  - `ultimo-trecho/`: cópia de `Comparar.cs`, `rodar.sh`, `analisar.py` e `lista163.txt` de
    `executivos-core-7100\ultimo-trecho`. Roda 7.363 geometrias por Core.

## Suítes

No HEAD `c08004e`: Core 1147/1147, Loader 125/125, add-in 127/127 (`dotnet test`) e UI 169/169
(`node --test "tests/ui/*.test.mjs"`).

## Layouts oficiais (A)

Sem diferenças entre base e novo: principal 0/720, complementar 0/390, regressao13 0/18.

## Executivos, 69 banheiros (B)

- Modo livre: iguais, os 69 têm rota na base e no novo.
- Modo fixo (destino executivo):

| | urbita53 | casos16 |
|---|---|---|
| com rota: base → novo | 34 → 41 | 4 → 6 |
| perderam rota | 0 | 0 |
| 1ª opção pior pela ordem | 0 | 0 |
| ganharam rota | 7 (#8, #29, #30, #32, #37, #45, #47) | 2 (#7, #9) |
| 1ª opção mudou e melhorou | 34 | 4 |
| casos com "bacia ventilada pela caixa" | 40 (111 opções) | 6 (14 opções) |
| 1ª opção é "bacia ventilada pela caixa" | 37 | 6 |
| 1ª opção com pendência nova | 0 | 0 |

- Ganhos de rota com déficit de bolsas: urbita53 #8 (85 mm) e #45 (12,5 mm).
- "Mesmo ramal, aproximação curta/longa na espera" some nos urbita53 #5 e #6. Nos dois, a nova 1ª é melhor pela ordem.
- Perna curta da bacia nas opções sem tê (125 opções): menor trecho mínimo de 55,0 mm, p10 93,0 mm (urbita53 #43, #35,
  #36, #26, #27; casos16 #4). Só o Revit diz se monta.
- No #39, o "V" deixou de ser opção própria: as voltas antecipadas devolvem a reta e o V com o mesmo nome, e
  `GeradorImplantacoes` deixa o V (ou a outra reta) como `Reserva` de montagem da reta.

## Tomadas (C)

- `ConferirTomadas` volta null em todas as opções novas.
- urbita53-fixo: com rota 34 → 41, 51 casos mudam; casos16-fixo: 4 → 6, 15 casos mudam; livres: 0 mudam.
- As 111 + 14 opções "fora da regra" do instrumento são as "bacia ventilada pela caixa", sem tomada própria da bacia, como
  a opção pede. A tomada da caixa está dentro da regra em todas.

## VENT-L03

- Com coluna: a inflexão para a coluna fica a pelo menos o topo das peças selecionadas + 150 mm, e a bacia está entre elas.
  Atende.
- Sem coluna: a espera sobe uma altura fixa e não olha o topo das peças, igual à opção com tê. Fica como pendência.

## Último trecho, 7.363 geometrias

- `PlanejadorSanitario.Gerar` com caixa DN 40/50/75, bacia e coletor DN 100 sorteados, mais a lista das 163 curtas.
- Métrica de `analisar.py`: melhor (curvas, comprimento) entre as opções que cabem (folga ≥ 9,6 mm). Não é a ordem do
  `GeradorImplantacoes`.

| grupo | geometrias | perdeu rota | ganhou rota | melhor: melhor / igual / pior | opções: base → novo |
|---|---|---|---|---|---|
| dn40-f40 | 800 | 1 | 10 | 265 / 131 / 18 | 912 → 4.631 |
| dn40-f500 | 800 | 0 | 3 | 303 / 163 / 3 | 1.044 → 6.288 |
| dn50-f40 | 2.000 | 1 | 53 | 933 / 109 / 7 | 2.200 → 22.574 |
| dn50-f500 | 2.000 | 1 | 14 | 1.131 / 78 / 3 | 2.612 → 30.062 |
| dn75-f40 | 800 | 0 | 32 | 370 / 45 / 4 | 888 → 9.409 |
| dn75-f500 | 800 | 2 | 4 | 472 / 21 / 0 | 1.053 → 12.547 |
| lista163 | 163 | 0 | 1 | 120 / 14 / 0 | 229 → 3.213 |
| **total** | **7.363** | **5** | **117** | **3.594 / 561 / 35** | **8.938 → 88.724** |

- Nenhuma opção que não cabe (folga < 9,6 mm), nem na base nem no novo.
- O crédito só onde a rota sem ele não fecha deixa 18 geometrias com as mesmas opções da base.
- "Melhor pior" (35): a melhor (curvas, comprimento) da base some; 32 ficam com as mesmas curvas e de 7 a 206 mm a mais.
- **As 5 que perdem a rota** (ids de `rodar.sh`: grausCaixa bx by bz dx dy dz grausDestino). Na base, as 5 tinham "caixa na
  lateral". A recusa citada é a do lado que a base usava.

| caixa | id | base | recusa no novo |
|---|---|---|---|
| DN 40 | `135 -866.938 6.213 348.229 -842.984 663.649 -45.591 135` | lado B, 8 curvas | sem espaço para aproximar os eixos das duas bocas com curvas de 45° |
| DN 50 | `45 2.601 136.472 446.666 1202.288 1007.239 -49.678 0` | lado B, 9 curvas | sem espaço para aproximar os eixos das duas bocas com curvas de 45° |
| DN 50 | `270 -637.851 783.776 333.865 -425.82 1172.871 -77.822 270` | lado A, 10 curvas | o traçado de chegada interfere em outra tubulação proposta |
| DN 75 | `180 646.473 271.856 401.576 177.487 929.399 -57.081 90` | lado B, 11 curvas | faltam 1,1 cm de queda neste traçado |
| DN 75 | `270 764.278 -100.574 371.333 -833.749 196.163 -61.968 0` | lado B, 9 curvas | faltam 0,3 cm de queda neste traçado |

  A sonda não diz se a rota da base montava no Revit. Ela pode contar com a porta lateral descendo com o ramal da caixa,
  o que o Task 1 corrigiu.

## Tempo de `GeradorImplantacoes.Gerar`

Mediana de 5 execuções por caso, em ms, nos 69 executivos; base e novo medidos em sequência na mesma sessão.

| modo | base: mediana, p90, soma | novo: mediana, p90, soma | novo ÷ base: mediana, p90, soma |
|---|---|---|---|
| fixo | 4,5 / 135,4 / 3.622 | 187,6 / 2.615,0 / 40.840 | **41,5×** / 19,3× / 11,3× |
| livre | 0,9 / 1,3 / 63 | 0,7 / 1,8 / 69 | 0,80× / 1,47× / 1,09× |

- A mediana da base é baixa porque 31 dos 69 casos fixos não têm rota na base e são recusados em poucos ms.
- Por grupo (fixo): com rota nos dois (38) 9,8× (23 → 571 ms); recusa nos dois (22) 1,2×; ganhou rota (9) 4,9×.
- Máximo por chamada: base 0,61 s; novo 3,7 s.
- As opções sobem de 79 para 265 nos 69 fixos. O add-in ventila cada cenário, e esse custo não está medido aqui.
- A limitação do design (antecipada, compacta e tê depois do joelho só com `RecuoCurva45Mm`) foi medida antes: 5,0× e 2
  pioras novas nos executivos (urbita53 #31 e #48). Ficou fora do branch.

## Para decidir (usuário)

1. Aceitar o tempo: sem piora nos executivos e com 9 rotas a mais, mas cerca de 10× mais lento nos casos com rota.
2. Último trecho: decidir se as 5 geometrias acima são piora real ou correção. Antes, ver no Revit se a rota da base
   montava.
