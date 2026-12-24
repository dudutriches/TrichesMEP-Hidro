# Analisar Shafts — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** um botão que acha, mede e ordena locais para um shaft no pavimento de transição e insere nos escolhidos a família `Shaft_Sugerido_TrichesMEP`.

**Architecture:** o add-in copia o pavimento para um retrato imutável de prismas. O Core lê alturas, gera candidatos, busca rotas numa grade e calcula a sobra de queda, sem Revit e fora da thread dele. Uma sessão com janela WPF recebe as escolhas, mostra a prévia e só grava em **Inserir marcados**.

**Tech Stack:** C# (net48, API do Revit 2023), WPF em código, DirectContext3D, xUnit 2.9.2, PowerShell 5.1.

**Spec:** `docs/superpowers/specs/2026-12-23-analise-de-shafts-design.md`

## Global Constraints

- Worktree `TrichesMEP-Hidro-shafts`, branch `feat/analise-de-shafts`. Um commit por tarefa, só com os arquivos dela. Push, PR, merge, instalação e envio ao Revit só com pedido do usuário.
- `net48`, sem `record` nem `init`; `Nullable` e `ImplicitUsings` desligados. Core só com BCL e Newtonsoft.
- Identificadores em português sem acento; textos e comentários em português do Brasil.
- Milímetros no Core, com a unidade no nome. Pontos em planta usam `Ponto` com `Z = 0`.
- Código limpo: uma responsabilidade por classe, tipos do Core imutáveis, nenhum estado estático gravável no Core, cada constante uma vez e com nome, nenhuma opção para uso futuro.
- Até 140 linhas e 25 decisões por método; nenhuma linha nova em `tests/arquitetura/limites.tsv`.
- Tipos do Core usados pelo add-in ou pelos testes são `public`; o resto é `internal`. Nenhuma assinatura pública existente muda.
- Repositório público: nada de nome de cliente, de projeto ou caminho de perfil. Dados reais só em `.local/`.
- Não descompilar plugins de terceiros.
- Valores fixos da spec:

| Constante | Valor |
|---|---|
| Folga entre tubo e obstáculo | 30 mm |
| Descida da curva, da laje à geratriz superior (padrão, editável) | 80 mm |
| Espessura e fixação do forro informado | 50 mm |
| Folga entre tubos e nas bordas do shaft | 50 mm |
| Célula da grade | 100 mm |
| Alcance da grade em volta das prumadas | 100 m |
| Passo dos candidatos na face | 250 mm |
| Recuo na frente de porta e janela | 600 mm |
| Distância mínima entre locais da mesma face | 500 mm |
| Encosto de Meu ponto | 300 mm |
| Busca de célula livre para a prumada | 500 mm |
| Laje mais próxima em abertura | 1000 mm |
| Forro ou piso acabado mais próximo, sob parede | 300 mm |
| Faixa junto à borda de laje ou viga que conta como dentro | menos de 50 mm |
| Recuo de contato: encostar não é sobrepor | 1 mm |
| Ganho mínimo de altura ou de sobra para guardar uma chegada mais longa | 10 mm |
| Diferença de comprimento que a grade não distingue | 200 mm |
| Faixa de comprimento na ordem | 500 mm |
| Sobra que gera aviso | menor que 20 mm |
| DN mínimo do desvio | 100 |
| Locais na lista | 20 |

## Como rodar os testes

`$DotNet` é `%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe`. Linha de base do Core em 23/12: **1196 testes, 0 falha**.

- **Por passo:** `& $DotNet test tests/TrichesMEP.Hidro.Core.Tests -c Release --filter "FullyQualifiedName~Core.Tests.Shafts"`.
- **Fim de tarefa:** compilar uma vez e rodar a suíte inteira em cinco processos simultâneos, com `dotnet test <DLL dos testes> --filter <grupo>`. Medido em 23/12: 47 s, contra 2 min 42 s num processo só, porque `DestinosSanitariosTests` concentra quase todo o tempo. A soma dos cinco tem de ser 1196 mais os testes novos.

| Grupo | Filtro (`N` = `FullyQualifiedName`, `D` = `DestinosSanitariosTests`) |
|---|---|
| 1 | `N~D.BaciaSobreColetor` |
| 2 | `N~D.UltimoTrechoDoRamal` ou `N~D.Urbita39JoelhoNaBoca` |
| 3 | `N~D.DuasChegadasAoMesmo`, `N~D.ChegadaNaMesmaBoca`, `N~D.PassanteDaUltima` ou `N~D.BocaInclinadaRecebe` |
| 4 | `N~D`, com `N!~` para cada nome dos grupos 1 a 3 |
| 5 | `N!~D` |

- **Fim das Tarefas 6 e 11:** `tools/verificar.ps1 -DotNet $DotNet`, sozinho, porque ele mede desempenho.

## Decisões deste plano

1. **Diâmetro externo:** o lido do tubo. Para ponto clicado, ou quando o desvio sobe para DN 100, usa DN + 10 mm. É conservador e coincide com o exemplo da spec.
2. **Elementos do teto e do piso:** a tabela da Tarefa 1 separa os dois pela altura. O teto exclui viga de escada e inclui viga invertida ou de transição, que passa do nível de cima.
3. **Ponto da rota no shaft:** entre as células livres do retângulo com rota até 200 mm mais longa que a mais curta, a de maior sobra; no empate, a mais próxima do centro. Assim, uma viga encostada no shaft não rebaixa a medida quando o tubo chega ao lado dela.
4. **Cor, janela e atalhos:** padrão das janelas de sessão do Hidro (`FonteDasJanelas`, `BotoesDasJanelas`).
5. **Entrega em três PRs:** Core (Tarefas 1–6), leitura e família (7–8), sessão, inserção e faixa (9–11). O botão só aparece no último.

## Review Focus

1. **Prumada encostada num pilar:** a rota sai da célula livre próxima, com aviso, em vez de reprovar tudo. Teste na Tarefa 4: `PrumadaEncostadaNoPilarSaiDaCelulaLivre`.
2. **Vínculo da EST girado ou deslocado:** o prisma cai no lugar certo do modelo. Ensaio nativo na Tarefa 7, caso `vinculo-girado`.
3. **Duas regiões de destino, ou destino dentro de área sem tubo:** vale o destino alcançável mais próximo; se nenhum for, o motivo cita o destino. Sem espaço para o tubo em nenhum, a análise recusa e diz por quê. Testes na Tarefa 6: `DestinoInalcancavelDizQueEDestino` e `DestinoSemEspacoEhRecusado`.
4. **Número digitado com vírgula ou ponto:** "2,60" e "2.60" valem 2,60 m; "260" é recusado com a unidade esperada. Teste na Tarefa 2: `LeMetrosComVirgulaOuPonto`.
5. **Fechar o documento durante o cálculo:** o cálculo é cancelado e nada toca o Revit. Ensaio nativo na Tarefa 9, caso `fechar-calculando`.

## Arquivos

```text
src/TrichesMEP.Hidro.Core/Shafts/
  RegiaoEmPlanta.cs  Prisma.cs  PavimentoLido.cs            retrato do modelo
  AlturasInformadas.cs  AlturasDoPavimento.cs
  PerfilDaRota.cs  Rota.cs  GradeDeRotas.cs  BuscaDeRotas.cs  FilaDeChegadas.cs
  PrumadaDeEntrada.cs  DimensoesDoShaft.cs
  LocalDeShaft.cs  VerificacaoDoLocal.cs  FaceDeApoio.cs  GeradorDeCandidatos.cs
  PedidoDeAnalise.cs  ResultadoDaAnalise.cs  AnaliseDeShafts.cs
src/TrichesMEP.Hidro/Revit/LeituraDeVinculos.cs
src/TrichesMEP.Hidro/Revit/Shafts/
  FontesDoModelo.cs  ColetorDoPavimento.cs  PrismaDoElemento.cs
  FamiliaShaft.cs  InsercaoDeShafts.cs  PreviaShafts.cs  SessaoShafts.cs
src/TrichesMEP.Hidro/Janelas/JanelaShafts.cs
src/TrichesMEP.Hidro/Comandos/AnalisarShafts.cs
src/TrichesMEP.Hidro/familias/Shaft_Sugerido_TrichesMEP.rfa
tests/TrichesMEP.Hidro.Core.Tests/Shafts/   um arquivo por classe + PredioFicticio.cs
```

---

## PR 1 — Core

### Task 1: Retrato do pavimento

**Files:**
- Create: `src/TrichesMEP.Hidro.Core/Shafts/RegiaoEmPlanta.cs`, `Prisma.cs`, `PavimentoLido.cs`
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/ContornoImplantacao.cs` (`Interior` e `BordasSeTocam` passam de `private` a `internal`; nada mais muda)
- Test: `tests/TrichesMEP.Hidro.Core.Tests/Shafts/RegiaoEmPlantaTests.cs`, `PavimentoLidoTests.cs`, `PredioFicticio.cs`

**Interfaces:**
- Consumes: `ContornoImplantacao.Valido`, `Interior`, `BordasSeTocam`, `Projetar` e `Sobrepoe`.
- Produces:

```csharp
/// <summary>Contorno externo com furos, em planta.</summary>
public sealed class RegiaoEmPlanta
{
    public RegiaoEmPlanta(IReadOnlyList<Ponto> contorno, IReadOnlyList<IReadOnlyList<Ponto>> furos = null);
    public IReadOnlyList<Ponto> Contorno { get; }
    public IReadOnlyList<IReadOnlyList<Ponto>> Furos { get; }
    public bool Contem(Ponto ponto);                      // dentro do contorno e fora dos furos
    public bool ContemNoContorno(Ponto ponto);            // ignora os furos
    public double DistanciaMm(Ponto ponto);               // 0 se Contem; senão, até a borda mais próxima
    public bool Cobre(Ponto ponto, double alcanceMm);     // Contem ou DistanciaMm < alcanceMm; rejeita antes pela caixa envolvente
    public bool Sobrepoe(IReadOnlyList<Ponto> poligono);  // encostar conta; dentro de um furo, não; aceita segmento de 2 pontos
}

public enum CategoriaDoPrisma { Laje, Viga, Pilar, ParedeEstrutural, ParedeLeve, Piso, Forro, PortaOuJanela, Escada, NaoClassificado }

public sealed class Prisma
{
    public Prisma(string referencia, CategoriaDoPrisma categoria, RegiaoEmPlanta regiao, double fundoMm, double topoMm);
    // um getter por parâmetro: Referencia, Categoria, Regiao, FundoMm, TopoMm
}

