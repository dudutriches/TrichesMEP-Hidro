# Menu Ventilação e Conectar Prumada — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** o botão grande Ventilar Ramal vira a lista "Ventilação", com o Ventilar Ramal de hoje e o novo Conectar Prumada.
Com dois cliques, no tubo de ventilação e na prumada, o Conectar Prumada monta:
- o L subindo a 1%;
- a subida ao lado da prumada;
- o joelho de 45° e a junção na altura pedida, ou a ligação numa espera livre que já esteja na prumada.

**Architecture:**
- A geometria e as decisões ficam em duas classes puras do Core, com testes:
  - `TracadoAtePrumada`: as formas de L, o aclive e o pé da subida;
  - `LigacaoNaPrumada`: piso, altura, espera, lado livre e leitura da altura digitada.
- No add-in, `LeituraPrumadaVentilacao` lê a prumada do modelo.
- `MontadorConexaoPrumada` mede as peças numa subtransação, escolhe a rota no Core e monta tudo num grupo de transações, no molde de `FluxoJuncaoOrtogonal.MontarDivisao`. O grupo é desfeito por inteiro em qualquer falha.
- O topo reaproveita o caminho da Junção Ortogonal 45, agora com a subida para baixo:
  - `MontadorRamal.PrincipalDividida` corta a prumada;
  - `EncaixeDiretoDaInspecao` encaixa a junção e o joelho.
- O comando `ConectarPrumada` usa o laço de cliques do Ventilar Ramal.
  - Cada ligação fica num `TransactionGroup` aberto até o próximo clique ou o Esc.
  - O Enter desfaz o grupo e monta o outro L.
- Na faixa, a lista `Ventilacao` substitui o botão `VentilarRamal`, no molde de Criar Junções.

**Tech Stack:**
- C# (net48, Revit 2023 API), xUnit e PowerShell.
- Compilar e testar com o SDK em `%LOCALAPPDATA%\Microsoft\dotnet`.

**Spec:** `docs/superpowers/specs/2026-12-16-ventilacao-conectar-prumada-design.md`

## Global Constraints

- **Aclive:** todo trecho horizontal novo sobe **1%** em direção à prumada, a partir da cota da ponta.
  - O tubo clicado só é esticado se já subir **≥ 1%** em direção à ponta.
  - Se ele subir de 0 a 1%, o 1º trecho é tubo novo a 1%, ligado por luva. A quebra fica em no máximo 0,573°, abaixo dos 0,81° de `TracadoRamal.LimiteDeAlinhamentoGraus`.
  - Se a ponta livre estiver abaixo da outra ponta, o plugin recusa.
- **Joelhos:**
  - topo: **45°**, com tolerância de 1,2° (`PlanoInspecao.ToleranciaAngularGraus`);
  - pé: **89,43°** (90° − atan 0,01), com tolerância de 0,5°;
  - viradas em planta: **90°**, com tolerância de 0,5°.
- **Junção:**
  - Y de 45° das preferências de roteamento do tipo da prumada, com o braço para baixo e para fora;
  - **nunca** com redução ou bucha no braço;
  - ventilação DN 40 sem Y no par ×40: recusa, citando a VENT-L01 (Ø50).
- **Altura:**
  - padrão de **1,20 m**; aceita de **0,30 a 3,00 m**, com vírgula ou ponto;
  - é medida do piso até o centro da junção;
  - vale até o Esc e volta a 1,20 m a cada uso do comando.
- **Espaçamento na prumada:**
  - o centro da junção fica a **≥ 3 DN** do centro de qualquer peça da prumada (DN da prumada);
  - e a **≥ 2 DN** de cada ponta da prumada;
  - o limite de cima é o menor entre o topo da prumada e o pavimento seguinte, menos 2 DN;
  - a altura só sobe, e o plugin diz qual usou.
- **Piso:**
  - é o nível de referência do tubo clicado;
  - se a ponta estiver na altura pedida ou acima, vale o pavimento mais próximo acima da ponta;
  - só entram níveis com `LEVEL_IS_BUILDING_STORY`; se nenhum tiver a marca, entram todos;
  - as cotas vêm de `Level.ProjectElevation`.
- **Tubos novos:** têm o tipo, o sistema, o DN e o nível de referência do tubo clicado. Prumada de outro sistema de ventilação liga mesmo assim, sem a conferência de "sistema mantido" na prumada.
- **Modelo intacto:** recusa, erro ou troca de L deixam o modelo como estava:
  - prumada inteira;
  - nenhuma peça solta;
  - preferências de roteamento na ordem original.
- **Vistas:** `ViewPlan`, ou `View3D` com `!IsPerspective`.
- **Textos para o usuário:** em português do Brasil, no tom dos avisos de `Comandos/VentilarRamal.cs`.
- **Linha de base de 16/12:** Core 1061, Loader 114 e add-in 125 testes, todos passando. Toda tarefa termina com as três suítes passando.
- **Sondas:** cada envio pela Ponte só roda depois da autorização do usuário, pedida a cada vez.
- **Terceiros:** não descompilar nem ler IL de plugins de terceiros.

## Review Focus

1. **Prumada que não passa pela altura pedida** (começa acima dela ou termina abaixo):
   - a junção sobe até 2 DN acima da base, ou o plugin recusa;
   - a prumada nunca é cortada fora do tubo;
   - testes na Task 2: `SobeAteABaseDaPrumada` e `RecusaQuandoAPrumadaTerminaAbaixo`.
2. **Ponta livre mais baixa que a outra ponta:**
   - o plugin recusa antes de criar qualquer peça;
   - teste na Task 1: `PontaDescendoEhRecusada`.
3. **Luva ou redução na prumada perto da altura:**
   - a junção sobe para 3 DN acima da peça, e o corte nunca cai dentro dela;
   - teste na Task 2: `PecaLogoAcimaEmpurraParaCimaDela`; caso `luva-perto` da sonda na Task 5.
4. **Modelo sem nível marcado como pavimento:**
   - todos os níveis entram;
   - teste na Task 2: `SemPavimentoMarcadoUsaTodosOsNiveis`.
5. **Esc entre o 1º e o 2º clique, depois de uma ligação montada:**
   - a ligação anterior fica inteira;
   - conferência interativa na Task 8.

---

### Task 1: Traçado até a prumada (Core)

