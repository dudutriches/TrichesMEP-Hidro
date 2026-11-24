# Traçado contínuo Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Com o destino fixado, clique esquerdo, Enter ou "Confirmar" criam o trecho e a sessão segue da ponta nova, até Esc, "Encerrar" ou uma ligação a ponta capturada.

**Architecture:** A regra "clique esquerdo com destino fixado confirma" fica em `EstadoTracadoRamal.Interpretar`, em Core, testável sem o Revit. `SessaoTracadoRamal.ProcessarAcao` interpreta a ação pendente e, depois de montar, só encerra quando o trecho ligou a uma ponta. A ação `Continuar` e o botão "Confirmar e continuar" saem.

**Tech Stack:** C# net48, Revit 2023 API, xUnit. Antes dos comandos, definir `$dotnet` com o executável do SDK disponível na máquina: `(Get-Command dotnet -ErrorAction Stop).Source` quando estiver no PATH, ou o caminho da instalação local informado pelo operador. Manter esse caminho na variável da sessão, fora deste plano.

**Spec:** `docs/superpowers/specs/2026-11-14-tracado-continuo-design.md`

## Global Constraints

- O hook de entrada não chama a API do Revit; a sessão usa ExternalEvent; a prévia usa DirectContext3D; nenhuma transação aberta durante a navegação; conectores reobtidos por ID após commit.
- Pacote novo `0.2.0_20261114_r38`, assembly `0.2.0.2548`. Nunca sobrescrever pacote instalado; rollback gravando `0.2.0_20261113_r37` em `%APPDATA%\Autodesk\Revit\Addins\2023\TrichesMEP.Hidro\current.txt`.
- Nenhum nome de terceiro no repo, na interface, no código ou nos commits.
- Prova nativa só com a cópia QA própria ativa e o PC livre. Não salvar, fechar nem alterar projetos do usuário. Esc nunca por teclado global: vai pelo modo `tecla` da Ponte.
- Teste offline e prova funcional no Revit são relatados separadamente.
- Textos fixos: faixa "Clique ou Enter cria e segue" e, com ponta capturada, "Clique ou Enter liga e encerra"; barra "Destino fixado · clique de novo ou Enter para criar".

## Review Focus

1. Segundo clique simples antes de a fixação ser processada: é descartado (ação pendente) e só fixa. A prova deve registrar a primeira ação ainda pendente e excluir a mensagem de clique duplo; um intervalo fixo entre cliques não prova essa condição. Teste: Task 4, cenário f, com controle após o processamento da primeira ação.
2. Clique duplo na planta: o segundo toque (0x203) não cria. Teste: Task 1 (`Interpretar(Nenhuma)` com destino fixado) e Task 4, cenário d.
3. Botão direito com destino fixado: não cria. Teste: Task 1 e Task 4, cenário e.
4. Montagem recusada no clique (luva falha): trecho revertido, destino segue fixado com o motivo, e um novo clique tenta de novo. Teste: Task 4, cenário g.
5. Esc logo depois do clique que cria: o trecho fica e a sessão encerra. Teste: Task 4, cenário h.

---

### Task 1: Regra do clique e textos da faixa (Core)

