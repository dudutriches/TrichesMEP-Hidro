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
| Quanto o forro do pavimento analisado baixa na segunda busca | 300 mm |
| Folga entre tubos e nas bordas do shaft | 50 mm |
| Célula da grade | 100 mm |
| Alcance da grade em volta das prumadas | 100 m |
| Passo dos candidatos na face | 250 mm |
| Recuo na frente de porta e janela | 600 mm |
| Sugestões por face de apoio na lista | 1 |
| Encosto de Meu ponto | 300 mm |
| Apoio do pavimento de baixo, da borda do shaft sem destino | até 100 mm |
| Espessura da parede leve que conta como fina | até 60 mm |
| Parte que conta inteira na escolha da parede da porta | 40 mm ou mais na espessura |
| Recuo do contorno da vaga, de cada lado | 20 mm |
| Menor lado da vaga | 800 mm ou mais |
| Piso ou laje que faz do nível um pavimento | 10 m² ou mais |
| Do nível ao topo desse piso, e à base da vaga | até 500 mm |
| Entre dois pavimentos | 1500 mm ou mais |
| Da ponta de cima da prumada ao nível de cima, sem aviso | até 100 mm |
| Busca de célula livre para a prumada | 500 mm, pelo caminho |
| Laje mais próxima em abertura | 1000 mm |
| Forro ou piso acabado mais próximo, sob parede | 300 mm |
| Faixa junto à borda de laje ou viga que conta como dentro | menos de 50 mm |
| Recuo de contato: encostar não é sobrepor | 1 mm |
| Ganho mínimo de altura, de sobra ou de quanto o eixo pode baixar, para guardar uma chegada mais longa | 10 mm |
| Diferença de comprimento que a grade não distingue | 200 mm |
| Faixa de comprimento na ordem | 500 mm |
| Sobra que gera aviso | menor que 20 mm |
| DN mínimo do desvio | 100 |
| Declividade máxima do desvio, a do subcoletor e do coletor na NBR 8160 (4.2.5.2) | 5% |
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
  RegrasDaLeitura.cs  ContornosEmPlanta.cs  ContornoEmCordas.cs  VaoNaParede.cs
  AlturasInformadas.cs  AlturasDoPavimento.cs
  PerfilDaRota.cs  Rota.cs  GradeDeRotas.cs  BuscaDeRotas.cs  FilaDeChegadas.cs
  ObstaculosDoTubo.cs  SaidasDaPrumada.cs  QuinasNoPasso.cs  PontaDaRota.cs  MontagemDaRota.cs
  PrumadaDeEntrada.cs  PrumadasDaSelecao.cs  DimensoesDoShaft.cs
  LocalDeShaft.cs  VerificacaoDoLocal.cs  FaceDeApoio.cs  GeradorDeCandidatos.cs
  PedidoDeAnalise.cs  ResultadoDaAnalise.cs  AnaliseDeShafts.cs  LocalEmAnalise.cs  PendenciasDaAnalise.cs
  EstadoDeShafts.cs  TextoDeShafts.cs  CodigoDeShaft.cs  ShaftAInserir.cs   janela e família
src/TrichesMEP.Hidro/Revit/LeituraDeVinculos.cs
src/TrichesMEP.Hidro/Revit/Shafts/
  FontesDoModelo.cs  ColetorDoPavimento.cs  LeitorDoPavimento.cs
  ElementoDoModelo.cs  PrismaDoElemento.cs  NotasDaLeitura.cs
  FamiliaShaft.cs  InsercaoDeShafts.cs  InsercaoPelaJanela.cs
  SessaoShafts.cs  PedidoDaSessao.cs  EscolhaNaVista.cs  CalculoDeShafts.cs  PreviaShafts.cs
src/TrichesMEP.Hidro/Janelas/JanelaShafts.cs  EscolhasDoUsuario.cs  e os blocos da janela
src/TrichesMEP.Hidro/Comandos/AnalisarShafts.cs
src/TrichesMEP.Hidro/familias/Shaft_Sugerido_TrichesMEP.rfa
familias/desenvolvimento/                                   especificação e construtor da família
tests/TrichesMEP.Hidro.Core.Tests/Shafts/   um arquivo por classe + PredioFicticio.cs
tests/nativo/shafts/                                        sonda da leitura e da inserção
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

public enum CategoriaDoPrisma { Laje, Viga, Pilar, ParedeEstrutural, ParedeLeve, Piso, Forro, PortaOuJanela, Escada, NaoClassificado, LajeSuposta }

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
- `SobOTeto` é verdadeiro dentro do contorno externo de uma laje do teto ou a menos de 50 mm de uma laje ou viga do teto, porque a EST pode modelar a laje em painéis entre vigas. Num canto reentrante do prédio, girado em relação à grade, o eixo de um passo reto pode passar até 85 mm fora da laje, e não só os 50 mm da faixa (medido: até 77 mm, em 12 de 116 mil rotas). Já era assim antes. Sem laje do teto lida, vale o que a ARQ mostra do prédio: um piso acabado ou forro no ponto ou a até 300 mm dele, porque os dois param na face da parede. Sem nenhum deles, é sempre verdadeiro. `SobreOPiso` repete a regra com a laje do piso e, sem ela, com o piso acabado.
- As classes copiam as listas recebidas. `ArgumentException` em contorno ou furo inválido, altura não finita, `topo <= fundo` ou `nível acima <= nível`; `ArgumentNullException` em região nula. A mensagem do `Prisma` traz a referência do elemento.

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
| `VaoEntrePaineisFicaSobOTeto` | dois painéis de laje com viga de 200 mm entre eles; ponto na viga; pontos a 40, 50 e 60 mm da fachada, por fora | verdadeiro; verdadeiro; falso; falso |
| `SemLajeOPredioEhOPisoEOForro` | planta em L sem laje lida, com piso e forro nas duas alas; ponto a 300 mm do piso; ponto no canto vazio | verdadeiro; falso; o mesmo em `SobreOPiso` só com o piso |
| `OrdemDaEntradaNaoMudaAsListas` | elementos embaralhados | mesmas listas |
| `RecusaEntradaInvalida` | contorno de 2 pontos, topo abaixo do fundo, `Da(Laje)` | `ArgumentException` em cada um |
| `PrismaRecusadoDizQualElemento` | elemento "F7" com o topo igual ao fundo; depois, com região nula | `ArgumentException`; `ArgumentNullException`; as duas mensagens trazem "F7" |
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
    public AlturasInformadas(double? peDireitoMm, double? alturaAteALajeMm, bool peDireitoEmTodoOPavimento, bool lajeEmTodoOPavimento);
    // um getter público por parâmetro
    public static bool TentarLerMetros(string texto, out double mm);   // aceita de 0,50 a 20,00 m
    public static string OQueDigitar { get; }   // o pedido do campo recusado, com esses dois limites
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
- **Informado:** fundo da laje = piso acabado + altura até a laje; topo do forro = piso acabado + pé-direito + 50. `peDireitoEmTodoOPavimento` e `lajeEmTodoOPavimento` fazem o valor informado vencer o lido, cada uma só na sua altura: corrigir o forro não troca a laje lida.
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
| `InformadoVenceEmTodoOPavimento` | forro inteiro; 2600 com `peDireitoEmTodoOPavimento`; depois, 2900 com `lajeEmTodoOPavimento` | topo 2650 `Informada` e laje 3000 `Lida`; depois, topo 2550 `Lida` e laje 2900 `Informada` |
| `PeDireitoEmTodoOPavimentoNaoTrocaALajeLida` | laje com fundo 2800 em x > 5000; pé-direito 2600 com a opção e altura até a laje 3000 sem ela | em x 8000, topo 2650 `Informada` e laje 2800 `Lida` |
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
- [ ] **Step 3:** implementar numa passada: `eixo = SemRuido(min(eixo − Δd × i, eixoMaximo))`, para a cota do pavimento não mudar a rota; `sobra = min(sobra, eixo − eixoMinimo)`. O primeiro ponto também passa pelo limite máximo.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): sobra de queda ao longo da rota`.

### Task 4: Grade e busca de rotas

**Files:** Create `Rota.cs` (`Rota`, `SituacaoDaBusca`, `ResultadoDaBusca`), `GradeDeRotas.cs`, `BuscaDeRotas.cs`, `FilaDeChegadas.cs`, `ObstaculosDoTubo.cs`, `QuinasNoPasso.cs`, `SaidasDaPrumada.cs`, `PontaDaRota.cs`, `MontagemDaRota.cs`; Test `BuscaDeRotasTests.cs`, `FolgaNaRotaTests.cs`, `ChegadaAoShaftTests.cs`, `CurvasDaRotaTests.cs`, `RotasSorteadasTests.cs`

Referência: `.local/shafts/Rota.cs` (fora do git) tem o Dijkstra de 8 vizinhos do estudo, sem cortar quina de obstáculo. A penalidade por faixa e os números do estudo não vêm.

**Interfaces:**
- Consumes: `PavimentoLido`, `AlturasDoPavimento`, `RegiaoEmPlanta`, `PerfilDaRota`.
- Produces:

```csharp
public sealed class Rota   // construtor público com todos os campos
{
    public IReadOnlyList<Ponto> Pontos { get; }           // Z = eixo do tubo; sem os pontos alinhados em planta e na mesma queda
    public double ComprimentoMm { get; }                  // em planta
    public double SobraMm { get; }                        // negativa quando a rota só passa com o forro mais baixo
    public IReadOnlyList<string> Vigas { get; }           // estrutura sob a qual a rota passa, na ordem, sem repetir
    public IReadOnlyList<string> ParedesAtravessadas { get; }
}
public sealed class GradeDeRotas
{
    internal const double FolgaDeObstaculoMm = 30;
    public GradeDeRotas(PavimentoLido pavimento, AlturasDoPavimento alturas, IReadOnlyList<RegiaoEmPlanta> areasSemTubo,
        IReadOnlyList<Ponto> prumadas, double diametroExternoMm, double descidaDaCurvaMm, double rebaixoDoForroMm = 0);   // prumadas: centro da área coberta
}
public sealed class BuscaDeRotas
{
    // Percorre a grade uma vez; Ate consulta cada local.
    public static BuscaDeRotas DaPrumada(GradeDeRotas grade, Ponto prumada, double declividadePercentual, CancellationToken cancelar);
    public static BuscaDeRotas DoDestino(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos, double declividadePercentual, CancellationToken cancelar);
    public bool TemPartida { get; }
    public bool PartidaDeslocada { get; }
    public double DaPrumadaAPartidaMm { get; }            // pelo caminho, da prumada ao centro da célula de partida; zero na busca do destino
    public ResultadoDaBusca Ate(IReadOnlyList<Ponto> retanguloDoShaft);                                    // um tubo só, no centro
    internal ResultadoDaBusca Ate(LocalDeShaft shaft, IReadOnlyList<PrumadaDeEntrada> prumadas);          // qualquer lugar do tubo na fila
    // As perguntas das recusas da Tarefa 6, com a mesma regra da partida e sem percorrer a grade:
    internal static bool PrumadaTemPartida(GradeDeRotas grade, Ponto prumada);
    internal static bool DestinoTemPartida(GradeDeRotas grade, IReadOnlyList<RegiaoEmPlanta> destinos);
}
public enum SituacaoDaBusca { ComRota, SemRota, SemQueda }
public sealed class ResultadoDaBusca { public SituacaoDaBusca Situacao { get; } public Rota Rota { get; } }   // Rota nula sem rota
```

**Limites de cada célula de 100 mm**, com `alcance = diâmetro/2 + 30`, medidos no centro da célula. O resto do tubo tem a conta dele, abaixo:
- Eixo mínimo = `TopoDoForro(centro, alcance) + alcance`. Com `rebaixoDoForroMm`, o topo do forro desce esse tanto, aqui e nos obstáculos.
- Eixo máximo = `FundoDaLaje(centro, alcance) − alcance`, reduzido por cada obstáculo que cobre a célula (`Cobre(centro, alcance)`) e tem o topo acima do topo do forro: `fundo − alcance`. Os obstáculos são os de `EstruturaNoTeto`.
- Bloqueia a célula: eixo máximo menor que o mínimo; laje ou forro `Ausente`; área sem tubo ou escada modelada que cubra a célula com o mesmo alcance; centro fora de `SobOTeto`.
- A grade cobre as lajes e vigas do teto ou, sem laje lida, os pisos e forros, sempre até 100 m das prumadas. Um elemento perdido longe do prédio não a aumenta, e a 1% uma rota de 100 m já pediria 1 m de queda. O passo e a origem, múltipla de 100 mm, são os da amostra de `FaltaPeDireito`, para a posição das células não depender dos elementos.
- **Células de uma região** (o retângulo do shaft ou um destino): as livres com o centro nela ou na borda dela. Sem nenhuma, as livres com o centro a até uma célula (100 mm) dela: junto a pilar, a faixa livre de um shaft estreito pode cair entre dois centros. Encostada em estrutura, a região precisa de `diâmetro/2 + 30` de largura para ter sempre uma célula. O shaft tem, porque o tubo cabe nele; destino mais estreito que isso pode ficar sem nenhuma.

**O tubo fora dos centros** (auditoria, 24/12). A conta é uma só: a distância exata entre o segmento e a região (`RegiaoEmPlanta.DistanciaMm(de, ate)`), para tudo o que bloqueia ou limita a altura (`ObstaculosDoTubo`).
- **Entre dois centros** (`QuinasNoPasso`): só a quina de um obstáculo chega mais perto do tubo no meio do passo que nos dois centros. O passo com uma quina a menos de `alcance` fica com os limites dela e, sem altura, não existe. O tubo não desce no meio do passo: já entra nele na altura que o passo inteiro pede, e o forro da célula de montante vale até o fim. A folga fica inteira, e a sobra nunca passa da exata: onde o teto baixa ou o forro sobe, ela fica até a queda de um passo abaixo, de cada lado.
- **Da prumada à primeira célula** (`SaidasDaPrumada`): em linha reta ou com uma virada, a até 500 mm pelo caminho. O trecho guarda de cada obstáculo o `alcance` ou, do que já está mais perto da prumada, a distância que ela tem. De dentro de um obstáculo, sai uma vez só. De cada lado por onde o tubo sai, vale a célula mais próxima, e também cada outra a que ele chega com queda e que nenhuma das já escolhidas dispensa, pela regra da busca (`Chegada.Dispensa`).
- **Da última célula ao fim do tubo** (`PontaDaRota`): a reta até qualquer lugar do tubo na fila do shaft (`LocalDeShaft.Lugares`) ou até a borda do destino. A queda até onde o forro acaba sai da sobra. Da escada e da área sem tubo, no shaft mais justo, vale a distância do tubo à borda.

**Busca.** Cada chegada a uma célula guarda célula, chegada anterior, distância, eixo, piso (até onde o eixo pode baixar: o mínimo do último passo), sobra, direção e curvas. Uma chegada mais longa só fica se, contra cada uma das já guardadas na célula, ganhar mais de 10 mm de altura ou de sobra, ou tiver o piso mais de 10 mm mais baixo (`Chegada.Dispensa`). Com 10 mm, em 98.775 pares de prumada e shaft de 3.000 prédios sorteados, 7 de cada 10.000 saem sem queda com rota na própria grade, de até 13,2 mm de sobra; um ganho menor custa tempo e quase não acha rota nova. Nenhum dos três sozinho basta: contra o escoamento, o desvio de uma viga chega sempre mais baixo, mesmo com muito mais sobra; ao lado de um forro alto, quem já andou um passo fora dele chega mais baixo e com menos sobra, mas só ele pode descer para a viga seguinte. A distância não entra na conta porque a fila entrega primeiro a mais curta. A direção e as curvas só desempatam: não mudam se a rota cabe, nem o comprimento, nem a sobra.

```text
fila por distância crescente, eixo decrescente, sobra decrescente, curvas crescentes e célula crescente; no empate total, sai quem entrou primeiro
ao tirar uma chegada:
    se alguma guardada na célula tem eixo >= este − 10, sobra >= esta − 10 e piso <= este + 10: descarta
    guarda
    para cada vizinha livre v a que o tubo passa; a diagonal não corta o canto da fachada:
        entrada = min(eixo, máximo do passo)
        e = Avancar(entrada, passo, declividade, máximo do passo)
        s = min(sobra, entrada − mínimo daqui, e − mínimo do passo)
        se s >= 0: enfileira com sobra s e piso = mínimo do passo