**Files:**
- Create: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/TracadoAtePrumada.cs`
- Test: `tests/TrichesMEP.Hidro.Core.Tests/ModelagemHidrossanitaria/TracadoAtePrumadaTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum FormaRota { SegueEVira, ViraESegue, Reto }

  public sealed class RotaAtePrumada
  {
      public FormaRota Forma { get; }
      public Ponto Lado { get; }                      // horizontal unitário, do eixo da prumada ao pé da subida
      public IReadOnlyList<Ponto> VerticesMm { get; } // [0] = ponta, depois os cantos, por último o pé; Z com o aclive
      public Ponto PeMm { get; }                      // o último vértice
      public bool EsticaOTubo { get; }                // 1º trecho = tubo clicado, esticado na própria direção
      public bool ComLuva { get; }                    // 1º trecho = tubo novo a 1%, ligado ao clicado por luva
  }

  public static class TracadoAtePrumada
  {
      public const double AclivePercentual = 1;
      // shortcut: 3 DN entre vértices; medir nas peças se o ensaio recusar um L que cabe.
      public static double MinimoEntreJoelhosMm(double dnVentMm) => 3 * dnVentMm;
      public static IReadOnlyList<RotaAtePrumada> Rotas(Ponto pontaMm, Ponto direcaoTubo, Ponto eixoMm,
          double recuoMm, double dnPrumadaMm, double dnVentMm);
      public static IReadOnlyList<RotaAtePrumada> RotasAteOPe(Ponto pontaMm, Ponto direcaoTubo, Ponto eixoMm,
          Ponto peMm, double dnPrumadaMm, double dnVentMm);
  }
  ```
  - `direcaoTubo` vai da ponta presa para a ponta livre e não precisa ser unitária.
  - `eixoMm` só usa X e Y.
  - `recuoMm` é a distância horizontal d do eixo da prumada ao eixo da subida, medida nas peças.
  - `RotasAteOPe` serve à espera: o pé é dado, e o Z dele é ignorado.

Notação, em planta:
- P é a ponta e C é o eixo da prumada;
- u é a horizontal de `direcaoTubo`, normalizada, e v = Z × u aponta para a esquerda;
- a = (C − P)·u e b = (C − P)·v;
- s = `direcaoTubo.Z` / |horizontal| é a inclinação do tubo.

- [ ] **Step 1: Escrever os testes que falham**

  Todos os testes usam d = 81, prumada DN 100 e ventilação DN 50 (mínimo de 150), com tolerância de 1e-6. Salvo indicação, a ponta é P = (0,0,0) e a direção é (1,0,0.01).
  - `SegueEViraEsticaOTuboEViraParaAPrumada`: `Rotas(P, (1,0,0.01), C(1000,500), 81, 100, 50)[0]`.
    - Forma `SegueEVira`; `EsticaOTubo` vale true e `ComLuva`, false.
    - Vértices (0,0,0), (1000,0,10) e (1000,419,14.19); Lado (0,−1,0).
  - `ViraESegueViraNaPontaEAlinhaComAPrumada`: o mesmo caso, item `[1]`.
    - Forma `ViraESegue`; `EsticaOTubo` e `ComLuva` valem false.
    - Vértices (0,0,0), (0,500,5) e (919,500,14.19); Lado (−1,0,0).
  - `RetoQuandoODesvioCabeNoRecuo`: C(1000,30) dá uma só rota, `Reto`.
    - O pé é (x, 0, 0.01·x), com x = 1000 − √5661 ≈ 924,7604.
    - O lado é ((x − 1000)/81, −30/81, 0).
  - `TuboNiveladoGanhaLuvaE1PorCento`: com direção (1,0,0), a rota `SegueEVira` tem `ComLuva` true, `EsticaOTubo` false e o 2º vértice com Z = 10.
  - `TuboMaisInclinadoQue1PorCentoMantemAPropriaInclinacao`: com direção (1,0,0.02), o 2º vértice da `SegueEVira` tem Z = 20 e o pé, Z = 24,19.
  - `PrumadaAtrasDaPontaFazU`: C(−600,400) dá só a `ViraESegue`.
    - Vértices (0,0,0), (0,400,4) e (−519,400,9.19); Lado (1,0,0).
  - `DesvioCurtoDeixaSoOViraESegue`: C(1000,200) dá só a `ViraESegue`.
  - `NadaCabeDevolveListaVazia`: C(1000,100) dá a lista vazia.
  - `PontaDescendoEhRecusada`: direção (1,0,−0.01) lança `ArgumentException`, com mensagem que contém "desceria".
  - `TuboVerticalEhRecusado`: direção (0,0,1) lança `ArgumentException`.
  - `RotasAteOPeDescartaOLQuePassaPelaPrumada`: `RotasAteOPe(P, (1,0,0.01), C(1000,500), pé (1081,500,0), 100, 50)`.
    - Dá só a `SegueEVira`, com vértices (0,0,0), (1081,0,10.81) e (1081,500,15.81), e Lado (1,0,0).
    - A `ViraESegue` passaria pelo eixo e é descartada.
  - Regras gerais, em todo teste com rota: cada trecho depois do 1º tem ΔZ / comprimento horizontal = 0,01 e é paralelo a u ou a v.

- [ ] **Step 2: Rodar e ver falhar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release`
  Expected: erro de compilação, porque `TracadoAtePrumada` não existe.

- [ ] **Step 3: Implementar `TracadoAtePrumada`**

  - **Recusas**, com `ArgumentException` e texto para o usuário:
    - horizontal de `direcaoTubo` < 1e-6: "O tubo de ventilação está na vertical: clique no trecho horizontal.";
    - Z normalizado < −1e-9: "A ponta livre está abaixo da outra ponta: a ventilação desceria até a prumada.".
  - **`Rotas`:**
    - com |b| ≤ d e a > 0, só o Reto, com o pé em F = P + (a − √(d² − b²))·u;
    - nos outros casos, primeiro a `SegueEVira`, com o canto em P + a·u e o pé em C − sgn(b)·d·v;
    - e depois a `ViraESegue`, com o canto em P + b·v e o pé em C − sgn(a)·d·u.
  - **`RotasAteOPe`**, com o pé F dado:
    - só o Reto, se |(F − P)·v| ≤ 0,5 e (F − P)·u > 0. O trecho vai de P exatamente até F;
    - nos outros casos, a `SegueEVira`, com o canto em P + ((F − P)·u)·u, e a `ViraESegue`, com o canto em P + ((F − P)·v)·v;
    - valem os mesmos descartes de `Rotas`.
  - **Lado:** (F − C), em planta, normalizado.
  - **Aclive:**
    - o 1º trecho ao longo de u (Reto e `SegueEVira`) sobe s·comprimento quando s ≥ 0,01 − 1e-9, e aí `EsticaOTubo` vale true;
    - se não, ele sobe 0,01·comprimento e `ComLuva` vale true;
    - os demais trechos sobem 0,01·comprimento.
  - **Descartes:** uma rota é descartada quando:
    - o 1º trecho da `SegueEVira` não vai para a frente ((canto − P)·u ≤ 0);
    - um trecho é menor que `MinimoEntreJoelhosMm`. A exceção é o 1º trecho esticado, que só precisa de comprimento > 0;
    - algum trecho passa a menos de (dnPrumada + dnVent)/2 do eixo, medido em planta como distância de ponto a segmento.

- [ ] **Step 4: Rodar e ver passar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release; dotnet test tests/TrichesMEP.Hidro.Core.Tests -c Release --no-build --filter FullyQualifiedName~TracadoAtePrumadaTests`
  Expected: `Aprovado!`, com 0 falhas. Rodado sem o filtro, o Core inteiro também passa.

- [ ] **Step 5: Commit**

  `git add` dos dois arquivos; `git commit -m "feat(ventilacao): traçado em L da ponta até a prumada, a 1%"`

---

### Task 2: Decisões na prumada (Core)

**Files:**
- Create: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/LigacaoNaPrumada.cs`
- Test: `tests/TrichesMEP.Hidro.Core.Tests/ModelagemHidrossanitaria/LigacaoNaPrumadaTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class PecaNaPrumada
  {
      public PecaNaPrumada(int elementoId, double zMm, Ponto? boca, bool bocaLivre, double dnBocaMm, int conectorId);
      public int ElementoId { get; }
      public double ZMm { get; }       // centro da peça no eixo da prumada
      public Ponto? Boca { get; }      // direção unitária da boca lateral; null = sem boca lateral (luva, redução, peça da ponta)
      public bool BocaLivre { get; }
      public double DnBocaMm { get; }
      public int ConectorId { get; }   // conector da boca lateral; −1 sem boca
  }

  public static class LigacaoNaPrumada
  {
      public const double AlturaPadraoMm = 1200, AlturaMinimaMm = 300, AlturaMaximaMm = 3000;
      public static bool LerAltura(string texto, out double alturaMm);   // metros na tela, mm no retorno
      public static bool Piso(double zReferenciaMm, IReadOnlyCollection<double> niveisMm, IReadOnlyCollection<double> pavimentosMm,
          double zPontaMm, double alturaMm, out double pisoMm, out double? seguinteMm);
      public static double? Altura(double zPedidoMm, double? zSeguinteMm, double zBaseMm, double zTopoMm, double dnPrumadaMm,
          IEnumerable<PecaNaPrumada> pecas);
      public static bool ServeDeEspera(PecaNaPrumada peca, double dnVentMm);
      public static PecaNaPrumada Espera(IEnumerable<PecaNaPrumada> pecas, double zPedidoMm, double? zSeguinteMm,
          double zTopoMm, double dnPrumadaMm, double dnVentMm);
      public static bool LadoLivre(Ponto lado, IEnumerable<PecaNaPrumada> pecas, double zPisoMm, double? zSeguinteMm);
      public static string Aviso(IEnumerable<PecaNaPrumada> pecas, double zPisoMm, double zPedidoMm, double? zSeguinteMm,
          double dnVentMm, PecaNaPrumada usada);
  }
  ```

