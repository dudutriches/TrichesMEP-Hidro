# Ventilar Ramal — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** botão "Ventilar Ramal" no painel Modelagem. Um clique num tubo de esgoto, em planta ou em 3D ortográfica, insere ali um tê com a boca girada, um joelho de 45° e 15 cm de tubo em aclive de 1%. Enter vira o lado.

**Architecture:**
- A geometria é uma função pura no Core, com testes.
- No add-in, um montador corta o ramal, escolhe o tê nas preferências de roteamento do tipo do tubo e monta a saída, sempre numa transação que é desfeita por inteiro em caso de falha.
- O comando é um laço de `PickObject`. Um gancho de teclado transforma o Enter num Esc marcado, que encerra a seleção para o comando trocar o lado.

**Tech Stack:** C# (net48, Revit 2023 API), xUnit. Compilar e testar com o SDK em `%LOCALAPPDATA%\Microsoft\dotnet`.

**Spec:** `docs/superpowers/specs/2026-11-25-ventilar-ramal-design.md`

## Global Constraints

- Joelho de **45° exatos**, com tolerância de 0,5° na conferência. O tubo final sai em **aclive de 1%**, subindo à medida que se afasta do tê. O 1% vem do giro do tê: a boca fica a 45° + atan(0,01) ≈ 45,573° acima da horizontal num ramal em nível.
- Tubo final de **150 mm**, do centro do joelho até a ponta livre, perpendicular ao ramal em planta.
- DN da ventilação: ramal 75 ou 100 → **50**. Ramal 40 ou 50 → **o mesmo DN**. Outro DN → recusa. A tolerância de DN é 0,5 mm.
- Tê e joelho vêm só das preferências de roteamento do tipo do ramal. Não se monta tê cheio com redução, nem junção Y. As preferências terminam a montagem exatamente como estavam, e nenhuma cópia de `PipeType` fica no modelo.
- Tubos novos: o mesmo `PipeType` do ramal. O sistema é o único `PipingSystemType` com `SystemClassification == Vent`. Zero ou mais de um → recusa, **antes** de cortar o ramal.
- Vistas: `ViewPlan`, ou `View3D` com `!IsPerspective`. Qualquer outra → recusa com motivo.
- Cada montagem e cada troca de lado é uma `Transaction` própria. Em qualquer falha a transação é desfeita, o ramal fica como estava e o motivo aparece em `Dialogos.Aviso`.
- Textos para o usuário em português do Brasil, no tom dos avisos existentes.

## Review Focus

1. **Enter antes de qualquer ventilação montada** não faz nada: a seleção recomeça e não encerra. Teste no Task 4, passo 2.
2. **Modelo sem sistema Vent, ou com dois:** recusa sem tocar no ramal, porque a conferência vem antes do `BreakCurve`. Ensaio no Task 5.
3. **Clique perto de uma conexão ou da ponta do tubo:** recusa limpa e ramal intacto, ou seja, mesmo número de tubos e conexões antes e depois. Ensaio no Task 5.
4. **Ramal desenhado no sentido inverso**, do jusante para o montante: o tubo final continua subindo 1% e perpendicular ao ramal. Só o lado inicial muda. Teste no Task 1.
5. **Tipo cuja primeira junção é um Y**, mas com um tê mais abaixo na lista: monta com o tê, e a ordem das regras fica igual à de antes. Ensaio no Task 5.

---

### Task 1: Geometria da saída no Core

