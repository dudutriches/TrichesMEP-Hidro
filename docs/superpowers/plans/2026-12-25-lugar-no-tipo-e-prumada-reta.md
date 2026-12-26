# Analisar Shafts: lugar no tipo e prumada reta — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** dar um lugar de shaft para cada aparelho na planta do tipo, dizer até que teto a prumada desce reta e levar os tubos dela para a análise da transição.

**Architecture:** o Core ganha três peças: a descida (até onde os tubos de um shaft passam, e em que posição), a malha que separa os ambientes de um pavimento e a análise por aparelho. A análise de hoje passa a carregar a descida em cada local. O add-in lê todos os pavimentos numa passada, com as peças reconhecidas pelo nome, e a mesma janela mostra os dois modos.

**Tech Stack:** C#, `net48`, Newtonsoft 13.0.3, xUnit 2.9.2, API do Revit 2023, WPF feito em código.

**Spec:** [`docs/superpowers/specs/2026-12-25-lugar-no-tipo-e-prumada-reta-design.md`](../specs/2026-12-25-lugar-no-tipo-e-prumada-reta-design.md), que completa a de [23/12/2026](../specs/2026-12-23-analise-de-shafts-design.md). Quem executa lê as duas. Onde o plano calar, vale a especificação.

## Global Constraints

- Branch `feat/shafts-prumada-reta`. Um commit por tarefa, só com os arquivos dela. Push, PR, merge, instalação e comando no Revit só com pedido do usuário.
- `net48`, sem `record` nem `init`; `Nullable` e `ImplicitUsings` desligados. Core só com BCL e Newtonsoft.
- Identificadores em português sem acento; textos e comentários em português do Brasil. Milímetros no Core, com a unidade no nome. Ponto em planta usa `Ponto` com `Z = 0`.
- Uma responsabilidade por classe, tipos do Core imutáveis, nenhum estado estático gravável no Core, cada constante uma vez e com nome, nenhuma opção para uso futuro.
- Até 140 linhas e 25 decisões por método, sem linha nova em `tests/arquitetura/limites.tsv`. Até 250 linhas por arquivo novo. `AnaliseDeShafts`, `GeradorDeCandidatos`, `SessaoShafts` e `JanelaShafts` já passam disso: neles só entra a chamada à peça nova.
- Tipo do Core usado pelo add-in ou pelos testes é `public`; o resto é `internal`, sem `InternalsVisibleTo`. Os tipos de resultado novos (`TuboDaDescida`, `ObstaculoDaDescida`, `DescidaReta`, `VaoFechado`, `Aparelho`, `LugarNoTipo`) têm um construtor público, com os membros que não se calculam dos outros, na ordem em que o plano os lista, e um getter por membro: é com ele que os testes da lista, da janela e da inserção montam um caso pronto.
- **As assinaturas de `Core/Shafts` podem mudar**, porque a API de Shafts nasceu neste ramo e nunca saiu numa versão. As de fora de Shafts, não. Toda tarefa que muda API pública atualiza `tests/api-publica/referencia/` (CRLF, ordenado) e as contagens de `tests/api-publica/README.md` no mesmo commit.
- Repositório público: nenhum nome de cliente, de projeto, de escritório nem de fabricante, e nenhum caminho de perfil. Dado real só em `.local/`. "Jacuzzi" e "whirlpool" ficam na tabela de nomes, como nome comum de banheira.
- Não descompilar plugin de terceiros. Sem dublê da API do Revit nos testes.
- O prédio girado dá a mesma resposta: nenhuma conta usa os eixos do modelo como direção do prédio, e nenhum empate é decidido por ruído (`Medida.SemRuido`).
- Os textos entre aspas, aqui e na especificação, são os da tela, ao pé da letra.
- Com a saída não informada, e sem box nem aparelho no modelo, nada muda na análise de hoje.
- Valores novos. Cada um mora na classe que o usa; os de 23/12 continuam valendo:

| Constante | Valor |
|---|---|
| Diâmetro externo do DN 100 que a ferramenta soma | 101,6 mm |
| Entre tubos e deles às pontas do shaft | 10 mm; no shaft justo escolhido pelo usuário, a que houver |
| Passo das posições do tubo | 25 mm |
| Margem do tubo em vão, vaga, escada, área e louça | 9 mm, num quadrado na direção do shaft |
| Recuo da frente do vão, de cada ponta | o menor entre 60 mm e um terço da largura |
| Porta | fundo do vão a menos de 100 mm do nível |
| Louça embaixo do canto, no próprio pavimento | cobre o eixo do shaft, sem 50 mm em cada ponta; na ordem, o canto conta 1000 mm a mais |
| Peça desenhada no nível | meio da altura a até 100 mm abaixo dele |
| Ponto do aparelho | anda pelo corpo, de 5 em 5 mm, até 20 mm de toda barreira |
| Tubo que toca a estrutura | centro a menos de raio − 1 mm |
| Tubo dentro de parede comum de mais de 60 mm (`ParedeFinaMm`) que avisa | mais de 20 mm |
| Folga até a estrutura que avisa | menos de 30 mm |
| Aparelho que puxa a ventilação | corpo a até 3000 mm do retângulo do shaft |
| Célula da malha dos ambientes; plano de corte | 25 mm; nível + 1500 mm |
| Malha além da caixa dos aparelhos; além da caixa das barreiras | 20 m; 1 m. Vale a menor |
| Ponta de parede que cresce na malha | 50 mm |
| Vão fechado | 0,012 a 0,6 m², lado maior até 2000 mm, a até 2000 mm do aparelho (até a Tarefa 7b, 0,35 m² e sem teto no lado) |
| Camadas da mesma parede | contornos a até 1 mm um do outro; envoltória do par com a área da soma, a menos de 1 mm × o maior lado dela; altura comum de 2/3 ou mais da maior; com fundos diferentes, o de fundo mais alto deitado no outro, a até 1 mm |
| Bloco de parede | contorno, sem os furos, com 75% ou mais do retângulo; 400 a 1200 mm × 101,6 mm ou mais, até 0,6 m²; sem pilar nem parede estrutural no centro |
| Lado do bloco que serve | 2/3 ou mais das amostras, uma a cada 50 mm; na frente, 20 mm fora da face ou, atrás de parede fina, até 80 mm; nas costas, barreira a 20 a 100 mm; ponta: 70 mm além dela, a 20 e a 80 mm atrás da frente; livre é a mais de 1 mm; parede de até 60 mm (`ParedeFinaMm`) não tapa nem encosta |
| Bloco que é o próprio shaft, na descida | parede inteira dentro do retângulo dele crescido 50 mm |
| Dono do vão | espessura até 400 mm, com a fresta de até 25 mm contada como parede; raios como os do bloco, um por parte de 50 mm; ambiente de mais de 0,5 m²; empate de 20 mm na parede; nele, é dono também quem vê 2/3 ou mais do maior trecho (até a Tarefa 7b, 50 mm no trecho) |
| Vão do ambiente ao lado | trecho visto de 100 mm ou mais; no bloco, também aparelho ou louça do dono a até 2000 mm dele |
| Canto | a até 3000 mm; quinas a menos de 200 mm são a mesma; outro canto a até 1000 mm |
| Ponta que encosta | três pontos, a −0,4, 0 e +0,4 da profundidade, 10 mm além da ponta, dentro da parede ou a até 1 mm dela |
| Frente de porta e janela no tipo | 20 mm a menos em cada ponta da largura |
| Shaft do tipo | 750 × 120 mm no chuveiro, 450 × 120 mm nos outros; encurta de 50 em 50 mm, até 400 mm ou até o que os tubos obrigatórios pedem, o que for maior |
| Aparelhos repetidos; serviço; perto de shaft de banheiro | menos de 300 mm; até 1500 mm; menos de 2500 mm |
| Ponto sem lugar no corpo; clique em parede ou vão | ambiente a até 400 mm, 20 mm para dentro |
| Painel sem nome que pode ser box | a até 1000 mm de um chuveiro |

## Como rodar os testes

Os comandos e os cinco grupos da suíte estão em "Como rodar os testes" do [plano de 23/12](2026-12-23-analise-de-shafts.md). O filtro por passo é `FullyQualifiedName~Core.Tests.Shafts`. Linha de base do Core em 25/12: **2.480 testes, 0 falha**; add-in 282, Loader 126. No fim das Tarefas 4, 9 e 12b, `tools/verificar.ps1 -DotNet $DotNet`, sozinho na máquina, porque mede desempenho.

## Decisões deste plano

1. **Barreiras.** A descida é uma fila de barreiras: a laje do analisado e, depois, cada pavimento com a laje de piso dele. `Vencidos` conta quantas os tubos cruzam: 0 em "não desce", o total em quem chega ao fim. É a medida de "desce mais" em toda a ferramenta.
2. **Conferir e procurar são contas separadas.** `Conferir` responde por tubos em posição dada. `NaMelhorPosicao` acha as posições e termina em `Conferir`. Assim, os testes comparam a busca com todas as combinações possíveis.
3. **A peça lida não é prisma.** Louça, bancada, box e aparelho vêm em `PecaLida`, e a rota, as alturas e os candidatos não os veem.
4. **A ordem nova da transição sai com o botão**, na entrega 4, como na ordem de entrega aprovada. As duas partes são as Tarefas 12a e 12b.
5. **Entregas:** Tarefas 1 a 7b, "Reto até" na análise de hoje; 8a a 11, um lugar por aparelho; 12a e 12b, levar para a transição; 13, documentos.
6. **O que cada uma espera:** a 2, a 5 e a 7 esperam só a 1 e podem andar ao mesmo tempo, em worktrees separados. A 3 espera a 2; a 4, a 3; a 5b, a 5; a 6a, a 4, a 5 e a 7; a 6b, a 6a; a 7b, a 2 e a 7; a 8a, a 3 e a 7b; a 8b, a 8a; a 9, a 4 e a 8b; a 10a, a 6b e a 8a; a 10b, a 8b e a 10a; a 11, a 9; a 12a, a 4; a 12b, a 9, a 10b e a 12a; a 13, todas. A 10a e a 10b, da janela, andam ao mesmo tempo que a 8b e a 9, do cálculo; a 9 e a 10b mexem em `SessaoShafts`, e quem junta resolve ali. Quem junta as pistas regera a referência da API e as contagens do README.

## Review Focus

1. **Dois níveis com o mesmo nome** ("Cobertura" duas vezes): cada um é uma saída, e a escolha não troca de nível. `DoisNiveisDeMesmoNomeSaoDuasSaidas`, Tarefa 4.
2. **Elemento perdido a quilômetros do prédio:** a malha dos ambientes não cresce, e a conta termina. `ElementoPerdidoLongeNaoAumentaAMalha`, Tarefa 7.
3. **Ambiente aberto para fora** por varanda ou por falha de modelagem: o aparelho ainda recebe lugar, e o vão ao alcance dele, que ficou sem dono, serve. `AparelhoEmAmbienteAbertoUsaOVao`, Tarefa 8a.
4. **Peça com nome vazio, nulo ou só no tipo:** não derruba a leitura, e vale o nome que houver. `NomeVazioNaoEPeca` e `NomeSoNoTipoVale`, Tarefa 1.
5. **O modelo muda, ou o vínculo é recarregado, entre a análise e "Levar para a transição":** a janela pede outra análise, e nenhuma escolha é trocada. `LevarDepoisDeOModeloMudarPedeOutraAnalise`, Tarefa 12b.

## Arquivos

```text
src/TrichesMEP.Hidro.Core/Shafts/
  PecaPeloNome.cs  PecaLida.cs                         o que a peça é (T1)
  SaidaDoEsgoto.cs  CaminhoDaDescida.cs                pavimentos da descida e a saída (T2, T4)
  ObstaculoDaDescida.cs  BarreiraDaDescida.cs          o que para e o que avisa num pavimento (T2)
  FrenteDeVao.cs                                       a faixa na frente de porta, janela e box (T2)
  DescidaReta.cs  ArranjoDosTubos.cs                   até onde desce, e em que posição (T2, T3)
  TextoDaDescida.cs                                    valores, motivos e observações (T3)
  AmbientesDoPavimento.cs  MalhaDePlanta.cs            malha, ambientes e vãos (T7)
  VaoFechado.cs  VidroDeBox.cs                         dono do vão; painel do chuveiro (T7)
  BlocoDeParede.cs                                     o shaft que a arquitetura desenha cheio (T7b)
  CamadasDaParede.cs                                   as partes da mesma parede, numa só (T5b)
  Aparelho.cs  LugarNoTipo.cs  PedidoPorAparelho.cs    entrada e linha do tipo (T8a)
  AparelhosDoPavimento.cs                              lidos e clicados, juntos por ambiente (T8a)
  LugaresDoAparelho.cs  AnalisePorAparelho.cs          vão, cantos e a lista (T8a, T8b, T9)
  LinhasDoTipo.cs                                      linha dividida, recolhida e a ordem (T9)
  TubosDaTransicao.cs                                  da linha que parou para a análise de hoje (T12a)
src/TrichesMEP.Hidro/Revit/Shafts/LeitorDePecas.cs  LeituraDaSessao.cs  (T5)  CaminhoDaSessao.cs  (T6a)  TransicaoDoShaft.cs  (T12b)
src/TrichesMEP.Hidro/Janelas/GrupoDeAparelhos.cs  ListaDeLugares.cs  ListaMarcavel.cs  (T10a, T10b)
tests/TrichesMEP.Hidro.Core.Tests/Shafts/PredioEmTorre.cs  e um arquivo de teste por classe nova
```

---

## Entrega 2 — "Reto até" na análise de hoje

### Task 1: Nome da peça e rede pluvial

**Files:** Create `PecaPeloNome.cs`, `PecaLida.cs`; Modify `PrumadaDeEntrada.cs`, `AnaliseDeShafts.cs` (um aviso e uma recusa), `RegrasDaLeitura.cs`; Test `PecaPeloNomeTests.cs`, `RegrasDaLeituraTests.cs`, `AnaliseDeShaftsTests.cs` e, no add-in, `CalculoDeShaftsTests.cs` (cita a recusa antiga); API de referência.

**Interfaces** — Produces:

```csharp
public enum TipoDePeca { Nenhuma, Chuveiro, Pia, Tanque, Lavadora, Bacia, Lavatorio, Banheira, Bancada, Box }
public static class PecaPeloNome { public static TipoDePeca De(string nome, string tipo); }   // cada um pode ser nulo ou vazio
public sealed class PecaLida
{
    public PecaLida(TipoDePeca tipo, RegiaoEmPlanta corpo, double fundoMm, double topoMm, string referencia);
    // um getter por parâmetro; recusa Nenhuma, corpo nulo e topo abaixo do fundo com ArgumentException
    public static IReadOnlyList<PecaLida> DoPavimento(IEnumerable<PecaLida> pecas, double nivelMm, double nivelAcimaMm);
    // o meio da altura em [nível − 100, nível de cima − 100): há chuveiro desenhado na altura do piso
}
public enum RedeDaPrumada { Esgoto, Gordura, Servico, Ventilacao, Pluvial }      // TemRota falso para Ventilacao e Pluvial
// RegrasDaLeitura
public static TipoDePeca Peca(PapelDaFonte papel, TipoLido? daCategoria, string classe, string nome, string tipo);
public static string Referencia(TipoDePeca peca, string id, string fonte);        // "Lavatório 1234 (ARQ)", "Vidro de box 9"
```

O texto da busca é `nome + " | " + tipo`, sem o tipo quando ele já está no nome. Normalizar: minúsculas em cultura invariante, forma D sem acento, "_", quebra de linha e espaços seguidos como um espaço, pontas aparadas. Vale a primeira linha cujo primeiro padrão casa e cujo segundo, quando há, não casa:

```text
Nenhuma    \bassento|\bcaixa (para bacia|acoplada (para|com))|\bcx\.? acoplada|\bcoluna (para|suspensa)|\bsifao|\bvalvula|\bpapeleira|\bpaper|\bbarra|grab rail|\bporta.?toalha|\bregistro d|hose bibb|\bponto de|\btirante|\babrigo|seat\b.*seat
           menos  \b(bacia|vaso)\b.*\bcom (caixa|barra)|(^|\| )(bacia|vaso|lavatorio|pia|cuba|tanque|chuveiro|ducha|banheira)\b
Nenhuma    \bcama box|food ?box|\bh(obby|\.)? ?box|\bpingadeira|\bmontante|\bviga\b|\bmoldura|\breservatorio|caixa d.?agua|contrapiso|tanque de agua|\bralo\b
Box        box\b|(porta|cabine) de chuveiro
Nenhuma    ducha.?higienica
Nenhuma    monocomando.*(chuveiro|banho)|misturador.*banho|termostato
           menos  \bducha\b|chuveiro.* com 
Chuveiro   chuveir|\bducha\b|\bshower\b
           menos  automatic|sprinkler
Banheira   banheira|jacuzzi|whirlpool|\bbath\b
Nenhuma    torneira|misturador|monocomando|faucet|\bbica\b
           menos  \bcuba\b|\bcom torneira|lavatorio e torneira
Nenhuma    \bmictorio
Bacia      \bbacia|\bvaso\b|toilet|privada
           menos  cabine|cachepo|planta|\bflor|\bdecor
Lavadora   lava.?roupa|\blavadora\b|\bmaquina (de )?lava|lava.?e.?seca|washing ?machine
           menos  louca|dishwasher
Nenhuma    \blava(r|dora)?[ -]?(de )?loucas?|dishwasher
           menos  \bcuba|\bpia\b
Tanque     \btanque\b
Pia        \bpia\b|cuba.*(cozinha|\bcoz\b|embutir|\binox|stainless|\baco\b)|\bcoz(inha)?\b.*cuba|kitchen.*sink|sink.*kitchen
           menos  \blavatorio|\bpia (de )?(banheiro|canto|parede)
Lavatorio  lavator|lavabo mural|\bcubas?\b|cuba-|\bsink\b|basin|\bpia\b
Nenhuma    \bfogao|\bcooktop|\bhob\b|\bgeladeira|\brefriger|\bfrigobar|\bcervejeira
           menos  \bcozinha completa
Bancada    \bbancadas?\d*\b|cozinha completa|leiaute cozinha
```

