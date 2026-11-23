# One Click Modelling

No Revit 2023, abra **TrichesMEP Hidro → Modelagem → One Click Modelling**, selecione duas ou mais peças do mesmo pavimento e clique em **Concluir**. A primeira opção aparece diretamente na vista ativa. Se as peças já estiverem selecionadas ao abrir o comando, a prévia usa essa seleção.

Com a prévia aberta, pressione **Espaço** para passar à próxima configuração. Observe a posição proposta das peças e por onde os ramais chegam a elas. Em planta, a prévia usa as linhas de representação que o Revit fornece para a família na vista, incluindo sua simbologia quando disponível. Em 3D, a posição proposta é representada com a geometria da instância selecionada. A ferramenta ensaia a montagem com tubos e conexões temporários, guarda o desenho e desfaz o ensaio. **Esc** encerra a comparação e remove os desenhos da vista.

**Detalhes → Conexões** lista as peças que o Revit montou na alternativa atual. Para cada família e tipo, a tabela mostra a rede, os DNs das bocas, o ângulo dos joelhos e das derivações e a quantidade. As notas de catálogo identificam a série de tubos utilizada quando aplicável. As abas **Planta**, **Isométrica** e **Trechos** mostram o esquema e as medidas da proposta. No esquema, as setas indicam o sentido do traçado e os rótulos identificam os aparelhos por tipo e ID do Revit. A tabela de trechos usa milímetros para DN e metros para extensão e cotas no sistema interno do modelo.

## Onde aparecem os joelhos e as conexões

Na vista do Revit, aproxime uma mudança de direção para ver o joelho encaixado entre os tubos. A barra da prévia indica quantas conexões a opção desenhou. Um trecho reto de mesmo DN segue contínuo. Onde muda o diâmetro, a ferramenta procura uma transição. Onde um ramal desemboca no coletor ou nasce uma tomada de ventilação, o ângulo, o sentido do fluxo e os diâmetros das três portas definem o encaixe procurado. Tubos que apenas se cruzam na projeção em planta continuam independentes.

Para cada trecho, o comando procura um tipo de tubo e um sistema usados no projeto que admitam o DN previsto. Dá preferência à ligação já existente na peça e considera o diâmetro, o pavimento e a proximidade. As **Preferências de roteamento** do tipo de tubo determinam as famílias que o Revit pode usar para montar o joelho, a transição ou a derivação. Nos encaixes aceitos, a prévia mostra a geometria da família e os tubos aparados em suas bocas.

Nas junções, a montagem começa pelas regras de roteamento ativas. Se o primeiro encaixe falhar, o comando pode experimentar outra junção da mesma lista, uma redução compatível ou uma cópia temporária de um exemplar do projeto com os DNs e os ângulos adequados. A peça só aparece como conexão montada depois da conferência das bocas e das ligações físicas entre os tubos.

Se um joelho esperado não aparecer, abra **Detalhes → Pendências** naquela opção. A mensagem indica o impedimento, por exemplo um DN sem tipo de tubo compatível, uma família que não atende ao ângulo proposto ou um segmento curto demais para acomodar as bolsas das conexões. O trecho pode continuar visível como trajeto proposto. Para conferir outra montagem, volte à vista e pressione **Espaço**.

## Posições propostas

- A implantação atual serve de referência. Para uma caixa sifonada próxima a uma bacia, as opções à direita e à esquerda são relativas à frente da bacia. O cálculo reserva 100 mm entre as bordas como folga de estudo.
- Para um ralo linear, o comando identifica a parede que serve de referência ao chuveiro e procura a primeira parede física oposta no perímetro levantado. O ralo acompanha o eixo da parede, com 30 mm de folga de estudo. Quando apenas o perímetro do ambiente está identificado, confira o fechamento real do box nas pendências.
- Se o projeto ou vínculo não fornecer ambiente, espaço ou base de box, a ferramenta pode reconhecer um recinto retangular pelas faces físicas de quatro paredes. O corte fica 900 mm acima do nível da peça. Um vão de porta que interrompa o contorno nesse corte, um lado incompleto ou uma divisória interna impede essa inferência.
- Ao reposicionar uma peça, o estudo desloca suas bocas, gira os eixos com a família e calcula novamente o esgoto e a ventilação. O contorno proposto precisa caber no recinto e liberar os demais equipamentos considerados. As folgas de estudo devem ser compatibilizadas com os acabamentos e o catálogo da peça.
- Quando faltam perímetro, orientação, referência de parede ou dimensões suficientes, o comando mantém as peças na posição atual e apresenta os traçados viáveis. Em **Detalhes → Pendências** aparece o motivo de uma configuração ter sido descartada.

