# Ferramentas MEP: design

Data: 25/11/2026. Branch: `feat/ferramentas-mep`. Plugin: TrichesMEP Hidro, Revit 2023. Emendado em 18/12/2026 com o uso real comparado com o plugin de referência: Antiobjetivos, Comportamento (par do Conectar, Tê, Alinhar ramal e Alinhar 3D) e Escolhas. Corrigido em 22/12/2026 com a bancada dos dois plugins: Tê, Aparar ramal, Medido no modelo de esgoto e Escolhas.

## Intenção

O usuário quer, no dia a dia, as mesmas ferramentas de edição de tubulação de um plugin comercial de referência: conectar, desconectar, alinhar, tê e ramal com e sem declividade, girar conexão, cotovelos, extensão de tubo e apagar sistema. Ele pediu que as ferramentas sejam idênticas no comportamento, com implementação e desenho próprios.

O comportamento foi medido como caixa-preta na bancada `tests/nativo/ferramentas-mep` (36 execuções, 25/11/2026): retrato do modelo antes e depois e o log que o próprio plugin de referência grava. Os resultados brutos ficam fora do git, em `.local/ensaios-revit/ferramentas-mep/relatorio.md` do clone principal.

## Objetivos

- 23 comandos com o comportamento da seção "Comportamento", em tubos (Pipe) e conexões de tubulação.
- Um botão "Ferramentas MEP" no painel Modelagem, que abre a lista dos comandos em grupos (pedido do usuário: não encher a faixa de ícones).
- Um ícone por comando, desenhado no padrão visual do Hidro.
- Regras geométricas no Core, testadas sem o Revit; a bancada roda os mesmos casos nas ferramentas próprias e compara com os resultados do plugin de referência.

## Não objetivos

- Dutos, eletrodutos e eletrocalhas. O plugin de referência aceita outros domínios de conector, mas só tubulação foi medida e o uso do usuário é hidrossanitário.
- Barra de opções flutuante (sistema, tipo, diâmetro, comprimento, ângulo) para cotovelos e extensão nesta entrega: usa os valores padrão observados. Fica para uma etapa seguinte.
- Configurador de faixa, perfis, nuvem e licenciamento do plugin de referência.

## Antiobjetivos

- Copiar código, ícones, textos de interface ou nomes do plugin de referência. Os textos das janelas e mensagens são próprios.
- Alterar elementos fora dos selecionados ou já ligados a eles. Emenda de 18/12/2026: quando o Tê, o Aparar ramal ou o Alinhar ramal transladam um ramal com uma ponta já ligada, podem mudar a peça ligada ao ramal e o que o Revit arrasta com ela para manter as ligações, como o tubo seguinte. Pode mudar também o que a solução escolhida pelo usuário no diálogo do Revit alterar.
- Deixar o modelo meio alterado: cada comando é uma transação; falha reverte tudo e explica o motivo. Emenda de 18/12/2026: no Conectar, no Conectar e alinhar, nas cadeias e no Alinhar 3D, um erro do Revit abre o diálogo dele. A solução escolhida ali é aplicada; Cancelar reverte tudo e avisa "O Revit reverteu a operação."

## Restrições

- Revit 2023, .NET Framework 4.8, C# do projeto (`LangVersion latest`), padrão de pastas do Hidro (Core sem Revit, adaptadores em `src/TrichesMEP.Hidro/Revit`, comandos em `Comandos`).
- Loader fixo com proxies `Cmd_<Id>` e `faixa.json`/`faixa-padrao.json`. Hoje o Loader só aceita botões `grande` e `pequeno`: a lista exige mudar o Loader, que só se instala com o Revit fechado.
- O oqntools (licença MIT) pode ceder trechos genéricos (mover, girar, conectar MEPCurve), com o aviso de licença em `licencas/`.

## Abordagens