`Peca` devolve `Nenhuma` nos papéis `Est` e `Ignorar` e nas classes de vazio e de ambiente (`IfcOpening…`, `LeituraDaArquitetura.EspacoIfc`). Em `Vao` e `Parede`, só reconhece `Box`; em piso, forro, escada, viga, pilar, fundação, rampa, telhado e barra, nada. Classe de rede (`IfcDistribution…`) não impede: há lavatório e tanque com ela. `RegrasDaLeitura.Tipo` não muda.

- [ ] **Step 1: testes que falham**

`PecaPeloNomeTests.UmExemploPorLinha`, nome e tipo separados por `|`:

| Esperado | Nomes |
|---|---|
| Nenhuma | `Assento para bacia`; `Porta-toalha para lavatório`; `Sifão para lavatório`; `Válvula para pia`; `Caixa acoplada para bacia sanitária com saída dual`; `Coluna para lavatório`; `Válvula de descarga`; `Toilet grab rail`; `Cama box`; `Contrapiso 5 cm (box)`; `Reservatório de água\|Tanque de água`; `Ralo linear`; `Ducha_higiênica com registro`; `Monocomando para chuveiro`; `Torneira para jardim e tanque`; `Mictório`; `Cabine de sanitário`; `Vaso de planta`; `Lavadora de louças`; `Lava-louças`; `Escorredor de louça`; `Cooktop 5 bocas`; `Sprinkler shower`; `Mesa` |
| Chuveiro | `Chuveiro elétrico`; `Ducha`; `Chuveiro com monocomando`; `Ducha com monocomando para banho`; `Chuveiro de parede com registro de pressão`; `M_Shower head` |
| Box | `Parede cortina\|Box de vidro`; `Leiaute\|Porta de chuveiro` |
| Bacia | `Bacia sanitária para caixa acoplada`; `Bacia com caixa acoplada`; `Bacia com caixa acoplada com saída dual`; `Bacia sanitária convencional com assento`; `Bacia convencional com barras`; `Família 12\|Bacia com assento`; `Vaso sanitário` |
| Lavadora | `Lavadora de roupas`; `Máquina lava e seca` |
| Tanque | `Tanque de lavar`; `Tanque de louça 40 L` |
| Pia | `Pia de cozinha`; `Pia de cozinha com válvula`; `Pia lava-louça`; `Cuba de cozinha\|inox`; `Kitchen sink` |
| Lavatorio | `Lavatório de coluna`; `Pia de canto`; `Pia de banheiro`; `Cuba para louça`; `Cuba com válvula`; `Lavatório de louça com coluna`; `Lavatório suspenso com sifão`; `Cuba moldada na bancada com torneira`; `Bancada retangular com duas cubas` |
| Banheira | `Banheira de hidromassagem` |
| Bancada | `Bancada em granito`; `Topo da bancada1`; `Cozinha completa com fogão` |

| Teste | Situação | Esperado |
|---|---|---|
| `NomeVazioNaoEPeca` | nulo, vazio e só espaços, nos dois | `Nenhuma`, sem exceção |
| `NomeSoNoTipoVale` | `("123456", "Chuveiro")` e `(null, "Chuveiro")` | `Chuveiro` |
| `AcentoCaixaESublinhadoNaoMudam` | `BACIA_SANITÁRIA`, com quebra de linha no meio | `Bacia` |
| `PecaSoEmFonteDeArquitetura` | chuveiro em `Arq`, `ArqEEst`, `Est`, `Ignorar` | os dois primeiros `Chuveiro`, os outros `Nenhuma` |
| `VaoEParedeSoReconhecemBox` | `Vao` com `Porta do tanque` e com `Box de vidro` | `Nenhuma`, `Box` |
| `PisoComBoxNoNomeContinuaPiso` | `Piso` com `Porcelanato box` | `Nenhuma` |
| `ClasseDeRedeNaoEscondeAPeca` | classe `IfcDistributionElement`, `Tanque` | `Tanque` |
| `VazioEAmbienteNaoSaoPeca` | `IfcOpeningElement` e o ambiente, com nome de chuveiro | `Nenhuma` |
| `PecaEDoPavimentoDoMeioDaAlturaDela` | peças com o meio 100 e 101 mm abaixo do nível e 100 e 101 mm abaixo do de cima | a primeira e a quarta |
| `PluvialSoOcupaEspaco` (em `AnaliseDeShaftsTests`) | esgoto e pluvial | uma rota; nenhuma do pluvial; aviso "A ventilação e o pluvial não foram traçados e só ocupam espaço no shaft: Pluvial 2." |
| `SoPluvialERecusada` | uma prumada pluvial | "Indique ao menos uma prumada de esgoto, gordura ou serviço. A de ventilação e a pluvial só ocupam espaço no shaft." |

O aviso é um só, com a ventilação, o pluvial ou os dois: os testes de hoje que citam o texto antigo passam a citar este.

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar. A tabela é uma lista de `(TipoDePeca, Regex Sim, Regex Menos)` em ordem.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte, add-in, API, arquitetura e commit `feat(shafts): peça pelo nome e rede pluvial`.

### Task 2: O que para e o que avisa em cada pavimento

**Files:** Create `SaidaDoEsgoto.cs`, `CaminhoDaDescida.cs`, `ObstaculoDaDescida.cs`, `BarreiraDaDescida.cs`, `FrenteDeVao.cs`, `DescidaReta.cs`; Modify `GeradorDeCandidatos.cs` (`FrenteDoVao` sai para `FrenteDeVao`, com o recuo; `EhParedeFina` e `LadoMaior` viram `internal`), `RegiaoEmPlanta.cs`, `PavimentoLido.cs`, `PendenciasDaAnalise.cs`; Test `PredioEmTorre.cs`, `DescidaRetaTests.cs`.

**Interfaces**
- Consumes: `PecaLida` (T1), `PavimentoLido`, `LocalDeShaft`, `RegiaoEmPlanta`.
- Produces:

```csharp
public sealed class SaidaDoEsgoto   // construtor público (string pavimento, double nivelMm, bool noSolo) e um getter por parâmetro
public sealed class PavimentoDaDescida
{
    public PavimentoDaDescida(string nome, PavimentoLido pavimento, IReadOnlyList<RegiaoEmPlanta> areasSemShaft,
        IReadOnlyList<RegiaoEmPlanta> vagas, IReadOnlyList<PecaLida> pecas);   // um getter por parâmetro
}
public sealed class CaminhoDaDescida
{
    // pavimentos: de cima para baixo, sem o analisado; vazio quando a saída fica logo abaixo dele
    // areasSemTubo: valem em todos os pavimentos do caminho; no analisado, quem as confere é quem escolhe o lugar
    public CaminhoDaDescida(PavimentoDaDescida analisado, IReadOnlyList<PavimentoDaDescida> pavimentos, SaidaDoEsgoto saida,
        IReadOnlyList<RegiaoEmPlanta> areasSemTubo);   // um getter por parâmetro
}
public enum MotivoDaDescida
{
    AreaMarcada, Escada, Vaga, Porta, Janela, Louca, Estrutura, LongeDaParede,                                  // param
    PoucaFolga, DentroDaParede, VidroDeBox, Bancada, ForaDaLaje, VigaNoSolo, EstruturaNaoLida                  // só avisam
}
public sealed class ObstaculoDaDescida
{
    public MotivoDaDescida Motivo { get; }
    public string Peca { get; }          // "janela 1234 (ARQ)", "parede estrutural 7 (EST)", "bacia 88"; nulo sem peça
    public double? MedidaMm { get; }     // folga que há ou quanto o tubo entra; nula nos outros
    public string Pavimento { get; }
}
public sealed class TuboDaDescida   // construtor público (RedeDaPrumada rede, double dnMm, double externoMm, Ponto centro); Rede, DnMm, ExternoMm, Centro
public enum SituacaoDaDescida { ChegaAoFim, Para, NaoDesce, NaoConferida }
public sealed class DescidaReta
{
    public static DescidaReta Conferir(LocalDeShaft shaft, IReadOnlyList<TuboDaDescida> tubos, CaminhoDaDescida caminho);
    public CaminhoDaDescida Caminho { get; }
    public SituacaoDaDescida Situacao { get; }
    public bool ChegaAoFim { get; }
    public int Vencidos { get; }                               // 0 em NaoDesce; caminho.Pavimentos.Count + 1 em ChegaAoFim
    public string Pavimento { get; }                           // onde para ou o primeiro não lido; nulo nos outros
    public ObstaculoDaDescida Obstaculo { get; }               // nulo em ChegaAoFim e NaoConferida
    public IReadOnlyList<ObstaculoDaDescida> Avisos { get; }   // na ordem do enum e, em cada motivo, de cima para baixo
    public IReadOnlyList<TuboDaDescida> Tubos { get; }         // os recebidos, sem a ventilação que ficou fora da conta
    public int VentilacaoAte { get; }                          // quantos pavimentos do caminho ela acompanha; 0 sem aparelho por perto
}
internal sealed class BarreiraDaDescida     // a primeira é a laje do analisado; as outras, os pavimentos do caminho
{
    internal static IReadOnlyList<BarreiraDaDescida> De(CaminhoDaDescida caminho, LocalDeShaft shaft);
    internal ObstaculoDaDescida DoShaft { get; }                                  // LongeDaParede ou nulo
    internal (ObstaculoDaDescida Para, IReadOnlyList<ObstaculoDaDescida> Avisos) DoTubo(Ponto centro, double externoMm);
}
internal static class FrenteDeVao { internal static RegiaoEmPlanta De(IReadOnlyList<Ponto> contorno, double recuoMm); }
// RegiaoEmPlanta:  internal double DistanciaComSinalMm(Ponto ponto);      negativa dentro
// PavimentoLido:   internal bool ArquiteturaLida, EstruturaLida;           a primeira é a regra que PendenciasDaAnalise já usa
```

**Regras que a assinatura não mostra**
- **Barreira 0** é a laje do analisado: só a estrutura dele, com vigas do piso e do meio, pilar, parede estrutural e não classificado. Área, vaga, vão, louça e apoio do analisado são de quem escolhe o lugar.
- **Barreira i** é o pavimento `i − 1` do caminho, com a laje de piso dele. Vale o primeiro motivo na ordem do enum e, em cada um, o primeiro tubo da lista.
- Vão, vaga, escada, área, louça, bancada e vidro de box: o quadrado de lado `2 × (raio + 9)`, na direção do shaft, sobrepõe a região. Louça é bacia, pia, tanque, lavatório e banheira. Estrutura, da barreira 1 em diante: `EstruturaNoTeto` e `VigasDoPiso` do pavimento, sem a viga que já está em `VigasDoPiso` do pavimento de cima, conferida na barreira dele. É a lista que hoje descarta por `EstruturaAbaixo`: capitel, mísula e viga baixa entram. A folga pequena vale para a mesma lista. Quanto o tubo entra, em parede e em viga: o raio menos `DistanciaComSinalMm` do centro, com teto no diâmetro externo. Apoio: o retângulo do shaft crescido 100 mm sobrepõe algum `Apoios` que não é parede fina.
- Vidro de box avisa no corpo dele e na faixa de 600 mm na frente, sem recuo. `ForaDaLaje`: há `LajesDoPiso`, e o retângulo sai de `SobreOPiso`, com a abertura contando como laje.
- **Quantos avisos:** um por tubo, motivo e pavimento, o da peça mais grave; `ForaDaLaje` e `EstruturaNaoLida`, um por pavimento.
- **Pavimento sem `ArquiteturaLida`:** só confere estrutura, escada, vaga e área. Se nada para ali, a descida acaba em `NaoConferida`.
- **`EstruturaNaoLida`:** pavimento do caminho cruzado sem `VigasDoPiso`, sem `VigasNoMeio`, sem `ParedeEstrutural` e sem `Laje` em `LajesDoPiso`. A viga e a laje do teto dele, `Pilar` e `LajeSuposta` não contam. O analisado não entra: dele falam as pendências. Só sai em quem chega ao fim, um por pavimento.
- **Saída no solo:** no último pavimento, o tubo que toca uma das `VigasDoPiso` não para: avisa `VigaNoSolo`, com quanto entra nela. A folga pequena avisa como nas outras. Com o caminho vazio, o último é o analisado.
- **Ventilação:** vai até o pavimento mais baixo do caminho com `Chuveiro`, `Pia`, `Tanque`, `Lavadora`, `Bacia`, `Lavatorio` ou `Banheira` a até 3000 mm do retângulo, com a laje dele. Sem nenhum, sai da conta.
- As regiões ficam num índice por célula de 1 m, que é do caminho, e não do shaft: o tipo confere centenas de shafts no mesmo caminho, e a Tarefa 3, milhares de posições.

- [ ] **Step 1: testes que falham**

`PredioEmTorre`: Subsolo −3000, Térreo 0, Primeiro 3000, Tipo 2 6000, Tipo 3 9000 (analisado), Cobertura 12000; saída no teto do Subsolo. Em cada pavimento, com z a partir do nível: laje 0–10000 × 0–8000, z −150 a 0; paredes leves de z 0 a 2850 em 0–1900 × 0–150, 0–1900 × 2550–2700, 0–150 × 150–2550 e 1750–1900 × 150–2550; porta 200–900 × 0–150, z 0 a 2100. Ajudas: trocar ou acrescentar elementos e peças num pavimento, girar em torno de um ponto e deslocar o prédio inteiro. Referências no formato do leitor: "Parede 12 (ARQ)", "Porta ou janela 30 (ARQ)", "Viga 7 (EST)".

Shaft dos testes: 750 × 120, centro (1375, 2490), direção (1, 0). Um tubo DN 100, externo 101,6, em (1100, 2490), salvo onde a tabela diz outra coisa. Os elementos entram no Térreo.

| Teste | Situação | Esperado |
|---|---|---|
| `SemNadaNoCaminhoChegaAoFim` | — | `ChegaAoFim`, `Vencidos` 4, sem aviso |
| `PortaNaFrentePara` | vão 1140–1740 × 2550–2700, z 0 a 2100; tubo em x = 1150 | `Para`, "Térreo", `Porta`, peça "porta 30 (ARQ)", `Vencidos` 3 |
| `DaPontaDoVaoSaemSeisCentimetros` | o mesmo vão; tubo em x = 1130 | chega ao fim |
| `VaoEstreitoRecuaUmTerco` | vão 1140–1300; tubo em x = 1136; em x = 1132 | para; chega ao fim |
| `VaoComFundoADezCentimetrosEJanela` | fundo em 100 e em 99 | `Janela`; `Porta` |
| `VagaEscadaEAreaParam` | uma de cada, sobre o tubo | `Vaga`, `Escada`, `AreaMarcada`; `Peca` nula na vaga e na área |
| `LoucaPara` | bacia, pia, tanque, lavatório e banheira sob o tubo | `Louca`, "bacia 88 (ARQ)" e as outras |
| `LavadoraEChuveiroNaoParam` | lavadora; chuveiro | chega ao fim, sem aviso |
| `BancadaEVidroSoAvisam` | bancada sob o tubo; box com a face a 659 e a 661 mm do centro do tubo, na frente dele | `Bancada`; `VidroDeBox`; nada |
| `EstruturaPara` | pilar, parede estrutural, não classificado, viga do piso e viga no meio, com a face em x = 1051; não classificado de z 2510 a 2850; viga de z 2000 a 2400 | `Estrutura` em cada um |
| `VigaDaLajeDeCimaAvisaUmaVez` | viga do piso do Primeiro até x = 1040 | um aviso de folga só, em "Primeiro" |
| `EncostarNaoEChoque` | viga até x = 1050; até 1021; até 1019 | avisa folga 0; avisa 28,2; nada |
| `VigaDaLajeDoAnalisado` | viga do piso do Tipo 3 no tubo | `NaoDesce`, `Vencidos` 0, `Pavimento` nulo |
| `VigaDaLajeDePisoParaNoTetoDoMesmoPavimento` | viga do piso do Primeiro | `Para` em "Primeiro", `Vencidos` 2 |
| `ParedeComumSoAvisa` | parede de 100 mm até x = 1069; até 1071; parede de 200 mm e de 60 mm com o tubo no meio | nada; 21,8; 101,6; nada |
| `LongeDaParedePara` | só uma parede, a 100 e a 101 mm do retângulo; depois mureta e parede de 60 mm encostadas | chega; para; para |
| `ForaDaLajeSoAvisa` | laje até y = 2400; laje com uma abertura sob o shaft; nenhuma laje lida | `ForaDaLaje`; nada; só `EstruturaNaoLida` |
| `PavimentoNaoLidoAntesDaParada` | Primeiro só com laje, Térreo com porta | `NaoConferida`, "Primeiro", `Vencidos` 2 |
| `PavimentoNaoLidoDepoisDaParada` | porta no Primeiro, Térreo só com laje | `Para` em "Primeiro" |
| `EstruturaParaNoPavimentoNaoLido` | Primeiro com laje e viga no tubo | `Para` em "Primeiro" |
| `EstruturaNaoLidaAvisaQuemChega` | Primeiro e Térreo com `LajeSuposta` no lugar da laje; todos assim; depois, também uma porta | dois avisos; um por pavimento do caminho; nenhum |
| `SaidaNoSoloSoAvisaDaBaldrame` | solo sob o Subsolo; viga do piso do Subsolo até x = 1080; depois viga no meio dele | `VigaNoSolo` com 30,8; `Para` |
| `CasaTerreaSoAvisaDaBaldrame` | caminho vazio, solo sob o analisado, viga do piso dele no tubo | `ChegaAoFim`, `VigaNoSolo` |
| `SaidaLogoAbaixoSoConfereALaje` | caminho vazio, Térreo com porta | `ChegaAoFim`, `Vencidos` 1 |
| `VentilacaoVaiAteOAparelhoMaisBaixo` | bacia no Primeiro a 3000 mm; pilar no Térreo sob o tubo de ventilação | `VentilacaoAte` 2, chega ao fim |
| `VentilacaoSemAparelhoFicaForaDaConta` | bacia a 3001 mm | `VentilacaoAte` 0, um tubo em `Tubos` |
| `GiradoDaOMesmo` | todos os de cima, a 30° e 90° e a 100 km da origem | a mesma situação, motivo e medida, a 0,1 mm |
| `OrdemDaLeituraNaoMuda` | elementos e peças embaralhados | tudo igual |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa, inclusive os testes de hoje do gerador e das pendências.
- [ ] **Step 5:** suíte, API, arquitetura e commit `feat(shafts): o que para a prumada em cada pavimento`.

