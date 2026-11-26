# Ferramentas MEP, etapa 1: plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Lista "Ferramentas MEP" na faixa do Hidro com os 23 itens, e as ferramentas da etapa 1 funcionando: Conectar (simples, alinhar, cadeia, cadeia com alinhamento), Desconectar (simples e tudo), Girar (45°, 90°, 180°, livre) e Alinhar 3D. Os demais itens abrem o aviso "em breve".

**Architecture:** Regras puras no Core (`TrichesMEP.Hidro.Core.FerramentasMep`), em milímetros, com testes xUnit alimentados pelos valores medidos na bancada. Adaptadores Revit em `TrichesMEP.Hidro.Revit.FerramentasMep` (conectores, seleção, operações em transação). Um `IExternalCommand` por item em `TrichesMEP.Hidro.Comandos.FerramentasMep`. O Loader ganha o formato `lista` (PulldownButton) e as 23 proxies de uma vez, para ser instalado só nesta etapa.

**Tech Stack:** C# (.NET Framework 4.8, `LangVersion latest`), Revit 2023 API, WPF, xUnit, PowerShell 5.1 (bancada, ASCII).

**Spec:** `docs/superpowers/specs/2026-11-25-ferramentas-mep-design.md`

## Global Constraints

- Revit 2023 e .NET Framework 4.8; padrão de pastas do Hidro (Core sem referência ao Revit).
- Nenhum código, ícone, texto de interface ou nome do plugin de referência no repositório; textos próprios em português.
- Trecho reaproveitado do oqntools leva o aviso MIT em `licencas/oqntools-LICENSE.txt` e um comentário de origem no arquivo.
- Cada comando é uma transação: falha reverte tudo e mostra o motivo com `Dialogos.Aviso`; Esc encerra sem alterar o modelo (`Result.Cancelled`).
- Só tubulação: conectores de domínio `DomainPiping`.
- Tolerância angular: valor lido do projeto (Tarefa 5); sem leitura, 5°.
- Scripts PowerShell só em ASCII.
- O Loader novo só se instala com o Revit fechado.

## Review Focus

1. Móvel fixado (Pinned): recusa com aviso, sem mover nada. Teste: caso de bancada C60 na Tarefa 9.
2. Pré-seleção mista (tubo + elemento sem conector, como parede): o sem conector é ignorado. Teste: `FiltroMep` na Tarefa 5 e caso C61 na Tarefa 9.
3. Fixo e móvel iguais: aviso "Escolha dois elementos diferentes.". Teste: `MesmoElementoComoFixoEMovelERecusado` na Tarefa 1.
4. Diâmetros diferentes no Conectar: insere redução pela regra do tipo; sem regra, recusa com aviso e reverte. Teste: caso C62 na Tarefa 9.
5. Girar conexão sem nenhuma ponta ligada: recusa ("solta", sem eixo). Teste: `SemPontaLigadaRecusa` na Tarefa 3.

---

### Task 1: Core: conectores e escolha do par

**Files:**
- Create: `src/TrichesMEP.Hidro.Core/FerramentasMep/Vetor.cs`, `ConectorMep.cs`, `EscolhaDePar.cs`, `ValidacaoDeEscolha.cs`
- Test: `tests/TrichesMEP.Hidro.Core.Tests/FerramentasMep/EscolhaDeParTests.cs`

**Interfaces:**
- Produces:
  - `static class Vetor`: `Somar`, `Subtrair`, `Escalar(Ponto, double)`, `Produto`, `Vetorial`, `Norma`, `Unitario`, `Girar(Ponto v, Ponto eixoUnitario, double radianos)` (Rodrigues), todos sobre `Geometria.Ponto`.
  - `sealed class ConectorMep(int id, Ponto origemMm, Ponto direcao, double dnMm, bool ligado, string dominio, string forma)` com propriedades `Id`, `OrigemMm`, `Direcao`, `DnMm`, `Ligado`, `Dominio`, `Forma`.
  - `enum MotivoSemPar { Nenhum, SemConectorLivre, MauAlinhamento, DominioOuFormaDiferente }`
  - `sealed class ParDeConectores { ConectorMep Fixo; ConectorMep Movel; double DistanciaMm; double Alinhamento; }` (Alinhamento = produto escalar das direções).
  - `sealed class ResultadoDoPar { ParDeConectores Par; MotivoSemPar Motivo; IReadOnlyDictionary<MotivoSemPar, int> Recusas; }`
  - `static ResultadoDoPar EscolhaDePar.Escolher(IReadOnlyList<ConectorMep> fixos, IReadOnlyList<ConectorMep> moveis, double toleranciaGraus, bool exigirOpostos)`
  - `static string ValidacaoDeEscolha.DoisElementos(int idFixo, int idMovel)`: `null` se diferentes; senão "Escolha dois elementos diferentes.".

