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
| Passo dos candidatos na face | 250 mm |
| Recuo na frente de porta e janela | 600 mm |
| Distância mínima entre locais da mesma face | 500 mm |
| Encosto de Meu ponto | 300 mm |
| Busca de célula livre para a prumada | 500 mm |
| Laje mais próxima em abertura | 1000 mm |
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
2. **Elementos do teto:** entram lajes e vigas com o topo entre 2/3 do pé-direito estrutural e 500 mm acima do nível superior. Isso separa o teto de vigas de escada e do piso.
3. **Ponto da rota no shaft:** a célula livre mais próxima do centro, dentro do retângulo.
4. **Cor, janela e atalhos:** padrão das janelas de sessão do Hidro (`FonteDasJanelas`, `BotoesDasJanelas`).
5. **Entrega em três PRs:** Core (Tarefas 1–6), leitura e família (7–8), sessão, inserção e faixa (9–11). O botão só aparece no último.

## Review Focus

1. **Prumada encostada num pilar:** a rota sai da célula livre próxima, com aviso, em vez de reprovar tudo. Teste na Tarefa 4: `PrumadaEncostadaNoPilarSaiDaCelulaLivre`.
2. **Vínculo da EST girado ou deslocado:** o prisma cai no lugar certo do modelo. Ensaio nativo na Tarefa 7, caso `vinculo-girado`.
3. **Duas regiões de destino, ou destino dentro de área sem tubo:** vale o destino alcançável mais próximo; se nenhum for, o motivo cita o destino. Teste na Tarefa 6: `DestinoInalcancavelDizQueEDestino`.
4. **Número digitado com vírgula ou ponto:** "2,60" e "2.60" valem 2,60 m; "260" é recusado com a unidade esperada. Teste na Tarefa 2: `LeMetrosComVirgulaOuPonto`.
5. **Fechar o documento durante o cálculo:** o cálculo é cancelado e nada toca o Revit. Ensaio nativo na Tarefa 9, caso `fechar-calculando`.

## Arquivos

```text
src/TrichesMEP.Hidro.Core/Shafts/
  Prisma.cs  PavimentoLido.cs            retrato do modelo
  AlturasInformadas.cs  AlturasDoPavimento.cs
  PerfilDaRota.cs  GradeDeRotas.cs  BuscaDeRotas.cs
  PrumadaDeEntrada.cs  DimensoesDoShaft.cs
  LocalDeShaft.cs  GeradorDeCandidatos.cs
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
- Create: `src/TrichesMEP.Hidro.Core/Shafts/Prisma.cs`, `PavimentoLido.cs`
- Modify: `src/TrichesMEP.Hidro.Core/ModelagemHidrossanitaria/ContornoImplantacao.cs` (`Interior` passa de `private` a `internal`)
- Test: `tests/TrichesMEP.Hidro.Core.Tests/Shafts/PrismaTests.cs`, `PredioFicticio.cs`

**Interfaces:**
- Consumes: `ContornoImplantacao.Interior`, `Projetar` e `Sobrepoe`.
- Produces:

```csharp
public enum CategoriaDoPrisma { Laje, Viga, Pilar, ParedeEstrutural, ParedeLeve, Piso, Forro, PortaOuJanela, Escada, NaoClassificado }

public sealed class Prisma
{
    public Prisma(string referencia, CategoriaDoPrisma categoria, IReadOnlyList<Ponto> contorno,
        IReadOnlyList<IReadOnlyList<Ponto>> furos, double fundoMm, double topoMm);
    public bool Contem(Ponto ponto);              // dentro do contorno e fora dos furos
    public bool ContemNoContorno(Ponto ponto);    // ignora furos
    public double DistanciaMm(Ponto ponto);       // 0 se Contem
    public bool Sobrepoe(IReadOnlyList<Ponto> poligono);
}

