# Montagem original do Urbitá #39 — Plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** fazer o One Click propor, no Urbitá #39, a montagem original: tronco reto no eixo da bacia, um só joelho de
45° direto no tubo de destino e bacia ventilada pelo tê DN 50 da caixa. A rota em "V" continua como uma das opções.

**Architecture:** quatro mudanças.
1. Crédito de queda na porta lateral da junção, no Core (`Tracar`, `JuncoesAntecipadas`). O trecho DN 50 que chega
   à junção recebe a marca `EntradaLateralPelaPeca`.
2. Com a marca, a topologia dá à boca lateral a direção da peça sem giro, e o add-in monta a junção pelo exemplar.
3. As tentativas compactas e as do tê depois do joelho passam a competir com as demais.
4. Nova variante "bacia ventilada pela caixa", conferida por regra própria, ao lado de `ConferirTomadas`.

**Tech Stack:** C# (.NET Framework 4.8, LangVersion latest), xUnit, Revit 2023 API no add-in.

**Spec:** `docs/superpowers/specs/2026-12-18-rota-original-urbita39-design.md`

## Global Constraints

- Branch `fix/rota-original-urbita39`, worktree `C:\Users\dudu_\Desktop\Plugins\TrichesMEP-Hidro-rota-original`.
  Nada de push nem PR sem pedido do usuário.
- SDK: `$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe`. Build: `dotnet build TrichesMEP.Hidro.sln -c Release`.
- Declividades: DN ≤ 75 a 2%, DN 100 a 1% (`DeclividadeRamal.MinimoUsual`). Nenhum tubo abaixo disso.
- Porta lateral UnMEP medida: 98,9 mm (DN 50), 109,4 mm (DN 75), 150,1 mm (DN 40, bucha 50×40 + porta).
- O crédito vale só com a caixa na porta lateral de junção de 45° (`eixoDaBacia == null`) e `trechoDeQueda == 0`.
- Bacia sem tê: ventilação ≥ DN 50 (≥ DN 75 se a carga de bacia + caixa > 17 UHC); percurso da saída da bacia ao nó do
  tê ≤ 2.400 mm (tabela 1, DN 100); tê a ≥ 100 mm da caixa e a ≥ 200 mm da bacia, pelo percurso; só uma bacia.
- Nomes de opção: a variante sem tê é `"(caixa na lateral, bacia ventilada pela caixa)"` e as demais seguem o padrão.
  Nunca usar `" · "` dentro do nome da rede: `GeradorImplantacoes.cs:147` corta o nome no último `" · "`.
- Comentários e mensagens em português. Comentário só para o porquê. Atalho com limite conhecido leva
  `// shortcut: <limite>, <quando trocar>`.
- Nunca descompilar plugins de terceiros.
- Ensaio no Revit pela Ponte só com autorização do usuário **antes de cada envio**.

## Review Focus

1. **Caixa DN 40 ou DN 75**: o crédito usa a porta do DN certo (150,1 ou 109,4), sem cair em 98,9. Teste no Task 1.
2. **Caixa em linha (redução na junção)**: sem crédito e sem marca. Teste no Task 1.
3. **Bacia longe (percurso > 2,40 m) ou bacia em bateria**: não sai a variante sem tê. Teste no Task 3.
4. **Grupo acima de 17 UHC**: a ventilação da variante sem tê sai DN 75. Teste no Task 3.
5. **Tempo**: liberar as tentativas não pode passar de 1,5× a mediana atual nos 69 executivos. Medido no Task 5.

---

### Task 1: Crédito de queda na porta lateral e marca no trecho

**Files:**
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/AlternativaSanitaria.cs:41-60`
  (`TrechoSanitario`: propriedade nova, copiada em `ComEixo`)
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/JuncaoAntecipadaSanitaria.cs:10-22` (função da porta),
  `:84` (cota da `juncao`)
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/RotaDaCaixaSanitaria.cs:378-379` (cota de `j`), `:470`
  (marca no último `Tubo` do braço)
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/TopologiaConexoesSanitarias.cs:18-26` (`Direcao` da porta
  marcada) e `:103-104` (propaga a marca)