Regra de `Escolher`: avalia todos os pares; recusa conector ligado (`SemConectorLivre`), domínio ou forma diferentes (`DominioOuFormaDiferente`) e, com `exigirOpostos`, par cujo ângulo entre a direção do fixo e o oposto da direção do móvel passa de `toleranciaGraus` (`MauAlinhamento`). Entre os válidos vence o de menor distância entre origens. Sem válido, `Motivo` é a recusa mais frequente.

- [ ] **Step 1: Write the failing tests**

```csharp
// Apoio local: Tubo(x0,y0,x1,y1, ligadoNoFim=false) devolve os dois conectores de ponta, direção para fora,
// DN 100, "Piping", "Round", z = 0.
[Fact] public void ColinearesComFolgaEscolhemAsPontasVizinhas()   // C01
{   var r = EscolhaDePar.Escolher(Tubo(0,0,1500,0), Tubo(2000,0,3500,0), 10, true);
    Assert.Equal(1500, r.Par.Fixo.OrigemMm.X, 3); Assert.Equal(2000, r.Par.Movel.OrigemMm.X, 3);
    Assert.Equal(500, r.Par.DistanciaMm, 3); Assert.Equal(-1, r.Par.Alinhamento, 6); }
[Fact] public void PerpendicularEmLNaoTemPar()                    // C03
{   var r = EscolhaDePar.Escolher(Tubo(0,0,1500,0), Tubo(2000,500,2000,2000), 10, true);
    Assert.Null(r.Par); Assert.Equal(MotivoSemPar.MauAlinhamento, r.Motivo); }
[Fact] public void QuinzeGrausSoPassaSemExigirOpostos()            // C07
{   Assert.Null(EscolhaDePar.Escolher(Tubo(0,0,1500,0), Tubo(2000,300,3352,662), 10, true).Par);
    Assert.NotNull(EscolhaDePar.Escolher(Tubo(0,0,1500,0), Tubo(2000,300,3352,662), 10, false).Par); }
[Fact] public void ConectorLigadoERecusado()
{   var r = EscolhaDePar.Escolher(Tubo(0,0,1500,0, ligadoNoFim: true), Tubo(2000,0,3500,0), 10, true);
    Assert.Equal(0, r.Par.Fixo.OrigemMm.X, 3); Assert.Equal(3500, r.Par.Movel.OrigemMm.X, 3);
    Assert.True(r.Recusas[MotivoSemPar.SemConectorLivre] >= 2); }
[Fact] public void DominioDiferenteERecusado()   // móvel com dominio "Hvac": Par nulo, Motivo DominioOuFormaDiferente
[Fact] public void MesmoElementoComoFixoEMovelERecusado()
{   Assert.Equal("Escolha dois elementos diferentes.", ValidacaoDeEscolha.DoisElementos(7, 7));
    Assert.Null(ValidacaoDeEscolha.DoisElementos(7, 8)); }
```

- [ ] **Step 2: Run to verify failure** — `dotnet test tests/TrichesMEP.Hidro.Core.Tests -c Release --filter FullyQualifiedName~FerramentasMep`. Expected: FAIL (tipos inexistentes).
- [ ] **Step 3: Implement** os tipos acima.
- [ ] **Step 4: Run to verify pass** (mesmo comando).
- [ ] **Step 5: Commit** `feat(ferramentas-mep): escolha do par de conectores no Core`

