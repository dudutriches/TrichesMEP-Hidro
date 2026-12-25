# Sonda do Analisar Shafts

**Não testado no Revit.**

Confere no Revit 2023 a leitura do pavimento (`FontesDoModelo.Ler` e `ColetorDoPavimento.Ler`) e a inserção dos locais marcados (`InsercaoDeShafts.Inserir`). Cada caso cria um projeto em memória, monta o cenário, chama o plugin por reflexão e compara o resultado com as medidas do cenário, com tolerância de 1 mm. O nível de ensaio fica em 12 m, e o de cima, em 15 m. No fim, o projeto é fechado sem salvar. Só `um-ctrl-z` usa o projeto que está na frente, criado para ele. Nenhum caso abre nem salva um arquivo do usuário.

## Casos da leitura

| Caso | O que prova |
|---|---|
| `lajes-em-dois-niveis` | O fundo de cada laje, com uma 150 mm mais baixa. Com o ponto base do projeto 1 m acima, o nível e as lajes continuam na mesma referência |
| `viga-inclinada` | O prisma do ponto mais baixo ao mais alto, com um aviso e sem pendência |
| `furo-na-laje` | O furo que continua furo no contorno lido |
| `laje-com-arco` | A borda curva lida em cordas: a flecha, a área, um ponto dentro e outro fora, a 10 mm do arco |
| `forro-parcial` | O topo do forro na metade que o tem, e o pé-direito pedido na outra |
| `parede-com-porta` | O vão com a largura e o lugar da porta, sem contar a guarnição e a folha aberta; a parede e a verga ainda lidas; e o vão de uma porta sem sólido |
| `vinculo-girado` | A viga de um vínculo girado 30° e deslocado, no lugar e na cota certos, com o nome do vínculo na referência e no progresso. O cancelamento já pedido interrompe a leitura e não muda o projeto |
| `vinculo-descarregado` | A pendência com o nome do vínculo, e a leitura que continua |
| `vaga` | Três sólidos da mesma vaga viram uma área só, 20 mm para dentro, e nenhum obstáculo |
| `parede-cortina` | O painel, a porta e a parede no lugar de um painel viram vão, nunca apoio. A parede cortina sem corpo não gera pendência |
| `vinculo-com-fase` | No vínculo, a parede demolida na fase da vista não é lida, e a de pé é. A fase vem do mapa de fases, e não do nome |
| `forro-sem-espessura` | O forro básico, de uma superfície só: um prisma, com o fundo na cota do forro |
| `parede-empilhada` | Cada parte lida uma vez, na espessura certa. O pai sem corpo não gera pendência |

Nos dez primeiros, a viga, a vaga e a porta são `DirectShape` da categoria, porque o projeto vazio não traz a família delas. O painel também, como num vínculo IFC. A laje, o forro e a parede só entram assim quando falta o tipo. A leitura trata os dois do mesmo jeito, menos num ponto: numa fonte lida como ARQ e EST, o piso e a parede feitos de `DirectShape` não dizem se são estruturais, e a leitura deixa uma pendência. Se nem assim o cenário puder ser montado, o caso sai em `naoTestados`, com o motivo, e a sonda não fica aprovada. Em `parede-cortina`, se o Revit recusar a parede no lugar do painel, o passo sai em `naoTestados`, sem impedir a aprovação, e o resto do caso vale.

Os três últimos só provam algo com o elemento de verdade. Montados, valem como os outros. Sem ele, também saem em `naoTestados`, mas não impedem a aprovação.

## Casos da inserção

| Caso | O que prova |
|---|---|
| `inserir-dois` | Duas inserções seguidas, de dois shafts cada: o lugar, a direção, a cota, a fase passada e os dez parâmetros lidos de volta, com giros de 0°, 30°, 90° e −135°, uma sobra negativa e Observações de três linhas e vazias. A segunda inserção continua a numeração, sem reusar o código do Descartado, e não carrega a família de novo. O Revit não mostra aviso |
| `falha-desfaz-tudo` | Quando o segundo local falha, não fica shaft nem família no projeto. A falha vem de uma rota infinita, que o Revit não grava, e de uma largura de 0,1 mm, pequena demais para ele desenhar. A família e os shafts que já estavam no projeto ficam. O local longe da laje é recusado pelo nome |
| `um-ctrl-z` | Um só Desfazer tira os shafts e a família, com o nome `TrichesMEP Hidro: Inserir shafts`. A fase é a passada, e não a da vista na frente |