- [ ] **Step 1: Escrever os testes que falham**

  Valores em mm. A prumada tem DN 100, a ventilação DN 50, e a boca a 45° para baixo é B = (0.70711, 0, −0.70711).
  - **Altura digitada:**
    - `LeAlturaComVirgulaOuPonto`: "1,20" → 1200; "1.5" → 1500; " 0,30 " → 300; "3" → 3000.
    - `RecusaAlturaForaDaFaixaOuInvalida`: "0,29", "3,01", "", "abc" e "1,2,0" devolvem false.
  - **Piso:**
    - `PisoEhONivelDoTubo`: `Piso(0, [0,3000,6000], [0,3000,6000], −600, 1200)` → piso 0 e seguinte 3000.
    - `PontaAcimaDaAlturaUsaOPavimentoDeCima`: `Piso(0, [0,3000,6000], [0,3000,6000], 2700, 1200)` → piso 3000 e seguinte 6000.
    - `SoPavimentosMarcadosContam`: `Piso(0, [0,2800,3000,6000], [0,3000,6000], 2700, 1200)` → piso 3000.
    - `SemPavimentoMarcadoUsaTodosOsNiveis`: `Piso(0, [0,2800,6000], [], 2700, 1200)` → piso 2800 e seguinte 6000.
    - `SemPavimentoAcimaDaPontaRecusa`: `Piso(0, [0], [0], 2700, 1200)` → false.
  - **Altura:** em todos os casos, `Altura(1200, 3000, −500, 5000, 100, peças)`, com estas peças:
    - `SemPecasFicaNaAlturaPedida`: nenhuma → 1200;
    - `SobeTresDnAcimaDeUmaPecaAbaixo`: uma a 1100 → 1400;
    - `PecaLogoAcimaEmpurraParaCimaDela`: uma a 1300 → 1600;
    - `DuasPecasEncadeadas`: uma a 1100 e outra a 1500 → 1800.
  - **Altura, limites:**
    - `NuncaDesce`: peça a 1300 e seguinte em 1700 → null;
    - `SobeAteABaseDaPrumada`: base em 1500 → 1700;
    - `RecusaQuandoAPrumadaTerminaAbaixo`: topo em 1100 → null.
  - **Espera:** salvo indicação, `Espera(peças, 1200, 3000, 5000, 100, 50)`.
    - `EsperaMaisBaixaAcimaDaAlturaVale`: bocas B livres, DN 50, a 1400 e a 1800 → vale a de 1400.
    - `EsperaAbaixoDaAlturaNaoVale`: boca B livre a 900 → null.
    - `EsperaAcimaDoLimiteNaoVale`: boca B livre a 2900, com seguinte em 3000 → null.
    - `NaoServemDeEspera`: `ServeDeEspera` dá false para:
      - boca (1,0,0), um tê;
      - boca (0.70711,0,0.70711), braço para cima;
      - DN 75;
      - boca B ocupada.
  - **Lado livre:** salvo indicação, `LadoLivre(lado, peças, 0, 3000)`.
    - `LadoOcupadoPorOutraLigacaoDoPavimento`: peça a 1300 com boca (0,−0.70711,−0.70711) ocupada:
      - lado (0,−1,0) → false;
      - lados (−1,0,0) e (0,1,0) → true.
    - `PecaDeOutroPavimentoNaoOcupa`: a mesma peça a 4000, com seguinte em 3000 → true.
  - **Aviso:** em todos os casos, `Aviso(peças, 0, 1200, 3000, 50, null)`.
    - `AvisaEsperaAbaixoComACota`: boca B livre a 900 → o texto contém "0,90 m".
    - `AvisaBocaLivreQueNaoServe`: tê livre a 1600 → o texto contém "1,60 m".
    - `SemNadaLivreNaoAvisa`: → null.

- [ ] **Step 2: Rodar e ver falhar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release`
  Expected: erro de compilação, porque `LigacaoNaPrumada` não existe.

- [ ] **Step 3: Implementar `LigacaoNaPrumada`**

  - **`LerAltura`:** troca a vírgula por ponto e lê com `CultureInfo.InvariantCulture`. Aceita de 0,30 a 3,00 m, inclusive.
  - **`Piso`:**
    - usa os pavimentos; se a lista vier vazia, usa os níveis;
    - piso = zReferencia;
    - se a ponta estiver em piso + altura − 1e-6 ou acima, piso = o menor nível acima da ponta;
    - seguinte = o menor nível acima de piso + 1, ou null.
  - **`Altura`:**
    - limite de baixo: lo = máx(pedido, base + 2 DN);
    - limite de cima: hi = mín(topo, seguinte ?? ∞) − 2 DN;
    - candidatos: lo e cada z de peça + 3 DN maior que lo;
    - devolve o menor candidato ≤ hi que fica a ≥ 3 DN − 1e-6 de todas as peças, ou null.
  - **`ServeDeEspera`:** vale quando:
    - há boca e ela está livre;
    - o DN da boca difere em até 0,5 do DN da ventilação;
    - o ângulo entre a boca e (0,0,−1) é 45° ± `PlanoInspecao.ToleranciaAngularGraus`.
  - **`Espera`:** a peça mais baixa que serve, com Z entre pedido − 0,5 e o mesmo hi de `Altura`.
  - **`LadoLivre`:** dá false se houver peça no pavimento (Z em [piso, seguinte)) com boca, livre ou não, tal que:
    - a horizontal da boca tem módulo ≥ 0,1;
    - e forma menos de 90° com `lado`.
  - **`Aviso`:** junta as frases abaixo, separadas por espaço, com a altura acima do piso em metros e vírgula ("0,90"). Só contam as peças do pavimento, menos a `usada`. Sem frase, devolve null.
    - Espera que serve, abaixo do pedido: "Há uma espera livre na prumada a {h} m, abaixo da altura pedida. Para usá-la, informe {h} m."
    - Boca livre que não serve: "A prumada tem boca livre que não serve de espera (tê, braço para cima ou outro DN) a {h1} m e {h2} m."

- [ ] **Step 4: Rodar e ver passar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release; dotnet test tests/TrichesMEP.Hidro.Core.Tests -c Release --no-build --filter FullyQualifiedName~LigacaoNaPrumadaTests`
  Expected: `Aprovado!`, com 0 falhas. O Core inteiro também passa.