- **A. Código próprio na estrutura do Hidro (escolhida pelo usuário).** Regras no Core com testes; adaptadores Revit reaproveitam a infraestrutura do Traçar Ramal (preferências de roteamento, tê, redução, cotovelo, fase); trechos genéricos do oqntools onde servirem. Mais trabalho inicial, testável e no padrão do Hidro.
- **B. Portar o oqntools e ajustar.** Começo mais rápido, mas o código é de outro estilo, pouco testável sem o Revit e já difere do comportamento medido (o cotovelo pede clique perto da ponta em vez de usar a seleção; a conexão é escolhida pelo Revit, sem ler as preferências de roteamento; só cria cotovelo e luva). Descartada.

## Comportamento

Regras medidas no plugin de referência. "Não medido" indica o que a bancada não exercitou; a escolha para esses casos está em "Escolhas".

### Seleção comum

- Os comandos aceitam pré-seleção quando o fluxo usa uma seleção só (cotovelos, extensão, girar, desconectar tudo, apagar sistema, cadeias). Sem pré-seleção válida, pedem a seleção.
- Cancelar (Esc) em qualquer pedido encerra sem alterar o modelo.
- Falha com motivo conhecido abre um aviso com o texto do motivo e não altera o modelo.

### Escolha do par de conectores (Conectar, Conectar e alinhar, cadeias, Alinhar 3D)

- Candidatos: todos os pares (conector do fixo × conector do móvel). Recusa conector já ligado e conectores de domínio ou forma diferentes.
- Conectar e Conectar em cadeia exigem sentidos opostos: o produto escalar das direções deve ficar abaixo de −0,95 (até cerca de 18,19° de desvio), limite fixo, o mesmo em qualquer projeto. Os 5° e 10° que o plugin leu (num projeto e no modelo de exemplo) eram a tolerância dos cotovelos e do Tê; nos logs dele de 24/11 a 18/12, o Conectar mostra o limite fixo, também no modelo de 10° (correção de 18/12/2026). Par fora disso: "mau alinhamento".
- Entre os válidos, vence o de menor distância. O log registra também o segundo melhor e a diferença.
- Conectar e alinhar, Alinhar 3D e a cadeia com alinhamento não exigem sentidos opostos.

### Conectar

- Pede o elemento fixo e depois o móvel.
- Translada o móvel (e os elementos pré-selecionados junto, se houver) até o conector escolhido coincidir com o do fixo, e liga os dois conectores. Com diâmetros iguais, liga direto, sem conexão nova. Emenda de 24/12/2026: com outras peças de tubulação selecionadas, o Conectar, o Conectar e alinhar e o Alinhar 3D perguntam antes de mover, num diálogo só, que junta a pergunta do giro quando ela existe. As saídas são só o elemento escolhido, também as outras peças e cancelar, que é o padrão. As outras peças ficam realçadas enquanto o diálogo está aberto. "Só o elemento escolhido" tira da seleção as peças de tubulação, e a peça ligada ao móvel segue o que o Revit fizer para manter a ligação; "também as outras peças" e cancelar devolvem a seleção como estava.
- Tubos em L (sem par válido) não se ligam: aviso.

### Conectar e alinhar

- Mesmo fluxo; antes de transladar, gira o móvel para que a direção do seu conector fique oposta à do conector fixo (medido com o móvel a 15° em planta).

### Conectar em cadeia e Conectar e alinhar em cadeia

- Com dois ou mais elementos pré-selecionados, pede qual deles é o fixo. Sem pré-seleção, pede seleção múltipla.
- Iterativo: a cada passo, liga à cadeia o elemento de menor distância (par válido), só por translação na cadeia simples e com alinhamento na outra.

### Desconectar

- Pede o primeiro elemento e depois o segundo. Desliga os conectores que ligam um ao outro. A geometria não muda.

### Desconectar tudo

- Com a seleção (vários elementos), confere todos os pares e desliga todas as ligações entre eles.

### Tê e Tê com declividade

