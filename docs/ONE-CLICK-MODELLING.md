# One Click Modelling

No Revit 2023, selecione duas ou mais peças do mesmo pavimento e abra **TrichesMEP Hidro → Modelagem → One Click Modelling**. Também é possível abrir o comando primeiro e concluir a seleção na vista. A prévia usa as coordenadas e os conectores sanitários livres das famílias do projeto ativo.

Escolha uma configuração e alterne entre **Planta**, **Isométrica**, **Trechos** e **Pendências**. As setas mostram o sentido do traçado. Os rótulos identificam as peças por tipo e ID do Revit. A tabela usa milímetros para DN e metros para extensão e cotas no sistema interno do modelo. Fechar a janela encerra o estudo. A ferramenta é de leitura e não cria tubulações permanentes.

## Como as alternativas são construídas

- Em banheiros, o lavatório pode chegar a uma entrada livre da caixa sifonada. Chuveiros e ralos secos precisam de uma entrada compatível. A bacia descarrega diretamente no ramal primário. O planejador considera a orientação das bocas, o desnível disponível, a ocupação das entradas e as cargas a jusante.
- As pias de cozinha e lava-louças seguem para o ramal de gordura. Tanques e lava-roupas seguem para o ramal de serviço. Para algumas famílias com nomes genéricos, o comando pede a confirmação do uso. Seleções com saída ocupada ou dados incompatíveis retornam o ID e o motivo da recusa.
- Para os diâmetros tratados pelo planejador, as alternativas usam as declividades mínimas recomendadas pela NBR 8160, 2% em DN 40, 50 e 75 e 1% em DN 100. A verificação abrange os trechos horizontais, as contribuições acumuladas, as mudanças de direção e as interferências entre as próprias tubulações propostas.
- A posição da tomada de ventilação considera a distância ao desconector e o DN do ramal. Para baterias de bacias, a prévia prevê tomadas de circuito e suplementares. Nas caixas com altura do fecho hídrico e diâmetro do corpo informados, esses valores também entram na validação.
- O comando pesquisa colunas verticais classificadas como ventilação no modelo hospedeiro a até seis metros de cada espera. Esse raio delimita a busca da ferramenta. Havendo DN e altura disponíveis, propõe a ligação acima do topo das peças, com aclive e chegada a 45°. A aba **Pendências** indica o ID da coluna proposta ou quantas esperas ainda precisam de destino.

## Leitura do resultado

Os finais dos ramais de esgoto, gordura e serviço são pontos propostos. A coordenação do projeto define os destinos definitivos, confere as interferências com a edificação e as redes existentes, a disponibilidade das conexões, a capacidade das prumadas e a continuidade da ventilação até a cobertura. Famílias simplificadas podem representar só o ponto de ligação. Confira a altura de transbordamento do aparelho real.

Quando faltam dados da família, a janela informa as hipóteses de carga e as verificações de corpo, sifão e unidade autônoma que se aplicam. O ramal de esgoto é dimensionado no intervalo DN 40 a DN 100. Uma seleção sem alternativa viável é recusada com o motivo. As premissas para consulta constam na ABNT NBR 8160:1999, especialmente nos itens 4.2, 4.3, 5.1 e 5.2 e nas tabelas 1, 2, 3, 5 e 8.
