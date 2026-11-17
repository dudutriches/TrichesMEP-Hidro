# Ângulo exato das conexões Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Toda curva que o Traçar Ramal cria sai com 45° exatos no espaço, e uma montagem cuja curva não fica com 45° é revertida.

**Architecture:** Hoje `TracadoRamal` vira 45° em planta; com os trechos inclinados, a curva fica com 44,991° a 2%. A virada em planta passa a sair da declividade (cos β = cos 45°·(1 + s²) − s²). Na ligação a uma ponta, o último trecho mira a cota real da ponta e a curva dele é resolvida por fórmula fechada. `MontadorRamal` confere o ângulo real pelos conectores antes do commit.

**Tech Stack:** C# net48, Revit 2023 API, xUnit. Antes dos comandos, definir `$dotnet` com o executável do SDK da máquina: `(Get-Command dotnet -ErrorAction Stop).Source` quando estiver no PATH, ou o caminho da instalação local informado pelo operador.

**Base:** o branch `feat/tracado-robustez` depois dos commits de 17/11/2026 com o trabalho dos pacotes r39 a r49 (Core com 362 testes).

**Spec:** `docs/superpowers/specs/2026-11-14-ligacao-cs-ralo-design.md` (item 9 de "O que as leituras mostraram", o antiobjetivo do ângulo e a escolha "A correção da virada entra antes desta entrega").

## Global Constraints

- O hook de entrada não chama a API do Revit; a sessão usa ExternalEvent; a prévia usa DirectContext3D; nenhuma transação aberta durante a navegação; conectores reobtidos por ID após commit.
- Toda conexão criada que tem ângulo sai com o ângulo nominal da peça, a 0,005°, o que o Revit ainda mostra como 45,00°, pelo ângulo entre os conectores. A geometria calculada é exata; a folga cobre o giro de milésimos de grau que a luva com comprimento dá ao tubo ligado a ela. As juntas retas (luva) ficam só com a deflexão que a bolsa aceita (0,80° medido).
- Pacote novo `0.2.0_<data>_r51`, assembly `0.2.0.2561`. Nunca sobrescrever pacote instalado; rollback gravando `0.2.0_20261116_r49` no `current.txt` da pasta de instalação.
- Nenhum nome de terceiro, de cliente ou de projeto no repo, na interface, no código ou nos commits; nenhum caminho pessoal.
- Prova nativa só com cópia QA própria ativa e o PC livre. Não salvar, fechar nem alterar projetos do usuário. Esc nunca por teclado global.
- Teste offline e prova funcional no Revit são relatados separadamente.

## Review Focus

1. Ligação com a cota da ponta no limite da tolerância (±0,5 mm) e o último trecho no comprimento mínimo: a rota exata não pode ficar abaixo do mínimo nem perder a queda. Teste: Task 2.
2. Destino junto do limite a 5%: o motivo não pode contradizer `TentarCalcular` nem dizer "Faltam 0 mm". Teste: Task 1.
3. Eixo girado e coordenadas grandes (1e6 mm): a curva continua com 45° a 1e-6°. Teste: Task 1.
4. Tipo de tubo cuja curva não acompanha a geometria dos tubos: a montagem reverte e diz o ângulo lido; o ensaio da curva real deixa só o ramal reto. Prova: Task 5, cenário e.
5. Continuação (origem na ponta final da montagem anterior) e alternativa com duas curvas: as duas curvas com 45°. Prova: Task 5, cenários b e c.

---

### Task 1: Virada de 45° no espaço (Core)

**Files:**
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/TracadoRamal.cs` (`CalcularAlternativas`, `MotivoSemRota`, `TentarCalcular`)
- Modify: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/SessaoTracadoRamal.cs` (a chamada de `MotivoSemRota`)
- Modify: `tests/nativo/TaskCommand.TestarBancadaEsgotoA.cs` (a chamada de `MotivoSemRota` por reflexão)
- Test: `tests/TrichesMEP.Hidro.Core.Tests/ModelagemHidrossanitaria/AlternativasRamalTests.cs`, `TracadoRamalTests.cs`, `TextoTracadoRamalTests.cs`

