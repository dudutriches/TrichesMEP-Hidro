# Instalação e empacotamento

O TrichesMEP Hidro usa um AddInId próprio no manifesto `TrichesMEP.Hidro.addin`. No Revit 2023, os comandos aparecem na aba **TrichesMEP Hidro**.

## Gerar um pacote

O empacotador PowerShell exige um checkout limpo de um commit presente em `origin/main` no GitHub. Ele separa a versão (`artifacts\<versao>_<aaaammdd>\`) do Loader e do manifesto do Revit (`artifacts\loader\`). Com `-RevisaoPacote` e `-RevisaoAssembly`, é possível gerar uma revisão interna com sufixo `_rNN` e identidade de assembly própria. [Script de empacotamento](../tools/empacotar.ps1)

Use `-Desenvolvimento` para gerar um pacote de ensaio local. Gere o pacote de distribuição em um checkout limpo após a homologação. `-DotNet` aceita o caminho do `dotnet.exe` com o SDK .NET 8. A opção `-SemCompilar`, em modo de distribuição, recusa uma compilação reaproveitada que tenha sido marcada como desenvolvimento. [Matriz de homologação](HOMOLOGACAO.md)

## Instalar ou atualizar

Com o Revit fechado, informe a pasta da versão com `-Versao`, incluindo o sufixo de revisão, quando houver. Para usar outra raiz de artefatos, passe `-Artefatos`. Para ensaiar fora da instalação ativa, passe `-Addins 'C:\caminho\de\ensaio'`. [Comandos básicos de empacotamento e instalação](../README.md#instalação-e-dados).

O instalador PowerShell copia a revisão para `TrichesMEP.Hidro\versoes\<versao>\`. Cada pasta instalada é imutável. Arquivos idênticos de Loader e `.addin` são reaproveitados. Com `-AtualizarLoader`, um Loader diferente pode ser atualizado e o manifesto legado conhecido da R90 ou R91 pode ser migrado, incluindo o manifesto em CRLF da release R91. Se o `.addin` instalado tiver conteúdo personalizado, o script recusa a operação antes de alterar o suplemento. [Script de instalação](../tools/instalar.ps1)

## Integridade e troca de versão

O `manifesto.sha256` lista o SHA-256 e o caminho relativo de cada arquivo da versão. O instalador verifica o pacote de origem, a cópia temporária e a pasta final antes de ativá-la. Ele recusa hashes divergentes, caminhos duplicados, arquivos ausentes ou extras e caminhos inválidos. Cada segmento do caminho usa letras ASCII, dígitos, pontos, sublinhados ou hifens. Devem ser caminhos relativos com separadores `\`, sem espaços, pontos no início ou no fim dos segmentos e nomes reservados do Windows como `NUL`. O empacotador aplica a mesma lista de extensões permitidas.

```text
.css .dll .html .json .md .mjs .png .ttf .txt .webp .woff2
```

Famílias do Revit (`.rfa`) não estão nessa lista: os dois scripts só as aceitam diretamente em `familias\`. O empacotador exige a `familias\Shaft_Sugerido_TrichesMEP.rfa` e não leva nenhuma outra.

O Loader e o `.addin` são gravados ao lado do destino como `<nome>.novo`, conferidos por SHA-256 e movidos na primeira instalação ou substituídos de forma atômica. Se o Revit estiver bloqueando o Loader, a troca preserva o arquivo instalado. Após conferir a nova pasta de versão, o instalador grava `current.txt.tmp` e atualiza `current.txt` por último. O próximo clique usa a revisão indicada, e a faixa é atualizada ao reabrir o Revit.

## Reversão

Se uma etapa da instalação PowerShell falhar antes de trocar `current.txt`, a versão anterior continua ativa. A limpeza da cópia criada nessa execução remove apenas os arquivos do manifesto e o próprio manifesto. O script informa quais arquivos de Loader ou `.addin` já haviam sido trocados e foram mantidos. Para voltar a uma revisão instalada, encerre o Revit e indique em `current.txt` o nome da pasta íntegra dessa revisão em `versoes\`.

O instalador oficial EXE também tenta restaurar o Loader e o `.addin` ao falhar. Ao instalar a R91 oficial, o EXE pode migrar uma R91 de conferência ativa e íntegra. Ele guarda a pasta de conferência em backup antes de instalar a oficial. Em caso de falha, tenta recolocar a pasta de conferência e informa o local do backup se a recuperação não for concluída. [Código do instalador EXE](../tools/installer/Instalacao.cs)

## Dados do usuário

As configurações e os logs ficam em `%APPDATA%\TrichesMEP.Hidro`, e o perfil WebView2 em `%LOCALAPPDATA%\TrichesMEP.Hidro`. Os estudos JSON existentes continuam compatíveis com o identificador de formato `TrichesMEP.EstudosPreliminares`. O usuário escolhe os arquivos que deseja abrir, e as preferências do TrichesMEP original são preservadas.