public sealed class PavimentoLido
{
    public PavimentoLido(double nivelMm, double nivelAcimaMm, IReadOnlyList<Prisma> elementos);
    public double NivelMm { get; }
    public double NivelAcimaMm { get; }
    public IReadOnlyList<Prisma> Elementos { get; }
    public IReadOnlyList<Prisma> LajesDoTeto { get; }
    public IReadOnlyList<Prisma> VigasDoTeto { get; }
    public IReadOnlyList<Prisma> LajesDoPiso { get; }
    public IReadOnlyList<Prisma> VigasDoPiso { get; }
    public IReadOnlyList<Prisma> EstruturaNoTeto { get; } // o que o tubo pode encontrar no entreforro
    public IReadOnlyList<Prisma> Apoios { get; }          // pilares e paredes do piso ao teto
    public IReadOnlyList<Prisma> Da(params CategoriaDoPrisma[] categorias);
    public bool SobOTeto(Ponto ponto);                    // o ponto está sob o edifício
    public bool SobreOPiso(Ponto ponto);                  // o ponto está sobre a laje do pavimento
}
```

Regras que a assinatura não mostra, com `h` = nível acima − nível:

| Lista | Entra o elemento que |
|---|---|
| `LajesDoTeto`, `VigasDoTeto` | tem o topo a partir de nível + 2/3 de `h` e o fundo abaixo de nível acima + 500 |
| `LajesDoPiso`, `VigasDoPiso` | tem o topo a partir de nível − 500 e o fundo abaixo de nível + 500 |
| `EstruturaNoTeto` | é viga, pilar, parede estrutural ou não classificado e ocupa algo entre nível + 100 e nível acima |
| `Apoios` | é pilar ou parede, com o fundo abaixo de nível + 500 e o topo a partir de nível + 2/3 de `h` |
| `Da`: pilar, paredes, porta ou janela, escada, não classificado | ocupa algo entre nível + 100 e nível acima − 500 |
| `Da`: forro | ocupa algo entre nível + 100 e nível acima |
| `Da`: piso | tem o topo a até 500 do nível |

- `Da` recusa `Laje` e `Viga` com `ArgumentException`: elas têm listas próprias.
- Todas as listas saem na mesma ordem para qualquer ordem de entrada: referência (ordinal), fundo, topo e primeiro vértice.
- `SobOTeto` é verdadeiro dentro do contorno externo de uma laje do teto ou a menos de 50 mm de uma laje ou viga do teto, porque a EST pode modelar a laje em painéis entre vigas. Sem laje do teto lida, vale o que a ARQ mostra do prédio: um piso acabado ou forro no ponto ou a até 300 mm dele, porque os dois param na face da parede. Sem nenhum deles, é sempre verdadeiro. `SobreOPiso` repete a regra com a laje do piso e, sem ela, com o piso acabado.
- As classes copiam as listas recebidas. `ArgumentException` em contorno ou furo inválido, altura não finita, `topo <= fundo` ou `nível acima <= nível`.

`PredioFicticio` monta o prédio dos testes: 10 × 8 m, nível 0, nível acima 3150, laje do teto 3000–3150, laje do piso −150–0, forro 2500–2550, piso acabado com topo 0 e pilar `P1` de 300 × 300 centrado em (5000, 4000). Tem um método por variação (`ComVigas`, `SemForro`…), cada um devolvendo um `PavimentoLido` novo. Cada tarefa acrescenta só as variações que usa.

- [ ] **Step 1: testes que falham**

```csharp
[Fact] public void FuroFicaForaDaRegiaoMasDentroDoContorno()
{
    RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao;   // furo de (1000,1000) a (2000,2000)
    var noFuro = new Ponto(1500, 1500, 0);
    Assert.False(laje.Contem(noFuro));
    Assert.True(laje.ContemNoContorno(noFuro));
    Assert.Equal(500, laje.DistanciaMm(noFuro), 3);
}
[Fact] public void SeparaTetoPisoEEscada()
{
    // viga do teto 2800-3150, viga do piso -500-0, viga de escada 1650-1850
    PavimentoLido p = PredioFicticio.ComVigas((2800, 3150), (-500, 0), (1650, 1850));
    Assert.Equal(2800, Assert.Single(p.VigasDoTeto).FundoMm);
    Assert.Equal(-500, Assert.Single(p.VigasDoPiso).FundoMm);
}
```

| Teste | Situação | Esperado |
|---|---|---|
| `CobreContaSoAbaixoDoAlcance` | ponto a 85 mm da borda, por fora | `Cobre(85)` falso; `Cobre(86)` verdadeiro |
| `PoligonoDentroDoFuroNaoSobrepoe` | quadrado de 200 no meio do furo; depois, cruzando a borda | falso; verdadeiro |
| `SegmentoQueAtravessaSobrepoe` | segmento de 2 pontos cruzando uma parede de 90 mm; outro ao lado | verdadeiro; falso |
| `VigaDeTransicaoContaNoTeto` | viga 1650–3900, que passa do nível de cima | está em `VigasDoTeto` |
| `VigaInvertidaContaNoPiso` | viga −150–800 | está em `VigasDoPiso` |
| `PilarQueTerminaNoPisoNaoContaNoAnalisado` | pilar −3000–0 | `Da(Pilar)` e `Apoios` sem ele |
| `PilarQueNasceNaVigaNaoEhApoio` | pilar 2800–6000 | está em `EstruturaNoTeto`; `Da(Pilar)` e `Apoios` sem ele |
| `MuretaNaoEhApoio` | parede leve 0–1100 | está em `Da(ParedeLeve)`, não em `Apoios` |
| `NaoClassificadoNoTetoConta` | não classificado 2700–3100 | está em `EstruturaNoTeto` |
| `VaoEntrePaineisFicaSobOTeto` | dois painéis de laje com viga de 200 mm entre eles; ponto na viga; ponto a 60 mm da fachada, por fora | verdadeiro; falso |
| `SemLajeOPredioEhOPisoEOForro` | planta em L sem laje lida, com piso e forro nas duas alas; ponto a 300 mm do piso; ponto no canto vazio | verdadeiro; falso; o mesmo em `SobreOPiso` só com o piso |
| `OrdemDaEntradaNaoMudaAsListas` | elementos embaralhados | mesmas listas |
| `RecusaEntradaInvalida` | contorno de 2 pontos, topo abaixo do fundo, `Da(Laje)` | `ArgumentException` em cada um |
| `MudarAListaRecebidaNaoMudaARegiao` | altera a lista depois de construir | `Contorno` igual ao original |

- [ ] **Step 2:** rodar o filtro `Core.Tests.Shafts`. Esperado: não compila, falta `RegiaoEmPlanta`.
- [ ] **Step 3:** implementar as três classes com as assinaturas acima.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): retrato do pavimento`.

### Task 2: Alturas do pavimento

**Files:** Create `AlturasInformadas.cs`, `AlturasDoPavimento.cs`; Test `AlturasInformadasTests.cs`, `AlturasDoPavimentoTests.cs`

**Interfaces:**
- Consumes: `PavimentoLido`, `Prisma`, `RegiaoEmPlanta`.
- Produces:

```csharp
public enum OrigemDaMedida { Ausente, Lida, Informada }
public readonly struct MedidaDeAltura { public double ValorMm { get; } public OrigemDaMedida Origem { get; } }
public sealed class FaixaDeAltura { public double MinimoMm { get; } public double MaximoMm { get; } public OrigemDaMedida Origem { get; } }

public sealed class AlturasInformadas
{
    public static readonly AlturasInformadas Nenhuma;
    // As duas alturas são medidas a partir do piso acabado; nulo = não informada.
    public AlturasInformadas(double? peDireitoMm, double? alturaAteALajeMm, bool emTodoOPavimento);
    public static bool TentarLerMetros(string texto, out double mm);   // aceita de 0,50 a 20,00 m
}

public sealed class AlturasDoPavimento
{
    public AlturasDoPavimento(PavimentoLido pavimento, AlturasInformadas informadas);
    // Cotas absolutas. O alcance inclui a laje ou o forro vizinho que ficaria a menos dele do ponto.
    public MedidaDeAltura PisoAcabado(Ponto ponto);
    public MedidaDeAltura FundoDaLaje(Ponto ponto, double alcanceMm = 0);   // a mais baixa
    public MedidaDeAltura TopoDoForro(Ponto ponto, double alcanceMm = 0);   // o mais alto
    // Alturas a partir do piso acabado, exceto o entreforro. Nulas quando não há o que medir.
    public FaixaDeAltura Entreforro { get; }
    public FaixaDeAltura PeDireito { get; }
    public FaixaDeAltura AlturaSobViga { get; }          // uma medida por viga do teto
    public FaixaDeAltura AlturaLivreAteALaje { get; }
    public bool FaltaPeDireito { get; }                  // alguma amostra sem forro lido nem informado
    public bool FaltaAlturaAteALaje { get; }             // nenhuma laje do teto lida e altura não informada
    public IReadOnlyList<string> Avisos { get; }         // ex.: piso acabado adotado na cota do nível
}
```

Regras que a assinatura não mostra:
- **Informado:** fundo da laje = piso acabado + altura até a laje; topo do forro = piso acabado + pé-direito + 50. `emTodoOPavimento` faz cada valor informado vencer o lido.
- **Vários no mesmo ponto:** topo do forro usa o mais alto; pé-direito usa o fundo do mais baixo; fundo da laje usa a mais baixa; piso acabado usa o topo mais alto.
- **Vizinho lido:** forro e piso acabado param na face da parede. Sem nenhum no ponto, vale o mais próximo até 300 mm, com origem `Lida`. Para a laje, em abertura, o limite é 1000 mm.
- **Piso acabado sem leitura:** vale a cota do nível, origem `Lida`, com um aviso para o pavimento.
- **Nenhum lido:** sem nenhum forro lido, `FaltaPeDireito` é verdadeiro até o pé-direito ser informado; sem nenhum piso lido, o aviso do piso sai. As duas respostas não dependem da amostra, que fica vazia quando só há paredes.
- **Amostra:** centros de uma malha com origem múltipla do passo, sobre as lajes do teto ou, sem laje lida, sobre os pisos e forros; sempre fora de pilar e de parede estrutural. As faixas usam 500 mm. `FaltaPeDireito` usa os 100 mm da grade de rotas: assim, toda célula sob laje que ficaria sem forro pede o pé-direito. Abertura e viga fora de laje não entram: elevador, escada e viga aparente não têm forro, e a janela pediria o pé-direito em quase todo prédio. Com o pé-direito informado, a segunda varredura não acontece.
- **Elemento longe do prédio:** a malha percorre a caixa de cada laje, piso ou forro, e não a envoltória de todos. Um objeto perdido a quilômetros não pode travar a leitura.
- **Forro acima da laje:** quando o menor entreforro não é positivo, sai o aviso "Em parte do pavimento, o forro fica acima do fundo da laje: confira as alturas."
- **Origem de uma faixa:** `Informada` se alguma amostra usou valor informado.

