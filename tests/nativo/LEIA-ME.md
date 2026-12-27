# Ensaios nativos do TrichesMEP Hidro

## Integração das ferramentas MEP sem modelo de bancada

O ensaio em `integracao` usa a API do Revit 2023. Ele cria um projeto métrico em memória, desenha três tubos e exercita as operações **Conectar** e **Conectar e alinhar** do Hidro. Confere as posições, as extremidades livres e as ligações físicas pela API. Depois exclui o tubo central e provoca uma exceção para verificar se o Hidro restaura a rede. Ao final, reverte o grupo de transações, compara o inventário de instâncias e fecha o projeto sem salvar.

Na raiz do repositório, gere o build Release e execute o script. A opção `-SomenteCompilar` usa as DLLs do Revit instalado e o compilador do .NET Framework, sem chamar a Ponte.

```powershell
dotnet build .\src\TrichesMEP.Hidro\TrichesMEP.Hidro.csproj -c Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\nativo\integracao\testar.ps1 -SomenteCompilar
```

Para executar os testes, deixe o Revit 2023 ocioso, na tela inicial, com a PonteRevit ativa e sem documento aberto. Informe a pasta de `send.ps1` autorizada pela Ponte a executar DLLs em subpastas.

```powershell
$ponte = 'C:\caminho\PonteRevit'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\nativo\integracao\testar.ps1 -Ponte $ponte
```

O script incorpora `TrichesMEP.Hidro.dll` e `TrichesMEP.Hidro.Core.dll` de `src\TrichesMEP.Hidro\bin\Release\net48` em uma sonda nova a cada execução. Use `-PastaBuild` para outro diretório e `-PastaRevit` para uma instalação fora do local padrão. A sonda roda em `hidro-<id>` sob a pasta da Ponte. A instalação do Hidro permanece intacta.

O script falha se a Ponte recusar o pedido, o ensaio lançar uma exceção ou o recibo não confirmar os cinco casos. O recibo fica em `.local\ensaios-revit\integracao\<id>\recibo.json` e inclui, em caso de sucesso, a versão do Revit e os identificadores de compilação (MVID) do Hidro e do Core. Se o prazo expirar durante o ensaio, consulte o pedido com `& "$ponte\send.ps1" -Status <id-do-pedido> -AsJson` antes de repetir.

Após a confirmação de sucesso, `integracao/enviar.ps1` confere o identificador da sonda, os caminhos e o SHA-256 da cópia. Remove apenas a DLL que enviou e a pasta dessa execução se estiver vazia. Arquivos vizinhos, pastas de outros ensaios, a DLL local e o recibo permanecem intactos. Uma falha, um recibo divergente, um prazo expirado ou alterações na cópia ou na pasta interrompem a limpeza.

