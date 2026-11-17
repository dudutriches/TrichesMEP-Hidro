# Estudos Preliminares — arquitetura e população

## Pedido e implementação

O usuário pediu uma seção Arquitetura com apenas um seletor, população calculada pela leitura do modelo ou informada manualmente, destaque azul nos valores calculados e duas abas: **População e reservatórios** e **Resíduos sólidos**. Também determinou continuar somente no código enquanto o Revit está em uso.

A alteração reutiliza o WebView2, o coletor e os critérios existentes. Arquitetura contém uma origem por vez, incluindo Projeto atual e vínculos. Identificação e Arquitetura são compartilhadas entre as abas. A primeira reúne população, consumo diário e reservatórios; a segunda reúne resíduos, contentores e depósito. A leitura e a revisão detalhada ficam em um bloco comum retrátil, fora da seção Arquitetura, acessível pelas duas abas.

Trocar de aba muda a apresentação, preservando os dados e o resultado já calculado. A navegação lateral acompanha somente as seções visíveis. O resumo mostra os blocos e pendências da aba escolhida, mantendo avisos comuns sobre a leitura e indicando quando o estudo integrado ainda é preliminar. Os tipos de PDF existentes continuam integrado e resíduos; não foi criado um novo formato de memorial nesta alteração.

Valores derivados usam superfície azul suave, rótulo textual e apresentação não editável. A cor não é o único indicador. Valores manuais continuam editáveis. A redução de 15% da janela, capa, logo e estrutura dos memoriais permanecem.

## Regras dos dados

- Estudos novos começam em `populacao.modo = "modelo"`. A origem escolhida fica em `coleta.fonteSelecionadaId`.
- `populacao.manual = { pessoas, perCap }` tem campos inicialmente ausentes. No modo manual, a quantidade de pessoas e o consumo per capita alimentam efetivamente o cálculo de água, sem somar a população guardada do modelo.
- O campo antigo `adotadaAgua` continua informativo; não é reinterpretado silenciosamente. Arquivos sem `modo` mantêm o cálculo anterior até uma escolha explícita do usuário.
- Alternar modo ou origem não elimina ambientes, correções, parcelas ou valores manuais. O cálculo por modelo considera a origem selecionada. A consolidação mantém parcelas de dormitórios separadas por fonte, evitando misturar valores de arquiteturas diferentes.
- A estimativa reconhecida aparece antes da aplicação e revisão. Essa estimativa não modifica o estudo nem atribui `revisado=true`. Dados ausentes mostram “Não determinado”; leitura parcial indica pendências. GUIDs IFC repetidos não são somados na estimativa.
- Água e resíduos mantêm critérios separados. Informar população de água não transfere automaticamente o mesmo número para resíduos. Consumo adotado e reservatórios mantêm suas ações explícitas existentes.
- As contagens automáticas de resíduos usam a fonte selecionada. A primeira edição manual copia as quatro contagens efetivas antes de alterar o valor escolhido, evitando trazer totais ocultos de outra fonte. Memorial e tela usam as mesmas entradas efetivas; dados guardados aparecem como histórico, não como critérios adotados.

## Verificação e limite

Os ensaios de estado cobrem leitura sem mutação, estimativa parcial, ausência versus zero explícito, seleção de fonte, GUID repetido e consolidação separada por fonte. Os ensaios do serviço cobrem persistência do modo manual e reabertura de arquivo antigo sem migração silenciosa.

Verificação final offline:

