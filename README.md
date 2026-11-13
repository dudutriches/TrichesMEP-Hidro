# TrichesMEP Hidro

Plugin independente para projeto hidrossanitário no **Revit 2023**, extraído das frentes de Hidro do TrichesMEP. Requer Windows, .NET Framework 4.8 e WebView2 Runtime.

## Funcionalidades

- **Estudos Preliminares:** população, consumo diário, reservatórios e resíduos; leitura revisável dos ambientes do próprio projeto e da arquitetura vinculada RVT/IFC; arquivos externos JSON e memoriais em PDF. Mantém capa e logo Triches, sem quadro de ambientes.
- **Diagnóstico de redes:** leitura da rede conectada aos tubos selecionados, premissas revisáveis e relatório. Não altera o modelo.
- **Traçar Ramal:** traçado interativo na branch `feat/tracado-interativo`, com prévia no cursor, alternativas a 45°, destino ajustável e continuação pela última ponta. DN herdado, declividade informada e confirmação antes da criação. Consulte [uso e limites](docs/TRACADO-INTERATIVO.md).

## Organização

| Branch | Conteúdo |
|---|---|
| `main` | Estudos Preliminares, diagnóstico e infraestrutura independente |
| `feat/tracar-ramal` | Base da main mais o protótipo de modelagem |
| `feat/hidro-revit-qa` | Leitura do projeto atual e refinamento da interface de Estudos |
| `feat/tracado-interativo` | Base de QA mais a evolução interativa do Traçar Ramal |

As branches do repositório TrichesMEP foram preservadas. A origem dos módulos está em [docs/ORIGEM.md](docs/ORIGEM.md). Não há dependência de execução dos plugins Furações ou SPDA.

## Desenvolvimento

Instale o SDK .NET 8 e Node.js. Para compilar o add-in e o Loader, instale também o Revit 2023 ou informe `-p:RevitDir=CAMINHO` com as referências licenciadas locais. As DLLs do Revit não são distribuídas neste repositório.

```powershell
dotnet build TrichesMEP.Hidro.sln -c Release
dotnet test TrichesMEP.Hidro.sln -c Release --no-build
node --test "tests/ui/*.test.mjs"
```

O CI executa Core e interface. A compilação completa, testes do Loader e ensaios no Revit dependem do ambiente local.

## Instalação e dados

A instalação usa `TrichesMEP.Hidro.addin`, um AddInId exclusivo e `%APPDATA%\Autodesk\Revit\Addins\2023\TrichesMEP.Hidro`. Configurações/logs ficam em `%APPDATA%\TrichesMEP.Hidro`; o perfil WebView2 em `%LOCALAPPDATA%\TrichesMEP.Hidro`. A aba aparece como **TrichesMEP Hidro**.

Estudos JSON existentes continuam compatíveis: o identificador de formato `TrichesMEP.EstudosPreliminares` foi mantido. Arquivos são abertos por escolha do usuário; preferências do plugin antigo não são sobrescritas.

O pacote e instalador PowerShell estão em `tools`. Pacotes locais de desenvolvimento não equivalem a uma versão homologada. Consulte [docs/VALIDACAO.md](docs/VALIDACAO.md) antes de instalar.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/empacotar.ps1 -Versao 0.1.0 -Desenvolvimento
# Depois da homologação, com Revit fechado:
powershell -NoProfile -ExecutionPolicy Bypass -File tools/instalar.ps1 -Versao 0.1.0_AAAAMMDD
```

Substitua `AAAAMMDD` pela data da pasta gerada. `-DotNet` no empacotador aceita o caminho de um SDK local. Para ensaiar instalação sem alterar o Revit, use `-Addins CAMINHO_TEMPORARIO`. A opção `-AtualizarLoader` só é necessária quando o loader já instalado tem bytes diferentes; feche o Revit antes de usá-la. A pasta de cada versão é imutável.