**Interfaces:**
- Produces: `public static string MotivoSemRota(Ponto origemMm, double direcaoX, double direcaoY, double destinoXmm, double destinoYmm, double declividadePercentual, double comprimentoMinimoMm, bool soReto = false)`. O parâmetro novo vem antes do comprimento mínimo, como em `TentarCalcular`.
- `TentarCalcular` e `CalcularAlternativas` mantêm a assinatura (o harness os chama por reflexão, pelo nome).

- [ ] **Step 1: Escrever o teste que falha**, em `AlternativasRamalTests`:

```csharp
[Theory]
[InlineData(1, 0)]
[InlineData(2, 0)]
[InlineData(5, 0)]
[InlineData(2, 1e6)]
public void CadaCurvaTemQuarentaECincoGrausNoEspaco(double declividade, double longe)
{
    var origem = new Ponto(Origem.X + longe, Origem.Y - longe, Origem.Z);
    var alternativas = TracadoRamal.CalcularAlternativas(origem, 3, 4,
        origem.X + .6 * 1400 - .8 * 400, origem.Y + .8 * 1400 + .6 * 400, 75, declividade, 100);
    Assert.Equal(new[] { "45-final", "45-inicio", "45-central" }, alternativas.Select(a => a.Id));
    foreach (var alternativa in alternativas)
    {
        var p = alternativa.Rota.PontosMm;
        for (int i = 2; i < p.Count; i++) Assert.Equal(45, AnguloGraus(p[i - 2], p[i - 1], p[i]), 6);
        for (int i = 1; i < p.Count; i++)
            Assert.Equal(Horizontal(p[i - 1], p[i]) * declividade / 100, p[i - 1].Z - p[i].Z, 6);
    }
}

internal static double Horizontal(Ponto a, Ponto b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

internal static double AnguloGraus(Ponto a, Ponto b, Ponto c)
{
    double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - b.X, vy = c.Y - b.Y, vz = c.Z - b.Z;
    return Math.Acos((ux * vx + uy * vy + uz * vz)
        / Math.Sqrt((ux * ux + uy * uy + uz * uz) * (vx * vx + vy * vy + vz * vz))) * 180 / Math.PI;
}
```

E, em `TextoTracadoRamalTests`, com as cinco chamadas de `MotivoSemRota` do arquivo passando `1` antes do `200`:

```csharp
[Fact]
public void MotivoSemRotaSegueAViradaDaDeclividade()
{
    // A 5% a virada em planta é de 45,059°: o destino que não cabe a 1% cabe a 5%, e o motivo acompanha.
    var origem = new Ponto(0, 0, 1000);
    Assert.Empty(TracadoRamal.CalcularAlternativas(origem, 1, 0, 700.3, 500.5, 100, 1, 200));
    Assert.NotEmpty(TracadoRamal.CalcularAlternativas(origem, 1, 0, 700.3, 500.5, 100, 5, 200));
    Assert.Empty(TracadoRamal.CalcularAlternativas(origem, 1, 0, 699.4, 500.5, 100, 5, 200));
    Assert.Contains("Faltam 1 mm", TracadoRamal.MotivoSemRota(origem, 1, 0, 699.4, 500.5, 5, 200));
}
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `& $dotnet test tests\TrichesMEP.Hidro.Core.Tests -c Release --filter "FullyQualifiedName~AlternativasRamalTests|FullyQualifiedName~TextoTracadoRamalTests"`
Expected: erro de compilação (`MotivoSemRota` sem o parâmetro da declividade). Com a assinatura trocada e o corpo antigo, `CadaCurvaTemQuarentaECincoGrausNoEspaco` falha com 44,9976 a 1%, 44,9905 a 2% e 44,9408 a 5%.

- [ ] **Step 3: Implementar a virada**

Em `TracadoRamal`, a função abaixo e o uso dela nos três métodos. Onde hoje se lê `avanco - desvio`, passa a `avanco - desvio / tangente`; onde se lê `desvio * Math.Sqrt(2)`, `desvio / seno`; onde se lê `comprimentoMinimoMm / Math.Sqrt(2)`, `comprimentoMinimoMm * seno`. Em `CalcularAlternativas`, a comparação `reto < 2 * comprimentoMinimoMm` ganha a folga que `AdicionarAlternativa` já usa (`reto + 1e-8 * Math.Max(1, comprimentoMinimoMm) < 2 * comprimentoMinimoMm`), porque `reto` deixa de ser inteiro no limite.

```csharp
/// <summary>Virada em planta que dá 45° exatos no espaço entre dois trechos na mesma declividade.
/// Virar 45° em planta daria menos: 44,991° a 2%.</summary>
private static void Virada(double declividade, out double seno, out double tangente)
{
    double cosseno = Math.Sqrt(0.5) * (1 + declividade * declividade) - declividade * declividade;
    seno = Math.Sqrt(1 - cosseno * cosseno);
    tangente = seno / cosseno;
}
```

Atualizar as duas chamadas de `MotivoSemRota` fora do Core: em `SessaoTracadoRamal`, `_declividade` antes de `_minimoMm`; em `TaskCommand.TestarBancadaEsgotoA.cs`, `declividade` antes de `minimo` no `object[]`.

- [ ] **Step 4: Ajustar os quatro testes que supunham 45° em planta**

Os valores saem de `double cosseno = Math.Sqrt(.5) * (1 + s * s) - s * s, seno = Math.Sqrt(1 - cosseno * cosseno);`, com `s` a declividade do teste.

- `TracadoRamalTests.DesvioEmEixoRotacionadoMantemQuarentaECincoGrausEQuedaContinua` (s = 0,0175): `reto = 1400 - 400 * cosseno / seno`, `diagonal = 400 / seno`; o vértice é `(100 + .6 * reto, 200 + .8 * reto, 3500 - reto * s)` e o comprimento, `reto + diagonal`.
- `AlternativasRamalTests.TresAlternativasMantemDestinoDnQuedaEQuarentaECincoGrausEmEixoRotacionado` (s = 0,02): `comprimento = 1400 - 400 * cosseno / seno + 400 / seno`; a conferência em planta de cada trecho vira `desvio < 1e-8 || Math.Abs(desvio / avanco - seno / cosseno) < 1e-9`.
- `AlternativasRamalTests.InicioUsaMinimoECentroDivideOsTrechosRetos` (s = 0,02): o vértice da alternativa central fica em `100 + (1400 - 400 * cosseno / seno) / 2`.
- `AlternativasRamalTests.RetiraDuplicataCentralQuandoOsDoisRetosSaoMinimos` (s = 0,02): o destino passa a `(100 + 200 + 400 * cosseno / seno, 600)`, o ponto em que os dois retos são mínimos.

- [ ] **Step 5: Rodar a suíte Core e o build**

Run: `& $dotnet build TrichesMEP.Hidro.sln -c Release` e `& $dotnet test tests\TrichesMEP.Hidro.Core.Tests -c Release --no-build`
Expected: 0 erros, 0 avisos; todos aprovados (362 antes, mais 5).

- [ ] **Step 6: Commit**

```bash
git add src tests
git commit -m "fix(ramal): curva de 45° exatos no espaço, e não em planta"
```

### Task 2: Ligação a uma ponta com a curva exata (Core)

Hoje a rota até uma ponta capturada termina a até 0,5 mm da cota dela, e o Revit inclina o último tubo para ligar, até 0,14° com 200 mm de tubo. A curva antes dele sai de 45° em milésimos de grau (0,0014° a 2% e 0,003° a 5%), o bastante para passar de uma conferência apertada. A primeira versão deste plano dava os 0,14° como o desvio da curva; é o do tubo.

**Files:**
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/TracadoRamal.cs`
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/CapturaRamal.cs` (`Avaliar`, no retorno da ponta aceita)
- Test: `tests/TrichesMEP.Hidro.Core.Tests/ModelagemHidrossanitaria/CapturaRamalTests.cs`

**Interfaces:**
- Consumes: `Virada` e as rotas de `CalcularAlternativas` da Task 1.
- Produces: `public static AlternativaRamal AteACota(AlternativaRamal alternativa, double cotaDestinoMm, double comprimentoMinimoMm)`: a mesma alternativa com o último ponto na cota dada e a última curva com 45° exatos; nulo quando o trecho reto antes da última curva ou o último trecho ficam abaixo do mínimo ou sem queda. Nome próprio, e não sobrecarga: o harness acha `CalcularAlternativas` por reflexão, pelo nome.

- [ ] **Step 1: Escrever o teste que falha**, em `CapturaRamalTests`:

```csharp
[Theory]
[InlineData(0.4, false)]
[InlineData(-0.4, false)]
[InlineData(0.4, true)]
[InlineData(-0.4, true)]
public void LigacaoMiraACotaDaPontaComACurvaExata(double folga, bool deFrente)
{
    // Cota da ponta a 0,4 mm da que a declividade daria. A 45° da saída chega a rota de uma curva;
    // de frente para a saída, as de duas curvas.
    double cosseno = Math.Sqrt(.5) * 1.0001 - .0001, seno = Math.Sqrt(1 - cosseno * cosseno);
    double comprimento = 3000 - 500 * cosseno / seno + 500 / seno;
    double cota = 1000 - comprimento * .01 + folga;
    var ponta = deFrente ? Ponta(3000, 500, cota) : Ponta(3000, 500, cota, cosseno, seno);
    CapturaRamal captura = Avaliar(ponta);
    Assert.Null(captura.Recusa);
    Assert.Equal(deFrente ? new[] { 4, 4 } : new[] { 3 }, captura.Alternativas.Select(a => a.Rota.PontosMm.Count));
    foreach (var alternativa in captura.Alternativas)
    {
        var p = alternativa.Rota.PontosMm;
        Assert.Equal(ponta.PosicaoMm.X, p.Last().X, 9);
        Assert.Equal(ponta.PosicaoMm.Y, p.Last().Y, 9);
        Assert.Equal(ponta.PosicaoMm.Z, p.Last().Z, 9);
        for (int i = 2; i < p.Count; i++)
            Assert.Equal(45, AlternativasRamalTests.AnguloGraus(p[i - 2], p[i - 1], p[i]), 6);
        for (int i = 1; i < p.Count - 1; i++)
            Assert.Equal(AlternativasRamalTests.Horizontal(p[i - 1], p[i]) * .01, p[i - 1].Z - p[i].Z, 6);
        Assert.InRange(p[p.Count - 2].Z - p.Last().Z - AlternativasRamalTests.Horizontal(p[p.Count - 2], p.Last()) * .01, -.5, .5);
        Assert.Equal(1000 - ponta.PosicaoMm.Z, alternativa.Rota.QuedaMm, 9);
    }
}
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `& $dotnet test tests\TrichesMEP.Hidro.Core.Tests -c Release --filter "FullyQualifiedName~CapturaRamalTests"`
Expected: FAIL no `Assert.Equal(ponta.PosicaoMm.Z, p.Last().Z, 9)`: a rota termina 0,4 mm fora da cota da ponta.