**Files:**
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/EstadoTracadoRamal.cs`
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/EntradaTracadoRamal.cs:6`
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/TextoTracadoRamal.cs:24-32`
- Test: `tests/TrichesMEP.Hidro.Core.Tests/ModelagemHidrossanitaria/EstadoTracadoRamalTests.cs`, `TextoTracadoRamalTests.cs:35-46`

**Interfaces:**
- Produces: `public AcaoTracadoRamal Interpretar(AcaoTracadoRamal acao)` em `EstadoTracadoRamal`: `Confirmar` quando `PodeConfirmar && acao == FixarDestino`; senão a própria `acao`.
- Produces: `public static string Atalhos(EstadoTracadoRamal estado, bool ocupada, bool liga)`; `liga` = o destino fixado está preso a uma ponta capturada.
- Produces: `enum AcaoTracadoRamal { Nenhuma, FixarDestino, FixarPontoLivre, Alternar, AjustarDestino, Confirmar, Cancelar }`.

- [ ] **Step 1: Escrever os testes que falham**

```csharp
[Fact] public void CliqueEsquerdoComDestinoFixadoConfirmaEDireitoNao()
{
    var estado = new EstadoTracadoRamal();
    estado.AtualizarDestino(new Ponto(2000,600,0),Rotas());
    Assert.Equal(AcaoTracadoRamal.FixarDestino, estado.Interpretar(AcaoTracadoRamal.FixarDestino));
    estado.Fixar();
    Assert.Equal(AcaoTracadoRamal.Confirmar, estado.Interpretar(AcaoTracadoRamal.FixarDestino));
    Assert.Equal(AcaoTracadoRamal.FixarPontoLivre, estado.Interpretar(AcaoTracadoRamal.FixarPontoLivre));
    Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.Interpretar(AcaoTracadoRamal.Nenhuma)); // segundo toque do clique duplo
    Assert.Equal(AcaoTracadoRamal.Alternar, estado.Interpretar(AcaoTracadoRamal.Alternar));
    estado.Ajustar();
    Assert.Equal(AcaoTracadoRamal.FixarDestino, estado.Interpretar(AcaoTracadoRamal.FixarDestino));
    estado.Fixar(); estado.Encerrar();
    Assert.Equal(AcaoTracadoRamal.FixarDestino, estado.Interpretar(AcaoTracadoRamal.FixarDestino));
}
```

Em `AtalhosSeguemOEstadoESoCitamATrocaQuandoHaOutraRota`, chamar `Atalhos(..., false)` com o terceiro argumento e trocar as asserções do destino fixado por:

```csharp
Assert.StartsWith("Clique ou Enter cria e segue", TextoTracadoRamal.Atalhos(movel, false, false));
Assert.StartsWith("Clique ou Enter liga e encerra", TextoTracadoRamal.Atalhos(movel, false, true));
Assert.DoesNotContain("fixa", TextoTracadoRamal.Atalhos(movel, false, false));
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `& $dotnet test tests\TrichesMEP.Hidro.Core.Tests -c Release --filter "FullyQualifiedName~EstadoTracadoRamalTests|FullyQualifiedName~TextoTracadoRamalTests"`
Expected: erro de compilação (`Interpretar` não existe; `Atalhos` sem o terceiro parâmetro).

- [ ] **Step 3: Implementar `Interpretar`, o parâmetro `liga` de `Atalhos` e tirar `Continuar` do enum**

Destino fixado em `Atalhos`: `(liga ? "Clique ou Enter liga e encerra" : "Clique ou Enter cria e segue") + "  ·  " + troca + "Esc encerra"`. O destino móvel não muda.

- [ ] **Step 4: Rodar a suíte Core inteira**

Run: `& $dotnet test tests\TrichesMEP.Hidro.Core.Tests -c Release`
Expected: todos aprovados (336 antes, mais 1). O projeto do plugin só volta a compilar na Task 2; o commit fica para o fim dela.

### Task 2: Sessão, barra e documentação de uso

