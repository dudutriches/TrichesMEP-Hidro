# TrichesMEP Hidro

Plugin independente para projeto hidrossanitário no **Revit 2023**, extraído das frentes de Hidro do TrichesMEP. Requer Windows, .NET Framework 4.8 e WebView2 Runtime.

## Funcionalidades

- **One Click Modelling** mostra as famílias e as conexões na vista do Revit. Ao selecionar os aparelhos, você pode incluir uma boca de destino por rede de esgoto, gordura e serviço. Pressione **Espaço** para comparar as posições da caixa, os joelhos, o comprimento dos ramais e a chegada ao coletor. **Detalhes** mostra as pendências de montagem e as interferências com vigas. Use **Esc** para encerrar. [Uso e critérios de projeto](docs/ONE-CLICK-MODELLING.md)
- **Estudos Preliminares:** população, consumo diário, reservatórios e resíduos; leitura revisável dos ambientes do próprio projeto e da arquitetura vinculada RVT/IFC; arquivos externos JSON e memoriais em PDF. Mantém capa e logo Triches, sem quadro de ambientes.
- **Diagnóstico de redes:** leitura da rede conectada aos tubos selecionados, premissas revisáveis e relatório. Não altera o modelo.
- **Traçar Ramal:** traçado interativo, com prévia no cursor, alternativas a 45°, destino ajustável e continuação pela última ponta. DN herdado, declividade informada e confirmação antes da criação. Consulte [uso e limites](docs/TRACADO-INTERATIVO.md).
- **Ferramentas MEP:** um botão de lista no painel Modelagem reúne as ferramentas de tubulação.
  - **Conectar** liga o elemento móvel ao fixo pelo par de conectores livres mais próximo, com sentidos opostos dentro da tolerância angular do projeto.
  - **Conectar e alinhar** também gira o móvel até alinhar.
  - As duas versões **em cadeia** ligam vários elementos selecionados, um a um, ao fixo.
  - **Alinhar 3D** só encosta, sem ligar.
  - **Desconectar** e **Desconectar tudo** desfazem ligações lógicas, sem mover nada.
  - **Girar 45°, 90° e 180°** e **Girar livre** giram uma conexão em torno da ponta ligada.
  - **Cotovelo para cima, baixo, esquerda ou direita** cria um cotovelo de 90° e 500 mm de tubo reto na saída. Se as duas pontas estiverem livres, clique perto da que deseja usar. Em tubo inclinado, a saída para cima ou para baixo mantém os 90° com o tubo. Em prumada, use esquerda ou direita conforme a orientação da vista.
  - **Extensão de tubo** cria 500 mm de tubo no eixo de cada boca livre, com o diâmetro da boca.
  - **Tê** liga o ramal ao principal com uma derivação. **Aparar ramal** liga os lados escolhidos por um cotovelo. **Alinhar ramal** ajusta a altura do ramal sem criar ligação. Nas versões **com declividade**, o principal fornece a inclinação do ramal.
  - **Apagar sistema** remove os sistemas de tubulação aos quais as peças selecionadas pertencem. Os tubos, as conexões e as ligações físicas ficam no modelo. Ao terminar, o comando informa quantos sistemas removeu.
  - Elementos fixados (Pinned) não se movem: a ferramenta recusa com aviso.
  - Validação na bancada em [docs/VALIDACAO.md](docs/VALIDACAO.md).

## Organização

| Branch | Conteúdo |
|---|---|
| `feat/one-click-modelling` | Prévia de interligações sanitárias, derivada de `feat/tracado-robustez` |
| `main` | Estudos Preliminares, diagnóstico e infraestrutura independente |
| `feat/tracar-ramal` | Base da main mais o protótipo de modelagem |
| `feat/hidro-revit-qa` | Leitura do projeto atual e refinamento da interface de Estudos |
| `feat/tracado-interativo` | Base de QA mais a evolução interativa do Traçar Ramal |
| `feat/icones-modelagem` | Botões e ícones da faixa ampliados ([docs/ICONES.md](docs/ICONES.md)) |
| `feat/tracado-robustez` | Parte de `feat/icones-modelagem`: robustez do traçado interativo |

As branches do repositório TrichesMEP foram preservadas. A origem dos módulos está em [docs/ORIGEM.md](docs/ORIGEM.md). Não há dependência de execução dos plugins Furações ou SPDA.

## Desenvolvimento