- [ ] **Step 1: testes que falham**, com estes casos e valores:

| Teste | Entrada | Esperado |
|---|---|---|
| `LeEntreforroEPeDireito` | prédio padrão | entreforro 450, pé-direito 2500, altura até a laje 3000, `Lida` |
| `SemForroPedePeDireito` | `SemForro()` | `FaltaPeDireito`; altura livre 3000; `PeDireito` e `Entreforro` nulos |
| `InformadoPreencheSoOQueFalta` | forro só em x < 5000; pé-direito 2600 | topo 2550 `Lida` em x 2000; 2650 `Informada` em x 8000; faixa de pé-direito 2500–2600 `Informada` |
| `InformadoVenceEmTodoOPavimento` | forro inteiro; 2600 com `emTodoOPavimento` | topo 2650 `Informada` |
| `SobParedeUsaOForroVizinho` | dois forros separados por 150 mm, com parede leve no vão | 2550 `Lida` no meio do vão; `FaltaPeDireito` falso |
| `ForrosSobrepostosSeparamRotaEPeDireito` | forros 2500–2550 e 2300–2350 no mesmo ponto | topo 2550; pé-direito mínimo 2300 |
| `NaAberturaUsaALajeProxima` | ponto a 500 mm da borda do furo | fundo da laje 3000 `Lida` |
| `LongeDaLajeFicaAusente` | furo de 3 × 3 m, ponto a 1500 mm da borda | `Ausente` |
| `AlcanceEnxergaODegrauDaLaje` | fundo 2800 em x > 4000; ponto em x 3950 | 3000 com alcance 0; 2800 com alcance 85 |
| `AlturaSobVigaMostraAFaixa` | vigas com fundo 2600 e 2800 | 2600–2800 |
| `SemLajeUsaAAlturaInformada` | sem laje do teto; 2900 informado; depois, nada informado | 2900 `Informada`; `FaltaAlturaAteALaje` verdadeiro |
| `SemPisoAcabadoAdotaONivel` | `SemPiso()` | 0 e um aviso |
| `FaixaEstreitaSemForroPedePeDireito` | faixa sem forro de 710 mm, de fachada a fachada, começando em 1000, 1050 e 1450 | `FaltaPeDireito` |
| `VigaNoFuroDoElevadorNaoPedePeDireito` | laje, forro e piso com o mesmo furo de 2400 × 2200, e uma viga de 200 mm no meio dele | `FaltaPeDireito` falso; nenhum aviso; entreforro 450–450 `Lida` |
| `SoParedesPedeAsAlturas` | só paredes e pilar lidos; nada informado; depois, 2600 informado | `FaltaPeDireito` e o aviso do piso; depois, só o aviso |
| `SemLajeAAmostraFicaSobrePisoEForro` | planta em L sem laje lida, com piso e forro nas duas alas | `FaltaPeDireito` falso; nenhum aviso; pé-direito 2500–2500 |
| `ElementoLongeDoPredioNaoTravaALeitura` | sem laje lida, com um forro de 100 mm a 3 km em x e y | mesmas faixas; lê em menos de 2 s |
| `ForroAcimaDaLajeAvisa` | forro só em x < 5000 e 3000 informado | um aviso, que fala do forro acima da laje |
| `LeMetrosComVirgulaOuPonto` | "2,60", "2.60", "260", "", "-1", "NaN" | 2600, 2600, e quatro recusas |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): entreforro e pé-direito por região`.

### Task 3: Perfil da rota

**Files:** Create `PerfilDaRota.cs`; Test `PerfilDaRotaTests.cs`

**Interfaces:**
- Produces:

```csharp
public readonly struct PontoDoPerfil
{
    public PontoDoPerfil(double distanciaMm, double eixoMaximoMm, double eixoMinimoMm);
    // um getter por parâmetro
}
public sealed class PerfilDaRota
{
    public static PerfilDaRota Calcular(IReadOnlyList<PontoDoPerfil> pontos, double eixoNaPartidaMm, double declividadePercentual);
    public IReadOnlyList<double> EixosMm { get; }   // um por ponto
    public double SobraMm { get; }
    public double EixoFinalMm { get; }
    // A regra da queda, num lugar só: a Tarefa 4 usa este passo na busca.
    internal static double Avancar(double eixoMm, double passoMm, double declividadePercentual, double eixoMaximoMm);
}
```

- [ ] **Step 1: testes que falham**

Limites comuns: partida 2865, máximo 2915, mínimo 2635, 1%, pontos a cada 100 mm até 8000.

| Teste | Mudança | Sobra | Eixo final |
|---|---|---|---|
| `RotaSemViga` | nenhuma | 150 | 2785 |
| `VigaRebaixaOEixo` | máximo 2715 só em 3000 | 30 | 2665 |
| `ForroAltoNoMeioLimitaASobra` | mínimo 2800 em 4000 | 25 | 2785 |
| `SemAlturaDaSobraNegativa` | máximo 2640 em 6000 | −15 | 2620 |

Mais dois: `DepoisDaVigaNaoVoltaASubir` (no caso da viga, nenhum valor de `EixosMm` é maior que o anterior, e todos são no máximo 2715 a partir de 3000) e `RecusaEntradaInvalida` (`ArgumentException` em lista nula, vazia ou com distância que diminui, e em declividade que não seja positiva).

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar numa passada: `eixo = min(eixo − Δd × i, eixoMaximo)`; `sobra = min(sobra, eixo − eixoMinimo)`. O primeiro ponto também passa pelo limite máximo.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): sobra de queda ao longo da rota`.

### Task 4: Grade e busca de rotas

**Files:** Create `Rota.cs` (`Rota`, `SituacaoDaBusca`, `ResultadoDaBusca`), `GradeDeRotas.cs`, `BuscaDeRotas.cs`, `FilaDeChegadas.cs`; Test `BuscaDeRotasTests.cs`

Referência: `.local/shafts/Rota.cs` (fora do git) tem o Dijkstra de 8 vizinhos do estudo, sem cortar quina de obstáculo. A penalidade por faixa e os números do estudo não vêm.

**Interfaces:**
- Consumes: `PavimentoLido`, `AlturasDoPavimento`, `RegiaoEmPlanta`, `PerfilDaRota`.
- Produces:

```csharp
public sealed class Rota   // construtor público com todos os campos
{
    public IReadOnlyList<Ponto> Pontos { get; }           // Z = eixo do tubo; sem os pontos alinhados em planta e na mesma queda
    public double ComprimentoMm { get; }                  // em planta
    public double SobraMm { get; }
    public IReadOnlyList<string> Vigas { get; }           // estrutura sob a qual a rota passa, na ordem, sem repetir
    public IReadOnlyList<string> ParedesAtravessadas { get; }
}
public sealed class GradeDeRotas
{
    internal const double FolgaDeObstaculoMm = 30;
    public GradeDeRotas(PavimentoLido pavimento, AlturasDoPavimento alturas, IReadOnlyList<RegiaoEmPlanta> areasSemTubo,
        IReadOnlyList<Ponto> prumadas, double diametroExternoMm, double descidaDaCurvaMm);   // prumadas: centro da área coberta
}
public sealed class BuscaDeRotas
{
    // Percorre a grade uma vez; Ate consulta cada local.
    public static BuscaDeRotas DaPrumada(GradeDeRotas grade, Ponto prumada, double declividadePercentual, CancellationToken cancelar);
    public static BuscaDeRotas DoDestino(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos, double declividadePercentual, CancellationToken cancelar);
    public bool TemPartida { get; }
    public bool PartidaDeslocada { get; }
    public ResultadoDaBusca Ate(IReadOnlyList<Ponto> retanguloDoShaft);
}
public enum SituacaoDaBusca { ComRota, SemRota, SemQueda }
public sealed class ResultadoDaBusca { public SituacaoDaBusca Situacao { get; } public Rota Rota { get; } }   // Rota nula sem rota
```

**Limites de cada célula de 100 mm**, com `alcance = diâmetro/2 + 30`, medidos no centro da célula:
- Eixo mínimo = `TopoDoForro(centro, alcance) + alcance`.
- Eixo máximo = `FundoDaLaje(centro, alcance) − alcance`, reduzido por cada obstáculo que cobre a célula (`Cobre(centro, alcance)`) e tem o topo acima do topo do forro: `fundo − alcance`. Os obstáculos são os de `EstruturaNoTeto`.
- Bloqueia a célula: eixo máximo menor que o mínimo; laje ou forro `Ausente`; área sem tubo ou escada modelada que cubra a célula com o mesmo alcance; centro fora de `SobOTeto`.
- A grade cobre as lajes e vigas do teto ou, sem laje lida, os pisos e forros, sempre até 100 m das prumadas. Um elemento perdido longe do prédio não a aumenta, e a 1% uma rota de 100 m já pediria 1 m de queda. O passo e a origem, múltipla de 100 mm, são os da amostra de `FaltaPeDireito`, para a posição das células não depender dos elementos.
- **Células de uma região** (o retângulo do shaft ou um destino): as livres com o centro nela ou na borda dela. Sem nenhuma, as livres com o centro a até uma célula (100 mm) dela: junto a pilar, a faixa livre de um shaft estreito pode cair entre dois centros. Encostada em estrutura, a região precisa de `diâmetro/2 + 30` de largura para ter sempre uma célula. O shaft tem, porque o tubo cabe nele; destino mais estreito que isso pode ficar sem nenhuma.

**Busca.** Cada chegada a uma célula guarda célula, chegada anterior, distância, eixo e sobra. Uma chegada mais longa só fica se ganhar 10 mm de altura ou de sobra sobre cada uma das já guardadas na célula. A altura sozinha não basta: contra o escoamento, o desvio de uma viga chega sempre mais baixo, mesmo com muito mais sobra.