- [ ] **Step 5: Commit**

  `git add` dos dois arquivos; `git commit -m "feat(ventilacao): piso, altura, espera e lado livre na prumada"`

---

### Task 3: Encaixe direto sem redução e na espera (add-in)

**Files:**
- Modify: `src/TrichesMEP.Hidro/Revit/FerramentasMep/EncaixeDiretoDaInspecao.cs:58-106`

**Interfaces:**
- Produces:
  ```csharp
  internal static EncaixeDiretoDaInspecao Preparar(Pipe coluna, Pipe coletor, Pipe acesso, XYZ centro, XYZ vertice, XYZ subida,
      double anguloJoelho = 45, bool inverterLuva = false, bool ligacaoDireta = true, bool aceitarReducao = true);
  internal static EncaixeDiretoDaInspecao NaEspera(Pipe coluna, FamilyInstance juncao, Connector boca, XYZ subida, bool ligacaoDireta);
  ```
  - `coluna` é o tubo que dá o tipo e o DN ao joelho, como em `Preparar`.
  - Os chamadores de hoje (Criar Inspeção e Junção Ortogonal 45) não mudam: os valores padrão mantêm o caminho atual.
  - `Ligar`, `DeslocamentoBoca` e `PortaDoRamo` funcionam igual nos dois casos.

- [ ] **Step 1: Separar o joelho**

  A segunda metade de `Preparar`, de "O joelho nasce em dois tubos provisórios" até o `return`, vira `private static EncaixeDiretoDaInspecao ComJoelho(...)`. Ela recebe:
  - `Pipe coluna`, `FamilyInstance juncao`, `(ElementId Dono, int Porta) saida`;
  - `XYZ centro`, `XYZ vertice`, `XYZ braco`, `XYZ subida`, `double folga`;
  - `double anguloJoelho`, `bool inverterLuva`, `bool ligacaoDireta`.

  `Preparar` passa a chamar `ComJoelho` com `folga = FluxoInspecao.FolgaDeEnsaio(coletor)`, sem mudar o comportamento.
- [ ] **Step 2: `aceitarReducao`**

  Com `false`, se a saída do braço não for a própria junção, `Preparar` lança `InvalidOperationException("A junção das preferências de roteamento não tem braço no DN da ventilação: o encaixe exigiria redução.")`.
- [ ] **Step 3: `NaEspera`**

  - **Conferências:** `boca.Owner` é a junção, a boca está livre e o DN dela difere em até 0,5 mm do DN da `coluna`. Se alguma falhar, `NaEspera` lança `InvalidOperationException`.
  - **Joelho:** `folga = FluxoInspecao.FolgaDeEnsaio(coluna)`, `braco = boca.CoordinateSystem.BasisZ` e `vertice = boca.Origin + folga·braco`.
  - **Chamada:** `ComJoelho(coluna, juncao, (juncao.Id, boca.Id), boca.Origin, vertice, braco, subida, folga, 45, false, ligacaoDireta)`.
  - Com `centro = boca.Origin`, o topo da subida é `boca.Origin + DeslocamentoBoca(boca.Origin)`, a mesma conta do caminho com corte.
- [ ] **Step 4: Compilar e rodar as três suítes**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release; dotnet test TrichesMEP.Hidro.sln -c Release --no-build`
  Expected: 0 erros e as três suítes com `Aprovado!`. A regressão no Revit entra na sonda (Task 5) e no ensaio da Task 8.
- [ ] **Step 5: Commit**

  `git commit -am "refactor(juncao): encaixe direto numa espera existente e sem redução no braço"`

---

### Task 4: Leitura da prumada e montagem (add-in)

**Files:**
- Create: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/LeituraPrumadaVentilacao.cs`
- Create: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/MontadorConexaoPrumada.cs`
- Modify: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/MontadorVentilacaoRamal.cs:137`, só `EhDeVentilacao`, de `private` para `internal`

**Interfaces:**
- Consumes:
  - Task 1: `TracadoAtePrumada.Rotas`, `RotasAteOPe` e `MinimoEntreJoelhosMm`;
  - Task 2: `LigacaoNaPrumada.*` e `PecaNaPrumada`;
  - Task 3: `Preparar(..., aceitarReducao: false)` e `NaEspera`.
- Produces:
  ```csharp
  internal sealed class PrumadaLida
  {
      internal Ponto EixoMm;                // só X e Y
      internal double DnMm, ZBaseMm, ZTopoMm;
      internal List<PecaNaPrumada> Pecas;
      internal List<Pipe> Trechos;          // tubos verticais colineares, de baixo para cima
  }
  internal static class LeituraPrumadaVentilacao { internal static PrumadaLida Ler(Pipe trecho); }

  internal sealed class ConexaoMontada
  {
      internal int Forma, QuantasFormas;
      internal double AlturaMm;             // centro da junção acima do piso
      internal string Piso;                 // nome do nível usado como piso
      internal bool Subiu, NaEspera;
      internal string Aviso;                // LigacaoNaPrumada.Aviso, ou null
  }
  internal static class MontadorConexaoPrumada
  {
      internal static ConexaoMontada Montar(Document doc, Pipe tubo, XYZ clique, View vista, Pipe prumada,
          double alturaMm, int forma);
  }
  ```
  - `Montar` só lança `RecusaVentilacao`, a mesma classe do Ventilar Ramal, com o motivo.
  - Depois de uma recusa, o modelo fica como estava.

- [ ] **Step 1: Abrir `EhDeVentilacao`**

  Só a visibilidade muda. O Ventilar Ramal fica igual.

- [ ] **Step 2: Implementar `LeituraPrumadaVentilacao.Ler`**

  A leitura percorre a prumada em largura, como `PrumadaDeDescarga.Resolver` (linhas 105–129).
  - **Trechos:** são da prumada as peças com duas portas redondas axiais opostas, a menos de 1° da vertical.
  - **Eixo:** cada tubo é aceito com o eixo a até 0,5 mm, em XY, do eixo do tubo clicado.
  - **Peças:** cada `FamilyInstance` da cadeia vira `PecaNaPrumada`:
    - Z é a média das portas axiais;
    - cada porta redonda não axial gera uma peça, com a boca em `BasisZ` e o estado livre, o DN e o `ConectorId` dessa porta;
    - peça sem porta lateral entra com `Boca` null.
  - **Peças das pontas:** a peça ligada a uma ponta da prumada que não segue nela (um joelho, por exemplo) entra com Z no ponto de ligação e `Boca` null.
  - **Tomadas no corpo do tubo:** cada conector `Curve` ligado entra com Z na origem e `Boca` = `BasisZ`.