**Files:**
- Modify: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/SessaoTracadoRamal.cs:275,339,375-396`
- Modify: `src/TrichesMEP.Hidro/Janelas/BarraTracadoRamal.cs:16,46,69-70,83-90`
- Modify: `docs/TRACADO-INTERATIVO.md:13-17`

**Interfaces:**
- Consumes: `Interpretar`, `Atalhos(estado, ocupada, liga)` e o enum da Task 1.

- [ ] **Step 1: Sessão.** Em `ProcessarAcao`, `AcaoTracadoRamal acao = _estado.Interpretar(_pendente);`; o ramo de montagem passa a exigir `acao == AcaoTracadoRamal.Confirmar && _estado.PodeConfirmar`; depois de montar, só `resultado.Conectado` grava `_despedida` e encerra; o resto segue pelo caminho atual de continuação. Em `AtualizarBarra`, `Atalhos(_estado, _ocupada, TuboCapturado.HasValue)`.
- [ ] **Step 2: Barra.** Tirar o campo `_continuar` e o botão "Confirmar e continuar". Estado fixado: "Destino fixado · clique de novo ou Enter para criar". Dicas: `_ajustar` e `_confirmar` com "Clique na planta para fixar o destino primeiro." enquanto não fixado; com ponta capturada, `_confirmar` diz "Liga os dois tubos e encerra: não sobra ponta livre para continuar."
- [ ] **Step 3: Documentação de uso.** Itens 7 a 9 e a linha 17 de `docs/TRACADO-INTERATIVO.md` descrevem o comportamento do spec: o primeiro clique fixa; com o destino fixado, clique esquerdo, Enter ou Confirmar criam e a sessão segue da ponta final real; ligado a uma ponta, encerra com a faixa de cinco segundos; botão direito e segundo toque do clique duplo não criam. O terceiro toque de um clique triplo é um clique novo e cria se a fixação já foi processada. Esc e Encerrar mantêm os trechos criados. Distinguir os resultados históricos até r37, que ainda tinham o botão "Confirmar e continuar" e encerravam ao confirmar, do r38: resultado no rodapé ao seguir; faixa de cinco segundos somente ao encerrar por ligação.
- [ ] **Step 4: Build**

Run: `& $dotnet build TrichesMEP.Hidro.sln -c Release`
Expected: 0 erros, 0 avisos.

- [ ] **Step 5: Todas as suítes offline**

Run: `& $dotnet test TrichesMEP.Hidro.sln -c Release` e `node --test "tests/ui/*.test.mjs"`
Expected: Core 337, Loader 48 e interface 87 aprovados.

- [ ] **Step 6: Nada de `Continuar` em `src`**

Run: `git grep -n "Continuar" -- src`
Expected: nenhuma linha.

- [ ] **Step 7: Revisão adversarial do diff** (workflow com verificação cética de cada achado). Achado confirmado vira correção com teste, e a correção também passa por revisão.

- [ ] **Step 8: Commit**

```bash
git add src tests/TrichesMEP.Hidro.Core.Tests docs/TRACADO-INTERATIVO.md docs/superpowers
git commit -m "feat(ramal): traçado contínuo, o segundo clique cria e segue"
```

### Task 3: Pacote r38

- [ ] **Step 1:** `tools\empacotar.ps1 -Versao 0.2.0 -RevisaoPacote 38 -RevisaoAssembly 2548 -Desenvolvimento -DotNet $dotnet`. Expected: pasta `0.2.0_20261114_r38`.
- [ ] **Step 2:** Conferir que o Revit não tem a barra "Traçar Ramal · Interativo" aberta (janela visível do processo do Revit). Com a barra aberta, não instalar: o loader lê `current.txt` a cada clique, e uma sessão r38 abriria ao lado da r37.
- [ ] **Step 3:** `tools\instalar.ps1 -Versao 0.2.0_20261114_r38`. Expected: `current.txt` = r38 e a pasta r37 intacta.
- [ ] **Step 4:** Cabeçalho "Estado desta revisão" de `docs/TRACADO-INTERATIVO.md` com r38 e assembly `0.2.0.2548`; commit.

### Task 4: Prova nativa r38 (só com o Revit livre e a QA ativa)

Roteiro pendente, sem alegação de execução. Entrada real por `passo.ps1`/`entrada.ps1`; Esc pelo modo `tecla`; estado e modelo conferidos por `ponte.ps1` antes e depois. O cenário f exige controle determinístico pelo harness e deve ser identificado como prova pela API, separado da entrada real dos demais cenários.

- [ ] a. Clique e segundo clique: um trecho; sessão ativa, `montagens` 1, origem no tubo final, prévia móvel desenhada.
- [ ] b. Enter e clique real em "Confirmar": criam e seguem.
- [ ] c. Ponta capturada: o segundo clique liga e a sessão encerra com a faixa de despedida.
- [ ] d. Clique duplo: só fixa, `montagens` 0. Registrar a mensagem do segundo toque (`WM_LBUTTONDBLCLK`, `0x203`). Em subcaso de clique triplo, registrar o terceiro toque como clique simples e comprovar que cria uma montagem quando a primeira fixação já foi processada.
- [ ] e. Botão direito com destino fixado: `montagens` 0, destino fixado.
- [ ] f. Duas pressões simples enquanto a primeira ação ainda está pendente, sem depender de intervalo entre cliques. Preparar um pedido de ensaio que percorra os métodos de produção de entrada e `PedirPelaVista` duas vezes no mesmo contexto, antes de devolver o controle ao loop do Revit. Registrar duas sequências `WM_LBUTTONDOWN`/`WM_LBUTTONUP` (`0x201`/`0x202`), nenhuma `WM_LBUTTONDBLCLK` (`0x203`), e os snapshots imediatamente antes e depois da segunda pressão: `_pendente = FixarDestino`, destino ainda móvel, `montagens = 0`. Não escrever nos campos da sessão para fabricar a pendência. Ao liberar o processamento, conferir destino fixado, `montagens = 0`, IDs e rede inalterados. Controle: somente depois de observar `_pendente = Nenhuma` e destino fixado, entregar outra pressão simples pelo mesmo caminho; ela deve criar uma montagem e continuar. O harness atual ainda precisa desse modo de ensaio; sem esses registros, o cenário permanece pendente. Duas chamadas de ação pela barra não substituem a passagem pelo caminho da vista, e um atraso de 50 ms não é evidência de ação pendente.
- [ ] g. Alvo de 20 mm (`editar`): montagem revertida, motivo na barra, destino fixado; novo clique tenta de novo.
- [ ] h. Esc logo depois do clique que cria: o trecho fica e a sessão encerra.
- [ ] i. Esc depois de dois trechos: os dois ficam; Ctrl+Z, já fora da sessão, desfaz um trecho por vez.
- [ ] j. A barra mostra quatro botões, sem "Confirmar e continuar".
- [ ] **Registrar:** cenários em `tests/nativo/gerar-evidencia.py`, resumo `docs/testes/tracado-robustez-r38-<data>.json` e linhas novas na aceitação nativa de `docs/TRACADO-INTERATIVO.md`; commit.