### Task 3: A melhor posição dos tubos e os textos da descida

**Files:** Create `ArranjoDosTubos.cs`, `TextoDaDescida.cs`; Modify `DescidaReta.cs`; Test `ArranjoDosTubosTests.cs`, `TextoDaDescidaTests.cs`.

**Interfaces**
- Consumes: tudo da Tarefa 2.
- Produces:

```csharp
public sealed class TuboPedido
{
    public const double ExternoDoDn100Mm = 101.6;
    public TuboPedido(RedeDaPrumada rede, double dnMm, double externoMm, bool soSeCouber);   // um getter por parâmetro
}
// DescidaReta
public static DescidaReta NaMelhorPosicao(LocalDeShaft shaft, IReadOnlyList<TuboPedido> tubos, Ponto perto, CaminhoDaDescida caminho);
public static double ComprimentoMm(IEnumerable<double> externosMm);       // soma dos externos + 10 mm entre eles e nas pontas
public IReadOnlyList<TuboPedido> DeFora { get; }                          // vazia em Conferir
public double ComprimentoParaTodosMm { get; }                             // com os que ficaram de fora
public static class TextoDaDescida
{
    public static string DaSaida(SaidaDoEsgoto saida);                    // na lista de opções
    public static string Valor(DescidaReta descida);
    public static string Motivo(DescidaReta descida, string avisoDoLugar = null);
    public static string Observacao(DescidaReta descida);
    public static IReadOnlyList<string> Detalhes(DescidaReta descida, LocalDeShaft shaft);
}
```

**A conta das posições.** Fora a ventilação sem aparelho embaixo, os que não são `soSeCouber` entram sempre e guardam o lugar antes; os outros, na ordem da lista, enquanto couber o `ComprimentoMm` de todos os que já entraram. Com `n` tubos, `f = min(10, (L − Σexternos) / (n + 1))`. O `i`-ésimo da esquerda tem o centro em `f × (i + 1) + Σ externos à esquerda + externo / 2 + s`, com `s` em 0, 25, 50… e a sobra exata, sem nunca diminuir de um tubo para o seguinte, e fica no meio da profundidade.

A combinação que vale, nesta ordem: cruza mais barreiras; não para na seguinte (num pavimento sem arquitetura lida, a que passa pela estrutura dele vale mais que a que bate nela); tem menos avisos nas barreiras cruzadas; tem a menor soma de distâncias até `perto`, arredondada a 0,1 mm; fica mais à esquerda. No fim, entre tubos que trocam de lugar sem mudar os centros, as posições mais perto de `perto` vão para os tubos na ordem da lista, em toda troca que não muda as barreiras cruzadas, a parada nem os avisos: sem isso, a ventilação, que desce menos, podia ficar no lugar do esgoto.

Cada posição é conferida uma vez por barreira, e a combinação sai por programação dinâmica da esquerda para a direita, com o estado (quantos de cada espécie já entraram, `s`), a começar pela descida mais funda. Quando nem a primeira barreira passa, vale a combinação mais perto de `perto`. A resposta final é `Conferir` nas posições escolhidas. Os obrigatórios que não cabem nem encostados dão `ArgumentException`: quem chama recusa antes. Sem nenhum tubo na conta, nada foi conferido: a situação é `NaoConferida`, com `Vencidos` 0 e sem pavimento.

**Textos.** A peça sai sem a fonte entre parênteses, menos em `Detalhes`; quando ela vem vazia, sai o nome do motivo (`estrutura`, `louça`, `escada`, `porta`, `janela`). Medida em centímetros, até uma casa: a folga para baixo, o que entra para cima.

| Situação | `Valor` | `Motivo` |
|---|---|---|
| Para | `teto: Térreo` | `porta 30 na frente`, `janela 31 na frente`, `vaga`, `área marcada`, `escada 5`, `bacia 88`, `pia 4`, `lavatório 6`, `tanque 8`, `banheira 2`, `viga 7`, `pilar 3`, `parede estrutural 9`, `elemento 5`, `longe de parede` |
| Não desce | `não desce` | o mesmo da linha de cima |
| Não conferida | `não conferida` | `arquitetura não lida em Primeiro`; sem tubo na conta, `ventilação sem aparelho embaixo` ou só a frase dos de fora |
| Chega | `saída: teto Subsolo` ou `saída: solo` | `avisoDoLugar`; sem ele, `confira: ` e o primeiro aviso; sem nenhum, `chega reto` |
| Tubo de fora, em qualquer uma | — | antes do resto, `confira: cabe 1 de 2 tubos; ficou de fora o pluvial` e, se há resto, `; ` e ele, sem outro `confira: ` na frente. Em quem chega sem aviso, não há resto |

Com mais de um de fora: `confira: cabe 1 de 3 tubos; ficaram de fora a ventilação e o pluvial`. De dois em diante, `cabem 2 de 4 tubos`. Os nomes vão na ordem da lista, com artigo (o esgoto, a gordura, o serviço, a ventilação, o pluvial), uma vez cada; com mais de um da mesma rede, `2 de esgoto`.

| Aviso | Num pavimento | Em vários |
|---|---|---|
| `PoucaFolga` | `folga de 1,2 cm até viga 7 (Térreo)` | `folga de 1,2 cm ou mais até a estrutura (3 pavimentos)` |
| `DentroDaParede` | `5 cm em parede 12 (Térreo)` | `até 5 cm em parede (9 pavimentos)` |
| `VidroDeBox`, `Bancada` | `vidro de box 9 (Tipo 2)`, `bancada 31 (Tipo 2)` | `vidro de box (4 pavimentos)`, `bancada (4 pavimentos)` |
| `ForaDaLaje` | `fora da laje (Térreo)` | `fora da laje (2 pavimentos)` |
| `VigaNoSolo` | `viga 7 no piso de Subsolo: o tubo entra 3,1 cm nela` | — |
| `EstruturaNaoLida` | `estrutura não lida em Térreo` | `estrutura não lida em 3 pavimentos` |

`DaSaida`: `teto: Subsolo` ou `solo, sob Subsolo`. `Observacao`: `Reto até o teto: Térreo (porta 30 na frente).`, `Reto até a saída: teto Subsolo.`, `Não desce: viga 7.` ou `Descida não conferida: arquitetura não lida em Primeiro.`; quando ficou tubo de fora, ela termina com ` Cabe 1 de 2 tubos; ficou de fora o pluvial.` `Detalhes`: a frase de `Observacao` com a peça inteira; cada aviso, com o nome de todos os pavimentos dele; `Tubos, da esquerda de quem olha para a parede: pluvial a 0,58 m e esgoto a 0,69 m da ponta.`, ou `Tubo: esgoto a 0,69 m da ponta esquerda de quem olha para a parede.` com um só, e nada sem nenhum; e `Ventilação até Primeiro.` ou `Ventilação fora da conta: nenhum aparelho a até 3 m embaixo. Reserve o lugar dela no shaft.` Quando ficou tubo de fora, também `Com 0,35 m de comprimento, cabem todos.`

- [ ] **Step 1: testes que falham**

Shaft e prédio da Tarefa 2. Tubos: esgoto e pluvial, DN 100, externo 101,6. `perto` em (1700, 2400).

| Teste | Situação | Esperado |
|---|---|---|
| `SemObstaculoFicaPertoDoAparelho` | — | centros em x = 1689,2 (esgoto) e 1577,6 (pluvial), y = 2490 |
| `DesviaDaJanelaDoLado` | janela 1000–1350 × 2550–2700 no Térreo; `perto` em (1000, 2400) | chega ao fim, com os centros em x = 1360,8 (esgoto) e 1472,4 (pluvial) |
| `ParaQuandoNenhumaPosicaoPassa` | janela 1000–1750 no Térreo | `Para` em "Térreo", `Vencidos` 3 |
| `NaoLidoComPilarDesviaDoPilar` | Primeiro só com laje e pilar em 1500–1900 | `NaoConferida`, "Primeiro", `Vencidos` 2 |
| `DesceMaisVenceMenosAvisos` | à esquerda, aviso de parede; à direita, porta no Térreo | fica à esquerda, com o aviso |
| `MenosAvisosVencePertoDoAparelho` | parede de 100 mm entrando 40 mm à direita | fica à esquerda, sem aviso |
| `VentilacaoSoContaAteOAparelho` | terceiro tubo `Ventilacao`; bacia no Primeiro; Térreo com vigas que deixam passagem para dois | chega ao fim |
| `VentilacaoFicaMaisLongeQueOsOutros` | os três tubos e a bacia no Primeiro, sem as vigas; depois, `perto` em (1000, 2400) | esgoto, pluvial e ventilação em x = 1689,2, 1577,6 e 1466,0; em 1060,8, 1172,4 e 1284,0 |
| `VentilacaoQueNaoPassaPara` | a mesma bacia; Primeiro com passagem só para dois | `Para` em "Primeiro" |
| `TuboQueNaoCabeFicaDeFora` | shaft 160 × 160; esgoto, ventilação e pluvial, os dois últimos `soSeCouber`; bacia embaixo; o mesmo com 240 × 120 | um tubo, `DeFora` com dois, `ComprimentoParaTodosMm` 344,8; esgoto e ventilação, e só o pluvial de fora |
| `ShaftJustoUsaAFolgaQueHa` | 210 × 120, os dois obrigatórios | dois tubos, com 2,27 mm nas pontas e entre eles |
| `NenhumaDesceMostraAMaisPerto` | viga do piso do Tipo 3 em todo o shaft | `NaoDesce`, dois tubos, o obstáculo é a viga |
| `IgualATodasAsCombinacoes` | 300 sorteios com semente fixa: shaft de 250 a 450 mm, um a três tubos de dois diâmetros, até oito obstáculos | a mesma situação, `Vencidos`, número de avisos e soma de distâncias de quem passa todas as posições por `Conferir` |
| `GiradoDaOMesmo` | os de cima, a 30° e 90° | centros iguais depois de girados de volta, a 0,1 mm |

Em `TextoDaDescidaTests`, um caso por célula das duas tabelas e das frases acima, com o texto inteiro. As contagens vêm de `DescidaReta` montada no teste, pelo construtor, e não da torre.

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte, API, arquitetura e commit `feat(shafts): posição dos tubos que desce mais e os textos dela`.

### Task 4: A saída do esgoto e a descida na análise de hoje

**Files:** Modify `SaidaDoEsgoto.cs`, `PedidoDeAnalise.cs`, `ResultadoDaAnalise.cs` (`LocalAnalisado`), `LocalEmAnalise.cs`, `AnaliseDeShafts.cs`, `TextoDeShafts.cs` (`DasObservacoes`, `DasPlantas`); Test `SaidaDoEsgotoTests.cs`, `DescidaNaAnaliseTests.cs`.

**Interfaces**
- Consumes: Tarefas 1 a 3.
- Produces:

```csharp
// SaidaDoEsgoto. Pavimento contado: nome e cota, em qualquer ordem. Duas saídas são iguais pela cota e por NoSolo, e não pelo nome.
public static IReadOnlyList<SaidaDoEsgoto> Opcoes(IReadOnlyList<(string Nome, double NivelMm)> contados,
    (string Nome, double NivelMm) analisado, (string Nome, double NivelMm)? deBaixo);
public IReadOnlyList<(string Nome, double NivelMm)> Conferidos(IReadOnlyList<(string Nome, double NivelMm)> contados,
    (string Nome, double NivelMm)? deBaixo);                                     // de cima para baixo, os do caminho
public static string Pulado(IReadOnlyList<(string Nome, double NivelMm)> contados, (string Nome, double NivelMm) analisado,
    (string Nome, double NivelMm)? deBaixo);                                      // a recusa escrita, ou nulo
// PedidoDeAnalise: último parâmetro, CaminhoDaDescida descida = null, com getter Descida.
//   ArgumentException quando descida.Analisado.Pavimento não é o mesmo objeto de analisado.
// LocalAnalisado: último parâmetro, DescidaReta descida = null, com getter Descida. ComoInserido a mantém.
// TextoDeShafts
public static string DasPlantas(string analisado, IReadOnlyList<string> abaixo);   // sobrecarga nova; a de hoje fica, e é a usada sem descida
```

**Regras**
- **Quem não cabe:** `NaMelhorPosicao` não aceita o shaft em que os tubos obrigatórios não cabem. A análise de hoje já o recusa antes da descida.
- `Opcoes`: o teto de cada pavimento, do escolhido em "De baixo" ao mais baixo, e "solo, sob <o mais baixo>". O de "De baixo" entra mesmo quando não é contado. O contado a menos de 1500 mm dele ou do analisado é o mesmo pavimento, como já é com o nível da planta (`RegrasDaLeitura.EntrePavimentosMm`, que vira `internal`): não vira opção, não entra em `Conferidos` e não conta em `Pulado`. Sem "De baixo", só "solo, sob <o analisado>".
- `Conferidos`: do "De baixo" até o que fica acima da saída; com o solo, até o mais baixo.
- `Pulado`: "Há pavimento entre Tipo 3 e Primeiro: Tipo 2. Escolha-o em De baixo." Com vários, os nomes de cima para baixo, separados por vírgula, e "Escolha o de cima em De baixo." Com "De baixo" em Nenhum e pavimento contado abaixo do analisado, "Há pavimento abaixo de Tipo 3: Tipo 2, Primeiro, Térreo, Subsolo.", com o mesmo fim: "reto até o solo" sem ler o que está embaixo seria mentira.
- Com `Descida` e sem Destino, o gerador recebe `abaixo: null`, e o aviso "Nenhum pavimento de baixo lido…" não sai.
- A descida é calculada depois das rotas, só nos viáveis, com `perto` no centro do shaft. Tubos: cada prumada escolhida, com `DnDoDesvioMm` e `DiametroExternoDoDesvioMm`, sempre; e uma ventilação DN 100 `soSeCouber`, quando nenhuma escolhida é de ventilação.
- Com Destino, nenhum local tem descida, e sai o aviso "Com Destino marcado, a descida até a saída não foi calculada."
- Avisos com a descida: "Esgoto no solo: a fundação não é lida. Confira blocos e baldrames.", com `NoSolo`; "Ventilação fora da conta: nenhum aparelho foi lido abaixo de Tipo 3. Reserve o lugar dela no shaft.", quando o caminho tem pavimento e nenhum tem aparelho; e o de áreas, sem nenhuma "sem tubo": "Nenhuma área sem tubo foi marcada: a rota e a descida podem passar por elevador, antecâmara e o duto dela.", com o resto de hoje. O da ventilação e do pluvial perde "e só ocupam espaço no shaft", porque eles entram na descida: "A ventilação e o pluvial não foram traçados até o shaft: Pluvial 2."
- `DasObservacoes` começa pela `Observacao` da descida, quando há. `DasPlantas`: "Abra a planta de Tipo 3 para ver o local." ou "Abra a planta de Tipo 3 ou de um pavimento abaixo dele, até Térreo, para ver o local."
- **Solo logo abaixo do analisado:** a viga do piso dele continua descartando na análise de hoje, que assim acha um lugar ao lado da baldrame. O aviso `VigaNoSolo` nela só existe na planta do tipo.
- A ordem da lista não muda nesta tarefa.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `OpcoesVaoDeBaixoAteOSolo` | contados −3000, 0, 3000, 6000, 9000; analisado 9000; De baixo 6000 | tetos de Tipo 2, Primeiro, Térreo e Subsolo; solo sob Subsolo |
| `SemPavimentoDeBaixoSoOSolo` | De baixo nulo | solo sob Tipo 3; `Conferidos` vazio |
| `DeBaixoNaoContadoEntra` | De baixo num nível de 7500 que a regra não conta | a primeira opção é ele, e ele abre `Conferidos` |
| `NivelQuaseIgualEOMesmoPavimento` | contados de cima; De baixo em 5900 e em 6100, não contados; analisado em 9100 | o de 6000 e o de 9000 não aparecem; `Pulado` nulo |
| `DoisNiveisDeMesmoNomeSaoDuasSaidas` | "Cobertura" em 12000 e em 15000 abaixo do analisado | duas opções, diferentes entre si; cada uma com os `Conferidos` dela |
| `PavimentoPuladoERecusado` | De baixo em 3000, com 6000 contado; De baixo em Nenhum, com quatro, com um e com nenhum pavimento embaixo | os textos de cima; nulo com De baixo em 6000 e sem pavimento embaixo |
| `SaidaDecideQuemEConferido` | teto do Subsolo; solo; teto do De baixo | três; quatro; nenhum |
| `CadaLocalViavelTemADescida` | torre com a saída informada | nula nos reprovados; preenchida nos outros |
| `EstruturaDeBaixoParaEmVezDeDescartar` | pilar no pavimento de baixo sob um local, com e sem saída | com, continua na lista, `Para`; sem, `EstruturaAbaixo` como hoje |
| `VigaDoPisoDoAnalisadoContinuaDescartando` | com a saída | `VigaDoPiso` |
| `SaidaNoSoloSemPavimentoDeBaixo` | casa térrea | sem o aviso do pavimento de baixo, com o da fundação |
| `VentilacaoQueNaoCabeFicaDeFora` | shaft sugerido para um tubo, bacia embaixo | `DeFora` com a ventilação, e o esgoto desce |
| `VentilacaoEscolhidaNaoGanhaOutra` | prumada de ventilação entre as escolhidas | uma só em `Tubos` |
| `DestinoDispensaADescida` | Destino e saída | nenhuma descida; o aviso |
| `AvisosDaDescida` | saída no solo; caminho sem aparelho; nenhuma área sem tubo; prumada pluvial | os quatro textos, cada um só na situação dele |
| `PlantasDaPrevia` | sem e com pavimento no caminho | os dois textos |
| `ObservacoesComecamPelaDescida` | local que para | a primeira linha é a `Observacao` |
| `SemSaidaNadaMuda` | todos os pedidos de `AnaliseDeShaftsTests`, com `descida` omitida | os testes de hoje passam sem edição |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar. `Executar` não passa do limite de linhas: os tubos e os avisos da descida ficam em métodos próprios.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** `tools/verificar.ps1` e commit `feat(shafts): a análise diz até onde a prumada desce reta`.

### Task 5: Ler vários pavimentos numa passada, com as peças