- [ ] **Step 3: Implementar `AteACota` e usá-la em `CapturaRamal.Avaliar`**

Para uma rota com três ou quatro pontos, seja Q o ponto anterior ao último vértice, `a` a direção unitária em planta de Q ao vértice, T o destino com a cota dada. Com A o avanço de T ao longo de `a`, D o afastamento lateral (em módulo), s a declividade e `e = Q.Z − cota − A·s`, o avanço do último trecho é

```
u = (−s·e + √((1 + s²)·D² + e²)) / (1 + s²)
```

O vértice novo fica a `A − u` de Q, na declividade s; o último ponto é T. Essa é a solução de "ângulo de 45° entre o trecho de Q ao vértice e o trecho do vértice a T". A rota reta (dois pontos) só troca a cota do fim. `ComprimentoHorizontalMm` e `QuedaMm` são recalculados; `DeclividadePercentual` continua a pedida. Devolve nulo se `A − u` ou o último trecho ficarem abaixo de `comprimentoMinimoMm` (com a folga de `AdicionarAlternativa`) ou se algum trecho não descer.

Em `Avaliar`, a ponta aceita devolve `alinhadas.Select(a => TracadoRamal.AteACota(a, alvo.Z, comprimentoMinimoMm)).Where(a => a != null).ToArray()`; sem nenhuma, a recusa é a `semRota` da etapa 5.