- Test: `tests/TrichesMEP.Hidro.Core.Tests/ModelagemHidrossanitaria/DestinosSanitariosTests.cs`

**Interfaces:**
- Produces:
  - `public bool EntradaLateralPelaPeca { get; internal set; }` em `TrechoSanitario`;
  - `private static double PortaLateralDaJuncao(int dnCaixa)` em `PlanejadorSanitario` (parcial de
    `JuncaoAntecipadaSanitaria.cs`): 150,1 / 98,9 / 109,4; outro DN devolve 0 (sem crédito);
  - `public bool EntradaLateralPelaPeca { get; }` em `PortaConexaoSanitaria`.

- [ ] **Step 1: Escrever os testes que falham.** Dado do Urbitá #39, com a caixa na origem:
  - caixa `P(0,0,-2139.568)`, DN 50, saída `P(0,-1)`;
  - bacia `P(49.160,-365.083,-1750)`, DN 100, saída `P(0,0,-1)`;
  - destino `P(-752.136,-344.898,-2153.734)`, normal `P(.7070714,-.7070714,.0099995)`, DN 100, `RecuoCurva45Mm=28.5`.

```csharp
[Fact]
public void PortaLateralDaJuncaoLevaAInclinacaoDaPecaNoUrbita39()
{
    var ops = PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39()}, new[]{Destino39()});
    var marcados = ops.SelectMany(o=>o.Trechos).Where(t=>t.EntradaLateralPelaPeca).ToArray();
    Assert.NotEmpty(marcados);
    foreach (var op in ops)
    foreach (var t in op.Trechos.Where(t=>t.EntradaLateralPelaPeca))
    {
        Assert.Equal(50, t.DnMm, 3);
        // Até a face, 2%; na porta de 98,9 mm, 1% × cos 45°.
        double h = RotaRamal.Horizontal(t.InicioMm, t.FimMm);
        double esperado = .02*(h-98.9) + .01*Math.Sqrt(.5)*98.9;
        Assert.InRange(t.InicioMm.Z - t.FimMm.Z, esperado-.01, esperado+.01);
        var no = TopologiaConexoesSanitarias.Analisar(op.Trechos).Nos.Single(n=>n.PontoMm.Equals(t.FimMm));
        var porta = no.Portas.Single(p=>p.EntradaLateralPelaPeca);
        double inclinacao = porta.Direcao.Z/Math.Sqrt(porta.Direcao.X*porta.Direcao.X+porta.Direcao.Y*porta.Direcao.Y);
        Assert.InRange(inclinacao, .01*Math.Sqrt(.5)-1e-4, .01*Math.Sqrt(.5)+1e-4);
    }
}
```

  Auxiliares no topo da classe de teste:
  - `Caixa39()` → `new PecaSanitaria(14122226,TipoPecaSanitaria.CaixaSifonada,P(0,0,-2139.568),50){DirecaoSaida=P(0,-1)}`;
  - `Bacia39()` → `new PecaSanitaria(14207648,TipoPecaSanitaria.Bacia,P(49.160,-365.083,-1750),100){DirecaoSaida=P(0,0,-1)}`;
  - `Destino39()` → `new DestinoSanitario(14076881,0,TipoTrechoSanitario.Esgoto,P(-752.136,-344.898,-2153.734),P(.7070714,-.7070714,.0099995),100){RecuoCurva45Mm=28.5}`.

  Se `Nos` ou `PontoMm.Equals` não existirem com esse nome em `TopologiaConexoesSanitarias`, use o equivalente público
  do arquivo. A afirmação não muda.

  Mais dois `[Fact]`:
  - `CaixaEmLinhaNaoRecebeCreditoDaPortaLateral`: reaproveita a geometria do teste da linha 498 (a caixa em linha
    com a redução) e afirma `Assert.DoesNotContain(op.Trechos, t=>t.EntradaLateralPelaPeca)` nas opções
    `"(caixa em linha"`.
  - `PortaLateralDoDn40UsaABuchaEAPorta`: a mesma geometria do #39 com a caixa DN 40. O desnível do trecho marcado é
    `.02*(h-150.1)+.01*Math.Sqrt(.5)*150.1` (±0,01).

