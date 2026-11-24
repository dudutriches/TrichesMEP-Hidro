# Preparação da retomada — Esc e apresentação do traçado

## Estado e autorização

Em 16/11/2026, a retomada encontrou a sessão Revit 2023 `73dc150500464bb89630c31d4411e75e`, PID `22084`, com fila vazia, mas janela principal indisponível. O documento ativo era de outro projeto do usuário, numa vista 3D, e Estudos Preliminares estava aberto. A captura retornou `window crop is outside captured monitor`.

O usuário orientou **continuar apenas a preparação no código**. Não foram enviados comandos à Ponte, teclado ou mouse. Nenhum documento foi ativado, fechado ou salvo. Esta preparação não é nova comprovação nativa do Esc nem da aparência.

A evidência nativa anterior permanece no relatório [R41](tracado-esgoto-a-ui-r41-20261116.md). A R41 corrigiu o Esc imediatamente após Confirmar pela barra; o Esc recebido exatamente durante a montagem e a apresentação interativa continuam pendentes.

## Observador passivo

`tests/nativo/TaskCommand.ObservarEscEsgotoA.cs` mantém os comandos `armar`, `estado` e `desarmar`, sem produzir entrada nem modificar a mensagem observada.

A nova instrumentação acrescenta o relógio `GetTickCount` aos registros e observa `ProgressChanged` e `FailuresProcessing` quando a sessão está efetivamente com `_montando=true` e `_ocupada=true`. A limpeza remove cada inscrição e o hook; um erro mantém a limpeza marcada como incompleta.

Critérios distintos:

- **Processado durante:** mensagem Esc observada pelo hook com as duas flags verdadeiras e `_cancelar` passando de falso para verdadeiro. É a prova estrita já prevista.
- **Enfileirado durante:** `MSG.time` dentro de um intervalo conservador delimitado por dois eventos nativos da mesma montagem, ambos com as duas flags verdadeiras. O hook pode retirar a mensagem depois; isso não conta como processamento durante.
- **Inconclusivo:** falta de eventos internos, buffer truncado, erros de observação, timestamps iguais ou próximos demais, sessão/montagem diferente ou ausência da mensagem Esc. Não promover esse caso a aprovação.

`GetTickCount` e `MSG.time` usam milissegundos desde a inicialização do Windows, com contador de 32 bits. Comparar por diferença modular `uint`, considerando apenas intervalos curtos, menores que `2^31` ms. Não comparar esses valores diretamente com `Stopwatch` ou UTC. Descartar casos a menos de 32 ms de qualquer limite do intervalo, para não atribuir precisão submilissegundo ao relógio.

O texto “Montando o ramal…” **não é um limite interno válido**: a barra é atualizada antes de `_montando=true`, incluindo trabalho de layout. Os eventos adicionais também não têm ocorrência garantida; não retardar o produto nem inserir `Sleep` ou bombeamento de mensagens para forçar um resultado.

## Linhas incompletas

O PNG nativo anterior, de 1600 × 720 px, mostra o ramal completo. A imagem entregue pelo CUA era JPEG de 950 × 506 px para a janela inteira. Essa diferença permite investigar redução de resolução e perda de arestas de 1 px, mas não identifica ainda em qual etapa a imagem foi reduzida.

Não houve leitura bem-sucedida dos bytes originais retornados por `getScreenshot()` nesta retomada. Portanto, **redução/captura permanece hipótese**, não causa confirmada. Geometria e conectividade corretas, isoladamente, não aprovam os pixels da interface.

Os harnesses visuais passam a usar os tubos estáveis `14350472`, `14350479` e `14350486` e listar os tubos posteriores à base `14350750`. Não dependem dos IDs temporários já desfeitos. Esses IDs posteriores identificam candidatos à inspeção, não comprovam por si só a autoria ou correção da montagem.

O diagnóstico e a exportação registram `ThinLinesOptions.AreThinLinesEnabled` e o retângulo da vista. Essa opção é somente lida. Com Linhas finas ativo, aumentar o peso de linha pode não alterar os pixels; esse ensaio negativo não descartaria a hipótese de redução. Nenhuma preferência global de gráficos será alterada por esses harnesses.

## Próxima execução autorizada no Revit

1. Conferir novamente disponibilidade, documentos abertos/modificados, fila e heartbeat. Usar exclusivamente a cópia de interação da bancada (`bancada.arquivoUi` em `local.json`), planta `14350430`. Não liberar a sessão fechando trabalho do usuário.
2. Registrar a base atual e confrontá-la com a base anterior: 29.867 IDs, 252 tubos, SHA dos IDs `1aa60337ed17463984012ffdbc5260cbde12b844e2e7580f6ead906caae5ecdd` e da rede `ab033c2bf1b70e2ee9f04e0ee3ddff29bd9e398398a9eff2c969962aa0d0e595`. Divergência exige diagnóstico antes de montar ou desfazer.
3. Iniciar pelo ribbon, selecionar origem, fixar rota e armar o observador **depois** do hook do produto. Usar recibos novos; preservar os anteriores.
4. Ensaiar um gesto real CUA, sem captura intermediária: destino já fixado, clique duplo de confirmação e Esc imediato. Conferir o que de fato chegou pelos registros; não presumir duração do clique nem repetir às cegas após erro de entrada.
5. Registrar quantidade de montagens, encerramento e os eventos; desarmar e exigir `limpezaCompleta=true`, zero erros. Verificar a cadeia física separadamente.
6. Para a aparência, obter captura CUA e PNG nativo da mesma vista e zoom, além do diagnóstico somente leitura. Inspecionar formato e dimensões dos bytes que o próprio CUA retornou. O tamanho do JPEG mostrado pelo chat não substitui essa leitura.
7. Desfazer apenas a montagem temporária identificada. Confirmar restauração da base, ausência de hooks/sessão e preservação dos demais documentos. Não salvar RVTs.

As DLLs preparadas offline precisam de identidade exclusiva ao serem carregadas no Revit. Não reutilizar uma DLL residente nem executar os harnesses durante o trabalho do usuário.

## Verificação offline desta preparação

Os três harnesses compilaram separadamente com C# 5, plataforma x64 e `/warnaserror+`, usando as referências locais do Revit 2023. O recibo é `.local/qa-preparacao-final/compilacao.json`; os logs e DLLs ficam na mesma pasta. Essa compilação não carregou as DLLs na Ponte e não comprova que os novos eventos ocorrerão durante uma montagem real.