- Pede o principal e depois o ramal, clicando na parte do ramal a manter.
- Mede o ângulo do ramal com o principal, escolhe a peça (tê a 90°, junção a 45°) pela configuração de junção do projeto e recusa o ângulo fora das faixas dela (E78, a 75°). Dentro das faixas, endireita sempre o ramal em planta até o ângulo da peça, mesmo com desvio menor que a tolerância do conector (correção de 22/12/2026, medida a 85° no modelo padrão e a 88° no de esgoto); com o principal vertical, não há o que endireitar (E46). O giro é em torno da ponta já ligada ou, com as duas livres, da mais perto do principal, qualquer que seja o clique ou a ordem do desenho (E105 a E111 e E116).
- Ponto da junção: interseção do eixo do ramal com o eixo do principal. Divide o principal nesse ponto, insere o tê e leva a ponta do ramal até o tê.
- Com declividade: o ramal recebe a declividade do principal (1% medido), com a ponta do lado do tê na cota do principal naquele ponto. Sem declividade: o ramal mantém a sua e anda inteiro pela menor distância entre os eixos (a perpendicular comum) até o eixo dele encontrar o do principal; com os dois nivelados, só desce ou sobe (correção de 18/12/2026: o log do plugin de 25/11 registra no Tê a perpendicular comum como direção do movimento, no mesmo passo de alinhamento do Aparar).

### Aparar ramal e Aparar ramal com declividade

- Pede o principal e o ramal, cada um clicado na parte a manter.
- Apara ou estende os dois até a interseção dos eixos e liga com cotovelo, mantendo as partes clicadas (ramal cruzando ou parando antes do principal). O ramal não gira em planta: o cotovelo toma o ângulo que ele já tem (correção de 22/12/2026, medida a 85° e a 60° no modelo padrão, com a ponta distante livre ou ligada, e a 88°, 60° e 45° no de esgoto, com as pontas livres; o Hidro levava sempre a 90°). Com o clique na parte do principal que fecha a curva, o Revit não cria o cotovelo, e o plugin desfaz e avisa (E114 e E115).
- Tubo vertical visto em planta: as duas partes dele ficam no mesmo ponto, e o plugin mantém a de cima: no principal, desenhado para cima ou para baixo, mesmo com o plano de corte da vista mais perto da ponta de baixo (E143, E144 e E149), e no ramal, medido só desenhado para cima (E145); o Tê faz o mesmo com o ramal vertical (E146). O Hidro mantém a parte voltada para quem olha a vista (correção de 22/12/2026: ele recusava e pedia corte ou 3D). Para o Hidro, está de topo o tubo a até 1° da direção da vista e, no Tê, no Aparar e no Alinhar Ramal, é prumada o tubo a até 1° do prumo, a folga que o Conectar Prumada já usa: abaixo dela, a direção do desvio em planta não diz nada. A referência também não segue o desvio neles (medido em 22/12/2026 com 0,5 mm, E153, E154, E157 e E159 a E161).
- A primeira boca do cotovelo é a do ramal, e a segunda, a do principal. No plano horizontal, a peça sai igual nas duas ordens; com um tubo vertical, a ordem decide de que lado ela nasce (E128, E129, E132 e E136). Correção de 22/12/2026, achada num projeto real: o Hidro entregava o principal primeiro, e a luva e o anel saíam no ramal.
- Com declividade: o ramal recebe a declividade do principal.

### Alinhar ramal e Alinhar ramal com declividade

- Pede o principal e depois o ramal. Desloca o ramal inteiro pela menor distância entre os eixos (a perpendicular comum, com o principal tratado como reta ilimitada) até o eixo dele encontrar o do principal, sem ligar. Com os dois tubos quase nivelados, o movimento é quase todo vertical; com um deles inclinado ou vertical, também anda na horizontal (correção de 18/12/2026: no uso real, com a prumada como principal, o ramal andou de lado 3,2 mm em 04/12 e 7,9 mm em 18/12).
- Com declividade: a ponta perto do principal fica na cota dele e o ramal sobe com a declividade do principal.

### Alinhar 3D

- Pede o fixo e depois o móvel. Como no Conectar e alinhar, gira o móvel até a direção do conector escolhido ficar oposta à do conector fixo e o translada nos três eixos até os dois coincidirem, sem ligar. Com as bocas já opostas (E16), só translada.
- Uso real de 03/12, 04/12 e 18/12/2026 (correção de 18/12/2026; o E16 não precisou de giro): o giro foi de 90° nos três, e o Revit reverteu a transação nos três. Em 18/12, com a ponta distante do móvel ligada a um joelho, o Revit abriu o diálogo dele e o usuário cancelou.