```

A distância é um inteiro em centésimos de milímetro, para o empate ser exato. O eixo, a sobra e os limites da célula entram sem o ruído da conta (`Medida.SemRuido`), e o ganho de 10 mm é comparado com a tolerância de `Medida`: o mesmo pavimento dá as mesmas rotas em qualquer cota. A fila é um heap binário: `SortedSet` é lento para esse volume.

- **`DaPrumada`** parte das células de `SaidasDaPrumada`. Sem nenhuma, `TemPartida` é falso, e `PrumadaTemPartida` pergunta à mesma classe. `PartidaDeslocada` diz que, onde a prumada está, falta ao tubo a folga de 30 mm de algo que não deixa altura sobre o forro (pilar, parede estrutural, escada, área sem tubo, viga ou laje baixa demais). A distância inicial é a do caminho até o centro da célula, e o primeiro ponto da rota é a prumada. Eixo inicial = `FundoDaLaje(prumada) − diâmetro/2 − max(descidaDaCurva, 30)` ou, se for menor, o que o trecho deixa. Na partida, o que limita a altura só conta, no eixo e em `Vigas`, quando está a menos de `diâmetro/2` da prumada ou quando o trecho não se afasta dele, porque a prumada já desce ao lado. A partida também tem de caber: com o eixo abaixo do mínimo da célula dela, nenhuma chegada é viável, nem no próprio ponto.
- **`DoDestino`** roda a mesma busca de trás para a frente, a partir das células por onde o tubo chega aos destinos, com os limites trocados de sinal (máximo = `−eixoMinimo`, mínimo = `−eixoMaximo`, partida em `−eixoMinimo`). Assim, `−eixo` de uma chegada é o menor eixo com que o tubo pode sair dali. No shaft, o eixo de saída é `s = min(fundo da laje mais baixa sobre a fila − diâmetro/2 − max(descidaDaCurva, 30), o que a reta até a célula deixa) − queda dessa reta` ou, se for menor, o máximo do primeiro passo, que já vale ali. As vigas da célula e da reta contam em `Vigas`. A chegada é viável se `−eixo <= s`, e a sobra é `min(s + eixo, sobra)`. A rota sai na ordem do escoamento, do shaft ao destino.
- **`Ate`** olha as chegadas viáveis de todas as células do retângulo de onde o tubo alcança os lugares dele na fila. Com o forro mais baixo, só ficam as de maior sobra menos 20 mm por metro de rota, em degraus de 10 mm. Descarta as mais de 200 mm mais longas que a mais curta; das outras, vale a de maior sobra, em degraus de 10 mm; no empate, a célula mais próxima do centro e depois a ordem da fila: a mais curta, a mais alta, a de maior sobra e a de menos curvas. `SemRota`: nenhuma dessas células se liga à partida, mesmo sem olhar a queda. `SemQueda`: liga, mas nenhuma chegada é viável.
- A sobra final sai de `PerfilDaRota.Calcular` sobre a rota escolhida e tem de ser igual à da busca. A da `Rota` é essa menos o rebaixo da grade: vale contra o forro de hoje.
- `Vigas`: obstáculo com altura que cobre uma célula da rota, ou o trecho até a prumada ou o shaft, e tem o fundo abaixo do fundo da laje ali. `ParedesAtravessadas`: parede leve com o topo acima do topo do forro, cruzada pelo segmento entre duas células seguidas; uma parede de 90 mm cabe entre dois centros.

- [ ] **Step 1: testes que falham**, com DN 100 e externo 110, descida de 80 e 1%:

| Teste | Situação | Esperado |
|---|---|---|
| `RotaRetaMedeOComprimento` | (1000,1000) → (7000,1000) | 6000 ± 100; sobra 170 ± 1 |
| `DiagonalUsaPassosDe45` | (1000,1000) → (3000,3000) | 2828 ± 142 |
| `ContornaOPilar` | pilar entre os pontos | nenhum ponto da linha a menos de 85 mm do pilar |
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
| `ShaftEstreitoJuntoAEstruturaPrecisaDaFolgaDosDoisLados` | parede estrutural com a face de 3000 a 3095, de 5 em 5 mm; shaft de 400 × 170 encostado, de cada lado dela; depois, de 400 × 120 | `ComRota` nas 40 posições; `SemRota` nas 40, porque o tubo desceria a 5 mm da parede |
| `CentroNaBordaDaRegiaoConta` | destinos espelhados de 1000 × 1000, com a borda nos centros das células | 3000 mm nos dois |
| `DestinoEstreitoTemPartida` | destino de 40 mm de largura, entre dois centros | `TemPartida`; `ComRota` |
| `VigaQueRebaixaASaidaDoShaftConta` | `DoDestino`, com viga 2800 a 60 mm do centro da célula do shaft | primeiro eixo 2715; a viga em `Vigas` |
| `VoltaSemQuedaEhSemQueda` | `DoDestino`, viga 2725 de fachada a fachada | `SemQueda` |
| `DesvioDeMaisDe200NaoCompensa` | o caso de `VoltaPrefereODesvioFolgado`, com a viga a partir de x = 1600 | nos dois sentidos, 8905 ± 5 mm, sobra 16 ± 2 e a viga em `Vigas` |
| `ACotaDoPavimentoNaoMudaARota` | pavimento do nível Z − 3150 ao Z, com viga de fundo Z − 300 e forro de topo Z − 650; tubo de 160 a 2,5%, `DoDestino`; Z = 0, 3150, 31500 e 12345,678 | 3814,20 mm e sobra 82,5 nos quatro |
| `EstruturaAbaixoDoForroNaoBloqueia` | mureta de 1,10 m de fachada a fachada entre os pontos, como parede estrutural, pilar e não classificado | com rota, sem vigas, mesmo comprimento do pavimento livre |
| `PrumadaParteDeAte500mm` | prumada dentro de um pilar, com o centro livre mais próximo a 450 mm; depois, a 550 mm | parte dali, `PartidaDeslocada`, com 450 em `DaPrumadaAPartidaMm`; `TemPartida` falso |
| `AGradeVaiAte100mDaPrumada` | laje estreita de 150 m; shaft a 99,5 m e a 100,5 m da prumada | `SemQueda`; `SemRota` |
| `ChegadaMaisLongaSoFicaComMaisDe10mmDeGanho` | caminho reto sob uma viga e desvio de 11,5 m, que se juntam antes de um forro alto em que só o eixo do desvio cabe; desvio 11,9 mm, 10 mm exatos e 9,9 mm mais alto | `ComRota`; `SemQueda` nos outros dois |
| `ChegadaMaisLongaFicaSoPelaAltura` | o mesmo, com o desvio 77 mm mais alto e sobra quase igual à do caminho reto | rota pelo desvio, sem vigas, de 11.505 mm |
| `ChegadaMaisLongaFicaQuandoPodeBaixarMaisDe10mm` | forro alto até 270 mm antes de uma viga de fachada a fachada; depois de um passo ao longo dela, o eixo pode baixar 10,1 mm a mais e 10 mm exatos | `ComRota`; `SemQueda` |
| `NoEmpateValeACelulaMaisProximaDoCentro` | retângulo com cinco células; sobras das três mais curtas no mesmo degrau de 10 mm; depois, com a do centro um degrau abaixo | a do centro; vale a mais próxima do centro entre as do degrau mais alto |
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
    public double DiametroExternoDoDesvioMm { get; }   // do tubo do desvio, que também desce no shaft: o lido; sem ele, ou quando o desvio sobe de DN, DnDoDesvioMm + 10
    public double DeclividadePercentual { get; } // nunca abaixo de MinimoUsual(DnDoDesvioMm)
}
public sealed class DimensoesDoShaft
{
    public DimensoesDoShaft(double larguraMm, double profundidadeMm);
    public static DimensoesDoShaft Sugerir(IReadOnlyList<PrumadaDeEntrada> prumadas);
    public double DoTuboABordaMm(IReadOnlyList<PrumadaDeEntrada> prumadas);   // a menor, com os tubos em fila e centrados; negativa quando não cabem
    internal (double NaLarguraMm, double NaProfundidadeMm) DoTuboABordaPorDirecaoMm(IReadOnlyList<PrumadaDeEntrada> prumadas);   // uma por direção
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
    internal bool Coincide(IReadOnlyList<Ponto> retangulo);                  // o mesmo lugar, em qualquer apoio
    internal Ponto[] Recuado(double naLarguraMm, double naProfundidadeMm);   // o retângulo com as bordas recuadas para dentro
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
    public GeradorDeCandidatos(PavimentoLido analisado, PavimentoLido abaixo, bool comDestino,
        IReadOnlyList<RegiaoEmPlanta> areasSemShaft, IReadOnlyList<ShaftExistente> existentes, IReadOnlyList<PrumadaDeEntrada> prumadas);
    public IReadOnlyList<LocalDeShaft> Gerar(DimensoesDoShaft dimensoes);
    public LocalDeShaft DoUsuario(Ponto clique, DimensoesDoShaft dimensoes);
    public VerificacaoDoLocal Verificar(LocalDeShaft local);   // só os motivos geométricos
}
// em Medida: arredonda à sexta casa; a Tarefa 6 usa a mesma
internal static double SemRuido(double valor);
```