- [ ] **Step 3: Implementar `MontadorConexaoPrumada.Montar`**

  `Montar` segue `FluxoJuncaoOrtogonal.MontarDivisao` (linhas 136–193):
  - cada tentativa é um `TransactionGroup`, com a montagem numa `OperacoesMep.EmTransacao`;
  - as conferências vêm depois do commit, e então o grupo recebe `Assimilate`;
  - `MontadorRamal.TomadaPerdidaNoCorte` com `manterHospedeiro: false` reverte o grupo e tenta de novo com `true`;
  - qualquer `InvalidOperationException` ou `ArgumentException`, do Core ou do Revit, reverte o grupo e vira `RecusaVentilacao` com a mesma mensagem.

  A ordem dentro da tentativa:
  1. **Conferências de entrada:**
     - o tubo é reto, de ventilação (`EhDeVentilacao(MontadorRamal.Sistema(tubo))`), não vertical, não fixado, fora de grupo e com nível de referência;
     - a prumada é vertical (`PrumadaDeDescarga.Vertical`), de ventilação, não fixada e fora de grupo;
     - 45° está habilitado nas configurações de tubulação, como em `FluxoInspecao.Criar`.
  2. **Ponta:**
     - é o conector `End` livre do tubo;
     - se as duas pontas estiverem livres, vale a mais perto do clique. Em planta, a distância é medida em XY;
     - a direção do tubo vai da outra ponta até ela.
  3. **Prumada e piso:**
     - `lida = LeituraPrumadaVentilacao.Ler(prumada)`;
     - o DN da prumada não pode ser menor que o da ventilação − 0,5;
     - o piso sai de `LigacaoNaPrumada.Piso`, com os níveis do documento e os marcados com `LEVEL_IS_BUILDING_STORY`.
  4. **Espera:** `LigacaoNaPrumada.Espera(...)`.
     - As duas bocas axiais da junção da espera precisam estar ligadas direto a tubos da prumada. Eles são o coletor e o acesso das conferências.
     - Se não estiverem, o plugin recusa.
  5. **Medição**, numa `SubTransaction` desfeita, dentro da transação de montagem:
     - **Sem espera:** como `FluxoJuncaoOrtogonal.Medir` (linhas 204–221).
       - Criar dois tubos verticais provisórios no molde do trecho da prumada. Eles se encontram num centro' afastado 5·`FolgaDeEnsaio` na horizontal.
       - Chamar `Preparar(tubo, cima, baixo, centro', centro' + braço, −Z, aceitarReducao: false)`, com braço = (1,0,0)·cos 45° − Z·sen 45°.
       - O coletor é o tubo de cima e o acesso, o de baixo: a mesma ordem do corte no passo 9.
     - **Com espera:** `NaEspera(tubo, junção da espera, boca, −Z, true)`, com centro' = `boca.Origin`.
     - **Ligação direta:** é direta se `encaixe.Joelho` tiver o parâmetro de instância "Ligação em Conexão", Sim/Não e editável.
       - Se não tiver, medir de novo com `ligacaoDireta: false`. Entre as peças entra um tubo de 2 DN da ventilação.
       - shortcut: parâmetro só de tipo também cai no tubo entre peças; duplicar o tipo como o Ventilar Ramal se o ensaio pedir.
     - **Resultado da medição:**
       - topo' = centro' + `DeslocamentoBoca(centro')`, mais 2 DN·braço quando não há ligação direta;
       - d = distância horizontal de topo' a centro';
       - queda = centro'.Z − topo'.Z;
       - na espera, topo' já é o topo real da subida.
  6. **Rotas:**
     - sem espera: `TracadoAtePrumada.Rotas(...)`, só as que passam em `LigacaoNaPrumada.LadoLivre`;
     - com espera: `RotasAteOPe(...)` até o topo medido;
     - a rota usada é `rotas[forma % rotas.Count]`.
  7. **Altura** (sem espera):
     - z = `LigacaoNaPrumada.Altura(...)`;
     - o corte cai no item de `lida.Trechos` que contém z;
     - o topo da subida fica em centro + d·Lado − queda·Z.
  8. **Folga da subida:** o topo da subida precisa ficar pelo menos `MinimoEntreJoelhosMm` acima do pé. Se não ficar, o plugin recusa.
  9. **Junção:**
     - **Sem espera**, como em `MontarDivisao`:
       - `new MontadorRamal.PrincipalDividida(trecho, centro, centro + braço, 45, PlanoInspecao.ToleranciaAngularGraus)`, `new DocumentacaoDasTomadas(doc, divisao.Tomadas)` e `Dividir(manterHospedeiro)`;
       - o coletor é a metade de cima, a jusante do ar, como o coletor a jusante da Junção Ortogonal; o acesso é a de baixo;
       - a metade de cima é a que tem o meio acima do centro, como `primeiraAJusante` lá;
       - `Preparar(tubo, coletor, acesso, centro, centro + braço, −Z, 45, false, direto, aceitarReducao: false)` e `divisao.RegistrarJuncao(encaixe.Juncao)`;
       - o braço é Lado·cos 45° − Z·sen 45°.
     - **Com espera:** `NaEspera(tubo, junção da espera, boca, −Z, direto)`, sem corte.
  10. **Subida:**
      - `FluxoInspecao.Tubo(tubo, pé, topo)`;
      - `encaixe.Ligar(subida, 0, null, direto ? 0 : 2 DN da ventilação, em pés)`.
  11. **Horizontais**, conforme a rota:
      - `EsticaOTubo`: a curva do tubo vai até o 2º vértice;
      - `ComLuva`: tubo novo e `NewUnionFitting`;
      - `ViraESegue`: tubo novo e joelho na ponta;
      - depois, um tubo por trecho e `NewElbowFitting` em cada canto e no pé;
      - ainda na transação, `OperacoesMep.AplicarFaseDaVista` em cada peça nova, com as de `encaixe.Conferir` como lá.
  12. **Conferências depois do commit** (uma falha reverte o grupo):
      - prumada:
        - com corte, `documentos.Preservada(doc)` e `divisao.Conferir(encaixe.PortaDoRamo, conferirSistema: <mesmo sistema>)`;
        - na espera, trechos e peças iguais aos de antes;
      - `encaixe.Conferir(subida, coletor, acesso)`, que já confere o joelho de 45° com 1,2°;
      - o sistema do tubo clicado continua o dele ou passa ao da prumada, nunca a um terceiro, como em `FluxoJuncaoOrtogonal` (linhas 179–182);
      - joelho do pé com 89,43° ± 0,5° e joelhos dos cantos com 90° ± 0,5°, pelo `ConexoesDaPrevia.ConferirAnguloDoJoelho`;
      - subida a menos de 0,5° da vertical;
      - nenhuma porta livre nas peças novas;
      - as regras de junção do tipo da prumada (lista de `MEPPartId`) na mesma ordem de antes.
  13. **Retorno:** `ConexaoMontada`, com o número da forma, quantas cabem, a altura acima do piso, o nome do piso, `Subiu` (z > pedido + 0,5), `NaEspera` e `Aviso`.

  Textos das recusas:

  | Caso | Texto |
  |---|---|
  | tubo | "Clique num tubo reto de ventilação." / "O tubo de ventilação está fixado. Desafixe para ligar." / "O tubo de ventilação está dentro de um grupo." / "As duas pontas do tubo já estão ligadas: clique num tubo com ponta livre." |
  | prumada | "Clique numa prumada vertical de ventilação." / "A prumada está fixada. Desafixe para ligar." / "A prumada está dentro de um grupo." / "A prumada (DN {p}) é menor que a ventilação (DN {v})." |
  | piso e altura | "Não há pavimento acima da ponta para medir a altura." / "Não há altura livre na prumada entre {pedida} m e o limite de {limite} m acima de {piso}." / "A ponta está alta demais para ligar a {h} m: aumente a altura." |
  | rotas | "Nenhum L cabe entre a ponta e a prumada: afaste ou aproxime a ponta." / "Os lados da prumada que os L alcançam já têm outra ligação neste pavimento." / "Nenhum L chega à espera livre a {h} m sem passar pela prumada." / "A espera livre a {h} m não está entre dois tubos da prumada." |
  | junção | DN 40: "A prumada não tem junção Y de 45° para ventilação DN 40 nas preferências de roteamento. A VENT-L01 pede ventilação Ø50." Outros DN: "O tipo {tipo} da prumada não tem junção Y de 45° no par DN {p} × {v} nas preferências de roteamento." |
  | ajuste | "Habilite 45° nas configurações de tubulação do projeto." |