**Files:** Create `Revit/Shafts/{LeitorDePecas,LeituraDaSessao}.cs`; Modify `LeitorDoPavimento.cs`, `ColetorDoPavimento.cs`, `ElementoDoModelo.cs`, `NotasDaLeitura.cs`, `PedidoDaSessao.cs`; Modify `tests/nativo/shafts/{Leitura,TaskCommand}.cs`; Test `LeituraDoPavimentoTests.cs`, `LeituraDeShaftsContratoTests.cs`, `SondaDeShaftsTests.cs`.

**Interfaces**
- Consumes: `RegrasDaLeitura.Peca` e `Referencia`, `PecaLida` (T1).
- Produces:

```csharp
internal sealed class LeituraDoPavimento      // um pavimento
{   // Pavimento, Vagas e, novas: Pecas (já do pavimento) e Paineis (referências de painel e parede cortina sem "box" no nome)
}
internal sealed class LeituraDosPavimentos    // Pavimentos, na ordem pedida; Pendencias e Avisos de todos; PendenciasDos e AvisosDos, das posições dadas
// ColetorDoPavimento
internal static LeituraDosPavimentos Ler(IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes,
    IReadOnlyList<(Level Nivel, Level Acima)> pavimentos, Action<string> informar, CancellationToken cancelar);
// ElementoDoModelo
internal static readonly BuiltInCategory[] CategoriasDePeca;     // OST_PlumbingFixtures, OST_GenericModel, OST_Furniture,
                                                                 // OST_FurnitureSystems, OST_Casework, OST_SpecialityEquipment, OST_MechanicalEquipment
internal static (string Nome, string Tipo) Nomes(Element elemento);
```

**Regras**
- **Uma passada** por fonte, na faixa que vai do menor nível − 600 ao maior nível de cima + 600. Cada elemento, com todos os prismas dele, vai para todo pavimento cuja faixa, do nível − 600 ao nível de cima + 600, a caixa dele toca, como hoje. A vaga é conferida em cada nível.
- **Nome:** `IfcName` do elemento e do tipo, por `LookupParameter`, como em `TemNomeDeVaga`. Sem ele, o nome da família e o do tipo. O do tipo é lido uma vez por tipo, e a resposta de `Peca` é guardada pelos argumentos dela enquanto dura a leitura, no leitor e não no Core: num modelo de 71 mil elementos, os pares distintos são uns 400.
- **Ordem na leitura de cada elemento:** fase, como hoje; fora da estrutura, o modelo genérico com "vaga" no `IfcName` continua vaga, senão "Vaga box 12" viraria vidro de box; `Peca`; os pavimentos que a caixa toca; a opção secundária, que só avisa do que seria lido, peça inclusive; e só então a regra de hoje. A peça reconhecida não vira prisma e não entra em "Não lidos". A que não é reconhecida e só está em `CategoriasDePeca` é deixada sem medir.
- **Corpo da peça:** `ContornosEmPlanta.MenorRetangulo` das partes ou, sem sólido, da caixa do elemento. A parede cortina e o painel com "box" no nome que não têm sólido próprio não viram peça nem entram no aviso: a caixa de uma cortina em diagonal cobriria a sala. Sem caixa, um aviso por fonte: "peças sem geometria, não lidas". Peça não entra no aviso de elementos inclinados.
- `Pedido.Abaixo` continua sendo lido sempre que há um em "De baixo". As notas de mesma causa saem numa linha só, com a soma.
- **Notas dos pavimentos pedidos:** a leitura guardada pode ter mais pavimentos que a análise, quando a saída é tirada ou "De baixo" vira Nenhum. A pendência ou o aviso de um elemento vale para os pavimentos que ele toca; o da fonte, para todos. A tela e o pedido levam só os dos pavimentos pedidos agora, cada elemento contado uma vez.
- **A leitura serve** quando todos os pares (nível, nível de cima) pedidos estão entre os lidos, com as mesmas cotas, fontes e papéis. A comparação é uma função pura, sobre ids, cotas e papéis: `Level` não existe fora do Revit.
- **As alturas lidas** são do par (analisado, de baixo) pedido. Hoje são medidas uma vez por leitura; passam a ser medidas quando o par muda, senão a janela mostraria as do pavimento de antes.
- O progresso diz a fonte. O log ganha o número de peças por tipo e o de pavimentos, sem nome de elemento nem de vínculo.

- [ ] **Step 1: testes que falham.** O que dá para provar sem o Revit aberto, no estilo de `LeituraDeShaftsContratoTests`:

| Teste | Esperado |
|---|---|
| `LeitorRecebeVariosPavimentos` | a assinatura de `Ler` acima |
| `CadaElementoVaiParaOPavimentoDaFaixaDele` | uma função pura do leitor, chamada por reflexão com caixas prontas: fundo e topo a 600 e a 601 mm dos limites |
| `LeituraServeQuandoOsNiveisEstaoEntreOsLidos` | 15 pares lidos servem a dois deles; não servem com outro nível de cima, outra cota, outro papel ou outra fonte |
| `NotasSaoDosPavimentosPedidos` | nota da fonte, nota de um elemento em dois pavimentos e nota de outro num terceiro; pedidos os dois primeiros, um deles e os três: as da fonte sempre; o elemento de dois conta 1; a do terceiro só quando ele é pedido |
| `CategoriasDePecaSaoLidas` | o filtro do coletor inclui as sete categorias |
| `SondaEncontraALeitura` (já existe) | a sonda nativa compila com a assinatura nova |

- [ ] **Step 2:** rodar os testes do add-in. Esperado: falha.
- [ ] **Step 3:** implementar. `LeitorDoPavimento` já tem 229 linhas: a leitura das peças vai para `LeitorDePecas.cs`. `PedidoDaSessao` tem 246: a classe privada `Leitura` dele, com a comparação e as alturas do par, sai para `LeituraDaSessao.cs`.
- [ ] **Step 4:** compilar a solução e rodar add-in e Loader. Esperado: tudo passa.
- [ ] **Step 5:** `tests/nativo/shafts/rodar.ps1 -SomenteCompilar` e commit `feat(shafts): leitura de vários pavimentos e das peças`.

### Task 5b: As camadas da mesma parede

**Files:** Create `src/TrichesMEP.Hidro.Core/Shafts/CamadasDaParede.cs`; Modify `Revit/Shafts/{PrismaDoElemento,LeitorDoPavimento}.cs`, `tests/nativo/shafts/Ifc.cs`; Test `CamadasDaParedeTests.cs`, `LeituraDeShaftsContratoTests.cs`, `SondaDeShaftsTests.cs`.

**Por quê:** há programa de arquitetura que exporta cada parede como partes, uma por camada. O importador do Revit 2023 põe a geometria das partes na parede, sem unir os sólidos, e a leitura de hoje faz um `Prisma` por sólido: o reboco vira parede fina solta, e o shaft desenhado cheio não é reconhecido. Num projeto assim, a regra do lugar acertou 0 de 14 chuveiros com as camadas soltas; com elas juntas e as medidas do bloco da Tarefa 7b, 14 de 14.

**Interfaces**
- Consumes: `RegiaoEmPlanta`, `ContornosEmPlanta.Envoltoria`, o `Bloco` do leitor.
- Produces:

```csharp
public static class CamadasDaParede
{   // os pedaços de uma parede só; os que não se juntam voltam como vieram, na ordem do primeiro de cada um
    public static IReadOnlyList<(RegiaoEmPlanta Regiao, double FundoMm, double TopoMm)> Juntar(
        IReadOnlyList<(RegiaoEmPlanta Regiao, double FundoMm, double TopoMm)> pedacos);
}
```

**Regras**
- Dois pedaços se juntam com as quatro coisas: nenhum tem furo; os contornos ficam a até 1 mm um do outro; a área da envoltória dos dois é a soma das áreas deles, com diferença de até 1 mm vezes o maior lado da envoltória; e a altura comum é 2/3 ou mais da maior das duas. A folga da área é a fresta de 1 mm; os 2/3 separam o revestimento que para no forro da verga e do peitoril. Nos 5.572 pares que se encostam, medidos em três projetos, a altura comum é de 0,8 ou mais da maior em 96 de cada 100, e só 16 ficam entre 0,5 e 0,7.
- Com fundos diferentes, há uma quinta: o de fundo mais alto está deitado no outro. Deitado é: um lado dele, não menor que a profundidade dele atrás desse lado (lado² ≥ área), tem o meio a até 1 mm do outro. Senão a verga desceria até o piso e fecharia a porta da parede com 3 vezes a altura dela ou mais, que chega aos 2/3; o mesmo com a abertura baixa e com o degrau da base.
- A cada volta, junta-se o par de maior envoltória, ao milímetro quadrado; no empate, o de fundo mais baixo, o de topo mais baixo e, por fim, a posição nos eixos do modelo: entre pares espelhados, iguais em tudo, não há escolha sem eixo. Depois de uma junção, só os pares do pedaço novo são refeitos: um corredor é uma parede só com 20 ou 30 portas. O par vira a envoltória, do menor fundo ao maior topo, e entra na conta com os outros até nenhum se juntar. Assim a ordem dos pedaços não muda o resultado: nas 2.974 paredes reais em camadas, juntar o primeiro par que serve dava outra resposta em 40, conforme a ordem.
- O revestimento bem mais curto que o miolo, ou partido por outra parede que chega nele, continua solto. O lugar encosta no miolo, com o aviso de parede fina que já existe.
- Quem compara com um limite usa `Medida.SemRuido`.
- **No leitor,** só no elemento de tipo `Parede`, de qualquer fonte, antes de `Prismas`: por isso a referência deixa de contar as camadas como partes. O bloco junto é `Aproximado` quando algum dos pedaços da parede é. Porta e janela passam a ser medidas na parede inteira.
- **Muda a análise de hoje:** o revestimento deixa de contar como fechamento fino solto (`EhParedeFina`). Com cada parede num sólido só, a verga, o degrau da base e a abertura baixa continuam separados.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `TresCamadasSaoUmaParede` | 900 mm de comprimento, camadas de 15, 120 e 15 mm, z 0 a 2850; a 0°, 30° e 90°, a 100 km da origem | um pedaço de 900 × 150, z 0 a 2850 |
| `PortaContinuaAberta` | as três camadas em x 0–900 e em 1700–2600, z 0 a 2850, e em 900–1700, z 2100 a 2850 | três pedaços de 150 mm de espessura: os dois lados e a verga |
| `PortaEmParedeAltaContinuaAberta` | porta de 2100 mm em parede de 6300 e de 9000, num volume só e em três camadas; em parede de 2850, vão de 950 junto ao piso e base em degrau de 500 | os dois lados e a verga; os blocos como vieram |
| `PontaEmMeiaEsquadria` | trapézios (0,0),(1000,0),(990,10),(0,10) e (0,10),(990,10),(890,110),(0,110) | um, com os quatro cantos de fora |
| `FrestaEntreCamadas` | 1 mm e 2 mm entre as duas camadas | um; dois |
| `RevestimentoQueParaNoForro` | miolo de z 0 a 2850 e revestimento de 0 a 1900; de 0 a 1899 | um, de 0 a 2850; dois |
| `PeitorilEVergaContinuamSeparados` | mesmo contorno, z 0 a 1100 e 2100 a 2850 | dois |
| `MesmoContornoDuasVezesNaoSeJunta` | dois iguais, mesmas alturas | dois |
| `CamadaDeUmMilimetroNaoFechaAPorta` | camada de 1 mm em x 0–900 e em 1700–2600 | dois |
| `ParedeEmLNaoViraRetangulo` | 900 × 150 e, encostada na ponta, 150 × 900 | dois |
| `PedacoComFuroFicaComoVeio` | camada com furo e outra encostada | dois, com o furo |
| `OParMaiorSeJuntaPrimeiro` | miolo em x 0–3800 e y 0–190; reboco em 190–3610 × −15–0; pintura em 205–3595 × −30–−15; nas seis ordens | um, de seis cantos: (0, 0), (0, 190), (3800, 190), (3800, 0), (3595, −30) e (205, −30) |
| `OrdemNaoMuda` | os de cima, embaralhados | os mesmos contornos e alturas, a 0,001 mm |
| `LeitorJuntaAsCamadasDaParede`, em `LeituraDeShaftsContratoTests` | a fonte de `LerCorpo` | chama a junção só com `TipoLido.Parede`, antes de `Prismas` |
| `SondaEncontraALeitura` (já existe) | a sonda compila com o caso novo | passa |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** caso `ifc-camadas` na sonda, só compilado: um IFC com uma `IFCWALL` sem corpo próprio, agregada a três `IFCBUILDINGELEMENTPART` de 15, 120 e 15 mm com uma porta no meio. Esperado na leitura: dois lados e uma verga, de 150 mm, com uma referência de parede só.
- [ ] **Step 5:** suíte, add-in, Loader, API, arquitetura, a sonda compilada e commit `feat(shafts): camadas da mesma parede contam como uma`.

### Task 6a: "Esgoto sai em" e a leitura dos pavimentos do caminho

**Files:** Create `Revit/Shafts/CaminhoDaSessao.cs`; Modify `Janelas/{NiveisEFontes,AjustesDaJanela,EscolhasDoUsuario,JanelaShafts}.cs`, `Revit/Shafts/{PedidoDaSessao,LeituraDaSessao,EscolhaNaVista,ColetorDoPavimento}.cs` e, no Core, `RegrasDaLeitura.cs`; Test `JanelaShaftsTests.cs`, `LeituraDeShaftsContratoTests.cs`, `LeituraDoPavimentoTests.cs`, `RegrasDaLeituraTests.cs`.

**Interfaces**
- Consumes: `SaidaDoEsgoto` e `PedidoDeAnalise` (T4), a leitura (T5), `VidroDeBox.Separar` (T7).
- Produces:

```csharp
// Janela: os níveis passam a trazer a cota, e a sessão entrega quem é pavimento para cada escolha de papéis, sem voltar ao Revit
internal void MostrarNiveis(IReadOnlyList<(int Id, string Nome, double NivelMm)> niveis, int analisado, int? acima, int? abaixo);
internal void MostrarPavimentos(Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> contados);
// EscolhasDoUsuario
internal SaidaDoEsgoto Saida { get; }                 // nula: não informada
internal IReadOnlyList<int> Conferidos { get; }       // ids dos níveis do caminho, de cima para baixo
internal int? PavimentoDaSaida { get; }               // o que só tem o esgoto no teto; nulo com o esgoto no solo e sem a saída
// RegrasDaLeitura, no Core: a cota do pavimento a que o nível pertence, a menos de 1,5 m; nula se não é de nenhum
public static double? PavimentoDoNivel(double nivelMm, IEnumerable<double> pavimentosMm);
// LeituraDaSessao: os da análise, cada um com o de cima dele
internal static IReadOnlyList<(T Nivel, T Acima)> DaAnalise<T>((T Analisado, T Acima, T Abaixo) niveis, IReadOnlyList<T> maisAbaixo) where T : class;
// EscolhaNaVista: cada região com a cota da planta em que foi desenhada
internal IReadOnlyList<(double? PlantaMm, IReadOnlyList<RegiaoEmPlanta> Areas)> PorPlanta(PapelDaRegiao papel);
// CaminhoDaSessao: que pavimentos ler e o que vale em cada um. As funções são puras, para serem testadas sem o Revit
internal static IReadOnlyList<int> MaisAbaixo(IReadOnlyList<int> conferidos, int? daSaida);
internal static IReadOnlyList<T> Atravessados<T>(IReadOnlyList<T> daAnalise, SaidaDoEsgoto saida);
internal static IReadOnlyList<T> DasNotas<T>(IReadOnlyList<T> daAnalise, SaidaDoEsgoto saida);   // de quem vêm pendências e avisos
internal static int? PavimentoDaRegiao(double? plantaMm, int analisado, IReadOnlyList<int> conferidos,
    IReadOnlyList<(int Id, double NivelMm)> pavimentos);          // nulo: a região não conta
internal static (CaminhoDaDescida Caminho, IReadOnlyList<string> Avisos) Montar(SaidaDoEsgoto saida,
    IReadOnlyList<(int Id, string Nome, LeituraDoPavimento Lido)> atravessados,
    IReadOnlyList<(double? PlantaMm, IReadOnlyList<RegiaoEmPlanta> Areas)> semShaft, IReadOnlyList<RegiaoEmPlanta> semTubo,
    IReadOnlyList<(int Id, string Nome, double NivelMm)> doPredio);
```

**Regras**
- A combo "Esgoto sai em" fica logo abaixo de "De baixo" e começa em "Não informado". É refeita ao trocar nível ou papel. A escolha continua quando ainda existe, pela cota; senão, volta a "Não informado", com a nota "Escolha de novo onde o esgoto sai."
- `Pulado` é um dos motivos para não analisar, só com a saída informada.
- Os ids de `Conferidos` saem da cota, e nunca do nome.
- Leitura pedida, com a saída: o analisado, os `Conferidos` e o pavimento da saída, quando ela é um teto. O nível de cima de cada um é o anterior da lista, e o do primeiro, o analisado. O da saída entra porque a transição do último pavimento o lê em "De baixo": sem ele, a volta ao tipo leria tudo de novo. Sem a saída, os dois de hoje.
- As pendências e os avisos da leitura são os de `PendenciasDos` e `AvisosDos`, da Tarefa 5, com os pavimentos de que a análise depende: os que a prumada atravessa e, sempre, o de baixo. O que só tem o esgoto no teto fica de fora, a não ser que seja o de baixo.
- `ColetorDoPavimento` passa os painéis e as peças de cada pavimento por `VidroDeBox.Separar`.
- `PedidoDaSessao` já tem 246 linhas: a conta dos pavimentos e das regiões fica em `CaminhoDaSessao`.
- **Regiões:** com a saída, "Sem shaft" vai para o pavimento a que pertence o nível da planta em que foi desenhada (`GenLevel` da `OwnerViewId`): dos contados, do analisado e do de baixo, o de cota mais perto, a menos de 1,5 m. Se ele não é do caminho, a região não conta, com o aviso "1 região Sem shaft da planta de Tipo 12 não contou: a descida não passa por esse pavimento." Sem pavimento perto ou sem nível, vai para o analisado. "Sem shaft e sem tubo" vai para todos. A vaga vai para o pavimento dela. Sem a saída, tudo como hoje.
- Trocar a saída desatualiza a análise, como qualquer campo.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `SaidaComecaNaoInformada` | janela aberta | "Não informado", `Saida` nula |
| `SaidaAcompanhaONivelEOPapel` | trocar "De baixo"; trocar um papel que tira um pavimento | as opções de `Opcoes`; a escolha mantida e a perdida, com a nota |
| `SaidaDeMesmoNomeContinuaNoNivelDela` | duas coberturas, escolhida a de baixo, e troca de papel | a mesma cota |
| `PavimentoPuladoNaoAnalisa` | De baixo dois andares abaixo; De baixo em Nenhum, com pavimento embaixo | o texto de `Pulado`, só com a saída informada |
| `TrocarASaidaDesatualiza` | com resultado na tela | `Desatualizada`, Inserir apagado |
| `SemShaftValeNoPavimentoDaPlanta` | planta do analisado; de um pavimento do caminho; do osso dele, 50 mm abaixo; de um pavimento acima do analisado e do pavimento da saída; de um nível que não é pavimento; sem nível; sem a saída | o analisado; o da planta, nos dois seguintes; nenhum, com o aviso, nos dois de fora; o analisado, nos outros |
| `RedeDoPontoOfereceOPluvial` | combo aberta | as cinco redes. Já passa desde a Tarefa 1: fica de guarda |
| `NotasDaSessaoSaoDosPavimentosDaAnalise`, em `LeituraDeShaftsContratoTests` | as fontes da leitura | a de `LeituraDaSessao` tem `_lidos.PendenciasDos(_daAnalise)` e `_lidos.AvisosDos(_daAnalise)`; a de `LeitorDoPavimento` tem `_tocados = Posicoes(onde);` duas vezes |
| Os de hoje | ordem de Tab, nomes para o leitor de tela, menor tela | passam com a combo nova |