```text
fila por distância crescente, eixo decrescente, sobra decrescente e célula crescente; no empate total, sai quem entrou primeiro
ao tirar uma chegada:
    se alguma guardada na célula tem eixo >= este − 10 e sobra >= esta − 10: descarta
    guarda
    para cada vizinha livre v, sem cortar quina de célula bloqueada:
        e = Avancar(eixo, passo, declividade, eixoMaximo[v])
        se e >= eixoMinimo[v]: enfileira com sobra = min(sobra, e − eixoMinimo[v])
```

A distância é um inteiro em centésimos de milímetro, para o empate ser exato. A fila é um heap binário: `SortedSet` é lento para esse volume.

- **`DaPrumada`** parte da célula da prumada ou, se ela for bloqueada, da livre mais próxima até 500 mm (`PartidaDeslocada`). Sem nenhuma, `TemPartida` é falso. A partida também é deslocada, na própria célula, quando a estrutura a menos de `diâmetro/2` da prumada não deixa altura sobre o forro: essa estrutura não rebaixa a saída nem conta em `Vigas`, e as outras continuam a valer. A distância inicial é a da prumada ao centro dessa célula, e o primeiro ponto da rota é a prumada. Eixo inicial = `FundoDaLaje(centro) − diâmetro/2 − descidaDaCurva`. Na partida, uma viga só limita o eixo quando está a menos de `diâmetro/2` do ponto de partida (a prumada, ou o centro da célula quando deslocada), porque a prumada já desce ao lado dela; fora disso, também não conta em `Vigas`. A partida também tem de caber: com o eixo abaixo do mínimo da célula dela, nenhuma chegada é viável, nem no próprio ponto.
- **`DoDestino`** roda a mesma busca de trás para a frente, a partir das células dos destinos, com os limites trocados de sinal (máximo = `−eixoMinimo`, mínimo = `−eixoMaximo`, partida em `−eixoMinimo`). Assim, `−eixo` de uma chegada é o menor eixo com que o tubo pode sair dali. No shaft, o eixo de saída é `s = min(FundoDaLaje(centro) − diâmetro/2 − descidaDaCurva, eixo máximo da célula)`, e as vigas dessa célula contam em `Vigas`. A chegada é viável se `−eixo <= s`, e a sobra é `min(s + eixo, sobra)`. A rota sai na ordem do escoamento, do shaft ao destino.
- **`Ate`** olha as chegadas viáveis de todas as células do retângulo. Descarta as mais de 200 mm mais longas que a mais curta; das outras, vale a de maior sobra, em degraus de 10 mm; no empate, a célula mais próxima do centro e depois a mais curta. `SemRota`: nenhuma célula do retângulo se liga à partida, mesmo sem olhar a queda. `SemQueda`: liga, mas nenhuma chegada é viável.
- A sobra final sai de `PerfilDaRota.Calcular` sobre a rota escolhida e tem de ser igual à da busca.
- `Vigas`: obstáculo com altura que cobre uma célula da rota e tem o fundo abaixo do fundo da laje ali. `ParedesAtravessadas`: parede leve com o topo acima do topo do forro, cruzada pelo segmento entre duas células seguidas; uma parede de 90 mm cabe entre dois centros.

- [ ] **Step 1: testes que falham**, com DN 100 e externo 110, descida de 80 e 1%:

| Teste | Situação | Esperado |
|---|---|---|
| `RotaRetaMedeOComprimento` | (1000,1000) → (7000,1000) | 6000 ± 100; sobra 170 ± 1 |
| `DiagonalUsaPassosDe45` | (1000,1000) → (3000,3000) | 2828 ± 142 |
| `ContornaOPilar` | pilar entre os pontos | nenhum vértice a menos de 85 mm do pilar; nenhum ponto da linha a menos de 68 mm |
| `VigaAltaEhContadaEAtravessada` | viga 2800 no caminho | 1 viga; `ComRota` |
| `DesviaDaVigaQueNaoDeixaQueda` | viga 2725 no caminho curto, 2900 no longo | rota pela 2900 |
| `VigaRenteAoForroBloqueia` | viga 2600 de fachada a fachada | `SemRota` |
| `SemQuedaEhDiferenteDeSemRota` | viga 2725 de fachada a fachada, 4 m de rota depois dela | `SemQueda` |
| `PartidaQueNaoCabeEhSemQueda` | entreforro de 210 mm; shaft no próprio ponto da prumada e a 6 m dela | `SemQueda` nos dois |
| `LajeRebaixadaLimitaOEixo` | laje com fundo 2800 em x > 4000 | eixo ≤ 2715 a partir dali |
| `PilarQueNasceNaVigaDeixaPassarPorBaixo` | pilar 2800–6000 no caminho, de fachada a fachada | `ComRota`; referência em `Vigas` |
| `ParedeLeveEhTravessia` | parede leve até a laje | 1 parede, sem desvio |
| `ParedeFinaEntreCelulasEhContada` | parede de 90 mm entre dois centros de célula | 1 parede |
| `ParedeQueParaNoForroNaoEhTravessia` | parede com topo 2550 | nenhuma |
| `EscadaModeladaBloqueia` | escada no caminho curto | a rota desvia |
| `PrumadaAoLadoDeVigaNaoPerdeAltura` | prumada a 70 mm de viga 2725, shaft a 3 m, do lado oposto | sobra 200 ± 2; nenhuma viga |
| `VigaSobreAPrumadaRebaixaAPartida` | prumada no meio de viga 2800 | primeiro eixo 2715; 1 viga |
| `RotaParalelaSaiDebaixoDaViga` | prumada e shaft de 210 × 210 encostado, os dois ao longo da mesma viga 2800, a 6 m | nenhuma viga; sobra 170 ± 5 |
| `PrumadaNoCentroDoShaftTemRotaCurta` | mesmo ponto | `ComRota`; comprimento ≤ 100 |
| `RotaNaoSaiDoEdificio` | laje em L, pontos nas duas pontas | nenhum ponto da rota fora da laje; comprimento maior que a reta |
| `LajeEmPaineisNaoBloqueia` | painéis com viga 2800 entre eles | `ComRota` |
| `SemLajeARotaFicaSobPisoOuForro` | planta em L sem laje lida, com pé-direito e altura até a laje informados; pontos nas duas pontas | nenhum ponto da rota no canto vazio, além de 300 mm do piso |
| `ElementoLongeNaoAumentaAGrade` | laje solta a 5 km | mesma rota que sem ela, em menos de 2 s |
| `PrumadaEncostadaNoPilarSaiDaCelulaLivre` | prumada a 60 mm da face | `PartidaDeslocada`; `ComRota` |
| `PrumadaPresaNaoTemPartida` | prumada no centro de um pilar de 2 × 2 m | `TemPartida` falso |
| `RotaDoDestinoParteDoShaft` | destino em x > 9000 | primeiro ponto no shaft, eixo que nunca sobe |
| `IdaEVoltaDaoAMesmaMedida` | mesma viga no meio, `DaPrumada` de A a B e `DoDestino` de B até A | comprimentos a até 300 mm e sobras a até 5 mm |
| `VoltaPrefereODesvioFolgado` | viga 2800 em x 1800–5900, y 2900–3100; shaft de 100 × 100 em (1050, 2350), destino de 100 × 100 em (8050, 6950) | `DoDestino` e `DaPrumada` dão 9022 ± 5 mm, sobra 140 ± 2 e nenhuma viga |
| `DesviaDoForroAltoNoCaminho` | forro de 100 × 100 com topo 2748 em (3900–4000, 1000–1100); (1050, 1050) → (7050, 1050) | 6166 ± 5 mm; sobra 168 ± 2 |
| `ShaftEstreitoJuntoAEstruturaTemRota` | parede estrutural com a face de 3000 a 3095, de 5 em 5 mm; shaft de 400 × 120 encostado, de cada lado dela | `ComRota` nas 40 posições |
| `CentroNaBordaDaRegiaoConta` | destinos espelhados de 1000 × 1000, com a borda nos centros das células | 3000 mm nos dois |
| `DestinoEstreitoTemPartida` | destino de 40 mm de largura, entre dois centros | `TemPartida`; `ComRota` |
| `VigaQueRebaixaASaidaDoShaftConta` | `DoDestino`, com viga 2800 a 60 mm do centro da célula do shaft | primeiro eixo 2715; a viga em `Vigas` |
| `VoltaSemQuedaEhSemQueda` | `DoDestino`, viga 2725 de fachada a fachada | `SemQueda` |
| `DesvioDeMaisDe200NaoCompensa` | o caso de `VoltaPrefereODesvioFolgado`, com a viga a partir de x = 1600 | nos dois sentidos, 8905 ± 5 mm, sobra 16 ± 2 e a viga em `Vigas` |
| `CancelamentoInterrompe` | token já cancelado | `OperationCanceledException` |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): rotas no entreforro`.

### Task 5: Prumadas, tamanho e candidatos

**Files:** Create `PrumadaDeEntrada.cs`, `DimensoesDoShaft.cs`, `LocalDeShaft.cs`, `VerificacaoDoLocal.cs` (com `MotivoDeDescarte`, `SituacaoDoShaft` e `ShaftExistente`), `FaceDeApoio.cs` (interno: a geometria de uma face), `GeradorDeCandidatos.cs`; Modify `Geometria/Medida.cs`; Test `DimensoesDoShaftTests.cs`, `GeradorDeCandidatosTests.cs`

**Interfaces:**
- Consumes: `PavimentoLido`, `Prisma`, `RegiaoEmPlanta`, `DeclividadeRamal.MinimoUsual`, `GradeDeRotas.FolgaDeObstaculoMm`.
- Produces:

```csharp
public enum RedeDaPrumada { Esgoto, Gordura, Servico, Ventilacao }
public sealed class PrumadaDeEntrada
{
    public PrumadaDeEntrada(string nome, RedeDaPrumada rede, Ponto ponto, double dnMm, double? diametroExternoMm, double? declividadePercentual);
    public bool TemRota { get; }                 // falso em ventilação
    public double DnDoDesvioMm { get; }          // mínimo 100, exceto ventilação
    public double DiametroNoShaftMm { get; }     // o externo lido; sem ele, ou quando o desvio sobe de DN, DnDoDesvioMm + 10
    public double DeclividadePercentual { get; } // nunca abaixo de MinimoUsual(DnDoDesvioMm)
}
public sealed class DimensoesDoShaft
{
    public DimensoesDoShaft(double larguraMm, double profundidadeMm);
    public static DimensoesDoShaft Sugerir(IReadOnlyList<PrumadaDeEntrada> prumadas);
    public double DoTuboABordaMm(IReadOnlyList<PrumadaDeEntrada> prumadas);   // a menor, com os tubos em fila e centrados; negativa quando não cabem
}
public sealed class LocalDeShaft   // construtor público com todos os campos, menos Retangulo
{
    public Ponto Centro { get; }
    public Ponto Direcao { get; }                // unitário ao longo da largura; a frente do shaft olha para (Direcao.Y, −Direcao.X)
    public DimensoesDoShaft Dimensoes { get; }
    public IReadOnlyList<Ponto> Retangulo { get; }
    public string Apoio { get; }                 // referência do pilar ou parede; nulo quando solto
    public int Face { get; }                     // índice da face no contorno do apoio; −1 quando solto
    public bool DoUsuario { get; }
}
public enum MotivoDeDescarte { Nenhum, ForaDaLaje, AreaSemShaft, Obstruido, PortaOuJanela, VigaDoPiso, EstruturaAbaixo, SemRota, SemQueda }
public enum SituacaoDoShaft { Sugerido, Aprovado, Descartado }
public sealed class ShaftExistente
{
    public ShaftExistente(string codigo, SituacaoDoShaft situacao, IReadOnlyList<Ponto> retangulo);
}
public sealed class VerificacaoDoLocal   // construtor público com todos os campos
{
    public MotivoDeDescarte Motivo { get; }
    public string Referencia { get; }            // o que causou o descarte: elemento, código do shaft, prumada ou "destino"
    public string JaInserido { get; }            // código do shaft sugerido no mesmo lugar
    public IReadOnlyList<string> Avisos { get; }
}
public sealed class GeradorDeCandidatos
{
    public GeradorDeCandidatos(PavimentoLido analisado, PavimentoLido abaixo,
        IReadOnlyList<RegiaoEmPlanta> areasSemShaft, IReadOnlyList<ShaftExistente> existentes, IReadOnlyList<PrumadaDeEntrada> prumadas);
    public IReadOnlyList<LocalDeShaft> Gerar(DimensoesDoShaft dimensoes);
    public LocalDeShaft DoUsuario(Ponto clique, DimensoesDoShaft dimensoes);
    public VerificacaoDoLocal Verificar(LocalDeShaft local);   // só os motivos geométricos
}
// em Medida: arredonda à sexta casa; a Tarefa 6 usa a mesma
internal static double SemRuido(double valor);
```

`abaixo` nulo significa que não há pavimento inferior. `areasSemShaft` recebe os dois tipos de área da spec. O construtor recusa lista de prumadas vazia; `ShaftExistente` recusa retângulo inválido e cita o código do shaft; `LocalDeShaft` zera o Z do centro.

**Faces.** Vêm do contorno externo dos `Apoios` do pavimento. Vértice repetido ou alinhado não divide a face: sai um por vez, a partir do vértice mais distante do primeiro, que é sempre um canto. Assim, um arco de muitas cordas curtas perde lados, mas não some. O shaft fica do lado de fora, com a largura ao longo da face. Cada face é a de um elemento: parede partida em dois não soma comprimento.

**Posições na face.** Só em face com comprimento para o shaft:
- as duas pontas;
- rente a cada impedimento que entra na faixa do shaft, de um lado e do outro, quando cabe na face;
- os múltiplos de 250 mm a partir do início da face que ficam a pelo menos 250 mm de toda posição rente.

A faixa tem duas medidas:
- ao longo da face, vai de 1 mm antes a 1 mm depois das pontas. A ponta em que a parede vizinha encosta conta como rente, e nenhum múltiplo de 250 fica colado nela. A posição que cai até 1 mm fora da face vale a ponta;
- na profundidade, é tudo o que `Verificar` conta como encostado naquele impedimento: do recuo à profundidade menos o recuo, com a tolerância de `ContornoImplantacao` a mais de cada lado.

Duas posições a menos de 0,9 mm uma da outra (o recuo de contato menos a tolerância) são uma só, porque nenhuma das duas bate no que limita a outra. Fica a ponta; entre duas rentes, a mais próxima do início da face.

Rente é a borda do shaft no limite do impedimento, que conta inteiro dentro da faixa, do primeiro ao último ponto. Ela encosta em área, escada, parede, pilar, shaft aprovado e frente de porta; em viga do piso e estrutura de baixo, avança o que `Verificar` aceita (20 mm no tamanho sugerido). Assim, todo vão livre em que o shaft cabe tem um local encostado em cada lado, menos dentro de um impedimento em U.

**Meu ponto.** As faces a até 300 mm são tentadas da mais próxima à mais distante. A distância é medida na perpendicular a partir da borda do retângulo centrado no clique e, ao longo da face, a partir do próprio clique; no empate, vem antes a de plano mais próximo e, no canto exato, aquela em que cabe mais do shaft. As distâncias são comparadas com `Medida.SemRuido`: o ruído da conta não escolhe a face. No empate completo (centro exato de pilar, eixo exato de parede, canto em que o shaft cabe igual nas duas faces), vale a ordem dos apoios e do contorno. Assim, um shaft comprido clicado além da ponta de um pilar não é puxado para ele. O retângulo encosta na face por fora, também quando o clique cai dentro do apoio. Em cada face, primeiro vem o retângulo centrado no clique, que desliza para caber (em face mais curta que o shaft, o centro só não passa das pontas dela); depois, as posições na face, da mais próxima do clique à mais distante, enquanto o clique estiver a até 300 mm da borda do shaft ao longo da face.

Fica o primeiro lugar que não sobrepõe parede, pilar, não classificado nem shaft aprovado, mesmo quando `Verificar` daria antes outro motivo, e que está à vista do clique: o segmento do clique ao centro do shaft não toca parede, pilar, não classificado nem shaft aprovado, sem contar os que estão a menos de 1 mm do clique. Sem nenhum, fica o primeiro lugar tentado, com o motivo. Só esses obstáculos deslocam o ponto: sobre viga, em área ou na frente de porta, ele fica onde foi clicado e `Verificar` diz por quê.

**Motivos**, na ordem do enum; vale o primeiro. Encostar não é sobrepor: o retângulo das conferências é recuado 1 mm. Contra viga do piso e estrutura de baixo, o recuo é `DoTuboABordaMm`, até 50 mm, menos a folga do tubo (30), e nunca menor que 1 mm: um avanço até esse recuo, inclusive, não impede a descida. No tamanho sugerido, são 20 mm; num shaft digitado mais justo, o avanço aceito diminui junto. `DoTuboABordaMm` é o menor valor entre `(largura − soma dos diâmetros) / (tubos + 1)` e `(profundidade − maior diâmetro) / 2`.

| Motivo | Regra |
|---|---|
| `ForaDaLaje` | algum dos cantos, meios de lado ou centro não está em `SobreOPiso` ou não está em `SobOTeto`: do lado de fora da fachada não há entreforro |
| `AreaSemShaft` | sobrepõe área sem shaft ou escada modelada, do pavimento ou do de baixo |
| `Obstruido` | sobrepõe pilar, parede leve ou estrutural, não classificado ou shaft `Aprovado`. O próprio apoio também é conferido: numa parede em U estreita, o outro braço obstrui |
| `PortaOuJanela` | sobrepõe o retângulo do vão estendido 600 mm para os dois lados, só na perpendicular ao lado maior |
| `VigaDoPiso` | sobrepõe viga de `VigasDoPiso` |
| `EstruturaAbaixo` | sobrepõe pilar, parede estrutural ou não classificado do pavimento de baixo |

Avisos: "Abertura existente na laje" quando algum dos nove pontos cai em furo; "Parede no pavimento de baixo: \<referência\>" para parede leve; "Solto no ambiente: pede aval da ARQ" sem apoio. Shaft `Sugerido` que sobrepõe o local preenche `JaInserido`; `Descartado` é ignorado.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `SugereTamanhoPelaFila` | três DN 100, externo 110 | 530 × 210 |
| `Dn75UsaODesvioDe100` | uma DN 75, externo 75 | 210 × 210 |
| `DistanciaDoTuboABorda` | duas DN 100, externo 110: 370 × 210, 370 × 130 e 370 × 100 | 50, 10 e −5 |
| `VentilacaoOcupaEspacoSemRota` | DN 100 + ventilação DN 75, externo 75 | 335 × 210; `TemRota` falso |
| `DeclividadeNaoFicaAbaixoDoMinimo` | 0,5% informado, DN 100 | 1 |
| `EncostaNasQuatroFacesDoPilar` | pilar 300, shaft 210 × 210 | 8 locais, um em cada canto de cada face, todos por fora |
| `SentidoDoContornoNaoMudaOLado` | mesmo pilar com o contorno invertido | mesmos retângulos |
| `VerticeAlinhadoNaoDivideAFace` | parede 2000 com vértice extra em 1000, shaft 1200 | gera locais |
| `FaceCurtaNaoGeraLocal` | pilar 300, shaft 530 | nenhum |
| `FaceLongaAndaDe250Em250` | parede 2000, shaft 530 | inícios 0, 250, 500, 750, 1000, 1250 e 1470 |
| `RenteAParedeVizinha` | parede leve W1 (x 500 a 4500, y 2000 a 2150) e W2 de topo nela (x 2400 a 2550, y 2150 a 5000), shaft 530 | bordas oeste dos locais da face norte de W1: 500, 720, 970, 1220, 1470, 1870, 2220, 2550, 2970, 3220, 3470, 3720 e 3970; só 2220 cai, `Obstruido` por W2 |
| `RenteAParedeNaPontaDaFace` | W1 e parede leve W4 encostada na ponta oeste dela (x 350 a 500, y 2000 a 5000), shaft 530 | bordas oeste da face norte de W1: 500 e, de 250 em 250, de 970 a 3970; não há 720 |
| `RenteAParedeQuaseParalela` | W1 e W2 em cunha, de contorno (2400, 2150), (4400, 2150), (4400, 2255), shaft 530 | bordas oeste livres: 500, 720, 970, 1220, 1470 e 1887,14; de 2220 em diante, `Obstruido` por W2 |
| `RenteAPilarQuaseEmbutido` | W1 e pilar que sai 0,95 mm dela (x 2000 a 2300, y 2000 a 2150,95), shaft 530 | bordas oeste 1470 e 2300 livres; 1720 e 1970 caem, `Obstruido` pelo pilar |
| `BordasQuaseIguaisDaoUmaPosicaoSo` | W1, W2 e outra parede igual a W2, 0,5 mm a leste, shaft 530 | os locais de `RenteAParedeVizinha`, com 1870,5 e 2550,5 no lugar de 1870 e 2550 |
| `RenteAoBracoDoUQuePassaDaPontaDaFace` | W1 e parede em U que abre para ela, com um braço em x 3000 a 3150 e o outro em x 4600 a 4750, além da ponta leste; e o mesmo U como área sem shaft; shaft 530 | bordas oeste: de 500 a 2720 como em `RenteAParedeVizinha` sem a W2, depois 3150, 3470, 3720 e 3970; só 2720 cai |
| `RenteAParedeInclinada` | W1 e uma parede a 45°, de contorno (2400, 2150), (2600, 2150), (3600, 3150), (3400, 3150), shaft 530 | os locais livres vizinhos dela vão de 1870,9 a 2400,9 e de 2809,1 a 3339,1 |
| `NichoEntrePilaresTemLocal` | W1 e dois pilares nela (x 1230 a 1530 e 2130 a 2430, y 2150 a 2350), shaft 530 no vão de 600 | no vão, bordas oeste 1530 e 1600, livres |
| `RenteAVigaDoPiso` | W1 e viga do piso em x 2000 a 2200, shaft 530 | bordas oeste 1490 e 2180; nenhum local da face norte cai |
| `CliquePertoEncostaNaFace` | clique cujo retângulo fica a 200 mm da face | `Apoio` preenchido; retângulo encostado |
| `CliqueDentroDoPilarFicaPorFora` | clique no centro do pilar | retângulo fora do pilar, encostado |
| `CliqueLongeFicaSolto` | a 800 mm | `Apoio` nulo; aviso "Solto no ambiente: pede aval da ARQ" |
| `CliqueAlemDaPontaDaFaceFicaSolto` | shaft de 1170 mm, clique a 100 mm do plano da face e 500 mm além da ponta do pilar | `Apoio` nulo |
| `CliqueNoCantoEncostaNasDuasParedes` | W1 e W2 em T: clique (2620, 2210) com largura 210 e com 1170; clique (2480, 2210), sobre W2, com 210 | caixas 2550 2150 2760 2360, 2550 2150 3720 2360 e 2550 2150 2760 2360, no apoio W1 e livres |
| `CliqueNoCantoExatoUsaAFaceEmQueCabe` | clique (4500, 2150), canto de W1; shaft 1170; contorno de W1 começando em cada canto, nos dois sentidos | caixa 3330 2150 4500 2360, livre |
| `CliqueAlemDaPontaUsaAFaceDoSeuLado` | parede de 1500 × 90 (x 0 a 1500, y 0 a 90) e não classificado que tapa o topo dela (x 1600 a 1900, y −300 a 390), girados 0, 17, 45, 73 e 200 graus; cliques em x 1550 e y 20, 42, 48 e 70; shaft 210 | centro (1395, −105) nos dois primeiros e (1395, 195) nos outros, livres |
| `ContornoDeMuitosLadosNaoFalha` | vão redondo de 360 lados e raio 150 no eixo de W1, em x 2500; pilar igual, com clique a 50 mm dele | o local da face norte de W1 com borda oeste 2220 sai `PortaOuJanela`; o clique encosta no pilar, livre |
| `CliqueLivreNaoDesliza` | W1 e W2 em T, clique (2690, 2210), shaft 210 | caixa 2585 2150 2795 2360: sobram 35 mm até W2 e o ponto fica |
| `CliqueJuntoAPilarSalienteUsaAParede` | W1 e pilar nela (x 1230 a 1530, y 2150 a 2350); clique (1590, 2250), mais perto da lateral de 200 mm do pilar; shaft 530 | apoio W1, caixa 1530 2150 2060 2360, livre |
| `CliqueSobreVigaDoPisoNaoDesliza` | W1 e viga do piso em x 2000 a 2200, clique (2100, 2210), shaft 530 | caixa 1835 2150 2365 2360, `VigaDoPiso` |
| `CliqueNaoAtravessaParede` | parede em U com 150 mm entre os braços, clique entre eles, em (3000, 2215); shaft 530 | caixa 2735 2150 3265 2360, `Obstruido` pela própria parede, embora o lado de fora esteja livre |

Mais um teste por motivo geométrico, nomeado `Descarta<Motivo>`, com o motivo e a referência, e estes de contraste: `LadoDeForaDaFachadaEhForaDaLaje` (laje do piso maior que a do teto, parede na borda da laje do teto: os locais de fora caem, os de dentro ficam), `AberturaExistenteSoAvisa`, `LajeEmPaineisNaoDescarta`, `ParedeLeveAbaixoSoAvisa`, `PortaA700NaoDescarta`, `AoLadoDaPortaNaoDescarta` (os testes de porta, com ela ao longo de X e de Y), `PilarRenteAParedeNaoObstrui`, `ApoioEmUObstrui` (150 mm entre os braços: os locais das faces internas caem, com a referência da própria parede), `VigaDoPisoAte20mmNaoDescarta` (20 mm não descarta, 21 descarta), `ShaftJustoNaoToleraVigaDoPiso` (profundidade 130 com tubo de 110: viga que avança 15 mm descarta), `AprovadoObstrui`, `SugeridoMarcaJaInserido`, `DescartadoEhIgnorado`, `EscadaContaComoAreaSemShaft` (do pavimento e do de baixo), `MuretaNaoGeraLocal`, `SemPavimentoAbaixoNaoFalha`.

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): candidatos junto a pilar e parede`.