- [ ] **Step 4: Rodar a suíte Core**

Run: `& $dotnet test tests\TrichesMEP.Hidro.Core.Tests -c Release`
Expected: todos aprovados (mais 6).

- [ ] **Step 5: Commit**

```bash
git add src tests
git commit -m "fix(ramal): ligação a uma ponta mira a cota dela com a curva exata"
```

### Task 3: Conferência do ângulo na montagem e leitura no harness

**Files:**
- Modify: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/MontadorRamal.cs` (`Conferir`)
- Modify: `tests/nativo/TaskCommand.Robustez.cs` (modo novo `angulos`)

**Interfaces:**
- Consumes: as rotas das Tasks 1 e 2.
- Produces: o modo `{"modo":"angulos","depoisDe":ID}` do harness, que devolve em `conexoes`, para cada conexão de tubo com ID maior que `depoisDe`: `id`, `familia`, `tipo`, `dobraGraus` (180° menos o ângulo entre os eixos dos dois conectores de ponta; nulo sem exatamente dois) e `parametrosDeAngulo` (nome e valor em graus de cada parâmetro de instância cujo tipo de dado é ângulo).

- [ ] **Step 1: `MontadorRamal.Conferir`.** Para cada curva (`conexoes[i]`, i ≥ 1), a dobra lida pelos conectores tem de ser 45° a 0,005°; fora disso, `InvalidOperationException` com "A curva criada ficou com {dobra:0.###}°, e não com 45°: essa peça não existe no catálogo.". A exceção reverte a montagem pelo caminho que já existe e chega ao usuário como motivo; no ensaio da curva real, deixa só o ramal reto.

```csharp
private const double ToleranciaDeAngulo = 0.005 * Math.PI / 180;