- [ ] **Step 2:** rodar os testes do add-in. Esperado: falha.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** add-in, Loader e a sonda compilada. Esperado: tudo passa.
- [ ] **Step 5:** arquitetura e commit `feat(shafts): saída do esgoto na janela e leitura do caminho dela`.

### Task 6b: A coluna "Reto até", os detalhes e a prévia embaixo

**Files:** Modify `Janelas/{JanelaShafts,ListaDeLocais,LinhaDeLocal,DetalhesDoResultado}.cs`, `Revit/Shafts/{SessaoShafts,InsercaoPelaJanela,PreviaShafts}.cs`; Test `JanelaShaftsTests.cs`, `InsercaoPelaJanelaTests.cs`.

**Interfaces**
- Consumes: `LocalAnalisado.Descida` e `DasPlantas` (T4), `TextoDaDescida` (T3), Tarefa 6a.
- Produces: `InsercaoPelaJanela.Analise` passa a uma classe, no lugar da tupla: `Pedido`, `Resultado`, `Analisado`, `Abaixo` e `Plantas`, os ids dos níveis: o analisado e, depois dele, os do caminho, na ordem dele. O pavimento `i` de `CaminhoDaDescida.Pavimentos` é `Plantas[i + 1]`.

**Regras**
- **Lista de hoje:** com algum local com descida, a coluna "Reto até" entra antes de "Situação", com `Valor` e, na dica, `Motivo`; e "Ordenar por" a oferece, com quem desce mais primeiro. Os detalhes ganham as linhas de `Detalhes`. A lista rola de forma contínua, com ou sem a coluna: na menor tela, a linha pode ser mais alta que a lista.
- **Prévia:** o retângulo e os tubos, em círculo, na planta do analisado e de cada pavimento do caminho; a ventilação só com o contorno, e só até onde ela vai. A rota continua como hoje, no analisado e no de baixo. Em outra planta, `DasPlantas` com o analisado e os pavimentos do caminho. Com a saída no teto do de baixo, que por isso fica fora do caminho, vale a frase de sem a descida, com o analisado e ele.
- Sem a saída, a lista, os detalhes e a prévia são os de hoje.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `RetoAteSoComDescida` | resultados com e sem | a coluna aparece e some; valores e dicas |
| `OrdenarPorRetoAte` | três locais | chega, para mais embaixo, para mais em cima |
| `InserirMantemADescida` | inserir uma linha que para | a linha inserida ainda mostra "Reto até" |
| Os de hoje | ordem de Tab, nomes para o leitor de tela, menor tela | passam com a coluna nova |

- [ ] **Step 2:** rodar os testes do add-in. Esperado: falha.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** add-in, Loader e a sonda compilada. Esperado: tudo passa. `RetrataAJanela` com a saída informada, imagem aberta e conferida.
- [ ] **Step 5:** arquitetura e commit `feat(shafts): coluna Reto até e prévia da descida`.

### Task 7: Ambientes, vãos fechados e o painel de box

**Files:** Create `MalhaDePlanta.cs`, `AmbientesDoPavimento.cs`, `VaoFechado.cs`, `VidroDeBox.cs`; Test `AmbientesDoPavimentoTests.cs`, `VidroDeBoxTests.cs`.

**Interfaces**
- Consumes: `PavimentoLido`, `PecaLida` (T1). Quem chama `VidroDeBox.Separar` no add-in é a Tarefa 6a.
- Produces:

```csharp
public sealed class AmbientesDoPavimento
{
    public const int Nenhum = 0, Fora = 1;                                        // os outros números são ambientes e vãos
    public AmbientesDoPavimento(PavimentoLido pavimento, IReadOnlyList<Ponto> perto, CancellationToken cancelar);
    public int De(Ponto ponto);                                                   // Nenhum em cima de barreira e fora da malha
    public (int Ambiente, Ponto Ponto) MaisProximo(Ponto ponto, Ponto centro);    // centro: o do corpo do aparelho; no clique, o próprio ponto
    public IReadOnlyList<VaoFechado> Vaos { get; }
}
public sealed class VaoFechado
{
    public LocalDeShaft Lugar { get; }            // comprimento no lado maior
    public IReadOnlyList<int> Donos { get; }      // nenhum, um ou, no empate, dois
}
public static class VidroDeBox
{   // paineis: referências, em pavimento, de painel e parede cortina sem "box" no nome
    public static (PavimentoLido Pavimento, IReadOnlyList<PecaLida> Pecas) Separar(PavimentoLido pavimento,
        IReadOnlyCollection<string> paineis, IReadOnlyList<PecaLida> pecas, CancellationToken cancelar);
}
```

**Regras**
- **Barreiras:** `ParedeLeve` de qualquer espessura, `ParedeEstrutural` e `Pilar` que cortam o plano a 1500 mm do nível, e as `PortaOuJanela` do pavimento em qualquer altura. A parede cresce 50 mm em cada ponta do lado maior. A célula com o centro a até 12,5 mm da barreira é dela. Bloqueio por blocos que se dividem em quatro, com `Cobre` e `CobreCirculo`, e não célula a célula: parede girada tem caixa grande.
- **Região:** células livres ligadas pelos quatro lados. A que chega à borda da malha é `Fora`.
- **Vão:** região de até 0,6 m² na malha, sem célula vizinha, pelos quatro lados, de célula tomada por porta ou janela. Direção: a da face de barreira mais próxima do meio; no empate a 1 mm, a da face da primeira referência em ordem alfabética. Lados: do meio até as faces, por três raios em cada um, a −0,4, 0 e +0,4 da outra medida. Repetir a direção e os lados uma vez, a partir do meio do retângulo achado: o meio das células erra alguns milímetros no prédio girado, e o vão quadrado desempataria por ruído. A área que decide, de 0,012 a 0,35 m², é a desse retângulo. Regiões que medem o mesmo retângulo, a 1 mm, são um vão só: girada, a malha parte uma fresta em várias.
- **Dono:** cada lado do vão é dividido em partes iguais, tantas quantos os 50 mm inteiros que cabem nele e no mínimo uma, com um raio no meio de cada uma, para fora, até sair da parede. Assim o apartamento espelhado vê o mesmo trecho, a não ser com uma face bem no meio de um lado de partes ímpares: ali muda uma parte. De cada raio: a espessura atravessada, medida nos contornos, e a região adiante, que é a da célula livre mais próxima do ponto em que o raio sai, a até 40 mm. Por ambiente, a espessura do meio e quanto ele vê do vão. `Fora`, outro vão e região de até 0,5 m² não contam. Vence a parede mais fina; até 20 mm de diferença, quem vê mais; até 50 mm também no trecho, os dois.
- **Sentido de `Lugar`:** dos dois, o que põe a frente do lado de um dono; sem dono nos lados maiores, o da face de barreira mais próxima do meio; no empate, a da primeira referência em ordem alfabética.
- **`MaisProximo`:**
  1. Região de um lugar é a da célula livre mais próxima, a até 40 mm, e nenhuma dentro de barreira: a 20 mm da face, a célula já pode ser da barreira.
  2. Serve o lugar a 20 mm ou mais de toda barreira, medidos no contorno e não na célula, fora de vão e na região do `centro`, `Fora` inclusive. Se o centro está em barreira ou em vão, serve qualquer região que não seja vão.
  3. O ponto que serve volta como está. O que não serve anda em linha reta para o centro e, além dele, até a mesma distância do outro lado, de 5 em 5 mm, e para no primeiro lugar que serve, afinado por bisseção a 0,001 mm.
  4. Sem lugar no caminho, e no clique em cima de parede ou de vão, que não tem caminho: o ponto mais próximo da região do centro, se ele está livre e fora de vão; senão, o do ambiente mais próximo; senão, o de `Fora`. Sempre a até 400 mm e levado 20 mm para dentro; sem nenhum, `Nenhum`.
  5. O ambiente devolvido é o da região em que o ponto parou, e quem recebe o ponto não chama `De` de novo.
  O aparelho encostado tem o ponto na face da parede, e a face tanto pode contar como livre quanto como parede, conforme o giro da planta. Há corpo que atravessa parede: chuveiro de parede com o braço dentro do forro de 20 mm ou cruzando o shaft. O lugar mais próximo do ponto, em vez do caminho pelo corpo, punha esses aparelhos atrás do forro ou no cômodo vizinho.
- **`VidroDeBox`:** o painel a até 1000 mm de uma peça `Chuveiro` sai de `PortaOuJanela` e volta como peça `Box` quando, numa malha de 6 × 6 m em volta do chuveiro, os dois lados dele (50 mm além de cada face, no meio) caem na mesma região, ou a região do chuveiro, de um dos lados dele, não encosta em nenhuma porta que não seja painel. Região que chega à borda da malha local conta como com porta. O painel que dá para fora continua janela, também dentro do box fechado: quando a região do outro lado chega à borda da malha local, vale a do pavimento inteiro, e quem chega à borda dela está fora. Essa malha só é montada nesse caso, uma vez por pavimento. Com o meio do corpo do chuveiro em barreira, ou na face dela, a região dele é a das quinas do corpo que ficam fora de barreira, se é uma só. Sem chuveiro a até 1 m, nada é calculado.

- [ ] **Step 1: testes que falham**

Prédio: o Tipo 3 da torre, com `perto` em (1400, 2400), salvo onde a tabela diz outra coisa. Espessuras de paredes novas entre as faces dadas.

| Teste | Situação | Esperado |
|---|---|---|
| `ParedesEPortaFechamOAmbiente` | — | (900, 1200) e (1700, 200) no mesmo; (−500, 1200) em `Fora`; (900, 75) em `Nenhum` |
| `MuretaEBoxNaoSeparam` | mureta de 1200 mm e peça `Box` atravessando o banheiro | um ambiente só |
| `ParedeFinaSepara` | parede de 10 mm, a 0° e a 30° | dois ambientes |
| `FrestaDeModelagemNaoVaza` | parede que para a 50 mm da outra; a 200 mm | separa; é `Fora` |
| `VaoFechadoTemAsMedidasDasFaces` | parede de 50 mm em 1000–1750 × 2380–2430 e outra fechando em x = 950–1000 | um vão de 750 × 120, meio em (1375, 2490), dono o banheiro |
| `VaoQuadradoTemADirecaoDaPrimeiraReferencia` | vão de 160 × 160, a 0°, 30° e 90° | a mesma direção em relação ao prédio, nas três |
| `VaoComPortaNaoEVao` | porta na parede de 50 mm | nenhum vão |
| `TamanhoForaDaFaixaNaoEVao` | 95 × 120 e 700 × 520 mm | nenhum |
| `DonoEOAmbienteDaParedeMaisFina` | paredes de 70 e de 100 mm entre o vão e dois ambientes | o da de 70 |
| `EmpateDeParedeVaiParaQuemVeMais` | 90 e 100 mm; um vê 750, o outro 300 mm | o primeiro |
| `EmpateCompletoTemDoisDonos` | 90 e 100 mm, os dois veem 750 mm | dois |
| `ForaNuncaEDono` | fachada de 50 mm de um lado, banheiro com 100 do outro | o banheiro |
| `PontoNaParedeVaiParaOAmbiente` | (1400, 2580), com o centro nele mesmo e com o centro em (1400, 2400) | (1400, 2530), no banheiro, nos dois |
| `PontoNaFaceVaiParaDoisCentimetrosDela` | 81 pontos de x = 1300 a 1500, a cada 2,5 mm, em y = 2550, 2545 e 2531, com o centro em y = 2400; o prédio a 0°, 37° e 75° | todos em y = 2530, a 0,01 mm, no banheiro |
| `AparelhoDaVarandaNaoVaiParaTrasDaParede` | banheiro sem a parede sul; ponto (1400, 2600), centro (1400, 2400), outro ambiente atrás da parede norte | (1400, 2530), em `Fora` |
| `PontoAtrasDeParedeFinaVoltaParaOLadoDoCorpo` | parede de 20 mm em 1100–1650 × 2330–2350, solta das outras; ponto (1400, 2350), centro (1400, 2075); a 0°, 30° e 90° | (1400, 2310), no banheiro |
| `CorpoQueAtravessaOVaoFicaNoAmbienteDoCentro` | o vão de `VaoFechadoTemAsMedidasDasFaces` e outro ambiente atrás da parede norte; ponto (1400, 2550), centro (1400, 2370), a 10 mm da parede de 50; a 0°, 30° e 90° | (1400, 2360), no banheiro |
| `PontoLivreEmOutroAmbienteVaiParaODoCentro` | outro ambiente atrás da parede norte; ponto (1400, 2740), centro (1400, 2400) | (1400, 2530), no banheiro |
| `PontoLongeDeTudoNaoTemAmbiente` | dentro de um bloco de 1 m | `Nenhum` |
| `ElementoPerdidoLongeNaoAumentaAMalha` | parede a 5 km | o mesmo resultado, em menos de 2 s |
| `GiradoDaOMesmo` | os de cima, a 30° e 90° e a 100 km da origem | os mesmos vãos e donos, a 1 mm |
| `PainelQueNaoSeparaEBox` | painel a 900 mm do chuveiro, com passagem ao lado | sai dos vãos e entra como `Box` |
| `PainelQueFechaSoOChuveiroEBox` | painéis fechando 900 × 900 mm em volta do chuveiro, sem porta | `Box` |
| `JanelaDoBanheiroContinuaJanela` | painel na fachada, a 600 mm do chuveiro; painel entre dois ambientes com porta | nada muda |
| `PainelDeFachadaNoBoxContinuaJanela` | box fechado por dois painéis e um terceiro na fachada, em banheiro com porta, de 2 m e de 5 m de comprimento | os dois viram `Box`; o da fachada continua janela |
| `ChuveiroComOMeioNaParedeTemARegiaoDasQuinas` | box fechado, com o meio do corpo do chuveiro na face da parede e 50 mm dentro dela | os painéis viram `Box` |
| `PainelLongeDoChuveiroNaoEOlhado` | a 1001 mm | nada muda |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar. O cancelamento é conferido em cada etapa e a cada mil blocos.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte, API, arquitetura e commit `feat(shafts): ambientes, vãos fechados e vidro de box`.

### Task 7b: Quem vê o vão e o shaft que a arquitetura desenha cheio

**Files:** Create `BlocoDeParede.cs`; Modify `AmbientesDoPavimento.cs`, `VaoFechado.cs`, `BarreiraDaDescida.cs`, `PavimentoLido.cs` e `VidroDeBox.cs` (o que é porta num lugar só), `FaceDeApoio.cs`, `ContornosEmPlanta.cs`; Test `BlocoDeParedeTests.cs`, `VaoFechadoTests.cs`, `DonosDoVaoTests.cs`, `DescidaRetaTests.cs`.

**Interfaces**
- Consumes: `AmbientesDoPavimento`, `VaoFechado` (T7), `BarreiraDaDescida` (T2), `PavimentoLido.Apoios`.
- Produces: `Vaos` traz os vãos e, depois, os blocos. `De`, em cima do bloco, continua `Nenhum`. `BlocoDeParede` é `internal`.

```csharp
public sealed class VistaDoVao   // Ambiente, ParedeMm, TrechoMm: uma por região que vê o vão através da parede, Fora inclusive
public sealed class VaoFechado   // construtor: lugar, donos, vistas, cheio
{
    public IReadOnlyList<VistaDoVao> Vistas { get; }   // as dos donos primeiro, na ordem de Donos
    public bool Cheio { get; }                         // verdadeiro no bloco
}
```