`abaixo` nulo significa que não há pavimento inferior. `areasSemShaft` recebe os dois tipos de área da spec e as vagas do modelo, com o contorno já recuado. O construtor recusa lista de prumadas vazia; `ShaftExistente` recusa retângulo inválido e cita o código do shaft; `LocalDeShaft` zera o Z do centro.

**Faces.** Vêm do contorno externo dos `Apoios` do pavimento. Vértice repetido ou alinhado não divide a face. A conta parte do vértice mais distante do primeiro, que é sempre um canto. Um vértice só sai se ele e todos os que saíram desde o último canto ficam a até 0,1 mm da linha entre esse canto e o próximo vértice. Medido sozinho, cada vértice de um arco de cordas curtas sairia, e um pilar redondo de muitos lados ficaria quase sem face. Face de até 0,1 mm não conta, porque não tem direção. O shaft fica do lado de fora, com a largura ao longo da face. Cada face é a de um elemento: parede partida em dois não soma comprimento. A parede leve de até 60 mm, chamada aqui de parede fina, não dá face para sugestão nem posição rente nas outras faces; só o Meu ponto encosta nela. A espessura é a largura do contorno na perpendicular ao lado mais longo: parede em L, em U ou em arco conta como grossa.

**Posições na face.** Só em face com comprimento para o shaft:
- as duas pontas;
- rente a cada impedimento que entra na faixa do shaft, de um lado e do outro, quando cabe na face;
- rente a cada lado de furo do impedimento que entra na faixa, do mesmo jeito: dentro do furo de uma área sem shaft ou de uma escada em anel, o shaft cabe;
- os múltiplos de 250 mm a partir do início da face que ficam a pelo menos 250 mm de toda posição rente.

A faixa tem duas medidas:
- ao longo da face, vai de 1 mm antes a 1 mm depois das pontas. A ponta em que a parede vizinha encosta conta como rente, e nenhum múltiplo de 250 fica colado nela. A posição que cai até 1 mm fora da face vale a ponta;
- na profundidade, é tudo o que `Verificar` conta como encostado naquele impedimento: do recuo à profundidade menos o recuo, com a tolerância de `ContornoImplantacao` a mais de cada lado.

Duas posições a menos de 0,9 mm uma da outra (o recuo de contato menos a tolerância) são uma só, porque nenhuma das duas bate no que limita a outra. Fica a ponta; entre duas rentes, a mais próxima do início da face.

Rente é a borda do shaft no limite do impedimento, que conta inteiro dentro da faixa, do primeiro ao último ponto. Ela encosta em área, escada, parede, pilar, shaft aprovado e frente de porta; em viga do piso e estrutura de baixo, avança o que `Verificar` aceita em cada direção: o avanço da largura entra na posição rente, e o da profundidade, na faixa. No tamanho sugerido, são 20 mm nos dois. Assim, todo vão livre em que o shaft cabe tem um local encostado em cada lado, menos dentro de um impedimento em U.

**Meu ponto.** As faces a até 300 mm são tentadas da mais próxima à mais distante. A distância é medida na perpendicular a partir da borda do retângulo centrado no clique e, ao longo da face, a partir do próprio clique; no empate, vem antes a de plano mais próximo e, no canto exato, aquela em que cabe mais do shaft. As distâncias são comparadas com `Medida.SemRuido`: o ruído da conta não escolhe a face. No empate completo (centro exato de pilar, eixo exato de parede, canto em que o shaft cabe igual nas duas faces), vale a ordem dos apoios e do contorno. Assim, um shaft comprido clicado além da ponta de um pilar não é puxado para ele. O retângulo encosta na face por fora, também quando o clique cai dentro do apoio. Em cada face, primeiro vem o retângulo centrado no clique, que desliza para caber (em face mais curta que o shaft, o centro só não passa das pontas dela); depois, as posições na face, da mais próxima do clique à mais distante, enquanto o clique estiver a até 300 mm da borda do shaft ao longo da face. Dessa lista, valem antes os lugares que cobrem o clique e depois os outros, na mesma ordem: sem isso, o shaft poderia ir para o outro lado da parede fina. Cobre o clique o lugar que o tem dentro ou a menos de 1 mm da borda, para valer também o clique preso na face ou no canto.

Sem face a até 300 mm, o ponto fica onde foi clicado, sem apoio, com a largura paralela à primeira face dessa mesma ordem, a qualquer distância. Sem apoio nenhum no pavimento, a largura segue o eixo X. A direção vem da face, e não de um eixo do modelo, para o mesmo prédio girado dar o mesmo resultado.

Fica o primeiro lugar que não sobrepõe obstáculo nem área sem shaft (a escada modelada também é uma), mesmo quando `Verificar` daria antes outro motivo, e que está à vista do clique: o segmento do clique ao centro do shaft não toca obstáculo, sem contar os que estão a menos de 1 mm do clique. Obstáculo é pilar, parede estrutural, parede leve de mais de 60 mm, não classificado ou shaft aprovado. Se todos os lugares sem obstáculo caem em área sem shaft, a área e a preferência por quem cobre o clique deixam de contar. Sem nenhum lugar sem obstáculo, fica o primeiro tentado, com o motivo. Só obstáculo e área deslocam o ponto: sobre viga ou na frente de porta, ele fica onde foi clicado e `Verificar` diz por quê.

**Motivos**, na ordem do enum; vale o primeiro. Encostar não é sobrepor: o retângulo das conferências é recuado 1 mm. Contra viga do piso e estrutura de baixo, o recuo cresce do avanço aceito, que é um por direção: a distância do tubo à borda (`DoTuboABordaPorDirecaoMm`) menos a folga do tubo (30), nunca negativo. Ao longo da largura, a distância é `(largura − soma dos diâmetros) / (tubos + 1)`; na profundidade, `(profundidade − maior diâmetro) / 2`. Um avanço até esse valor, inclusive, não impede a descida. No tamanho sugerido, são 20 mm nas duas direções; num shaft maior, mais; num mais justo, menos. `DoTuboABordaMm` é a menor das duas distâncias e serve à recusa de tamanho.

| Motivo | Regra |
|---|---|
| `ForaDaLaje` | algum dos cantos, meios de lado ou centro não está em `SobreOPiso` ou não está em `SobOTeto`: do lado de fora da fachada não há entreforro. O texto diz de qual das duas lajes; fora das duas, vale a do pavimento |
| `AreaSemShaft` | sobrepõe área sem shaft ou escada modelada, do pavimento ou do de baixo |
| `Obstruido` | sobrepõe pilar, parede estrutural, parede leve de mais de 60 mm, não classificado ou shaft `Aprovado`. O próprio apoio também é conferido: numa parede em U estreita, o outro braço obstrui |
| `PortaOuJanela` | sobrepõe o retângulo do vão estendido 600 mm para os dois lados, só na perpendicular ao lado maior |
| `VigaDoPiso` | sobrepõe viga de `VigasDoPiso` |
| `EstruturaAbaixo` | sobrepõe pilar, parede estrutural ou não classificado do pavimento de baixo |

Avisos: "Abertura existente na laje. Confira se ela está livre." quando algum dos nove pontos cai em furo; "Parede no pavimento de baixo: \<referência\>. Combine com a arquitetura." para parede leve; "Solto no ambiente: pede aval da ARQ" sem apoio; "Sobre parede fina: \<referência\>. Combine com a arquitetura." para cada parede leve de até 60 mm que o local sobrepõe; "Sem pilar nem parede embaixo: a prumada fica solta no pavimento de baixo. Marque um destino ou combine com a arquitetura." quando nenhum dos `Apoios` do pavimento de baixo fica a até 100 mm da borda do shaft, medidos em cada direção; a parede fina conta. Este aviso só sai sem destino, quando a prumada continua descendo, e com o pavimento de baixo lido. Ele não muda a ordem da lista. Shaft `Sugerido` preenche `JaInserido` só quando o retângulo dele coincide com o do local (`LocalDeShaft.Coincide`: cada canto de um a menos de 0,9 mm de um canto do outro). O que só sobrepõe deixa o local livre, com o aviso "Sobrepõe o shaft sugerido \<código\>. Se este local vale, marque o outro como Descartado." `Descartado` é ignorado.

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
| `RenteAoBracoDoUQuePassaDaPontaDaFace` | W1 e parede em U que abre para ela, com um braço em x 3000 a 3150 e o outro em x 4600 a 4750, além da ponta leste; e o mesmo U como área sem shaft; shaft 530 | bordas oeste: de 500 a 2720 como em `RenteAParedeVizinha` sem a W2, depois 3150, 3470, 3720 e 3970; só 2720 cai; clique (3300, 2250): caixa 3150 2150 3680 2360, com a parede e com a área |
| `ParedeFinaNaoDaPosicaoRente` | W1 e parede leve W8 de 45 mm, de topo nela (x 2400 a 2445, y 2150 a 5000), shaft 530 | as bordas oeste da W1 sozinha |
| `RenteAParedeInclinada` | W1 e uma parede a 45°, de contorno (2400, 2150), (2600, 2150), (3600, 3150), (3400, 3150), shaft 530 | os locais livres vizinhos dela vão de 1870,9 a 2400,9 e de 2809,1 a 3339,1 |
| `NichoEntrePilaresTemLocal` | W1 e dois pilares nela (x 1230 a 1530 e 2130 a 2430, y 2150 a 2350), shaft 530 no vão de 600 | no vão, bordas oeste 1530 e 1600, livres |
| `RenteAVigaDoPiso` | W1 e viga do piso em x 2000 a 2200, shaft 530 × 210, um tubo de 110 | o avanço na largura é (530 − 110) / 2 − 30 = 180: bordas oeste 1650 e 2020; nenhum local da face norte cai |
| `RenteAoFuroDaArea` | W1, shaft 530 × 210 e área sem shaft (0, 1900) a (5000, 3000) com furo (1500, 2150) a (2600, 2600) | na face norte de W1, só os locais com borda oeste 1500 e 2070 ficam livres; os outros caem por `AreaSemShaft` |
| `CliquePertoEncostaNaFace` | clique cujo retângulo fica a 200 mm da face | `Apoio` preenchido; retângulo encostado |
| `CliqueDentroDoPilarFicaPorFora` | clique no centro do pilar | retângulo fora do pilar, encostado |
| `CliqueLongeFicaSolto` | a 800 mm | `Apoio` nulo; aviso "Solto no ambiente: pede aval da ARQ" |
| `PontoSoltoSegueAFaceMaisProxima` | sem o pilar P1; parede de 2000 × 150 girada 0, 30 e 90 graus; clique a 800 mm da face norte dela | `Apoio` nulo; centro no clique; direção igual à da parede, a menos do sentido |
| `SemApoioOPontoSoltoSegueOEixoX` | sem o pilar P1 e sem parede | `Apoio` nulo; direção (1, 0) |
| `CliqueAlemDaPontaDaFaceFicaSolto` | shaft de 1170 mm, clique a 100 mm do plano da face e 500 mm além da ponta do pilar | `Apoio` nulo |
| `CliqueNoCantoEncostaNasDuasParedes` | W1 e W2 em T: clique (2620, 2210) com largura 210 e com 1170; clique (2480, 2210), sobre W2, com 210 | caixas 2550 2150 2760 2360, 2550 2150 3720 2360 e 2550 2150 2760 2360, no apoio W1 e livres |
| `CliqueNoCantoExatoUsaAFaceEmQueCabe` | clique (4500, 2150), canto de W1; shaft 1170; contorno de W1 começando em cada canto, nos dois sentidos | caixa 3330 2150 4500 2360, livre |
| `CliqueAlemDaPontaUsaAFaceDoSeuLado` | parede de 1500 × 90 (x 0 a 1500, y 0 a 90) e não classificado que tapa o topo dela (x 1600 a 1900, y −300 a 390), girados 0, 17, 45, 73 e 200 graus; cliques em x 1550 e y 20, 42, 48 e 70; shaft 210 | centro (1395, −105) nos dois primeiros e (1395, 195) nos outros, livres |
| `PilarDeMuitosLadosTemFaceEmTodaAVolta` | pilar redondo de 2.000 lados, com raio 150 e 30; em 8 direções, clique a 50 mm da superfície | apoio P1, livre |
| `LascaNaoDerrubaOGerador` | parede (3000, 6000), (6000, 6000), (4500, 6000,05) e porta (1000, 7000), (1900, 7000), (1500, 7000,05) | o construtor e `Gerar` não falham |
| `ContornoDeMuitosLadosNaoFalha` | vão redondo de 360 lados e raio 150 no eixo de W1, em x 2500; pilar igual, com clique a 50 mm dele | o local da face norte de W1 com borda oeste 2220 sai `PortaOuJanela`; o clique encosta no pilar, livre |
| `CliqueLivreNaoDesliza` | W1 e W2 em T, clique (2690, 2210), shaft 210 | caixa 2585 2150 2795 2360: sobram 35 mm até W2 e o ponto fica |
| `CliqueJuntoAPilarSalienteUsaAParede` | W1 e pilar nela (x 1230 a 1530, y 2150 a 2350); clique (1590, 2250), mais perto da lateral de 200 mm do pilar; shaft 530 | apoio W1, caixa 1530 2150 2060 2360, livre |
| `CliqueSobreVigaDoPisoNaoDesliza` | W1 e viga do piso em x 2000 a 2200, clique (2100, 2210), shaft 530 | caixa 1835 2150 2365 2360, `VigaDoPiso` |
| `MeuPontoTentaAntesOsLugaresQueCobremOClique` | W1 e parede leve W8 de 45 mm ao longo dela, a 125 mm (y 1830 a 1875); shaft 500 × 200; cliques (2500, 1890) e (2500, 1830) | o primeiro, entre as duas: caixa 2250 1800 2750 2000, no apoio W1, com o aviso da W8. O segundo, na face sul da W8: caixa 2250 1630 2750 1830, no apoio W8, sem aviso. Os dois livres |
| `ParedeFinaNaoEscondeOClique` | W1 e W8 em x 650 a 695, y 2150 a 5000; clique (560, 2200); shaft 530 | caixa 500 2150 1030 2360, livre, com o aviso da W8 |
| `MeuPontoPulaOLugarEmAreaSemShaft` | W1 e área sem shaft, ou escada, de x 2600 a 5000; e área de x 2440 a 2550; clique (2500, 2250); shaft 530 | caixa 2070 2150 2600 2360, rente à área ou à escada; com a área estreita, 2550 2150 3080 2360; livres |
| `SemLugarForaDaAreaMeuPontoFicaNoPrimeiroSemObstaculo` | as paredes de `MeuPontoTentaAntesOsLugaresQueCobremOClique`, todas dentro de uma área sem shaft; clique (2500, 1890) | caixa 2250 1630 2750 1830, `AreaSemShaft` |
| `CliqueNaoAtravessaParede` | parede em U com 150 mm entre os braços, clique entre eles, em (3000, 2215); shaft 530 | caixa 2735 2150 3265 2360, `Obstruido` pela própria parede, embora o lado de fora esteja livre |

