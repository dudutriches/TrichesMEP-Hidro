# Como contribuir com o TrichesMEP Hidro

## Relatar uma falha

Abra uma issue com o formulário **Relatar uma falha**. Identifique a versão realmente carregada na sessão pelo log do comando. O arquivo `current.txt` pode ter mudado depois da abertura do Revit. Compartilhe apenas o trecho necessário e substitua nomes, caminhos e identificadores do modelo por exemplos neutros.

## Preparar a alteração

Parta da `main` e abra um pull request com um objetivo por vez. Use `feat/*` para funcionalidades, `fix/*` para correções ou `codex/*` para trabalho assistido. Separe a formatação das mudanças de lógica.

- Mantenha os cálculos no Core, sem referências ao Revit. O add-in Hidro cuida da interface, das transações e das alterações no modelo. O Loader monta a faixa e encaminha os comandos sem depender do Core.
- Preserve os bytes dos arquivos protegidos em [`.gitattributes`](.gitattributes), inclusive as quebras de linha e o fim do arquivo. Confira com `git diff` se o editor alterou o manifesto, o instalador ou as entradas da regressão.
- Revise as atualizações semanais do Dependabot antes de integrar. Ao atualizar o WebView2, confira a versão no [empacotador](tools/empacotar.ps1) e no [teste do pacote](tests/ferramentas/empacotar.tests.ps1). Valide a DLL nativa x64 no pacote gerado.

## Verificar a interface

Use o Node.js indicado em `.nvmrc`. Na raiz, execute `npm ci --ignore-scripts`, depois `npm run lint:ui`, `npm run typecheck:ui` e `npm run test:ui`. O ESLint cobre a interface e os testes. O TypeScript confere os módulos da interface sem gerar código. Os testes com `node:test` também funcionam sem instalar as ferramentas de análise.

## Registrar as verificações

Execute [a verificação local](README.md#desenvolvimento) com `-SemRevit` e rode `git diff --check`. No pull request, registre os resultados e indique os testes que não pôde executar.

| Alteração | Evidência adicional |
|---|---|
| Cálculo ou geometria das redes | Execute a [comparação de regressão](tests/regressao/README.md) com a árvore limpa. Cole o `recibo.json` e explique as diferenças. Mantenha os casos de cliente e a saída do console fora do repositório. |
| Loader, interface ou comandos | Rode a verificação completa na estação com Revit 2023. Registre a versão carregada e o resultado dos [ensaios nativos](tests/nativo/LEIA-ME.md) em cópias de teste. Para a inspeção horizontal, cubra a subida autorizada, a manutenção da cota, o cancelamento e a reversão após falha. |
| Empacotamento ou instalação | [Instale em uma pasta de teste](docs/INSTALACAO.md#instalar-ou-atualizar) e confira o manifesto e a versão ativa. |

Se os testes do Core falharem no GitHub Actions, procure o artefato `falha-core-<tentativa>` na execução. O relatório `core.trx` fica disponível por sete dias quando o executor consegue gerá-lo.
