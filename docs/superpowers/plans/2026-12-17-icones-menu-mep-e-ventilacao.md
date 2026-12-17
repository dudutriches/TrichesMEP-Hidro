# Peso igual no menu MEP e ícone da Ventilação: plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** dar o mesmo peso visual aos itens do menu Ferramentas MEP, abrir esse menu em 3 colunas e dar um ícone próprio ao botão Ventilação.

**Architecture:**
- Os ícones da faixa saem de artes em `src/TrichesMEP.Hidro/Icons/originais/`, e `tools/preparar-icones.ps1` gera os tamanhos de 16, 32 e 128 px.
- O peso igual é uma tabela de fatores aplicada só ao tamanho de 128 px.
- As 3 colunas mudam o Loader: o painel `ColunasMenuMep` passa a receber uma lista de quebras, e o `OrganizarMenu` de `ImagensFaixa.cs` escolhe 3, 2 ou 1 coluna.
- O ícone novo sai do traçador 3D que já desenha o Conectar Prumada. O script é renomeado e passa a desenhar uma de duas cenas.

**Tech Stack:**
- PowerShell 5.1 com C# embutido (`Add-Type`) e System.Drawing.
- Testes xUnit do Loader (net48, WPF).

**Spec:** [docs/superpowers/specs/2026-12-17-icones-menu-mep-e-ventilacao-design.md](../specs/2026-12-17-icones-menu-mep-e-ventilacao-design.md)

## Global Constraints

- **Fator de cada ícone:** min(1, √(600 / área de tinta)).
  - A área é medida com alfa acima de 40, em DIP², num quadro de 44 DIP; nos cotovelos verticais, de 57,2 DIP.
  - Fatores de 0,99 ou mais ficam em 1.
- **Fatores:**

  | Ícones | Fator |
  |---|---|
  | girar-45, girar-90, girar-180 | 0,830 |
  | girar-livre | 0,855 |
  | apagar-sistema | 0,809 |
  | extensao | 0,851 |
  | cotovelo-cima, cotovelo-baixo | 0,889 |
  | cotovelo-esquerda | 0,893 |
  | cotovelo-direita | 0,888 |
  | alinhar-3-d | 0,950 |
  | desconectar-tudo | 0,957 |
  | te, te-declividade | 0,978 |

- **O que muda:**
  - Só a arte de 128 px dos itens do menu Ferramentas MEP. Os PNGs de 16 e 32 px ficam como estão.
  - No código C# do Loader, mudam só `ColunasMenuMep.cs` e o `OrganizarMenu` de `ImagensFaixa.cs`. Em `faixa-padrao.json` muda só o ícone do botão Ventilação.
- **3 colunas:**
  - As colunas guardam grupos inteiros, na ordem do menu, e vale a divisão que deixa a coluna mais alta com a menor altura. Hoje isso dá Conectar | Ramal | Conexões e Sistema.
  - Elas exigem 3 × a largura da lista + 2 × 8 DIP de largura útil. Sem isso, o menu usa as 2 colunas da regra atual; sem espaço nem para 2, usa 1 coluna.
- **Ícone `ventilacao`:**
  - Terminal de ventilação com corpo cilíndrico, 4 aletas em disco com folga entre elas e chapéu cônico. Se 4 ficarem ilegíveis a 52 DIP, usar 3 e avisar o usuário.
  - PVC azul do Tê (as rampas `Azul` e `Cinza` do script), sobre um tubo cinza curto, com ondas verdes de ar saindo entre as aletas.
  - Só o botão Ventilação muda; o item Ventilar Ramal continua com `ventilar-ramal`.
- **Traçador:**
  - O script vira `tools/desenhar-icones-3d.ps1 -Icone conectar-prumada|ventilacao`.
  - A arte do Conectar Prumada tem de sair pixel a pixel igual à atual.
- **Fluxo:**
  - Commits terminam com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
  - Nada de push, PR, pacote ou instalação sem pedido do usuário.
  - Textos persistidos em português, em prosa normal.
  - SDK: `$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe`.
- **Limites para subagentes:** não descompilar nem ler IL de plugins de terceiros. Casos de cliente e nomes de projetos de cliente ficam fora do git.

## Review Focus

