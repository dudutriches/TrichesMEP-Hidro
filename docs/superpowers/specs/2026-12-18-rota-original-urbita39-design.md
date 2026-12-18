# One Click: propor a montagem original do Urbitá #39 (design)

18/12/2026. Branch `fix/rota-original-urbita39`, da `origin/main` `f0e0c2b`.

## Intenção

No Urbitá #39 (caixa 14122226, bacia 14207648, destino: tubo 14076881, boca 0), o One Click propõe só uma rota.
É a "Implantação atual · Ramal comum pelo lado B (caixa na lateral)": o tronco faz um "V" com 3 joelhos de 45° e a
perna da bacia dá uma volta. O usuário quer que o One Click consiga propor a montagem original do escritório,
"claramente possível de ser modelada":

- a caixa sai quase reta e, depois de um joelho de 45°, entra na junção ao lado da bacia;
- o tronco DN 100 é reto no eixo da bacia;
- um único joelho de 45° encaixa direto no tubo de destino, a 28,5 mm da ponta dele;
- a bacia não tem tê de ventilação próprio, e só a caixa tem o tê.

O diagnóstico está em `side-session-notes\...\diagnostico-previa-urbita39-v.md`. A queda disponível entre a saída da
caixa e a boca é de 14,17 mm. O Core cobra 2% do DN 50 até o centro da junção, e por essa conta a original pede
14,50 mm. Três portas, uma dentro da outra, também barram a rota: as tentativas compactas, a boca curta e o tê depois
do joelho só rodam quando nada passou antes.

## Decisões do usuário (18/12)

1. **Contar a junção pela peça (opção A).** A porta lateral da junção não leva os 2% do DN 50: entre a face e o centro
   vale a inclinação da peça, isto é, a do tronco projetada no ramo de 45° (1% × cos 45° ≈ 0,71%). O tubo DN 50
   continua a 2% até a face. Foi descartada a opção B, de tolerância de queda, que fere a NBR 8160.
2. **A bacia pode ficar sem tê próprio, como na original**, quando a ventilação da caixa está perto o bastante. As
   condições exatas vêm da conferência normativa (seção "Bacia ventilada pela tomada da caixa").

## Abordagens consideradas

- **A, escolhida: crédito de queda na porta lateral, no Core.** A rede continua a terminar no centro da junção.
  A cota do centro sobe `porta × (q_caixa − q_tronco × cos 45°)`, cerca de 1,28 mm no DN 50. No Revit, a junção é
  montada alinhada ao tronco, como hoje. O tubo DN 50 é aparado na boca lateral e fica a 2%.
  `ConexoesDaPrevia.ConferirDeclividade` já recusa o tubo aparado abaixo de 2%, então a montagem falha de forma
  segura se o Revit não ligar como previsto.
- **B: tolerância de queda (~0,5 mm).** Descartada pelo usuário: aceita trecho abaixo de 2% ou 1%.
- **C: generalizar a junção medida (`RamalLateralMedido` + `MontagemLateralMedida`).** Ela já põe a face lateral no
  lugar exato, com exemplar copiado e girado. Hoje só vale com a caixa paralela ao coletor (`MontagemLateralMedida.Medir`,
  linha 60), um lado só e duas tomadas. Generalizá-la é bem maior. Fica como plano B, caso a A não monte no Revit.

## Design (abordagem A)

### 1. Crédito de queda na porta lateral (Core)

- Nova função `PortaLateralDaJuncao(dc)`, com as medidas UnMEP já registradas em `JuncaoAntecipadaSanitaria.cs:10-21`:
  98,9 mm no DN 50, 109,4 no DN 75 e 150,1 no DN 40 (bucha 50×40 + porta). Usar uma fonte só para esses números.
- O crédito `porta × (qc − qb·cos 45°)/100` vale **só** quando o ramal da caixa entra pela porta lateral de uma junção
  de 45° no tronco DN maior. Não vale com a caixa em linha nem com a redução (`eixoDaBacia`). Lugares:
  - `JuncoesAntecipadas`: a cota de `juncao`, que alimenta `CabeColetor`;
  - `Tracar` (`RotaDaCaixaSanitaria.cs:379`): a cota de `j` quando `trechoDeQueda == 0`. O último trecho do braço passa
    a ter queda menor que 2% no eixo; os anteriores continuam a 2%.
  - As rotas da 1ª volta que também levam a caixa à porta lateral (`Montar` e `CaminhoDe45` em `RotaDaCaixaSanitaria`)
    entram, se o mesmo `Tracar` as monta. Conferir no plano se há outro cálculo de cota da junção.
