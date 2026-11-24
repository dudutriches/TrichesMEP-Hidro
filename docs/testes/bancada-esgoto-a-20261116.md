# Bancada do esgoto-a — ensaios de 16/11/2026

**Resultado nativo: 10/10 critérios aprovados pela API do TrichesMEP Hidro R40: sete montagens e três recusas esperadas.** Cada ensaio foi revertido; os hashes de IDs e rede e o estado `IsModified` permaneceram iguais ao início. Estes resultados não constituem teste da interface ou dos comandos de plugins de terceiros.

## Artefato e escopo

Projeto QA: o RVT da bancada, `<execucao>\<bancada.pasta>\<bancada.arquivo>`. A pasta de execução e esses nomes ficam em `local.json` (seção `bancada`), fora do repositório. Neste relatório o projeto de origem aparece como `esgoto-a`, também nos nomes de recibos e de pastas locais, que nos arquivos trazem o nome do projeto; as famílias e os parâmetros de terceiros aparecem pela função, sem o nome.

Pasta da bancada: `<execucao>\<bancada.pasta>`.

Origem: o modelo de esgoto do projeto esgoto-a, guardado fora do repositório. O registro `origem.json` na pasta da bancada identifica a cópia inicial com **157.913.088 bytes** e SHA-256 `22DCC7D2310B9AE93835F3D678FD6DE46139CE1A7E020E487E266D881CCBC629`. A conferência posterior do operador confirmou o mesmo hash no arquivo original; as operações desta bancada ocorreram na cópia QA.

Os ensaios executaram `TracadoRamal`, `CapturaRamal.Avaliar` e `MontadorRamal` da instalação `0.2.0_20261116_r40`, assembly `TrichesMEP.Hidro, Version=0.2.0.2550`. MVID registrado: `f36e78ff-604d-4a9c-b577-e4b2a312c795`; Core MVID: `5e10f1ca-3079-4638-bf87-1474b9439003`. As conexões criadas usaram as famílias de terceiros já existentes na cópia QA. Não houve análise ou execução interna de DLL de terceiros.

## Inventário e preparação

`inventario-inicial.json`, na pasta da bancada, registra **239 tubos**, sendo **223 de Série Normal (SN)** e **16 de Série Reforçada (SR)**. Foram encontrados **799 exemplares de família e 45 tipos de família utilizados**, sem erros de leitura por item.

O campo `representantesComConectores` contém 39 representantes de tipos das categorias examinadas. Destes, **22 expõem portas na instância raiz e 17 retornam lista vazia**. O número 39 não significa que todos tenham conectores utilizáveis; a ausência na raiz não é uma auditoria das famílias aninhadas.

A montagem da bancada criou **12 postos, sete amostras e 165 elementos**, incluindo as vistas. O manifesto registra a rede original preservada, com hash anterior e posterior `c746b547e3624c5a20d202100819c5add12f40326a3cb196a9e77956f7fb0591`, sem avisos novos ou falhas de transação. O manifesto utilizado pelos dez ensaios tem SHA-256 `13eb9a7596dfa1904dd1311769295d94fbf2fd9be8b71141bc46e665267c3dd7`.

As amostras dos postos 11/12 são WC com caixa acoplada, caixa sifonada, lavatório coletivo, caixa de inspeção, tê/junção, redução excêntrica e bucha de redução longa. **Esses dois postos são preparação futura; nenhuma ligação direta a esses aparelhos ou reduções foi aprovada nesta rodada.** DN e declividades abaixo são condições de QA, não dimensionamento do empreendimento.

## Postos efetivamente ensaiados