### Girar conexão (45°, 90°, 180° e livre)

- Conexão pré-selecionada ou pedida. Exige exatamente uma ponta ligada: com as duas ligadas, recusa ("travada").
- Eixo: a origem e a direção do conector ligado. Gira a conexão pelo ângulo do botão, somado à posição atual (cliques repetidos somam).
- Girar livre abre uma janela com ângulos rápidos, sentido horário ou anti-horário e valor de −360° a 360° (não medido além da abertura da janela).

### Cotovelo para cima, para baixo, para a esquerda e para a direita

- Tubo pré-selecionado ou pedido. Com uma ponta livre, usa essa; com várias, pede um ponto e usa a ponta livre mais próxima do clique.
- Direção nova: para cima +Z, para baixo −Z; esquerda e direita giram a direção da ponta 90° em planta (esquerda no sentido anti-horário visto de cima).
- Cria um cotovelo de 90° pela regra do tipo e um tubo de 500 mm do mesmo tipo, sistema e diâmetro. O tubo original encurta o que o cotovelo ocupa.

### Extensão

- Conexão ou elemento com bocas livres, pré-selecionado ou pedido.
- Cria um tubo de 500 mm em cada boca livre, na direção da boca, com o diâmetro da própria boca e o tipo e o sistema do tubo ligado ao elemento; sem tubo ligado (aparelho), usa o tipo padrão do projeto.

### Apagar sistema

- Com a seleção, apaga os sistemas de tubulação a que os elementos pertencem. Os tubos e as conexões ficam. Mostra um aviso com quantos sistemas foram apagados.

## Medido no modelo de esgoto

Rodada de 25/11/2026 numa cópia QA de projeto real com conteúdo UnMEP (tipo "PVC Esgoto Série Normal", regras de junção Tê-Junção, Tê, Junção, Junção Invertida e Junção Dupla):

- **Tê: escolha da peça.** O plugin mede o ângulo do ramal com o principal em planta (em 3D quando um dos dois é vertical) e escolhe a peça pela configuração de junção do projeto: tolerância de 5° e junção em Y habilitada a 45°. Perto de 90° usa tê; perto de 45°, junção 45°. Em 25/11 só havia ramais a 90° e a 45° exatos, sem o que endireitar; a bancada de 22/12 mostrou que ele endireita também dentro da tolerância. Com o ramal a 45°, o plugin de referência escolheu a junção e falhou com aviso: a versão própria cria a junção pelo caminho do toco provisório de `DerivacoesDoRamal`.
- **Ramal em outra cota ou inclinado, versões sem declividade (Tê, Aparar, Alinhar ramal).** O ramal mantém a própria declividade e se desloca até a ponta da junção ficar na cota do principal. O Aparar troca a âncora quando a interseção fica atrás da ponta clicada, para manter a direção original do tubo.
- **Principal vertical.** O Tê funciona: sem endireitamento em planta, o tê fica na cota do ramal e o principal é dividido ali.
- **Giro repetido.** Soma o ângulo (0° → 90° → 180° com dois cliques de 90°).
- **Extensão a partir de aparelho.** Em E50, a boca livre do aparelho era DN 20. A referência criou nela um tubo DN 100 de 500 mm. No Hidro, a extensão deve preservar o DN da boca mesmo sem tubo ligado. A recusa "nenhuma tubulação ligada" só apareceu na referência no modo que copia o tubo ligado.
- **Conectar com aparelho como fixo.** Inconclusivo: o comando terminou com aviso, sem mudar o modelo.
- As conexões auxiliares que o conteúdo UnMEP acrescenta sozinho (anel de borracha, luva) vêm das preferências de roteamento do tipo, não do plugin.

Os recibos brutos (`.local/ensaios-revit/ferramentas-mep/recibos`) guardam o resto do que foi medido: sentido do giro, sinal da declividade, de onde se contam os 500 mm.