O verificador inclui 11 casos com uma Ponte simulada. Para conferir a limpeza isoladamente no Windows PowerShell 5.1, sem abrir o Revit, execute

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\nativo\integracao\limpeza.tests.ps1
```

## Analisar Shafts

A sonda de [shafts](shafts/LEIA-ME.md) confere a leitura do pavimento e a inserção dos shafts em projetos criados na hora, sem modelo de bancada. Só vai ao Revit com a autorização do usuário.

## Traçar Ramal

Harness que exercita o Traçar Ramal dentro do Revit 2023: lê o estado da sessão interativa, envia mouse e teclado reais e confere o modelo antes e depois. Não roda no CI. Depende de um Revit aberto, da Ponte (add-in local que executa DLLs de comando no Revit) e de uma cópia própria de um modelo de ensaio.

Os testes automáticos ficam em `tests\TrichesMEP.Hidro.Core.Tests`, `tests\TrichesMEP.Hidro.Loader.Tests`, `tests\TrichesMEP.Hidro.Tests`, `tests\ui` e `tests\ferramentas`. Este harness cobre o que eles não alcançam: DPI, foco, cursor, famílias de conexão, Desfazer e Refazer.

## O que está aqui e o que fica fora do git

| Versionado nesta pasta | Função |
|---|---|
| `TaskCommand.Robustez.cs`, `QaCommon.cs` | Comando que a Ponte executa no Revit. Cada pedido tem um modo (`estado`, `iniciar`, `fixar`, `pedir`, `tecla`, `editar` e outros, descritos no fonte). |
| `contrato-do-produto.txt` | O que os fontes e os scripts do harness alcançam no produto pelo nome: membros por reflexão, trechos de mensagem e chaves do retrato da sessão. `tests\TrichesMEP.Hidro.Tests` confere a lista contra o plugin compilado, os fontes de `src` e o próprio harness, sem o Revit aberto. |
| `compilar.ps1` | Compila uma revisão nova do harness e grava a DLL na pasta de execução. |
| `ponte.ps1` | Envia um pedido e guarda o recibo. Não injeta entrada. |
| `entrada.ps1` | Mouse e teclado reais (SendInput) em pixels físicos. Exige `-Recibo` e grava `<recibo>.entrada.txt` a cada uso, antes do primeiro evento; o log entra no fim. Recusa Esc. |
| `passo.ps1`, `ligar.ps1` | Passos compostos: entrada, pedido opcional e leitura do estado. |
| `gerar-evidencia.py` | Gera o resumo `docs\testes\tracado-robustez-*.json` com nome e SHA-256 dos recibos. |
| `Local.ps1`, `local.exemplo.json` | Leitura da configuração da máquina e o modelo dela. |
| `testar-offline.ps1` | Confere os scripts sem pedido à Ponte e sem evento de mouse ou teclado: Ponte e entrada falsas numa pasta temporária. Sai com o número de falhas. Os casos que pedem o PID do Revit são pulados se não houver um único Revit aberto. |
| `bancada-esgoto-a.ps1`, `observar-esc-esgoto-a.ps1`, `TaskCommand.*EsgotoA.cs` | Bancada de ensaios numa cópia QA de outro projeto e observador passivo do Esc. Guia em [BANCADA-ESGOTO-A.md](BANCADA-ESGOTO-A.md). Os nomes do projeto e das famílias de terceiros vêm da seção `bancada` de `local.json`. |

Ficam fora do git, na pasta `.local\ensaios-revit` do clone principal (o `.gitignore` ignora `.local/`):

- `local.json`: configuração da máquina;
- `robustez\recibos\`: um arquivo por passo de ensaio, com inventários e caminhos locais;
- `robustez\logs\`: log do plugin nas sessões abertas pelo harness.

As DLLs compiladas, o `pedido.json` e as cópias do modelo ficam na pasta de execução, que precisa ser uma das pastas de onde a Ponte aceita executar.

## Preparar uma máquina

1. Copie `local.exemplo.json` para `.local\ensaios-revit\local.json`, no clone principal, e preencha:
   - `ponte`: pasta da Ponte, onde está o `send.ps1`;
   - `execucao`: pasta de execução do harness, que não pode ser a raiz de uma unidade. Dentro dela ficam `robustez\` (DLLs e `pedido.json`) e as cópias do modelo, com nomes fixos no harness: `tracado-interativo\Hidro-Tracado-Interativo-QA.rvt` e, só para os pedidos com `"doc":"qa2"`, `robustez\Hidro-Robustez-QA2.rvt`;
   - `vistaId`: ID da planta de piso de ensaio na cópia do modelo;
   - `tuboDeReferencia`: ID de um tubo sanitário da cópia, usado como amostra de tipo e sistema;
   - `modelos` (opcional): cópias QA de outros projetos, por nome, para ensaiar outros tipos de tubo e conexão. Exemplo: `"modelos": {"esgoto-a": {"arquivo": "modelos\\esgoto-a\\Esgoto-A-QA.rvt", "vistaId": 0, "tuboDeReferencia": 0}}`. O arquivo é um `.rvt` relativo a `execucao`, sem `..`; o nome `qa2` é reservado. Com `vistaId` 0, o modo `abrir` lista as plantas; preencha os dois IDs e compile uma revisão nova.
2. Copie o modelo de ensaio para `<execucao>\tracado-interativo\Hidro-Tracado-Interativo-QA.rvt`.
3. Rode `compilar.ps1 -Revisao R1`. Ele cria `<execucao>\robustez` se faltar. Os valores de `local.json` entram na DLL: ela recusa rodar em outra pasta de execução.
4. Abra no Revit 2023 a cópia do modelo e a planta de ensaio.

Numa janela comum do PowerShell a política de execução pode recusar os scripts; abra com `powershell -ExecutionPolicy Bypass`.

## Uso

```powershell
& .\ponte.ps1 -Pedido '{"modo":"estado"}' -Recibo 'nome-do-recibo'
& .\passo.ps1 -Recibo 'prefixo' -Passos 'frente; move 1500 900; clique; espera 600'
& .\compilar.ps1 -Revisao R19
& .\testar-offline.ps1
python gerar-evidencia.py ..\..\docs\testes\tracado-robustez-<pacote>-<data>.json
```

- O nome do recibo aceita letras, dígitos e hífen, e não pode se repetir. `passo.ps1` e `entrada.ps1` conferem isso antes de mandar a entrada real.
- `ligar.ps1` para antes do clique e do Enter se a leitura do estado ou o início da sessão falhar, se um passo de entrada abortar ou se o clique não fixar o destino na QA.
- Sem `-Processo`, a entrada vai para o único Revit aberto; com mais de um aberto, informe o PID.
- `entrada.ps1` confere, antes de cada evento, que a janela em primeiro plano é do Revit; antes de um clique, que a janela sob o cursor também é. Se não for, aborta e solta botões e teclas.
- O harness lê a versão instalada do plugin a cada pedido. Encerre a sessão do traçado antes de instalar outro pacote. Ele só serve aos pacotes que têm os nomes de `contrato-do-produto.txt`: para ensaiar um pacote anterior a uma mudança do contrato, use o harness do commit desse pacote.
- Pedidos para um modelo de `local.json` levam `"doc":"<nome>"`; `passo.ps1` e `ligar.ps1` aceitam `-Doc <nome>` (no `-Pedido` de `passo.ps1`, o `doc` vai no próprio pedido). O modo `abrir` com a cópia de um modelo ainda fechada descarrega os vínculos RVT, IFC e CAD, porque os caminhos são do projeto original: grava isso na TransmissionData do arquivo e o marca como transmitido. Abra essas cópias só pelo `abrir`. Aberta à mão, a cópia carrega os vínculos do projeto original; nesse caso, feche sem salvar e repita o `abrir`.

## Regras dos ensaios

### Regressão: Ajustar destino no mesmo pixel

Na R39, em 16/11/2026, a correção de 15/11 foi comprovada por chamadas API síncronas dentro do Revit (`regressaoCursor`, recibo 006). O roteiro abaixo, com o gesto completo por mouse, continua pendente. Usar somente uma cópia QA, sem salvar; guardar os recibos de entrada e os estados do harness.

1. Iniciar a prévia com uma ponta de destino compatível. Posicionar o cursor em **A**, perto dessa ponta, mas sem coincidir com ela. Registrar as coordenadas de tela de A; conferir o anel de captura e o destino na ponta.
2. Clicar com o botão direito em A. O destino deve ficar fixado no ponto livre, sem captura. Conferir que nenhum elemento foi criado.
3. Acionar **Ajustar destino** e devolver o cursor exatamente às coordenadas de A, sem mudar o zoom. O anel e o destino na ponta devem reaparecer antes de qualquer clique.
4. Clicar com o botão esquerdo em A. O destino fixado deve coincidir com a prévia capturada do passo 3; nenhum elemento deve ser criado por esse primeiro clique.
5. Encerrar sem confirmar. IDs, rede e documentos devem permanecer iguais ao estado anterior ao ensaio.

A versão anterior podia manter o ponto livre do passo 2 no passo 3, porque comparava A com o cursor armazenado antes do botão direito. O clique seguinte recalculava a captura e mudava o destino mostrado. Este caso não comprova a continuação após montar. Os ensaios separados de clique/Enter/botão, ligação que encerra, nova tentativa após falha e Desfazer por montagem foram executados na R39; veja [resultados e limites](../../docs/testes/tracado-robustez-r39-20261116.md).

O harness oferece `{"modo":"regressaoCursor","pixels":[x,y],"tuboAlvo":ID}` e `{"modo":"pedidoDuplo","pixels":[x1,y1,x2,y2]}`. Exigem QA ativa, sessão móvel livre e pixels dentro da planta. Chamam os métodos reais sem alterar campos da sessão e encerram sem montar, comparando inventário/rede. O primeiro exige uma captura compatível perto do pixel, sem coincidir com ele. O segundo cobre apenas dois `PedirPelaVista` antes de `ProcessarAcao`: não percorre a política de entrada ou mensagens Windows e não executa o controle com o segundo pedido depois do primeiro processado.

Validação R39: 496 testes offline (361 Core, 48 Loader, 87 interface), 33 recibos nativos e 17 comparações exatas de inventário/rede. Ainda faltam o gesto físico acima, clique triplo, Esc no instante exato da montagem e o caminho de mensagens dos pedidos pendentes. O relatório distingue a entrada UI das chamadas API e registra a observação de foco após arrastar a barra sem classificá-la como defeito confirmado.

### Preservação e entrada

- As cópias nunca são salvas. O cabeçalho de `TaskCommand.Robustez.cs` diz quais modos alteram a cópia aberta; os que agem na sessão recusam uma sessão que não seja de uma das cópias. O `abrir` de um modelo de `local.json` com a cópia fechada grava no arquivo só a TransmissionData (vínculos descarregados e marca de transmitido). `fecharAtivo` recusa a QA2 modificada, para o Fechar nativo não pedir para salvar.
- Documentos do usuário não são fechados nem alterados. O harness não confere isso sozinho: os recibos não dizem se um documento foi salvo.
- Esc não é enviado por teclado sintético global: vai por mensagem na fila da thread do Revit (modo `tecla`). `entrada.ps1` recusa a tecla 27 e qualquer VK fora de 1 a 254, que o SendInput truncaria (65563 viraria Esc).
- Os recibos trazem inventários e caminhos da máquina. Por isso ficam fora do repositório; a documentação cita só nome e SHA-256.

### Caixa sifonada na prévia de One Click Modelling

Abra uma planta da cópia `Urbita-Botao-R54-QA.rvt`, localizada em uma pasta `qa-hidro-*`, no Revit 2023 com a PonteRevit disponível. A bancada usa a bacia 14207197 e a caixa 14129775. Ela cria quatro paredes e cópias das peças, calcula os dois lados em relação à frente da bacia e desfaz a transação antes de desenhar a prévia.

Em `tests/nativo`, configure `$build` com a pasta das DLLs do Core e do add-in, `$ponte` com a pasta do `send.ps1` e `$qa` com uma pasta de execução autorizada pela ponte.

```powershell
$bancada = './one-click-modelling/vista/rodar.ps1'
$local = @{ PastaBuild = $build; Ponte = $ponte; PastaQa = $qa }
& $bancada @local -Acao abrir
& $bancada @local -Acao estado
```

Com a vista em foco, pressione **Espaço** e consulte `estado` após o redesenho. Confira o nome, o índice, o centro da caixa e os triângulos desenhados na passagem transparente para os lados direito e esquerdo. A ação `abrir3d` repete a visualização em uma vista ortográfica. Pressione **Esc**, confirme `ativa=false` com `estado` e execute `& $bancada @local -Acao fechar` para restaurar vista, enquadramento e seleção. A ação `proxima` alterna a proposta pela API para ensaios automatizados; o ensaio do teclado usa a tecla física.

As chamadas usam a mesma sonda e guardam os recibos em `$qa/vista-*/recibos`. A ação `compilar` prepara a sonda sem chamar o Revit. Ao interromper a sequência, retome com a mesma `PastaQa` e finalize com `fechar`.

## Junção ortogonal e inspeções vertical e horizontal

Em uma sessão do Revit 2023 com a Ponte ativa, use um RVT de bancada cujas preferências de roteamento incluam a junção, o joelho e o tampão do ensaio. Execute a partir de `tests/nativo`. Os scripts abrem uma cópia temporária do RVT. Informe uma pasta de execução aceita pela Ponte e um caminho de recibo JSON para cada bancada.

```powershell
$parametros = @{ ModeloBase = $rvt; PastaBuild = $build; PastaQa = $qa; Ponte = $ponte }
& ./juncao-ortogonal/rodar.ps1 @parametros -TuboReferencia $idTubo -Evidencia (Join-Path $qa 'ortogonal.json')
& ./inspecao-pe-coluna/rodar.ps1 @parametros -Evidencia (Join-Path $qa 'inspecao.json')
& ./inspecao-pe-coluna/rodar.ps1 @parametros -Horizontal -Evidencia (Join-Path $qa 'inspecao-horizontal.json')
```

Na junção ortogonal, o tubo de referência fornece tipo, sistema e nível para os casos DN 100. Ao mudar de catálogo, ajuste a altura e os comprimentos de ensaio indicados no script. Para comparar a inspeção com uma montagem manual, mantenha o modelo de referência aberto e informe em `-Pares` os IDs da coluna e do coletor de cada uma das duas redes de teste, seguidos dos dois IDs da montagem manual.