Mais um teste por motivo geométrico, nomeado `Descarta<Motivo>`, com o motivo e a referência, e estes de contraste: `LadoDeForaDaFachadaEhForaDaLaje` (laje do piso maior que a do teto, parede na borda da laje do teto: os locais de fora caem, os de dentro ficam), `AberturaExistenteSoAvisa`, `LajeEmPaineisNaoDescarta`, `LajeDoPisoMenorQueADoTetoDeixaForaDaLaje` (o local fora da laje do piso cai), `ReentranciaMaisEstreitaQueOShaftEhForaDaLaje` (os quatro cantos sobre a laje e o meio de um lado fora dela), `ParedeLeveAbaixoSoAvisa`, `ParedeLeveAbaixoAte20mmNaoAvisa` (a que entra 15 mm sob o shaft não avisa; 25 mm avisa), `SemApoioAte100mmEmbaixoSoAvisa` (pilar P1 só no pavimento de baixo e shaft solto de 210 × 210: com a borda a 100 mm dele não avisa, a 101 mm avisa, na largura e na profundidade; com destino ou sem pavimento de baixo, não avisa), `ParedeFinaEmbaixoContaComoApoio` (parede leve de 45 mm a 100 mm da borda), `ParedeBaixaEmbaixoNaoContaComoApoio` (parede de baixo que para antes de 2/3 da altura: avisa), `ParedeLeveDeAte60mmSoAvisaENaoGeraLocal` (parede que entra 10 mm no local: a leve de 60 mm deixa livre, com o aviso, também com 1100 mm de altura, e nenhum local encosta nela; a leve de 61 mm e a estrutural de 45 mm dão `Obstruido`), `EspessuraDaParedeContaNaPerpendicularAoLadoMaisLongo` (60 mm girada 30°, e 100 × 60 mm com um vértice no meio dos lados maiores, são finas; em L, com braços de 45 mm, é grossa), `PortaA601NaoDescarta` (a 599 mm cai, a 601 mm passa), `AoLadoDaPortaNaoDescarta` (os testes de porta, com ela ao longo de X e de Y), `PilarRenteAParedeNaoObstrui`, `ApoioEmUObstrui` (150 mm entre os braços: os locais das faces internas caem, com a referência da própria parede), `VigaDoPisoAte20mmNaoDescarta` e `EstruturaAbaixoAte20mmNaoDescarta` (20 mm não descarta, 21 descarta), `ShaftJustoNaoToleraVigaDoPiso` (profundidade 130 com tubo de 110: viga que avança 15 mm descarta), `VigaDoPisoSobAParedePedeShaftMaisFundo` (W1 e viga do piso ao longo dela, que passa `v` mm de cada face; um tubo de 110 e shaft 210 × P; nos locais da face norte, v 25 e P 210 dão `VigaDoPiso`; v 25 e P 300, livre; v 65 e P 300, livre; v 66 e P 300, `VigaDoPiso`), `CadaDirecaoTemOSeuAvanco` (local solto em (2000, 2000), um tubo de 110 e shaft 400 × 130; viga que entra pela largura: 115 livre e 116 `VigaDoPiso`; pela profundidade: 0 livre e 5 `VigaDoPiso`), `ShaftEntraNaBordaDaVagaSoAteORecuoDela` (a vaga é uma área sem shaft: o shaft solto de 210 × 210 que entra 4 mm nela passa com o contorno recuado 20 mm e cai sem o recuo; o de 260 × 260 entra 29 mm e cai também com ele, porque o recuo não cresce com o shaft), `AprovadoObstrui`, `SugeridoMarcaJaInserido` (shaft sugerido no mesmo lugar do local), `SugeridoQueSoSobrepoeAvisa` (shaft sugerido que só sobrepõe: `JaInserido` nulo, livre, com o aviso), `DescartadoEhIgnorado`, `EscadaContaComoAreaSemShaft` (do pavimento e do de baixo), `MuretaNaoGeraLocal`, `SemPavimentoAbaixoNaoFalha`, `ValeOPrimeiroMotivoNaOrdem` (um par vizinho de motivos por caso, de `ForaDaLaje` a `EstruturaAbaixo`: com as duas causas no local, vale o primeiro).

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): candidatos junto a pilar e parede`.

### Task 6: Análise completa

**Files:** Create `PedidoDeAnalise.cs`, `ResultadoDaAnalise.cs` (com `LocalAnalisado`), `AnaliseDeShafts.cs`, `LocalEmAnalise.cs`; Test `AnaliseDeShaftsTests.cs`, `AvisosDasRotasTests.cs`, `EstudoDeReferenciaTests.cs`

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
    public IReadOnlyList<string> AvisosDaLeitura { get; }         // vazio por padrão; o resultado continua conferido
}
public sealed class LocalAnalisado   // construtor público com os cinco primeiros campos e o número de redes, 1 por padrão
{
    public LocalDeShaft Local { get; }
    public VerificacaoDoLocal Verificacao { get; }                 // inclui SemRota e SemQueda
    public IReadOnlyList<Rota> Trecho1 { get; }                    // vazio quando reprovado
    public Rota Trecho2 { get; }                                   // nulo sem destino ou quando reprovado
    public IReadOnlyList<string> Avisos { get; }                   // os da verificação e os da análise
    public double? ComprimentoMm { get; }                          // o trecho 2 conta uma vez por rede; nulo quando reprovado
    public double? SobraMm { get; }                                // a menor entre os trechos; negativa quando o forro teria de baixar; nulo quando reprovado
    public IReadOnlyList<string> Vigas { get; }                    // de todos os trechos, sem repetir
    public IReadOnlyList<string> Travessias { get; }
    public bool Viavel { get; }                                    // passou na geometria e tem todas as rotas com queda, mesmo que o forro tenha de baixar
}
public sealed class ResultadoDaAnalise   // construtor público com todos os campos
{
    public IReadOnlyList<LocalAnalisado> Locais { get; }
    public IReadOnlyList<LocalAnalisado> Descartados { get; }
    public IReadOnlyList<string> Pendencias { get; }
    public IReadOnlyList<string> Avisos { get; }                   // da leitura e da análise inteira: ventilação, partida deslocada, piso na cota do nível
    public AlturasDoPavimento AlturasDoAnalisado { get; }          // as que Executar mediu e usou, para a janela e a inserção
    public AlturasDoPavimento AlturasDoAbaixo { get; }             // nulas sem destino
    public bool Conferido { get; }                                 // Pendencias vazia
}
public static class AnaliseDeShafts
{
    public const double DescidaPadraoMm = 80;
    public static ResultadoDaAnalise Executar(PedidoDeAnalise pedido, IProgress<double> progresso, CancellationToken cancelar);
    public static IReadOnlyList<LocalAnalisado> Ordenar(IEnumerable<LocalAnalisado> locais);
}
```

