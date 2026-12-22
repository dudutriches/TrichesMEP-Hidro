# Ferramentas MEP como o plugin de referência — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** corrigir as diferenças achadas no uso real de 18/12 entre as Ferramentas MEP e o plugin de referência:
- D1 a D4: Aparar Ramal, Tê e Alinhar Ramal recusam ramal com uma ponta já ligada; a referência faz a ponta ligada virar âncora e translada o ramal inteiro.
- D7: o Alinhar 3D só translada; a referência gira o móvel antes.
- D8: o Conectar usa a tolerância do projeto (5° de fábrica); a referência usa um limite fixo de cerca de 18°.
- D9: erro do Revit no Conectar vira aviso só com Fechar; a referência deixa o diálogo nativo do Revit aparecer.
- D10: o Tê e a Junção Ortogonal desfazem a montagem quando a fusão das redes deixa o id da rede do ramal; o Conectar Prumada já aceita (73ec89a).
- A Ajuda e as dicas do Alinhar Ramal dizem que ele "ajusta a altura"; ele anda pela menor distância entre os eixos.

**Fonte:** relatório `.local/ensaios-revit/ferramentas-mep/comparacao-uso-real-20261218.md` do clone principal (fora do git). Design: `docs/superpowers/specs/2026-11-25-ferramentas-mep-design.md`, com a emenda de 18/12.

**Fora deste plano:** D5, D11, D12 e os itens de gravidade baixa do relatório. O D6 (Aparar em planta com a prumada) ficou fora por falta de medida e entrou em 22/12, depois dela (decisão 13).

**Tech Stack:** C# (net48, Revit 2023 API), xUnit, PowerShell e Python da bancada. Compilar e testar com o SDK em `..\TrichesMEP-Hidro\.local\toolchains\dotnet-8.0.428\dotnet.exe` (`tools/verificar.ps1 -DotNet ...`). Adaptado em 21/12/2026 sobre `main` (`v1.0.2`, `b4324cd`).

## Decisões

1. **Ponta ligada no Aparar e no Tê (D1, D3, D4).** Aparar Ramal e Tê, com e sem declividade, aceitam ramal com exatamente uma ponta ligada.
   - A ponta ligada vence o clique na escolha da parte a manter (`FluxoRamal.Aplicar`). A regra fica na camada Revit e é provada pela bancada.
   - O ramal translada até a ponta mantida pelo `ElementTransformUtils.MoveElement`, e o Revit leva junto a peça ligada. Só então a ponta livre é aparada ou estendida (`TrechoParaEncaixe`, parâmetro `levarPontaLigada`).
   - Continuam recusados: ramal com as duas pontas ligadas, boca ocupada, declividade com prumada e, no Tê, ramal fora do ângulo da conexão que faria a peça ligada girar demais. O limite era de 1° em planta até a bancada de 22/12 medir a referência (E77 e E78); valem as decisões 9 e 10.
2. **Conferência do vizinho (D1 a D4).** `LigacoesProtegidasDoTubo` ganha o modo `acompanhar`: confere a ligação e a posição do vizinho em relação ao tubo, com tolerância de 1 mm. Numa ponta, a posição vale em relação ao conector; numa tomada do corpo, pela distância até a ponta mantida, porque o conector de curva pode andar com o comprimento do tubo até o commit. A orientação do vizinho não é conferida, porque ele pode inclinar com a declividade. O Aparar, o Tê e o Alinhar Ramal usam essa mesma conferência. O giro em planta é barrado antes de mover, no construtor do `TrechoParaEncaixe`, só no Aparar e no Tê, com 1° de desvio lateral medido no espaço, para valer igual no ramal inclinado e não recusar a prumada fora do prumo; o Alinhar Ramal não gira o ramal em planta. Desde 22/12, o Aparar também não gira, e o limite do Tê é o da decisão 10.
3. **Alinhar Ramal (D2).** Usa `acompanhar: true`. A primitiva continua a `LocationCurve`: no E82, o joelho andou como na referência. O principal continua estrito.
4. **Rede (D10).** A regra do 73ec89a passa para `FluxoTe.PreservarRede`, com o parâmetro `mesmoSistema`:
   - com o mesmo tipo de sistema, aceita a rede que ficou na fusão;
   - com tipos diferentes, exige a rede original do principal.
   Vale no Tê, no Tê com Declividade, na Junção Ortogonal e no Conectar Prumada, que não muda de comportamento. O texto da falha continua o mesmo.