### Task 2: Core: translação, alinhamento e cadeia

**Files:**
- Create: `src/TrichesMEP.Hidro.Core/FerramentasMep/MovimentoMep.cs`, `CadeiaMep.cs`
- Test: `tests/TrichesMEP.Hidro.Core.Tests/FerramentasMep/MovimentoMepTests.cs`, `CadeiaMepTests.cs`

**Interfaces:**
- Consumes: Tarefa 1.
- Produces:
  - `static Ponto MovimentoMep.Translacao(ParDeConectores par)` = origem do fixo − origem do móvel.
  - `sealed class Rotacao { Ponto PivoMm; Ponto Eixo; double Radianos; }`; `static Rotacao MovimentoMep.ParaOpor(ParDeConectores par)`: gira o móvel em torno da origem do seu conector até a direção dele ficar oposta à do fixo; já opostas: `Radianos = 0`; mesmo sentido: eixo perpendicular, preferindo Z, `Radianos = π`.
  - `sealed class ElementoMep { int Id; IReadOnlyList<ConectorMep> Conectores; }`; `sealed class PassoDaCadeia { int IdElemento; int IdElementoFixo /* dono de Par.Fixo */; ParDeConectores Par; Rotacao Rotacao; Ponto TranslacaoMm; }`
  - `static IReadOnlyList<PassoDaCadeia> CadeiaMep.Planejar(ElementoMep fixo, IReadOnlyList<ElementoMep> outros, double toleranciaGraus, bool alinhar)`: a cada passo, entre os soltos, o de menor distância a um conector livre da cadeia; aplica rotação (se `alinhar`) e translação aos conectores simulados; o conector usado passa a ligado. Sem par válido, a cadeia para.

- [ ] **Step 1: Write the failing tests** (valores medidos)

```csharp
[Fact] public void ParaleloAfastado400TransladaAtePontaDoFixo()    // C02
{   AssertPonto(-500, -400, 0, MovimentoMep.Translacao(Par(Tubo(0,0,1500,0), Tubo(2000,400,3500,400), 10, true))); }
[Fact] public void FixoComDeclividadeLevaACotaDaPonta()            // C04
{   AssertPonto(-500, 0, -15, MovimentoMep.Translacao(Par(Tubo3d(0,0,0, 1500,0,-15), Tubo(2000,0,3500,0), 10, true))); }
[Fact] public void MovelAQuinzeGrausGiraMenosQuinzeEmZ()           // C07
{   var r = MovimentoMep.ParaOpor(Par(Tubo(0,0,1500,0), Tubo(2000,300,3352,662), 10, false));
    AssertPonto(0, 0, 1, r.Eixo); Assert.Equal(-15 * Math.PI / 180, r.Radianos, 3); }
[Fact] public void CadeiaColinearTransladaUmPorVez()               // C32
{   var p = CadeiaMep.Planejar(El(1, 0,0,1000,0), new[] { El(2, 1300,0,2300,0), El(3, 2600,0,3600,0) }, 10, false);
    Assert.Equal(new[] { 2, 3 }, p.Select(x => x.IdElemento));
    AssertPonto(-300, 0, 0, p[0].TranslacaoMm); AssertPonto(-600, 0, 0, p[1].TranslacaoMm); }
[Fact] public void CadeiaComAlinhamentoCorrigeDesvioLateral()      // C33
{   var p = CadeiaMep.Planejar(El(1, 0,0,1000,0), new[] { El(2, 1300,300,2300,300), El(3, 2600,-200,3600,-200) }, 10, true);
    AssertPonto(-300, -300, 0, p[0].TranslacaoMm); AssertPonto(-600, 200, 0, p[1].TranslacaoMm); }
```

- [ ] **Step 2–4:** falha, implementação, passa (comando da Tarefa 1).
- [ ] **Step 5: Commit** `feat(ferramentas-mep): translacao, alinhamento e cadeia no Core`

### Task 3: Core: eixo de giro

**Files:**
- Create: `src/TrichesMEP.Hidro.Core/FerramentasMep/GiroDeConexao.cs`
- Test: `tests/TrichesMEP.Hidro.Core.Tests/FerramentasMep/GiroDeConexaoTests.cs`

