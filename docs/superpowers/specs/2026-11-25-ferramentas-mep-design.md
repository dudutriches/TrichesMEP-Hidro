# Ferramentas MEP: design

Data: 25/11/2026. Branch: `feat/ferramentas-mep`. Plugin: TrichesMEP Hidro, Revit 2023.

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
- Alterar elementos fora dos selecionados ou já ligados a eles.
- Deixar o modelo meio alterado: cada comando é uma transação; falha reverte tudo e explica o motivo.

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
- Conectar exige sentidos opostos: o produto escalar das direções deve ficar perto de −1, dentro da tolerância angular do projeto (o plugin leu 5° num projeto e 10° no modelo de exemplo). Par fora disso: "mau alinhamento".
- Entre os válidos, vence o de menor distância. O log registra também o segundo melhor e a diferença.
- Conectar e alinhar, Alinhar 3D e a cadeia com alinhamento não exigem sentidos opostos.

### Conectar

- Pede o elemento fixo e depois o móvel.
- Translada o móvel (e os elementos pré-selecionados junto, se houver) até o conector escolhido coincidir com o do fixo, e liga os dois conectores. Com diâmetros iguais, liga direto, sem conexão nova.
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
- Mede o ângulo do ramal com o principal e escolhe a peça (tê a 90°, junção a 45°) pela configuração de junção do projeto; endireita o ramal em planta só quando o ângulo está fora da tolerância (ver "Medido no modelo de esgoto").
- Ponto da junção: interseção do eixo do ramal com o eixo do principal. Divide o principal nesse ponto, insere o tê e leva a ponta do ramal até o tê.
- Com declividade: o ramal recebe a declividade do principal (1% medido), com a ponta do lado do tê na cota do principal naquele ponto. Sem declividade: o ramal mantém a sua e desce ou sobe inteiro até a cota do principal.

### Aparar ramal e Aparar ramal com declividade

- Pede o principal e o ramal, cada um clicado na parte a manter.
- Apara ou estende os dois até a interseção dos eixos e liga com cotovelo, mantendo as partes clicadas (ramal cruzando ou parando antes do principal).
- Com declividade: o ramal recebe a declividade do principal.

### Alinhar ramal e Alinhar ramal com declividade

- Pede o principal e depois o ramal. Leva o ramal à cota do principal, sem ligar.
- Com declividade: a ponta perto do principal fica na cota dele e o ramal sobe com a declividade do principal.

### Alinhar 3D

- Pede o fixo e depois o móvel. Translada o móvel nos três eixos até o conector escolhido coincidir com o do fixo, sem ligar.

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

- **Tê: escolha da peça.** O plugin mede o ângulo do ramal com o principal em planta (em 3D quando um dos dois é vertical) e escolhe a peça pela configuração de junção do projeto: tolerância de 5° e junção em Y habilitada a 45°. Perto de 90° usa tê; perto de 45°, junção 45°. Quando o ângulo já está dentro da tolerância do alvo, não endireita o ramal. Com o ramal a 45°, o plugin de referência escolheu a junção e falhou com aviso: a versão própria cria a junção pelo caminho do toco provisório de `DerivacoesDoRamal`.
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
- Tolerância angular: a mesma configuração do projeto que o plugin de referência lê; quem constrói identifica qual (o valor mudou de 5° para 10° entre dois projetos). Sem essa leitura, 5°.
- Diâmetros diferentes no Conectar (não medido): insere redução pela regra do tipo.
- Aparelho como fixo no Conectar (inconclusivo): aceito, com as mesmas regras de par.
- Tipo padrão da Extensão sem tubo ligado: o último tipo usado na sessão; na primeira vez, o tipo do tubo de referência do sistema da boca.
- Cotovelo esquerda/direita numa ponta vertical (não medido): usa as direções direita e cima da vista ativa.
- Sentido do Girar (não medido): anti-horário e horário valem na tela da vista ativa; o eixo do conector ligado é virado para quem olha. Com a vista paralela ao eixo, valem vistos da ponta do conector ligado.
- Nomes, textos e ícones próprios em português; os ícones passam pela aprovação visual do usuário antes do PR da etapa 1.

## Para quem constrói

- Organização interna de tipos e arquivos, nomes de classes e mensagens, desde que sigam o padrão do Hidro.
- Como desenhar e rasterizar os ícones (vetor próprio exportado para PNG pelo `tools/preparar-icones.ps1`).
- Ordem interna das tarefas dentro de cada etapa.
