# Homologação no Revit

Os testes automáticos (CI e estação com o Revit, em [VALIDACAO.md](VALIDACAO.md)) não abrem o Revit. Esta matriz diz o que precisa ser visto no Revit 2023 antes de um pacote ir para uso e como registrar. Cada cenário aponta para o roteiro que já existe; nada aqui substitui esses roteiros.

## Regras

- Usar só cópias descartáveis de modelos (`tests/nativo/local.exemplo.json` descreve a pasta de execução). Nunca abrir nem salvar um projeto de produção durante o ensaio.
- Fechar a cópia **sem salvar**. Se o roteiro precisar salvar, salvar uma segunda cópia e registrar o caminho.
- Um pacote por sessão do Revit: a mesma versão de assembly com binário diferente é recusada na mesma sessão.
- Registrar o que foi visto. "Não testado" é um resultado válido; "passou" sem recibo não é.

## Níveis

| Nível | Quando | Escopo |
|---|---|---|
| Fumaça | Todo pacote, antes de entregar | F1 a F7 |
| Regressão | Pacote que muda uma área | Fumaça + os cenários R da área |
| Completo | Release pública (EXE) | Fumaça + todos os R + I1 a I3 |
| Destrutivo | Só em estação de teste, com backup da pasta `Addins` | D1 a D3 |

### Fumaça

| Id | Cenário | Esperado |
|---|---|---|
| F1 | Abrir o Revit 2023 com o pacote instalado | Aba **TrichesMEP Hidro** com os botões de `faixa.json`; o log do dia tem `Aba TrichesMEP Hidro criada` e nenhum `[ERRO] [loader]`, fora o da ampliação das imagens |
| F2 | Clicar em Estudos Preliminares numa cópia e fechar a janela | Janela abre com o tema; o log tem `Executando TrichesMEP.Hidro.Comandos.EstudosPreliminares da versão <versão>`; documento sem alteração |
| F3 | Traçar Ramal: iniciar num tubo sanitário e sair com Esc | Nenhum elemento criado; contagens iguais antes e depois |
| F4 | One Click Modelling: selecionar aparelhos, ver a prévia, sair com Esc | Prévia aparece; nenhum elemento criado |
| F5 | Ferramentas MEP → Extensão num tubo da cópia, depois Desfazer | Extensão criada; Desfazer volta às contagens iniciais |
| F6 | Clicar num botão com `current.txt` apontando para uma versão inexistente (estação de teste) | Diálogo "Versão ativa não encontrada"; nenhuma exceção chega ao Revit |
| F7 | Com o Revit aberto na versão anterior, instalar o pacote (loader igual ao instalado) e clicar num botão; numa cópia com mangueira Haenke TFINOXG, mover uma ponta | O log tem `Executando <comando> da versão <nova>` e nenhum `[ERRO] [loader]`, fora o da ampliação das imagens; o `Comprimento instalado` da mangueira acompanha a ponta |

### Regressão por área

| Id | Área | Roteiro existente |
|---|---|---|
| R1 | Traçar Ramal | [tests/nativo/LEIA-ME.md](../tests/nativo/LEIA-ME.md) (robustez, Desfazer/Refazer, Esc) |
| R2 | One Click Modelling | READMEs em [tests/nativo/one-click-modelling](../tests/nativo/one-click-modelling) (destinos, vista, executivos, ventilação, vigas) |
| R3 | Ferramentas MEP | [tests/nativo/ferramentas-mep/LEIA-ME.md](../tests/nativo/ferramentas-mep/LEIA-ME.md) |
| R4 | Ventilar Ramal | [tests/nativo/ventilar-ramal](../tests/nativo/ventilar-ramal) |
| R5 | Estudos Preliminares | Projeto ativo e vínculo RVT carregado e descarregado; exportar e reabrir JSON; JSON de versão anterior; memorial PDF |
| R6 | Bancada de esgoto | [tests/nativo/BANCADA-ESGOTO-A.md](../tests/nativo/BANCADA-ESGOTO-A.md) |
| R7 | Conectar Prumada | [tests/nativo/conectar-prumada](../tests/nativo/conectar-prumada) |
| R8 | Analisar Shafts | [tests/nativo/shafts/LEIA-ME.md](../tests/nativo/shafts/LEIA-ME.md) e o roteiro abaixo |