- [ ] **Step 2: Rodar e ver falhar.**
  `dotnet test tests/TrichesMEP.Hidro.Core.Tests -c Release --filter "FullyQualifiedName~PortaLateral|FullyQualifiedName~CaixaEmLinhaNaoRecebe"`.
  Esperado: erro de compilação (`EntradaLateralPelaPeca` não existe).

- [ ] **Step 3: Implementar.**
  - `JuncoesAntecipadas`: quando `!caixaEmLinha`, a `juncao` sobe `PortaLateralDaJuncao(dc)*(qc-qb*Math.Sqrt(.5))/100`.
    O `CabeColetor` passa a ver o crédito.
  - `Tracar`: quando `trechoDeQueda==0 && !eixoDaBacia.HasValue`, `j.Z` sobe o mesmo crédito, calculado com o
    `declive` em uso.
  - O `Tubo` do último trecho do braço (o que termina em `j`) recebe `EntradaLateralPelaPeca = crédito > 0`.
  - Na topologia, a porta (`!inicio`) de um trecho marcado tem `Direcao` com a componente horizontal do trecho e
    `Z = +qb·cos45` relativo à horizontal, normalizada. `qb` é a declividade mínima do DN do tronco no nó
    (`DeclividadeRamal.MinimoUsual(100)` = 1); passe-a pelo DN do maior trecho do nó. A marca é propagada nos
    sub-trechos (`:104`) só no sub-trecho que termina no nó da junção.
  - `ComEixo` copia a marca.

- [ ] **Step 4: Rodar os testes novos e toda a suíte Core.**
  `dotnet test tests/TrichesMEP.Hidro.Core.Tests -c Release`. Esperado: tudo verde. Os testes antigos que mudarem de
  número por causa do crédito: corrigir só se a mudança for a do crédito, e explicar cada um no commit.

- [ ] **Step 5: Commit.**
  `fix(one-click): contar a porta lateral da junção pela inclinação da peça`

### Task 2: Tentativas compactas e tê depois do joelho competem