1. **Cotovelos verticais.** Encolhidos pelo mesmo fator, a boca de Cotovelo para Cima e de Cotovelo para Baixo continua no mesmo ponto, e as saídas continuam acima e abaixo. Os testes `CotoveloMantemEntradaFixaEGiraSomenteASaida` e `CotoveloOcupaUmaLinhaNormal...` cobrem isso e têm de passar sem mudar os limites.
2. **Arquivos regenerados.** O preparo regenera todos os ícones ampliados. Fora os 128 px da tabela e os arquivos `ventilacao_*`, nenhum PNG pode mudar: conferir com `git status`.
3. **Conectar Prumada depois da renomeação.** A arte tem de sair igual à atual. Comparar os pixels antes de desenhar a cena nova.
4. **Ventilação a 52 DIP e a 16 px.** As aletas têm de ler como anéis separados na faixa, e o ícone pequeno tem de ser reconhecível. Conferir numa prancha, ao lado dos ícones de Ferramentas MEP e Criar Junções.
5. **Menu em tela estreita.** Quando as 3 colunas não cabem, o menu volta a 2 e depois a 1, e o foco do teclado continua no item. `ConferirLarguraDoMenu` e `RestaurarUmaColuna` continuam valendo para qualquer número de colunas.

---

### Task 1: Peso igual no menu Ferramentas MEP

**Files:**
- Modify: `tools/preparar-icones.ps1`
- Regenerate: `src/TrichesMEP.Hidro/Icons/<ícone>_128.png` para os ícones da tabela
- Test: `tests/TrichesMEP.Hidro.Loader.Tests/FaixaDefTests.cs`
- Docs: `docs/ICONES.md`, `src/TrichesMEP.Hidro/Icons/README.md`, `CHANGELOG.md`

**Interfaces:**
- Consumes: `Faixa.Icone(pasta, nome, 128)` e `FaixaDef.Ler(caminho)`, já existentes.
- Produces: nada para a Task 2.

- [ ] **Step 1: Write the failing test** em `FaixaDefTests`.

```csharp
[Fact]
public void DesenhosDoMenuMepNaoPassamDaTintaDoTe()
{
    string raiz = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro");
    var menu = FaixaDef.Ler(Path.Combine(raiz, "faixa.json")).Botoes.Single(b => b.Id == "FerramentasMep");
    // As versões com % levam também a tinta do sinal: seguem o fator da peça base, medida aqui.
    foreach (var item in menu.Itens.Where(i => !i.Icone.EndsWith("-declividade")))
    {
        var arte = new FormatConvertedBitmap((BitmapSource)Faixa.Icone(Path.Combine(raiz, "Icons"), item.Icone, 128),
            PixelFormats.Bgra32, null, 0);
        var pixels = new int[128 * 128];
        arte.CopyPixels(pixels, 128 * 4, 0);
        double quadro = item.Id == "CotoveloCima" || item.Id == "CotoveloBaixo" ? 57.2 : 44;
        double area = pixels.Count(p => ((uint)p >> 24) > 40) * (quadro / 128) * (quadro / 128);
        Assert.True(area <= 640, item.Icone + ": " + area.ToString("F0") + " DIP²");
    }
}
```

O limite é de 640 DIP², ou seja, o alvo de 600 com folga para as bordas suavizadas. Antes da mudança, 12 ícones passam dele.

- [ ] **Step 2: Run the test to verify it fails.** Rode `& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests/TrichesMEP.Hidro.Loader.Tests -c Release --filter DesenhosDoMenuMepNaoPassamDaTintaDoTe`. O esperado é falhar em `girar-livre: 820 DIP²` ou outro ícone acima de 640.

- [ ] **Step 3: Apply the table in `tools/preparar-icones.ps1`.**
  - Crie a hashtable `$fatorMenuMep`, com os valores da tabela de Global Constraints e um comentário de uma linha com a regra.
  - No laço de tamanhos, faça `if ($tamanho -eq 128 -and $fatorMenuMep.ContainsKey($nome)) { $util *= $fatorMenuMep[$nome] }` depois do cálculo de `$util`.
  - O desenho continua centralizado pelo `$destino` existente.

- [ ] **Step 4: Regenerate the PNGs.** Rode `powershell -NoProfile -ExecutionPolicy Bypass -File tools\preparar-icones.ps1 -SomenteAmpliados`. Em seguida, `git status --short` deve listar só os `_128.png` dos ícones da tabela.