Regras que a assinatura não mostra:
- `Executar` recusa com `InvalidOperationException` e o texto para o usuário. A ordem é: cancelamento; recusas do pedido e das alturas; todas as grades, uma por `DiametroExternoDoDesvioMm` de prumada com rota e, com destino, a do pavimento de baixo, com o cancelamento conferido antes de cada uma e depois da última; recusa das prumadas presas; recusa do destino sem espaço; só então o gerador e as buscas. Um token já cancelado vence a recusa. O progresso conta as grades, o gerador e as buscas, e a última etapa dá 1. A grade e a busca com o forro mais baixo não são etapas.
- **Prumada presa** é a que não tem, a até 500 mm pelo caminho, célula livre a que o tubo chegue pela regra da partida (`BuscaDeRotas.PrumadaTemPartida`), nem com o forro 300 mm mais baixo. Todas saem na mesma recusa, na ordem do pedido: "Prumada presa, sem espaço livre para o tubo por perto: TQ-7, TQ-9. Confira ali a laje, o forro, viga, pilar, parede estrutural, modelo genérico, escada e área sem tubo."
- **Destino sem espaço** é quando nenhum destino tem célula livre de onde o tubo chegue a ele com a folga (`BuscaDeRotas.DestinoTemPartida`). Se o maior entreforro de baixo não basta na saída, a recusa é "O tubo não cabe em nenhum destino. " seguida do texto do entreforro. Senão, é "Nenhum destino tem espaço livre para o tubo no pavimento de baixo. Aumente a área do destino ou mude-a de lugar."
- **Texto do entreforro**, só do pavimento de baixo: "O maior entreforro do pavimento de baixo tem 170 mm. O tubo de 110 mm precisa de 220 mm na saída e de mais 10 mm por metro de rota. Baixe o forro de lá ou tire o destino." O que o tubo precisa na saída é `diâmetro + max(descida da curva, 30) + 30`: com descida 0 e tubo de 110, são 170 mm. Os números são os do tubo do trecho 2. O que há vai para baixo e o que o tubo precisa, para cima, na segunda casa: 219,996 contra 220 sai como "219,99" e "220".
- Geometria primeiro; só os locais que passam vão às rotas. As áreas sem tubo valem nos dois trechos e também contam como área sem shaft.
- Uma busca por vez na memória: para cada prumada com rota, busca, consulta os locais que restam e solta a busca. Os que falham passam por uma segunda busca da mesma prumada, com o forro do pavimento analisado, lido ou informado, 300 mm mais baixo. Quem falha também nela sai das prumadas seguintes, com o motivo da primeira busca e `Referencia` = nome da prumada. No trecho 2, que não tem segunda busca, a `Referencia` é "destino".
- **Rebaixo do forro.** O local a que a prumada chega com o forro de hoje fica com essa rota, e o que passa hoje não muda. A segunda busca e a grade dela só existem para a prumada que falha. A sobra da rota é contada contra o forro de hoje: negativa, é quanto falta. O forro do pavimento de baixo não baixa.
- Grade reaproveitada entre prumadas do mesmo `DiametroExternoDoDesvioMm`. A rota do trecho 2 é a de um tubo só, com o maior diâmetro e a maior declividade entre as prumadas com rota; o comprimento dele se multiplica pelo número de redes delas, e a sobra não muda.
- `Ordenar`: os viáveis, os que pedem rebaixo do forro (`SobraMm` negativa) e os reprovados; em cada grupo, faixa de 500 mm de comprimento, maior sobra, menor comprimento, x e y do centro. Compara os números arredondados à sexta casa: locais simétricos têm a mesma sobra a menos de um ruído de 1e-12, e o ruído não pode decidir a ordem nem a faixa (`Medida.SemRuido`).
- Percorrer os locais achados já em ordem (`ManterNaLista`) e manter até 20. Entra o que não se sobrepõe a um já mantido (`LocalDeShaft.Sobrepoe`; encostar não conta) e cuja face, de apoio e índice iguais, ainda não tem um. O que sai por sobreposição não ocupa a face: no canto de duas paredes, uma fica com ele, e a outra, com o próximo lugar livre. O achado que bate num shaft sugerido já inserido, no mesmo lugar ou só em parte, entra mesmo com a face ocupada e não a ocupa; conta nos 20 e também sai quando se sobrepõe a um já mantido. O marcado (`JaInserido`) entra antes dos outros: o vizinho que só sobrepõe o shaft não tira a linha dele. O achado que coincide com um ponto do usuário viável (`LocalDeShaft.Coincide`) conta como mantido, mas não ganha outra linha. Pontos do usuário ficam sempre na lista, fora dos cortes, inclusive reprovados, e não contam como mantidos. `Descartados` só tem locais achados. Local tirado pela face, por sobreposição ou pelo limite não é descarte.
- Recusa também quando o maior entreforro não é positivo: o forro ficou acima da laje em todo o pavimento, e o texto pede para conferir as alturas.
- Recusa ainda quando não há laje do teto, piso nem forro lidos, porque falta o contorno do prédio, e quando os tubos não cabem no shaft informado (`DoTuboABordaMm` menor que `−Medida.Epsilon`, para o shaft exatamente no mínimo passar); o texto diz o tamanho mínimo. Descida da curva negativa ou não finita também é recusada. Prumada com rota e declividade acima de 5% é recusada com "Declividade acima de 5%, o máximo da NBR 8160 para subcoletor e coletor (4.2.5.2), usado aqui também no desvio: TQ-7."; 5% passa. Com destino, as alturas e o contorno do pavimento de baixo passam pelas mesmas recusas.
- Com destino, quando o maior entreforro do pavimento de baixo não basta na saída do tubo, sai um aviso da análise com o texto do entreforro. É aviso, e não recusa, porque a faixa vem de uma amostra. No pavimento analisado, é a linha do local que diz quanto o forro teria de baixar.
- **Laje não lida é pendência.** Sem laje do teto no analisado: "Nenhuma laje do teto lida: o fundo da laje e o contorno do prédio não foram conferidos. Se há laje ali, confira o vínculo da estrutura." A laje e as vigas entre os dois pavimentos podem ser lidas pelos dois lados: a laje do piso falta quando `LajesDoPiso` do analisado ou, com destino, `LajesDoTeto` do de baixo está vazia. O texto é "Nenhuma laje do piso lida: a borda e as aberturas da laje sob o shaft não foram conferidas." e, com destino, continua com ", e a rota até o destino não foi conferida contra ela." Os dois terminam com a mesma ação da laje do teto. Não há outra pendência para o pavimento de baixo.
- **Viga não lida também é pendência.** Prédio de laje plana não tem viga, e o Core não sabe a diferença: quem responde é o usuário. Os textos são "Nenhuma viga do teto lida: as rotas não foram conferidas contra vigas. Se o prédio tem vigas, confira o vínculo da estrutura." e "Nenhuma viga do piso lida: a descida do shaft não foi conferida contra vigas. Se o prédio tem vigas, confira o vínculo da estrutura." Com destino, o segundo diz "a descida do shaft e a rota até o destino não foram conferidas contra vigas", e a viga do piso falta pela mesma regra dos dois lados. A falta de fonte da estrutura é pendência da leitura (Tarefa 7).
- **Arquitetura não lida também é pendência:** sem parede leve, porta, janela nem forro lido no pavimento analisado, sai "Nenhuma parede, porta nem forro da arquitetura foi lido: os locais e as rotas não foram conferidos contra eles. Se o prédio tem arquitetura, confira o vínculo dela." A parede estrutural não conta, porque vem da estrutura.
- **Textos da leitura:** as pendências e os avisos dela saem antes dos da análise. As leituras dos dois pavimentos repetem o texto da mesma fonte, e cada texto sai uma vez só.
- **Outros avisos da análise:**
  - prumada sem a folga onde está: "A prumada TQ-7 não tem espaço livre onde está: a folga de 30 mm só fica garantida depois de 95 mm de rota. Afaste a prumada do obstáculo ou confira o começo da rota no lançamento.", com a distância de `BuscaDeRotas.DaPrumadaAPartidaMm`, arredondada para cima, uma vez por prumada; quando nenhum local tem rota com o forro de hoje, vale a partida da segunda busca;
  - DN do desvio maior que o da prumada: "Desvio e descida calculados em DN 100, o menor permitido para o desvio: TG-1, TS-2.";
  - com mais de uma prumada com rota: "Cada prumada tem a rota calculada sozinha, e duas podem passar pelo mesmo lugar: confira onde elas se juntam. Lado a lado, os 3 tubos pedem 450 mm livres no entreforro.", com a soma dos diâmetros externos e 30 mm entre eles e nas pontas;
  - com destino e mais de uma rede entre as prumadas com rota: "Redes diferentes: o comprimento conta um tubo por rede até o destino. Confira se eles cabem lado a lado no entreforro.";
  - sem nenhuma área sem tubo: "Nenhuma área sem tubo foi marcada: a rota pode passar por elevador, antecâmara e o duto dela. Só a escada modelada bloqueia sozinha: marque os outros em Sem shaft e sem tubo.";
  - quando `Gerar` não dá nenhum local, com a maior face arredondada para baixo, a largura do pedido e a dos tubos encostados arredondada para cima:
    - os tubos encostados cabem na face: "A maior face de pilar ou parede tem 300 mm, e o shaft pede 370 mm: diminua a largura do shaft ou use Meu ponto.";
    - não cabem: "A maior face de pilar ou parede tem 300 mm, e o shaft pede 530 mm: só os tubos encostados já pedem 330 mm. Use Meu ponto ou analise menos prumadas por shaft." Quando nem o menor tubo de prumada com rota cabe sozinho na face, só "Use Meu ponto.";
    - sem face nenhuma: "Nenhum pilar nem parede de mais de 60 mm foi lido no pavimento analisado: sem apoio, nenhum lugar foi sugerido. Confira os vínculos e o papel de cada um ou use Meu ponto.";
  - os avisos das alturas do pavimento de baixo saem com o prefixo "No pavimento de baixo: ".
- O aviso de sobra pequena fica na linha do local: "Sobra de queda de só 19,9 mm: confira o forro e as vigas no caminho." O número sai com uma casa, truncada depois de `Medida.SemRuido`: 19,97 não vira 20. O local que pede rebaixo leva no lugar dele "O forro teria de baixar 136 mm.", com a falta, também sem o ruído, arredondada para cima: 135,8 dá 136, porque com 135 ainda faltaria queda.
- A falta de forro recusa com "Há lugar sem forro lido no pavimento analisado. Informe o pé-direito." (ou "no pavimento de baixo").

- [ ] **Step 1: testes que falham**