5. **Alinhar 3D (D7).** Gira o móvel como o Conectar e Alinhar (`MovimentoMep.ParaOpor`, depois `Translacao`), sem ligar. Com as bocas já opostas, só translada.
6. **Conectar (D8).** Conectar e Conectar em Cadeia usam o limite fixo `EscolhaDePar.ToleranciaDoConectarGraus` = acos(0,95) ≈ 18,19°. Com DN diferente entra uma redução, peça reta, e o desvio também não passa de `TracadoRamal.LimiteDeAlinhamentoGraus` (0,81°). Essa recusa vem depois da escolha do par mais próximo: par a par, o móvel iria para outra boca, mais longe, sem aviso. O Tê continua com a tolerância do projeto (`ToleranciaMep`). A mangueira adaptativa não exige bocas opostas e, por isso, não usa tolerância.
7. **Diálogo do Revit (D9).** Em `main` (`v1.0.2`), a assinatura `OperacoesMep.EmTransacao(Document, string, Action, ErrosMontagem)` é verificada por reflexão na sonda de integração; portanto, a opção `dialogoDoRevit` (padrão false) fica no construtor de `ErrosMontagem` (`src/TrichesMEP.Hidro/Revit/ErrosMontagem.cs`).
   - Passam `new ErrosMontagem(dialogoDoRevit: ...)`: o `FluxoConectar.ExecutarElementos` com `mangueira == null` (Conectar, Conectar e Alinhar e Alinhar 3D) e a `FluxoConectar.Cadeia` (`true`).
   - A mangueira em plano e os outros usos de `EmTransacao` continuam revertendo sozinhos, pela `ErrosMontagem`.
   - Cancelar no diálogo: o comando avisa "O Revit reverteu a operação.". A solução escolhida ali passa pelas conferências que já existem (`EstadoDoFixo` e `ConferirLigacao`); a cadeia não tem conferência.
8. **Textos.** Uma edição só para a Ajuda, as dicas da faixa, o design e o CHANGELOG. Nenhum arquivo versionado cita o nome do plugin de referência.
9. **Aparar sem giro (bancada de 22/12).** A referência não gira o ramal: o cotovelo toma o ângulo que ele já tem, a 85° e a 60° no modelo padrão e a 88°, 60° e 45° no de esgoto. `FluxoApararRamal` deixa de passar `anguloAlvoGraus: 90`. A curva fechada que o Revit não monta (E114 e E115) vira recusa com explicação.
10. **Tê sempre endireitado (bancada de 22/12).** O Core recebe tolerância 0 e endireita o ramal até o ângulo da peça também dentro da tolerância, em torno da ponta ligada ou, com as duas livres, da mais perto do principal.
   - A ponta ligada chega ao Core como clique nela mesma. Para o clique na ponta de um tubo solto não valer como ponta ligada, `SelecaoMep` devolve o ponto pelo menos 2 mm para dentro (E116).
   - Com tomada no corpo do ramal e dentro da tolerância, não há giro: ele tiraria a tomada do lugar.
   - `TrechoParaEncaixe` recebe `giroMaximoGraus`, a tolerância do conector do projeto, no lugar do 1° fixo.
   - A assinatura pública de `EncontroDeRamais.Calcular` não muda.