Os três usam a família do plugin, `familias\Shaft_Sugerido_TrichesMEP.rfa`, na pasta do build, ao lado da DLL. Sem ela, saem em `naoTestados`, com o motivo, e a sonda não fica aprovada. Os casos da leitura rodam do mesmo jeito. Se ela faltar: a família é construída como diz `familias\desenvolvimento\LEIA-ME.md` e vai em `src\TrichesMEP.Hidro\familias\`, de onde o `dotnet build` a copia. Confira se ela está na pasta do build antes de pedir o primeiro envio.

Os comprimentos gravados são comparados com duas casas, sem a tolerância de 1 mm. Dois passos podem sair em `naoTestados` sem impedir a aprovação: a fase, se o projeto tiver uma só, e a largura de 0,1 mm, se o Revit a aceitar ou a recusar já na gravação.

## Compilar

Na raiz do repositório. Este passo não usa a Ponte nem precisa do Revit aberto. Precisa do Revit 2023 instalado, por causa da `RevitAPI.dll`. Se ele estiver em outra pasta, defina `$env:RevitDir` antes do `dotnet build` e passe `-PastaRevit` ao `rodar.ps1`, aqui e no envio.

```powershell
dotnet build .\src\TrichesMEP.Hidro\TrichesMEP.Hidro.csproj -c Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\nativo\shafts\rodar.ps1 -SomenteCompilar
```

## Enviar

**Cada envio precisa de autorização do usuário.** Deixe o Revit 2023 na tela inicial, com a Ponte ativa e sem documento aberto. Informe a pasta do `send.ps1`:

```powershell
$ponte = 'C:\caminho\PonteRevit'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\nativo\shafts\rodar.ps1 -Ponte $ponte
```

Este envio roda todos os casos, menos `um-ctrl-z`: o Revit só desfaz depois que a sonda termina, e o caso leva mais dois envios, na mesma sessão. Antes deles, crie um projeto só para isto, sem salvar, com uma planta na frente e nenhum outro documento aberto:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\nativo\shafts\rodar.ps1 -Ponte $ponte -Fase ctrl-z
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\nativo\shafts\rodar.ps1 -Ponte $ponte -Fase conferir-ctrl-z
```

O primeiro cria um nível, insere dois shafts e pede o Desfazer. Aprovado, ele só diz que o pedido foi feito: quem prova o caso é o segundo. Não mexa no projeto entre os dois e, no fim, feche-o sem salvar. O segundo envio só vale uma vez. Se um dos dois sair reprovado ou não testado, feche o projeto sem salvar, crie outro e repita os dois. A exceção é o segundo envio com outro projeto na frente: traga o do primeiro para a frente e envie de novo.

Na mesma sessão do Revit, o .NET reaproveita o Core de um envio anterior que tenha a mesma versão. Se ele for de outra compilação, a sonda recusa antes do primeiro caso. Reinicie o Revit ou compile com outra versão, em outra pasta, e passe `-PastaBuild`:

```powershell
dotnet build .\src\TrichesMEP.Hidro\TrichesMEP.Hidro.csproj -c Release -p:AssemblyVersion=9.0.0.1 -o <pasta>
```

## Recibo

O `result` do recibo traz `aprovado`, `fase`, `falhas`, `naoTestados` e `casos`. Cada caso mostra as peças do cenário, com a caixa que o Revit dá a cada uma, tudo o que a leitura devolveu e, medida por medida, o esperado e o lido. Os da inserção mostram o texto de cada recusa e, em `avisosDoRevit`, os avisos que a sonda tirou da frente para o Revit não parar numa janela. Se a caixa do cenário já estiver errada, o defeito é da sonda, e não da leitura. Na inserção, a caixa é a que o Revit dá ao shaft, e pode incluir o que não é o sólido. Se só ela sair maior, com os parâmetros, a origem e o giro certos, o defeito é da família ou da sonda, e não da inserção.

## O que fica em disco

- Em `.local\ensaios-revit\shafts\<id>`, fora do git, ficam a DLL e o `recibo.json` de cada rodada.
- Na pasta da Ponte, `hidro-shafts-<id>` recebe a cópia da DLL, o `fase.txt`, a pasta `familias` com a `.rfa` do build e os `vinculo-*.rvt` que os casos de vínculo salvam. Com o recibo confirmado, aprovado ou não, o script apaga só esses arquivos e as duas pastas, se ficarem vazias.
- Sem a confirmação, nada é apagado. Se o prazo de 15 minutos vencer, o pedido ainda pode estar rodando: consulte-o com `& "$ponte\send.ps1" -Status <id-do-pedido> -AsJson` antes de repetir ou de apagar a pasta.