- Nenhuma outra regra muda: tomadas, mínimos até a junção e 0,81° de quebra. A quebra entre o último trecho do braço e
  o anterior fica bem abaixo de 0,81°: no #39, de 2% para cerca de 1,6%, ≈ 0,2°.

### 1b. Junção sem giro em torno do tronco quando há crédito (add-in) — decisão minha, da revisão do construtor

- Hoje `ExemplarDeJuncao.Orientar` (`ExemplarDeJuncao.cs:204-209`) gira a peça em torno do tronco até o ramo seguir
  `dir[2]`, a direção 3D do último trecho do Core. Depois, a linha 126 redesenha o tubo do nó anterior até a boca.
- Com o crédito, esse trecho fica com cerca de 1,6% no eixo. A peça girada levaria a boca a 1,6%, e o tubo aparado
  sairia abaixo de 2%. `ConferirDeclividade` recusaria.
- Mudança:
  - o trecho do Core que entra pela porta lateral com crédito leva uma marca, uma propriedade nova em
    `TrechoSanitario`, propagada em `TopologiaConexoesSanitarias.cs:104`, como `ReducaoExcentricaMedida`;
  - com a marca, `Orientar` usa a projeção horizontal de `dir[2]` no lugar dela. A boca fica no plano do tronco, a
    q_tronco·cos 45°, e o tubo do nó anterior à boca fica a 2%;
  - o desvio do tubo na boca continua conferido pelo limite de 1,2° da linha 124.
- O caminho por `JuncaoTemporaria`/`NewTeeFitting` não controla o giro. Com a marca, ele também passa pela
  `ConferirDeclividade`, e só se aceita o resultado que atender a ela.

### 2. Tentativas compactas, boca curta e tê depois do joelho competem

- Hoje `PlanejadorSanitario.cs:144-150` só gera a junção antecipada compacta e o tê depois do joelho quando
  `alternativas.Count == 0`. A boca curta (`DestinoSanitario.cs:304-318`) e a junção pelo recuo
  (`JuncaoAntecipadaSanitaria.cs:63-66`) só existem nas compactas.
- Novo: essas tentativas rodam também quando já há alternativa, e a escolha fica com a ordem que já existe
  (`DeficitBolsasMm`, `ReducaoNaJuncao`, drenagem, custo de curvas e comprimento), aqui e em `GeradorImplantacoes`.
- Risco: muda a escolha em outros banheiros. Medir com a regressão (seção Testes). Se piorar casos, limitar às bocas com
  `RecuoCurva45Mm` medido, ou ao par caixa + bacia com destino fixo.
- Decisão minha, da revisão do construtor: "piorar" é um caso que tinha rota e fica sem rota, ou cuja 1ª opção fica
  pior pela ordem atual (déficit, redução, drenagem, custo). Uma 1ª opção que muda e melhora não é piora, mas entra
  listada no relatório. Se houver piora, limitar como acima antes de seguir. Se a piora persistir, parar e levar ao
  usuário.
- Tempo: medir o tempo de `GeradorImplantacoes.Gerar` nos 69 executivos, antes e depois. Se a mediana passar de
  1,5× a atual, limitar como acima.

### 3. Bacia ventilada pela tomada da caixa

- No `Tracar`, gerar também a perna da bacia sem `Ventilar(tomadaB,…)` e sem a reserva de 1,4 DN do tê. A perna fica
  reta (vertical + joelho + trecho até a junção) quando `alinhada`.