11. **Alinhar com as duas pontas ligadas (bancada de 22/12).** A referência recusa (E74), como a 1.0.2; `FluxoRamal.Aplicar` também recusa.
12. **Ordem das bocas no Aparar (projeto real de 22/12).** `NewElbowFitting` recebe a boca do ramal e depois a do principal. Com os dois tubos na horizontal, o Revit normaliza a peça, e a bancada não mostrava diferença; com a prumada, o joelho saía virado.
13. **Tubo vertical em planta (D6, bancada de 22/12).** Quando a vista mostra o tubo de topo, `SelecaoMep.PedirTrecho` devolve um ponto junto da ponta voltada para quem olha. A escolha do lado no Core não muda. Fica a parte de cima, como na referência (E143 a E146 e E149). Com a ponta de baixo já ligada (E147), continua a recusa da boca ocupada.
14. **Prumada fora do prumo (revisão final de 22/12).** `Vetor.Vertical` trata como prumada o tubo a até 1° do prumo, como `PrumadaDeDescarga`, no Tê, no Aparar e no Alinhar Ramal; `SelecaoMep` usa a mesma folga para o tubo visto de topo. O limite antigo, de 1e-8, só aceitava o prumo exato, e a direção do desvio entrava na conta do ângulo em planta. Medido no Revit: a referência não segue o desvio nesses comandos (E153, E154, E157 e E159 a E161). Os Cotovelos ficam como estavam: no E155, a referência também sai a 90° do desvio.

## Tarefas

As tarefas 1 a 4 mexem em código e rodam em sequência, cada uma compilando e rodando os testes. As tarefas 5 e 6 não compilam e podem correr ao lado.

### Tarefa 1: rede no Tê e na Junção Ortogonal (D10)

**Arquivos:** `src/TrichesMEP.Hidro/Revit/FerramentasMep/FluxoTe.cs`, `FluxoJuncaoOrtogonal.cs`, `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/MontadorConexaoPrumada.cs`; sonda `tests/nativo/juncao-ortogonal/Sonda.cs` e `rodar.ps1`.

- [x] `PreservarRede(doc, idTrecho, redeOriginal, mesmoSistema, ...)`: a rede esperada é a atual do trecho quando `mesmoSistema`, senão `redeOriginal`.
- [x] Os três chamadores leem os tipos de sistema antes da montagem e passam a comparação.
- [x] A sonda da Junção grava a rede antes e depois e cobre a rede do ramal mais antiga.
- [x] Compilar a solução e rodar os testes.

### Tarefa 2: ponta ligada no Aparar e no Tê (D1, D3, D4)

**Arquivos:** `FluxoRamal.cs`, `FluxoApararRamal.cs`, `FluxoTe.cs` (linha do `TrechoParaEncaixe`), `TrechoParaEncaixe.cs`, `LigacoesProtegidasDoTubo.cs`; testes de contrato em `tests/TrichesMEP.Hidro.Core.Tests/FerramentasMep/EncontroDeRamaisTests.cs`.

- [x] `FluxoRamal.Aplicar`: com uma só ponta ligada, fora do Alinhar, o clique do ramal passa a ser a origem dessa ponta.
- [x] `TrechoParaEncaixe`: parâmetro `levarPontaLigada` (padrão false); com ele e a ponta mantida ligada, guarda a translação e a aplica com `MoveElement` no começo do `Ajustar`; recusa, antes de mover, o ramal que giraria em planta mais que `giroMaximoGraus` (padrão 1; desde 22/12, o Tê passa a tolerância do projeto).
- [x] `LigacoesProtegidasDoTubo`: parâmetro `acompanhar` (padrão false), com a posição relativa ao tubo e sem conferir a orientação.
- [x] Aparar e Tê passam `levarPontaLigada: true`. Os outros chamadores (`FluxoInspecao`, `FluxoJuncaoOrtogonal`, `JuncaoDaInspecao`) ficam como estão.
- [x] Compilar e rodar os testes.

### Tarefa 3: Alinhar Ramal com ponta ligada (D2)

**Arquivos:** `FluxoAlinharRamal.cs`.

- [x] `new LigacoesProtegidasDoTubo(ramal, acompanhar: true)`, conferido com 1 mm como no `TrechoParaEncaixe`, e o resumo de `LigacoesProtegidasDoTubo`.
- [x] Compilar e rodar os testes.