| Teste | Esperado |
|---|---|
| `SemPrumadaComRotaNaoAnalisa`, `SemPeDireitoNaoAnalisa`, `SemLajeNemAlturaInformadaNaoAnalisa`, `ForroAcimaDaLajeNaoAnalisa`, `SemContornoNaoAnalisa`, `ShaftMenorQueOsTubosNaoAnalisa` (dois tubos de 110: 220 × 110 passa; 219 × 110 e 220 × 109 são recusados), `DeclividadeAcimaDaNormaNaoAnalisa` (5,01% recusa, 5% passa, ventilação a 6% não entra), `DestinoSemPavimentoDeBaixoNaoAnalisa`, `DestinoSemPeDireitoEmbaixoNaoAnalisa`, `DestinoSemContornoEmbaixoNaoAnalisa` (pavimento de baixo só com paredes) | `Executar` recusa e diz o que fazer |
| `PrumadaPresaENomeada` | `Executar` recusa citando o nome da prumada |
| `PrumadasPresasSaemJuntasAntesDasRotas` | três prumadas, duas delas em área sem tubo: uma recusa só, com as duas presas na ordem do pedido; o progresso só tem a etapa da grade |
| `PrumadaLivreHojeNaoContaComoPresa` | bloco em volta da prumada que para 150 mm abaixo do topo do forro: há locais viáveis, embora ela ficasse presa com o forro mais baixo |
| `EntreforroQueNaoDaPartidaPedeRebaixoDoForro` | entreforro em que nenhuma célula é livre: DN 100 com 150 mm pede 108, 110, 110 e 116 mm; DN 150 com 200 mm pede 107, 110, 112 e 116 mm; nenhum descartado |
| `SemDescidaDaCurvaOTuboAindaGuardaAFolgaDaLaje` | descida 0, tubo de 110, destino e entreforro de baixo de 160 mm: recusa com 160 mm e 170 mm |
| `PrumadaComRotaFicaComElaQuandoOForroTeriaDeBaixar` | duas prumadas: uma contorna a viga, e a outra falha por 5 mm sob uma laje rebaixada: 14.861 mm e 5 mm; se o forro mais baixo valesse para as duas, seriam 160 mm |
| `OForroBaixaNoMaximo300mm` | a 5%, um local pede 300 mm e outro, uma célula adiante, sai `SemQueda` |
| `RebaixoArredondaParaCima` | faltam 4,4 mm: pede 5; faltam 5 mm exatos, com o ruído da conta: pede 5 |
| `ComOForroMaisBaixoContaOQueFicaAcimaDele` | parede com o topo entre o forro mais baixo e o de hoje: a leve conta como travessia, também na partida, entre a prumada e o centro da célula; a estrutural fecha a segunda busca, e o motivo é o da primeira, `SemQueda` |
| `OForroDeBaixoNaoBaixa` | os dois forros a 170 mm da laje: `SemQueda`, com `Referencia` "destino" e sem o aviso de rebaixo |
| `CancelamentoVenceARecusa` | token já cancelado, com prumada presa e com pedido sem prumada com rota: `OperationCanceledException` nos dois |
| `ProgressoVaiAteOFim` | com destino e uma prumada: cinco etapas em ordem crescente (duas grades, o gerador e duas buscas), e a última dá 1; as mesmas cinco quando a prumada precisa da segunda busca |
| `SomaOsTrechosDeTodasAsPrumadasComOTrecho2UmaVezPorRede` | duas de esgoto: 2971 + 6272 + 5000 mm; esgoto e gordura: 2971 + 6272 + 2 × 5000 mm, com a mesma sobra |
| `Trecho2UsaOMaiorDnEAMaiorDeclividade` | grupo DN 100 a 2% e DN 150 a 1%: trecho 2 com DN 150 a 2% |
| `DescidaDaCurvaBaixaASaidaDoTrecho2` | descida da curva de 120 no lugar de 80: o início do trecho 2 fica 40 mm mais baixo |
| `VigasETravessiasDaLinhaVemDosDoisTrechosSemRepetir` | duas prumadas que atravessam a mesma parede leve e passam sob a mesma viga, e outra viga no trecho 2: `Vigas` com as duas e `Travessias` com a parede, uma vez cada |
| `CadaPrumadaUsaAGradeDoSeuDiametro` | DN 100 e DN 150 e uma viga que só o tubo de 150 não vence: a rota de 100 passa sob ela, e a de 150 a contorna; quando as duas só passam com o forro mais baixo, as duas a contornam, cada uma com a conta do seu tubo |
| `PilarSoNoPavimentoDeBaixoDescartaOLocalSobreEle` | pilar só no pavimento de baixo: o local sobre ele sai `EstruturaAbaixo`, com a referência |
| `PavimentoDeBaixoSemForroUsaOPeDireitoInformadoParaEle` | pavimento de baixo sem forro lido, com o pé-direito dele informado: analisa com destino |
| `OrdenaPorFaixaDepoisSobra` | 10,1 m com sobra 40 mm fica depois de 10,4 m com 90 mm e antes de 10,6 m com 200 mm |
| `OQuePedeRebaixoFicaEntreOsViaveisEOsReprovados` | 9 m com sobra 5 mm e 9,5 m com sobra zero vêm antes de 1,4 m que pede 10 mm; este, antes de 1,1 m que pede 20 e de 1,6 m que pede 5; o reprovado fica por último |
| `NoEmpateValeOMenorComprimentoDepoisAPosicao` | mesma faixa e mesma sobra: 1200 antes de 1400; no empate completo, menor X e depois menor Y |
| `MesmaEntradaMesmoResultado` | duas execuções e prismas embaralhados dão a mesma lista |
| `FicaUmLocalPorFace` | pilar e parede de 6 m, com 58 locais viáveis: seis linhas, uma por face |
| `LocalQueSobrepoeOutroDaListaSai` | shaft 300 × 210 e dois pilares de 300 mm: num vão de 300 entre eles fica um local; num de 420 ficam dois, encostados |
| `PontoDoUsuarioNaoContaNoLimiteDaLista` | 24 faces livres e um ponto do usuário que não coincide com nenhum achado, no meio dos outros ou no fim da lista: 20 achados, e `Locais` tem 21 |
| `CantoDeDuasParedesDaUmaLinha` | W1, W2, shaft 210 × 210 e prumada em (1000, 1000), sem ponto do usuário: as caixas `2550 2150 2760 2360` e `2190 2150 2400 2360` aparecem uma vez cada; oito locais, um por face |
| `FaceComOCantoOcupadoFicaComAProximaLivre` | o mesmo, com a prumada em (2655, 2255), dentro do canto: as duas primeiras caixas são `2550 2150 2760 2360`, da W1, e `2550 2400 2760 2610`, da W2 |
| `AchadoNoLugarDeMeuPontoNaoRepete` | o mesmo, com Meu ponto no canto: a caixa `2550 2150 2760 2360` aparece uma vez, e é o ponto do usuário; as caixas da lista são as mesmas de sem o clique |
| `SoOLugarDoShaftInseridoSaiMarcado` | cinco prumadas DN 100 (shaft 850 × 210) e parede de 6 m; o primeiro local de uma análise entra como `Sugerido` na seguinte: três linhas, a dele, a do outro lado da parede e a próxima livre da mesma face (x de 3000 a 3850); só a dele sai com `JaInserido` |
| `LocalQueBateEmShaftInseridoEntraMesmoComAFaceOcupada` | a mesma parede, com o inserido em x de 3000 a 3850: a terceira linha é a dele, marcada; em x de 3100 a 3950, a terceira sai com o aviso |
| `LocalDoShaftInseridoFicaMesmoComVizinhoMaisBemColocado` | a mesma parede, com o inserido em x de 2500 a 3350: três linhas, a dele, marcada, a do outro lado da parede e a próxima livre da mesma face (x de 3500 a 4350); os vizinhos que o sobrepõem saem |
| `ShaftDescartadoNaoPoeOutroLocalNaFace` | a mesma parede, com o shaft `Descartado` em x de 3000 a 3850: duas linhas |
| `LocalQueBateEmShaftInseridoContaNoLimiteDaLista` | 24 faces livres e o shaft inserido no primeiro local ou numa face que, sem ele, o limite deixa de fora: 20 linhas, uma delas a dele |
| `PontoDoUsuarioReprovadoFicaNaLista` | está em `Locais`, com o motivo e sem medidas, depois dos viáveis |
| `PontoDoUsuarioNaoSaiPorVizinhanca`, `PontoDoUsuarioNaoTiraOLocalVizinho` | ponto que se sobrepõe a um local achado na mesma face, depois e antes dele na lista: os dois ficam |
| `SobraPequenaAvisa` | sobra 15 mm gera aviso; 19,97 mm avisa "só 19,9 mm"; 20 mm não; 0 mm avisa e não pede rebaixo |
| `SemApoioEmbaixoAvisaSemMudarALista` | pavimento de baixo sem o pilar: a mesma lista de sem pavimento de baixo, com o aviso em cada local; com destino, nenhum aviso |
| `ComAEstruturaLidaEhConferido` | sem e com destino: `Conferido` verdadeiro, sem pendência e sem aviso de viga |
| `SemLajeLidaNaoEhConferido` | sem a laje do teto ou sem a do piso: `Conferido` falso, com uma pendência que diz qual faltou |
| `SemVigaLidaNaoEhConferido` | sem a viga do teto ou sem a do piso: `Conferido` falso, com o texto inteiro como única pendência e nenhum aviso de viga |
| `ComDestinoAEstruturaEntreOsPavimentosEhLidaPelosDoisLados` | analisado completo; de baixo sem a laje e sem a viga do teto: duas pendências, a da laje do piso e a da viga do piso, as duas com a frase do destino |
| `SemLajeUsaAAlturaInformada` | sem laje do teto, com 2900 informado: há locais, `Conferido` falso |
| `PendenciaDaLeituraMarcaOResultado` | `Conferido` falso e texto preservado |
| `AvisoDaLeituraNaoMarcaOResultado` | `Conferido` verdadeiro; o texto sai antes dos avisos da análise |
| `TextoQueAsLeiturasDosDoisPavimentosRepetemSaiUmaVez` | uma pendência e um aviso repetidos: cada um sai uma vez |
| `ResultadoTrazAsAlturasQueAAnaliseMediu` | piso acabado em 30 e laje em 2980 no analisado; as do pavimento de baixo, −3150 e −150, só com destino |
| `AlturaInformadaSaiNoResultadoComAOrigem` | sem laje do teto, com 2900 informado: o fundo da laje sai 2900, `Informada` |
| `DestinoInalcancavelDizQueEDestino` | destino livre, cercado por área sem tubo: `SemRota`, com `Referencia` "destino" |
| `DestinoSemEspacoEhRecusado` | destino inteiro dentro de área sem tubo: `Executar` recusa com "Nenhum destino tem espaço livre para o tubo no pavimento de baixo. Aumente a área do destino ou mude-a de lugar." |
| `DestinoSemEntreforroRecusaComOsNumeros` | entreforro de baixo de 150 mm: "O tubo não cabe em nenhum destino. O maior entreforro do pavimento de baixo tem 150 mm. O tubo de 110 mm precisa de 220 mm na saída e de mais 10 mm por metro de rota. Baixe o forro de lá ou tire o destino." |
| `ValeODestinoMaisProximo` | dois destinos, um dentro de área sem tubo: rota até o outro |
| `AreaSemTuboValeNoPavimentoDeBaixo` | trecho 2 desvia da área; área só sem shaft não o afeta |
| `VentilacaoAvisaQueNaoFoiTracada` | aviso presente; comprimento sem ela, que também não conta como rede no trecho 2 |
| `EntreforroBaixoAvisaQuantoFalta` | forro a 170 mm da laje, lido ou informado, e Meu ponto na prumada: sobra −50,71 mm e "O forro teria de baixar 51 mm.", sem o aviso de sobra pequena nem o de entreforro |
| `EntreforroBaixoNoPavimentoDeBaixoAvisa` | entreforro de baixo de 170 mm, com destino livre: o aviso do pavimento de baixo, e nenhum do analisado |
| `EntreforroQueBastaNaSaidaNaoAvisa` | entreforro de baixo de 220 mm: nenhum aviso; de 219 mm: o aviso, com 219 e 220 mm |
| `PartidaDeslocadaAvisa` | prumada a 20 mm da face do pilar: "A prumada TQ-7 não tem espaço livre onde está: a folga de 30 mm só fica garantida depois de 95 mm de rota. Afaste a prumada do obstáculo ou confira o começo da rota no lançamento.", uma vez só, também quando ela só parte com o forro mais baixo |
| `AvisoDaPartidaValeParaAsRotasDaLista` | viga a 60 mm da prumada, que bloqueia a célula dela só com o forro de hoje: com rota até um local, o aviso, com 187 mm; quando todos pedem rebaixo, nenhum, porque a rota parte da prumada |
| `PrumadaFechadaEntreParedesEhNomeada` | duas paredes de fachada a fachada, a 100 mm da prumada: a recusa cita o nome dela |
| `DegrauDaLajeNaPartidaPedeRebaixoDoForro` | laje rebaixada, com o fundo em 2800, a 50 mm da prumada: o tubo parte de 2715, e o forro teria de baixar 8 mm |
| `MaisDeUmaRotaDizQuantoOsTubosPedemLadoALado`, `UmaSoRotaNaoPedeLugarLadoALado` | três de 110: 450 mm; a ventilação não conta |
| `SemRotaDizAPassagemQueABuscaPodeNaoVer` | parede de fachada a fachada no caminho: 27 cm no DN 100, 32 no DN 150 |
| `SemFaceParaOShaftAvisa` | pilar de 300 e shaft de 530: o aviso, com a largura; com o shaft sugerido, não |
| `DesvioMaiorQueAPrumadaAvisa` | gordura DN 75, esgoto DN 100 e serviço DN 50: o aviso cita TG-1 e TS-2 |
| `RedesDiferentesNoTrecho2Avisam` | esgoto e gordura com destino avisam que o comprimento conta um tubo por rede; duas de esgoto, sem destino, ou esgoto e ventilação, não |
| `SemAreaSemTuboAvisa` | sem área sem tubo, o aviso; com uma, não |
| `AvisoDasAlturasDeBaixoDizOPavimento` | pavimento de baixo sem piso acabado lido: o aviso sai com o prefixo "No pavimento de baixo: " |
| `PavimentoGrandeEmAteDezSegundos` | 30 × 30 m, 12 prumadas, 6 alturas de viga, com destino |

O teste de desempenho falha acima de 10 s; a meta nesta máquina é 5 s, porque o CI é mais lento. Os testes que medem tempo ficam numa coleção sem paralelismo, `ColecaoAnaliseDeShafts`: num executor ocupado, o relógio passaria do limite sem defeito no código.

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5: estudo de referência.** `EstudoDeReferenciaTests` lê os arquivos `referencia*.json` de `.local/shafts/`, já criados, com o esquema descrito em `.local/shafts/LEIA-ME.md`. Um atributo derivado de `FactAttribute` preenche `Skip` quando não há nenhum. O código do teste não cita nomes, pontos nem cotas do estudo. As vagas de cada pavimento vêm no arquivo, já recuadas, e entram no pedido como área sem shaft: as do analisado e, sem destino, as do de baixo. Asserções: o ponto do projeto de todo arranjo `mantido` é viável com o forro de hoje (sobra de zero ou mais) e sai na posição da lista que o arquivo espera; o marcado `reprovado` não é aprovado pela análise, e a busca do trecho 2 (`BuscaDeRotas.DoDestino` e `Ate` no retângulo do ponto) dá `SemQueda`. A segunda conferência existe porque um motivo geométrico vem antes da rota e esconderia a queda. Só `SemQueda` reprova: sem destino no arranjo, ou sem partida nele, a busca responde `SemRota`, e o arranjo passaria em falso. O arquivo traz ainda outros pontos, conferidos do mesmo jeito: os arranjos com o forro do modelo, em que alguns pedem rebaixo e o aviso tem de trazer o número esperado; as descidas do projeto; a prumada clicada, com externo de 110 mm; e um clique junto de uma parede fina, em que se conferem o lugar e o aviso. Com o pé-direito de 2600 em todo o pavimento analisado, que prende a prumada em vários arranjos, todos dão lista, e nenhum local que pede rebaixo vem antes de um que não pede. Se uma falhar, parar e levar ao usuário a diferença entre o estudo e o cálculo, sem ajustar constante para passar.
- [ ] **Step 6:** `tools/verificar.ps1` completo. Esperado: todas as etapas APROVADA. A API nova entra em `tests/api-publica/referencia/` só na Tarefa 11, porque ainda muda nos PRs 2 e 3; acréscimo não reprova a comparação.
- [ ] **Step 7:** commit `feat(shafts): análise e ordem dos locais`.

**Portão do usuário:** mostrar os números do estudo de referência antes de seguir.

---

## PR 2 — Leitura do Revit e família

### Task 7: Leitor de vínculos e coletor

Saiu em quatro partes: 7A, as regras no Core; 7B, `LeituraDeVinculos`; 7C, o coletor; 7D, a sonda.

**Files:**
- Create: em `src/TrichesMEP.Hidro.Core/Shafts/`: `RegrasDaLeitura.cs`, `ContornosEmPlanta.cs`, `ContornoEmCordas.cs`, `VaoNaParede.cs`
- Create: `src/TrichesMEP.Hidro/Revit/LeituraDeVinculos.cs`; em `Revit/Shafts/`: `FontesDoModelo.cs`, `ElementoDoModelo.cs`, `PrismaDoElemento.cs`, `LeitorDoPavimento.cs`, `NotasDaLeitura.cs`, `ColetorDoPavimento.cs`
- Modify: `src/TrichesMEP.Hidro/Revit/ModelagemHidrossanitaria/VigasDaPrevia.cs` (usa o leitor extraído)
- Test: `RegrasDaLeituraTests.cs`, `ContornosEmPlantaTests.cs`, `LeituraDeVinculosTests.cs`, `LeituraDoPavimentoTests.cs`, `SondaDeShaftsTests.cs`; `tests/nativo/shafts/` (sonda e LEIA-ME)

**Interfaces:**
- Consumes: `PavimentoLido`, `Prisma`, `CorpoImplantacao.Solidos` e `Envoltoria`.
- Produces:

```csharp
// No Core: a janela, o coletor e o CI usam as mesmas regras.
public enum PapelDaFonte { Arq, Est, ArqEEst, Ignorar }
public static class RegrasDaLeitura;      // o que o elemento é, o que o papel lê dele, a vaga, o papel sugerido, os pavimentos
public static class ContornosEmPlanta;    // laços em regiões, menor retângulo, vão na parede
// No add-in
internal sealed class FonteDoModelo       // só leitura
{
    FonteDoModelo Pai; ElementId Instancia; string Id; string Nome; Document Documento; ElementId Fase; Transform ParaHost;
    bool EmOpcaoSecundaria; bool Carregada; bool FaseIncerta;
}
internal static class LeituraDeVinculos
{
    // Percurso, fase e exclusão de sobreposição que estavam em VigasDaPrevia.VerFonte.
    internal static IEnumerable<FonteDoModelo> Fontes(Document doc, View vista, Func<Element, bool> opcaoAtivaNoModelo);
    internal static bool NaFase(Element elemento, ElementId fase);
}
internal static class FontesDoModelo
{
    internal static IReadOnlyList<FonteDoModelo> Ler(Document doc, View vista);
    internal static IReadOnlyList<string> Nomes(IReadOnlyList<FonteDoModelo> fontes);
    internal static IReadOnlyList<PapelDaFonte> Sugerir(IReadOnlyList<FonteDoModelo> fontes);
}
internal sealed class LeituraDoPavimento   // só leitura
{
    PavimentoLido Pavimento; IReadOnlyList<RegiaoEmPlanta> Vagas; IReadOnlyList<string> Pendencias; IReadOnlyList<string> Avisos;
}
internal static class ColetorDoPavimento
{
    internal static IReadOnlyList<Level> Pavimentos(IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes, ViewPlan vista);
    internal static LeituraDoPavimento Ler(IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes, Level nivel, Level acima,
        Action<string> informar, CancellationToken cancelar);
}
```

`Fontes` devolve sequência, e não lista: com a lista pronta, um vínculo que falha apagaria as interferências já achadas, e o One Click liberaria peça que atravessa viga. `Ler` informa um texto por fonte e, no fim, "Lendo portas e janelas…", que numa ARQ grande leva a maior parte do tempo.

No Core, `AvisosDaLeitura` do pedido já leva os textos da leitura a `ResultadoDaAnalise.Avisos` (Tarefa 6). A pendência deixa o resultado "não conferido"; o aviso não. Sem esse canal, uma garagem com rampa ou viga inclinada sairia sempre "não conferido".

- [ ] **Step 1:** extrair `LeituraDeVinculos` e fazer `VigasDaPrevia` usá-la. O One Click passa em `opcaoAtivaNoModelo` a regra de hoje (a opção das peças escolhidas); Analisar Shafts passa `IsPrimary`. `EmOpcaoSecundaria` se propaga aos vínculos filhos, e os textos de pendência não mudam.
- [ ] **Step 2:** compilar a solução e rodar Core, Loader e add-in. Esperado: mesmos resultados de antes. Esses testes não exercitam `VigasDaPrevia` com vínculo; com autorização, rodar numa cópia descartável o mesmo One Click antes e depois da troca e comparar interferências, pendências e folga. Sem autorização, registrar "não testado".
- [ ] **Step 3:** implementar `PrismaDoElemento`: um prisma por face virada para baixo, com o contorno e os furos dela, do fundo da face ao topo do volume. A face inclinada mantém o contorno, na cota mais baixa e com aviso; a face curva e a malha viram envoltória, com aviso. No volume sem face para baixo, como o forro sem espessura, valem as viradas para cima. Sai o prisma que outro mais baixo já cobre, com a borda conferida a cada 100 mm: a mesa de cima do perfil I não conta duas vezes. A escada em partes fica com uma envoltória por volume, para não cobrir o poço. Arco vira cordas com flecha de até 5 mm. A face tem o comprimento da corda, e a lista só tem local em face que comporte o shaft. Forro sem espessura entra com 50 mm, porque o `Prisma` exige topo acima do fundo. Elemento que o `Prisma` recusa mesmo assim vira pendência com id e fonte, e a leitura continua. O prisma de porta e janela é o retângulo do vão na parede, com o lado maior ao longo dela e sem a folha aberta. A parede é lida nas duas direções, e vale a que pega mais do elemento, na soma das extensões das partes ao longo dela. A parte com menos de 40 mm na espessura (guarnição, vidro e folha fina) conta só na proporção. No pedaço quadrado, ou mais grosso do que comprido, a proporção é sobre a espessura dele. Vão mais estreito que a espessura da parede é limite conhecido, porque a frente dele sai virada para o lado errado.
- [ ] **Step 4:** implementar coletor e papéis conforme "Leitura do modelo" da spec: modelo genérico classificado pelo tipo IFC, sem tipo vira `NaoClassificado` com pendência, elemento ilegível vira pendência com id e fonte, vínculo descarregado vira pendência, opção secundária fica fora com aviso. Nenhuma fonte com papel EST ou ARQ e EST também é pendência: o Core não distingue a estrutura que faltou do prédio que não a tem. Elemento inclinado e opção secundária vão para `Avisos`, e não para `Pendencias`. O coletor manda tudo o que cruza o pavimento, de 600 mm abaixo do nível a 600 mm acima do de cima, sem escolher pela altura: quem separa teto, piso e apoio é o `PavimentoLido`. Parede cortina, seus painéis e suas portas entram como `PortaOuJanela`, nunca como apoio: sem isso, o melhor local fica na frente do vidro. Cada prisma tem referência própria, também quando um elemento gera mais de um. A vaga não vira prisma: vai para `Vagas`. Ela é o elemento da ARQ na categoria de estacionamento (`OST_Parking`) ou, em vínculo IFC, o modelo genérico com a palavra "vaga" inteira no nome da família, que é a parte antes dos dois-pontos; a placa `PlacaVagaExclusiva` não conta, mesmo com "Vaga" no nome do tipo. Cada vaga dá uma área só: o menor retângulo, alinhado aos lados dela, que envolve todos os sólidos, já recuado 20 mm de cada lado. Uma área por sólido deixaria livre o meio da vaga desenhada só com faixas pintadas. Vaga e porta sem sólido usam a caixa do elemento. Nível sem laje nem piso próprios, como marca de acabamento no meio do pavimento, não conta em `Pavimentos`: a área decide primeiro, só entre os níveis com piso, e só depois o nível da vista tira os vizinhos. Quem perdeu para um vizinho que a vista tira não volta.
- [ ] **Step 5:** escrever a sonda de leitura, que cria um documento em memória e o fecha sem salvar, com os casos `lajes-em-dois-niveis`, `viga-inclinada`, `furo-na-laje`, `laje-com-arco`, `forro-parcial`, `parede-com-porta`, `vinculo-girado`, `vinculo-descarregado`, `vaga`, `parede-cortina`, `piso-calado`, `parede-calada`, `telhado-borda-massa`, `conjunto-fechado`, `ifc-load-bearing` e `ifc-classes`. Cada um compara cotas com tolerância de 1 mm. Mais cinco, `vinculo-com-fase`, `forro-sem-espessura`, `parede-empilhada`, `laje-de-fundacao` e `escada-da-estrutura`, podem sair "não testado" sem impedir a aprovação: o projeto vazio pode não ter o tipo de que eles precisam.
- [ ] **Step 6:** pedir autorização e rodar a sonda. Esperado: os dezesseis casos aprovados e nenhum dos cinco extras reprovado. Sem autorização, registrar "não testado" no LEIA-ME.
- [ ] **Step 7:** commit `feat(shafts): leitura do pavimento e dos vínculos`.

### Task 8: Família e pacote

**Files:**
- Create: `src/TrichesMEP.Hidro/Revit/Shafts/FamiliaShaft.cs`, `src/TrichesMEP.Hidro.Core/Shafts/TextoDeShafts.cs`
- Create, na etapa separada da família: `src/TrichesMEP.Hidro/familias/Shaft_Sugerido_TrichesMEP.rfa` e o construtor dela, em `familias/desenvolvimento/`
- Modify: `.gitignore`, `src/TrichesMEP.Hidro/TrichesMEP.Hidro.csproj`, `tools/empacotar.ps1`, `tools/instalar.ps1`, `docs/INSTALACAO.md`
- Test: `tests/ferramentas/empacotar.tests.ps1`, `instalar.tests.ps1`, `scripts.tests.ps1`, `tests/TrichesMEP.Hidro.Tests/FamiliaShaftTests.cs`, `tests/TrichesMEP.Hidro.Core.Tests/Shafts/TextoDeShaftsTests.cs`

**Interfaces:**
- Produces:

```csharp
internal static class FamiliaShaft
{
    internal const string Nome = "Shaft_Sugerido_TrichesMEP";
    internal static readonly Guid Largura, Profundidade, Altura, Codigo, Prumadas, ComprimentoDaRota,
        VigasNoCaminho, SobraDeQueda, Situacao, Observacoes;          // GUIDs dos parâmetros compartilhados
    internal static FamilySymbol CarregarSeFaltar(Document doc);       // exige transação aberta; nunca substitui
    internal static IEnumerable<FamilyInstance> Instancias(Document doc);   // as do projeto inteiro, em ordem de id
    internal static IReadOnlyList<ShaftExistente> Existentes(Document doc, Level nivel);
    internal static Parameter Parametro(FamilyInstance instancia, Guid guid);   // leitura e gravação; recusa a família alheia
}
public static class TextoDeShafts                                      // no Core; a Task 9 acrescenta os outros textos
{
    public static SituacaoDoShaft SituacaoDe(string texto);            // vazia ou desconhecida conta como Sugerido
}
```

