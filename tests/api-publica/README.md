# Compatibilidade da API pública

O verificador compara as DLLs de `Release/net48` com os contratos em `referencia/`.
A referência preserva as 1.448 entradas do commit `16ede27` e inclui 24 adições,
`ParDeConectores.Medir`, `JanelaWeb.ImprimirMemorialAsync`,
`EscolhaDePar.ToleranciaDoConectarGraus`, `EscolhaDePar.PerguntaDeGiro`, `MovimentoMep.SaiDoLugar`,
`PlanoJuncaoOrtogonal.MedirInspecaoHorizontal`, `DeclividadeRamal.PodeInformarNaPonta`, quatro de
`AlternativaSanitaria` sobre a queda que falta, as classes
`AcompanhantesDoMovel` (seis linhas) e `Enumeracao` (duas) e cinco de `LeituraDaArquitetura` sobre os campos do
ambiente (`PropriedadesDoCampo`, `ValorUnico`, `NomeDoAmbienteIfc`, `NumeroDoAmbienteIfc` e
`PavimentoDoAmbienteIfc`). O Analisar Shafts soma 652,
644 no Core, quatro no Loader e quatro no add-in. O One Click Modelling soma 29: 28 no Core
(`EntradaNaPrumada`, `TrechoDaPrumada`, `FaltaDeQueda`, `DestinoSanitario.BocaDeTubo`,
`GeradorImplantacoes.Gerar` com cancelamento e três de `AlternativaSanitaria`) e
`ProgressoOperacao.Calcular` no add-in. As 2.154 linhas
incluem três cabeçalhos de assembly, os quatro métodos de impressão anteriores
e os dois acessores de `ImprimirPdfEmRetrato`.

As 33 mais novas do Core são a classe do lugar do shaft, `ClasseDeShaft`, e quem a mostra. O enum
trocou os nomes e os valores antes de entrar no contrato: `Pronto`, `SoPedirOFuro`, `FaltaConferir`,
`MudaProjetoDeOutro` e `SemSaida` dizem o que falta para o shaft existir, e não o quanto ele é viável.
Daqui em diante, trocar um nome ou a ordem deles reprova a verificação.

Em pull requests, se a revisão de destino já tiver contratos, o CI passa a pasta
de referências dessa revisão em `-ContratosBase`. Remover uma assinatura da DLL
e do arquivo de referência na mesma alteração reprova a verificação. A comparação
dos arquivos inclui o Loader e o add-in mesmo com `-SemRevit`. A conferência
dessas duas DLLs continua na estação com o Revit 2023 instalado.

Nos PRs, o verificador geral também gera o contrato do Core compilado na base em outro processo. Ele exige que a DLL atual preserve a união desse contrato com o arquivo versionado. Assim uma adição já integrada fica protegida mesmo antes da revisão do arquivo de referência. A autorização para alterar referências não libera quebras de API.

## Executar

Na raiz do repositório, use Windows PowerShell 5.1 de 64 bits e .NET Framework 4.8.
Para conferir só o Core em uma máquina sem Revit, execute

```powershell
dotnet build src/TrichesMEP.Hidro.Core -c Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/api-publica/verificar.ps1 -SemRevit
```

Para incluir Loader e add-in, compile a solução com as referências locais do Revit 2023.
Se a instalação estiver em outro diretório, defina `$env:RevitDir` antes dos dois comandos.

```powershell
dotnet build TrichesMEP.Hidro.sln -c Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/api-publica/verificar.ps1
```

O processo lê metadados em modo de reflexão exclusiva. As referências da Autodesk
ficam na máquina de compilação. O teste dispensa uma sessão aberta do Revit.
Uma DLL ausente, uma referência ilegível ou uma linha de contrato removida
faz o comando terminar com erro. O script lista remoções com `-` e adições com `+`.
Adicionar uma sobrecarga preservando a original passa na verificação.

## O que o contrato cobre

Cada linha registra uma obrigação da API. A comparação é ordinal e diferencia
maiúsculas de minúsculas. Os arquivos são UTF-8, ordenados e independentes da
cultura do Windows. Usamos a notação do CLR para os tipos, como
`System.String&` para passagem por referência e ``List`1[System.Int32]`` para um genérico.

- Tipos exportados, classe base, interfaces públicas, restrições genéricas e modificadores.
- Construtores, métodos e campos declarados públicos ou protegidos, incluindo constantes e valores de enumerações.
- Acessores de propriedades e eventos separados. Tornar um setter privado remove uma assinatura.
- Tipos, nomes e valores opcionais de parâmetros, retorno e passagem por referência.
- Quantidade de métodos abstratos em cada interface ou classe abstrata, para detectar novas obrigações de implementação.

A comparação é conservadora. Por exemplo, renomear um parâmetro pode quebrar
chamadas por nome e exige revisão. A versão das dependências, atributos arbitrários,
ambiguidades de sobrecarga e mudanças de comportamento ficam fora do alcance deste
teste. Os ensaios funcionais e a execução no Revit continuam necessários.

## Atualizar após revisão

1. Compile e rode a comparação normal. Se uma remoção for acidental, restaure a assinatura.
2. Para registrar APIs novas ou aprovar uma mudança planejada, gere uma proposta em
   uma **pasta nova**. O modo de geração substitui a comparação nessa execução.
3. Revise o diff de cada contrato. Mantenha as assinaturas anteriores durante
   a migração dos consumidores. Copie somente os arquivos aprovados e rode a comparação de novo.

Exemplo para promover apenas o contrato do Core após a revisão

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/api-publica/verificar.ps1 -SemRevit -GerarEm .local/api-proposta
git diff --no-index -- tests/api-publica/referencia/TrichesMEP.Hidro.Core.txt .local/api-proposta/TrichesMEP.Hidro.Core.txt
```

O código de saída 1 de `git diff --no-index` indica que há diferenças. Depois de conferir o diff, execute

```powershell
Copy-Item -LiteralPath .local/api-proposta/TrichesMEP.Hidro.Core.txt -Destination tests/api-publica/referencia/
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/api-publica/verificar.ps1 -SemRevit
```

## Testar o próprio verificador

O ensaio abaixo compila três versões de uma DLL mínima em uma pasta temporária.
Ele confirma a aceitação de uma sobrecarga e a rejeição de sete quebras, inclusive
a perda de um setter público. Também simula a redução simultânea da DLL e do
contrato. Pode rodar sem Revit e sem os binários do plugin.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/api-publica/verificar.tests.ps1
```
