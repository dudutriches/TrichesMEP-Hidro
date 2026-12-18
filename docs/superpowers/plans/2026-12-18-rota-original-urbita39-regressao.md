# Regressão sem Revit da montagem original (Urbitá #39)

Data: 18/12/2026. Branch `fix/rota-original-urbita39`, HEAD `c910b56` (Tasks 1–4).
Base de comparação: `origin/main` `f0e0c2b`, a base do branch.

**Situação: BLOQUEADO, pelo tempo e por uma piora no último trecho.**
- Tempo: a mediana de `GeradorImplantacoes.Gerar` nos 69 executivos fica 52,9× a da base. O limite é 1,5×.
- Com a limitação do design, o tempo cai para 5,0×, mas surgem 2 pioras nos executivos.
- Sem a limitação, os executivos não pioram: nenhum caso perde rota e nenhuma 1ª opção fica pior. Layouts oficiais
  sem diferença.
- No último trecho, 5 das 7.363 geometrias perdem a rota, desde o Task 1 (`c61de91`).
- A decisão volta ao usuário.

## Como rodou

- Cores compilados com `dotnet build -c Release`:
  - base: `git archive f0e0c2b` em `.local/regressao/base-src`, sha256 `90f303f8…`;
  - novo: este worktree em `c910b56`, sha256 `9cba9851…`.
- Instrumentos em `.local/regressao/` (ignorado pelo git). Entradas lidas da pasta do Codex, sem escrita lá.
  - `regressao-core.ps1`: cópia de `TrichesMEP-Hidro-one-click\.local\ensaios-revit\regressao-core.ps1`, com o Core e a
    pasta de saída por parâmetro. Roda as partes A (layouts oficiais) e C (tomadas).
  - Parte B (executivos): `executivos/CompararT.cs`, cópia de
    `tests/nativo/one-click-modelling/executivos/CompararBanheiros.cs` com dois acréscimos:
    - o `Stopwatch` em volta de `GeradorImplantacoes.Gerar`, com 5 execuções por caso (vale a mediana) e um
      aquecimento do JIT antes;
    - os critérios da ordem de cada opção (déficit, redução, drenagem e custo), lidos por reflexão como o
      `GeradorImplantacoes` os calcula.
    - A saída tem os campos de `CompararBanheiros` e mais esses.
  - `ultimo-trecho/`: cópia de `Comparar.cs`, `rodar.sh`, `analisar.py` e `lista163.txt` de
    `executivos-core-7100\ultimo-trecho`. Lá, `congelar.sh` passa a receber a DLL em vez de compilar.
    Roda 7.363 geometrias por Core.
- `chcp 65001` em todos os programas de console.

## Suítes (Step 1)

No HEAD `c910b56`:
- Core 1144/1144;
- Loader 125/125;
- add-in 127/127 (`dotnet test`);
- UI 169/169 (`node --test "tests/ui/*.test.mjs"`).

## Layouts oficiais (A)

Sem diferenças entre base e novo:
- principal: 720 linhas, 0 diferentes;
- complementar: 390 linhas, 0 diferentes;
- regressao13: 18 linhas, 0 diferentes.

Pendência adiada (a), a rota com tê da caixa DN 75 com 13–18 UHC (`MinimoDoTeAteJuncao` 153 → 165): nenhum caso mudou.
Nos executivos e no último trecho, a caixa não tem `UhcInformada`. A carga fica em 2 UHC e a ventilação em DN 40, então
esse mínimo não muda ali.

## Executivos, 69 banheiros (B)

### Modo livre

Iguais: os 69 têm rota na base e no novo.

### Modo fixo (destino executivo)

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

- A melhor opção com tê, sem as "bacia ventilada pela caixa", também nunca fica pior que a 1ª da base:
  - melhor em 37 casos e igual em 1;
  - 8 ganharam rota com tê.
- Ganhos de rota com déficit de bolsas:
  - urbita53 #8: 85 mm, na "bacia ventilada pela caixa";
  - urbita53 #45 e #47: 12,5 mm.
