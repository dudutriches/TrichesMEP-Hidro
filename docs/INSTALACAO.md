# Instalação e empacotamento

O TrichesMEP Hidro usa um AddInId próprio no manifesto `TrichesMEP.Hidro.addin`. No Revit 2023, os comandos aparecem na aba **TrichesMEP Hidro**.

## Assistente para Windows x64

1. Baixe o EXE e o `SHA256SUMS.txt` do [Hidro no GitHub](https://github.com/dudutriches/TrichesMEP-Hidro/releases/latest) e [confira o arquivo](#conferir-o-exe-e-passar-pelo-aviso-do-windows).
2. Salve os projetos e feche o Revit. Execute o EXE na conta que usa o Revit 2023, sem elevar permissões. O assistente requer .NET Framework 4.8 e Windows PowerShell 5.1. Se faltar o WebView2, o instalador Evergreen da Microsoft precisa de internet.
3. Clique em **Instalar**. O assistente confere o pacote, atualiza o Loader quando necessário e ativa a nova revisão. Abra o Revit 2023 e confira **TrichesMEP Hidro → Estudos Preliminares → Analisar Shafts**.

### Conferir o EXE e passar pelo aviso do Windows

O EXE não tem assinatura digital. Por isso, o Windows pode abrir uma tela azul com o título **O Windows protegeu o computador**. Antes de continuar, confira se o arquivo é o publicado. Abra o PowerShell, troque o nome do arquivo pelo que você baixou e compare o resultado com o código do `SHA256SUMS.txt`. Letras maiúsculas ou minúsculas não fazem diferença.

```powershell
Get-FileHash -Algorithm SHA256 "$env:USERPROFILE\Downloads\TrichesMEP-Hidro-1.0.5-Revit2023-x64.exe"
```

Se os códigos forem iguais, escolha **Mais informações** e depois **Executar assim mesmo**.

Pare e não execute o arquivo se:

- os códigos forem diferentes, mesmo depois de baixar de novo;
- o arquivo tiver vindo de outro lugar que não a página de versões do GitHub;
- o antivírus acusar um vírus pelo nome;
- o Windows pedir senha de administrador, porque o Hidro não precisa dela;
- a tela não mostrar **Executar assim mesmo**. O Controle Inteligente de Aplicativos ou uma regra da empresa está bloqueando o arquivo: fale com quem cuida dos computadores, sem desligar a proteção.

### Consertar ou remover

Se o Hidro parar de abrir ou faltar algum arquivo, feche o Revit e execute o mesmo EXE de novo. O assistente troca a pasta danificada por uma nova e, se algo falhar no meio, devolve tudo como estava. Os arquivos do Hidro voltam ao original. Se você editou a família dentro da pasta da versão, a sua cópia editada fica em uma pasta `guardada-` ao lado de `versoes`, junto com os arquivos que não vieram no pacote.

Para remover, feche o Revit e escolha **TrichesMEP Hidro** em **Aplicativos instalados** do Windows. A remoção tira os arquivos que estão como vieram no pacote, mesmo que a pasta esteja danificada ou já tenha sido apagada. Ela para sem mudar nada só se o Revit estiver aberto ou se outro programa estiver usando a pasta da versão ou um arquivo dentro dela, mesmo que o arquivo seja seu. A janela diz qual é: feche-o e remova de novo. Os estudos, as preferências, os logs, as outras versões, a família que você editou e os arquivos que não vieram no pacote ficam preservados. Um `.addin` que você tenha alterado deixa de ser lido pelo Revit e fica ao lado, com o final `.personalizado`. Se já houver outro, o novo recebe um número no final.

Se você voltou a uma versão anterior pelo `current.txt`, a remoção tira só a versão que o Windows mostra, e a outra continua no Revit. Se não houver outra versão em uso, a aba deixa de aparecer: a remoção não ativa uma versão anterior.

## Gerar o assistente

O [gerador](../tools/installer/gerar-instalador.ps1) usa [Inno Setup 6](https://jrsoftware.org/isinfo.php), o [motor de instalação do Hidro](../tools/installer/Instalacao.cs) e o Evergreen Bootstrapper do Microsoft Edge WebView2 com assinatura Microsoft válida. Informe o caminho de `ISCC.exe` em `-CompiladorInno` se ele estiver fora do PATH. O ícone e as ilustrações do assistente usam a arte de **Ferramentas MEP**.

Em um checkout limpo do commit publicado na `main`, com CI aprovado, informe a versão e uma revisão de assembly exclusiva. Para ensaios locais, acrescente `-Desenvolvimento`. O diretório de saída precisa ser novo.

```powershell
.\tools\installer\gerar-instalador.ps1 -Versao $versao -RevisaoAssembly $revisao -WebView2 $bootstrapper -Saida $saida
.\tools\installer\testar-executavel.ps1 -Inno -Exe $exe -Zip "$saida\pacote.zip" -Versao $pastaVersao -ZipAnterior $zipAnterior -VersaoAnterior $pastaAnterior
```

A verificação completa (`tools\verificar.ps1`) já gera um instalador de ensaio e roda esse teste contra uma versão anterior simulada. Antes de publicar, repita-o com o EXE final e o pacote da versão publicada. No ensaio, use o EXE gerado e os nomes das pastas de versão dentro dos dois pacotes. O teste usa perfis temporários, sem registrar o produto no Windows. Confira a instalação limpa, a repetição, a atualização, a recuperação de falhas e a desinstalação antes de enviar ao GitHub somente o EXE e o arquivo de hashes de `publicar`. Guarde `pacote.zip` para o teste de atualização da próxima versão. O gerador legado `gerar-executavel.ps1` continua disponível para o formato offline.

## Gerar um pacote

O empacotador PowerShell exige um checkout limpo de um commit presente em `origin/main` no GitHub. Ele separa a versão (`artifacts\<versao>_<aaaammdd>\`) do Loader e do manifesto do Revit (`artifacts\loader\`). Com `-RevisaoPacote` e `-RevisaoAssembly`, é possível gerar uma revisão interna com sufixo `_rNN` e identidade de assembly própria. [Script de empacotamento](../tools/empacotar.ps1)

Use `-Desenvolvimento` para gerar um pacote de ensaio local. Gere o pacote de distribuição em um checkout limpo após a homologação. `-DotNet` aceita o caminho do `dotnet.exe` com o SDK .NET 8. A opção `-SemCompilar`, em modo de distribuição, recusa uma compilação reaproveitada que tenha sido marcada como desenvolvimento. [Matriz de homologação](HOMOLOGACAO.md)

## Instalar ou atualizar

Com o Revit fechado, informe a pasta da versão com `-Versao`, incluindo o sufixo de revisão, quando houver. Para usar outra raiz de artefatos, passe `-Artefatos`. Para ensaiar fora da instalação ativa, passe `-Addins 'C:\caminho\de\ensaio'`. [Comandos básicos de empacotamento e instalação](../README.md#instalação-e-dados).

O instalador PowerShell copia a revisão para `TrichesMEP.Hidro\versoes\<versao>\`. Cada pasta instalada é imutável. Só o assistente EXE troca uma pasta danificada, e nunca uma íntegra. Arquivos idênticos de Loader e `.addin` são reaproveitados. Com `-AtualizarLoader`, um Loader diferente pode ser atualizado e o manifesto legado conhecido da R90 ou R91 pode ser migrado, incluindo o manifesto em CRLF da release R91. Se o `.addin` instalado tiver conteúdo personalizado, o script recusa a operação antes de alterar o suplemento. [Script de instalação](../tools/instalar.ps1)

## Integridade e troca de versão

O `manifesto.sha256` lista o SHA-256 e o caminho relativo de cada arquivo da versão. O instalador verifica o pacote de origem, a cópia temporária e a pasta final antes de ativá-la. Ele recusa hashes divergentes, caminhos duplicados, arquivos ausentes ou extras e caminhos inválidos. Cada segmento do caminho usa letras ASCII, dígitos, pontos, sublinhados ou hifens. Devem ser caminhos relativos com separadores `\`, sem espaços, pontos no início ou no fim dos segmentos e nomes reservados do Windows como `NUL`. O empacotador aplica a mesma lista de extensões permitidas.

```text
.css .dll .html .json .md .mjs .png .ttf .txt .webp .woff2
```

Famílias do Revit (`.rfa`) não estão nessa lista: os dois scripts só as aceitam diretamente em `familias\`. O empacotador exige a `familias\Shaft_Sugerido_TrichesMEP.rfa` e não leva nenhuma outra.

O Loader e o `.addin` são gravados ao lado do destino como `<nome>.novo`, conferidos por SHA-256 e movidos na primeira instalação ou substituídos de forma atômica. Se o Revit estiver bloqueando o Loader, a troca preserva o arquivo instalado. Após conferir a nova pasta de versão, o instalador grava `current.txt.tmp` e atualiza `current.txt` por último. O próximo clique usa a revisão indicada, e a faixa é atualizada ao reabrir o Revit.

## Reversão

Se uma etapa da instalação PowerShell falhar antes de trocar `current.txt`, a versão anterior continua ativa. A limpeza da cópia criada nessa execução remove apenas os arquivos do manifesto e o próprio manifesto. O script informa quais arquivos de Loader ou `.addin` já haviam sido trocados e foram mantidos. Para voltar a uma revisão instalada, encerre o Revit e indique em `current.txt` o nome da pasta íntegra dessa revisão em `versoes\`. Para usar de novo a mais recente, execute o EXE dela.

O instalador EXE também restaura o Loader e o `.addin` ao falhar. Se a pasta da versão já existir e estiver íntegra, o EXE não a regrava: só atualiza o Loader e o `.addin` e troca o `current.txt`. Se estiver danificada, ele a guarda em `guardada-<código>`, instala a nova e apaga da guardada o que está igual ao pacote. Em caso de falha, recoloca a pasta anterior e, se não conseguir, informa onde ela ficou. [Código do instalador EXE](../tools/installer/Instalacao.cs)

## Dados do usuário

As configurações e os logs ficam em `%APPDATA%\TrichesMEP.Hidro`, e o perfil WebView2 em `%LOCALAPPDATA%\TrichesMEP.Hidro`. Os estudos JSON existentes continuam compatíveis com o identificador de formato `TrichesMEP.EstudosPreliminares`. O usuário escolhe os arquivos que deseja abrir, e as preferências do TrichesMEP original são preservadas.