### Task 6: Análise completa

**Files:** Create `PedidoDeAnalise.cs`, `ResultadoDaAnalise.cs` (com `LocalAnalisado`), `AnaliseDeShafts.cs`; Test `AnaliseDeShaftsTests.cs`, `EstudoDeReferenciaTests.cs`

**Interfaces:**
- Consumes: tudo das Tarefas 1–5.
- Produces:

```csharp
public sealed class PedidoDeAnalise   // construtor com todos os campos; propriedades só de leitura
{
    public PavimentoLido Analisado { get; }
    public PavimentoLido Abaixo { get; }                          // pode ser nulo
    public AlturasInformadas AlturasDoAnalisado { get; }
    public AlturasInformadas AlturasDoAbaixo { get; }
    public IReadOnlyList<PrumadaDeEntrada> Prumadas { get; }
    public DimensoesDoShaft Dimensoes { get; }
    public double DescidaDaCurvaMm { get; }                       // padrão AnaliseDeShafts.DescidaPadraoMm
    public IReadOnlyList<RegiaoEmPlanta> AreasSemShaft { get; }
    public IReadOnlyList<RegiaoEmPlanta> AreasSemTubo { get; }
    public IReadOnlyList<RegiaoEmPlanta> Destinos { get; }        // vazio: sem trecho 2
    public IReadOnlyList<ShaftExistente> Existentes { get; }
    public IReadOnlyList<Ponto> PontosDoUsuario { get; }
    public IReadOnlyList<string> PendenciasDaLeitura { get; }
}
public sealed class LocalAnalisado   // construtor público com os cinco primeiros campos
{
    public LocalDeShaft Local { get; }
    public VerificacaoDoLocal Verificacao { get; }                 // inclui SemRota e SemQueda
    public IReadOnlyList<Rota> Trecho1 { get; }                    // vazio quando reprovado
    public Rota Trecho2 { get; }                                   // nulo sem destino ou quando reprovado
    public IReadOnlyList<string> Avisos { get; }                   // os da verificação e os da análise
    public double? ComprimentoMm { get; }                          // nulo quando reprovado
    public double? SobraMm { get; }                                // a menor entre os trechos; nulo quando reprovado
    public IReadOnlyList<string> Vigas { get; }                    // de todos os trechos, sem repetir
    public IReadOnlyList<string> Travessias { get; }
}
public sealed class ResultadoDaAnalise   // construtor público com todos os campos
{
    public IReadOnlyList<LocalAnalisado> Locais { get; }
    public IReadOnlyList<LocalAnalisado> Descartados { get; }
    public IReadOnlyList<string> Pendencias { get; }
    public IReadOnlyList<string> Avisos { get; }                   // da análise inteira: ventilação, partida deslocada, piso na cota do nível
    public bool Conferido { get; }                                 // Pendencias vazia
}
public static class AnaliseDeShafts
{
    public const double DescidaPadraoMm = 80;
    public static string MotivoParaNaoAnalisar(PedidoDeAnalise pedido);   // checagens rápidas; nulo quando pode
    public static ResultadoDaAnalise Executar(PedidoDeAnalise pedido, IProgress<double> progresso, CancellationToken cancelar);
    public static IReadOnlyList<LocalAnalisado> Ordenar(IEnumerable<LocalAnalisado> locais);
}
```

Regras que a assinatura não mostra:
- `Executar` recusa com `InvalidOperationException` e o texto para o usuário quando `MotivoParaNaoAnalisar` não é nulo ou quando uma prumada não tem célula de partida; nesse caso, cita o nome dela e pede para conferir a laje e o forro ali. Se o maior entreforro do pavimento é menor que o que essa prumada precisa na saída, o defeito é do pavimento: a recusa cita o nome dela e traz os três números do aviso de entreforro baixo, no lugar de mandar conferir o ponto. Recusa também quando nenhum destino tem célula livre (`TemPartida` falso em `DoDestino`), e o texto pede para aumentar a área do destino ou mudá-la de lugar.
- Geometria primeiro; só os locais que passam vão às rotas. As áreas sem tubo valem nos dois trechos e também contam como área sem shaft.
- Uma busca por vez na memória: para cada prumada com rota, busca, consulta os locais que restam e solta a busca. O local que falha sai das prumadas seguintes, com `Referencia` = nome da prumada, ou "destino" no trecho 2.
- Grade reaproveitada entre prumadas do mesmo `DiametroNoShaftMm`. O trecho 2 usa o maior diâmetro e a maior declividade entre as prumadas com rota.
- `Ordenar`: viáveis antes dos reprovados; faixa de 500 mm de comprimento, maior sobra, menor comprimento, x e y do centro. Compara os números arredondados à sexta casa: locais simétricos têm a mesma sobra a menos de um ruído de 1e-12, e o ruído não pode decidir a ordem nem a faixa (`Medida.SemRuido`).
- Percorrer os locais achados já em ordem e tirar os que têm o centro a menos de 500 mm do de um já mantido no mesmo apoio e na mesma face; manter até 20. Pontos do usuário ficam sempre na lista, fora dos dois cortes, inclusive reprovados. `Descartados` só tem locais achados. Local tirado por vizinhança ou pelo limite não é descarte.
- `MotivoParaNaoAnalisar` também recusa quando o maior entreforro não é positivo: o forro ficou acima da laje em todo o pavimento, e o texto pede para conferir as alturas.
- Recusa ainda quando não há laje do teto, piso nem forro lidos, porque falta o contorno do prédio, e quando os tubos não cabem no shaft informado (`DoTuboABordaMm` negativo); o texto diz o tamanho mínimo. Descida da curva negativa ou não finita também é recusada. Com destino, as alturas e o contorno do pavimento de baixo passam pelas mesmas recusas.
- Quando o maior entreforro do pavimento analisado é menor que `DiametroNoShaftMm + DescidaDaCurvaMm + 30` da prumada com rota mais grossa, sai um aviso da análise com os três números: o entreforro que há, o que o tubo precisa na saída da prumada e a queda por metro de rota. É aviso, e não recusa, porque a faixa vem de uma amostra.
- Cada leitura vazia da estrutura do pavimento analisado (laje do teto, viga do teto, laje do piso e viga do piso) gera uma pendência com o que deixou de ser conferido.