**Files:**
- Create: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/SaidaVentilacaoRamal.cs`
- Test: `tests/TrichesMEP.Hidro.Core.Tests/ModelagemHidrossanitaria/SaidaVentilacaoRamalTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class SaidaVentilacaoRamal
  {
      public const double AclivePercentual = 1, TuboFinalMm = 150, AnguloJoelhoGraus = 45;
      public Ponto TeMm { get; }      // centro do tê, no eixo do ramal
      public Ponto Boca { get; }      // direção unitária da boca do tê
      public Ponto JoelhoMm { get; }  // TeMm + Boca·inclinadoMm
      public Ponto Final { get; }     // direção unitária do tubo final
      public Ponto PontaMm { get; }   // JoelhoMm + Final·TuboFinalMm
      public double GiroGraus { get; } // θ, ângulo da boca a partir de "para cima, perpendicular ao ramal"
      public static double? DnVentilacao(double dnRamalMm);
      public static bool EhNomeDeTe(string familiaETipo);
      public static SaidaVentilacaoRamal Tracar(Ponto eixoRamal, Ponto teMm, int lado, double inclinadoMm);
  }
  ```

- [ ] **Step 1: Escrever os testes que falham**

  `Ang(a,b)` é o ângulo em graus entre dois vetores, e `H(v)` é o módulo horizontal. Use tolerância de 1e-6.
  - `RamalEmNivelSaiA45MaisUmPorCentoComJoelhoDe45`: `Tracar(new Ponto(1,0,0), new Ponto(0,0,0), 1, 200)`.
    - `Boca·eixo == 0`.
    - `asin(Boca.Z)` em graus == `45 + atan(0.01)·180/π`.
    - `Ang(Boca, Final) == 45`.
    - `Final.Z / H(Final) == 0.01`.
    - `Final·eixo == 0`.
    - `JoelhoMm == Boca·200`.
    - `PontaMm == JoelhoMm + Final·150`.
  - `LadoPositivoFicaAEsquerdaDoEixo`: com eixo +X e `lado = 1`, vale `Boca.Y > 0` e `Final.Y > 0`. Com `lado = -1`, Y troca de sinal e Z fica igual.
  - `RamalComDeclividadeMantemAsMesmasRegras`: eixo `(1,0,-0.02)` normalizado, `lado = -1`.
    - `Boca` perpendicular ao eixo em 3D.
    - `Ang(Boca, Final) == 45`.
    - `Final.Z / H(Final) == 0.01`.
    - Componente horizontal de `Final` perpendicular à componente horizontal do eixo.
  - `EixoInvertidoContinuaSubindo`: eixo `(-1,0,0.01)`. Valem `Final.Z > 0` e as mesmas regras do teste anterior.
  - `EixoInclinadoDemaisEhRecusado`: eixos `(0,0,1)` e `(1,0,1)` normalizado lançam `ArgumentException`. O mesmo vale para `lado = 0` e para `inclinadoMm <= 0`.
  - `DnDaVentilacao` (Theory):
    - 100→50, 75→50, 99.8→50;
    - 50→50, 40→40;
    - 150→null, 60→null.
  - `NomesDeTe` (Theory):
    - `"Tê 90 PVC Esgoto"`, `"Tee - Generic"` e `"Conexao_te PVC"` → true;
    - `"Junção 45 PVC"`, `"Wye"`, `"Tê de inspeção"`, `"Junção dupla"` e `"Double Tee"` → false.

- [ ] **Step 2: Rodar e ver falhar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release` (falha: `SaidaVentilacaoRamal` não existe)

- [ ] **Step 3: Implementar `SaidaVentilacaoRamal`**

  - `t` = eixo normalizado. Recusar se `|t.Z| >= 1/√2 - 1e-8`, como em `SaidasDaAlca`.
  - `u = normalize(Z − (Z·t)·t)`, `s = normalize(Z × t)`. Ambos são perpendiculares a `t`, e `s` é horizontal, apontando para a esquerda.
  - `γ = atan(0.01)`, `c = √(1 − t.Z²)`. A direção final é `d = lado·cosγ·s + sinγ·Z`.
  - A boca é `b = cosθ·u + lado·sinθ·s`, e θ sai de `b·d = cos45°`, ou seja, `A·cosθ + B·sinθ = √2/2`, com `A = c·sinγ` e `B = cosγ`:
    ```
    R = √(A²+B²);  φ = atan2(A, B);  θ = asin(√2/2 / R) − φ
    ```
    Num ramal em nível, θ = 45° − γ.
  - `EhNomeDeTe`: copiar a regra de nome de `JuncaoTemporaria.Tentativas`, em minúsculas. Exclui `dupl`, `inspe`, `invert`, `double`, `jun` e `wye`. Exige `tê`, `_te` ou `tee`.
  - `DnVentilacao`: comparar com tolerância de 0,5 mm.