- [ ] **Step 5: Run the Loader tests.** Rode `& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests/TrichesMEP.Hidro.Loader.Tests -c Release`. Todos têm de passar, inclusive os dos cotovelos.

- [ ] **Step 6: Update the docs.**
  - Em `docs/ICONES.md`, crie a seção "Peso igual no menu Ferramentas MEP" no topo, com a regra, os fatores e o efeito na dica expandida.
  - Em `Icons/README.md`, acrescente um parágrafo sobre a tabela `$fatorMenuMep`.
  - No `CHANGELOG.md`, acrescente uma linha em "Alterado".

- [ ] **Step 7: Commit** os arquivos da Task 1, com mensagem em português.

### Task 2: Menu Ferramentas MEP em 3 colunas

**Files:**
- Modify: `src/TrichesMEP.Hidro.Loader/ColunasMenuMep.cs` e `src/TrichesMEP.Hidro.Loader/ImagensFaixa.cs` (`OrganizarMenu`)
- Test: `tests/TrichesMEP.Hidro.Loader.Tests/ImagensFaixaTests.cs`
- Docs: `docs/ICONES.md`, `CHANGELOG.md`

**Interfaces:**
- Produces: `ColunasMenuMep.QuebrasProperty`, do tipo `int[]` e com padrão `new int[0]`. Cada número é o índice do primeiro item de uma coluna nova. Ela substitui `InicioDaDireitaProperty`.

- [ ] **Step 1: Write the failing tests** em `ImagensFaixaTests`.
  - Em `MenuEmDuasColunasPreservaAlturasDeItensESeparadores`, troque `InicioDaDireitaProperty` e o valor `3` por `QuebrasProperty` e `new[] { 3 }`. O resto do teste fica igual.
  - Acrescente:

```csharp
[Fact]
public void MenuEmTresColunasPreservaAlturasDeItensESeparadores() => Sta(() =>
{
    var tipo = typeof(FaixaDef).Assembly.GetType("TrichesMEP.Hidro.Loader.ColunasMenuMep", true);
    var painel = (Panel)Activator.CreateInstance(tipo);
    painel.SetValue((DependencyProperty)tipo.GetField("QuebrasProperty", Interno).GetValue(null), new[] { 3, 5 });
    var linhas = new[] {
        new Border { Width = 180, Height = 48 }, new Border { Width = 196, Height = 48 }, new Border { Height = 5 },
        new Border { Width = 213, Height = 48 }, new Border { Height = 5 },
        new Border { Width = 150, Height = 48 }, new Border { Width = 170, Height = 48 }, new Border { Width = 160, Height = 48 }
    };
    foreach (var linha in linhas) painel.Children.Add(linha);
    painel.Measure(new Size(1920, 1080));
    painel.Arrange(new Rect(painel.DesiredSize));
    Assert.Equal(144, painel.ActualHeight);
    Assert.Equal(196 + 8 + 213 + 8 + 170, painel.DesiredSize.Width);
    Assert.Equal(new Point(0, 96), linhas[2].TranslatePoint(new Point(), painel));
    Assert.Equal(new Point(204, 0), linhas[3].TranslatePoint(new Point(), painel));
    Assert.Equal(new Point(425, 0), linhas[5].TranslatePoint(new Point(), painel));
    Assert.Equal(new Point(425, 96), linhas[7].TranslatePoint(new Point(), painel));
});

[Theory]
[InlineData(616.0, new[] { 3, 7 })]
[InlineData(615.0, new[] { 7 })]
public void MenuUsaTresColunasQuandoCabemEDuasQuandoNao(double largura, int[] esperadas) => Sta(() =>
{
    var lista = new ListBox { Width = 200, Height = 700, MaxWidth = 400 };
    var popup = new Popup { MaxWidth = 400 };
    foreach (int linhas in new[] { 2, 3, 3, 1 })
    {
        if (lista.Items.Count > 0) lista.Items.Add(new RibbonSeparator());
        for (int i = 0; i < linhas; i++) lista.Items.Add(new Border { Width = 180, Height = 48 });
    }
    Organizar(lista);
    var organizar = Tipo.GetMethod("OrganizarMenu", Interno);
    Assert.True((bool)organizar.Invoke(null, new object[] { lista, largura, 2000.0, popup }));
    var painel = lista.ItemsPanel.LoadContent();
    Assert.Equal(esperadas, (int[])painel.GetValue((DependencyProperty)painel.GetType().GetField("QuebrasProperty", Interno).GetValue(null)));
    double esperada = (esperadas.Length + 1) * 200 + esperadas.Length * 8;
    Assert.Equal(esperada, lista.MaxWidth);
    Assert.Equal(esperada, popup.MaxWidth);
});
```