| Requisito | Uso |
|---|---|
| Windows 10 ou 11 x64, Windows PowerShell 5.1 | Scripts de `tools` e `tests/ferramentas` |
| SDK .NET 8 (`global.json`: 8.0.100 ou superior na mesma versão principal) | Compilação; os projetos geram .NET Framework 4.8 sem o Developer Pack |
| Node.js 24 ou superior | Testes da interface (`node:test`) |
| Revit 2023, ou `-p:RevitDir=CAMINHO` com as referências licenciadas locais | Compilar o add-in e o Loader e rodar os testes deles |
| WebView2 Runtime (Evergreen) | Janelas de Estudos Preliminares no Revit |

As DLLs do Revit não são distribuídas neste repositório. Se o `dotnet` do PATH não tiver o SDK 8, use o caminho dele (por exemplo `$env:PATH = "$env:LOCALAPPDATA\Microsoft\dotnet;$env:PATH"`).

```powershell
dotnet build TrichesMEP.Hidro.sln -c Release
dotnet test TrichesMEP.Hidro.sln -c Release --no-build
node --test "tests/ui/*.test.mjs"
powershell -NoProfile -ExecutionPolicy Bypass -File tests/ferramentas/scripts.tests.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests/ferramentas/instalar.tests.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests/ferramentas/empacotar.tests.ps1
```

O CI ([verificar.yml](.github/workflows/verificar.yml)) roda, sem Revit, o Core, a interface, a sintaxe dos scripts e os testes do instalador e do empacotador com arquivos simulados. A compilação do Loader e do add-in e os testes deles só rodam numa estação com o Revit 2023. Os ensaios dentro do Revit seguem a matriz de [docs/HOMOLOGACAO.md](docs/HOMOLOGACAO.md). O repositório é privado no plano gratuito do GitHub, que não oferece proteção de branch: o CI avisa a falha, mas não impede o merge.

Os testes do add-in (`tests/TrichesMEP.Hidro.Tests`) conferem, sem o Revit aberto, o que o harness de [ensaios nativos](tests/nativo/LEIA-ME.md) alcança no produto pelo nome, que cada comando de `faixa.json` é uma classe de comando do add-in e que as constantes do Core com nomes de enums do Revit existem na API. Eles rodam no domínio padrão do processo (`xunit.runner.json`), onde a API do Revit carrega.

## Instalação e dados

A instalação usa `TrichesMEP.Hidro.addin`, um AddInId exclusivo e `%APPDATA%\Autodesk\Revit\Addins\2023\TrichesMEP.Hidro`. Configurações/logs ficam em `%APPDATA%\TrichesMEP.Hidro`; o perfil WebView2 em `%LOCALAPPDATA%\TrichesMEP.Hidro`. A aba aparece como **TrichesMEP Hidro**.

Estudos JSON existentes continuam compatíveis: o identificador de formato `TrichesMEP.EstudosPreliminares` foi mantido. Arquivos são abertos por escolha do usuário; preferências do plugin antigo não são sobrescritas.

O pacote e instalador PowerShell estão em `tools`. Pacotes locais de desenvolvimento não equivalem a uma versão homologada. Consulte [docs/VALIDACAO.md](docs/VALIDACAO.md) antes de instalar.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/empacotar.ps1 -Versao 0.1.0 -Desenvolvimento
# Depois da homologação, com Revit fechado:
powershell -NoProfile -ExecutionPolicy Bypass -File tools/instalar.ps1 -Versao 0.1.0_AAAAMMDD
```

Substitua `AAAAMMDD` pela data da pasta gerada. `-DotNet` no empacotador aceita o caminho de um SDK local. Para ensaiar a instalação em uma pasta separada, use `-Addins CAMINHO_TEMPORARIO`.

Com o Revit fechado, `-AtualizarLoader` permite atualizar o loader e migrar o manifesto `.addin` legado da R90 ou R91. Se o manifesto instalado tiver conteúdo personalizado, a instalação é interrompida antes de alterar o suplemento. A pasta de cada versão é imutável.

O instalador recusa pacotes cujo `manifesto.sha256` tenha caminho fora do padrão (`..`, `/`, `:`, raiz, espaço, nome começando ou terminando com ponto, nomes reservados como `NUL`), caminho repetido, extensão fora da lista (`.css .dll .html .json .md .mjs .png .ttf .txt .webp .woff2`) ou arquivo não listado. O empacotador aplica a mesma lista. Loader e `.addin` são gravados como `<nome>.novo`, conferidos e trocados de uma vez. Se o Revit estiver com o loader aberto, a troca falha e nada muda. Uma falha antes da troca de `current.txt` apaga a pasta de versão criada na execução e deixa a versão ativa como estava; loader e `.addin` já trocados ficam, servem a qualquer versão e são citados na mensagem (o instalador EXE restaura também esses dois).