### Analisar Shafts

Rode em cópia descartável, com autorização para cada ensaio.

| Id | Cenário | Esperado |
|---|---|---|
| S1 | Vínculo RVT da estrutura, com papel EST, com a arquitetura e depois sem ela | Alturas lidas do modelo e vigas contadas. O resultado só sai conferido com viga no teto e no piso, arquitetura lida e todos os conjuntos de trabalho abertos; sem nenhuma parede, porta nem forro lido, ele sai não conferido, com o motivo |
| S2 | O mesmo prédio em vínculo IFC | As mesmas vigas e alturas; elemento sem classe IFC vira pendência |
| S3 | Vínculo da estrutura descarregado | O nome dele termina em "(descarregado)" nas fontes; sai a pendência com o nome dele, e todas as linhas ficam "não conferido" |
| S4 | Projeto sem forro | Depois de **Ler alturas**, **Analisar** só liga com o pé-direito informado |
| S5 | Fechar a janela durante o cálculo e abrir de novo na hora | Janela e prévia somem, o Revit responde e o modelo continua igual; a janela nova começa vazia, e o resultado antigo não aparece nela |
| S6 | Inserir dois locais marcados, num pavimento que não está em zero | Dois shafts no lugar da prévia, do piso acabado ao fundo da laje, com os parâmetros preenchidos; as linhas passam a "já inserido", com o código que está na família, e dá para inserir outro local sem analisar de novo |
| S7 | Um Ctrl+Z | A lista do Desfazer mostra "TrichesMEP Hidro: Inserir shafts"; somem os dois e a família que a inserção carregou, as contagens voltam às iniciais e a janela pede nova análise |
| S8 | Nova análise e nova inserção com um shaft Aprovado e um Descartado | O Aprovado ocupa o lugar, o Descartado é ignorado, nenhuma instância muda e o código do Descartado não se repete |
| S9 | Abrir cada comando do Hidro com a sessão aberta | Janela e prévia somem, e o comando funciona como antes; Analisar Shafts só traz a janela para a frente, com as escolhas |
| S10 | Comando Laje do TrichesMEP na mesma cópia | Nenhum shaft vira furo |
| S11 | Medir o ícone do botão na faixa | Previsão de 32 DIP, porque o nome ocupa duas linhas |
| S12 | Abrir numa planta de piso | A janela encosta à direita do Revit; níveis, vizinhos, fontes e papéis conferem com o modelo; o log tem `aberto em N ms` |
| S13 | Abrir num 3D, numa família e num arquivo só de leitura | Sai o aviso, e nenhuma janela fica aberta |
| S14 | Selecionar tubos sem clicar antes na planta | A janela some, Esc e Concluir vão ao Revit, e ela volta com o foco; tubo horizontal, de água e pluvial não são aceitos |
| S15 | Esc e troca de vista no meio de cada escolha: tubos, ponto, regiões e **Meu ponto** | A janela volta, e o que já havia fica |
| S16 | **Clicar ponto** numa vista sem plano de trabalho | Sai a recusa com o que fazer |
| S17 | Região com arcos, com furo e com ilha dentro do furo | As áreas sem shaft conferem com o desenho |
| S18 | Digitar números, vírgula, Tab e Backspace num campo da janela | Nada vai para a planta nem aciona atalho do Revit |
| S19 | Espaço numa linha, Esc com uma lista suspensa aberta e Esc sem nada aberto | O primeiro marca a linha, o segundo fecha só a lista e o terceiro fecha a janela |
| S20 | **Ler alturas** com o comando Parede ativo | Em meio segundo sai "Termine o comando ativo no Revit."; ao terminar o comando, a frase some e a leitura roda |
| S21 | Com um vínculo descarregado e as alturas lidas, **Selecionar tubos** com o comando Parede ativo, sair dele sem desenhar e dar Esc na escolha | A frase some, e a pendência da leitura volta à mensagem |
| S22 | Fechar a janela pelo X com o comando Parede ativo | A janela some na hora, e a sessão encerra quando o comando termina |
| S23 | **Ler alturas** num modelo grande e cancelar | O progresso aparece, e a janela volta sem texto e sem alturas |
| S24 | Mover a planta e dar zoom durante o cálculo | O Revit responde, e o cálculo continua |
| S25 | Esc durante o cálculo e outro Esc em "Cancelando…" | A janela continua aberta, com as escolhas |
| S26 | Trocar de documento no meio do cálculo e no meio de uma escolha | A janela fecha, a prévia some e o log diz `outro documento ativado` |
| S27 | Escolher uma linha com o foco na janela e descer a lista depressa com a seta | O desenho aparece sem clicar na planta: verde, com a rota cheia até o shaft e tracejada até o destino; no reprovado, só o retângulo, em cinza; no fim, só o último local fica desenhado |
| S28 | Três vistas lado a lado, a planta, a de baixo e um 3D, ativando uma de cada vez | O desenho segue a planta ativa e não sobra nas outras; no 3D sai "Abra a planta de Tipo 1 ou de Térreo para ver o local.", com o nome dos dois níveis, ou de um só, sem nível de baixo |
| S29 | Local longe da origem, com o recorte da vista ligado | O retângulo e a rota ficam no lugar e à vista |
| S30 | Com resultado na lista, mover uma parede e desfazer com Ctrl+Z | A lista fica desatualizada, **Inserir marcados** desliga e as alturas saem |
| S31 | Analisar, recarregar o vínculo e clicar em **Inserir marcados**; o mesmo com o vínculo descarregado. Por fim, analisar, recarregar o da arquitetura numa versão sem forro, clicar em **Analisar**, que pede o pé-direito, e, sem mexer em nenhum campo, em **Inserir marcados** | Nos três, recusa, com "A análise ficou desatualizada. Analise de novo.", e nada entra no modelo; a leitura seguinte é refeita, e a janela mostra a fonte certa |
| S32 | Apagar um nível escolhido e mudar a cota de outro até inverter a ordem | A recusa diz qual nível trocar, e o resto das escolhas fica; sem o de baixo, **Analisar** espera, com "Escolha o nível de baixo, ou Nenhum." |
| S33 | Apagar um tubo e uma região escolhidos e analisar | Os dois saem, com aviso e id |
| S34 | Dois cliques seguidos em **Inserir marcados** com o Revit ocupado | Um shaft por local, e o foco do teclado vai para **Ordenar por**, no alto da lista |
| S35 | Inserir com outra vista, de outra fase, na frente | O shaft entra na fase da planta em que a ferramenta abriu |
| S36 | Marcar, com outros, um local numa abertura a mais de 1 m da laje | Nenhum entra, as marcas ficam e a mensagem diz qual é o local |
| S37 | Fechar o documento com a janela aberta | O Revit não cai, e o log diz `documento fechado` |
| S38 | **Analisar** sem **Ler alturas** antes, num pavimento em que falta uma altura | A janela diz qual informar, e o log tem `não analisado: …`, com o que falta |
| S39 | **Traçar Ramal** num destino com mais de uma rota | As rotas não escolhidas continuam tracejadas, também com a planta afastada |
| S40 | No fim, ler o log do dia | Uma linha por leitura, elemento não lido, análise, comparação, transição levada, inserção, recusa e encerramento, com o motivo, e nenhum nome de arquivo do usuário. A análise conta as transições, a comparação diz quantas propostas foram aceitas, e a transição levada traz o id do nível de destino |