- [ ] **Step 4: Compilar e rodar as três suítes**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release; dotnet test TrichesMEP.Hidro.sln -c Release --no-build`
  Expected: 0 erros e as três suítes com `Aprovado!`. A prova da montagem é a sonda da Task 5.
- [ ] **Step 5: Commit**

  `git add` dos três arquivos; `git commit -m "feat(ventilacao): leitura da prumada e montagem do Conectar Prumada"`

---

### Task 5: Sonda no Revit (montador)

**Files:**
- Create: `tests/nativo/conectar-prumada/Sonda.cs`, `tests/nativo/conectar-prumada/rodar.ps1` e `tests/nativo/conectar-prumada/LEIA-ME.md`
- Create: `docs/testes/conectar-prumada-sonda-<aaaammdd>.md`
- Modify: `docs/HOMOLOGACAO.md`, com a linha R7 "Conectar Prumada" apontando para `tests/nativo/conectar-prumada`

**Interfaces:**
- Consumes: `MontadorConexaoPrumada.Montar` e `MontadorVentilacaoRamal.Montar`, chamados por reflexão como em `tests/nativo/ventilar-ramal/Sonda.cs`.

- [ ] **Step 1: Escrever a sonda**

  - **Executor e esqueleto:**
    - `rodar.ps1` é o de `tests/nativo/ventilar-ramal`, com os nomes trocados;
    - `Sonda.cs` (C# 5) segue o mesmo esqueleto: MVID, cópia de QA, um `TransactionGroup` por caso, `RollBack` e fechar sem salvar.
  - **Montagem de cada caso:**
    - a ponta vem de `MontadorVentilacaoRamal.Montar` num ramal de esgoto DN 100, ou é desenhada direto quando o caso pede;
    - a prumada é um tubo vertical DN 100, do mesmo tipo, no sistema de ventilação, de −0,5 m a +3 m do nível.
  - **Coordenadas:** u, v, a e b são as da Task 1, medidas a partir da ponta.
  - **Recibo, por caso:**
    - motivo ou `ConexaoMontada`;
    - variação da contagem de elementos;
    - trechos da prumada (quantidade, eixo, DN e tipo);
    - família, cota e lado da junção;
    - ângulos dos joelhos e prumo da subida;
    - sistemas antes e depois;
    - regras de junção iguais;
    - presença de "Ligação em Conexão" e de tubo entre as peças.

  | Caso | Montagem | Esperado |
  |---|---|---|
  | `l1-planta` | a = 1000, b = 500, forma 0, planta | `SegueEVira`; junção a 1,20 m; topo 45°; pé 89,43°; subida no prumo; prumada em dois trechos, no mesmo eixo e DN |
  | `l2-planta` | a = 1000, b = 500, forma 1 | `ViraESegue` |
  | `troca-de-l` | forma 0 → `RollBack` → forma 1 → `RollBack` → forma 0 | mesmas contagens de `l1-planta`; prumada inteira depois de cada `RollBack` |
  | `reto-3d` | a = 1000, b = 30, vista 3D ortográfica | `Reto`, a única forma |
  | `u-atras` | a = −600, b = 400 | `ViraESegue`, lado +u |
  | `segunda-mesma-prumada` | `l1-planta` mantido e outra ponta chegando pelo mesmo lado | junção a 1,50 m num lado livre, ou a recusa dos lados |
  | `luva-perto` | prumada com luva a 1,25 m | junção a 1,55 m |
  | `espera-serve` | montar `l1-planta` a 1,40 m e apagar o joelho, a subida e os horizontais: sobra a junção com o braço livre | `NaEspera`; nenhum corte novo |
  | `espera-abaixo` | braço livre a 0,90 m e pedido de 1,20 m | aviso com "0,90 m"; corte a 1,20 m |
  | `espera-sem-L` | b = 0 e espera voltada para +u | recusa "Nenhum L chega à espera" |
  | `outro-sistema` | prumada num segundo sistema de ventilação, duplicado | liga; sistemas antes e depois no recibo |
  | `recusas` | `prumada-dn40`, `ponta-descendo`, `nada-cabe` (b = 100), `dn40-sem-y40` e `ponta-alta` (ponta a +0,25 m, altura de 0,30 m) | o motivo da tabela da Task 4; contagem e prumada iguais às de antes |

- [ ] **Step 2: Compilar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release`
  Expected: 0 erros. `rodar.ps1` compila a sonda.
- [ ] **Step 3: Pedir a autorização do usuário**

  Dizer o modelo, a cópia de QA e que tudo é desfeito e fechado sem salvar. Esperar o sim.
- [ ] **Step 4: Rodar nos dois modelos**

  Run: `powershell -NoProfile -File tests\nativo\conectar-prumada\rodar.ps1 -PastaBuild <bin\Release\net48 do add-in> -Ponte <pasta da Ponte> -PastaQa <pasta de QA> -ModeloBase <modelo> -Fonte tests\nativo\conectar-prumada\Sonda.cs -Evidencia .local\ensaios-revit\conectar-prumada\<aaaammdd>-r<n>.json`
  Expected:
  - todos os casos dão o esperado e o recibo traz `restaurado=true`;
  - rodar na cópia do Urbitá, cujo joelho não tem "Ligação em Conexão", e num modelo com joelho que tenha o parâmetro;
  - se não houver esse modelo, registrar "não testado".
- [ ] **Step 5: Corrigir as divergências**

  - Causa geométrica: corrigir no Core, com um teste novo.
  - Causa no Revit: corrigir na Task 3 ou 4.
  - Cada novo envio pede autorização de novo.
- [ ] **Step 6: Registrar**

  `docs/testes/conectar-prumada-sonda-<aaaammdd>.md`, no formato de `ventilar-ramal-sonda-20261125.md`, e a linha R7 em `docs/HOMOLOGACAO.md`.
- [ ] **Step 7: Commit**

  `git add tests/nativo/conectar-prumada docs`, mais as correções; `git commit -m "test(ventilacao): sonda do Conectar Prumada no Revit"`

---

### Task 6: Comando e janela da altura

**Files:**
- Create: `src/TrichesMEP.Hidro/Comandos/ConectarPrumada.cs`
- Create: `src/TrichesMEP.Hidro/Janelas/JanelaAlturaJuncao.cs`

**Interfaces:**
- Consumes:
  - `MontadorConexaoPrumada.Montar`, `ConexaoMontada` e `RecusaVentilacao` (Task 4);
  - `LigacaoNaPrumada.LerAltura` e `AlturaPadraoMm` (Task 2).
- Produces:
  - `public sealed class ConectarPrumada : IExternalCommand`, em `TrichesMEP.Hidro.Comandos`, com `[Transaction(TransactionMode.Manual)]`;
  - `internal static bool JanelaAlturaJuncao.Escolher(IntPtr dono, out double alturaMm)`.

- [ ] **Step 1: Janela**

  É o molde de `JanelaInspecao`, com:
  - título "Conectar Prumada";
  - rótulo "Altura da junção (m)";
  - campo que abre em "1,20";
  - ajuda "Do piso acabado ao centro da junção. Vale até sair do comando.";
  - aviso "Informe uma altura entre 0,30 m e 3,00 m.";
  - botões Confirmar e Cancelar;
  - validação por `LigacaoNaPrumada.LerAltura`.
