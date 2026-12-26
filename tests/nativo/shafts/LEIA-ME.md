# Sonda do Analisar Shafts

**Não testado no Revit.**

A sonda usa as prumadas da análise na chamada de inserção. Na análise por aparelho, a lista de entrada é vazia e as redes vêm da descida de cada lugar. A compilação da sonda e os testes de contrato cobrem a assinatura dessa chamada. Para conferir a interação com a janela, a troca de planta, os parâmetros gravados e o Ctrl+Z, siga os [casos S41 a S53](../../../docs/HOMOLOGACAO.md#pavimento-tipo-e-transições) em uma cópia descartável.

Confere no Revit 2023 a leitura do pavimento (`FontesDoModelo.Ler`, `ColetorDoPavimento.Ler` e `LeituraDaSessao`) e a inserção dos locais marcados (`InsercaoDeShafts.Inserir`). Cada caso cria um projeto em memória, monta o cenário, chama o plugin por reflexão e compara o resultado com as medidas do cenário, com tolerância de 1 mm. O nível de ensaio fica em 12 m, e o de cima, em 15 m. No fim, o projeto é fechado sem salvar. Só `um-ctrl-z` usa o projeto que está na frente, criado para ele. Nenhum caso abre nem salva um arquivo do usuário.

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
| `parede-cortina` | O painel, a porta e a parede no lugar de um painel viram vão, nunca apoio. A parede cortina sem corpo não gera pendência. Outra, em diagonal e com "Box de vidro" no nome do tipo, também não vira peça pela caixa nem gera aviso |
| `piso-calado` | Em "ARQ e EST", o piso que não diz se é estrutural: o de 69 mm é só piso, e o de 70 mm é também laje suposta. A leitura não deixa nota |
| `parede-calada` | Em "ARQ e EST", a parede que não diz se é estrutural: entra como leve, com uma pendência que traz a quantidade e o id |
| `telhado-borda-massa` | Em EST, o telhado, a borda de laje e a massa não viram laje nem obstáculo: sai um aviso só, com a quantidade e os ids |
| `conjunto-fechado` | O vínculo com quatro conjuntos de trabalho e só um aberto: a pendência diz que três estão fechados, e a viga do aberto é lida |
| `ifc-load-bearing` | Num vínculo IFC lido como "ARQ e EST", sete lajes e sete paredes com o `LoadBearing` verdadeiro, falso e ausente, na instância e no tipo, também com valores contrários: o valor chega ao Revit num dos nomes que a leitura procura, a instância vale mais que o tipo, e só a parede que não diz nada gera pendência |
| `ifc-classes` | Num vínculo IFC lido como EST, o `IfcSlab` de piso, já furado, e o de fundação (`BASESLAB`) são laje, o `IfcMember` é viga, e o `IfcOpeningElement` não entra nem deixa nota. Lido de novo como "ARQ e EST", o de fundação é laje certa só pela categoria |
| `dois-pavimentos` | Dois pavimentos lidos numa passada: em cada um, os mesmos prismas de quando ele é lido sozinho, com vigas que param a 10 mm dos limites, a vaga e o lavatório do nível dele, e a janela que passa pelos dois, medida na parede dele. A mesma causa nos dois sai numa pendência só, com a soma e os ids. A sessão acha entre os lidos o analisado e o de baixo. Só com o de baixo, ela não lê de novo, e a pendência traz só a parede dele |
| `pecas-pelo-nome` | Em "ARQ e EST", o lavatório, o tanque em modelo genérico e a porta de box são reconhecidos pelo nome do tipo: saem como peça, no lugar e na altura certos, e não como obstáculo, vão nem aviso. O painel sem "box" no nome continua vão e sai também na lista de painéis. A porta comum é só vão. Em EST, o mesmo andar não tem peça |
| `ifc-pecas` | Num vínculo IFC lido como "ARQ e EST", o nome que vem do arquivo decide: a "Vaga box 12" é vaga, e não vidro de box, e o "Lavatorio" é peça, no lugar e na altura certos. Nenhum dos dois vira obstáculo nem deixa nota |
| `ifc-camadas` | Num vínculo IFC lido como ARQ, a parede sem corpo próprio, dividida em três partes de 15, 120 e 15 mm com uma porta no meio: três prismas de 150 mm, os dois lados da porta e a verga, com uma referência de parede só. Nenhuma camada fica solta, e a leitura não deixa nota |
| `vinculo-com-fase` | No vínculo, a parede demolida na fase da vista não é lida, e a de pé é. A fase vem do mapa de fases, e não do nome |
| `forro-sem-espessura` | O forro básico, de uma superfície só: um prisma, com o fundo na cota do forro |
| `parede-empilhada` | Cada parte lida uma vez, na espessura certa. O pai sem corpo não gera pendência |
| `laje-de-fundacao` | Em "ARQ e EST", a laje de fundação nativa é laje certa, sem pendência |
| `escada-da-estrutura` | Em EST, o lance da escada nativa entra como escada, num prisma só e no lugar certo em planta |

A viga, a vaga, a porta, a janela e a massa são `DirectShape` da categoria, porque o projeto vazio não traz a família delas. O painel também, como num vínculo IFC, e as peças reconhecidas pelo nome, cada uma com um tipo, de onde ele vem. A laje, o forro, a parede, o telhado e a borda de laje só entram assim quando falta o tipo. A leitura trata os dois do mesmo jeito, menos num ponto: o piso e a parede feitos de `DirectShape` não dizem se são estruturais, e por isso `piso-calado` e `parede-calada` usam sempre os dois assim. Numa fonte lida como ARQ e EST, a leitura só deixa pendência da parede. O piso de 70 mm ou mais vira laje suposta, e quem avisa é a análise.

O IFC é escrito pela própria sonda, em IFC 2x3, e entra como o escritório o usa: o Revit o importa num projeto à parte, com o modelo de projeto do usuário, e a sonda vincula esse projeto. Se o Revit não o vincular a um projeto em memória, a sonda lê o IFC aberto. A linha `caminho` do cenário diz qual dos dois rodou. Sem modelo de projeto configurado, o Revit não importa, e os quatro casos ficam sem teste. O importador troca o arquivo de parâmetros compartilhados do Revit pelo dele, e a sonda devolve o do usuário. Se não havia nenhum, o Revit pode recusar a volta para vazio, e o caso sai reprovado.

Se o cenário não puder ser montado, o caso sai em `naoTestados`, com o motivo, e nunca conta como aprovado:

- Os vinte primeiros impedem a aprovação: nenhum depende de um tipo que o projeto vazio pode não ter. Os quatro de IFC dependem do modelo de projeto do usuário e impedem mesmo assim. O vínculo IFC é o jeito que o escritório usa, e sem eles o nome que o Revit dá ao `LoadBearing`, o nome da peça que vem do arquivo e a parede em camadas ficam sem prova.
- Os cinco últimos não impedem. Só provam algo com o elemento de verdade, e o projeto vazio pode não ter o tipo dele, a segunda fase ou o forro sem espessura. Montados, valem como os outros.
- Em seis casos, sai só o passo que o Revit não deixar montar, sem impedir a aprovação, e o resto vale: a parede no lugar do painel, em `parede-cortina`; o telhado, a borda de laje ou a massa, em `telhado-borda-massa`, que só fica sem teste se faltarem os três; o vínculo, nos quatro de IFC, que aí são lidos com o IFC aberto; e, em `ifc-classes`, o vazio, se o Revit não criar peça para ele, e a laje de fundação lida como "ARQ e EST", se o Revit não a puser na categoria de fundação.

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

**Cada envio precisa de autorização do usuário.** Deixe o Revit 2023 na tela inicial, com a Ponte ativa e sem documento aberto. Confira nele o modelo de projeto padrão e o arquivo de parâmetros compartilhados: os casos de IFC dependem dos dois. Se o Revit não tiver arquivo de parâmetros compartilhados, aponte um qualquer antes do envio. Use um modelo de projeto (o de IFC, se houver um configurado) sem laje, viga, parede nem outra peça entre 11,4 m e 15,6 m de altura: ela entraria na leitura dos casos de IFC e poderia reprová-los sem defeito da leitura. Informe a pasta do `send.ps1`:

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

O `result` do recibo traz `aprovado`, `fase`, `falhas`, `naoTestados` e `casos`. Cada caso mostra as peças do cenário, com a categoria e a caixa que o Revit dá a cada uma, tudo o que a leitura devolveu e, medida por medida, o esperado e o lido. Os da inserção mostram o texto de cada recusa e, em `avisosDoRevit`, os avisos que a sonda tirou da frente para o Revit não parar numa janela. Se a caixa do cenário já estiver errada, o defeito é da sonda, e não da leitura. Na inserção, a caixa é a que o Revit dá ao shaft, e pode incluir o que não é o sólido. Se só ela sair maior, com os parâmetros, a origem e o giro certos, o defeito é da família ou da sonda, e não da inserção.

Quatro coisas do `cenario` não têm esperado. Olhe-as mesmo com tudo aprovado:

- `caminho`, nos quatro casos de IFC: vínculo ou IFC aberto.
- As peças do IFC: a categoria e a classe que o Revit deu a cada uma, e o nome e o valor de todo parâmetro `LoadBearing` que ele criou, na instância e no tipo, também os vazios.
- `viga do conjunto fechado`, em `conjunto-fechado`: quantos prismas saíram do conjunto de trabalho fechado. A documentação do Revit não diz se a busca devolve o que está nele.
- `Estrutural do Revit na laje de fundação`, em `laje-de-fundacao`: o que o Revit pôs no parâmetro. Com 1, o caso passaria também sem a regra da fundação. Quem prova que a categoria basta é `ifc-classes`.

## O que fica em disco

- Em `.local\ensaios-revit\shafts\<id>`, fora do git, ficam a DLL e o `recibo.json` de cada rodada. Ficam ali também os quatro `.ifc`, com o que o Revit cria ao lado de cada um (o projeto `.ifc.RVT`, o registro da importação e os parâmetros compartilhados dela), e o `conjunto-fechado.rvt`, com a pasta de cópias dele. O script não apaga nada disso.
- Na pasta da Ponte, `hidro-shafts-<id>` recebe a cópia da DLL, o `fase.txt`, o `pasta.txt`, que diz à sonda qual é a pasta acima, a pasta `familias` com a `.rfa` do build e os `vinculo-*.rvt` que os casos de vínculo salvam. Com o recibo confirmado, aprovado ou não, o script apaga só esses arquivos e as duas pastas, se ficarem vazias.
- Sem a confirmação, nada é apagado. Se o prazo de 15 minutos vencer, o pedido ainda pode estar rodando: consulte-o com `& "$ponte\send.ps1" -Status <id-do-pedido> -AsJson` antes de repetir ou de apagar a pasta.
