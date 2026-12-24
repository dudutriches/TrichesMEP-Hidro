# Sonda do Analisar Shafts

**Não testado no Revit.**

Confere no Revit 2023 a leitura do pavimento (`FontesDoModelo.Ler` e `ColetorDoPavimento.Ler`). Cada caso cria um projeto em memória, monta poucas peças, chama a leitura por reflexão e compara o que ela devolve com as medidas do cenário, com tolerância de 1 mm. O nível de ensaio fica em 12 m, e o de cima, em 15 m. No fim, o projeto é fechado sem salvar. Nenhum caso abre nem salva um arquivo do usuário.

## Casos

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

Na mesma sessão do Revit, o .NET reaproveita o Core de um envio anterior que tenha a mesma versão. Se ele for de outra compilação, a sonda recusa antes do primeiro caso. Reinicie o Revit ou compile com outra versão, em outra pasta, e passe `-PastaBuild`:

```powershell
dotnet build .\src\TrichesMEP.Hidro\TrichesMEP.Hidro.csproj -c Release -p:AssemblyVersion=9.0.0.1 -o <pasta>
```

## Recibo

O `result` do recibo traz `aprovado`, `falhas`, `naoTestados` e `casos`. Cada caso mostra as peças do cenário, com a caixa que o Revit dá a cada uma, tudo o que a leitura devolveu e, medida por medida, o esperado e o lido. Se a caixa do cenário já estiver errada, o defeito é da sonda, e não da leitura.

## O que fica em disco

- Em `.local\ensaios-revit\shafts\<id>`, fora do git, ficam a DLL e o `recibo.json` de cada rodada.
- Na pasta da Ponte, `hidro-shafts-<id>` recebe a cópia da DLL e os `vinculo-*.rvt` que os casos de vínculo salvam. Com o recibo confirmado, aprovado ou não, o script apaga só esses arquivos e a pasta, se ela ficar vazia.
- Sem a confirmação, nada é apagado. Se o prazo de 15 minutos vencer, o pedido ainda pode estar rodando: consulte-o com `& "$ponte\send.ps1" -Status <id-do-pedido> -AsJson` antes de repetir ou de apagar a pasta.