#### Pavimento tipo e transições

Use uma cópia descartável. Registre a versão, a escala da tela, as fontes e os níveis escolhidos. Guarde uma captura da lista e o tempo registrado no log em cada comparação.

| Id | Cenário | Resultado esperado |
|---|---|---|
| S41 | Repetir a análise de prumadas sem saída em modelo sem peças nem box e comparar com a versão anterior à leitura em uma passada | Mesmos locais, comprimentos, sobras e motivos |
| S42 | Ler 15 pavimentos com as peças visíveis e repetir sem elas. Medir leitura e cálculo separadamente | O log registra contagens e tempos. Anotar duração, pendências e aparelhos encontrados nas duas leituras |
| S43 | Cancelar no início e no meio da leitura e do cálculo. Repetir a análise | Nenhuma lista parcial ou inserção. A janela aceita o novo pedido. Com uma lista já calculada, ela volta com as marcas, e **Inserir marcados** funciona |
| S44 | Inspecionar no vínculo a categoria e o nome de chuveiro, pia e vidro do box. Repetir com nome disponível só no tipo de uma exportação IFC | A contagem corresponde às peças reconhecidas. O vidro pode gerar aviso e não cria uma linha de aparelho |
| S45 | Conferir uma parede exportada em camadas, com porta, e um painel sem nome de box a até 1 m do chuveiro | A leitura reúne as camadas compatíveis em uma parede com a espessura total e a porta livre. Comparar o painel dentro do banheiro com um que separa dois ambientes |
| S46 | Usar **Recarregar mais recente** em um vínculo após analisar. Tentar inserir e levar à transição | A análise perde a validade. O comando pede nova leitura antes de trocar as escolhas ou gravar |
| S47 | Desenhar **Sem shaft** só na planta inferior. Repetir com **Sem shaft e sem tubo** | A primeira região atua só no nível dela. A segunda impede a passagem ao longo da descida |
| S48 | Analisar sem prumadas e com saída. Completar um lavabo com **Clicar aparelho**, terminar com Esc, mudar de nível e voltar | Os cliques ficam no nível original. **Limpar** afeta apenas o nível escolhido. Conferir a contagem e as alternativas recolhidas |
| S49 | Selecionar uma linha e abrir as plantas do tipo, de um pavimento atravessado e da parada | O desenho acompanha a planta. Conferir cruzes, contornos e posição dos tubos. Desmarcar a seleção apaga a prévia |
| S50 | Inserir dois shafts do tipo. Repetir a análise e tentar dois marcados sobrepostos | As instâncias têm códigos distintos, redes e motivo, com medidas da rota em zero. A repetição mostra os códigos. A sobreposição recusa o lote inteiro |
| S51 | Levar a prumada que parou à transição, abrir a planta indicada, analisar e levar outra vez | Níveis, centros, redes e diâmetros acompanham as duas paradas. A saída permanece. A lista e a prévia anteriores somem. Conferir o aviso de tubos que ficaram fora |
| S52 | Sem saída, conferir a dica de transição. Repetir com saída e **Destino**. Depois, sem destino, pedir a transição e trocar a linha enquanto o Revit aguarda o fim de outro comando | O botão fica desativado quando não há descida calculada. A troca de seleção cancela o pedido pendente e conserva as escolhas |
| S53 | Inserir um lote e usar Ctrl+Z uma vez | O lote inteiro some e os shafts anteriores permanecem |
| S54 | Inserir os shafts do tipo, mover um 500 mm, salvar, fechar e reabrir o projeto. Analisar de novo | Cada shaft aparece na linha do seu aparelho, com o código, no lugar em que está. Nenhuma linha livre para quem já tem shaft. As propriedades da família continuam as mesmas |
| S55 | Com **Planejar transições do pavimento**, inserir uma reserva por **Levar para a transição** e analisar o tipo de novo. Repetir até a última | O resumo traz a reserva em **Já inseridas**, no lugar inserido, e conta só as que faltam. Na linha da origem aparece **Transição já inserida**, sem **Usar sugestão do pavimento**. Se o plano mudou o shaft dela no tipo, a linha continua no lugar novo, com o aviso |
| S56 | Levar para a transição uma origem que já tem reserva e tentar inserir outra. Marcar a primeira como Descartado e repetir | A primeira tentativa é recusada com o código da reserva existente, e nada entra. Depois do Descartado, a inserção é aceita |
| S57 | Copiar um shaft no mesmo banheiro, outro para o banheiro vizinho e outro para o pavimento de cima. Analisar os dois pavimentos | No primeiro, o aviso traz os dois códigos e, se forem iguais, o id de cada shaft. A cópia do vizinho aparece na linha do chuveiro vizinho, sem aviso de repetido. No de cima, a cópia não aparece como shaft de nenhum aparelho e só ocupa o lugar |
| S58 | Abrir um projeto com shafts inseridos pela 1.0.5 e analisar o tipo | Os que coincidem com uma sugestão mostram o código, como antes. Com reservas da 1.0.5 nos andares de baixo, **Avisos do plano** dá os códigos delas e **Inserir reservas** não aparece para esses lugares. Sem elas, **Inserir reservas** leva as dos shafts que estão no lugar proposto |
| S59 | Durante o cálculo do plano, ativar a planta de baixo e um 3D. No fim, escolher uma linha em cada vista. Repetir movendo uma parede no meio e cancelando | O cálculo vai até o fim. O desenho aparece só nas plantas do caminho, e no 3D sai qual planta abrir. Na repetição, a lista de antes volta desatualizada, com **Inserir marcados** desligado |
| S60 | Planejar um prédio de vários andares, refinar e escolher cada linha com sugestão, na altura normal da janela | **Usar sugestão do pavimento** aparece sem rolar, também depois de refinar. O detalhe da linha vem antes de **Avisos do plano**, e nenhum aviso se repete por andar |
| S61 | Projeto hidrossanitário com louças, e a arquitetura vinculada sem elas. Analisar o tipo com o projeto aberto em **Ignorar** e em **ARQ**. Repetir com uma arquitetura que também tem as louças | Em **Ignorar**, **Avisos da análise** diz quantas louças ele tem e manda trocar para **ARQ**. Em **ARQ**, os aparelhos entram na lista. Com as louças nos dois arquivos, o aviso não sai. No log, a leitura da fonte em **Ignorar** leva pouco |
| S62 | Com um plano na lista, mudar **Rede do ponto** e **DN do ponto**. Usar **Buscar alternativas**, aceitar uma e abrir **Refinar soluções** | A lista continua valendo e **Inserir marcados** segue ligado. O título de cada comparação é o do botão. **Antes** e **Depois** trazem só o que muda |
| S63 | Planejar um tipo com desvio abaixo do primeiro andar. Escolher a linha e abrir as plantas do tipo, de um andar antes do desvio, do andar do desvio e de um abaixo dele. Repetir depois de refinar e depois de inserir a reserva | Até o desvio, o shaft do tipo. No andar do desvio, os dois shafts e a rota, com a reserva proposta em contorno tracejado, sem preenchimento. Abaixo, só o lugar novo. Com a reserva inserida, o contorno dela fica cheio. Num 3D, a frase diz também a planta do desvio |
| S64 | Num tipo com plano, usar **Marcar todos**, desmarcar um lugar e aplicar uma alternativa que troca de posição um dos marcados. Inserir, desmarcando antes mais dois lugares. Marcar esses dois e inserir de novo | Fica marcado um lugar por aparelho. Depois da alternativa, só o lugar que mudou perde a marca, e a janela diz quantos foram. Depois de inserir uma parte, o que já entrou não aceita marca e o resto continua como estava |
| S65 | Num tipo com plano refinado, um pé-direito digitado e dois lugares marcados, levar uma sugestão para a transição, analisar, inserir a reserva e clicar em **Voltar ao tipo**. Repetir sem inserir nada, com duas transições seguidas e, por fim, movendo uma parede antes de voltar | A lista volta na hora, com o plano, as propostas aceitas, as duas marcas, os níveis, o pé-direito e **Planejar transições do pavimento**. A reserva está em **Já inseridas**, e a mensagem dá o código dela. Depois da parede, a lista volta e a janela pede para analisar de novo |
| S66 | Num tipo com plano refinado e desvios em dois andares, usar **Marcar todos**, ligar **Inserir também os desvios** e inserir. Responder Não e repetir com Sim. Abrir a planta de cada andar, conferir o nível, a fase, a cota e as Observações das reservas e analisar o tipo de novo. Depois, um Ctrl+Z. Analisar e repetir em duas vezes: inserir o tipo com a opção desligada, ligá-la sem marcar nada, usar **Inserir reservas** e desfazer com um Ctrl+Z. Repetir com só uma das origens de uma reserva comum marcada. Por fim, pôr um shaft no lugar de uma reserva, analisar e repetir | A pergunta dá os shafts, as reservas por andar, o maior percurso de desvio e o que está pendente. Com Não, nada muda e as marcas ficam. Com Sim, cada reserva fica no nível do andar dela, com o mesmo texto da inserida por **Levar para a transição**, e a nova análise não propõe nada para quem já tem. Um Ctrl+Z tira todas. Em duas vezes, **Inserir reservas** diz quantas são, as reservas ficam iguais às do lote inteiro, o Ctrl+Z tira só elas e os shafts do tipo permanecem. A reserva comum fica de fora, com o nome da origem que falta marcar. Com o lugar ocupado, o plano novo desvia do shaft |

