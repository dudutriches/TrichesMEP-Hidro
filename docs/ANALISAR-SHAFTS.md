# Analisar Shafts

Procura, no pavimento da planta aberta, locais para um shaft que recebe as prumadas escolhidas. Mede a rota no entreforro, as vigas no caminho e a sobra de queda.

As prumadas chegam pela laje de cima, correm no entreforro até o shaft e descem por ele para o pavimento de baixo.

A leitura do modelo, a prévia e a inserção ainda não foram conferidas no Revit. O que falta ver está no [roteiro de homologação](HOMOLOGACAO.md#analisar-shafts).

## Uso

1. Abra a planta de piso do pavimento em que o shaft fica e clique em **Analisar Shafts**, no painel **Estudos Preliminares**. A janela encosta à direita do Revit e não o bloqueia.
2. Confira o **Nível analisado**, o **De cima** e o **De baixo**. Em **Fontes**, confira o papel do projeto aberto e de cada vínculo: **ARQ**, **EST**, **ARQ e EST** ou **Ignorar**. Duas revisões da mesma disciplina: deixe uma em Ignorar.
3. Em **Prumadas**, use **Selecionar tubos** para os tubos verticais de esgoto, gordura, serviço e ventilação. Onde não há tubo, informe a rede e o DN e use **Clicar ponto**. Tubos da mesma rede e do mesmo eixo contam como uma prumada.
4. Em **Áreas**, escolha as regiões preenchidas já desenhadas na planta:
   - **Sem shaft:** o shaft não entra, mas o tubo passa. As vagas de garagem da arquitetura entram sozinhas.
   - **Sem shaft e sem tubo:** nem o shaft nem o tubo entram, como em elevador, antecâmara e o duto dela. A escada modelada entra sozinha, venha da arquitetura ou da estrutura.
   - **Destino, opcional:** aonde o tubo chega no entreforro do pavimento de baixo. A região pode estar na planta de baixo: abra-a antes de usar **Escolher**.
5. Use **Ler alturas** e informe as que faltarem. Tamanho, declividade e descida em branco valem o padrão escrito ao lado.
6. **Analisar** mostra até 20 locais, um por face de pilar ou parede, em ordem de comprimento e, entre os parecidos, de sobra. Os descartados ficam à parte, com o motivo. **Meu ponto** acrescenta o lugar que você clicar.
7. Selecione uma linha para ver o shaft e a rota na planta. Marque os locais e use **Inserir marcados**.

O modelo só muda em **Inserir marcados**, e um Ctrl+Z desfaz a inserção inteira.

Esc cancela o cálculo; sem cálculo, fecha a janela. Abrir outro comando do Hidro ou trocar de projeto também a fecha.

## Como ler a lista

- **Local** diz o pilar ou a parede e a face. "Face norte" é a que olha para o +Y do projeto, que pode não ser o norte verdadeiro.
- **Rota** soma o caminho de cada prumada até o shaft e, dali ao destino, um tubo por rede.
- **Vigas** conta as vigas que descem abaixo da laje e sob as quais a rota passa; a viga no nível da laje, ou da laje mais baixa ao lado do tubo, não conta. **Paredes** conta as da arquitetura que ela atravessa.
- **Sobra** é a menor distância entre o tubo, já com a queda, e o ponto mais baixo em que ele cabe sobre o forro.
- **Forro mais baixo:** pela rota calculada, o tubo só passa se o forro baixar o valor mostrado, de até 30 cm. Na lista, a sobra aparece negativa. Esses locais vêm depois dos outros.
- **Situação** diz por que um **Meu ponto** foi reprovado. O que fazer aparece abaixo da lista, com a linha escolhida.
- **Já inserido:** o lugar já tem um shaft sugerido, com o código dele.
- **Não conferido:** a leitura do modelo ficou incompleta. O motivo aparece em **Resultado não conferido**, abaixo da lista, como um vínculo descarregado ou a falta de parede, porta e forro da arquitetura no pavimento. Prédio sem viga também sai assim: a leitura não sabe se a viga faltou, e quem confirma é você.

## Avisos que pedem decisão

- **Sobre parede fina:** a parede da arquitetura de até 6 cm, como a que só fecha um shaft, não impede o local. Ela muda com o shaft: combine com a arquitetura. Sozinha, ela não gera sugestão, mas **Meu ponto** encosta nela.
- **Sem pilar nem parede embaixo:** sem destino, a prumada continua descendo, e no pavimento de baixo não há pilar nem parede a até 10 cm do shaft. O local continua na lista: marque um destino ou combine com a arquitetura.
- **Solto no ambiente:** **Meu ponto** ficou a mais de 30 cm de pilar e parede. Pede aval da arquitetura.

## O que a conta não inclui

- O comprimento não inclui ventilação do desvio, inspeção nem dimensionamento do tubo. Também não inclui o pedaço entre a última célula da grade e o tubo no shaft.
- A sobra não conta a folga de 50 mm sob o tubo que a montagem costuma pedir.
- As zonas de sobrepressão do desvio não são conferidas.
- A descida de 80 mm na partida serve a joelho ou curva curta. Curva longa pede perto de 145 mm: aumente o valor na janela.

## Depois de inserir

A família **Shaft_Sugerido_TrichesMEP** vai do piso acabado ao fundo da laje e guarda código, prumadas, comprimento, vigas, sobra e avisos. A linha passa a **já inserido**, com o código, como SH-01. Nas propriedades, escreva em **Situação (Shaft)** uma destas palavras:

- **Sugerido:** a nova análise mostra o local como já inserido.
- **Aprovado:** o lugar fica ocupado.
- **Descartado:** a nova análise o ignora, e o código dele não se repete.

O campo é de texto. Qualquer outra palavra, como "Aprovada", conta como Sugerido.

Nenhuma análise altera nem apaga um shaft que já está no modelo. Só contam os shafts do nível analisado.

## Limites

- Não há conferência contra outras redes nem entre os tubos do próprio grupo.
- A rota é de estudo. Ela ainda pode virar 90° onde a folga ou a altura não deixam a diagonal; a norma pede duas curvas de 45°.
- A busca pode não ver passagem de menos de 27 cm (32 no DN 150).
- A rota não passa por cima de pilar nem de parede estrutural que não chega à laje: vai por baixo ou dá a volta.
- Cada prumada tem a rota calculada sozinha, e duas podem passar pelo mesmo lugar.
- Fora do papel EST, o elemento genérico sem classe IFC não é lido. Em ARQ e EST, a análise avisa.
- Passagem sem porta não é reconhecida: a sugestão pode estreitá-la.
- Forro exportado como revestimento genérico não é lido, e a janela pede o pé-direito.
- Telhado, borda de laje, massa, bloco e sapata ficam fora. Dos três primeiros sai um aviso. Laje de fundação e rampa da estrutura contam como laje.
- Em **ARQ e EST**, o piso de 70 mm ou mais que o modelo não diz estrutural conta como laje onde não há outra, e o resultado sai não conferido.
- Em **ARQ**, viga, pilar estrutural, rampa e parede estrutural não contam como estrutura. Se o arquivo traz a estrutura do prédio, escolha **ARQ e EST**.
- Porta ou janela sem volume entra pela caixa que a envolve.
- Em vínculo IFC, o elemento genérico com a palavra "vaga" no nome da família e 800 mm ou mais no menor lado vira área sem shaft.
- Parede e pilar curvos, ou parede em pedaços, só entram na lista quando um trecho comporta o shaft. Nos outros, use **Meu ponto**.
- Sem laje lida, a rota pode passar até 300 mm fora do piso.