public sealed class PavimentoLido
{
    public PavimentoLido(double nivelMm, double nivelAcimaMm, IReadOnlyList<Prisma> elementos);
    public IReadOnlyList<Prisma> LajesDoTeto { get; }   // decisão 2
    public IReadOnlyList<Prisma> VigasDoTeto { get; }   // decisão 2
    public IReadOnlyList<Prisma> LajesDoPiso { get; }   // topo a até 500 mm do nível
    public IReadOnlyList<Prisma> VigasDoPiso { get; }
    public IReadOnlyList<Prisma> Da(params CategoriaDoPrisma[] categorias);
}
```

`Da` só devolve pilar, parede, porta, janela, escada e não classificado que ocupem algo entre o nível + 100 mm e o nível acima − 500 mm. Assim, o pilar que termina no piso conta só no pavimento de baixo.

`PredioFicticio` monta o prédio dos testes: 10 × 8 m, nível 0, nível acima 3150, laje do teto 3000–3150, laje do piso −150–0, forro 2500–2550, piso acabado com topo 0 e pilar `P1` de 300 × 300 centrado em (5000, 4000). Tem um método por variação (`ComViga`, `SemForro`, `ComParedeLeve`…), cada um devolvendo um `PavimentoLido` novo.

- [ ] **Step 1: testes que falham**

```csharp
[Fact] public void FuroFicaForaDoPrismaMasDentroDoContorno()
{
    Prisma laje = PredioFicticio.LajeComFuro();              // furo de (1000,1000) a (2000,2000)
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
[Fact] public void PilarQueTerminaNoPisoNaoContaNoAnalisado()   // pilar de -3000 a 0: Da(Pilar) vazio
[Fact] public void RecusaContornoDegeneradoEAlturaInvertida()   // ArgumentException nos dois
```

- [ ] **Step 2:** rodar o filtro `Core.Tests.Shafts`. Esperado: não compila, falta `Prisma`.
- [ ] **Step 3:** implementar as duas classes com as assinaturas acima.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): retrato do pavimento`.

### Task 2: Alturas do pavimento

**Files:** Create `AlturasInformadas.cs`, `AlturasDoPavimento.cs`; Test `AlturasDoPavimentoTests.cs`

**Interfaces:**
- Consumes: `PavimentoLido`, `Prisma`.
- Produces:

```csharp
public enum OrigemDaMedida { Ausente, Lida, Informada }
public readonly struct MedidaDeAltura { public double ValorMm { get; } public OrigemDaMedida Origem { get; } }
public sealed class FaixaDeAltura { public double MinimoMm { get; } public double MaximoMm { get; } public OrigemDaMedida Origem { get; } }

public sealed class AlturasInformadas
{
    public static readonly AlturasInformadas Nenhuma;
    public AlturasInformadas(double? peDireitoMm, double? fundoDaLajeMm, bool emTodoOPavimento);
    public static bool TentarLerMetros(string texto, out double mm);   // aceita de 0,50 a 20,00 m
}

public sealed class AlturasDoPavimento
{
    public AlturasDoPavimento(PavimentoLido pavimento, AlturasInformadas informadas);
    public MedidaDeAltura PisoAcabado(Ponto ponto);
    public MedidaDeAltura FundoDaLaje(Ponto ponto);
    public MedidaDeAltura TopoDoForro(Ponto ponto);
    public double? FundoDaViga(Ponto ponto);        // a viga mais baixa no ponto
    public FaixaDeAltura Entreforro { get; }        // sobre a área das lajes do teto; nulo sem leitura
    public FaixaDeAltura PeDireito { get; }
    public FaixaDeAltura AlturaLivreAteALaje { get; }
    public bool FaltaPeDireito { get; }             // algum ponto sem forro lido nem informado
    public IReadOnlyList<string> Avisos { get; }    // ex.: piso acabado adotado na cota do nível
}
```

`FaltaPeDireito` e as faixas olham a área das lajes do teto. As faixas são amostradas a cada 500 mm.

- [ ] **Step 1: testes que falham**, com estes casos e valores:

| Teste | Entrada | Esperado |
|---|---|---|
| `LeEntreforroEPeDireito` | prédio padrão | entreforro 450, pé-direito 2500, `Lida` |
| `SemForroPedePeDireito` | `SemForro()` | `FaltaPeDireito`; altura livre 3000 |
| `InformadoPreencheSoOQueFalta` | forro só em x < 5000; pé-direito 2600 | topo 2550 `Lida` em x 2000; 2650 `Informada` em x 8000 |
| `InformadoVenceEmTodoOPavimento` | forro inteiro; 2600 com `emTodoOPavimento` | topo 2650 `Informada` |
| `NaAberturaUsaALajeProxima` | ponto a 500 mm da borda do furo | fundo da laje 3000 `Lida` |
| `LongeDaLajeFicaAusente` | furo de 3 × 3 m, ponto a 1500 mm da borda | `Ausente` |
| `SemPisoAcabadoAdotaONivel` | `SemPiso()` | 0 e um aviso |
| `LeMetrosComVirgulaOuPonto` | "2,60", "2.60", "260", "", "-1" | 2600, 2600, e três recusas |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar. Em ponto com mais de uma laje do teto vale o menor fundo.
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
}
public sealed class PerfilDaRota
{
    public static PerfilDaRota Calcular(IReadOnlyList<PontoDoPerfil> pontos, double eixoNaPartidaMm, double declividadePercentual);
    public double SobraMm { get; }
    public double EixoFinalMm { get; }
}
```

- [ ] **Step 1: testes que falham**

Limites comuns: partida 2865, máximo 2915, mínimo 2635, 1%, pontos a cada 100 mm até 8000.

| Teste | Mudança | Sobra | Eixo final |
|---|---|---|---|
| `RotaSemViga` | nenhuma | 150 | 2785 |
| `VigaRebaixaOEixo` | máximo 2715 em 3000 | 30 | 2665 |
| `DepoisDaVigaNaoVoltaASubir` | máximo 2715 em 3000 e 2915 depois | 30 | 2665 |
| `ForroAltoNoMeioLimitaASobra` | mínimo 2800 em 4000 | 25 | 2785 |
| `SemAlturaDaSobraNegativa` | máximo 2640 em 6000 | −15 | 2620 |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar numa passada: `eixo = min(eixo − Δd × i, eixoMaximo)`; `sobra = min(sobra, eixo − eixoMinimo)`.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): sobra de queda ao longo da rota`.