## Arquitetura

- **Core** (`src/TrichesMEP.Hidro.Core/FerramentasMep/`): regras puras sobre pontos e vetores (Geometria do Core): escolha do par de conectores e os motivos de recusa, vetor de translação, rotação de alinhamento, ordem da cadeia, direção do cotovelo, ponto da junção do tê e do canto, transferência de declividade, eixo de giro.
- **Revit** (`src/TrichesMEP.Hidro/Revit/FerramentasMep/`): leitura de conectores, seleção com filtros, transação com tratamento de falhas, criação de tê, cotovelo, redução e luva pelas preferências de roteamento (mesma base do Traçar Ramal), divisão de tubo.
- **Comandos** (`src/TrichesMEP.Hidro/Comandos/FerramentasMep/`): um `IExternalCommand` por ferramenta, com proxy no Loader.
- **Loader**: formato novo `lista` no `faixa.json`, um PulldownButton "Ferramentas MEP" com itens e separadores entre grupos (Conectar, Ramal, Conexões, Sistema). Valida como os outros formatos; `faixa-padrao.json` e testes do Loader acompanham.
- **Ícones**: um por comando, 16 e 32 px na lista e 128 px na dica, no padrão de `src/TrichesMEP.Hidro/Icons/README.md` (tubo cinza, conexão azul em perspectiva, seta de fluxo). Desenho próprio, sem partir de arquivo do plugin de referência.

## Testes

- Core: um teste por regra, com os casos da bancada como dados e os resultados medidos como esperado.
- Bancada: os mesmos casos rodam nas ferramentas próprias; os retratos são comparados com os recibos do plugin de referência (deslocamentos, conexões criadas, ligações e declividades).
- Loader: testes do formato `lista`.

## Etapas

Uma branch, um PR por etapa:

1. Loader com `lista`, botão Ferramentas MEP, Conectar (simples, alinhar e as duas cadeias), Desconectar (simples e tudo), Girar (45°, 90°, 180° e livre), Alinhar 3D.
2. Cotovelos (quatro) e Extensão.
3. Tê, Aparar ramal e Alinhar ramal, cada um com e sem declividade.
4. Apagar sistema.

## Escolhas (minhas, para o usuário conferir)