Os nomes da última coluna são os recibos reais, com o nome do projeto trocado conforme a nota do início; o SHA-256 de cada um está em [Evidências e limites](#evidências-e-limites). As quantidades de tubos/conexões são temporárias, medidas antes do rollback.

| Posto | Condição | Resultado observado | Recibo |
|---|---|---|---|
| 01 | SN DN 40; reta; 2% | 1 tubo e 1 conexão; ponta final livre no destino | `esgoto-a-005-posto-01.json` |
| 02 | SN DN 50; desvio 45°; 2% | 2 tubos e 2 conexões; alternativa `45-final` | `esgoto-a-006-posto-02.json` |
| 03 | SN DN 75; desvio 45°; 2% | 2 tubos e 2 conexões; alternativa `45-final` | `esgoto-a-007-posto-03.json` |
| 04 | SN DN 100; desvio 45°; 1% | 2 tubos e 2 conexões; alternativa `45-final` | `esgoto-a-008-posto-04.json` |
| 05 | SN DN 150; desvio 45°; 1% | 2 tubos e 2 conexões; alternativa `45-final` | `esgoto-a-009-posto-05.json` |
| 06 | SR DN 100; desvio 45°; 1% | 2 tubos e 2 conexões; alternativa `45-final` | `esgoto-a-010-posto-06.json` |
| 07 | SN DN 100; alvo DN 100 compatível; 1% | 1 tubo e 2 conexões; ponta final conectada ao alvo | `esgoto-a-011-posto-07.json` |
| 08 | Origem SN DN 50; alvo DN 100 | Recusa por DN diferente: o traçado não insere redução | `esgoto-a-012-posto-08.json` |
| 09 | Origem SN DN 100; alvo de ventilação | Recusa por sistema de tubulação diferente | `esgoto-a-013-posto-09.json` |
| 10 | SN DN 100; avanço de 50 mm | Recusa por trecho abaixo do mínimo de 200 mm | `esgoto-a-014-posto-10.json` |

Nos sete casos de montagem, o harness verificou quantidade de tubos/conexões, famílias do fabricante esperado, tipo e sistema preservados, DN com tolerância de 0,1 mm, declividade com tolerância de 0,05 ponto percentual, eixos e coincidência de conectores com tolerância de 1 mm, continuidade física da rede e estado da ponta final. Nos três casos de recusa, confirmou a mensagem correspondente e ausência de alternativas. Essas verificações referem-se às condições específicas da tabela.

## Reversão e persistência

Os dez recibos contêm `status=complete`, `ok=true`, `aprovado=true`, `rollback=RolledBack`, `qaPreservada=true` e `project_saved=false`. Antes e depois de cada ensaio:

- Elementos: **29.847**.
- Hash de IDs: `a740d578da1db7311cafe8a71e9be4d88e28541bcb987c1dbae8c54c07437b60`.
- Hash da rede: `ba0bd4ea326549c407cbc568c61f479780666db170f260d47f1f69f96ee7581f`.
- `IsModified=false`.

Essas igualdades comprovam a reversão dos ensaios segundo as medições do harness. Os tubos e conexões temporários da tabela não foram mantidos como resultado final no RVT.

A preparação da bancada foi salva separadamente: `esgoto-a-004-salvar-base.json` registra `project_saved=true`, **171.667.456 bytes**, `isWorkshared=false`, `isDetached=false` e `modificadoAoFinal=false`. Esse é o salvamento-base anterior aos ensaios.

Após a apresentação visual, `esgoto-a-017-salvar-final.json` confirmou o salvamento final da cópia QA, também com **171.667.456 bytes**, `project_saved=true` e `modificadoAoFinal=false`. SHA-256 final do RVT: **`ba1ae96b60b75bdea1b09c4914af2275b8f2edcfbf32320a2619205871dd7a63`**.

O registro `verificacao-salvo-r02.json`, na pasta QA da bancada, comprova a abertura de uma cópia idêntica desse artefato e seu fechamento sem salvar. Foram encontrados **252 tubos: 239 originais e 13 de preparação dos postos**, os **165 IDs do manifesto**, as **quatro vistas** da bancada e a geometria 3D do WC persistida. A rede permaneceu igual após a reabertura; `modificadoAoAbrir=false`, `copiaVerificacaoFechadaSemSalvar=true` e `documentosAnterioresPreservados=true`. O hash da rede nessa conferência foi `3ca359fd58e8b7ce84352621bcec2ea8e67108b8938bc9b5df1303b7aa0399fd`. O registro R01 dessa conferência falhou na leitura do arquivo por compartilhamento; somente R02 é usado como prova de persistência.

Na conferência final do operador, a bancada estava sem modificações pendentes, com a vista 3D de aparelhos da bancada aberta. O outro documento QA, `Hidro-Tracado-Interativo-QA`, continuava modificado como antes; sua sessão foi preservada.

## Imagens e apresentação

`esgoto-a-003-exportacao.json` comprova duas exportações nativas na subpasta `imagens`, sem salvar o RVT:

- prefixo `bancada-r01-planta`: planta de piso da bancada.
- prefixo `bancada-r01-3d`: vista 3D da bancada.

`esgoto-a-016-apresentacao.json` confirma a apresentação nativa: o parâmetro de instância que liga a geometria 3D da família (nome em `local.json`) passou de **0 para 1 somente no WC copiado 14350532**. O WC original 14201001 permaneceu com valor 0. Os conectores da cópia conservaram o hash `64ed88255500476cd4b621b40d4db82e084f281b81eaf529be0e3a517f58746c` antes/depois, com `conectoresPreservados=true` e `originaisPreservados=true`.

Foram criadas duas vistas 3D de detalhe, a de aparelhos (14350731) e a de conexões (14350742), com duas exportações nativas adicionais:

- prefixo `amostras-r01-aparelhos`: vista 3D de aparelhos.
- prefixo `amostras-r01-conexoes`: vista 3D de conexões.

O operador inspecionou as quatro imagens — planta, 3D geral e dois detalhes — e confirmou o WC com geometria visível e a preservação das amostras de caixa sifonada, lavatório genérico de parede, caixa de inspeção, junção e reduções. `apresentar` registrou `project_saved=false`; a persistência foi concluída pelo salvamento 017 e pela conferência R02 descritos acima. Essa inspeção visual da bancada não amplia os ensaios de ligação dos postos 11/12.

## Evidências e limites

Recibos de montagem, exportação, salvamento e ensaios:

`.local\ensaios-revit\<bancada.pasta>\recibos`, no clone de ensaio do operador, fora do repositório.

A abertura inicial foi registrada antes do executor dedicado, em:

`.local\ensaios-revit\robustez\recibos\esgoto-a-001-abertura.json`, no mesmo clone.

Uma cópia de entrega dos 17 recibos, com manifesto de hashes, está na pasta `.local` do worktree de trabalho, também fora do repositório. O SHA-256 identifica cada arquivo, seja qual for o nome local:

| Recibo citado | SHA-256 |
|---|---|
| `esgoto-a-001-abertura.json` | `abb524927a68852d1e9926f794f1ecceae330ea8fcf8af9f8bd7f6850d2b5325` |
| `esgoto-a-002-montagem.json` | `94a748e89f39c6937f5c60921ed9fe30b42a8e6492d5b0dfac88b181532dd198` |
| `esgoto-a-003-exportacao.json` | `c19661253fbf5302e28fe054fafe042a73a62895bdc314d4f6250bc85c52c3b1` |
| `esgoto-a-004-salvar-base.json` | `7e457c91591a330b562bf52ea138c1f052cbcb4ec56f9f512fc63b319530d085` |
| `esgoto-a-005-posto-01.json` | `4d895d469986e69afacf352d9eaf9a04e9e73f588dd983bd27249d1f64baf628` |
| `esgoto-a-006-posto-02.json` | `8993067cacefd54475714d8f770d631c29abeb53dc6198373a1236b25c3c2e30` |
| `esgoto-a-007-posto-03.json` | `f4e5b243c01298361b5d5a7ad8c513f8648abe3fc2fa0561f8ec77409bedd5b3` |
| `esgoto-a-008-posto-04.json` | `aa00b4da8df0407067635d388d13d3742316afb50195698cc1ca880cccd656ff` |
| `esgoto-a-009-posto-05.json` | `7fbf169727c38096c5aee8a4bc368115e92e3182fdae9921b0dd025f6d263e34` |
| `esgoto-a-010-posto-06.json` | `2bd1f4f7c51fbd005a0311d945843359531b0c602396e5253c9e5bc4c526ec2f` |
| `esgoto-a-011-posto-07.json` | `9c6137845821169ad7355b79cfb92bbffe2c701f9b7d2aa5e716e505f6305fcb` |
| `esgoto-a-012-posto-08.json` | `2ae2606b5ca7d36ea9a07a2a09a4adf2a9dfc8a1256c1c5dbbc0cee81a63ed0e` |
| `esgoto-a-013-posto-09.json` | `10cb20cbc7cdb6129b0db27ae07a3d71fd24fcd6d2bbe17f6642d52908f379ce` |
| `esgoto-a-014-posto-10.json` | `079a066c5af38e7744aae088f223c3087e7236d659327684006d43225275f73c` |
| `esgoto-a-015-parametros-visuais.json` | `2287be70a0912f8feddf9cd25c07569b061a9e6ca0279d0281532db8f6ba7e76` |
| `esgoto-a-016-apresentacao.json` | `c14066c18502ac6ba02d0e922d7009b058c8a495ee12e72e2aa74086b7bb6045` |
| `esgoto-a-017-salvar-final.json` | `950caf8493bfd131201d8b15b560440f0545f557adb5c363082b0421576b95a1` |

`origem.json`, `inventario-inicial.json`, `bancada-manifest.json`, `verificacao-salvo-r02.json`, DLLs por execução e PNGs estão na pasta QA completa indicada no início. O [guia do executor](../../tests/nativo/BANCADA-ESGOTO-A.md) descreve ações, recibos exclusivos e tratamento de timeout.

Uma conferência somente de leitura dos dez recibos confirmou os dez postos distintos, resultados aprovados, sete montagens/três recusas e igualdade dos estados após rollback. Nenhuma nova operação no Revit foi necessária para elaborar este relatório.

Permanecem fora desta prova: gestos reais de mouse/teclado, prévia acompanhando o cursor, alternância de rota pela interface, comandos de plugins de terceiros, ligações dos postos 11/12 e generalização para outras famílias ou condições de projeto.