### Task 4: Grade e busca de rotas

**Files:** Create `GradeDeRotas.cs`, `BuscaDeRotas.cs`; Test `BuscaDeRotasTests.cs`

Base: `.local/shafts/Rota.cs` (fora do git). Portar só o Dijkstra de 8 vizinhos, sem cortar quina de obstáculo. A penalidade por faixa e os números do estudo não vêm.

**Interfaces:**
- Consumes: `PavimentoLido`, `AlturasDoPavimento`, `PerfilDaRota`.
- Produces:

```csharp
public sealed class Rota
{
    public IReadOnlyList<Ponto> Pontos { get; }           // Z = eixo do tubo; colineares removidos
    public double ComprimentoMm { get; }
    public double SobraMm { get; }
    public IReadOnlyList<string> Vigas { get; }           // referências, sem repetir
    public IReadOnlyList<string> ParedesAtravessadas { get; }
}
public sealed class GradeDeRotas
{
    public GradeDeRotas(PavimentoLido pavimento, AlturasDoPavimento alturas,
        IReadOnlyList<IReadOnlyList<Ponto>> areasSemTubo, double diametroExternoMm, double descidaDaCurvaMm);
    public Ponto? CelulaLivreProxima(Ponto ponto, double alcanceMm);
    public Ponto? CelulaLivreDentro(IReadOnlyList<Ponto> poligono);   // a mais próxima do centro
}
public sealed class BuscaDeRotas
{
    // Calcula os campos uma vez; Ate consulta cada local.
    public static BuscaDeRotas DaPrumada(GradeDeRotas grade, Ponto prumada, double declividadePercentual, CancellationToken cancelar);
    public static BuscaDeRotas DoDestino(GradeDeRotas grade, IReadOnlyList<IReadOnlyList<Ponto>> destinos, double declividadePercentual, CancellationToken cancelar);
    public bool TemPartida { get; }
    public bool PartidaDeslocada { get; }
    public ResultadoDaBusca Ate(IReadOnlyList<Ponto> retanguloDoShaft);
}
public enum SituacaoDaBusca { ComRota, SemRota, SemQueda }
public sealed class ResultadoDaBusca { public SituacaoDaBusca Situacao { get; } public Rota Rota { get; } }
```

Regras que a assinatura não mostra:
- Uma célula é bloqueada por pilar, parede estrutural, não classificado, área sem tubo ou altura livre negativa. O obstáculo cresce `diâmetro/2 + 30`.
- Viga cobre a célula quando a distância até ela é menor que `diâmetro/2 + 30`.
- Laje, forro ou piso ausente no ponto bloqueia a célula. A análise já terá pedido o valor.
- Um campo por altura livre distinta, arredondada para baixo a 10 mm. O campo `h` bloqueia células com altura livre menor que `h`.
- `DoDestino` busca do destino para fora e devolve a rota invertida: o perfil parte do shaft.
- Partida = `fundo da laje − diâmetro/2 − descidaDaCurvaMm` no início da rota.
- `CelulaLivreDentro` nula vale `SemRota`.