- [ ] **Step 2: Comando**

  É o molde de `Comandos/VentilarRamal.cs`: vista, `EnterNaSelecao`, `Tentar`, `Log` e a guarda da vista. A diferença é que cada ligação tem dois cliques.
  - **Vista e altura:**
    - fora de planta ou de 3D ortográfica: "Use o Conectar Prumada em planta ou em vista 3D ortográfica.";
    - depois, a janela da altura; Cancelar devolve `Result.Cancelled`.
  - **1º clique:**
    - filtro: tubo de ventilação não vertical;
    - instrução: "Clique no tubo de ventilação, perto da ponta livre. Enter troca o L da última ligação. Esc encerra.";
    - depois de uma ligação, a instrução ganha " Última: junção a {h} m de {piso}.", e mais " (subiu de {pedida} m)" se `Subiu`.
  - **2º clique:**
    - filtro: tubo vertical de ventilação;
    - instrução: "Clique na prumada de ventilação. Esc encerra.";
    - Enter neste clique só recomeça o 2º clique.
  - **Grupo:**
    - o 1º clique de uma ligação nova chama `Assimilate` no grupo anterior;
    - depois do 2º clique, abre `new TransactionGroup(doc, "Conectar prumada")` e chama `Montar(..., forma: 0)`;
    - recusa: `RollBack` no grupo, `Dialogos.Aviso` com o motivo, e a sessão segue no 1º clique;
    - `Aviso` diferente de null: `Dialogos.Aviso`.
  - **Enter no 1º clique** (ou Espaço, pelo `EnterNaSelecao`):
    - sem ligação: nada;
    - com `QuantasFormas < 2`: "Só um L cabe até esta prumada.";
    - nos outros casos: `RollBack`, grupo novo e `Montar(..., (Forma + 1) % QuantasFormas)`;
    - se a outra forma for recusada, remontar `Forma` no mesmo grupo e avisar com o motivo. Se nem ela montar, `RollBack` no grupo e a ligação é esquecida.
  - **Esc e falha:**
    - o Esc chama `Assimilate` no grupo aberto e devolve `Result.Succeeded`;
    - vista mudou: `Assimilate`, depois o aviso "A vista mudou. Abra o Conectar Prumada de novo na vista em que vai trabalhar.";
    - exceção não tratada: o grupo aberto recebe `RollBack`, e o resultado é `Log.Erro` com `Result.Failed`.
  - **Retomada:** guardar os `ElementId` do tubo e da prumada e o ponto do clique, para remontar depois do `RollBack`.
- [ ] **Step 3: Compilar e rodar as três suítes**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release; dotnet test TrichesMEP.Hidro.sln -c Release --no-build`
  Expected: 0 erros e as três suítes com `Aprovado!`.
- [ ] **Step 4: Commit**

  `git add` dos dois arquivos; `git commit -m "feat(ventilacao): comando Conectar Prumada com a janela da altura"`

---

### Task 7: Faixa: lista Ventilação, proxy e pedido do ícone

**Files:**
- Modify:
  - `src/TrichesMEP.Hidro/faixa.json` e `src/TrichesMEP.Hidro.Loader/faixa-padrao.json` (o botão `VentilarRamal`);
  - `src/TrichesMEP.Hidro.Loader/Proxies.cs:44-51`, `IconesDeModelagem.cs:12-16`, `EspacamentoFaixa.cs:13-14` e `ImagensFaixa.cs:235-236`;
  - `tools/empacotar.ps1:164-181`, `tools/preparar-icones.ps1:56-57` e `tests/nativo/faixa/AtualizarIcones.cs:19`;
  - `src/TrichesMEP.Hidro/Icons/README.md:7`.
- Create: `src/TrichesMEP.Hidro/Icons/originais/conectar-prumada.prompt.md`
- Test: `tests/TrichesMEP.Hidro.Loader.Tests/FaixaDefTests.cs` e `tests/TrichesMEP.Hidro.Loader.Tests/ImagensFaixaTests.cs`

**Interfaces:**
- Consumes: a classe `TrichesMEP.Hidro.Comandos.ConectarPrumada` (Task 6). `ComandosDaFaixaTests` exige que ela exista.
- Produces: a lista `Ventilacao` e o proxy `Cmd_ConectarPrumada`.

- [ ] **Step 1: Escrever os testes que falham**

  - `FaixaDefTests.FallbackMostraSomenteOsComandosHidrossanitarios`:
    - ids: `{ "EstudosPreliminares", "TracarRamal", "OneClickModelling", "Ventilacao", "FerramentasMep", "CriarJuncoes" }`;
    - acrescentar:
    ```csharp
    var ventilacao = faixa.Botoes.Single(b => b.Id == "Ventilacao");
    Assert.Equal(("Modelagem", FaixaDef.FormatoLista, "Ventilação", "ventilar-ramal"),
        (ventilacao.Painel, ventilacao.Formato, ventilacao.Texto, ventilacao.Icone));
    Assert.Equal(new[] { ("VentilarRamal", "Ventilar Ramal", "ventilar-ramal"), ("ConectarPrumada", "Conectar Prumada", "ventilar-ramal") },
        ventilacao.Itens.Select(i => (i.Id, i.Texto, i.Icone)));
    Assert.All(ventilacao.Itens, i => { Assert.Equal("Ventilação", i.Grupo); Assert.Equal(FaixaDef.PrefixoComando + i.Id, i.Comando); });
    ```
  - `FaixaDefTests.LargurasDosBotoesGrandesComportamTextoNaFonteDaFaixa`: `compacto = b.Id == "TracarRamal"`.
  - `FaixaDefTests.ItensDosMenusMepEJuncoesMantemOAcrescimoDeDezPorCento`: o filtro dos menus passa a incluir `"Ventilacao"`.
  - Novo, `FaixaDefTests.VentilacaoDaVersaoTemDicas`, que lê `src/TrichesMEP.Hidro/faixa.json`:
    - a lista e os dois itens têm dica;
    - a dica do `VentilarRamal` é igual à de hoje;
    - a do `ConectarPrumada` contém "Enter" e "Esc".
  - `ImagensFaixaTests`:
    - `InlineData("VentilarRamal", 10)` passa a `InlineData("Ventilacao", 1)`;
    - lista de alvos: `{ "TracarRamal", "Ventilacao", "FerramentasMep", "CriarJuncoes" }`;
    - `InlineData("Ventilacao")` em `ListaMantemSetaNativa...`;
    - na largura, `menu` inclui `EndsWith("_Ventilacao")`;
    - o último assert vira `Assert.Equal("Ventilação", def.Botoes.Find(b => b.Id == "Ventilacao").Texto)`.
- [ ] **Step 2: Rodar e ver falhar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release; dotnet test tests/TrichesMEP.Hidro.Loader.Tests -c Release --no-build`
  Expected: falham os testes acima e `ProxiesTests`, porque falta o proxy `Cmd_ConectarPrumada`.
- [ ] **Step 3: Faixas**

  Em `faixa.json`, o objeto `VentilarRamal` dá lugar a este, na mesma posição. Em `faixa-padrao.json` entra o mesmo objeto, sem as chaves `dica`.
  ```json
  {
    "id": "Ventilacao",
    "painel": "Modelagem",
    "texto": "Ventilação",
    "formato": "lista",
    "icone": "ventilar-ramal",
    "dica": "Ventile um ramal de esgoto ou ligue a ventilação à prumada.",
    "itens": [
      { "id": "VentilarRamal", "texto": "Ventilar Ramal", "grupo": "Ventilação", "icone": "ventilar-ramal",
        "comando": "TrichesMEP.Hidro.Comandos.VentilarRamal",
        "dica": "Em planta ou em 3D ortográfica, clique no tubo de esgoto para inserir o tê girado, o joelho de 45° e 15 cm de tubo em aclive de 1%. Enter inverte o lado da última ventilação. Clique em outro tubo para continuar ou pressione Esc para encerrar." },
      { "id": "ConectarPrumada", "texto": "Conectar Prumada", "grupo": "Ventilação", "icone": "ventilar-ramal",
        "comando": "TrichesMEP.Hidro.Comandos.ConectarPrumada",
        "dica": "Em planta ou em 3D ortográfica, informe a altura da junção e clique no tubo de ventilação e na prumada: o L sobe a 1% até o lado da prumada e liga com joelho e junção de 45°. Enter troca o L. Esc encerra." }
    ]
  }
  ```