- [ ] **Step 1: testes que falham**

| Teste | Esperado |
|---|---|
| `SemPrumadaComRotaNaoAnalisa`, `SemPeDireitoNaoAnalisa`, `SemLajeNemAlturaInformadaNaoAnalisa`, `ForroAcimaDaLajeNaoAnalisa`, `SemContornoNaoAnalisa`, `ShaftMenorQueOsTubosNaoAnalisa`, `DestinoSemPavimentoDeBaixoNaoAnalisa`, `DestinoSemPeDireitoEmbaixoNaoAnalisa` | `MotivoParaNaoAnalisar` diz o que fazer, e `Executar` recusa com o mesmo texto |
| `PrumadaPresaENomeada` | `MotivoParaNaoAnalisar` nulo; `Executar` recusa citando o nome da prumada |
| `EntreforroQueNaoDaPartidaRecusaComOsNumeros` | DN 100 com entreforro de 150 mm e DN 150 com 200 mm: recusa com o nome da prumada, o entreforro, o necessário na saída (220 e 270 mm) e 10 mm por metro, sem "presa" |
| `SomaOsTrechosDeTodasAsPrumadas` | comprimento = soma dos trechos 1 + trecho 2 |
| `Trecho2UsaOMaiorDnEAMaiorDeclividade` | grupo DN 100 a 1% e DN 150 a 2%: trecho 2 com DN 150 a 2% |
| `OrdenaPorFaixaDepoisSobra` | 10,1 m com sobra 40 mm fica depois de 10,4 m com 90 mm e antes de 10,6 m com 200 mm |
| `MesmaEntradaMesmoResultado` | duas execuções e prismas embaralhados dão a mesma lista |
| `RemoveVizinhosDaMesmaFace` | nenhum par a menos de 500 mm na mesma face; no máximo 20 locais achados |
| `PontoDoUsuarioReprovadoFicaNaLista` | está em `Locais`, com o motivo e sem medidas, depois dos viáveis |
| `PontoDoUsuarioNaoSaiPorVizinhanca` | ponto a 100 mm de um local achado: os dois ficam |
| `SobraPequenaAvisa` | sobra 15 mm gera aviso; 20 mm não |
| `SemEstruturaLidaNaoEhConferido` | sem viga ou sem laje na EST: `Conferido` falso |
| `SemLajeUsaAAlturaInformada` | sem laje do teto, com 2900 informado: há locais, `Conferido` falso |
| `PendenciaDaLeituraMarcaOResultado` | `Conferido` falso e texto preservado |
| `DestinoInalcancavelDizQueEDestino` | destino livre, cercado por área sem tubo: `SemRota`, com `Referencia` "destino" |
| `DestinoSemEspacoEhRecusado` | destino inteiro dentro de área sem tubo: `MotivoParaNaoAnalisar` nulo; `Executar` recusa e cita o destino |
| `ValeODestinoMaisProximo` | dois destinos, um dentro de área sem tubo: rota até o outro |
| `AreaSemTuboValeNoPavimentoDeBaixo` | trecho 2 desvia da área; área só sem shaft não o afeta |
| `VentilacaoAvisaQueNaoFoiTracada` | aviso presente, comprimento sem ela |
| `EntreforroBaixoAvisaQuantoFalta` | entreforro de 170 mm e tubo de 110: aviso com 170, 220 e 10 mm por metro; nenhum local viável |
| `PartidaDeslocadaAvisa` | aviso com o nome da prumada |
| `PavimentoGrandeEmAteDezSegundos` | 30 × 30 m, 12 prumadas, 6 alturas de viga, com destino |

O teste de desempenho falha acima de 10 s; a meta nesta máquina é 3 s, porque o CI é mais lento.

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5: estudo de referência.** `EstudoDeReferenciaTests` lê os arquivos `referencia*.json` de `.local/shafts/`, já criados, com o esquema descrito em `.local/shafts/LEIA-ME.md`. Um atributo derivado de `FactAttribute` preenche `Skip` quando não há nenhum. O código do teste não cita nomes, pontos nem cotas do estudo. Asserções: todo local marcado `mantido` é viável; o marcado `reprovado` não é aprovado pela análise, e a busca do trecho 2 (`BuscaDeRotas.DoDestino` e `Ate` no retângulo do ponto) dá `SemQueda` ou `SemRota`. A segunda conferência existe porque um motivo geométrico vem antes da rota e esconderia a queda. Se uma falhar, parar e levar ao usuário a diferença entre o estudo e o cálculo, sem ajustar constante para passar.
- [ ] **Step 6:** `tools/verificar.ps1` completo. Esperado: todas as etapas APROVADA. A API nova entra em `tests/api-publica/referencia/` só na Tarefa 11, porque ainda muda nos PRs 2 e 3; acréscimo não reprova a comparação.
- [ ] **Step 7:** commit `feat(shafts): análise e ordem dos locais`.

**Portão do usuário:** mostrar os números do estudo de referência antes de seguir.

---

## PR 2 — Leitura do Revit e família

### Task 7: Leitor de vínculos e coletor