**Regras**
- **Dono, no empate** (muda a Tarefa 7): entre os ambientes com parede até 20 mm mais grossa que a mais fina, são donos os que veem 2/3 ou mais do maior trecho: `3 * trecho >= 2 * maior`, sem ruído. Dois banheiros de costas para o mesmo shaft veem 870 e 750 mm: com os 50 mm de antes, o shaft ficava só com um, e o dono trocava com o giro.
- **Tamanho do vão** (muda a Tarefa 7): a área do retângulo vai a 0,6 m², e o lado maior dele, a 2000 mm. Na malha, a região olhada vai a 0,7 m²: quem decide é o retângulo. Nos onze projetos com a rede lida, o vão com tubo tem até 1910 mm; dos 31 de mais de 2000 mm, nenhum tem.
- **Vistas:** a espessura do meio e o trecho visto, pelos raios do dono, de cada região que conta para o dono, e de `Fora`, que continua sem ser dona de vão. No bloco, os raios saem dos quatro lados do retângulo e não contam a própria parede: o que já sai livre dá 0 mm, e a vista do dono dá sempre 0 mm. O raio que sai pela ponta do bloco olha até 70 mm adiante, porque na malha a ponta da parede cresce: quem está atrás do vidro também o vê. Depois das dos donos, as vistas vêm da parede mais fina à mais grossa; no empate, a ordem é a dos números dos ambientes, que muda com a leitura, e nenhuma regra pode contar com ela. A Tarefa 8a usa as vistas para o aparelho do ambiente ao lado.
- **Bloco, por quê:** em sete dos onze projetos com a rede lida, o shaft não é um vão entre paredes: é uma `ParedeLeve` curta e grossa. Sem esta regra, o lugar cai no tubo do projeto em 287 de 440 chuveiros; com ela, em 415.
- **Candidata:** `ParedeLeve` de `Apoios` que corta o plano a 1500 mm do nível, com as medidas da tabela de constantes. O retângulo é o do contorno na direção do lado mais comprido dele. Com um pilar ou uma parede estrutural no centro do retângulo, ela é o revestimento da estrutura, e não um bloco.
- **Barreiras em volta:** as da malha, menos a própria parede, pelo contorno e sem os 50 mm que a parede cresce na malha. A `ParedeLeve` de até 60 mm (`EhParedeFina`), como revestimento e vidro, não é barreira aqui. Ponto *livre* é o que fica a mais de 1 mm de todas elas. A face conta como parede: a 100 mm da ponta costuma estar a de uma parede de 100.
- **Amostras:** o comprimento se divide em trechos iguais, tantos quantos os 50 mm inteiros que cabem nele, com uma amostra no meio de cada um.
- **Lado que serve.** Cada lado comprido é testado como frente, e ele serve com as três coisas:
  1. *Frente:* 2/3 ou mais das amostras caem numa mesma região, `Fora` inclusive. Cada amostra vai a 20 mm da face, fora do bloco, e daí de 10 em 10 mm, até 80, enquanto estiver a até 1 mm de uma parede fina; para na primeira barreira, e então não conta; a que chega aos 80 mm ainda na parede fina também não. A região é a da célula livre mais próxima do ponto em que ela parou, a até 40 mm, e a de um vão não conta. Parar pelo contorno da parede fina, e não pela malha, é o que faz o bloco não depender do giro.
  2. *Ponta:* 70 mm além de uma das pontas, na direção do comprimento, os pontos a 20 e a 80 mm atrás da frente são livres e estão fora do retângulo de todo vão fechado em que cabe um tubo, o de lado menor de 101,6 mm ou mais. Fresta de 30 a 60 mm aparece ou some da malha com o giro.
  3. *Costas:* 2/3 ou mais das amostras têm, em algum ponto de 20 a 100 mm atrás das costas, de 10 em 10 mm, uma parede ou pilar a até 1 mm; porta, janela e parede fina não contam. Numa fresta dessas o DN 100 não passa. Ou, 70 mm além da mesma ponta do item 2, o ponto a 20 mm das costas, do lado de dentro, não é livre: a parede da mesma linha é mais fina.
- **Donos:** a região da frente de cada lado que serve, uma ou duas. `Fora` pode ser dona de bloco; de vão, não.
- **`Lugar`:** o retângulo, com a largura no comprimento e a referência da parede como apoio. A frente é a do lado que serve; com os dois, a do lado da primeira face comprida do contorno em sentido anti-horário, em que comprimentos a até 1 mm são iguais.
- **Descida:** na barreira de um pavimento do caminho, a parede comum com todos os cantos do contorno dentro do retângulo do shaft crescido 50 mm é o próprio bloco e não dá `DentroDaParede`. Sem isso, todo pavimento tipo avisaria. A mais comprida ou deslocada continua avisando.

- [ ] **Step 1: testes que falham**

O prédio da Tarefa 7, com a parede do bloco em 950–1750 × 2430–2550, z 0 a 2850, salvo onde a tabela diz outra coisa. "Um" é um `VaoFechado` só, `Cheio`.

| Teste | Situação | Esperado |
|---|---|---|
| `BlocoEncostadoNaParede` | — | um de 800 × 120, meio (1350, 2490), frente para o sul, dono o banheiro; `De` no meio dele, `Nenhum` |
| `TrechoMaisGrossoDaParede` | parede norte só em x 0–900; bloco em 900–1900 × 2450–2700 | um de 1000 × 250, dono o banheiro |
| `VidroNaPontaNaoTira` | parede de 20 mm em 930–950 × 150–2550 | um, dono o lado do chuveiro |
| `BlocoEmVarandaAberta` | sem a parede sul e sem a porta | um, dono `Fora` |
| `BlocoDosDoisLados` | outro ambiente ao norte; parede norte só em x 0–700; parede em 1500–1750 × 2450–2600; bloco em 700–1500 × 2450–2700 | um de 800 × 250, donos o banheiro e o ambiente do norte |
| `QuemVeDoisTercosDoOutroTambemEDono` | vão de 750 × 120 com 90 mm para o banheiro, que vê 870 mm, e 100 mm para a sala ao norte, onde um pilar em 1575–2000 × 2650–3250 deixa ver 550 mm; em 1625–2000, 600 mm | só o banheiro; os dois |
| `ForaVeMasNaoEDona` | banheiro com 100 mm e fachada de 50 mm | dono o banheiro; vistas do banheiro, 100 mm, e de `Fora`, 50 mm |
| `BlocoTemVistaPorTras` | sala ao norte com bloco em 950–1750 × 2700–2820, encostado na parede de 150 mm | dona a sala, com 0 mm; vista do banheiro, 150 mm |
| `VaoEmLNaoMedeAParede` | vão de 120 mm em 900–1750 × 2430–2550, ligado pela ponta oeste a uma fresta de 90 mm em 900–1750 × 2290–2380; entre os dois, a parede de 50 mm em 1050–1750, com o meio das células dentro dela | 850 × 120, meio (1325, 2490) |
| `FrestaNaPontaNaoTira` | fresta fechada de 90 × 250 e de 110 × 250 mm entre a ponta esquerda do bloco e uma parede de 20 mm | o bloco; nenhum bloco |
| `BlocoAoLadoDeVao` | o vão de `VaoFechadoTemAsMedidasDasFaces` e bloco em 150–600 × 2430–2550 | o vão, que não é `Cheio`, e o bloco, os dois do banheiro |
| `PontaDentroDeVaoNaoServe` | bloco em 150–900 × 2430–2550 e parede em 900–1750 × 2380–2430 | só o vão, de 850 × 120 |
| `PontaFechadaNaoServe` | parede de 70 mm, de y = 1500 a 2550, a 70 e a 72 mm da ponta esquerda; parede de 60 mm, a 40 mm dela | nenhum; um; um |
| `FrenteDivididaNaoServe` | parede em 1300–1400 × 150–2430; em 1100–1120 × 150–2430 | nenhum; um, dono o lado maior |
| `TocoNaoEBloco` | bloco em 900–1050 × 1850–2550 | nenhum |
| `ParedeInteiraGrossaNaoEBloco` | parede em 600–750 × 1400–2550 e outra em 750–1750 × 1400–1650 | nenhum |
| `PedacoDaMesmaParedeNaoEBloco` | parede norte em duas, 0–900 e 900–1900, as duas em y 2550–2700 | nenhum |
| `MedidasDoBloco` | espessura de 101 e de 102; comprimento de 399 e de 400, de 1201 e de 1200; 1200 × 501 e 1200 × 500 | nenhum e um, nos quatro |
| `ContornoRecortadoNaoEBloco` | na quina da frente, recorte de 300 × 81 e de 300 × 80; pontas em meia-esquadria, (950, 2550), (1070, 2430), (1630, 2430), (1750, 2550) | nenhum; um de 800 × 120; um de 800 × 120 |
| `RevestimentoNaFrente` | parede de 60 e de 70 mm encostada na frente, em x 950–1750; a 20 mm dela, parede de 60 e de 50 mm | um; nenhum; nenhum; um |
| Vão na frente, parede fina como único encosto, estrutura por dentro | vão de 600 × 120 na frente de 12 das 16 amostras; parede de 60 mm atrás, com 170 mm livres depois dela; pilar ou parede estrutural no centro, e um pilar só na ponta | só o vão; nenhum; nenhum, e um |
| `RevestimentoEmVolta` | bloco em 950–1750 × 2400–2520, com paredes de 30 mm em 920–1750 × 2370–2400, 920–950 × 2400–2550 e 950–1750 × 2520–2550 | um, meio (1350, 2460), dono o banheiro |
| `FrestaAtrasDoBloco` | bloco a 100 e a 110 mm da parede norte, em y 2330–2450 e 2320–2440 | um, meio (1350, 2390); nenhum |
| `TamanhoForaDaFaixaNaoEVao` (muda o da Tarefa 7) | 95 × 120; 1000 × 600 e 1000 × 610; 250 × 1990 e 250 × 2010 mm | nenhum; um vão e nenhum; um vão e nenhum |
| `CadaTuboOlhaAteOndeODiametroDeleAlcanca` (já existe, em `DescidaRetaTests`) | mais um caso: a viga do piso em 1046 e um tubo de 50 mm em (50, 1100) | `PoucaFolga, viga 7 (EST), 29.0, Térreo` |
| `SoDePisoATeto` | topo a 1999 e a 2000; fundo a 500 e a 499 | nenhum e um, nos dois |
| `GiradoDaOMesmo`, `OrdemDaLeituraNaoMuda` | os de cima, a 30° e 90° e a 100 km da origem; elementos embaralhados | o mesmo, a 1 mm |
| `OBlocoDoProprioShaftNaoAvisa`, em `DescidaRetaTests` e na lista de `GiradoDaOMesmo` | no Térreo, parede em 950–1800 × 2380–2600; em 949–1800 | nada; `DentroDaParede` com 101,6 |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa. Dos testes das Tarefas 2 e 7, mudam `EmpateDeParedeVaiParaQuemVeMais` e `EmpateCompletoTemDoisDonos`, pelo empate por 2/3; `TamanhoForaDaFaixaNaoEVao`, `PilarDentroDoVaoDeixaOEspacoAoLado` e `RegiaoDeAteMeioMetroQuadradoNaoEDona`, pelo tamanho novo do vão.
- [ ] **Step 5:** suíte, API, arquitetura e dois commits, nesta ordem: `feat(shafts): quem vê o vão através da parede` e `feat(shafts): shaft desenhado como parede maciça`.

---

## Entrega 3 — um lugar por aparelho

### Task 8a: O vão e o canto de cada aparelho

**Files:** Create `Aparelho.cs`, `AparelhosDoPavimento.cs`, `LugarNoTipo.cs`, `PedidoPorAparelho.cs`, `LugaresDoAparelho.cs`, `AnalisePorAparelho.cs`; Modify `GeradorDeCandidatos.cs`, `ResultadoDaAnalise.cs` (`LocalAnalisado`), `TextoDeShafts.cs`; Test `AnalisePorAparelhoTests.cs`.

**Interfaces**
- Consumes: `CaminhoDaDescida`, `NaMelhorPosicao`, `TextoDaDescida` (T2, T3), `AmbientesDoPavimento` (T7), `VaoFechado.Vistas` e `Cheio` (T7b).
- Produces:

```csharp
public enum TipoDeAparelho { Chuveiro, Pia, Servico, Lavabo }
public sealed class Aparelho   // Tipo, Numero, Pontos (em planta, já no ambiente), Ambiente (o que MaisProximo devolveu), Clicado, Nome ("Chuveiro 4", "Serviço 1")
public sealed class LugarNoTipo
{
    public string Nome { get; }                          // "Chuveiro 4", "Pia 2 e Serviço 1", "outro canto", "Meu ponto 1"
    public IReadOnlyList<Aparelho> Aparelhos { get; }    // vazio em Meu ponto
    public double? DistanciaMm { get; }                  // nula em Meu ponto
    public bool SegundaLinha { get; }                    // vem logo depois da linha do aparelho
    public bool VaoFechado { get; }                      // o vão ou o bloco da Tarefa 7b
    public string PertoDe { get; }                       // o chuveiro, no recolhido; nulo nos outros
}
public sealed class PedidoPorAparelho
{
    public PedidoPorAparelho(CaminhoDaDescida caminho, IReadOnlyList<(TipoDeAparelho Tipo, Ponto Ponto)> clicados,
        double? larguraMm, double? profundidadeMm, int tubosDeEsgoto, int tubosDePluvial, IReadOnlyList<ShaftExistente> existentes,
        IReadOnlyList<Ponto> pontosDoUsuario, AlturasInformadas alturas, IReadOnlyList<string> pendenciasDaLeitura,
        IReadOnlyList<string> avisosDaLeitura);
    // áreas, vagas e peças vêm no caminho
}
public static class AnalisePorAparelho
{
    public static ResultadoDaAnalise Executar(PedidoPorAparelho pedido, IProgress<double> progresso, CancellationToken cancelar);
}
// LocalAnalisado: último parâmetro, LugarNoTipo lugar = null. ComoInserido mantém Descida e Lugar.
// TextoDeShafts: a de hoje, que recebe LocalDeShaft, continua
public static string DoLocal(LocalAnalisado local);                      // "Chuveiro 4", "outro canto de Chuveiro 4", "Meu ponto 1"; sem Lugar, o texto de hoje
// GeradorDeCandidatos
internal IReadOnlyList<LocalDeShaft> Gerar(DimensoesDoShaft dimensoes, IReadOnlyList<Ponto> perto, double alcanceMm);  // só as faces ao alcance
internal VerificacaoDoLocal VerificarNoTipo(LocalDeShaft local);
```

**Regras**
- **Aparelhos lidos:** `Chuveiro`; `Pia`; `Tanque` e `Lavadora`, que formam serviço. O ponto é o meio do lado do corpo de menor distância com sinal a uma parede ou pilar; com lados empatados a 1 mm, a média dos pontos deles. Depois, `MaisProximo`, com o centro do corpo. Repetidos do mesmo tipo, ligados por menos de 300 mm, viram a média. Tanques e lavadoras do mesmo ambiente, ligados por até 1500 mm, são um serviço: os pontos dele são os dos tanques ou, sem tanque, os das lavadoras. O clicado entra como está, e o lido a menos de 300 mm dele, do mesmo tipo, sai.
- **Número:** por tipo, X e depois Y, ao milímetro.
- **Tubos:** todos DN 100, o esgoto com a rede do aparelho (chuveiro e lavabo `Esgoto`, pia `Gordura`, serviço `Servico`). No canto e em Meu ponto, `tubosDeEsgoto` e `tubosDePluvial`, obrigatórios, e uma `Ventilacao`, `soSeCouber`. No vão, que não estica, o primeiro esgoto é obrigatório; `soSeCouber`, nesta ordem, os outros esgotos, a ventilação e o pluvial. `perto` é o ponto do aparelho mais próximo do shaft.
- **Tamanho:** o inicial cresce ao centímetro até `ComprimentoMm` dos tubos de esgoto e de pluvial, mais o da ventilação quando algum pavimento do caminho tem aparelho. O digitado em que esgoto e pluvial não cabem é recusado: "Os tubos não cabem no shaft de 200 × 120 mm. O mínimo é 233,2 × 101,6 mm." Com um campo só digitado, o outro é o inicial.
- **Vão,** cheio ou não: entre os de que o ambiente do aparelho é dono, com fundo de 101,6 mm ou mais e lugar para um tubo, a até 2000 mm do ponto; o mais próximo; no empate de 1 mm, o desempate do canto. O tamanho é o dele. O que está sobre área marcada, vaga ou escada não conta: é assim que o usuário diz que um vão é elevador ou duto. Das outras verificações do canto, nenhuma vale.
- **Vão do ambiente ao lado:** só quando nenhum dos próprios serve, e pelas mesmas condições: o mais próximo dos que o ambiente do aparelho, `Fora` inclusive, vê em 100 mm ou mais. O vão vale sem mais nada: há shaft que abre para o corredor por uma parede fina, e o corredor não tem aparelho. O bloco (`Cheio`) só vale quando num ambiente dono há chuveiro, bacia, lavatório, pia, tanque ou lavadora a até 2000 mm do retângulo dele. A peça conta pelo centro do corpo, levado por `MaisProximo`; o aparelho clicado, pelo ponto dele. Um pedaço de parede do hall não tem aparelho perto e não vira shaft do banheiro que fica atrás dele.
- **Canto:** as posições de `Gerar` a até 3000 mm, do ponto ao retângulo, com uma ponta encostada, o centro no ambiente do aparelho e à vista de um dos pontos dele. Para cada face, lado encostado e posição da ponta, vale o maior tamanho que passa em `VerificarNoTipo`, sem ficar menor que 400 mm nem que `ComprimentoMm` dos tubos obrigatórios. À vista: o segmento não cruza `Apoios` que não é parede fina. Quinas ligadas por menos de 200 mm são uma só, e fica nela a que desce mais; depois, sem louça embaixo, menos avisos, mais comprida, mais perto, mais à esquerda.
- **`VerificarNoTipo`:** laje do piso e do teto, com a abertura avisando como hoje, e só os impedimentos do retângulo inteiro; a frente do vão com 20 mm a menos em cada ponta. O gerador é montado sem pavimento de baixo, sem existentes e com um DN 100.
- **Louça embaixo:** bacia, lavatório, pia, tanque ou lavadora do pavimento, que cobre o eixo do shaft: o segmento a meia profundidade, na direção do comprimento e sem 50 mm em cada ponta. A que o shaft só raspa não conta. A do próprio aparelho conta.
- **Ordem dos cantos:** distância ao milímetro, com 1000 mm a mais no que tem louça embaixo; desce mais; menos avisos; o da esquerda de quem olha do ponto do aparelho (com vários, do meio deles) para o meio das quinas dos dois. "Mais à esquerda", acima, é de quem olha dele para a quina.
- **Linha:** nesta tarefa, uma por aparelho: o vão ou, sem vão, o primeiro canto que desce; sem nenhum, o mais perto. A segunda linha, o resumo, os avisos do resultado e as pendências são da Tarefa 8b.
- **Avisos do lugar,** em `LocalAnalisado.Avisos`, antes dos do gerador: "vão fechado na arquitetura: confira se é shaft"; "vão dividido com o ambiente ao lado: confira", com dois donos; "vão do ambiente ao lado: confira", quando o dono é outro; no cheio, "bloco de parede na arquitetura: confira se é shaft", "bloco dividido com o ambiente ao lado: confira" e "bloco do ambiente ao lado: confira"; "em cima de bacia 88: confira", com a louça de cima e com bancada, pela mesma medida. A distância que a linha mostra é a medida, sem os 1000 mm.