- **128/128 testes Node**, incluindo 28 de interação DOM, modos de cálculo, persistência ao alternar abas, dados efetivos de resíduos e coerência do memorial. Log: `.local/qa-estudos-simplificacao/ui-final.log`.
- **15/15 testes do serviço C# de Estudos Preliminares**, incluindo abertura/gravação do modo manual e preservação de arquivos antigos. TRX: `.local/qa-estudos-simplificacao/estudos-core.trx`.
- Compilação Release do add-in: **0 erros e 0 avisos**. Log: `.local/qa-estudos-simplificacao/build-final.log`.
- Contraste numérico dos novos cartões: texto/fundo **11,67:1 escuro e 12,65:1 claro**; rótulo/fundo **6,60:1 e 5,33:1**. Essa análise de cores não substitui inspeção visual renderizada.
- Revisão corrigiu mistura de contagens entre fontes, memória manual rotulada como dormitórios, campos de resíduos desatualizados após mudar a população explícita e nota histórica de complementos apresentada como cálculo atual. Os casos receberam regressões específicas.
- As seis falhas iniciais em testes antigos de memorial foram resolvidas declarando explicitamente suas entradas como legado, sem alterar expectativas numéricas. Os novos modos possuem casos separados.

Não houve instalação desta interface, validação visual no WebView2 do Revit ou novo ensaio com modelos reais nesta rodada. O Revit e os documentos abertos foram preservados conforme orientação do usuário. Os logs acima ficam no clone de preparação; a entrega ao repositório de trabalho inclui cópia de evidências, fontes anteriores e manifesto de hashes em `.local/estudos-abas-20261116`.

A retomada do Esc e das linhas incompletas está documentada separadamente em [Preparação da bancada](esgoto-a-preparacao-esc-visual-20261116.md).


## QA nativa R49 — 16/11/2026

A preparação offline descrita acima foi seguida desta rodada nativa. A frase histórica “Não houve instalação desta interface [...] nesta rodada” refere-se à preparação anterior; a R49 está instalada e carregada no Revit 2023 nesta validação. Assembly `0.2.0.2559`, pacote `0.2.0_20261116_r49`, MVID `da06769f-a480-4695-b981-680b1d3548bb`, SHA-256 `295BA094C2D87A66F3725AF013FEDB0F5D02A49E837FE5B9A28C4CE7D5382304`.

| Origem QA | Dormitórios / unidade | Água | Consumo estimado e adotado | Resíduos |
|---|---|---:|---:|---:|
| Projeto atual | 2 / H101 | 4 pessoas | 800 L/dia | 3 pessoas |
| Arquitetura vinculada [335651] | 3 / V201 | 6 pessoas | 1.200 L/dia | 4 pessoas |

Após revisão/consolidação, populações reconhecidas e usadas conferem; prévia não foi tratada como adoção. As abas e a numeração lateral acompanharam o contexto nos dois sentidos. Resumos foram lidos como controles Text separados. Rótulo neutro “Dormitórios do modelo” confirmado no host e vínculo. Reservatórios necessários: host 960/640 L; vínculo 1.440/960 L (inferior/superior).

Manual: 12 pessoas × 150 L/pessoa·dia = 1.800 L/dia; adotado de 1.200 L/dia preservado. Resíduos permaneceu em 4 pessoas, com overrides vazios; retorno ao modelo restaurou 6 pessoas e 1.200 L/dia. **73/73 asserções de evidências passaram.**

Inventários inicial/final e ping final confirmam os mesmos 15 documentos e estados IsModified, versões, contagens e saves. `project_saved=false`; nenhum RVT foi salvo ou fechado. Host/vínculo QA e estados modificados preexistentes preservados. Não há baseline de hashes RVT nesta rodada: essa verificação não constitui prova binária dos arquivos. Janela de Estudos QA encerrada com descarte, conforme executor; salvar/reabrir estudo não validado.

**Aprovação visual pendente:** captura falhou por recorte fora do monitor e AX intermitente; controles nativos não comprovam cores/ícones/layout. **Achado textual menor pendente:** memória de orgânicos exibe `5.699999999999999 L`; formatar para 5,7 L em `calculos.mjs:277`, sem alterar cálculo. Código produto não foi alterado por esta revisão.

Relatório completo: `.local/qa-estudos-r49/RELATORIO.md`; evidências e hashes: `.local/qa-estudos-r49/evidencias/assertions-r49-parcial.json` (nome preservado, resultado funcional final).