- Mudanças da 1ª opção, todas melhores pela ordem (lista completa em `.local/regressao/executivos/lista-mudancas.txt`):
  - 15× "caixa na lateral, bolsas aproximadas" → a mesma com "bacia ventilada pela caixa";
  - 7× "caixa na lateral" → a mesma com "bacia ventilada pela caixa";
  - 3× "caixa na lateral, bolsas aproximadas" → "caixa na lateral, bacia ventilada pela caixa";
  - 6× "lado X" → "caixa na lateral[, bolsas aproximadas], bacia ventilada pela caixa";
  - 2× "Mesmo ramal, aproximação curta na espera" → "caixa na lateral, bacia ventilada pela caixa" (urbita53 #5 e #6);
  - 1× "caixa em linha" (com redução) → "caixa na lateral, bolsas aproximadas, bacia ventilada pela caixa" (casos16 #4);
  - 1× "caixa na lateral" → "caixa na lateral, bolsas aproximadas, bacia ventilada pela caixa";
  - 3 só com tê (urbita53 #9, #10 e #11): mesmo nome, 1 curva a menos no total e drenagem menor.
- "Mesmo ramal, aproximação curta/longa na espera" some nos urbita53 #5 e #6: 2 + 2 opções na base, 0 no novo.
  Nos dois, a 1ª nova é melhor pela ordem.
- Pendência adiada (b), perna curta da bacia nas opções sem tê (125 opções):
  - menor trecho da perna da bacia: mínimo 55,0 mm, p10 93,0 mm, mediana 291,7 mm;
  - perna inteira de 400 a 500 mm nos menores casos (urbita53 #43, #35, #36, #26, #27; casos16 #4);
  - nenhuma recusa nem pendência nova. Só o Revit diz se 55 mm de tubo entre as peças monta.
- Pendência adiada (c), ruído de recusa nas pendências: nenhuma pendência nova na 1ª opção de caso com rota.

## Tomadas (C)

- `comparar-tomadas.ps1`, base → novo:
  - urbita53-fixo: com rota 34 → 41, 51 casos mudam;
  - casos16-fixo: com rota 4 → 6, 15 casos mudam;
  - livres: 0 casos mudam.
- `ConferirTomadas` volta null em todas as opções novas.
- As 111 + 14 opções "fora da regra" são exatamente as "bacia ventilada pela caixa".
  - O instrumento conta a bacia sem tomada própria como fora da regra, o que essa opção pede.
  - A tomada da caixa está dentro da regra em todas.

## Último trecho, 7.363 geometrias

- `PlanejadorSanitario.Gerar` com caixa DN 40/50/75, bacia e coletor DN 100 sorteados, mais a lista das 163 curtas.
- Métrica de `analisar.py`: melhor (curvas, comprimento) entre as opções que cabem (folga ≥ 9,6 mm). Não é a ordem do
  `GeradorImplantacoes`.

| grupo | geometrias | com rota: perdeu | com rota: ganhou | melhor: melhor / igual / pior | opções: base → novo |
|---|---|---|---|---|---|
| dn40-f40 | 800 | 1 | 10 | 265 / 136 / 18 | 912 → 4.631 |
| dn40-f500 | 800 | 0 | 3 | 303 / 164 / 3 | 1.044 → 6.288 |
| dn50-f40 | 2.000 | 1 | 53 | 933 / 118 / 7 | 2.200 → 22.574 |
| dn50-f500 | 2.000 | 1 | 14 | 1.131 / 79 / 3 | 2.612 → 30.062 |
| dn75-f40 | 800 | 0 | 32 | 370 / 46 / 4 | 888 → 9.409 |
| dn75-f500 | 800 | 2 | 4 | 472 / 21 / 0 | 1.053 → 12.547 |
| lista163 | 163 | 0 | 1 | 120 / 15 / 0 | 229 → 3.213 |
| **total** | **7.363** | **5** | **117** | **3.594 / 579 / 35** | **8.938 → 88.724** |

- Nenhuma opção que não cabe (folga < 9,6 mm), nem na base nem no novo.
- Tempo de parede com 12 processos: base 3 min 58 s, novo 27 min 45 s (7,0×).
- **5 geometrias perdem a rota.** Na base, as 5 tinham "caixa na lateral", com ou sem "bolsas aproximadas".
  - Ids em `rodar.sh`: grausCaixa bx by bz dx dy dz grausDestino.
    - dn40-f40: `135 -866.938 6.213 348.229 -842.984 663.649 -45.591 135`;
    - dn50-f40: `45 2.601 136.472 446.666 1202.288 1007.239 -49.678 0`;
    - dn50-f500: `270 -637.851 783.776 333.865 -425.82 1172.871 -77.822 270`;
    - dn75-f500: `180 646.473 271.856 401.576 177.487 929.399 -57.081 90`;
    - dn75-f500: `270 764.278 -100.574 371.333 -833.749 196.163 -61.968 0`.
  - Bissecção: rodando os 5 em cada commit (sonda em `.local/regressao/ultimo-trecho/sonda`), os 5 já ficam sem rota em
    `c61de91` (Task 1, porta lateral pela inclinação da peça). Os Tasks 2–4 não os devolvem.
  - Recusas no novo:
    - "sem espaço para aproximar os eixos das duas bocas com curvas de 45°";
    - "faltam 0,3 / 1,1 / 1,3 cm de queda neste traçado";
    - "as tubulações propostas interferem entre si".
  - A sonda não diz se a rota da base montava no Revit. Pode ser que a rota contasse com a porta descendo com o ramal
    da caixa, o que o Task 1 corrigiu.
- "Melhor pior" (35 geometrias): a melhor (curvas, comprimento) da base some.
  - 32 ficam com as mesmas curvas e de 7 a 206 mm a mais de comprimento.
  - 2 ficam com 1 curva a mais (+21 e +143 mm).
  - 1 fica com 2 curvas a mais e 66 mm a menos.
  - Essa métrica não é a ordem do design; a piora pela ordem aqui não foi medida.

## Tempo de `GeradorImplantacoes.Gerar`

Medida: mediana de 5 execuções por caso, em ms, nos 69 executivos.

| modo | base: mediana, p90, soma | novo: mediana, p90, soma | novo ÷ base: mediana, p90, soma |
|---|---|---|---|
| fixo | 6,2 / 293,6 / 5.271 | 329,5 / 2.932,6 / 74.030 | **52,9×** / 10,0× / 14,0× |
| livre | 1,8 / 2,9 / 142 | 2,0 / 3,1 / 147 | 1,11× / 1,07× / 1,04× |

A mediana da base é baixa porque 35 dos 69 casos fixos são recusados em 1–4 ms. Separado por grupo (fixo):

| grupo | casos | mediana da razão novo ÷ base |
|---|---|---|
| com rota nos dois | 38 | 19,2× (49 → 1.047 ms) |
| recusa nos dois | 22 | 2,7× |
| ganhou rota | 9 | 9,0× |

- Máximo por chamada de `Gerar`: base 0,92 s (urbita53 #8); novo 7,2 s (urbita53 #6 e #5, 6,4 s no #43); limitada
  1,5 s.
- O add-in chama `Gerar` em `DestinosVentilacao.NoModelo` e depois ventila cada cenário. As opções sobem de 79 para 265
  nos 69 fixos, e esse custo de ventilação não está medido aqui.

## Limitação aplicada e medida (não entra no branch)

- Limitação do design: a junção antecipada, a compacta e o tê depois do joelho rodam sempre só quando
  `destino.RecuoCurva45Mm.HasValue`.
- Sem o recuo medido, vale a regra da base: a antecipada só sem rota, e a compacta só se a antecipada também falhar.
- Patch em `.local/regressao/limitacao-recuo.patch`, revertido no worktree.
- Tempo (fixo, 69 casos):
  - mediana 31,4 ms contra 6,2: **5,0×**;
  - p90 1,42×, soma 2,29×;
  - com rota nos dois: 2,5× (49 → 153 ms).
- Pioras novas, que o HEAD não tem:
  - urbita53 #31: a base dá "lado B (caixa na lateral)" com drenagem (0, 5, 1664,7, 2, 1507,1). A limitada dá "lado B
    (caixa na lateral, bacia ventilada pela caixa)" com (0, 5, 1704,2, 1, 753,6), pior no 3º termo.
  - urbita53 #48: (0, 6, 2076,4, …) → (0, 6, 2105,0, …), pela mesma razão.
- A melhor opção com tê piora em 4 casos: urbita53 #31 e #48, casos16 #2 e #4. No casos16 #4, déficit 0 → 50 mm.
- Causa: sem o recuo, a "bacia ventilada pela caixa" nasce na antecipada não compacta. A lista deixa de estar vazia e a
  compacta não roda. A rota da base vinha da compacta.
- Suíte Core com a limitação: 5 falhas, todas em testes que o Task 2 ajustou para a competição sem portão:
  - `DuasChegadasAoMesmoColetor…` (0° e 37°);
  - `TeDepoisDoJoelhoNoDn40…`;
  - `TeDaCaixaDepoisDoJoelhoCompete…`;
  - `BaciaSobreColetorEntraEmElevacao…`.
- Conclusão: a limitação não traz o tempo para 1,5× e cria pioras. Fica fora do branch.

## Para decidir (usuário)

1. Aceitar o tempo do HEAD: sem piora nos executivos e com 9 rotas a mais. Mas fica cerca de 19× mais lento nos casos
   com rota, até 7,2 s por `Gerar`.
2. Pedir outra limitação, por exemplo pelo par caixa + bacia com destino fixo, que o design também cita. Precisa de nova
   medida.
3. Atacar o custo na raiz. A sem tê dobra as chamadas de `Tracar` na antecipada (Task 3), e a antecipada e a compacta
   rodam em todos os casos (Task 2). Precisa de perfil por fase antes de mexer.
4. Último trecho: decidir se as 5 geometrias que o Task 1 deixa sem rota são uma piora real ou uma correção. Antes, ver
   no Revit se a rota da base montava.