### Tarefa 4: Alinhar 3D, limite do Conectar e diálogo do Revit (D7, D8, D9)

**Arquivos:** `src/TrichesMEP.Hidro/Comandos/FerramentasMep/Alinhar3D.cs`, `FluxoConectar.cs`, `src/TrichesMEP.Hidro.Core/FerramentasMep/EscolhaDePar.cs`, `ToleranciaMep.cs`, `OperacoesMep.cs`, `ConectoresRevit.cs`, `MangueiraAdaptativa.cs`, `src/TrichesMEP.Hidro/Revit/ErrosMontagem.cs`; testes `MovimentoMepTests.cs`, `EscolhaDeParTests.cs` e `tests/TrichesMEP.Hidro.Tests/FerramentasMepContratoTests.cs`; `tests/api-publica/README.md` e `tests/api-publica/referencia/TrichesMEP.Hidro.Core.txt`.

- [x] `Alinhar3D` (via `OperacaoDeConexao.Alinhar3D` em `FluxoConectar.ExecutarElementos`): `alinhar = operacao != OperacaoDeConexao.Conectar`, `ligar = operacao != OperacaoDeConexao.Alinhar3D`.
- [x] `EscolhaDePar.ToleranciaDoConectarGraus` e o uso em `ConectoresRevit.EscolherPar` e `FluxoConectar.Cadeia`.
- [x] `ErrosMontagem(bool dialogoDoRevit = false)`: sem preprocessador quando true; `ClearAfterRollback` e `ForcedModalHandling` como hoje.
- [x] `ExecutarElementos` passa `new ErrosMontagem(dialogoDoRevit: mangueira == null)`; `Cadeia` passa `new ErrosMontagem(dialogoDoRevit: true)`.
- [x] Teste do Core com o limite (8°, 12°, 17° e 20° da bancada), o do DN diferente (alinhado passa; 12° e a redução solta a 3° recusam) e o do giro de 90° do uso real; teste de contrato que limita `dialogoDoRevit` ao `FluxoConectar.cs` e confere o padrão false.
- [x] Compilar e rodar os testes.

### Tarefa 5: textos

**Arquivos:** `src/TrichesMEP.Hidro/faixa.json` (dicas do Alinhar Ramal e do Aparar Ramal, com e sem Declividade, e do Alinhar 3D), `docs/FERRAMENTAS-MEP.md`, o design, `docs/superpowers/specs/2026-11-25-ventilar-ramal-design.md` (só a retirada do nome), `CHANGELOG.md` e `tests/nativo/conectar-prumada/LEIA-ME.md`.

- [x] Emenda do design: marca de 18/12, antiobjetivo único (vizinho do vizinho, arrasto da rede e solução escolhida no diálogo), Comportamento (limite do Conectar, Tê, Alinhar Ramal, Alinhar 3D) e Escolhas (ponta ligada, rede, giro, diálogo).
- [x] CHANGELOG em `[Não lançado]`: o D10 entra como prevenção ("passa a aceitar a fusão das redes com o mesmo tipo de sistema") até a bancada mostrar a recusa.
- [x] `docs/VALIDACAO.md` só muda depois dos ensaios, numa seção datada.

### Tarefa 6: bancada

**Arquivos:** `tests/nativo/ferramentas-mep/casos.json`, `bancada.ps1`, `analisar.py` e `LEIA-ME.md`.