- Só tubulação nesta entrega. Elementos aceitos: qualquer elemento com conector de tubulação (tubos, conexões, acessórios, aparelhos) no Conectar, no Desconectar e na Extensão; conexões e acessórios no Girar.
- Todas as proxies `Cmd_` e os itens da lista entram no Loader já na etapa 1, para instalar o Loader uma vez só; comandos das etapas seguintes aparecem como "em breve" até chegarem.
- Valores fixos de 500 mm e 90° em cotovelos e extensão até existir a barra de opções.
- Tolerância angular (emenda de 18/12/2026): o Conectar e o Conectar em cadeia usam o limite fixo do plugin de referência, produto escalar até −0,95 (cerca de 18,19°), em qualquer projeto. O Tê lê a tolerância do conector no projeto, `PipeSettings.ConnectorTolerance` (sem essa leitura, 5°): ela escolhe a peça, limita o giro do ramal ligado e mantém como está o ramal com tomada no corpo. Desde 22/12/2026, não decide mais se o ramal de pontas livres é endireitado.
- Diâmetros diferentes no Conectar: insere redução pela regra do tipo. Na bancada de 22/12 (E79), a referência ligou direto, sem redução, as bocas de DN 100 e DN 75 a 12°; o Hidro recusa. A redução é peça reta: no Conectar e no Conectar em cadeia, se o par mais próximo tiver DN diferente, ele só vale com até 0,81° de desvio, o limite que a luva já tem no Traçar Ramal; acima disso, "mau alinhamento", sem procurar outra boca (emenda de 21/12/2026).
- Aparelho como fixo no Conectar (inconclusivo): aceito, com as mesmas regras de par.
- Tipo padrão da Extensão sem tubo ligado: o último tipo usado na sessão; na primeira vez, o tipo do tubo de referência do sistema da boca.
- Cotovelo esquerda/direita numa ponta vertical: usa as direções direita e cima da vista ativa. Medido em 22/12/2026 com a esquerda, numa planta: no prumo exato, a referência virou para −Y, para baixo na vista, e o Hidro para a esquerda da vista (E68); com o tubo 0,5 mm fora do prumo, a saída fica a 90° do desvio em planta nos dois plugins (E155).
- Vários elementos de uma vez (emenda de 23/12/2026, pedido do usuário, não medido na referência): os quatro cotovelos montam todos os tubos pré-selecionados numa transação, só com uma ponta livre em cada; sem pré-seleção, a Extensão pede um ou mais elementos até Concluir; e o Girar deixa selecionada a conexão clicada, para os cliques seguintes somarem.
- Sentido do Girar (não medido): anti-horário e horário valem na tela da vista ativa; o eixo do conector ligado é virado para quem olha. Com a vista paralela ao eixo, valem vistos da ponta do conector ligado.
- Nomes, textos e ícones próprios em português; os ícones passam pela aprovação visual do usuário antes do PR da etapa 1.
- Ramal com uma ponta já ligada (emenda de 18/12/2026): o Tê e o Aparar ramal, com e sem declividade, fazem dessa ponta a âncora, mesmo com o clique do outro lado; o ramal translada inteiro, e o Revit leva junto a peça ligada. É o que o Aparar do plugin de referência fez no uso real de 18/12 e o que o Aparar, o Tê e o Alinhar ramal dele fizeram na bancada de 22/12 (E81 a E85). O Alinhar ramal também move inteiro o ramal com uma ponta ligada, como o plugin de referência em 04/12 e 18/12. A regra da âncora fica na camada Revit (`FluxoRamal.Aplicar`), não no Core, e a prova é a bancada, não um teste do Core. A peça ligada ao ramal é conferida pela ligação e pela posição em relação a ele: numa ponta, em relação ao conector; numa tomada do corpo, pela distância até a ponta mantida, porque antes do commit o conector de curva pode andar com o comprimento do tubo. A orientação da peça não é conferida, porque ela pode inclinar com a declividade. No principal, a conferência continua completa. Os três recusam o ramal com as duas pontas ligadas, como a referência na bancada de 22/12 no Aparar (E71) e no Alinhar ramal (E74), onde movê-lo arrastaria a rede dos dois lados; no Tê, esse caso não foi medido. O Tê e o Aparar ramal recusam também a boca ocupada (a ponta que receberia a conexão já ligada). O Tê recusa também, antes de mover, o ramal ligado que giraria em torno dessa ponta mais que a tolerância do conector do projeto para chegar ao ângulo da conexão (medido no espaço; no ramal quase nivelado, é o giro em planta). Dentro dela, gira como a referência a 85° (E106): o joelho ligado não se move, e o desvio passa para a ligação entre ele e o ramal. A 75°, a referência recusa pelo ângulo, fora das faixas da junção (E78).
- Tê fora da tolerância (medido em 22/12/2026, E78): a referência recusa o ramal cujo ângulo está fora das faixas da junção. O Hidro endireita o ramal de pontas livres e recusa só o ligado.
- Tê com o ramal cruzando o principal (medido em 22/12/2026, E108): a referência mantém a ponta mais perto do clique, que pode ser a da parte não clicada. O Hidro mantém a parte clicada, como o comando pede.
- Tê com tomada no corpo do ramal (não medido, porque os modelos da bancada não têm família de tomada): dentro da tolerância, o Hidro não endireita o ramal, porque o giro tiraria a tomada do lugar; além dela, o comando recusa. Com as duas pontas livres, o Tê e o Aparar ramal continuam recusando o ramal com tomada que precise sair do lugar, como na 1.0.2.
- Aparar com curva fechada (medido em 22/12/2026, E114 e E115): com o ramal a 60° no modelo padrão e a 45° no de esgoto, manter a parte do principal que fecha a curva pede um cotovelo de 120° ou de 135°. O Revit não o monta, e a referência desiste. O Hidro também desfaz e pede para clicar na outra parte ou acertar o ângulo.
- Aparar em planta com a ponta de baixo da prumada já ligada (medido em 22/12/2026, E147): a referência mantém a parte de cima mesmo assim, corta a de baixo e deixa solto o joelho que estava nela. O Hidro recusa, pela regra da boca ocupada, e a mensagem manda clicar na outra parte em um corte ou em 3D. No projeto real, com duas prumadas no mesmo ponto da planta, o clique pega a de cima; a referência desceu 746 mm a ponta dela, por cima das peças existentes, ligou-a ao joelho novo e deixou solta a junção em que ela estava.
- Aparar com diâmetros diferentes (medido em 22/12/2026, E133 e E134): com o principal DN 100 e o ramal DN 50, a referência monta o joelho em DN 50 com uma redução excêntrica, e a ponta do principal sai 25 mm do eixo. O Hidro recusa, porque o principal sairia do eixo; com redução concêntrica, monta como a referência (E150 e E151).
- Aparar com declividade e ponta ligada (medido em 22/12/2026, E72 e E73): na referência, o resultado depende da ordem em que o ramal foi desenhado. Quando ele começa na ponta ligada, o joelho desce 29 mm e o caimento sai invertido. No Hidro, os dois casos dão o resultado do E72.
- Tê com declividade e ramal endireitado (medido em 22/12/2026, E111): na referência, o ramal fica com 1,0253% de caimento; no Hidro, com o 1% do principal. A cota da ponta distante difere 0,36 mm.
- Peça ligada que não pode andar (medido em 22/12/2026, E75): na referência, com o tubo seguinte fixado, o Revit abriu o diálogo e, mesmo com Cancelar, ficou um cotovelo 8 mm fora do eixo do principal, com uma redução no meio. O Hidro desfaz tudo e avisa.
- Rede no Tê, no Tê com declividade e na Junção ortogonal a 45° (emenda de 18/12/2026): vale a regra do Conectar Prumada (`73ec89a`), agora num lugar só, `FluxoTe.PreservarRede`. Com o mesmo tipo de sistema no principal e no ramal, o Revit funde as redes, e o id que fica pode ser o da rede do ramal: vale a rede que a metade mantida tem depois da ligação, e a outra metade tem de acabar nela. A bancada de 22/12 (E95, ramal criado antes do principal) mostrou o caso: a referência montou o Tê, a metade mantida do principal ficou com a rede do ramal e a outra, com uma rede nova; a versão 1.0.2 recusou, e a corrigida monta com as duas metades na rede do ramal. Com tipos diferentes, continua a rede original do principal. O plugin de referência não confere a rede: na bancada de 25/11, deixou um sistema extra de 2 elementos em 6 dos 7 Tês concluídos.
- Giro do Alinhar 3D (emenda de 18/12/2026): gira o móvel como o Conectar e alinhar, igual ao plugin de referência, mesmo com o giro dele revertido pelo Revit nos 3 usos reais; com as pontas livres, o giro concluiu na bancada de 22/12 (E86 e E76). Com as bocas já opostas, só translada.
- Diálogo do Revit (emenda de 18/12/2026): no Conectar, no Conectar e alinhar, nas cadeias e no Alinhar 3D, um erro do Revit no commit abre o diálogo nativo, como no plugin de referência. A solução escolhida ali, como Desconectar, é aplicada. As conferências do fixo e da ligação nova depois do commit continuam onde já existiam e podem reverter essa solução; as cadeias não têm conferência. Cancelar reverte tudo e avisa "O Revit reverteu a operação." No Conectar e alinhar com uma mangueira Haenke como móvel, ou com a adaptativa como fixo, e nos outros comandos, o erro continua revertendo sozinho, com o texto do Revit no aviso.

## Para quem constrói

- Organização interna de tipos e arquivos, nomes de classes e mensagens, desde que sigam o padrão do Hidro.
- Como desenhar e rasterizar os ícones (vetor próprio exportado para PNG pelo `tools/preparar-icones.ps1`).
- Ordem interna das tarefas dentro de cada etapa.