Os grupos de 2, 3, 3 e 1 linhas reproduzem em miniatura Conectar, Ramal, Conexões e Sistema. Com 616 DIP, as 3 colunas cabem exatamente (3 × 200 + 2 × 8). Com 615, o menu cai nas 2 colunas da regra atual, que quebra depois do primeiro grupo que passa da metade da altura.

- [ ] **Step 2: Run the tests to verify they fail.** Rode `dotnet test tests/TrichesMEP.Hidro.Loader.Tests -c Release --filter "FullyQualifiedName~MenuEm|FullyQualifiedName~MenuUsaTresColunas"`. O esperado é falhar porque `QuebrasProperty` não existe.

- [ ] **Step 3: Implement `QuebrasProperty` in `ColunasMenuMep`.**
  - A coluna de cada item é a quantidade de quebras menores ou iguais ao índice dele.
  - `MeasureOverride` guarda a largura máxima de cada coluna e soma as alturas. A largura total é a soma das larguras mais `Intervalo` entre as colunas; a altura é a da coluna mais alta.
  - `ArrangeOverride` volta `y` a 0 e avança `x` com a largura da coluna anterior mais `Intervalo` a cada coluna nova.

- [ ] **Step 4: Implement the choice in `OrganizarMenu`.**
  - Mantenha o laço que mede as linhas e junta os separadores.
  - Para 3 colunas, teste cada par de separadores que deixe a última coluna com itens. Fique com o par cuja coluna mais alta é a menor, e exija `3 * lista.ActualWidth + 2 * 8 <= larguraDisponivel`.
  - Sem 3 colunas, use a regra atual de 2 colunas com `new[] { primeira.Key }`. Sem espaço nem para 2, retorne `false`.
  - Use a mesma largura em `popup.MaxWidth` e em `lista.MaxWidth`.

- [ ] **Step 5: Run the Loader tests.** Rode `dotnet test tests/TrichesMEP.Hidro.Loader.Tests -c Release`. Todos têm de passar, inclusive `MenuVoltaAUmaColunaSeOPopupForMaisEstreitoQueAFaixa`.

- [ ] **Step 6: Update the docs.**
  - Em `docs/ICONES.md`, crie a seção "Menu Ferramentas MEP em 3 colunas" no topo, com a divisão e a volta a 2 ou 1 coluna. O histórico da R87 fica como está.
  - No `CHANGELOG.md`, acrescente uma linha em "Alterado", avisando que a instalação atualiza o Loader.

- [ ] **Step 7: Commit** os arquivos da Task 2, com mensagem em português.

### Task 3: Ícone próprio do botão Ventilação

**Files:**
- Rename: `tools/desenhar-conectar-prumada.ps1` para `tools/desenhar-icones-3d.ps1`, com `git mv`
- Create: `src/TrichesMEP.Hidro/Icons/originais/ventilacao.png` e `src/TrichesMEP.Hidro/Icons/ventilacao_{16,32,128}.png`
- Modify:
  - `src/TrichesMEP.Hidro/faixa.json`
  - `src/TrichesMEP.Hidro.Loader/faixa-padrao.json`
  - `tests/TrichesMEP.Hidro.Loader.Tests/FaixaDefTests.cs`
  - `src/TrichesMEP.Hidro/Icons/originais/conectar-prumada.prompt.md`
- Docs: `docs/ICONES.md`, `src/TrichesMEP.Hidro/Icons/README.md`, `CHANGELOG.md`

**Interfaces:**
- Produces: `tools/desenhar-icones-3d.ps1 -Icone <conectar-prumada|ventilacao> [-Saida <png>]`.
  - `-Icone` usa `ValidateSet` e é obrigatório.
  - `-Saida` tem como padrão `Icons/originais/<Icone>.png`.