- [x] Um caso por execução: C71–C96, com E71–E96; o E10 é o controle da rede.
  - C80–C85: ponta ligada no Aparar, no Alinhar Ramal e no Tê, no plano, 8 mm fora dele e cruzando o principal.
  - C71: duas pontas ligadas (Aparar). C72 e C73: Aparar com Declividade e ponta distante ligada, com o tubo desenhado nos dois sentidos. C74: Alinhar Ramal com as duas pontas ligadas. C75: Aparar com o tubo depois do joelho fixado. C77 e C78: Aparar a 85° e Tê a 75°, com a ponta distante ligada.
  - C86, C87 e C76: Alinhar 3D com as pontas livres, com a ponta distante ligada e com o fixo a 1%.
  - C88–C91 e C96: Conectar a 8°, 12°, 17° e 20° e, no esgoto, a 12°. C79: a 12°, com DN 100 e DN 75.
  - C92–C94: Conectar e Alinhar e a cadeia com o diálogo do Revit. C95: Tê com a rede do ramal mais antiga.
- [x] Casos acrescentados em 22/12, para seguir as diferenças que a bancada mostrou: C97–C104 (Aparar e Alinhar Ramal com o ramal fora de 90°), C105–C111 e C116 (Tê dentro da tolerância: pivô, clique, ordem do desenho, esgoto e declividade), C112 e C113 (Junção Ortogonal a 45° e a rede mais antiga), C114 e C115 (Aparar com curva fechada), C121–C123 (ponta ligada com as peças de PVC) e C124 e C125 (ponta ligada com declividade no Tê e no Alinhar Ramal). A tomada no corpo do ramal ficou sem medida: nenhum dos dois modelos tem família de tomada.
- [x] Casos acrescentados depois do projeto real, também em 22/12: C128–C132 e C136 (tubo vertical numa vista 3D), C140–C149 (tubo vertical em planta), C133–C135, C150 e C151 (diâmetros diferentes), C137 (ramal a 2%), C138 e C139 (Cotovelos com as peças de PVC) e C153–C155, C157 e C159–C161 (tubo vertical 0,5 mm fora do prumo). `-Vista3d` escolhe a vista 3D da configuração local.
- [x] `bancada.ps1`: campo `janela` por execução, com o texto do botão, como `"Cancelar"` ou `"Desconectar"`: clica nesse botão do diálogo do Revit e, sem ele, manda Esc. Sem o campo, continua o Enter. Em 22/12 entraram `-PorMensagem`, para a tela bloqueada, e `descartar`, para repetir a rodada sem fechar o Revit.
- [x] `analisar.py`: acusa quando só um alvo mostrou o diálogo do Revit e mostra a troca de `redeId` em "Alterados". Desde o projeto real, compara também a porta e a direção de cada boca, que acusam a peça virada no mesmo lugar, e o campo `esperado` do caso.
- [x] LEIA-ME: roteiro com uma DLL nova, as execuções com diálogo por último e cada uma numa chamada própria, a conferência do journal e a do `redeId`.

### Tarefa 7: verificação

- [x] Revisão adversarial do diff.
- [x] As 16 etapas do `tools/verificar.ps1 -DotNet "..\TrichesMEP-Hidro\.local\toolchains\dotnet-8.0.428\dotnet.exe" -ContratosBase "..\TrichesMEP-Hidro\tests\api-publica\referencia"` aprovadas em 21/12/2026, rodadas em paralelo: 1421 testes, nenhuma falha.
- [x] As mesmas 16 etapas com o código de 22/12/2026: 1429 testes antes do projeto real e 1434 com o código final, nenhuma falha.
- [x] Bancada no Revit em 22/12, com a autorização do usuário: referência, Hidro antes e Hidro depois. A Junção Ortogonal entrou na própria bancada (E112 e E113), nas mesmas cópias; a sonda própria dela não rodou.
- [x] Correções do que a bancada mostrou: decisões 9 a 11.
- [x] Projeto real em 22/12, com a autorização do usuário, numa cópia descartável: os mesmos cliques nos dois plugins, nos dois tubos em que a 1.0.2 tinha recusado o Aparar e num par de aço rosqueado, DN 25 e DN 20. Correções: decisões 12 e 13.
- [x] Revisão final do código, dos textos e da bancada: decisão 14 e as contagens da `docs/VALIDACAO.md`.
- [x] `docs/VALIDACAO.md` com o resultado. Diferença que a bancada mostrar vira Escolha no design ou correção.