- [ ] **Step 4: Rodar e ver passar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release; dotnet test tests/TrichesMEP.Hidro.Core.Tests -c Release --no-build --filter FullyQualifiedName~SaidaVentilacaoRamalTests`
  Expected: todos passam. A suíte do Core inteira continua passando.

- [ ] **Step 5: Commit**

  `git add` dos dois arquivos; `git commit -m "Geometria da saída de ventilação no ramal: tê girado, joelho de 45° e 1%"`

---

### Task 2: Montador no Revit

**Files:**
- Create: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/MontadorVentilacaoRamal.cs`
- Modify: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/ConexoesDaPrevia.cs:501` (`ConferirAnguloDoJoelho` ganha `double tolerancia = 1`; os chamadores atuais não mudam)

**Interfaces:**
- Consumes: `SaidaVentilacaoRamal` (Task 1); `MontadorRamal.Sistema`, `MontadorRamal.DnMm`; `ConexoesDaPrevia.Ponta`/`PortasFisicas`/`ConferirAnguloDoJoelho`; `MontagemLateralMedida.Perfil`; `ProjecaoCursorRamal.PontoNoEixoEmPlanta`; `Unidades` (`EmMm`, `EmPes`, `SemUnidade`).
- Produces:
  ```csharp
  internal sealed class RecusaVentilacao : Exception { internal RecusaVentilacao(string motivo); }
  internal sealed class VentilacaoMontada
  {
      internal ElementId Te, Inclinado, Joelho, Final, TipoTubo, Sistema, Nivel;
      internal XYZ CentroTe, EixoRamal; internal int Lado; internal double DnVentilacaoMm;
  }
  internal static class MontadorVentilacaoRamal
  {
      internal static VentilacaoMontada Montar(Document doc, Pipe ramal, XYZ pontoClicado, View vista);
      internal static VentilacaoMontada TrocarLado(Document doc, VentilacaoMontada atual);
  }
  ```

- [ ] **Step 1: Implementar `Montar`**

  Tudo numa `Transaction("Ventilar ramal")`. Qualquer exceção leva a `RollBack` e a uma `RecusaVentilacao` com a mensagem. Na ordem:
  1. Conferir, antes de qualquer alteração:
     - o tubo é Sanitary (`MontadorRamal.Sistema`), não está fixado, está fora de grupo e tem `ReferenceLevel`;
     - não tem conector de corpo (`ConnectorType.Curve`) conectado;
     - `|t.Z| < 1/√2`;
     - `DnVentilacao` não é nulo;
     - o sistema Vent é único.
  2. Ponto do tê:
     - em `View3D`, `Line.Project(pontoClicado)` no eixo;
     - em `ViewPlan`, `PontoNoEixoEmPlanta(ponto.EmMm(), 0, a.EmMm(), b.EmMm())`.
     - Recusar se a distância a uma das pontas for menor que `DN ramal + DN ventilação`.
     - `// shortcut: folga fixa; trocar pela medida das bolsas se o ensaio recusar cliques bons`.
  3. `PlumbingUtils.BreakCurve`. Uma sonda `Pipe.Create(doc, sistemaVent, tipo, nivel, C, C + Boca·8·DNv)` no DN da ventilação, com `Boca` de `Tracar(t, C, +1, 1)`.
  4. Tê, dentro de uma `SubTransaction` por tentativa:
     - `NewTeeFitting(ponta1, ponta2, sonda)`;
     - aceitar só se `MechanicalFitting.PartType == Tee`, se `MontagemLateralMedida.Perfil(te, true)` tiver como lateral a boca ligada à sonda, e se essa boca tiver o DN da ventilação.
     - Se não passar, desfazer a SubTransaction. Para cada regra `i > 0` do grupo `Junctions` cujo símbolo satisfaz `EhNomeDeTe(FamilyName + " " + Name)`: mover a regra para o índice 0 (`GetRule`, `RemoveRule`, `AddRule(grupo, regra, 0)`), tentar de novo e restaurar a ordem num `finally`.
     - Sem nenhum tê: `"O tipo {tipo} não tem tê a 90° nas preferências de roteamento para DN {dnR:0} × {dnV:0}."`
  5. Desligar e apagar a sonda, como em `DerivacaoNaPrumada.Criar`. Chamar `MontarSaida(lateral, Tracar(t, C, +1, rTe + 2·DNv))`, onde `rTe` é a distância de `C` à boca lateral.
     - `// shortcut: 2·DN para joelho e tubo visível; ajustar no ensaio com as famílias do escritório`.
  6. Conferir o ramal:
     - as duas metades têm o mesmo tipo, sistema e DN e continuam colineares com o eixo original, até 0,5 mm;
     - os vizinhos externos das pontas não mudaram.
     - Seguir o `Conferir` de `DerivacaoNaPrumada`.
  7. `Commit`. Devolver `VentilacaoMontada` com `Lado = +1`.

  `MontarSaida` (privado), dado `lateral`, `saida`, sistema, tipo, nível e DN:
  - criar o tubo inclinado de `lateral.Origin` a `saida.JoelhoMm` e ligá-lo à `lateral`;
  - criar o tubo final de `JoelhoMm` a `PontaMm`;
  - `NewElbowFitting` entre os dois;
  - exigir `PartType == Elbow` e `ConferirAnguloDoJoelho(joelho, 45, 0.5)`.