**Files:**
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/PlanejadorSanitario.cs:140-151` (`Lados()`)
- Test: `tests/TrichesMEP.Hidro.Core.Tests/ModelagemHidrossanitaria/DestinosSanitariosTests.cs`

**Interfaces:**
- Consumes: Task 1 (crédito e marca).
- Produces: nenhuma API nova; `Gerar` passa a devolver mais alternativas.

- [ ] **Step 1: Escrever o teste que falha.**

```csharp
[Fact]
public void Urbita39PropoeOTroncoRetoComUmJoelhoNoTubo()
{
    var ops = PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39()}, new[]{Destino39()});
    var reta = Assert.Single(ops.Where(o=>{
        var esgoto=o.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto && !t.PecaId.HasValue).ToList();
        var ultimo=esgoto.Single(t=>t.FimMm.Equals(Destino39().PontoMm));
        var antes=esgoto.Single(t=>t.FimMm.Equals(ultimo.InicioMm));
        return Math.Abs(RotaRamal.Horizontal(ultimo.InicioMm,ultimo.FimMm)-28.5)<.1 &&
            Math.Abs(antes.InicioMm.Y-antes.FimMm.Y)<.01 && Math.Abs(antes.FimMm.Y-(-365.083))<1;
    }).Take(1));
    Assert.Null(PlanejadorSanitario.ConferirTomadas(reta.Trechos));  // TomadaDeVentilacao.cs:27
}
```

  Mais um `[Fact]`, `Urbita39RetaVemAntesDoVNaImplantacaoAtual`:
  - chama `GeradorImplantacoes.Gerar(pecas, new ContextoImplantacao{Destinos=new[]{Destino39()}})`;
  - afirma que a 1ª opção cujo nome começa por `"Implantação atual"` é a reta: o último trecho tem 28,5 mm.

- [ ] **Step 2: Rodar e ver falhar.** `--filter FullyQualifiedName~Urbita39`. Esperado: FAIL, sem alternativa reta.

- [ ] **Step 3: Implementar.** Em `Lados()`, tirar a condição `alternativas.Count==0` das linhas 145 e 148.
  A junção antecipada, a compacta e o tê depois do joelho passam a rodar sempre que
  `caixaNoPar!=null && alvos.Count==1`. Manter a ordem de `yield`. Confirmar que o `recusas.RemoveAll` da linha 257
  e o `if(tentativa.Antecipar) continue;` seguem corretos com alternativas já presentes.

- [ ] **Step 4: Rodar a suíte Core.** Esperado: verde. Os testes que fixavam o número de alternativas ou a 1ª opção e
  mudarem: ajustar só com a justificativa no commit, opção a opção.

- [ ] **Step 5: Commit.**
  `fix(one-click): tentativas compactas e tê após o joelho competem com as demais`

### Task 3: Bacia ventilada pelo tê da caixa

**Files:**
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/AlternativaSanitaria.cs` (`TrechoSanitario`)
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/RotaDaCaixaSanitaria.cs:380-490` (`Tracar`: variante sem
  `tomadaB`)
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/JuncaoAntecipadaSanitaria.cs:18-22`
  (`MinimoDoTeAteJuncao` com a ventilação DN 50)
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/TomadaDeVentilacao.cs:27-38` (`ConferirTomadas`)
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/PlanejadorSanitario.cs:169-214, 258-266`
  (chave e nome da reserva)
- Test: `tests/TrichesMEP.Hidro.Core.Tests/ModelagemHidrossanitaria/DestinosSanitariosTests.cs`

**Interfaces:**
- Consumes: Tasks 1 e 2.
- Produces:
  - `public int? VentilaPecaId { get; internal set; }` em `TrechoSanitario`: no 1º trecho de ventilação da caixa,
    o id da bacia que ele ventila;
  - `ConferirTomadas` passa a conferir também as bacias ventiladas por outra peça.

- [ ] **Step 1: Escrever os testes que falham.**

```csharp
[Fact]
public void Urbita39MostraABaciaVentiladaPelaCaixaAoLadoDaComTe()
{
    var ops = PlanejadorSanitario.Gerar(new[]{Bacia39(),Caixa39()}, new[]{Destino39()});
    var semTe = ops.Where(o=>o.Nome.Contains("bacia ventilada pela caixa")).ToArray();
    Assert.NotEmpty(semTe);
    Assert.Contains(ops, o=>!o.Nome.Contains("bacia ventilada pela caixa"));
    foreach (var o in semTe)
    {
        Assert.DoesNotContain(o.Trechos, t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==14207648);
        var ar = o.Trechos.First(t=>t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==14122226);
        Assert.Equal(14207648, ar.VentilaPecaId);
        Assert.Equal(50, ar.DnMm, 3);
        Assert.Null(PlanejadorSanitario.ConferirTomadas(o.Trechos));
        Assert.DoesNotContain(" · ", o.Nome);
    }
}
```

  Mais dois `[Fact]`:
  - `BaciaLongeNaoVentilaPelaCaixa`: o #39 com a bacia deslocada 2.500 mm em +x (e o destino junto, para manter a
    rota). Afirma que nenhuma opção contém `"bacia ventilada pela caixa"`.
  - `BaciaVentiladaPelaCaixaAcimaDe17UhcUsaDn75`: o #39 com `UhcInformada` da caixa em 12. Afirma
    `ar.DnMm == 75` nas opções sem tê, ou nenhuma opção sem tê.

