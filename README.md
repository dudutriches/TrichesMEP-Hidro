# TrichesMEP Hidro

Plugin independente para projeto hidrossanitário no **Revit 2023**, extraído das frentes de Hidro do TrichesMEP. Requer Windows, .NET Framework 4.8 e WebView2 Runtime.

## Funcionalidades

- **Ajuda → Tutorial** abre um guia ilustrado com 17 capítulos, disponível mesmo sem projeto aberto. Use as setas do teclado ou o índice para consultar cada comando enquanto trabalha. O tutorial retoma o último capítulo lido no perfil local. [Uso e manutenção](docs/TUTORIAL.md)
- **One Click Modelling** mostra as famílias e as conexões na vista do Revit. Ao selecionar os aparelhos, você pode incluir uma boca de destino por rede de esgoto, gordura e serviço. Pressione **Espaço** para comparar as posições da caixa, os joelhos, o comprimento dos ramais e a chegada ao coletor. **Detalhes** mostra as pendências de montagem e as interferências com vigas. Use **Esc** para encerrar. [Uso e critérios de projeto](docs/ONE-CLICK-MODELLING.md)
- **Estudos Preliminares** calcula população, consumo diário, reservatórios e resíduos. Permite revisar os ambientes do projeto e da arquitetura vinculada RVT/IFC, abrir estudos JSON e emitir memoriais em PDF com capa e logo Triches, sem quadro de ambientes.
- **Analisar Shafts** sugere lugares por aparelho e mostra até onde as prumadas descem retas. **Planejar transições do pavimento** compara andares de desvio e combina reservas individuais e compartilhadas. Se uma prumada ficar sem saída, o cálculo testa outros cantos no tipo. **Refinar soluções** permite comparar e aceitar ajustes de posição, bolsas e curvas sobre o plano calculado. **Buscar alternativas** procura outras posições para as prumadas presas na primeira laje e para as que o plano deixou sem desvio, e diz o aviso que cada uma traz. **Ver desvios em 3D** mostra os eixos e os volumes estimados das tubulações. A inserção grava apenas os shafts marcados. [Uso e limites](docs/ANALISAR-SHAFTS.md)
- **Diagnóstico de redes** lê a rede conectada aos tubos selecionados e gera um relatório com premissas revisáveis, sem alterar o modelo. O botão saiu da faixa na R86. [Registro da alteração](docs/VALIDACAO.md#faixa-compacta-sem-diagnóstico-na-r86)
- **Traçar Ramal** oferece prévia no cursor, alternativas a 45°, destino ajustável e continuação pela última ponta. O comando herda o DN, usa a declividade informada e pede confirmação antes de criar o ramal. [Uso e limites](docs/TRACADO-INTERATIVO.md)
- **Ferramentas MEP** reúne os comandos de conexão, ajuste e edição de tubulações no painel **Modelagem**. [Comandos e condições de uso](docs/FERRAMENTAS-MEP.md)
- **Criar Junções** reúne **Criar Inspeção Vertical**, **Criar Inspeção Horizontal** e **Junção Ortogonal a 45°** ao lado de **Ferramentas MEP**. [Como usar os comandos](docs/FERRAMENTAS-MEP.md#criar-junções)

## Estrutura do repositório

| Pasta | Conteúdo |
|---|---|
| [`src/`](src/) | Add-in do Revit, Core de cálculo e geometria, Loader e interface de Estudos. |
| [`tests/`](tests/) | Testes .NET, JavaScript e PowerShell, além dos ensaios nativos. |
| [`tools/`](tools/) | Verificação local, geração de ícones, empacotamento e instalação. |
| [`familias/`](familias/) | Especificação e construtor da família de shaft, fora do add-in. |
| [`docs/`](docs/) | Guias de uso, instalação e homologação, com evidências de validação. |
| [`licencas/`](licencas/) | Licenças incluídas no pacote. |
| [`.github/`](.github/) | Fluxo de verificação do GitHub Actions. |

A `main` é a base estável. Abra branches `feat/*` para funcionalidades e `fix/*` para correções, com integração por pull request. A extração preservou as branches do TrichesMEP original. O Hidro funciona de forma independente de Furações e SPDA. [Origem e separação](docs/ORIGEM.md) · [Histórico de mudanças](CHANGELOG.md)

## Desenvolvimento

Leia o [Protocolo de Engenharia Triches](docs/PROTOCOLO-DE-ENGENHARIA.md) antes de alterar ou revisar o Hidro. [Codex](AGENTS.md) e [Claude](CLAUDE.md) usam o mesmo documento. Para reproduzir as verificações técnicas de um PR, acrescente `-RaizBase ..\hidro-base` aos comandos abaixo e use uma cópia limpa da revisão de destino nessa pasta.

| Requisito | Uso |
|---|---|
| Windows 10 ou 11 x64 e Windows PowerShell 5.1 | Scripts de `tools/` e `tests/ferramentas/`. |
| SDK .NET 8 conforme [`global.json`](global.json) | Compilação para .NET Framework 4.8 sem exigir o Developer Pack. |
| Node.js 24 ou superior | Testes da interface com `node:test`. |
| Referências locais licenciadas do Revit 2023 | Compilação e testes do add-in e do Loader. |
| WebView2 Runtime (Evergreen) | Janelas de Estudos Preliminares no Revit. |
| Inno Setup 6 (opcional) | Compilar e ensaiar o instalador na verificação completa. |

Na raiz do repositório, use o [verificador local](tools/verificar.ps1) antes de integrar alterações.

```powershell
# Verificação sem as referências do Revit
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\verificar.ps1 -SemRevit

# Solução completa, com as referências locais do Revit 2023
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\verificar.ps1
```

Se o SDK 8 estiver fora do PATH, passe `-DotNet 'C:\caminho\dotnet.exe'`. Se as referências licenciadas estiverem fora da pasta padrão do Revit 2023, defina `$env:RevitDir = 'C:\caminho\do\Revit 2023'` antes de rodar a verificação completa.

O verificador e o CI conferem em modo estrito, com o TypeScript 5.9.3 pelo `npx`, o JavaScript dos Estudos Preliminares, incluindo cálculos, telas, memoriais e mensagens com o Revit. O [tsconfig.json](tsconfig.json) inclui todos os módulos `.mjs` da pasta e suas dependências. Use JSDoc e `// @ts-check` nos novos módulos. O TypeScript roda no desenvolvimento e no CI, sem gerar arquivos para o plugin; a primeira execução baixa o pacote.

O [CI](.github/workflows/verificar.yml) usa esse mesmo verificador. Ele compila e testa o Core, compila as redes de regressão, executa os testes da interface, verifica os scripts, a instalação e o empacotamento com arquivos simulados e confere a especificação da família de shaft com o construtor. Nos PRs, compara também os layouts públicos, os ciclos entre namespaces, as cópias de métodos, a complexidade real dos legados e a API compilada do Core com a base de destino. Alterações de referências exigem [aprovação específica](docs/PROTOCOLO-DE-ENGENHARIA.md#referências-protegidas).

- A [revisão de arquitetura](tests/arquitetura/README.md) examina os três projetos, mede a complexidade e sinaliza dependências indevidas. O GitHub também agenda uma revisão para o dia 1 de cada mês.
- O [contrato da API](tests/api-publica/README.md) verifica as assinaturas do Core. A verificação local completa inclui as DLLs do Loader e do add-in. Nos pull requests, o CI também detecta remoções nos três contratos já publicados na branch de destino.
- O [ensaio de roteamento](tests/desempenho/README.md) mede dois cenários do One Click. Nos pull requests, reprova aumentos da mediana que superem 35% e 2 ms ao mesmo tempo em relação ao Core de destino. Quando as DLLs são idênticas, mede uma só vez. Para comparar localmente, passe `-CoreReferencia 'C:\caminho\TrichesMEP.Hidro.Core.dll'` ao verificador. Sem a referência, ele registra os tempos.

O modo completo também compila e testa o Loader e o add-in. Os testes do add-in rodam fora do Revit e verificam os nomes usados pelo harness nativo, os comandos de `faixa.json` e os enums da API referenciados pelo Core. O `xunit.runner.json` mantém os testes no domínio padrão do processo, onde a API do Revit carrega.

O verificador completo compila a sonda de integração, a [sonda do Analisar Shafts](tests/nativo/shafts/LEIA-ME.md) e o [construtor da família de shaft](familias/desenvolvimento/LEIA-ME.md). Com o Inno Setup 6 na máquina, também gera um [instalador de ensaio](tests/ferramentas/instalador.tests.ps1) e o testa em perfis temporários, o que leva cerca de cinco minutos. Sem o Inno, o resumo mostra a etapa como PULADA. O resumo também conta os testes pulados e diz quais foram.

Para executar os [cinco casos da sonda de integração dentro do Revit 2023](tests/nativo/LEIA-ME.md#integração-das-ferramentas-mep-sem-modelo-de-bancada), use a PonteRevit com o Revit na tela inicial e sem projeto aberto. O ensaio cria um documento em memória e o fecha sem salvar.

Execute também a comparação de regressão na estação quando a mudança afetar as redes. Para os ensaios dentro do Revit, siga a matriz de homologação. [Redes de regressão](tests/regressao/README.md) · [Homologação](docs/HOMOLOGACAO.md)

## Instalação e dados

Baixe o **EXE para Windows x64** na [última versão do Hidro](https://github.com/dudutriches/TrichesMEP-Hidro/releases/latest). Confira o SHA-256 do arquivo, salve os projetos, feche o Revit e execute o assistente na conta do Windows que usa o Revit 2023. O EXE não tem assinatura digital: se o Windows abrir uma tela azul, veja [como conferir o arquivo, continuar por **Mais informações** e quando parar](docs/INSTALACAO.md#conferir-o-exe-e-passar-pelo-aviso-do-windows). Clique em **Instalar**. Se faltar o Microsoft Edge WebView2, será preciso acesso à internet. Reabra o Revit e confira a aba **TrichesMEP Hidro**.

O suplemento usa `%APPDATA%\Autodesk\Revit\Addins\2023\TrichesMEP.Hidro`. As configurações e os logs ficam em `%APPDATA%\TrichesMEP.Hidro`, e o perfil WebView2 em `%LOCALAPPDATA%\TrichesMEP.Hidro`.

Para gerar um pacote de distribuição, use um checkout limpo de um commit da `origin/main`. No exemplo, substitua a versão e a data pelos valores da pasta gerada. Após a homologação, feche o Revit para instalar.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\empacotar.ps1 -Versao 1.0.5
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\instalar.ps1 -Versao 1.0.5_AAAAMMDD -AtualizarLoader
```

[Empacotamento, instalação de teste e reversão](docs/INSTALACAO.md).