- [ ] **Step 1: Write the failing test.**
  - Em `FallbackMostraSomenteOsComandosHidrossanitarios`, troque o ícone esperado do botão Ventilação de `"ventilar-ramal"` para `"ventilacao"`. Os itens continuam iguais.
  - Em `VentilacaoDaVersaoTemDicas`, acrescente `Assert.Equal("ventilacao", lista.Icone);`.

- [ ] **Step 2: Run the tests to verify they fail.** Rode `dotnet test` com `--filter "FallbackMostraSomenteOsComandosHidrossanitarios|VentilacaoDaVersaoTemDicas"`. O esperado é falhar com `ventilar-ramal` no lugar de `ventilacao`.

- [ ] **Step 3: Rename the script and add the parameter.**
  - Faça o `git mv`, crie `-Icone` e mantenha a cena atual como `conectar-prumada`.
  - Separe por `-Icone` só o que é da cena: a função de distância, o centro do enquadramento, as constantes de geometria e, se preciso, a câmera.
  - A iluminação, as rampas, a marcha, a sombra e a medição continuam únicas.

- [ ] **Step 4: Verify that Conectar Prumada did not change.**
  - Rode `-Icone conectar-prumada -Saida <scratchpad>\conectar-prumada.png`.
  - Compare os pixels com `Icons/originais/conectar-prumada.png`, por SHA-256 dos bytes de `LockBits`.
  - Têm de ser iguais. Se não forem, corrija o script antes de seguir.

- [ ] **Step 5: Draw the `ventilacao` scene.** As medidas de partida vêm da foto, em raios do tubo cinza:
  - tubo cinza: R 1,0;
  - corpo azul: R 1,18 e altura 1,25;
  - 4 aletas: R de 1,30 (a de baixo) a 1,22 (a de cima), espessura 0,14 e passo 0,32;
  - núcleo escuro: R 0,85, entre as aletas;
  - chapéu: cone com R 1,26 na borda, aba de 0,10 e ápice 0,40 acima;
  - câmera: elevação de 28°, como no Conectar Prumada.

  As ondas verdes são desenhadas por cima, com System.Drawing, na cor das ondas do `originais/ventilar-ramal.png`, medida na própria arte. As proporções, as nervuras entre as aletas e o número de ondas ficam com o construtor.

- [ ] **Step 6: Generate the sizes and review the preview.**
  - Rode o script com `-Icone ventilacao` e depois `tools\preparar-icones.ps1 -SomenteAmpliados`.
  - Monte uma prancha no scratchpad com o botão a 52 DIP (104 px) ao lado de `ferramentas-mep` e `juncao-ortogonal-45`, mais os tamanhos de 32 e 16 px.
  - As aletas têm de ler separadas; se não lerem, ajuste ou passe a 3.
  - Fora os `ventilacao_*`, `git status` não pode mostrar outro PNG mudado.

- [ ] **Step 7: Point the Ventilação button to the new icon.**
  - Em `faixa.json` e em `faixa-padrao.json`, troque `"icone": "ventilar-ramal"` por `"icone": "ventilacao"` só no botão `Ventilacao`.
  - Rode os testes do Loader. Todos têm de passar, inclusive `CadaIconeDaFaixaTemOsTresTamanhos`.

- [ ] **Step 8: Update the docs.**
  - Em `docs/ICONES.md` e `Icons/README.md`, troque as referências a `desenhar-conectar-prumada.ps1` pelo script novo e descreva o ícone da Ventilação.
  - No `conectar-prumada.prompt.md`, atualize o comando.
  - No `CHANGELOG.md`, acrescente uma linha em "Adicionado".

- [ ] **Step 9: Commit** os arquivos da Task 3, com mensagem em português.

### Task 4: Verificação final e prévia para o usuário

- [ ] **Step 1: Run the full check.** Rode `powershell -NoProfile -ExecutionPolicy Bypass -File tools\verificar.ps1 -DotNet "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"`. Todas as etapas têm de passar.
- [ ] **Step 2: Send the previews.**
  - Mande ao usuário a prancha antes e depois do menu, a 44 DIP, e a prévia do botão Ventilação.
  - Copie as duas para `.local/icones-ventilacao-mep/`, que fica fora do git.
- [ ] **Step 3: Stop and wait.** Não faça push, PR, pacote nem instalação sem pedido. Lembre ao usuário que a instalação desta mudança atualiza o Loader, com `-AtualizarLoader` e o Revit fechado.