- [ ] **Step 1: testes que falham**

Torre, com um chuveiro de corpo 1300–1500 × 2350–2550, z 2000 a 2200, só no Tipo 3; um esgoto e um pluvial. Sem aparelho embaixo, a ventilação fica fora da conta. "Quina NE" é (1750, 2550); "quina NO", (150, 2550).

| Teste | Situação | Esperado |
|---|---|---|
| `ChuveiroRecebeOCantoMaisPerto` | — | "Chuveiro 1", 750 × 120 encostado na quina NE, distância 0, `ChegaAoFim` |
| `VaoFechadoVemAntesDoCanto` | o vão da Tarefa 7, no lugar da quina NE | `VaoFechado`, com o aviso dele |
| `BlocoDeParedeValeComoVao` | o bloco da Tarefa 7b e o chuveiro em 1300–1500 × 2230–2430; o mesmo, sem a parede sul e sem a porta; o de `BlocoDosDoisLados` | `VaoFechado`, 800 × 120, distância 20, com o aviso de bloco; igual; 800 × 250, com os dois avisos |
| `VaoDoAmbienteAoLadoServe` | sala ao norte da parede de 150 mm, com vão em 1000–1750 × 2700–2820 fechado por parede de 50; sem lavatório e com lavatório na sala | `VaoFechado`, meio (1375, 2760), distância 170, com o aviso do ambiente ao lado, nos dois |
| `VaoVistoSoPelaPontaNaoServe` | o vão atrás da quina NE, que o ambiente vê em 100 e em 75 mm | `VaoFechado`; canto |
| `BlocoDoAmbienteAoLadoServe` | no lugar do vão, o bloco em 950–1750 × 2700–2820; lavatório com o centro a 380, a 2000 e a 2001 mm dele; sem lavatório; no lugar dele, uma pia clicada a 380 mm | `VaoFechado`, 800 × 120, distância 170, com o aviso; igual; canto; canto; o bloco |
| `VaoProprioVemAntesDoAoLado` | os dois: o próprio a 1373 mm, na parede oeste, e o do norte com lavatório | o próprio |
| `VaoDeOutroSemAparelhoServe` | vão com 100 mm para o banheiro e 70 mm para o ambiente ao lado, sem aparelho nele | `VaoFechado`, meio (1375, 2710), distância 120, com o aviso do ambiente ao lado |
| `VaoEmAreaMarcadaNaoConta` | o vão da Tarefa 7 dentro de uma área "Sem shaft"; dentro de uma "sem tubo"; o bloco da 7b dentro de uma "Sem shaft" | canto, nos três |
| `VaoComLugarParaUmTuboDesceComEle` | vão de 160 × 160 | um tubo; `DeFora` com o pluvial |
| `NaoFicaEmFrenteAPorta` | chuveiro junto da porta | nenhuma linha na faixa de 600 mm |
| `JanelaQueAvancaUmCentimetroNaoTira` | janela 400–1010 e 400–1025 na parede norte | o mesmo lugar; o de 750 mm da mesma quina, na parede leste |
| `VidroDeBoxNaoTira` | peça `Box` na frente do canto | canto igual |
| `CantoEmCimaDeBaciaVemDepois` | bacia na quina NE | lugar na NO |
| `LoucaNaoMandaParaOOutroLado` | bacia na quina NE e lavatório na NO | lugar na NE, distância 0, com "em cima de bacia 88: confira" |
| `NaMesmaQuinaFicaAPosicaoSemLouca` | bacia em 850–1250 × 2200–2550 | lugar na NE, encostado na parede leste, distância 230, sem o aviso |
| `LoucaRaspadaNaoConta` | lavatório em 1100–1500 × 2100–2480, em que o shaft da parede norte entra 50 mm; até 2500, em que entra 70 | na parede norte, distância 0; na leste, distância 230. Nenhum com aviso |
| `ServicoMedeDoTanque` | tanque em 1050–1450 × 1900–2400 e lavadora em 250–850 × 1850–2350, shaft de 450 mm; só a lavadora | lugar na NE; na NO |
| `ChuveiroNaAlturaDoPisoEntra` | o chuveiro com z de −66 a 65 | "Chuveiro 1", no mesmo lugar |
| `BancadaSoAvisa` | bancada na quina NE | lugar na NE, com o aviso |
| `ParedeEscondeOCanto` | meia parede de piso a teto entre o chuveiro e a quina NE | outro canto |
| `PontoDentroDaParedeAchaOsCantosDela` | corpo com o meio do lado 30 mm dentro da parede | o mesmo lugar de `ChuveiroRecebeOCantoMaisPerto` |
| `EmpateDaOCantoDaEsquerda` | chuveiro no eixo do banheiro | o da esquerda de quem olha para a parede |
| `TanqueELavadoraLongeSaoDois` | tanque e lavadora a 1500 mm um do outro; a 1501 mm | "Serviço 1"; "Serviço 1" e "Serviço 2" |
| `RepetidoContaUmaVez` | dois chuveiros a 299 e a 300 mm | um; dois |
| `ShaftEncurtaAteCaber` | parede livre de 620 mm; de 380; de 440, com três esgotos e um pluvial | 600; sem canto ali, nos dois |
| `ShaftCresceParaQuatroTubos` | pia com três esgotos e um pluvial; com uma bacia no Primeiro | 460 × 120; 570 × 120 |
| `DigitadoJustoDeixaAVentilacaoDeFora` | 240 × 120, bacia no Primeiro | esgoto e pluvial em `Tubos`; `DeFora` com a ventilação |
| `TamanhoDigitadoPequenoERecusado` | 200 × 120 | o texto acima |
| `AparelhoEmAmbienteAbertoUsaOVao` | banheiro sem a parede sul e sem a porta, com o vão da Tarefa 7 | `VaoFechado`, sem o aviso do ambiente ao lado: o vão não tem dono |
| `NomeDoLugarNosTextos` | primeira linha, segunda linha, Meu ponto e local da análise de hoje, montados pelos construtores | "Chuveiro 4"; "outro canto de Chuveiro 4"; "Meu ponto 1"; o texto de hoje |
| `GiradoDaOMesmo` | todos, a 30° e 90°, comparados pela posição girada de volta | os mesmos lugares, tetos, motivos e medidas, a 1 mm |
| `OrdemDaLeituraNaoMuda` | elementos, peças e cliques embaralhados | tudo igual |

- [ ] **Step 2:** rodar o filtro. Esperado: falha de compilação.
- [ ] **Step 3:** implementar. A leitura e a junção dos aparelhos ficam em `AparelhosDoPavimento`, `internal`.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte, API, arquitetura e commit `feat(shafts): o vão e o canto de cada aparelho do tipo`.

### Task 8b: Segunda linha, avisos, pendências e resumo

**Files:** Modify `LugaresDoAparelho.cs`, `AnalisePorAparelho.cs`, `ResultadoDaAnalise.cs`, `PendenciasDaAnalise.cs`; Test `SegundaLinhaDoTipoTests.cs`, `AnalisePorAparelhoTests.cs`.

**Interfaces**
- Consumes: Tarefa 8a.
- Produces: `ResultadoDaAnalise`, último parâmetro `string resumo = null`, com getter `Resumo`, mantido por `ComInseridos`. `LugarNoTipo.SegundaLinha` passa a valer.

**Regras**
- **Linhas de um aparelho:**
  1. com vão, o vão; se ele não desce, o primeiro canto que desce vem embaixo, como segunda linha;
  2. sem vão, o primeiro canto que desce; se havia um mais perto que não desce, ele vem embaixo, como segunda linha;
  3. depois, uma segunda linha a mais: no serviço sem vão, o segundo canto da ordem; nos outros, e no vão, o melhor canto a até 1000 mm que desce mais que a primeira linha, ou o mesmo sem nenhum aviso quando ela tem; ser do ambiente ao lado conta como aviso. Quando o item 1 já pôs um canto embaixo do vão, ele também tem de descer mais que esse canto;
  4. se nenhum canto desce, só o mais perto dos cantos.
  O aparelho sem nenhuma linha que desce conta em "Sem lugar".
- **Resumo:** "Lidos: 8 chuveiros, 4 pias. Clicados: 1 lavabo. Sem lugar: 0." Serviço: "2 áreas de serviço". Sem lidos, "Lidos: nenhum."
- **Avisos do resultado:** por aparelho sem lugar, "Chuveiro 3: nenhum vão a até 2 m nem canto livre a até 3 m." ou "Chuveiro 3: nenhum canto desce. O mais perto: viga 7."; sem aparelho, "Nenhum chuveiro, pia, tanque nem lavadora foi lido neste pavimento. Escolha o tipo em Aparelhos e use Clicar aparelho."; os de solo e ventilação da Tarefa 4; sem nenhuma "sem tubo", "Nenhuma área sem tubo foi marcada: um lugar pode descer por dentro de elevador, antecâmara ou duto. Marque-os em Sem shaft e sem tubo."
- **Pendências:** as de laje do teto, laje do piso, laje suposta, viga do piso e arquitetura do analisado, com os textos de hoje; a de arquitetura fala só dos locais: "os locais não foram conferidos contra eles". As de forro sem laje e de viga do teto são de rota e não entram. `PendenciasDaAnalise.De` fica como está, e `DoTipo(PavimentoLido analisado)` devolve essas cinco.
- **Alturas:** o resultado leva `AlturasDoAnalisado`, medidas com as alturas do pedido, porque a inserção precisa delas.

- [ ] **Step 1: testes que falham**

A torre é a da Tarefa 8a.

| Teste | Situação | Esperado |
|---|---|---|
| `VaoTomadoPorVigaMostraOCantoEmbaixo` | viga do piso do Tipo 3 sobre o vão inteiro | vão com "não desce"; uma segunda linha só, o canto |
| `CantoTomadoPorVigaVemEmbaixo` | viga do piso sobre a quina NE inteira, nas duas paredes | lugar na quina NO; segunda linha na NE, "não desce" |
| `NenhumCantoDesceContaSemLugar` | vigas em toda quina | uma linha, "Sem lugar: 1" e o aviso com a viga |
| `OutroCantoQueDesceMaisApareceEmbaixo` | porta no Térreo na frente da quina NE; quina NO a 1000 e a 1001 mm | segunda linha; só uma |
| `OutroCantoSemOAvisoApareceEmbaixo` | parede embaixo entrando 40 mm na NE | segunda linha na NO |
| `CantoProprioEmbaixoDoVaoDoAmbienteAoLado` | `VaoDoAmbienteAoLadoServe` | segunda linha na quina NE, distância 0 |
| `ServicoSemVaoMostraDoisCantos` | tanque e lavadora a 1500 mm um do outro | "Serviço 1", dois cantos |
| `ClicadoVale` | lavabo e pia clicados num modelo sem peças | "Lavabo 1", "Pia 1", "Clicados: 1 pia, 1 lavabo." |
| `SemAparelhoAListaFicaVazia` | nenhum | vazia, com o aviso |
| `AparelhoSemVaoNemCantoGanhaAviso` | chuveiro no meio de um salão, a 3,5 m de toda quina; caminho sem aparelho; nenhuma área sem tubo | os três textos de aviso, e "Sem lugar: 1" |
| `InseridoNaoPerdeOLugar` | `ComInseridos` num resultado do tipo | o mesmo `Lugar`, a mesma descida e o mesmo resumo |
| `ResumoContaOsLidos` | a torre da 8a | "Lidos: 1 chuveiro. Clicados: nenhum. Sem lugar: 0." |
| `PendenciasDoTipo` | cada uma das cinco, e a de forro sem laje | os textos de hoje, com o da arquitetura só dos locais; a de forro não sai |
| `GiradoDaOMesmo`, `OrdemDaLeituraNaoMuda` | os de cima | como na Tarefa 8a |

- [ ] **Step 2:** rodar o filtro. Esperado: falha.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar o filtro. Esperado: tudo passa.
- [ ] **Step 5:** suíte, API, arquitetura e commit `feat(shafts): segunda linha, avisos e resumo do tipo`.

### Task 9: A lista do tipo e a inserção sem rota

**Files:** Modify `AnalisePorAparelho.cs`, `AnaliseDeShafts.cs` (o texto da laje do teto vira `internal`), `ShaftAInserir.cs`, `TextoDeShafts.cs`, `Revit/Shafts/{InsercaoDeShafts,InsercaoPelaJanela,SessaoShafts}.cs`, `tests/nativo/shafts/Insercao.cs`; Test `ListaDoTipoTests.cs` (as linhas da lista), `ShaftAInserirTests.cs` e `InsercaoDeShaftsTests.cs` (de `LugarSemRotaPodeSerInserido` em diante), `SondaDeShaftsTests.cs`.

**Interfaces**
- Consumes: Tarefas 4, 8a e 8b.
- Produces:

```csharp
// ShaftAInserir.Preparar aceita o local sem rota quando ele tem Lugar.
// TextoDeShafts
public static string DasPrumadas(DescidaReta descida);                   // "Esgoto, DN 100; Ventilação, DN 100; Pluvial, DN 100"
// InsercaoDeShafts
internal static IReadOnlyList<ElementId> Inserir(Document doc, Level nivel, ElementId fase, IReadOnlyList<LocalAnalisado> locais,
    IReadOnlyList<PrumadaDeEntrada> prumadas, ResultadoDaAnalise resultado);   // prumadas vazias no tipo: valem os tubos da linha
// InsercaoPelaJanela.Analise: Prumadas no lugar de Pedido. A sonda chama Inserir por reflexão: compilar não prova que ela acompanhou.
```

**Regras**
- **Ordem:** chuveiros, pias, serviços, lavabos e Meu ponto; em cada um, o número; as segundas linhas logo abaixo da primeira. Sem limite de linhas.
- **Mesmo lugar:** o mesmo vão, ou primeiras linhas com retângulos que se sobrepõem. Percorrendo na ordem, o aparelho entra na primeira linha com que divide o lugar. O nome junta todos: "Pia 2 e Serviço 1", "Pia 1, Pia 2 e Serviço 1". O retângulo e a distância são os do primeiro. Quando um é do ambiente dono e outro é do ao lado, o aviso é o do vão dividido. A descida é refeita com `tubosDeEsgoto` para cada rede diferente: no canto, os do primeiro aparelho e o pluvial, obrigatórios, e, `soSeCouber`, os das outras redes e a ventilação; no vão, um de cada rede, os outros, a ventilação e o pluvial, todos `soSeCouber` menos o primeiro. As segundas linhas continuam; as que não são do primeiro se chamam "outro canto de Serviço 1", e a que se sobrepõe à linha dividida sai.
- **Recolhido:** pia e serviço lidos, sem vão, a menos de 2500 mm da primeira linha de um chuveiro, ganham `PertoDe`, nas duas linhas, e vão para o fim. O mais perto dá o nome. A linha dividida é recolhida quando todos os aparelhos dela o seriam, com o nome do mais perto do primeiro. A pia e o serviço lidos que não têm linha que desce, a menos de 2500 mm da primeira linha de um chuveiro, não contam em "Sem lugar", e o aviso deles termina com o shaft que os atende: "Pia 1: nenhum vão a até 2 m nem canto livre a até 3 m. O lugar de Chuveiro 1 fica a 1,43 m."
- **Meu ponto:** "Meu ponto 1", na ordem do clique, por `DoUsuario`, com o tamanho digitado ou 750 × 120 e a verificação do tipo. Os tubos são os do chuveiro. O que não passa fica na lista com o motivo de hoje.
- **Já inserido:** o lugar que se sobrepõe a um shaft Sugerido ou Aprovado recebe o código dele em `JaInserido`; com vários, o de maior área em comum. Não muda a escolha do lugar. O Descartado não conta.
- **Inserir:** dois marcados com `Lugar` que se sobrepõem recusam tudo: "Pia 2 e Chuveiro 1 ficam no mesmo lugar. Desmarque um dos dois." `Preparar` aceita `ComprimentoMm` nulo quando há `Lugar`. Sem rota, Comprimento da rota, Vigas no caminho e Sobra de queda ficam em zero, em `Medidas` também. Observações começa por "Sem rota: lugar de Chuveiro 4. Reto até o teto: Intermediário (janela 1234 na frente).", com as linhas de hoje depois; na segunda linha, "Sem rota: outro canto de Chuveiro 4."; em Meu ponto, "Sem rota: Meu ponto 1." Sem laje lida no teto e sem altura informada, a recusa é a da análise de hoje: "Nenhuma laje foi lida no teto do pavimento analisado. Informe a altura do piso acabado até a laje."

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `OrdemDaLista` | dois de cada tipo, com segundas linhas e um Meu ponto; 25 chuveiros | a ordem acima; 25 linhas ou mais |
| `PiaEServicoNoMesmoVaoDividemALinha` | vão com dois donos | "Pia 1 e Serviço 1"; gordura, serviço e pluvial |
| `DonoEAoLadoDividemALinha` | o vão de `VaoDoAmbienteAoLadoServe`, com um chuveiro na sala ao norte | "Chuveiro 1 e Chuveiro 2", com "vão dividido com o ambiente ao lado: confira" |
| `CantosSobrepostosDividemALinha` | pia a 300 mm do tanque | uma linha, com o retângulo da pia; "outro canto de Serviço 1" |
| `MesmaRedeNaoRepeteOTubo` | duas pias no mesmo canto | um tubo de gordura |
| `PiaPertoDoBanheiroFicaRecolhida` | 2499 e 2500 mm do lugar do chuveiro | `PertoDe` "Chuveiro 1", no fim; nulo |
| `LinhaDivididaPertoDoBanheiroFicaRecolhida` | pia e tanque no mesmo canto, a 2 m do lugar do chuveiro; o tanque clicado | recolhida; na lista |
| `PiaComVaoProprioNaoERecolhida` | vão no ambiente dela | nulo |
| `ClicadaNaoERecolhida` | pia clicada | nulo |
| `PiaSemLugarPertoDoBanheiroDizQualShaft` | pia no meio de um salão, a 2499 e a 2500 mm do lugar do chuveiro; a mesma, clicada | "Sem lugar: 0" e o aviso com "O lugar de Chuveiro 1 fica a 2,50 m."; "Sem lugar: 1" e o aviso sem isso, nos outros dois |
| `MeuPontoTemADescida` | clique solto e clique junto da parede | "Meu ponto 1" e "Meu ponto 2", com descida |
| `JaInseridoPorSobreposicao` | Sugerido com meia sobreposição; Aprovado; Descartado | código; código; nulo. As linhas são as mesmas |
| `RepetirAAnaliseDaAMesmaLista` | os lugares inseridos voltam como existentes | os mesmos retângulos |
| `LugarSemRotaPodeSerInserido` | uma linha do tipo | `Preparar` aceita; medidas em zero |
| `MarcadosQueSeSobrepoemSaoRecusados` | duas linhas | o texto acima |
| `ObservacoesDoTipo` | linha que para | o texto acima, com a peça sem a fonte |
| `SemLajeNoTetoPedeAAltura` | teto não lido | a recusa de hoje, e nada inserido |