- [ ] **Step 4: Loader**

  - **`Proxies.cs`:** `Cmd_ConectarPrumada` logo depois de `Cmd_VentilarRamal`, no mesmo formato.
  - **`IconesDeModelagem`:**
    - `EhMenuDeModelagem` inclui `"Ventilacao"`;
    - `EhAlvo` deixa de citar `"VentilarRamal"`.
  - **`EspacamentoFaixa.RamalCompacto`:** só o `TrichesMEPHidro_TracarRamal`.
  - **`ImagensFaixa`:**
    - `menuDepoisDeVentilar` passa a se chamar `menuDepoisDaVentilacao` e compara com `"TrichesMEPHidro_Ventilacao"`;
    - mantém os 8 DIP antes das Ferramentas MEP, a conferir na Task 8.
- [ ] **Step 5: Scripts e documentos**

  - **`empacotar.ps1`:**
    - aceitar também a sequência `'EstudosPreliminares|TracarRamal|OneClickModelling|Ventilacao|FerramentasMep|CriarJuncoes'`;
    - na lista `Ventilacao`, o comando esperado de cada item é `TrichesMEP.Hidro.Comandos.$($item.id)`. Nas outras listas, a regra continua a de hoje.
  - **`preparar-icones.ps1`:**
    - apagar a linha `$ventilacao`;
    - `$ampliados = @($tracado) + @($menus.icone) + @($menus.itens.icone)`.
  - **`AtualizarIcones.cs`:** `"VentilarRamal"` passa a `"Ventilacao"` em `esperados`.
  - **`Icons/README.md:7`:** "Ventilar Ramal" passa a "a lista Ventilação".
- [ ] **Step 6: Pedido do ícone**

  `conectar-prumada.prompt.md` segue o molde de `tracar-ramal.prompt.md`.
  - **Notas:**
    - a referência de geometria é a imagem do usuário, fora do git, em `.local/icone-conectar-prumada/referencia-do-usuario.png`;
    - a referência de material é o [Tê aprovado](te.png);
    - depois de gerada, a arte vai para `originais/conectar-prumada.png`;
    - em seguida, rodar `tools/preparar-icones.ps1 -SomenteAmpliados` e trocar o `icone` do item nas duas faixas.
  - **Prompt (em inglês):**
    > Use case: stylized-concept. Asset: premium high-resolution square transparent icon for the 'Conectar Prumada' button (connect a vent branch to the vent stack) of the TrichesMEP Hidro Revit plugin. Clean, compact, three-quarter isometric 3D technical illustration. One tall vertical light gray PVC vent stack runs from the bottom edge to near the top. At about two-thirds of its height, a saturated cobalt blue 45-degree wye fitting sits on the stack; its branch leaves the stack going DOWN and to the right at 45 degrees. A matching blue 45-degree elbow is fitted directly into the branch mouth and turns the line straight down. From the elbow, a smaller light gray vent pipe, about half the stack diameter, runs straight down, parallel and close to the stack, to the bottom edge. Both pipes show hollow open ends. Style: polished semi-realistic CAD/product icon matching the approved blue tee icon: satin blue PVC fittings with hollow sockets and soft contact shadows at the joints, restrained dark blue edge definition, white-and-blue BIM plugin look. Thick shapes that stay legible at 16 px. Omit tiny hardware, writing, logos, arrows and measurements. The whole assembly is visible and centered, filling about 90% of a square canvas, with a small uniform transparent margin. TRUE transparent background with clean alpha. No checkerboard painted into the image, no floor, wall, room, background, cast ground shadow, axes, reference lines or text. Sharp edges and smooth surfaces, at least 1024 by 1024 pixels.
- [ ] **Step 7: Rodar e ver passar**

  Run: `dotnet build TrichesMEP.Hidro.sln -c Release; dotnet test TrichesMEP.Hidro.sln -c Release --no-build`
  Expected: as três suítes com `Aprovado!`, incluindo `ProxiesTests` e `ComandosDaFaixaTests`.
- [ ] **Step 8: Commit**

  `git add` dos arquivos da tarefa; `git commit -m "feat(faixa): lista Ventilação com Ventilar Ramal e Conectar Prumada"`

---

### Task 8: Instalar e ensaio interativo no Revit

**Files:**
- Create: `docs/testes/conectar-prumada-<revisão>-<aaaammdd>.md`, no formato de "Registro de cada execução" de `docs/HOMOLOGACAO.md`

- [ ] **Step 1: Pacote**

  Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\empacotar.ps1 -Versao <versão> -Desenvolvimento -RevisaoPacote <n>`
  Expected: o pacote é gerado e a validação da faixa passa.
- [ ] **Step 2: Instalar com o Revit fechado**

  - Antes de pedir ao usuário para fechar o Revit, conferir se nenhuma sonda da Ponte está em execução e se não há documento alterado aberto.
  - Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\instalar.ps1 -Versao <pasta do pacote> -AtualizarLoader`
  - Quem abre o Revit é o usuário.
- [ ] **Step 3: Ensaio**

  Numa cópia de QA, nunca no projeto de produção:
  - **Faixa:**
    - Ventilação ocupa o lugar do Ventilar Ramal, com a seta da lista e os dois itens com ícone e dica;
    - o espaço antes das Ferramentas MEP continua;
    - fumaça F1 da homologação.
  - **Ventilar Ramal** pela lista: monta e troca de lado, como no R4.
  - **ID interno:** registrar se o Ventilar Ramal mudou de ID na faixa, isto é, se um atalho de teclado ou um botão da barra de acesso rápido ligado a ele parou de funcionar.
  - **Conectar Prumada:**
    - a janela abre em 1,20;
    - o `PickObject` funciona com o grupo aberto;
    - Enter de ida e de volta;
    - Enter com um só L dá o aviso;
    - Esc depois de uma ligação: a ligação fica;
    - Esc entre o 1º e o 2º clique, depois de uma ligação: a anterior fica inteira (Review Focus 5);
    - um clique no próximo tubo confirma a ligação anterior;
    - a barra de status mostra a última altura;
    - mudar de vista encerra o comando com o aviso;
    - depois de sair, o Ctrl+Z desfaz uma ligação por vez.
  - **Regressão da Task 3:** a Criar Inspeção Vertical, num caso simples, continua montando.
- [ ] **Step 4: Se o `PickObject` recusar o grupo aberto**

  - Cada ligação passa a ser uma `Transaction` comum.
  - O Enter gira a junção em torno do eixo da prumada, como `MontadorVentilacaoRamal.TrocarLado` gira o tê, e refaz o resto numa `Transaction` própria.
  - Depois, repetir a sonda da Task 5, com nova autorização, e este ensaio.
- [ ] **Step 5: Registrar e fazer o commit**

  - Registro com o commit, a versão, as contagens, Desfazer/Refazer e o trecho do log.
  - `git add docs/testes`; `git commit -m "docs(testes): ensaio interativo do Conectar Prumada"`