**Interfaces:**
- Consumes: `ConectorMep`.
- Produces: `enum MotivoSemEixo { Nenhum, Travada, Solta }`; `sealed class EixoDeGiro { Ponto OrigemMm; Ponto Direcao; MotivoSemEixo Motivo; }`; `static EixoDeGiro GiroDeConexao.Eixo(IReadOnlyList<ConectorMep> conectores)` (um ligado → origem e direção dele; dois ou mais → `Travada`; nenhum → `Solta`); `static string GiroDeConexao.Texto(MotivoSemEixo m)`: "A conexão tem as duas pontas ligadas e não pode girar. Desligue uma das pontas e tente de novo." e "A conexão não está ligada a nenhum tubo, então não há eixo para girar.".

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void UmaPontaLigadaDaOEixoDela()     // medido: eixo (-1,0,0) no conector ligado
{   var e = GiroDeConexao.Eixo(new[] { C(1, 1441,0,0, -1,0,0, ligado: true), C(2, 1500,59,0, 0,1,0, ligado: false) });
    Assert.Equal(MotivoSemEixo.Nenhum, e.Motivo); AssertPonto(1441,0,0, e.OrigemMm); AssertPonto(-1,0,0, e.Direcao); }
[Fact] public void DuasPontasLigadasFicaTravada()   // Motivo Travada
[Fact] public void SemPontaLigadaRecusa()           // Motivo Solta
```

- [ ] **Step 2–4:** falha, implementação, passa.
- [ ] **Step 5: Commit** `feat(ferramentas-mep): eixo de giro no Core`

### Task 4: Loader: formato `lista` e as 23 proxies

**Files:**
- Modify: `src/TrichesMEP.Hidro.Loader/FaixaDef.cs`, `Faixa.cs`, `EspacamentoFaixa.cs`, `ImagensFaixa.cs`, `Proxies.cs`, `App.cs`, `faixa-padrao.json`
- Modify: `src/TrichesMEP.Hidro/faixa.json`
- Modify: `tools/empacotar.ps1` (aceita a lista `FerramentasMep`, valida o comando de cada item e confere e copia os ícones dos itens)
- Test: `tests/TrichesMEP.Hidro.Loader.Tests/FaixaDefTests.cs`, `ProxiesTests.cs`

**Interfaces:**
- Produces:
  - `FaixaDef.FormatoLista = "lista"`; `BotaoDef.Itens` (`List<BotaoDef>`, só na lista) e `BotaoDef.Grupo` (só nos itens); `IEnumerable<BotaoDef> FaixaDef.Comandos()` = botões que não são lista + itens das listas, na ordem do arquivo; `App.Comando(id)` procura em `Comandos()`.
  - Botão: `id` "FerramentasMep", painel "Modelagem", texto "Ferramentas\nMEP", ícone "ferramentas-mep". Itens (id, texto), por grupo:
    - Conectar: `ConectarElementos` "Conectar", `ConectarCadeia` "Conectar em cadeia", `ConectarAlinhar` "Conectar e alinhar", `ConectarAlinharCadeia` "Conectar e alinhar em cadeia", `Desconectar` "Desconectar", `DesconectarTudo` "Desconectar tudo"
    - Ramal: `Te` "Tê", `TeDeclividade` "Tê com declividade", `AlinharRamal` "Alinhar ramal", `AlinharRamalDeclividade` "Alinhar ramal com declividade", `ApararRamal` "Aparar ramal", `ApararRamalDeclividade` "Aparar ramal com declividade", `Alinhar3D` "Alinhar 3D"
    - Conexões: `GirarLivre` "Girar conexão...", `Girar45` "Girar 45°", `Girar90` "Girar 90°", `Girar180` "Girar 180°", `CotoveloCima` "Cotovelo para cima", `CotoveloBaixo` "Cotovelo para baixo", `CotoveloEsquerda` "Cotovelo para a esquerda", `CotoveloDireita` "Cotovelo para a direita", `Extensao` "Extensão de tubo"
    - Sistema: `ApagarSistema` "Apagar sistema"
  - `comando` de cada item: `TrichesMEP.Hidro.Comandos.FerramentasMep.<Id>`; itens das etapas 2 a 4: `TrichesMEP.Hidro.Comandos.FerramentasMep.EmBreve`.
  - Validação: lista sem `itens`; item sem `id`, `texto`, `grupo` ou `comando`; `formato` dentro de item; `id` repetido entre botões e itens.

- [ ] **Step 1: Write the failing tests**: `ListaComItensELidaComGruposEOrdem`, `ListaSemItensERecusada`, `IdRepetidoEntreBotaoEItemERecusado`, `ComandosIncluiItensDasListas`; em `ProxiesTests`, trocar `FaixaDef.Padrao().Botoes` por `FaixaDef.Padrao().Comandos()` (a lista não tem proxy; os 23 itens têm).
- [ ] **Step 2: Run** `dotnet test tests/TrichesMEP.Hidro.Loader.Tests -c Release` (exige o Revit 2023 instalado). Expected: FAIL.
- [ ] **Step 3: Implement**: `PulldownButtonData` com `LargeImage` do ícone; `AddPushButton` por item com `Image` 16 px e `LargeImage` 32 px; `AddSeparator()` quando `Grupo` muda; lista conta como `grande` em `EspacamentoFaixa` e `ImagensFaixa`. O teste que compara `faixa.json` com `faixa-padrao.json` deixa de comparar `comando` e `dica` dos itens, para que as etapas 2 a 4 mudem só o `faixa.json`.
- [ ] **Step 4: Run to verify pass** (com os 48 testes atuais do Loader).
- [ ] **Step 5: Commit** `feat(loader): formato lista e proxies das ferramentas MEP`

### Task 5: Revit: conectores, seleção, operações e base dos comandos

**Files:**
- Create: `src/TrichesMEP.Hidro/Revit/FerramentasMep/ConectoresRevit.cs`, `FiltroMep.cs`, `SelecaoMep.cs`, `OperacoesMep.cs`, `ToleranciaMep.cs`
- Create: `src/TrichesMEP.Hidro/Comandos/FerramentasMep/ExecucaoDeFerramenta.cs`, `EmBreve.cs`
- Test: `tests/TrichesMEP.Hidro.Tests/FerramentasMepContratoTests.cs`

**Interfaces:**
- Consumes: Tarefas 1–3; `Unidades` (pés ↔ mm) e `Dialogos.Aviso` existentes.
- Produces:
  - `static IReadOnlyList<ConectorMep> ConectoresRevit.Ler(Element e)` (conectores `End` de `MEPCurve` ou `FamilyInstance.MEPModel`; `Ligado` = `IsConnected`); `static Connector ConectoresRevit.DoRevit(Element e, int id)`.
  - `sealed class FiltroMep : ISelectionFilter`: elemento do documento ativo com conector de tubulação; `AllowReference` falso.
  - `static Element SelecaoMep.Pedir(UIDocument ui, string pedido)` (Esc → `OperationCanceledException`); `static IReadOnlyList<Element> SelecaoMep.PreSelecao(UIDocument ui)` (só os aceitos pelo `FiltroMep`).
  - `static class OperacoesMep`: `Mover(Document, ICollection<ElementId>, Ponto vetorMm)`, `Girar(Document, ElementId, Ponto pivoMm, Ponto eixo, double radianos)`, `Ligar(Document, Connector, Connector)` (DN igual: `ConnectTo`; diferente: `NewTransitionFitting`), `Desligar(Connector, Connector)`; elemento fixado: `InvalidOperationException("O elemento está fixado. Desafixe e tente de novo.")`.
  - `static double ToleranciaMep.Graus(Document d)`: identificar na API do Revit 2023 a configuração de tolerância angular de conexão da tubulação que muda entre projetos (5° e 10° medidos); sem leitura confiável, 5; registra no log a origem do valor.
  - `static Result ExecucaoDeFerramenta.Executar(ExternalCommandData dados, string titulo, Action<UIDocument> corpo)`: configura o log, grava "inicio <titulo>" e "fim <titulo> <resultado>" (a bancada sincroniza por essas linhas), `OperationCanceledException` → `Cancelled`, `InvalidOperationException` → aviso com a mensagem e `Cancelled`.
  - `EmBreve : IExternalCommand`: aviso "Esta ferramenta chega numa próxima versão do Hidro.".

- [ ] **Step 1: Write the failing test** `CadaItemDaListaTemClasseDeComandoNoPlugin`: para cada item da lista em `src/TrichesMEP.Hidro/faixa.json`, a classe do `comando` existe no assembly do plugin e implementa `IExternalCommand`. Os itens da etapa 1 ficam numa lista explícita de pendentes que a Tarefa 7 esvazia.
- [ ] **Step 2: Run** `dotnet test tests/TrichesMEP.Hidro.Tests -c Release`. Expected: FAIL.
- [ ] **Step 3: Implement** os adaptadores, `ExecucaoDeFerramenta` e `EmBreve`.
- [ ] **Step 4: Run to verify pass.**
- [ ] **Step 5: Commit** `feat(ferramentas-mep): adaptadores Revit e base dos comandos`

### Task 6: Comandos Conectar (quatro) e Alinhar 3D

**Files:**
- Create: `src/TrichesMEP.Hidro/Comandos/FerramentasMep/ConectarElementos.cs`, `ConectarAlinhar.cs`, `ConectarCadeia.cs`, `ConectarAlinharCadeia.cs`, `Alinhar3D.cs`
- Create: `src/TrichesMEP.Hidro/Revit/FerramentasMep/FluxoConectar.cs`

**Interfaces:**
- Consumes: `EscolhaDePar`, `MovimentoMep`, `CadeiaMep`, `ValidacaoDeEscolha`; Tarefa 5.
- Produces: `static void FluxoConectar.Executar(UIDocument ui, bool alinhar, bool ligar)` (`ligar = false` no Alinhar 3D) e `static void FluxoConectar.Cadeia(UIDocument ui, bool alinhar)`.

Fluxo simples: pedidos "Escolha o elemento fixo" e "Escolha o elemento que vai se mover"; `ValidacaoDeEscolha.DoisElementos`; `Escolher(..., exigirOpostos: !alinhar && ligar)`; sem par, aviso pelo motivo ("Não há conectores livres para ligar.", "Os conectores não estão alinhados. Use Conectar e alinhar.", "Os elementos têm conectores de tipos diferentes."); numa transação: rotação (se `alinhar`), translação do móvel e dos demais pré-selecionados, `Ligar` (se `ligar`). Cadeia: dois ou mais pré-selecionados; pedido "Escolha, entre os selecionados, o elemento fixo"; aplica os passos de `CadeiaMep.Planejar` numa transação.

- [ ] **Step 1:** Build `dotnet build TrichesMEP.Hidro.sln -c Release` antes da mudança (0 erros, 0 avisos).
- [ ] **Step 2:** Implementar os cinco comandos sobre `FluxoConectar`.
- [ ] **Step 3:** Build sem erros nem avisos; testes do Core e do plugin passando.
- [ ] **Step 4:** Casos-alvo na bancada (Tarefa 9): C01, C02, C04, C06, C07, C16, C32, C33.
- [ ] **Step 5: Commit** `feat(ferramentas-mep): conectar, cadeias e alinhar 3D`

### Task 7: Desconectar, Desconectar tudo e Girar

**Files:**
- Create: `src/TrichesMEP.Hidro/Comandos/FerramentasMep/Desconectar.cs`, `DesconectarTudo.cs`, `Girar45.cs`, `Girar90.cs`, `Girar180.cs`, `GirarLivre.cs`
- Create: `src/TrichesMEP.Hidro/Revit/FerramentasMep/FluxoGirar.cs`, `src/TrichesMEP.Hidro/Janelas/JanelaGiroDeConexao.cs`

**Interfaces:**
- Consumes: `GiroDeConexao`; Tarefa 5.
- Produces: `static void FluxoGirar.Executar(UIDocument ui, double graus)`; `static bool JanelaGiroDeConexao.Escolher(IntPtr dono, out double graus)` (atalhos 45°, 90° e 180°, sentido horário ou anti-horário, valor de −360 a 360; fora da faixa o botão fica desabilitado com "Digite um valor entre −360° e 360°.").

Desconectar: pedidos "Escolha o primeiro elemento" e "Escolha o segundo elemento"; desliga os conectores que ligam um ao outro; sem ligação comum, aviso "Os elementos não estão ligados entre si.". Desconectar tudo: com a pré-seleção, desliga todos os pares ligados entre os selecionados. Girar: pré-seleção de uma conexão ou pedido; `GiroDeConexao.Eixo`; sem eixo, aviso com `GiroDeConexao.Texto`; gira `graus` (positivo = anti-horário em torno do eixo), somando à posição atual.

- [ ] **Step 1–3:** implementação, build sem erros, testes passando; esvaziar a lista de pendentes da Tarefa 5.
- [ ] **Step 4:** Casos-alvo na bancada: C08, C31, C24, C25, C26, C47 (giro repetido).
- [ ] **Step 5: Commit** `feat(ferramentas-mep): desconectar e girar`

### Task 8: Ícones

**Files:**
- Create: `src/TrichesMEP.Hidro/Icons/originais/mep/*.xaml` (um desenho WPF por ícone: a lista e os 23 itens)
- Create: `tools/desenhar-icones-mep.ps1` (renderiza cada XAML em `Icons/originais/<nome>.png`, 1024 px, fundo transparente, via `RenderTargetBitmap`)
- Modify: `src/TrichesMEP.Hidro/Icons/README.md`
- Generated: `Icons/<nome>_16.png`, `_32.png`, `_128.png` por `tools/preparar-icones.ps1`

Estilo do README dos ícones (tubo cinza, conexão azul em perspectiva, seta de fluxo); uma metáfora própria por ação.

- [ ] **Step 1:** Desenhar, renderizar e rodar `tools/preparar-icones.ps1`. Até aqui o `tools/empacotar.ps1` recusa o pacote com `icone ausente`, porque já confere os ícones da lista e dos 23 itens.
- [ ] **Step 2:** Montar uma prancha com os tamanhos 16, 32 e 128 px e mostrar ao usuário. Expected: aprovação antes do PR.
- [ ] **Step 3: Commit** `feat(ferramentas-mep): icones da lista`

### Task 9: Bancada comparativa, instalação de teste e PR

**Files:**
- Modify: `tests/nativo/ferramentas-mep/bancada.ps1` (`-Alvo referencia|proprio`; o próprio usa a aba "TrichesMEP Hidro", o log do Hidro e as linhas "inicio"/"fim")
- Modify: `tests/nativo/ferramentas-mep/casos.json` (execuções com `"alvo": "proprio"`; casos C60 móvel fixado, C61 pré-seleção com parede, C62 diâmetros 100 e 75)
- Modify: `tests/nativo/ferramentas-mep/analisar.py` (`--comparar`: recibo próprio × recibo do plugin de referência no mesmo caso: deslocamentos com tolerância de 1 mm, peças criadas por categoria e `PartType`, ligações)
- Modify: `docs/VALIDACAO.md`, `README.md`

- [ ] **Step 1:** Empacotar uma versão de desenvolvimento; com autorização do usuário e o Revit fechado, instalar com atualização do Loader.
- [ ] **Step 2:** `bancada.ps1 -Acao preparar`, `montar` e `rodar -Alvo proprio` nos casos das Tarefas 6 e 7 e em C60–C62.
- [ ] **Step 3:** `python -I analisar.py <recibos> <saida.md> --comparar`. Expected: mesmos deslocamentos (±1 mm), mesmas ligações e mesmo tipo de peça que o plugin de referência em cada caso; C60 e C61 com aviso e modelo inalterado; C62 com redução.
- [ ] **Step 4:** Registrar a rodada em `docs/VALIDACAO.md`, sem nomes de terceiros, e a seção Ferramentas MEP no README.
- [ ] **Step 5:** Commit, push da branch e PR para a `main` com os resultados da bancada.