- [ ] **Step 2:** rodar o filtro. Esperado: falha.
- [ ] **Step 3:** implementar. `AnalisePorAparelho` coordena; a junção das linhas fica em `LinhasDoTipo.cs`.
- [ ] **Step 4:** Core e add-in. Esperado: tudo passa.
- [ ] **Step 5:** `SondaDeShaftsTests`, `rodar.ps1 -SomenteCompilar`, `tools/verificar.ps1` e commit `feat(shafts): lista do tipo e inserção sem rota`.

### Task 10a: A lista de lugares na janela

**Files:** Create `Janelas/{ListaDeLugares,ListaMarcavel}.cs`; Modify `Janelas/{JanelaShafts,ListaDeLocais,DetalhesDoResultado}.cs`, `Revit/Shafts/PreviaShafts.cs`; Test `JanelaShaftsTests.cs`.

**Interfaces**
- Consumes: Tarefas 6b e 8a (`LugarNoTipo`, `TextoDeShafts.DoLocal`). Os testes montam o resultado pelos construtores.
- Produces:

```csharp
internal abstract class ListaMarcavel : DockPanel       // Selecionado, TirarSelecao, Marcados, TemOQueMarcar, Quantidade, Mostrar(resultado)
internal sealed class ListaDeLocais : ListaMarcavel     // a de hoje
internal sealed class ListaDeLugares : ListaMarcavel    // aparece quando os locais do resultado têm Lugar
```

**Regras**
- **`ListaDeLugares`:** colunas de marca, Local, Distância, Reto até e Motivo. A segunda linha tem recuo. O já inserido e o que não desce não são marcáveis, e o Motivo do primeiro é "já inserido: SH-04". "não conferido" entra depois do valor, como hoje. Sem "Ordenar por". A caixa "Mostrar 3 perto de shaft de banheiro", que conta aparelhos, e não linhas, só existe quando há recolhidos, começa desmarcada e, marcada, mostra as linhas no fim, com "perto de Chuveiro 1" na dica. Esconder desmarca.
- **Detalhes** da linha: os avisos do lugar e `TextoDaDescida.Detalhes`.
- **Prévia:** a da Tarefa 6b, com o ponto do aparelho em cruz.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `TabelaDoTipo` | três linhas, com segunda linha e já inserido | textos das cinco colunas, marca e dica |
| `RecolhidosAtrasDaCaixa` | dois aparelhos recolhidos, um deles com duas linhas | "Mostrar 2 perto de shaft de banheiro"; marcar mostra as três, e desmarcar as esconde |
| `EsconderDesmarca` | marcar um recolhido e esconder | `Marcados` sem ele |
| `TrocarDeModoTrocaATabela` | resultado do tipo e, depois, o de hoje | uma tabela de cada vez; seleção vazia |
| Os de hoje | Tab, leitor de tela, menor tela | passam com as duas listas; com 40 lugares, a lista rola e os botões continuam à vista |

- [ ] **Step 2:** rodar os testes do add-in. Esperado: falha.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** add-in e Loader. Esperado: tudo passa. `RetrataAJanela` com um resultado do tipo, imagem aberta e conferida na menor tela e em 1920 × 1080.
- [ ] **Step 5:** arquitetura e commit `feat(shafts): lista de lugares por aparelho na janela`.

### Task 10b: O modo por aparelho

**Files:** Create `Janelas/GrupoDeAparelhos.cs`; Modify `Janelas/{JanelaShafts,AjustesDaJanela,EscolhasDoUsuario,BarraDaAnalise}.cs`, `Revit/Shafts/{SessaoShafts,PedidoDaSessao,EscolhaNaVista,CalculoDeShafts}.cs`; Test `JanelaShaftsTests.cs`, `CalculoDeShaftsTests.cs`.

**Interfaces**
- Consumes: Tarefas 6a, 8b e 10a.
- Produces:

```csharp
internal enum AcaoDaJanelaShafts { /* as de hoje, */ ClicarAparelho, LimparAparelhos }
// EscolhasDoUsuario: TipoDoAparelho, TubosDeEsgoto, TubosDePluvial, LarguraDigitadaMm, ProfundidadeDigitadaMm
// EscolhaNaVista
internal IReadOnlyList<(TipoDeAparelho Tipo, Ponto Ponto)> Aparelhos(ElementId nivel);   // só os clicados nesse nível
// CalculoDeShafts
internal bool Iniciar(Func<IProgress<double>, CancellationToken, ResultadoDaAnalise> conta, Action<ResultadoDaAnalise> guardar);
```

**Regras**
- **Modo:** nenhuma prumada escolhida e saída informada. Sem nenhuma das duas, não analisa: "Escolha as prumadas ou, para achar um lugar por aparelho, informe onde o esgoto sai." No modo por aparelho, altura vazia não impede analisar.
- **Grupo "Aparelhos"**, logo depois de "Esgoto sai em", visível só nesse modo: combo do tipo, "Clicar aparelho", "Limpar", o resumo do último resultado ou, antes dele, a contagem de clicados, e "Tubos por shaft", com Esgoto (1 a 4, começa em 1) e Pluvial (0 a 4, começa em 1).
- **Clicar aparelho** pede pontos até Esc, na planta do nível analisado, e guarda tipo, ponto e nível.
- O cálculo roda fora da thread da janela, com progresso e Cancelar, como hoje.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `OsQuatroModos` | com e sem prumada, com e sem saída | análise por aparelho; de hoje; de hoje com descida; o texto |
| `GrupoSoApareceNoModo` | escolher prumada com a saída informada | o grupo some e volta |
| `AlturaVaziaNaoImpedeOTipo` | teto não lido | Analisar aceso no tipo, apagado na análise de hoje |
| `ClicadoDeOutroNivelNaoConta` | dois níveis | só os do analisado |
| `TubosPorShaftVaoNoPedido` | 2 e 0 | os números nas escolhas; 0 em Esgoto não existe |
| `CalculoRecebeAConta` | a de hoje e a por aparelho | progresso, cancelamento e recusa como hoje |
| Os de hoje | Tab, leitor de tela, menor tela | passam nos dois modos |

- [ ] **Step 2:** rodar os testes do add-in. Esperado: falha.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** add-in e Loader. Esperado: tudo passa. `RetrataAJanela` no modo por aparelho, imagem aberta e conferida na menor tela e em 1920 × 1080.
- [ ] **Step 5:** arquitetura e commit `feat(shafts): um lugar por aparelho na janela`.

### Task 11: Estudo de referência e desempenho

**Files:** Create `LugarNoTipoDeReferenciaTests.cs`, `DesempenhoDoTipoTests.cs`; Modify as classes do Core que a medida apontar; fora do git, `.local/shafts/tipo-*.json` e o `LEIA-ME.md` de lá.

**Interfaces** — Consumes: `AnalisePorAparelho.Executar`. Produces: o esquema do arquivo do estudo, no `LEIA-ME.md` da pasta.

O estudo é privado e pulado sem a pasta, como `EstudoDeReferenciaTests`. O arquivo traz níveis, elementos, vagas, áreas marcadas, chuveiros clicados, saída, tamanho e o esperado por chuveiro. As lajes entram como `LajeSuposta`, porque o projeto não tem estrutura. Quem coordena entrega os dois arquivos prontos, o segundo já sem os fechamentos, com o esquema escrito no `LEIA-ME.md` de lá. O leitor falha com o nome do campo que falta, e o relatório diz quantos casos rodaram: teste pulado não prova nada.

- [ ] **Step 1: testes**

| Teste | Situação | Esperado |
|---|---|---|
| `OitoBanheirosComOsShaftsDaArquitetura` | 750 × 120, um esgoto e um pluvial | 3 chegam à saída, 3 param no teto do térreo, 2 no do intermediário; cada um no lugar e com o motivo do arquivo; resultado não conferido |
| `OitoBanheirosSemOsShaftsDaArquitetura` | os fechamentos retirados | canto mais perto: 4, 2 e 2; melhor das duas linhas: 4, 4 e 0 |
| `PlantaDeSetentaAparelhos` | torre de 15 pavimentos de 30 × 30 m, 70 aparelhos em 35 banheiros e cozinhas, estrutura e portas em todos | até 10 s |
| `AnaliseDeHojeComQuinzePavimentos` | 12 prumadas, 6 vigas, saída 15 pavimentos abaixo | até 10 s |
| `CancelarValeEmCadaEtapa` | cancelar em 0, 25, 50 e 75% do progresso | `OperationCanceledException` em até 1 s |

- [ ] **Step 2:** rodar. Linha do estudo que difere do esperado é achado, e não ajuste de teste: conferir à mão e levar a quem coordena.
- [ ] **Step 3:** se o tempo não fechar, medir por etapa e corrigir a que pesa, sem mudar resultado: os testes das Tarefas 2 a 9 continuam iguais.
- [ ] **Step 4:** rodar o filtro três vezes, com a máquina livre, e anotar os tempos no relatório.
- [ ] **Step 5:** suíte e commit `test(shafts): estudo do tipo e desempenho`.

---

## Entrega 4 — da prumada que parou à transição

### Task 12a: Os tubos da transição e a ordem nova

**Files:** Create `TubosDaTransicao.cs`; Modify `AnaliseDeShafts.cs` (`Ordenar`); Test `TubosDaTransicaoTests.cs`, `AnaliseDeShaftsTests.cs`.

**Interfaces**
- Consumes: `LocalAnalisado.Descida` (T4).
- Produces:

```csharp
public sealed class TubosDaTransicao
{
    public static string MotivoParaNaoLevar(LocalAnalisado local);        // nulo quando dá para levar
    public static TubosDaTransicao De(LocalAnalisado local);
    public IReadOnlyList<TuboDaDescida> Tubos { get; }                    // com a ventilação só quando ela acompanha o pavimento da parada
    // índices em Descida.Caminho.Pavimentos: −1 é o analisado de antes, Count é o pavimento da saída, e Abaixo nulo é Nenhum
    public (int Analisado, int Acima, int? Abaixo) Niveis { get; }
}
```

**Regras**
- **Motivos do botão apagado:** nada selecionado (`local` nulo), "Selecione na lista uma linha que parou num pavimento."; chega, "Este lugar chega reto à saída: não há transição."; "Este lugar não desce da laje do pavimento."; "A descida deste lugar não foi conferida."; sem descida, "Informe onde o esgoto sai e analise de novo."
- **Níveis:** analisado, o pavimento em que parou; de cima, o anterior do caminho ou, no primeiro, o analisado de antes; de baixo, o seguinte ou, no último do caminho, o pavimento da saída, quando ela é um teto, e Nenhum no solo.
- **Ordem** (`Ordenar`), logo depois de `SobraMm < 0`: quem tem descida e não chega ao fim vem depois. Sem descida, nada muda. Só na análise de hoje.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `LevaOsTubosComRedeEDiametro` | linha dividida que para no Térreo | gordura, serviço e pluvial, 101,6 mm, nas posições da descida |
| `VentilacaoVaiSeAindaHaAparelho` | bacia no pavimento da parada; só acima dele | com; sem |
| `SoQuemParaPodeLevar` | as quatro situações, sem descida e nada selecionado | nulo só em `Para`; os textos acima |
| `NiveisDaTransicao` | para no primeiro, no do meio e no último do caminho; saída em teto e no solo | os três índices de cada caso |
| `QuemChegaVemAntes` | dois que cabem no forro, o mais curto para embaixo | o que chega primeiro |
| `NaoConferidaVemDepoisDeQuemChega` | uma não conferida mais curta e uma que chega; duas não conferidas | a que chega primeiro; a ordem de hoje |
| `ForroContinuaVindoAntesDaDescida` | um pede rebaixo e chega; outro cabe e para | o que cabe primeiro |
| `OrdemDeHojeSemDescida` | os testes de ordem de hoje | iguais |

- [ ] **Step 2:** rodar o filtro. Esperado: falha.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** Core. Esperado: tudo passa.
- [ ] **Step 5:** suíte, API, arquitetura e commit `feat(shafts): tubos da transição e quem chega reto vem antes`.

### Task 12b: Levar para a transição

**Files:** Create `Revit/Shafts/TransicaoDoShaft.cs`; Modify `Janelas/{JanelaShafts,NiveisEFontes,AjustesDaJanela}.cs`, `Revit/Shafts/{SessaoShafts,EscolhaNaVista,PedidoDaSessao}.cs`; Test `TubosDaTransicaoTests.cs`, `JanelaShaftsTests.cs`.

**Interfaces**
- Consumes: `TubosDaTransicao` (T12a), `EscolhaNaVista`, `NiveisEFontes`, `AnalisePorAparelho` (T8b).
- Produces:

```csharp
internal enum AcaoDaJanelaShafts { /* as anteriores, */ LevarParaATransicao }
// EscolhaNaVista: o ponto guarda também o diâmetro externo
internal void TrocarPorPontos(IReadOnlyList<TuboDaDescida> tubos);        // apaga tubos, pontos e Meu ponto; os aparelhos clicados ficam
```

**Regras**
- **Botão:** apagado quando `MotivoParaNaoLevar` devolve texto, que vai na dica. Sem descida, o texto passa a servir a cada caso: no reprovado, "Este lugar foi reprovado: não há prumada para levar."; no viável, com a saída por informar ou com Destino, "A descida deste lugar não foi calculada. Informe onde o esgoto sai, sem Destino, e analise de novo."
- **Níveis:** a saída continua a mesma. `TransicaoDoShaft` troca cada índice `i` de `TubosDaTransicao.Niveis` por `Analise.Plantas[i + 1]` e o que passa do último por `NiveisEFontes.PavimentoDaSaida`, que não muda sem desatualizar a análise, e nunca pelo nome: dois níveis podem ter o mesmo.
- Apaga tamanho e alturas digitados, Meu ponto e Destino. Lista e prévia somem. As regiões "Sem shaft" ficam: as da planta do tipo não contam na transição, com o aviso da Tarefa 6a, e voltam a contar na volta ao tipo. A mensagem: "Abra uma planta de piso de Térreo e clique em Analisar." Com tubo em `Descida.DeFora`, fora a ventilação, que volta sozinha, ela continua: "Fora do shaft: Pluvial. Se ele desce por aqui, clique o ponto dele."
- Vale nas duas listas. Se a análise está desatualizada ou o modelo mudou, nada é trocado, e sai `AnaliseDesatualizada`.
- Prumada presa em escada ou pilar: a regra de hoje, sem código novo.

- [ ] **Step 1: testes que falham**

| Teste | Situação | Esperado |
|---|---|---|
| `LevarLimpaOQueEraDoOutroPavimento` | tamanho, alturas, Meu ponto e Destino preenchidos | vazios; saída, papéis e áreas mantidos |
| `AparelhosClicadosFicam` | levar e voltar ao nível do tipo | os mesmos clicados |
| `SemDescidaDizPorQue`, em `TubosDaTransicaoTests` | reprovado; viável sem a saída; viável com Destino | os dois textos |
| `TuboQueNaoCoubeEAvisado` | linha com o pluvial de fora; com só a ventilação de fora | a frase; sem ela |
| `LevarDepoisDeOModeloMudarPedeOutraAnalise` | `Mudou()` antes do clique; `AindaVale` falso, como no vínculo recarregado | o texto de hoje; nenhuma escolha trocada |
| `CadeiaAteASaida`, em `TubosDaTransicaoTests` | torre com porta no Primeiro e pilar no Térreo: tipo, levar, analisar, levar, analisar | três análises, e a última chega à saída |

- [ ] **Step 2:** rodar o filtro e os testes do add-in. Esperado: falha.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** Core, add-in e Loader. Esperado: tudo passa.
- [ ] **Step 5:** `tools/verificar.ps1` e commit `feat(shafts): levar a prumada para a transição`.

### Task 13: Guia, homologação e registro

**Files:** Modify `docs/ANALISAR-SHAFTS.md`, `docs/HOMOLOGACAO.md`, `README.md`, `CHANGELOG.md` (em `## [Não lançado]`), `docs/superpowers/specs/2026-12-23-analise-de-shafts-design.md` (nota no topo que aponta para a de 25/12), `tests/nativo/shafts/LEIA-ME.md`.

- [ ] **Step 1:** guia, com os quatro modos, os seis passos do Uso, o que para e o que avisa, os limites conhecidos da especificação e o que fazer em cada recusa. Todo texto de tela citado é conferido no código.
- [ ] **Step 2:** roteiro do Revit no do Analisar Shafts, em `docs/HOMOLOGACAO.md`, cenários S41 em diante, em cópia descartável: a mesma análise de hoje antes e depois da leitura numa passada; leitura de 15 pavimentos com e sem as peças, com o tempo do log; Cancelar no meio; categoria e nome em que chuveiro, pia e box chegam no vínculo; nome do tipo nas arquiteturas que não vêm do Revit; parede exportada em camadas, que tem de chegar como um elemento só e virar uma parede da espessura inteira, com a porta aberta; o painel a até 1 m; "Recarregar mais recente"; área desenhada na planta de baixo; prévia em três pavimentos; inserir do tipo; levar duas vezes; Ctrl+Z.
- [ ] **Step 3:** `CHANGELOG`, com as quatro coisas que mudam na análise de hoje, README e contagens da API.
- [ ] **Step 4:** `tools/verificar.ps1`. Esperado: tudo passa. Busca nos arquivos do ramo por nome de cliente, de projeto, de escritório, de fabricante e por caminho de perfil: nada, fora `jacuzzi` e `whirlpool` na tabela de nomes.
- [ ] **Step 5:** commit `docs(shafts): lugar no tipo e prumada reta`.

## Fora deste plano

O que a especificação põe em "Fica para depois"; a família `.rfa` e o ícone; rodar qualquer coisa no Revit; empacotar, instalar e publicar.