- [ ] **Step 1: testes que falham**, com DN 100 e externo 110 e descida de 80:

| Teste | Situação | Esperado |
|---|---|---|
| `RotaRetaMedeOComprimento` | (1000,1000) → (7000,1000) | 6000 ± 100; sobra 170 ± 1 |
| `DiagonalUsaPassosDe45` | (1000,1000) → (3000,3000) | 2828 ± 142 |
| `ContornaOPilar` | pilar entre os pontos | nenhum ponto a menos de 85 mm do pilar |
| `VigaAltaEhContadaEAtravessada` | viga 2800 no caminho | 1 viga; `ComRota` |
| `DesviaDaVigaQueNaoDeixaQueda` | viga 2725 no caminho curto, 2900 no longo | rota pela 2900 |
| `VigaRenteAoForroBloqueia` | viga 2600 de fachada a fachada | `SemRota` |
| `SemQuedaEhDiferenteDeSemRota` | viga 2725 de fachada a fachada, 4 m de rota depois dela | `SemQueda` |
| `LajeRebaixadaLimitaOEixo` | laje com fundo 2800 em x > 4000 | eixo ≤ 2715 a partir dali |
| `ParedeLeveEhTravessia` | parede leve no caminho | 1 parede, sem desvio |
| `PrumadaEncostadaNoPilarSaiDaCelulaLivre` | prumada a 60 mm da face | `PartidaDeslocada`; `ComRota` |
| `PrumadaPresaNaoTemPartida` | prumada no centro de bloco de 2 × 2 m | `TemPartida` falso |
| `RotaDoDestinoParteDoShaft` | destino em x > 9000 | primeiro ponto no shaft, eixo decrescente |
| `CancelamentoInterrompe` | token já cancelado | `OperationCanceledException` |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar. Na escolha final: rota viável mais curta; no empate, maior sobra.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): rotas no entreforro`.

### Task 5: Prumadas, tamanho e candidatos

**Files:** Create `PrumadaDeEntrada.cs`, `DimensoesDoShaft.cs`, `LocalDeShaft.cs`, `GeradorDeCandidatos.cs`; Test `DimensoesDoShaftTests.cs`, `GeradorDeCandidatosTests.cs`

**Interfaces:**
- Consumes: `PavimentoLido`, `Prisma`, `DeclividadeRamal.MinimoUsual`.
- Produces:

```csharp
public enum RedeDaPrumada { Esgoto, Gordura, Servico, Ventilacao }
public sealed class PrumadaDeEntrada
{
    public PrumadaDeEntrada(string nome, RedeDaPrumada rede, Ponto ponto, double dnMm, double? diametroExternoMm, double? declividadePercentual);
    public bool TemRota { get; }                 // falso em ventilação
    public double DnDoDesvioMm { get; }          // mínimo 100, exceto ventilação
    public double DiametroNoShaftMm { get; }     // decisão 1
    public double DeclividadePercentual { get; } // nunca abaixo de MinimoUsual(DnDoDesvioMm)
}
public sealed class DimensoesDoShaft
{
    public DimensoesDoShaft(double larguraMm, double profundidadeMm);
    public static DimensoesDoShaft Sugerir(IReadOnlyList<PrumadaDeEntrada> prumadas);
}
public sealed class LocalDeShaft
{
    public Ponto Centro { get; }
    public Ponto Direcao { get; }                // unitário ao longo da face
    public DimensoesDoShaft Dimensoes { get; }
    public IReadOnlyList<Ponto> Retangulo { get; }
    public string Apoio { get; }                 // nulo quando solto
    public int Face { get; }                     // índice da face no contorno do apoio
    public bool DoUsuario { get; }
}
public enum MotivoDeDescarte { Nenhum, ForaDaLaje, AreaSemShaft, Obstruido, PortaOuJanela, VigaDoPiso, EstruturaAbaixo, SemRota, SemQueda }
public enum SituacaoDoShaft { Sugerido, Aprovado, Descartado }
public sealed class ShaftExistente
{
    public ShaftExistente(string codigo, SituacaoDoShaft situacao, IReadOnlyList<Ponto> retangulo);
}
public sealed class VerificacaoDoLocal
{
    public MotivoDeDescarte Motivo { get; }
    public string Referencia { get; }            // elemento que causou o descarte
    public string JaInserido { get; }            // código do shaft sugerido no mesmo lugar
    public IReadOnlyList<string> Avisos { get; }
}
public sealed class GeradorDeCandidatos
{
    public GeradorDeCandidatos(PavimentoLido analisado, PavimentoLido abaixo,
        IReadOnlyList<IReadOnlyList<Ponto>> areasSemShaft, IReadOnlyList<ShaftExistente> existentes);
    public IReadOnlyList<LocalDeShaft> Gerar(DimensoesDoShaft dimensoes);
    public LocalDeShaft DoUsuario(Ponto clique, DimensoesDoShaft dimensoes);
    public VerificacaoDoLocal Verificar(LocalDeShaft local);   // só os motivos geométricos
}
```

`abaixo` nulo significa que não há pavimento inferior. `areasSemShaft` recebe os dois tipos de área da spec.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `SugereTamanhoPelaFila` | três DN 100, externo 110 | 530 × 210 |
| `Dn75UsaODesvioDe100` | uma DN 75, externo 75 | 210 × 210 |
| `VentilacaoOcupaEspacoSemRota` | DN 100 + ventilação DN 75, externo 75 | 335 × 210; `TemRota` falso |
| `DeclividadeNaoFicaAbaixoDoMinimo` | 0,5% informado, DN 100 | 1 |
| `EncostaNasQuatroFacesDoPilar` | pilar 300, shaft 210 × 210 | 8 locais, um em cada canto de cada face |
| `FaceCurtaNaoGeraLocal` | pilar 300, shaft 530 | nenhum |
| `FaceLongaAndaDe250Em250` | parede 2000, shaft 530 | inícios 0, 250, 500, 750, 1000, 1250 e 1470 |
| `CliquePertoEncostaNaFace` | clique cujo retângulo fica a 200 mm da face | `Apoio` preenchido |
| `CliqueLongeFicaSolto` | a 800 mm | `Apoio` nulo; aviso "Solto no ambiente: pede aval da ARQ" |

Mais um teste por motivo geométrico, nomeado `Descarta<Motivo>`, e estes de contraste: `AberturaExistenteSoAvisa`, `ParedeLeveAbaixoSoAvisa`, `PortaA700NaoDescarta`, `AprovadoObstrui`, `SugeridoMarcaJaInserido`, `DescartadoEhIgnorado`, `EscadaContaComoAreaSemShaft`, `SemPavimentoAbaixoNaoFalha`.

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar. Os motivos seguem a ordem do enum; vale o primeiro. O elemento de apoio não conta como obstrução do próprio local.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte inteira e commit `feat(shafts): candidatos junto a pilar e parede`.

### Task 6: Análise completa

**Files:** Create `PedidoDeAnalise.cs`, `ResultadoDaAnalise.cs`, `AnaliseDeShafts.cs`; Test `AnaliseDeShaftsTests.cs`, `EstudoDeReferenciaTests.cs`; Modify `tests/api-publica/referencia/` (acréscimos do Core) e a contagem no README dela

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
    public IReadOnlyList<IReadOnlyList<Ponto>> AreasSemShaft { get; }
    public IReadOnlyList<IReadOnlyList<Ponto>> AreasSemTubo { get; }
    public IReadOnlyList<IReadOnlyList<Ponto>> Destinos { get; }  // vazio: sem trecho 2
    public IReadOnlyList<ShaftExistente> Existentes { get; }
    public IReadOnlyList<Ponto> PontosDoUsuario { get; }
    public IReadOnlyList<string> PendenciasDaLeitura { get; }
}
public sealed class LocalAnalisado
{
    public LocalDeShaft Local { get; }
    public VerificacaoDoLocal Verificacao { get; }
    public IReadOnlyList<Rota> Trecho1 { get; }
    public Rota Trecho2 { get; }                                   // nulo sem destino
    public double ComprimentoMm { get; }
    public double SobraMm { get; }                                 // a menor entre os trechos
    public IReadOnlyList<string> Vigas { get; }
    public IReadOnlyList<string> Travessias { get; }
    public IReadOnlyList<string> Avisos { get; }
}
public sealed class ResultadoDaAnalise
{
    public IReadOnlyList<LocalAnalisado> Locais { get; }
    public IReadOnlyList<LocalAnalisado> Descartados { get; }
    public IReadOnlyList<string> Pendencias { get; }
    public bool Conferido { get; }                                 // Pendencias vazia
}
public static class AnaliseDeShafts
{
    public const double DescidaPadraoMm = 80;
    public static string MotivoParaNaoAnalisar(PedidoDeAnalise pedido);   // nulo quando pode
    public static ResultadoDaAnalise Executar(PedidoDeAnalise pedido, IProgress<double> progresso, CancellationToken cancelar);
}
```