- Conferência normativa de 18/12 (verificador da the-plumber): **PROCEDE COM CONDIÇÕES**. Fontes: NBR 8160 4.3.16,
  Tab.1, Tab.8 (5.2.2 a), 4.3.19; regras do escritório ESG-L32 (4), VENT-L01, VENT-L03, VENT-D02, CK-C01 e CK-A07.
  A rede sem tomada na bacia só passa quando atende a todas as condições abaixo, conferidas numa função ao lado de
  `ConferirTomadas`:
  - (a) **O tê da caixa passa a servir o grupo com bacia.** O ramal de ventilação tem DN ≥ 50, ou ≥ 75 acima de
    17 UHC (Tab.8). Hoje `Ventilar(tomadaC, …)` usa DN 40 até 12 UHC; nessa variante, o DN vem da carga da bacia
    mais a da caixa. Um tê DN 40 servindo a bacia é ERRO (CK-A07).
    - Consequência: o tê é outra peça. `MinimoDoTeAteJuncao` só foi medido com a ventilação DN 40 (há um `shortcut:`
      registrando isso), então o lado do tê DN 50×50 tem de ser medido no Revit. Até lá, adotar uma medida
      conservadora e marcá-la com `shortcut:`.
  - (b) O percurso pelo tubo, da saída da bacia até o nó do tê, fica ≤ 2,40 m (tabela 1 pelo DN 100 do ramal da
    bacia). O caminho passa pela junção e sobe o ramal da caixa (CK-C01).
  - (c) O tê fica a ≥ 2 DN da boca da caixa (100 mm, como hoje) e a ≥ 200 mm da saída da bacia, pelo percurso.
  - (d) A derivação é vertical ou fica entre 45° e 90°, acima do eixo do ramal Ø50. A saída "Original" da alça já atende.
  - (e) O ventilador sobe com aclive ≥ 1% até pelo menos máx(NT servidos) + 0,15 m antes de se ligar a outro ventilador
    (VENT-L03). Conferir se a alça atual usa o NT da bacia nesse caso.
  - (f) Uma só bacia no ramal. Com bacias em bateria, vale a 4.3.19, e esta variante não se aplica.
- **Decisão do usuário (18/12): mostrar as duas.** Quando a perna cabe com o tê e sem ele, as duas variantes viram
  opções separadas.
  - A variante sem tê tem chave própria em `reservas` (`PlanejadorSanitario.cs:203-213`) e sufixo próprio no nome
    ("bacia ventilada pela caixa"). Assim `GeradorImplantacoes.cs:129-142` não junta as duas no mesmo grupo.
  - A ordem entre elas é a de hoje. Nos executivos, os casos caixa + bacia ganham essa opção: isso é esperado e entra
    listado no relatório da regressão, sem contar como piora.
- `ConferirTomadas` (`TomadaDeVentilacao.cs:27`) hoje só confere as tomadas que existem. A peça sem tomada precisa ser
  aceita só por essa nova regra, e não por omissão.
- No add-in, conferir que as alças e as saídas de ventilação (`SaidasDaAlca`, `SaidasDeVentilacaoDaPrevia`,
  `EncaminhamentoVentilacao`) aceitam uma tomada só. O nome da opção e a prévia devem dizer "Bacia ventilada pela
  tomada da caixa".

### 4. Revit

- Depois das suítes, ensaiar o #39 pela Ponte na cópia `Urbita-Isolamento-QA.rvt` ou numa cópia nova do `Urbita-base`,
  **com autorização do usuário antes de cada envio**. Conferir:
  - que a opção original aparece e monta;
  - que os tubos DN 50 aparados ficam a pelo menos 2% (`ConferirDeclividade`);
  - o encaixe na boca lateral, onde o tubo a 2% entra numa boca a ~0,71%, com ~0,74° de desvio;
  - o joelho a 28,5 mm do tubo.
- Se o Revit recusar a ligação na boca lateral, parar e voltar ao usuário com a abordagem C.

## Testes

- **Core:** uma Theory com o Urbitá #39 (pontos de `urbita-pr26\core\casos.json[0]`, `RecuoCurva45Mm = 28,5`). Exige
  uma alternativa com:
  - tronco no eixo da bacia (y da junção a ±1 mm do pé);
  - um só joelho até a boca, a 28,5 mm dela;
  - DN 50 a 2% até a face lateral;
  - perna da bacia sem tomada;
  - `ConferirTomadas` e a nova regra atendidas.

  Mais um teste de que o crédito não vale com a caixa em linha nem com a redução, e um de que a bacia sem tomada é
  recusada fora da tabela 1.
- **Regressão sem Revit** (`.local\ensaios-revit\regressao-core.ps1`, worktree one-click): layouts oficiais, os 69
  executivos e as 7.363 geometrias de `ultimo-trecho`, contra o `main-c30581c`/main atual. Listar cada caso que muda e o
  porquê.
- Suítes: Core, Loader, add-in e UI, como em `ensaios-ocm-como-rodar`.

## Não objetivos

- Não mexer na junção medida (abordagem C) nem na regra de pavimento (`ColetorLayoutSanitario.cs:61`).
- Não reproduzir o desencontro de 1,85 mm da junção 14122549 do modelo original.
- Não remover o tê da bacia quando a regra normativa não é atendida.

## Fica para quem constrói

- Onde fica a função da regra da bacia: em `TomadaDeVentilacao.cs`, ao lado de `ConferirTomadas`.
- Nomes de funções e mensagens, em português, no padrão do arquivo.
- Ordem dos commits: crédito, depois tentativas, depois bacia sem tê, com teste em cada um.