- [ ] **Step 1:** testes de script que falham: `.rfa` aceito só direto em `familias\`; recusado em `ui\`, na raiz, em subpasta de `familias\` e com espaço no nome; pacote sem a família é recusado; a cópia `.0001.rfa` que o Revit cria ao salvar não entra no pacote; a função `MotivoDeRecusa` é igual nos dois scripts.
- [ ] **Step 2:** ajustar os dois scripts, o csproj (`familias\*.rfa`, `PreserveNewest`) e o `.gitignore`, com o nome exato (`!src/TrichesMEP.Hidro/familias/Shaft_Sugerido_TrichesMEP.rfa`): `*.rfa` deixaria entrar a `.0001.rfa`. Rodar os três testes de script. Esperado: tudo passa.
- [ ] **Step 3:** implementar `TextoDeShafts.SituacaoDe` e `FamiliaShaft`, com os GUIDs da família. Parâmetro lido sempre pelo GUID.
- [ ] **Step 4:** compilar, rodar as suítes e fazer um commit para o pacote e outro para `FamiliaShaft`.
- [ ] **Step 5, em etapa separada:** com autorização do usuário e o Revit aberto por ele, criar a família pela skill `revit-families`, conforme a seção "Família" da spec, com o construtor em `familias/desenvolvimento/`. Origem no centro do retângulo, no piso; largura no eixo X. Verificar flexão com 210 × 210 × 2400, 530 × 210 × 3000 e 1500 × 400 × 6000. Até a `.rfa` entrar, o empacotador recusa o pacote. O construtor, a especificação e o teste que compara, campo a campo, os dez GUIDs dela com as constantes de `FamiliaShaft` já entraram, conferidos sem o Revit: faltam construir, verificar e aprovar a aparência.

**Portão do usuário:** aprovar a aparência da família em planta e em 3D.

---

## PR 3 — Uso no Revit

### Task 9: Prévia, janela e sessão

Saiu em três partes: 9A, textos, estado e janela, sem API do Revit; 9B, sessão, escolhas na vista, cálculo, prévia e comando; 9C, a junção dos tubos em prumadas.

**Files:**
- Create: em `src/TrichesMEP.Hidro.Core/Shafts/`: `EstadoDeShafts.cs`, `PrumadasDaSelecao.cs`
- Create: em `Janelas/`: `JanelaShafts.cs`, `EscolhasDoUsuario.cs`, `ListaDeLocais.cs` e os blocos da janela (`AjustesDaJanela`, `BarraDaAnalise`, `BlocoDeTexto`, `CampoDeNumero`, `DetalhesDoResultado`, `GrupoDeEscolha`, `LinhaDeCampo`, `LinhaDeLocal`, `NiveisEFontes`, `Opcao`, `TabelaDeLocais`)
- Create: em `Revit/Shafts/`: `SessaoShafts.cs`, `PedidoDaSessao.cs`, `EscolhaNaVista.cs`, `CalculoDeShafts.cs`, `PreviaShafts.cs`; `Comandos/AnalisarShafts.cs`
- Modify: `src/TrichesMEP.Hidro.Core/Shafts/TextoDeShafts.cs`, `Comandos/{ConectarPrumada,DiagnosticoRede,EstudosPreliminares,OneClickModelling,TracarRamal,VentilarRamal}.cs`, `Comandos/FerramentasMep/ExecucaoDeFerramenta.cs`, `Revit/ModelagemHidrossanitaria/{SessaoImplantacao,SessaoTracadoRamal}.cs`
- Test: `tests/TrichesMEP.Hidro.Tests/IsolamentoDeSessoesTests.cs`, `JanelaShaftsTests.cs`, `CalculoDeShaftsTests.cs`; em `Core.Tests/Shafts/`: `TextoDeShaftsTests.cs`, `EstadoDeShaftsTests.cs`, `PrumadasDaSelecaoTests.cs`. As classes que montam janela ficam numa coleção só do xUnit: em paralelo, o WPF travava o processo de testes.

**Interfaces:**
- Consumes: Tarefas 6, 7 e 8; `ServidorDaPrevia`.
- Produces:

```csharp
internal sealed class SessaoShafts : IDisposable
{
    internal static void Iniciar(UIApplication app);
    internal static bool MostrarSeAtiva();             // antes da moldura do comando, que fecharia a sessão com as escolhas dentro
    internal static void EncerrarSeAtiva();
}
internal enum AcaoDaJanelaShafts
{
    SelecionarPrumadas, AdicionarPonto, LimparPrumadas,
    SelecionarSemShaft, LimparSemShaft, SelecionarSemTubo, LimparSemTubo, SelecionarDestino, LimparDestino,
    LerAlturas, Analisar, CancelarCalculo, MeuPonto, LimparPontos, Inserir, Fechar
}
internal sealed class EscolhasDoUsuario   // só números e ids; o que vem da vista fica com a sessão
{
    int Analisado; int Acima; int? Abaixo;
    IReadOnlyDictionary<string, PapelDaFonte> Papeis;
    RedeDaPrumada RedeDoPonto; double DnDoPontoMm; double? DeclividadePercentual;
    AlturasInformadas AlturasDoAnalisado; AlturasInformadas AlturasDoAbaixo;
    DimensoesDoShaft Dimensoes; double DescidaDaCurvaMm;
}
internal sealed class JanelaShafts : Window   // JanelaShafts(IntPtr dono, EstadoDeShafts estado)
{
    internal event Action<AcaoDaJanelaShafts> Pedido;
    internal event Action<LocalAnalisado> Selecionado;
    internal EscolhasDoUsuario Escolhas { get; }       // nulas com algum campo inválido
    internal IReadOnlyList<LocalAnalisado> Marcados { get; }
    // MostrarNiveis, Fontes, Prumadas, Areas, Pontos, Alturas, Resultado, Mensagem, Progresso e Estado; Encerrar fecha de verdade.
}
// No Core, com xUnit: a janela só mostra.
public sealed class EstadoDeShafts;                    // a fonte única do que fica ligado e do que a sessão aceita
public static class PrumadasDaSelecao;                 // Juntar(tubos, nivelDeCimaMm, declividadePercentual)
public static class TextoDeShafts
{
    public static string DoMotivo(LocalAnalisado local);   // um texto por motivo de descarte, com a referência; nulo no local viável
    public static string DaLinha(LocalAnalisado local);    // "12,4 m   0 vigas   sobra 15 cm"; negativa, "forro 13,6 cm mais baixo"
    public static string DaSituacao(LocalAnalisado local, bool conferido);
    public static double? SobraInteiraMm(LocalAnalisado local);   // para baixo; a lista e a família dizem o mesmo
}
```

Textos que a especificação exige: sem rota diz o que conferir no caminho, que é tudo o que a grade bloqueia, e termina com "A busca pode não ver passagem de menos de 27 cm.", com o número da grade (2 × `alcance` + 100 mm); sem queda diz "nenhuma rota com queda encontrada" e manda escolher um lugar mais perto da prumada ou, com mais de uma prumada com rota, analisá-la em outro shaft; até o destino, manda baixar o forro do pavimento de baixo; nunca manda subir o forro, que tira queda, nem baixar a declividade, que pode ferir a norma; viga do piso, estrutura de baixo e viga no meio do pavimento mandam mudar o shaft de lugar ou, quando a análise confere que resolve, aumentar a profundidade dele para o valor conferido, como "0,46 m"; estrutura a menos de 3 cm do tubo manda aumentar a profundidade para o valor que guarda a folga, quando ela basta no mesmo lugar, ou diz o menor tamanho que guarda a folga nas duas direções. A coluna Situação da lista é estreita e mostra só a causa: o que fazer sai no detalhe da linha e em Descartados. A `Referencia` muda de sentido com o motivo (elemento, código de shaft, nome de prumada, a laje de que o local sai ou "destino"), e é `DoMotivo` que a põe na frase.

- [ ] **Step 1: testes que falham.** Em `IsolamentoDeSessoesTests`, cada comando da lista exige também `SessaoShafts.EncerrarSeAtiva()`; `EstudosPreliminares.cs` entra na lista; `AnalisarShafts.cs` exige encerrar as outras duas antes de `SessaoShafts.Iniciar(`. Em `JanelaShaftsTests`:
  - `SemPeDireitoAnalisarFicaDesligado`;
  - `NaoConferidoApareceEmCadaLinha`;
  - `ReprovadoEJaInseridoNaoPodemSerMarcados`, e o local que só pede rebaixo do forro pode;
  - `ListaVaziaMostraOMotivoMaisFrequente`;
  - `DesatualizadoDesligaInserir`.

  Em `TextoDeShaftsTests`, no Core: `LinhaMostraComprimentoVigasESobra` ("12,4 m", "0 vigas", "sobra 15 cm") e `CadaMotivoDizACausaEOQueFazer`, com um caso por motivo de descarte.
- [ ] **Step 2:** rodar os testes do add-in. Esperado: falham os novos.
- [ ] **Step 3:** implementar a janela da seção "Uso" da spec, em coluna única, com os três níveis e o papel de cada fonte corrigíveis, lista ordenável por qualquer coluna, com nomes de automação nos campos e uso completo pelo teclado. Cada altura informada tem a sua opção "Usar em todo o pavimento": uma para o pé-direito e outra para a altura até a laje. Lista vazia mostra o motivo mais frequente entre os descartados. Uma linha fixa diz: "O comprimento não inclui ventilação do desvio, inspeção nem dimensionamento do tubo. A rota é um estudo: as curvas e as conexões se conferem no lançamento." A janela abre no canto inferior direito do Revit, com 500 de largura e 460 no mínimo. Trocar o nível analisado propõe os vizinhos dele. Sem nível analisado, Analisar e Meu ponto desligam. Durante "Cancelando…", o Esc só repete o pedido. Com aviso da análise, a linha de situação manda lê-lo.
- [ ] **Step 4:** implementar a sessão:
  - toda chamada ao Revit passa pelo `ExternalEvent`;
  - as áreas sem shaft do pedido são as regiões que o usuário marcou, as vagas do pavimento analisado e, sem destino, as do de baixo;
  - o cálculo roda em `Task.Run` sobre o `PedidoDeAnalise`, e a volta passa pelo `Dispatcher` da janela;
  - `DocumentChanged` marca o resultado como desatualizado, salvo a transação da própria inserção;
  - o vínculo recarregado ou descarregado não passa por ele: antes de gravar, a inserção pergunta se a leitura e as fontes ainda são as do último pedido e, se não são, recusa como desatualizada;
  - troca de vista cancela o cálculo e apaga a prévia, e a sessão continua; troca de documento e `DocumentClosing` encerram;
  - log com `inicio`/`fim`, tempo de leitura e de cálculo, e contagens.
- [ ] **Step 5:** implementar a prévia: retângulo verde do shaft, rotas azuis, do trecho 1 cheias e do trecho 2 tracejadas, só do local selecionado e só em planta do nível analisado ou do de baixo. O reprovado mostra só o retângulo, em cinza.
- [ ] **Step 6:** rodar os testes do add-in e a suíte inteira. Esperado: tudo passa.
- [ ] **Step 7:** commit `feat(shafts): janela, prévia e sessão`.

O caso nativo `fechar-calculando` fica no roteiro da Tarefa 11, quando o botão existe.

### Task 10: Inserção

Saiu em duas partes: 10A, o Core e a inserção; 10B, a sonda. A ligação com a janela foi para a Tarefa 11.

**Files:** Create `Revit/Shafts/InsercaoDeShafts.cs`, `src/TrichesMEP.Hidro.Core/Shafts/CodigoDeShaft.cs`; Modify `TextoDeShafts.cs`, `ResultadoDaAnalise.cs`, `OperacoesMep.cs`; Test `CodigoDeShaftTests.cs`, `TextoDaFamiliaTests.cs`, `tests/nativo/shafts/`

**Interfaces:**
- Produces:

```csharp
public static class CodigoDeShaft { public static IReadOnlyList<string> Proximos(IEnumerable<string> emUso, int quantidade); }
internal static class InsercaoDeShafts
{
    internal const string Grupo = "TrichesMEP Hidro: Inserir shafts";
    internal static IReadOnlyList<ElementId> Inserir(Document doc, Level nivel, ElementId fase, IReadOnlyList<LocalAnalisado> locais,
        PedidoDeAnalise pedido, ResultadoDaAnalise resultado);   // na ordem de locais
}
// ResultadoDaAnalise: o mesmo resultado, com o código nos inseridos, para a linha virar "já inserido".
public ResultadoDaAnalise ComInseridos(IReadOnlyDictionary<LocalAnalisado, string> codigos);
```

- [ ] **Step 1: testes que falham:** sem nenhum em uso, `SH-01`, `SH-02`; com `SH-01`, `SH-03` e `X`, os próximos três são `SH-02`, `SH-04`, `SH-05`; depois de `SH-99`, `SH-100`.
- [ ] **Step 2:** implementar `CodigoDeShaft`. Rodar o filtro. Esperado: tudo passa.
- [ ] **Step 3:** implementar a inserção num `TransactionGroup` com `Assimilate`. Altura = fundo da laje − piso acabado no centro, com `resultado.AlturasDoAnalisado`. A conta de todos vem antes de abrir o grupo: com a laje `Ausente` no centro de um deles, nenhum entra, e a recusa diz qual: "O shaft fica numa abertura a mais de 1 m da laje. Informe a altura até a laje e analise de novo." A fase é a da planta da sessão, e não a da vista ativa. "Não conferido" e os avisos vão para Observações. Qualquer falha desfaz o grupo e mostra que o modelo não foi alterado.
- [ ] **Step 4:** acrescentar à sonda os casos `inserir-dois`, `um-ctrl-z` e `falha-desfaz-tudo`. Rodar com autorização. Esperado: três aprovados.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): insere os locais marcados`.

### Task 11: Faixa, documentação e homologação

Saiu em duas partes: 11A, o ícone; 11B, a inserção pela janela, o botão e os documentos.

**Files:**
- Modify: `src/TrichesMEP.Hidro/faixa.json`, `src/TrichesMEP.Hidro.Loader/faixa-padrao.json`, `Proxies.cs`, `tools/empacotar.ps1`, `tests/TrichesMEP.Hidro.Loader.Tests/FaixaDefTests.cs`, `tests/api-publica/referencia/` (acréscimos do Core e a contagem no README dela), `README.md`, `CHANGELOG.md`, `docs/HOMOLOGACAO.md`
- Create: `docs/ANALISAR-SHAFTS.md`, `src/TrichesMEP.Hidro/Icons/analisar-shafts_{16,32,128}.png`

- [ ] **Step 1: testes que falham.** `FaixaDefTests` espera `EstudosPreliminares, AnalisarShafts, TracarRamal, OneClickModelling, Ventilacao, FerramentasMep, CriarJuncoes`.
- [ ] **Step 2:** acrescentar o botão grande, texto `Analisar\nShafts`, painel Estudos Preliminares, comando `TrichesMEP.Hidro.Comandos.AnalisarShafts`, dica "Escolha as prumadas e as áreas na planta. A ferramenta sugere locais junto a pilar ou parede e mede rota, vigas e queda. Só altera o modelo em Inserir marcados."; o proxy `Cmd_AnalisarShafts`; e a nova sequência no `empacotar.ps1`.
- [ ] **Step 3:** ícone pelo processo de `docs/ICONES.md`. **Portão do usuário:** aprovar a arte. Sem ela, o PR fica em rascunho.
- [ ] **Step 4:** guia curto, com a mesma linha fixa da janela sobre o que o comprimento não inclui, com as zonas de sobrepressão do desvio, que a ferramenta não confere, e com a descida da curva: os 80 mm servem a joelho ou curva curta, e curva longa pede perto de 145 mm. README, CHANGELOG em `[Não lançado]` e roteiro em `docs/HOMOLOGACAO.md` com: vínculo RVT, vínculo IFC, vínculo descarregado, sem forro, `fechar-calculando`, inserção, um Ctrl+Z, nova análise, abrir outro comando com a sessão aberta, e comando Laje do TrichesMEP ignorando a família.
- [ ] **Step 5:** `tools/verificar.ps1` completo. Esperado: todas as etapas APROVADA.
- [ ] **Step 6:** commit `feat(shafts): botão Analisar Shafts`.

**Portão do usuário:** instalar o pacote de revisão com o Revit fechado e `-AtualizarLoader`, e rodar o roteiro numa cópia descartável.

## Fora deste plano

Tudo o que a spec lista em "Não objetivos" e "Fica para depois", mais release e mudança de versão.
