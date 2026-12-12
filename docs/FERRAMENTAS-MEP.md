# Ferramentas MEP e Criar Junções

Na aba **TrichesMEP Hidro**, o painel **Modelagem** reúne os menus **Ferramentas MEP** e **Criar Junções**.

## Conexão e movimento

- **Conectar** desloca o elemento móvel até o fixo pelo par de conectores livres mais próximo, com sentidos opostos dentro da tolerância angular do projeto. **Conectar e Alinhar** também gira o móvel para alinhar as bocas. Nos dois comandos, escolha o fixo primeiro, depois o móvel.
- **Conectar em Cadeia** e **Conectar e Alinhar em Cadeia** ligam os elementos selecionados um a um. Indique qual elemento fica fixo. Na versão com alinhamento, cada móvel também gira para alinhar as bocas.
- **Alinhar 3D** desloca o elemento móvel até as bocas coincidirem nos três eixos e as mantém desconectadas.
- **Desconectar** desfaz as ligações entre dois elementos. **Desconectar Tudo** desfaz as ligações entre os elementos selecionados. Ambos preservam as posições.
- **Girar 45°**, **Girar 90°**, **Girar 180°** e **Girar Conexão…** giram em torno da ponta ligada da conexão. **Girar Conexão…** permite escolher o ângulo.
- Quando um comando precisa mover um elemento fixado (*Pinned*), ele recusa o movimento e exibe um aviso.

## Tubos e ramais

- **Cotovelo para Cima**, **Cotovelo para Baixo**, **Cotovelo para a Esquerda** e **Cotovelo para a Direita** criam um cotovelo de 90° e 500 mm de tubo reto na saída. Se as duas pontas estiverem livres, clique perto da que deseja usar. Em tubo inclinado, a saída para cima ou para baixo mantém os 90° com o tubo. Em prumada, use esquerda ou direita conforme a orientação da vista.
- **Extensão de Tubo** cria 500 mm de tubo no eixo de cada boca de tubulação livre, com o diâmetro da boca.
- **Tê** liga o ramal ao principal por uma derivação. **Aparar Ramal** apara ou prolonga os lados escolhidos e os liga por um cotovelo. **Alinhar Ramal** ajusta a altura do ramal pela interseção dos eixos e mantém os tubos desconectados. Nas variantes **com Declividade**, o principal fornece a inclinação do ramal.
- **Recalcular Declividade** ajusta a inclinação da linha principal a partir de uma ponta de saída fixa e preserva as ligações da seleção.

## Sistemas de tubulação

**Apagar Sistema** remove os sistemas aos quais as peças selecionadas pertencem. Os tubos, as conexões e as ligações físicas ficam no modelo. Ao terminar, o comando informa quantos sistemas removeu.

## Criar Junções

Abra **Criar Junções** à direita de **Ferramentas MEP**.

- **Criar Inspeção Vertical** conecta o pé de uma coluna de esgoto ao coletor com uma junção e um joelho de 45°. Selecione os dois tubos em qualquer ordem. A ferramenta reconhece a coluna vertical e, no coletor com declividade, preserva a ponta mais baixa. Em coletor nivelado, considera as ligações e a posição do pé da coluna. Se as duas pontas livres estiverem à mesma distância, clique no lado que deseja manter. Os tubos podem ser de tipos de sistema diferentes. A montagem acomoda até 0,5 mm de afastamento lateral entre os eixos. O comprimento **A** começa em **150 mm (15 cm)** e pode ser alterado na janela. É medido entre a boca reta da junção e o encaixe do tampão. Se as duas peças se sobrepuserem, a ferramenta desfaz a montagem e pede um prolongamento maior. O joelho encaixa na saída oblíqua da junção. Nas famílias com o parâmetro **Ligação em Conexão**, a ferramenta ativa essa opção no joelho. O trecho de comprimento **A** fica na saída reta e recebe o tampão. A ferramenta usa as famílias das preferências de roteamento e também permite substituir um joelho que já ligue os dois tubos. As seleções salvas que continham esse joelho passam a incluir o novo.
- **Criar Inspeção Horizontal** liga dois tubos ortogonais em planta. Clique primeiro no coletor, no lado da saída, e depois no ramal, no lado que deseja manter. O ramal entra pela junção e pelo joelho de 45°. O acesso de inspeção prolonga o coletor no sentido oposto à saída e termina em um tampão. O comprimento inicial é **15 cm**, ajustável na janela. Se os tubos já estiverem ligados entre si por um único joelho, a janela avisa que ele será substituído.
  - A ferramenta mede as peças do projeto e preserva as declividades. Se o encaixe exigir elevar o ramal mais de 0,5 mm, ela testa a montagem, desfaz o ensaio e mostra a subida em centímetros e quais trechos serão afetados. A medida considera as bolsas das conexões e pode diferir do desnível no cruzamento.
  - **Subir e criar a inspeção horizontal** confirma a mudança. **Manter a cota atual** ou **Cancelar** encerra sem alterar o modelo. O coletor permanece na cota original. A ferramenta recusa o encaixe se precisar baixar o ramal ou se a subida afetar uma derivação, um aparelho ou uma peça fixada.
- **Junção Ortogonal a 45°** liga dois tubos perpendiculares em planta e mantém a declividade de cada um. Clique primeiro no coletor e depois no lado do ramal que deseja manter. Se o coletor estiver nivelado, clique no lado da saída. Quando as pontas se sobrepõem na vista e o lado depende do clique, use uma vista que mostre as duas pontas. Para tubos na mesma cota no cruzamento, o joelho e a junção trabalham a 45°. Para um ramal mais alto, a junção sobe a 45° e recebe um joelho nominal de 90°, como na montagem elevada da família 45_90. Se houver altura suficiente, a ferramenta insere um trecho reto a 100% entre as peças. Se for preciso subir o tubo de chegada para encaixá-lo no subcoletor, a ferramenta ensaia as montagens com as peças e o espaço disponíveis e mostra a menor subida que encaixa, em centímetros, com a quantidade de tubos e conexões que precisam acompanhá-lo. Escolha **Subir e criar a junção** para aplicar o ajuste. **Manter a cota atual** ou **Cancelar** encerra a operação. O trecho acompanha a subida até a primeira prumada ou ponta livre. Na prumada, só a extremidade desse trecho muda de cota. Uma derivação, aparelho ou elemento fixado no caminho impede a subida.

Consulte os [resultados de bancada](VALIDACAO.md) e o [registro dos ícones da faixa](ICONES.md).