## Como as alternativas são construídas

Ralos lineares de catálogo podem trazer várias bocas de conexão. Quando a família não define uma única saída sanitária, confirme se o ralo é seco ou sifonado e escolha a boca que será usada na instalação. O comando mostra o DN, o ID, a posição em milímetros e o eixo de cada boca livre no sistema local da família. A indicação **classe indefinida** significa que a instância não declara o sistema daquela boca. Confira sua destinação sanitária no projeto. A prévia registra a decisão nas pendências. Confira o fechamento das demais bocas e o desconector conforme o modelo do fabricante.

- Em banheiros, o lavatório pode chegar a uma entrada compatível da caixa sifonada. Chuveiros com descarga sanitária e ralos secos precisam dessa ligação. O chuveiro com apenas portas de água indica a posição do banho. Ao selecionar esse chuveiro e um ralo seco, a ferramenta procura uma caixa existente com ligação viável no mesmo recinto. Se houver mais de uma candidata, selecione a caixa desejada. A bacia descarrega diretamente no ramal primário.
- Peças com saída já ligada entram como estudo de substituição. A prévia indica os IDs e considera as cargas selecionadas. Em caixa sifonada, uma entrada ocupada só pode ser redistribuída se o percurso físico pelos tubos e conexões terminar exclusivamente em aparelhos selecionados. Havendo entrada com contribuição externa ou desconhecida, a ferramenta pede a revisão da seleção. A rede a jusante e as reconexões precisam ser conferidas no projeto.
- As pias de cozinha e lava-louças seguem para o ramal de gordura. Tanques e lava-roupas seguem para o ramal de serviço. Para algumas famílias com nomes genéricos, o comando pede a confirmação do uso.
- Para os diâmetros tratados pelo planejador, as alternativas usam as declividades mínimas recomendadas pela NBR 8160, 2% em DN 40, 50 e 75 e 1% em DN 100. A verificação abrange os trechos horizontais, as contribuições acumuladas, as mudanças de direção e as interferências entre as próprias tubulações propostas.
- A posição da tomada de ventilação considera a distância ao desconector e o DN do ramal. Para baterias de bacias, a prévia prevê tomadas de circuito e suplementares. Nas caixas com altura do fecho hídrico e diâmetro do corpo informados, esses valores também entram na validação.
- O comando pesquisa colunas verticais classificadas como ventilação no modelo hospedeiro a até seis metros de cada espera. Esse raio delimita a busca da ferramenta. Havendo DN e altura disponíveis, propõe a ligação acima do topo das peças, com aclive e chegada a 45°. A aba **Pendências** indica o ID da coluna proposta ou quantas esperas ainda precisam de destino.

## Leitura do resultado

Os finais dos ramais de esgoto, gordura e serviço são pontos propostos. A coordenação do projeto define os destinos definitivos, confere as interferências com a edificação e as redes existentes, a disponibilidade das conexões, a capacidade das prumadas e a continuidade da ventilação até a cobertura. Famílias simplificadas podem representar só o ponto de ligação. Confira a altura de transbordamento do aparelho real.

Quando faltam dados da família, a janela informa as hipóteses de carga e as verificações de corpo, sifão e unidade autônoma que se aplicam. O ramal de esgoto é dimensionado no intervalo DN 40 a DN 100. Uma seleção sem alternativa viável é recusada com o motivo. As premissas para consulta constam na ABNT NBR 8160:1999, especialmente nos itens 4.2, 4.3, 5.1 e 5.2 e nas tabelas 1, 2, 3, 5 e 8.
