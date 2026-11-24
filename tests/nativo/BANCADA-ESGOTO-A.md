# Bancada do esgoto-a — execução nativa controlada

Executor: `tests/nativo/bancada-esgoto-a.ps1`. Ele usa `Local.ps1` e a seção `bancada` de `.local/ensaios-revit/local.json` (modelo em `local.exemplo.json`): a pasta aceita é `execucao\<bancada.pasta>` e o RVT esperado pelos harnesses é `<bancada.arquivo>`. O nome do projeto de origem e os nomes das famílias e dos parâmetros de terceiros ficam só nessa configuração, fora do repositório; aqui o projeto aparece como `esgoto-a`. Disponibilize essa cópia QA no Revit 2023 e confira a Ponte, a sessão livre e os documentos abertos antes de enviar comandos.

Cada chamada compila uma DLL exclusiva, com C# 5, `QaCommon.cs` e as constantes locais de `Get-FonteLocalBancada` (`Local.ps1`). A DLL, o log de compilação e a cópia do pedido ficam em `<bancada.pasta>\execucoes\<timestamp-guid>`. A Ponte recebe um pedido por vez, com espera máxima de 55 segundos. O executor não usa entrada de teclado/mouse nem muda o documento ativo por conta própria.

## Fluxo

Execute a partir da raiz do clone; use um nome de recibo novo em cada chamada:

```powershell
& .\tests\nativo\bancada-esgoto-a.ps1 -Acao inventario -Recibo rodada-001-inventario.json
& .\tests\nativo\bancada-esgoto-a.ps1 -Acao montar -Recibo rodada-002-montagem.json
& .\tests\nativo\bancada-esgoto-a.ps1 -Acao salvar -Recibo rodada-003-salvar.json
& .\tests\nativo\bancada-esgoto-a.ps1 -Acao exportar -Recibo rodada-004-imagens.json
& .\tests\nativo\bancada-esgoto-a.ps1 -Acao ensaiar -Posto 1 -Recibo rodada-005-posto-01.json
& .\tests\nativo\bancada-esgoto-a.ps1 -Acao apresentar -Recibo rodada-016-apresentacao.json
```

| Ação | Harness | Escopo |
|---|---|---|
| `inventario` | `TaskCommand.BancadaEsgotoA.cs` | Leitura da cópia QA, famílias, conectores, tubos e roteamento. |
| `montar` | `TaskCommand.MontarBancadaEsgotoA.cs` | Monta a bancada na cópia QA e grava o manifesto; não salva o RVT. |
| `salvar` | `TaskCommand.MontarBancadaEsgotoA.cs` | Salvamento separado da cópia QA exata. |
| `exportar` | `TaskCommand.MontarBancadaEsgotoA.cs` | Exporta imagens nativas, sem sobrescrever arquivos anteriores. |
| `apresentar` | `TaskCommand.MontarBancadaEsgotoA.cs` | Ativa o parâmetro de geometria 3D da família (`bancada.parametroGeometria3d`) somente no WC copiado, cria duas vistas 3D de detalhe e exporta PNGs com prefixo `imagens\amostras-r01`, sem sobrescrever. Não salva o RVT. |
| `ensaiar` | `TaskCommand.TestarBancadaEsgotoA.cs` | Um posto entre 1 e 10 por chamada, com reversão do grupo de teste e verificação da integridade. |

`-Posto` é obrigatório para `ensaiar` e não se aplica às demais ações. Avalie cada resultado antes de avançar; o executor não faz lote nem repete falhas automaticamente. Após `apresentar`, use `salvar` com outro recibo se quiser persistir as vistas e a alteração visual da cópia QA.

Fora do executor ficam dois harnesses da cópia de interação: `TaskCommand.DiagnosticoVisualEsgotoA.cs`, diagnóstico somente leitura da vista, e `TaskCommand.ExportarVistaEsgotoA.cs`, exportação da região visível. São compilados à parte, em C# 5, com `QaCommon.cs` e a fonte de `Get-FonteLocalBancada`, e a raiz do pedido é `execucao\<bancada.pastaUi>`. O observador do Esc tem executor próprio, `observar-esc-esgoto-a.ps1`, com as ações `armar`, `estado` e `desarmar` e os recibos em `.local/ensaios-revit/observador-esc/recibos`; ele não gera entrada.

## Recibos e interpretação

Os recibos ficam em `.local/ensaios-revit/<bancada.pasta>/recibos`, junto à configuração efetivamente encontrada por `Local.ps1`. O arquivo é reservado com `CreateNew`: um recibo anterior nunca é sobrescrito. Falhas posteriores à reserva também são registradas, incluindo compilação, retorno bruto da Ponte, hashes das fontes/DLL e resultado do harness. Nome inválido, configuração inacessível ou recibo já existente falham antes dessa reserva; não autorizam substituir outro arquivo.

O sucesso exige **`status=complete` e `ok=true` booleano no JSON do harness**. `status=complete` com `ok=false` é falha e produz erro no PowerShell após gravar o recibo. Em `ensaiar`, `ok` informa execução/integridade; **`aprovado=false` reprova o critério do posto e também encerra o processo com erro, após gravar o recibo**, mesmo quando `ok=true`. O resultado preserva `ok=true`, `aprovado=false` e `erroCriterio`, sem confundir reprovação com falha de integridade.

`executor.lock` impede que uma segunda chamada troque `pedido.json` durante a primeira. Timeout sem resposta final conserva o bloqueio: confira a fila e o resultado tardio na Ponte antes de qualquer nova chamada. Não remova o bloqueio nem repita uma mutação enquanto o destino do pedido estiver indefinido.

Se `montar` falhar por I/O ao gravar `bancada-manifest.json` **depois do commit**, a bancada pode já existir em memória. **Não repita a montagem.** O recibo conserva o manifesto completo em `resultado.manifesto` e o caminho previsto em `resultado.manifestoArquivo`. Confira documento, IDs, vistas e nível contra esse conteúdo; preserve qualquer arquivo parcial ou conflitante. Depois de resolver a falha de I/O, recupere o manifesto desse payload no caminho QA exato, sem sobrescrever silenciosamente um manifesto existente. Só prossiga para salvar ou ensaiar após conferir a correspondência. Essa recuperação é manual; o executor não tenta nova montagem nem salvamento automático.

## Limites de prova

Este executor prepara e registra ensaios; sua existência ou compilação não comprova aprovação nativa. Os resultados reais ficam no [relatório de 16/11/2026](../../docs/testes/bancada-esgoto-a-20261116.md). Os harnesses de ensaio verificam comportamento pela API; não substituem prova do gesto físico, prévia ao cursor ou interação de plugins de terceiros. O modo `apresentar` é uma preparação visual; suas exportações também precisam ser conferidas.