- [ ] **Step 1: testes que falham**

| Teste | Esperado |
|---|---|
| `SemPrumadaComRotaNaoAnalisa`, `SemPeDireitoNaoAnalisa`, `DestinoSemPavimentoDeBaixoNaoAnalisa`, `PrumadaPresaENomeada` | `MotivoParaNaoAnalisar` diz o que fazer; o último cita o nome da prumada |
| `SomaOsTrechosDeTodasAsPrumadas` | comprimento = soma dos trechos 1 + trecho 2 |
| `Trecho2UsaOMaiorDnEAMaiorDeclividade` | grupo DN 100 a 1% e DN 150 a 2%: trecho 2 com DN 150 a 2% |
| `OrdenaPorFaixaDepoisSobra` | 10,1 m com sobra 40 mm fica depois de 10,4 m com 90 mm e antes de 10,6 m com 200 mm |
| `MesmaEntradaMesmoResultado` | duas execuções e prismas embaralhados dão a mesma lista |
| `RemoveVizinhosDaMesmaFace` | nenhum par a menos de 500 mm na mesma face; no máximo 20 locais achados |
| `PontoDoUsuarioReprovadoFicaNaLista` | está em `Locais`, com o motivo, depois dos viáveis |
| `SobraPequenaAvisa` | sobra 15 mm gera aviso; 20 mm não |
| `SemEstruturaLidaNaoEhConferido` | sem viga ou sem laje na EST: `Conferido` falso |
| `PendenciaDaLeituraMarcaOResultado` | `Conferido` falso e texto preservado |
| `DestinoInalcancavelDizQueEDestino` | `SemRota`, com `Referencia` "destino" |
| `AreaSemTuboValeNoPavimentoDeBaixo` | trecho 2 desvia da área; área só sem shaft não o afeta |
| `VentilacaoAvisaQueNaoFoiTracada` | aviso presente, comprimento sem ela |
| `PavimentoGrandeEmAteDezSegundos` | 30 × 30 m, 12 prumadas, 6 alturas de viga |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar. Verificar a geometria antes de buscar rota; reaproveitar a grade entre prumadas do mesmo diâmetro; percorrer os locais já em ordem e tirar os vizinhos; pontos do usuário não entram no corte de 500 mm nem no limite de 20.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5: estudo de referência.** `EstudoDeReferenciaTests` lê `.local/shafts/`. Um atributo derivado de `FactAttribute` preenche `Skip` quando a pasta não existe. Os pontos, cotas e nomes ficam num JSON em `.local/shafts/referencia.json`, criado a partir dos scripts do estudo; o código do teste não os cita. Asserções: nenhum shaft marcado `mantido` cai por viga; o marcado `reprovado` termina em `SemQueda` ou `SemRota`. Se uma falhar, parar e levar ao usuário a diferença entre o estudo e o cálculo, sem ajustar constante para passar.
- [ ] **Step 6:** `tools/verificar.ps1` completo. Esperado: todas as etapas APROVADA.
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
- [ ] **Step 3:** implementar `PrismaDoElemento`: contorno e furos da face horizontal inferior quando ela é plana; senão, envoltória em planta com fundo mínimo, topo máximo e aviso.
- [ ] **Step 4:** implementar coletor e papéis conforme "Leitura do modelo" da spec: modelo genérico classificado pelo tipo IFC, sem tipo vira `NaoClassificado` com pendência, elemento ilegível vira pendência com id e fonte, vínculo descarregado vira pendência, opção secundária fica fora com aviso.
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
- Modify: `src/TrichesMEP.Hidro/faixa.json`, `src/TrichesMEP.Hidro.Loader/faixa-padrao.json`, `Proxies.cs`, `tools/empacotar.ps1`, `tests/TrichesMEP.Hidro.Loader.Tests/FaixaDefTests.cs`, `README.md`, `CHANGELOG.md`, `docs/HOMOLOGACAO.md`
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