- [ ] **Step 2: Rodar e ver falhar.** `--filter "FullyQualifiedName~VentiladaPelaCaixa|FullyQualifiedName~BaciaLonge"`.

- [ ] **Step 3: Implementar.**
  - `Tracar`, só com `eixoDaJuncao.HasValue`:
    - para cada `pe` e cada `planta`, além da perna com `tomadaB`, gerar a perna sem ela. Nessa perna, sem a reserva de
      1,4 DN e sem `Ventilar(tomadaB,…)`, `trechos` liga direto `inicio` → `planta[1]`;
    - a caixa usa `Ventilar(tomadaC, …, dn: cargaBacia+cargaCaixa<=17 ? 50 : 75, …)`, e o 1º trecho de ventilação
      recebe `VentilaPecaId = bacia.Id`;
    - o mínimo do tê à junção usa a ventilação desse DN.
  - `MinimoDoTeAteJuncao(int dn, int dnVentilacao)`: com ventilação DN 40, os valores de hoje. Com DN 50 ou 75,
    `shortcut: 140 mm no DN 50 e 165 mm no DN 75, sem medida do tê com ventilação DN 50/75; medir no Revit no Task 6`.
  - `ConferirTomadas`: para cada trecho de ventilação com `VentilaPecaId`, a bacia não pode ter tomada própria. Exige:
    - percurso `AoLongoDoRamal(bacia até o fim do ramal dela)` + (comprimento do ramal da caixa − `AoLongoDoRamal(caixa,
      tomada)`) entre 200 e 2.400 mm;
    - DN da ventilação ≥ 50 (≥ 75 com mais de 17 UHC);
    - só uma bacia na rede.

    Se falhar, a mensagem segue o padrão de `ConferirTomada`, com `Peça {id}: …`.
  - `PlanejadorSanitario.Avaliar` (antecipada): a chave de `reservas`/`custosReservas` passa a
    `(bool CaixaEmLinha, int Reserva, bool BaciaPelaCaixa)`, com `BaciaPelaCaixa` = nenhum trecho de ventilação com
    `PecaId == caixaNoPar`'s bacia. A linha 260 compara só reservas da mesma `BaciaPelaCaixa`. O nome soma
    `", bacia ventilada pela caixa"` antes do `")"`.

- [ ] **Step 4: Rodar a suíte Core.** Esperado: verde. A opção nova nos testes que contam alternativas: ajustar com
  a justificativa.

- [ ] **Step 5: Commit.** `feat(one-click): bacia ventilada pelo tê DN 50 da caixa como opção`

### Task 4: Add-in — junção marcada pelo exemplar e uma só tomada