- [ ] **Step 2: Implementar `TrocarLado`**

  Numa `Transaction("Ventilar ramal: trocar lado")`:
  1. Apagar `Inclinado`, `Joelho` e `Final`.
  2. `nova = Tracar(EixoRamal, CentroTe, −Lado, 1)`.
  3. Girar o tê com `ElementTransformUtils.RotateElement` em torno de `Line.CreateUnbound(CentroTe, EixoRamal)`, pelo ângulo com sinal entre a direção atual da boca lateral e `nova.Boca` (cerca de 2θ ≈ 88,9°).
  4. Conferir a boca lateral, com tolerância de 1°, e conferir que as duas metades do ramal continuam ligadas ao tê, a até 0,5 mm.
  5. `MontarSaida` com `rTe + 2·DNv`. `Commit`. Devolver com `Lado = −Lado`.

  Falha leva a `RollBack` e `RecusaVentilacao`. O lado anterior permanece.

- [ ] **Step 3: Compilar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release`
  Expected: 0 erros. As suítes do Core, do Loader e do add-in continuam passando (`dotnet test ... --no-build`; as 30 falhas de `PecasSanitariasTests` por `RevitAPIFoundation` são do executor e já existiam).

- [ ] **Step 4: Commit**

  `git commit -m "Monta a ventilação no ramal com tê das preferências de roteamento e troca de lado"`

---

### Task 3: Gancho do Enter durante a seleção

**Files:**
- Create: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/EnterNaSelecao.cs`

**Interfaces:**
- Consumes: `SessaoTracadoRamal.AreaDaVista`, `EntradaViewportRamal.LocalizarVista`.
- Produces:
  ```csharp
  internal sealed class EnterNaSelecao : IDisposable
  {
      internal EnterNaSelecao(IntPtr janelaRevit, AreaViewportRamal area);
      internal bool PediuTroca { get; }
      internal void Rearmar(); // PediuTroca = false, chamado antes de cada PickObject
  }
  ```

- [ ] **Step 1: Implementar**

  - Gancho local `WH_GETMESSAGE` na thread do Revit. As declarações P/Invoke e a técnica são as de `IndicacaoSaida.CliqueNaVista`.
  - Um `WM_KEYDOWN` com `VK_RETURN` (0x0D), numa janela que é a vista ou filha dela, vira `PediuTroca = true`: reescrever a mensagem para `WM_KEYDOWN` Esc e postar o `WM_KEYUP` Esc, como faz a `CliqueNaVista`.
  - O Esc do teclado passa sem mudança.
  - `Dispose` desregistra o gancho e, se o desregistro falhar, mantém o delegate vivo, como em `EntradaViewportRamal`.