### Instalação

| Id | Cenário | Roteiro |
|---|---|---|
| I1 | EXE em pasta de teste: instalação limpa, repetição, atualização, conserto de instalação danificada, manifesto personalizado e remoção | `tools/installer/testar-executavel.ps1` |
| I2 | `instalar.ps1` em pasta `-Addins` temporária com o pacote real | README, seção Instalação |
| I3 | Coexistência com o TrichesMEP original instalado: as duas abas aparecem | Abrir o Revit com os dois |

### Destrutivo

| Id | Cenário | Cuidado |
|---|---|---|
| D1 | Instalar na pasta real do Revit com `-AtualizarLoader` | Revit fechado; copiar antes `%APPDATA%\Autodesk\Revit\Addins\2023\TrichesMEP.Hidro` e `TrichesMEP.Hidro.addin` |
| D2 | Apagar sistema numa cópia | Só cópia; conferir que tubos e conexões ficam |
| D3 | Loader travado: instalar com o Revit aberto | Deve recusar sem mudar nada; conferir `current.txt` e o loader por SHA-256 |

## Registro de cada execução

Um arquivo por rodada em `docs/testes/<area>-<revisao>-<aaaammdd>.md`, como os existentes. Campos obrigatórios:

| Campo | Como obter |
|---|---|
| Commit | `git rev-parse HEAD` do checkout que gerou o pacote |
| Versão pública e pasta | Conteúdo de `current.txt` (ex.: `0.2.0_20261126_r91`) |
| Revisão do assembly | Comando abaixo |
| Estado inicial | Modelo (cópia), vista, seleção; contagem de elementos e de tubos |
| Operação | Cenário (Id) e passos executados |
| Estado final | Mesmas contagens; elementos criados ou removidos por Id |
| Documento alterado? | Sim/não, e se foi salvo (deve ser não) |
| Desfazer/Refazer | Funcionou, não funcionou ou não testado |
| Resultado | Passou, falhou ou não testado, com o trecho do log do dia |

```powershell
$raiz = "$env:APPDATA\Autodesk\Revit\Addins\2023\TrichesMEP.Hidro"
$versao = (Get-Content -LiteralPath "$raiz\current.txt").Trim()
$versao
[Reflection.AssemblyName]::GetAssemblyName("$raiz\versoes\$versao\TrichesMEP.Hidro.dll").Version.ToString()
(Get-FileHash -Algorithm SHA256 -LiteralPath "$raiz\versoes\$versao\manifesto.sha256").Hash
```

O log de cada clique fica em `%APPDATA%\TrichesMEP.Hidro\logs\aaaa-mm-dd.log` (linhas `[loader] Executando <comando> da versão <pasta>`). Recibos do harness nativo ficam em `.local\ensaios-revit` (fora do git); o arquivo de `docs/testes` cita o nome e o SHA-256 deles, sem caminhos pessoais.