**Files:**
- Modify: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/JuncaoTemporaria.cs:20-52` (`Tentativas`)
- Read/Modify se preciso: `SaidasDeVentilacaoDaPrevia.cs`, `MontadorVentilacaoRamal.cs`, `SaidasDaAlca.cs` (Core),
  `EncaminhamentoVentilacao.cs` (Core)
- Test: `tests/TrichesMEP.Hidro.Core.Tests` (alça com uma tomada), `tests/TrichesMEP.Hidro.Tests` (se houver teste
  sem Revit do que mudar)

**Interfaces:**
- Consumes: `PortaConexaoSanitaria.EntradaLateralPelaPeca` (Task 1), `TrechoSanitario.VentilaPecaId` (Task 3).

- [ ] **Step 1:** Em `Tentativas`, se `no.Portas.Any(p=>p.EntradaLateralPelaPeca)`, a 1ª tentativa é
  `new TentativaJuncao{UsarExemplar=true}`, antes da `-1`. O exemplar usa a `Direcao` sem giro da porta.
- [ ] **Step 2:** Ler `SaidasDaAlca`, `EncaminhamentoVentilacao`, `SaidasDeVentilacaoDaPrevia` e
  `MontadorVentilacaoRamal` atrás de qualquer suposição de duas tomadas (bacia + caixa) num par caixa + bacia.
  - Se houver, corrigir para N tomadas.
  - Teste no Core: `SaidasDaAlca` (ou o ponto de entrada público equivalente) com a rede sem tê do #39 gera a alça só
    da caixa, sem exceção.
  - A altura mínima da espera (VENT-L03): conferir se usa o NT da bacia quando `VentilaPecaId` aponta para ela. Se
    não usar, registrar como pendência no relatório e não implementar aqui.
- [ ] **Step 3:** `dotnet build TrichesMEP.Hidro.sln -c Release`. Rodar as suítes do add-in com o executor do Codex,
  como em `ensaios-ocm-como-rodar`. Esperado: verde, menos os 30 `PecasSanitariasTests` já conhecidos no `dotnet test`.
- [ ] **Step 4: Commit.**
  `fix(one-click): junção da porta lateral pelo exemplar e alça com uma tomada`

### Task 5: Regressão sem Revit, tempo e relatório

**Files:**
- Create: `.local/regressao/` neste worktree (ignorado). Cópia de
  `..\TrichesMEP-Hidro-one-click\.local\ensaios-revit\regressao-core.ps1` com `$wt` apontando para este worktree.
- Create: `docs/superpowers/plans/2026-12-18-rota-original-urbita39-regressao.md` (relatório)

- [ ] **Step 1:** Rodar as suítes completas: Core, Loader, add-in e `node --test "tests/ui/*.test.mjs"`.
- [ ] **Step 2:** Rodar a cópia do `regressao-core.ps1 -Novo rota-original -Base main-c30581c`, com `chcp 65001`.
  Rodar também `congelar.sh rota-original` em `executivos-core-7100\ultimo-trecho` (copiado) e
  `analisar.py main-c30581c rota-original`.
- [ ] **Step 3:** Tempo: medir `GeradorImplantacoes.Gerar` nos 69 executivos, na main e neste branch (Stopwatch num
  `Comparar.cs` copiado). Se a mediana passar de 1,5×, limitar o Task 2 a `destino.RecuoCurva45Mm.HasValue` e
  repetir os Steps 1 e 2.
- [ ] **Step 4:** Relatório com:
  - casos que perderam rota;
  - casos cuja 1ª opção piorou pela ordem (déficit, redução, drenagem, custo);
  - casos que ganharam "bacia ventilada pela caixa";
  - tempos.

  Havendo piora, limitar como no Step 3. Persistindo, parar e levar ao usuário.
- [ ] **Step 5: Commit** do relatório. `docs(one-click): regressão da montagem original`

### Task 6: Ensaio no Revit (com autorização a cada envio)

- [ ] **Step 1:** Compilar o add-in com versão própria (`-p:AssemblyVersion=1.0.1.<nn>`). Montar a bancada em
  `.local\ensaio-revit` deste worktree, com uma cópia nova de `Urbita-base` e o #39 sem a cadeia original.
- [ ] **Step 2: Pedir autorização ao usuário**, descrevendo a sonda, os modelos abertos e as pastas escritas. Só então
  enviar à Ponte.
- [ ] **Step 3:** Conferir no recibo:
  - a opção reta e a sem tê aparecem e montam;
  - `ConferirDeclividade` passa;
  - o joelho fica a 28,5 mm;
  - medir o tê de ventilação DN 50×50 (centro a cada porta do ramal) para trocar o `shortcut:` do Task 3.
- [ ] **Step 4:** Se o Revit recusar a boca lateral, parar e levar ao usuário a abordagem C do design.
- [ ] **Step 5:** Commit da troca do `shortcut:` pela medida, se houver, e do recibo resumido no relatório.