- [ ] **Step 2: Compilar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release`. Expected: 0 erros.

- [ ] **Step 3: Commit**

  `git commit -m "Transforma o Enter num Esc marcado durante a seleção do Ventilar Ramal"`

---

### Task 4: Comando e botão

**Files:**
- Create: `src/TrichesMEP.Hidro/Comandos/VentilarRamal.cs`
- Modify: `src/TrichesMEP.Hidro/faixa.json`, `src/TrichesMEP.Hidro.Loader/faixa-padrao.json`, `src/TrichesMEP.Hidro.Loader/Proxies.cs`
- Test: `tests/TrichesMEP.Hidro.Loader.Tests/FaixaDefTests.cs:246`. `ProxiesTests` e `ComandosDaFaixaTests` já cobrem o botão novo.

**Interfaces:**
- Consumes: `MontadorVentilacaoRamal`, `VentilacaoMontada`, `RecusaVentilacao` (Task 2); `EnterNaSelecao` (Task 3).

- [ ] **Step 1: Teste da faixa falhando**

  Em `FallbackMostraSomenteOsComandosHidrossanitarios`, os ids esperados passam a `{ "EstudosPreliminares", "DiagnosticoRede", "TracarRamal", "OneClickModelling", "VentilarRamal" }`.
  Run: build e `dotnet test tests/TrichesMEP.Hidro.Loader.Tests -c Release --no-build`. Expected: FAIL nesse teste.

- [ ] **Step 2: Botão, proxy e comando**

  - Nas duas faixas, depois do `OneClickModelling`:
    ```json
    { "id": "VentilarRamal", "painel": "Modelagem", "texto": "Ventilar\nRamal", "formato": "grande",
      "comando": "TrichesMEP.Hidro.Comandos.VentilarRamal", "icone": "tracar-ramal",
      "dica": "Clique num tubo de esgoto, em planta ou em 3D ortográfica, para inserir a ventilação: tê girado, joelho de 45° e 15 cm de tubo em aclive de 1%. Enter vira o lado da última; clique em outro tubo para a próxima; Esc encerra." }
    ```
  - `Cmd_VentilarRamal` em `Proxies.cs`, com `[Transaction(TransactionMode.Manual)]`, no molde dos outros.
  - `VentilarRamal : IExternalCommand`, `[Transaction(TransactionMode.Manual)]`, no molde de `TracarRamal.cs` (`Log`, captura de `OperationCanceledException`, `Result.Failed` com a mensagem):
    - Vista ativa diferente de `ViewPlan` ou de `View3D` ortográfica: `Dialogos.Aviso("Use o Ventilar Ramal em planta ou em vista 3D ortográfica.")` e `Result.Cancelled`.
    - Filtro privado: `Pipe` com `MontadorRamal.Sistema(tubo)?.SystemClassification == Sanitary`.
    - Laço, com `atual` inicialmente nulo e um `using EnterNaSelecao`:
      - `Rearmar()`; `PickObject(ObjectType.Element, filtro, "Clique no tubo de esgoto para inserir a ventilação. Enter vira o lado da última. Tab alterna elementos. Esc encerra.")`
      - `OperationCanceledException` com `PediuTroca`: se `atual != null`, `atual = TrocarLado(...)`, com aviso e manutenção de `atual` em caso de `RecusaVentilacao`. **Se `atual == null`, só recomeça o laço.** Nos dois casos, `continue`.
      - `OperationCanceledException` sem `PediuTroca`: `Result.Succeeded`.
      - Tubo escolhido: `atual = Montar(...)`. Em caso de `RecusaVentilacao`, `Dialogos.Aviso(motivo)` e `atual` fica como estava.

- [ ] **Step 3: Rodar e ver passar**

  Run: build e as três suítes (`--no-build`). Expected: `FaixaDefTests`, `ProxiesTests` e `ComandosDaFaixaTests` passam. Se algum teste de `FaixaDefTests` contar botões do painel Modelagem (por exemplo a largura dos rótulos), ajustá-lo ao quinto botão.

- [ ] **Step 4: Commit**

  `git commit -m "Botão Ventilar Ramal no painel Modelagem"`

---

### Task 5: Ensaio no Revit

Cada sonda enviada à Ponte precisa da **autorização do usuário**, com a sonda, os modelos abertos e as pastas escritas descritos antes do envio. Roteiro e armadilhas na memória `ensaios-ocm-como-rodar`: versão própria por rodada (`-p:AssemblyVersion=0.3.0.<nn>`), ping antes e depois, `restaurado=true`.

- [ ] **Step 1: Sonda de montagem** no molde de `tests/nativo/TaskCommand.Robustez.cs`, numa cópia de QA, chamando `Montar`/`TrocarLado` por reflexão e desfazendo tudo no fim. Casos:
  - DN 100 a 1% e DN 50 a 2%, nas duas vistas;
  - ramal no sentido inverso;
  - troca de lado ida e volta;
  - clique a menos de DN da ponta;
  - clique ao lado de um joelho existente;
  - tipo com junção Y antes do tê, conferindo a ordem das regras antes e depois;
  - tipo sem tê 100 × 50;
  - modelo com dois sistemas Vent.

  Recibo: ângulo do joelho, aclive do tubo final, DN, tipo e sistema, e a contagem de tubos e conexões antes e depois. Gravar em `.local\ensaios-revit\ventilar-ramal`.

- [ ] **Step 2: Ajustar os dois `shortcut`** (folga de clique e trecho inclinado) se o recibo mostrar recusa de casos bons ou tubo inclinado invisível. Rodar o Task 5 de novo.

- [ ] **Step 3: Conferência pelo botão**, com o pacote instalado pelo usuário (`tools\instalar.ps1`). O usuário confere o clique, o Enter, o Tab e o Esc em planta e em 3D. A Ponte não aperta teclas.

- [ ] **Step 4: Registrar** o resultado em `docs/testes/` e abrir o PR para a `main`, somente com o pedido do usuário.