// Ângulo da curva pelos conectores, que apontam para fora da peça: zero numa peça reta.
private static double Dobra(FamilyInstance conexao)
{
    Connector[] portas = conexao.MEPModel.ConnectorManager.Connectors.Cast<Connector>()
        .Where(c => c.ConnectorType == ConnectorType.End).ToArray();
    return portas.Length == 2 ? Math.PI - portas[0].CoordinateSystem.BasisZ.AngleTo(portas[1].CoordinateSystem.BasisZ) : double.NaN;
}
```

- [ ] **Step 2: Modo `angulos` no harness**, em C# 5, ao lado do modo `tipos`. Só leitura: sem transação. O tipo de dado do parâmetro vem de `Definition.GetDataType()` comparado com `SpecTypeId.Angle`.

- [ ] **Step 3: Build e autoteste do harness**

Run: `& $dotnet build TrichesMEP.Hidro.sln -c Release`, `& $dotnet test TrichesMEP.Hidro.sln -c Release --no-build`, `node --test "tests/ui/*.test.mjs"` e `& .\tests\nativo\testar-offline.ps1`
Expected: 0 erros, 0 avisos; suítes aprovadas; autoteste com 0 falhas (ele compila `TaskCommand.Robustez.cs` quando a API do Revit está instalada).

- [ ] **Step 4: Revisão adversarial do diff das Tasks 1 a 3** (workflow com verificação cética de cada achado). Achado confirmado vira correção com teste, e a correção também passa por revisão.

- [ ] **Step 5: Commit**

```bash
git add src tests/nativo
git commit -m "fix(ramal): montagem confere o ângulo real de cada curva"
```

### Task 4: Documentação e pacote r51

- [ ] **Step 1:** `docs/TRACADO-INTERATIVO.md`: no cabeçalho, o estado do r51; em "Evidência", a contagem que a suíte der e a frase "As curvas saem com 45° exatos no espaço: a virada em planta passa um pouco de 45° (45,009° a 2%), e a montagem reverte se a curva criada não ficar com 45°."; nos limites, que a prova nativa do ângulo está pendente até a Task 5. Trocar também as frases que a ligação exata tornou falsas: "DN, declividade e cota nunca são alterados para encaixar", "Todas chegam ao mesmo ponto, com o DN da origem e a declividade informada" e "o último tubo se ajusta em menos de 0,5 mm" (na ligação, o último trecho muda de declividade para terminar na cota da ponta).
- [ ] **Step 2:** `tools\empacotar.ps1 -Versao 0.2.0 -RevisaoPacote 51 -RevisaoAssembly 2561 -Desenvolvimento -DotNet $dotnet`. Expected: pasta `0.2.0_<data>_r51`.
- [ ] **Step 3:** Conferir que o Revit não tem a barra "Traçar Ramal · Interativo" aberta e instalar com `tools\instalar.ps1 -Versao 0.2.0_<data>_r51`. Expected: `current.txt` = r51 e a pasta r49 intacta.
- [ ] **Step 4:** Commit `docs: r51 instalado, com a curva de 45° exatos ainda sem prova nativa`.

### Task 5: Prova nativa r51 (só com o Revit livre e uma cópia QA própria ativa)

Estado e modelo conferidos por `ponte.ps1` antes e depois; ângulos lidos pelo modo `angulos`; cada montagem desfeita no fim.

- [ ] a. Defeito no r49 (rollback pelo `current.txt`, com a sessão do traçado encerrada): ramal com desvio a 45° a 2%. Esperado: `dobraGraus` 44,991; registrar o que o parâmetro de ângulo da família mostra.
- [ ] b. r51, o mesmo ramal a 1%, 2% e 5%, nas três alternativas: toda `dobraGraus` 45,000 e o parâmetro de ângulo que acompanha a curva em 45,00°; registrar se a família mostra a peça de catálogo.
- [ ] c. r51, continuação: segundo trecho a partir da ponta final do primeiro, com desvio: curvas com 45,000.
- [ ] d. r51, ligação a uma ponta com a cota 0,4 mm fora da declividade: curva com 45,000 e ligação conferida.
- [ ] e. Tipo de tubo cuja curva não segue a geometria, se a cópia QA tiver um: montagem revertida com o ângulo no motivo e modelo idêntico. Sem esse tipo, registrar como não exercitado.
- [ ] f. Tipo de tubo com luva de comprimento (o padrão do Revit), ligação a uma ponta a 45° exatos em planta, a 2% com o último tubo de 250 mm e a 5%: ler a curva. A luva leva a ponta do tubo ao conector dela e gira o tubo; se a curva passar de 45,005°, a montagem reverte, e a rota passa a mirar o conector da luva.
- [ ] g. Origem com declividade diferente da do ramal (aviso de inclinação) e curva logo depois de um primeiro trecho no comprimento mínimo: ler a curva.
- [ ] **Registrar:** relatório `docs/testes/tracado-angulo-r51-<data>.md`, com a separação entre entrada real e chamada pela API, resumo de recibos por `tests/nativo/gerar-evidencia.py` e a linha nova na aceitação nativa de `docs/TRACADO-INTERATIVO.md`; commit.