**Files:**
- Create: `src/TrichesMEP.Hidro/Revit/LeituraDeVinculos.cs`, `Revit/Shafts/FontesDoModelo.cs`, `PrismaDoElemento.cs`, `ColetorDoPavimento.cs`
- Modify: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/VigasDaPrevia.cs` (usa o leitor extraído)
- Test: `tests/nativo/shafts/` (sonda e LEIA-ME)

**Interfaces:**
- Consumes: `PavimentoLido`, `Prisma`, `CorpoImplantacao.Solidos` e `Envoltoria`.
- Produces:

```csharp
internal sealed class FonteDoModelo { string Id; string Nome; Document Documento; Transform ParaHost; ElementId Fase; bool Carregada; bool EmOpcaoSecundaria; }  // só leitura
internal static class LeituraDeVinculos
{
    // Percurso, fase e exclusão de sobreposição que hoje estão em VigasDaPrevia.VerFonte.
    internal static IReadOnlyList<FonteDoModelo> Fontes(Document doc, View vista, Func<Element, bool> opcaoAtivaNoModelo);
    internal static bool NaFase(Element elemento, ElementId fase);
}
internal enum PapelDaFonte { Arq, Est, ArqEEst, Ignorar }
internal static class FontesDoModelo { internal static PapelDaFonte Sugerir(FonteDoModelo fonte); }
internal sealed class LeituraDoPavimento { PavimentoLido Pavimento; IReadOnlyList<string> Pendencias; }  // só leitura
internal static class ColetorDoPavimento
{
    internal static IReadOnlyList<Level> Pavimentos(Document doc);
    internal static LeituraDoPavimento Ler(Level nivel, Level acima, IReadOnlyDictionary<FonteDoModelo, PapelDaFonte> papeis);
}
```

- [ ] **Step 1:** extrair `LeituraDeVinculos` e fazer `VigasDaPrevia` usá-la. O One Click passa em `opcaoAtivaNoModelo` a regra de hoje (a opção das peças escolhidas); Analisar Shafts passa `IsPrimary`. `EmOpcaoSecundaria` se propaga aos vínculos filhos, e os textos de pendência não mudam.
- [ ] **Step 2:** compilar a solução e rodar Core, Loader e add-in. Esperado: mesmos resultados de antes. Esses testes não exercitam `VigasDaPrevia` com vínculo; com autorização, rodar numa cópia descartável o mesmo One Click antes e depois da troca e comparar interferências, pendências e folga. Sem autorização, registrar "não testado".
- [ ] **Step 3:** implementar `PrismaDoElemento`: contorno e furos da face horizontal inferior quando ela é plana; senão, envoltória em planta com fundo mínimo, topo máximo e aviso. Arco vira cordas com flecha de 0,1 a 5 mm: em contorno mais fino que isso, `GeradorDeCandidatos` não acha face. O prisma de porta e janela é o retângulo do vão na parede, com o lado maior ao longo dela e sem a folha aberta; vão mais estreito que a espessura da parede é limite conhecido, porque a frente dele sai virada para o lado errado.
- [ ] **Step 4:** implementar coletor e papéis conforme "Leitura do modelo" da spec: modelo genérico classificado pelo tipo IFC, sem tipo vira `NaoClassificado` com pendência, elemento ilegível vira pendência com id e fonte, vínculo descarregado vira pendência, opção secundária fica fora com aviso. Parede cortina, seus painéis e suas portas entram como `PortaOuJanela`, nunca como apoio: sem isso, o melhor local fica na frente do vidro. Cada prisma tem referência própria, também quando um elemento gera mais de um. Nível sem laje nem piso próprios, como marca de acabamento no meio do pavimento, não conta em `Pavimentos`.
- [ ] **Step 5:** escrever a sonda de leitura, que cria um documento em memória e o fecha sem salvar, com os casos `lajes-em-dois-niveis`, `viga-inclinada`, `furo-na-laje`, `forro-parcial`, `vinculo-girado` e `vinculo-descarregado`. Cada um compara cotas com tolerância de 1 mm.
- [ ] **Step 6:** pedir autorização e rodar a sonda. Esperado: seis casos aprovados. Sem autorização, registrar "não testado" no LEIA-ME.
- [ ] **Step 7:** commit `feat(shafts): leitura do pavimento e dos vínculos`.

### Task 8: Família e pacote

**Files:**
- Create: `src/TrichesMEP.Hidro/familias/Shaft_Sugerido_TrichesMEP.rfa`, `src/TrichesMEP.Hidro/Revit/Shafts/FamiliaShaft.cs`
- Modify: `.gitignore`, `src/TrichesMEP.Hidro/TrichesMEP.Hidro.csproj`, `tools/empacotar.ps1`, `tools/instalar.ps1`
- Test: `tests/ferramentas/empacotar.tests.ps1`, `instalar.tests.ps1`, `scripts.tests.ps1`

**Interfaces:**
- Produces:

```csharp
internal static class FamiliaShaft
{
    internal const string Nome = "Shaft_Sugerido_TrichesMEP";
    internal static readonly Guid Largura, Profundidade, Altura, Codigo, Prumadas, ComprimentoDaRota,
        VigasNoCaminho, SobraDeQueda, Situacao, Observacoes;          // GUIDs dos parâmetros compartilhados
    internal static FamilySymbol CarregarSeFaltar(Document doc);       // exige transação aberta; nunca substitui
    internal static IReadOnlyList<ShaftExistente> Existentes(Document doc, Level nivel);
}
```

- [ ] **Step 1:** testes de script que falham: `.rfa` aceito só em `familias\`; recusado em `ui\`, na raiz e com espaço no nome; pacote sem a família é recusado.
- [ ] **Step 2:** ajustar os dois scripts, o csproj (`familias\*.rfa`, `PreserveNewest`) e o `.gitignore` (`!src/TrichesMEP.Hidro/familias/*.rfa`). Rodar os três testes de script. Esperado: tudo passa.
- [ ] **Step 3:** com autorização do usuário e o Revit aberto por ele, criar a família pela skill `revit-families`, conforme a seção "Família" da spec. Origem no centro do retângulo, no piso; largura no eixo X. Verificar flexão com 210 × 210 × 2400, 530 × 210 × 3000 e 1500 × 400 × 6000.
- [ ] **Step 4:** implementar `FamiliaShaft` com os GUIDs da família. Situação vazia ou desconhecida conta como Sugerido.
- [ ] **Step 5:** compilar, rodar as suítes e commit `feat(shafts): família de shaft sugerido no pacote`.

**Portão do usuário:** aprovar a aparência da família em planta e em 3D.

---

## PR 3 — Uso no Revit

### Task 9: Prévia, janela e sessão

**Files:**
- Create: `Revit/Shafts/PreviaShafts.cs`, `Revit/Shafts/SessaoShafts.cs`, `Janelas/JanelaShafts.cs`, `Comandos/AnalisarShafts.cs`
- Modify: `Comandos/{ConectarPrumada,DiagnosticoRede,EstudosPreliminares,OneClickModelling,TracarRamal,VentilarRamal}.cs`, `Comandos/FerramentasMep/ExecucaoDeFerramenta.cs`, `Revit/ModelagemHidrossanitaria/{SessaoImplantacao,SessaoTracadoRamal}.cs`
- Test: `tests/TrichesMEP.Hidro.Tests/IsolamentoDeSessoesTests.cs`, `JanelaShaftsTests.cs`

**Interfaces:**
- Consumes: Tarefas 6, 7 e 8; `ServidorDaPrevia`.
- Produces:

```csharp
internal sealed class SessaoShafts : IExternalEventHandler, IDisposable
{
    internal static void Iniciar(UIApplication aplicacao);
    internal static void EncerrarSeAtiva();
}
internal enum AcaoDaJanelaShafts { SelecionarPrumadas, AdicionarPonto, SelecionarArea, Analisar, CancelarCalculo, MeuPonto, Inserir, Fechar }
internal sealed class EscolhasDoUsuario   // só leitura
{
    Level Analisado; Level Acima; Level Abaixo;
    IReadOnlyDictionary<FonteDoModelo, PapelDaFonte> Papeis;
    IReadOnlyList<PrumadaDeEntrada> Prumadas;
    AlturasInformadas AlturasDoAnalisado; AlturasInformadas AlturasDoAbaixo;
    DimensoesDoShaft Dimensoes; double DescidaDaCurvaMm;
}
internal sealed class JanelaShafts : Window
{
    internal event Action<AcaoDaJanelaShafts> Pedido;
    internal void MostrarAlturas(AlturasDoPavimento analisado, AlturasDoPavimento abaixo);
    internal void MostrarResultado(ResultadoDaAnalise resultado);
    internal void MostrarDesatualizado();
    internal EscolhasDoUsuario Escolhas { get; }       // o que foi digitado ou escolhido, já validado
    internal IReadOnlyList<LocalAnalisado> Marcados { get; }
}
```

- [ ] **Step 1: testes que falham.** Em `IsolamentoDeSessoesTests`, cada comando da lista exige também `SessaoShafts.EncerrarSeAtiva()`; `EstudosPreliminares.cs` entra na lista; `AnalisarShafts.cs` exige encerrar as outras duas antes de `SessaoShafts.Iniciar(`. Em `JanelaShaftsTests`:
  - `SemPeDireitoAnalisarFicaDesligado`;
  - `NaoConferidoApareceEmCadaLinha`;
  - `LinhaMostraComprimentoVigasESobra` ("12,4 m", "0 vigas", "sobra 15 cm");
  - `ReprovadoEJaInseridoNaoPodemSerMarcados`;
  - `DesatualizadoDesligaInserir`.
- [ ] **Step 2:** rodar os testes do add-in. Esperado: falham os novos.
- [ ] **Step 3:** implementar a janela da seção "Uso" da spec, em coluna única, com os três níveis e o papel de cada fonte corrigíveis, lista ordenável por qualquer coluna, com nomes de automação nos campos e uso completo pelo teclado.
- [ ] **Step 4:** implementar a sessão:
  - toda chamada ao Revit passa pelo `ExternalEvent`;
  - o cálculo roda em `Task.Run` sobre o `PedidoDeAnalise`, e a volta passa pelo `Dispatcher` da janela;
  - `DocumentChanged` marca o resultado como desatualizado, salvo a transação da própria inserção;
  - `DocumentClosing`, troca de vista e `Dispose` cancelam o cálculo e removem a prévia;
  - log com `inicio`/`fim`, tempo de leitura e de cálculo, e contagens.
- [ ] **Step 5:** implementar a prévia: retângulo verde do shaft, rotas do trecho 1 cheias e do trecho 2 tracejadas, só do local selecionado.
- [ ] **Step 6:** rodar os testes do add-in e a suíte inteira. Esperado: tudo passa.
- [ ] **Step 7:** commit `feat(shafts): janela, prévia e sessão`.

O caso nativo `fechar-calculando` fica no roteiro da Tarefa 11, quando o botão existe.

### Task 10: Inserção

**Files:** Create `Revit/Shafts/InsercaoDeShafts.cs`, `src/TrichesMEP.Hidro.Core/Shafts/CodigoDeShaft.cs`; Modify `SessaoShafts.cs`; Test `CodigoDeShaftTests.cs`, `tests/nativo/shafts/`

**Interfaces:**
- Produces:

```csharp
public static class CodigoDeShaft { public static IReadOnlyList<string> Proximos(IEnumerable<string> emUso, int quantidade); }
internal static class InsercaoDeShafts
{
    internal const string Grupo = "TrichesMEP Hidro: Inserir shafts";
    internal static IReadOnlyList<ElementId> Inserir(Document doc, Level nivel, AlturasDoPavimento alturas,
        IReadOnlyList<LocalAnalisado> locais, PedidoDeAnalise pedido, ResultadoDaAnalise resultado);
}
```

- [ ] **Step 1: testes que falham:** sem nenhum em uso, `SH-01`, `SH-02`; com `SH-01`, `SH-03` e `X`, os próximos três são `SH-02`, `SH-04`, `SH-05`; depois de `SH-99`, `SH-100`.
- [ ] **Step 2:** implementar `CodigoDeShaft`. Rodar o filtro. Esperado: tudo passa.
- [ ] **Step 3:** implementar a inserção num `TransactionGroup` com `Assimilate`. Altura = fundo da laje − piso acabado no centro. "Não conferido" e os avisos vão para Observações. Qualquer falha desfaz o grupo e mostra que o modelo não foi alterado.
- [ ] **Step 4:** acrescentar à sonda os casos `inserir-dois`, `um-ctrl-z` e `falha-desfaz-tudo`. Rodar com autorização. Esperado: três aprovados.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): insere os locais marcados`.

### Task 11: Faixa, documentação e homologação

**Files:**
- Modify: `src/TrichesMEP.Hidro/faixa.json`, `src/TrichesMEP.Hidro.Loader/faixa-padrao.json`, `Proxies.cs`, `tools/empacotar.ps1`, `tests/TrichesMEP.Hidro.Loader.Tests/FaixaDefTests.cs`, `tests/api-publica/referencia/` (acréscimos do Core e a contagem no README dela), `README.md`, `CHANGELOG.md`, `docs/HOMOLOGACAO.md`
- Create: `docs/ANALISAR-SHAFTS.md`, `src/TrichesMEP.Hidro/Icons/analisar-shafts_{16,32,128}.png`

- [ ] **Step 1: testes que falham.** `FaixaDefTests` espera `EstudosPreliminares, AnalisarShafts, TracarRamal, OneClickModelling, Ventilacao, FerramentasMep, CriarJuncoes`.
- [ ] **Step 2:** acrescentar o botão grande, texto `Analisar\nShafts`, painel Estudos Preliminares, comando `TrichesMEP.Hidro.Comandos.AnalisarShafts`, dica "Escolha as prumadas e as áreas na planta. A ferramenta sugere locais junto a pilar ou parede e mede rota, vigas e queda. Só altera o modelo em Inserir marcados."; o proxy `Cmd_AnalisarShafts`; e a nova sequência no `empacotar.ps1`.
- [ ] **Step 3:** ícone pelo processo de `docs/ICONES.md`. **Portão do usuário:** aprovar a arte. Sem ela, o PR fica em rascunho.
- [ ] **Step 4:** guia curto, README, CHANGELOG em `[Não lançado]` e roteiro em `docs/HOMOLOGACAO.md` com: vínculo RVT, vínculo IFC, vínculo descarregado, sem forro, `fechar-calculando`, inserção, um Ctrl+Z, nova análise, abrir outro comando com a sessão aberta, e comando Laje do TrichesMEP ignorando a família.
- [ ] **Step 5:** `tools/verificar.ps1` completo. Esperado: todas as etapas APROVADA.
- [ ] **Step 6:** commit `feat(shafts): botão Analisar Shafts`.

**Portão do usuário:** instalar o pacote de revisão com o Revit fechado e `-AtualizarLoader`, e rodar o roteiro numa cópia descartável.

## Fora deste plano

Tudo o que a spec lista em "Não objetivos" e "Fica para depois", mais release e mudança de versão.
