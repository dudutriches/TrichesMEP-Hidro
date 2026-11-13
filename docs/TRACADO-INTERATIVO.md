# Traçado interativo

## Uso

1. Abra uma planta de piso e clique em **TrichesMEP Hidro > Traçar Ramal**.
2. Selecione perto da ponta livre de um tubo sanitário e informe a declividade em %.
3. Mova o cursor na planta. A prévia apresenta o eixo e a largura do tubo, sem criar elementos.
4. Pressione **Espaço** ou **Alternar rota** para percorrer as alternativas disponíveis.
5. Clique na planta para fixar o destino. **Ajustar destino** retoma a prévia móvel.
6. **Confirmar** cria o ramal e encerra. **Confirmar e continuar** cria o ramal e usa sua ponta final real como origem seguinte.
7. **Esc/Encerrar** retira a prévia. Os trechos já confirmados permanecem; cada confirmação é um passo de Desfazer no Revit.

Roda e botão central mantêm a navegação. Enter confirma somente um destino já fixado. O clique no modelo nunca cria tubos.

## Rotas e precisão

Quando alinhado até 25 mm do eixo, o destino é projetado sobre a reta. Fora dessa faixa, as opções são desvio a 45° no final, no início ou central. Todas chegam ao mesmo ponto, com o DN da origem e a declividade informada. Só aparecem alternativas distintas com espaço mínimo para os segmentos; as conexões reais ainda são conferidas durante a montagem.

O ponto do cursor é livre na planta, sem captura automática de conectores ou snap nativo de geometria. A posição fica congelada em coordenadas do modelo ao clicar. Se pan, zoom, rotação ou tamanho da vista mudarem entre a prévia e o processamento do clique, a fixação é recusada para evitar um destino diferente do indicado.

A barra informa percurso horizontal, queda e cota final relativa ao nível do tubo. A prévia é projetada no plano de corte para ficar visível; a tubulação usa as cotas hidráulicas calculadas.

## Limites

- A origem continua sendo uma ponta livre, circular e aproximadamente horizontal de tubo sanitário reto.
- Não conecta automaticamente aparelhos, tubos de destino, junções, reduções ou ventilação; não verifica colisões nesta etapa.
- Mudar de documento/vista ou editar o modelo invalida a sessão. A confirmação revalida a origem e a conectividade física.
- Uma falha de montagem reverte toda aquela montagem. A continuação usa IDs reobtidos após commit, não conectores antigos.
- O hook de entrada pertence somente à thread e ao viewport do Revit. O timer só solicita contexto da API; desenho e transações ficam fora do callback de entrada.

## Evidência

Verificações offline: build Release sem erros/avisos; 298 testes Core, 40 Loader e 87 da interface aprovados. Incluem rota, projeção em planta girada, congelamento de câmera, foco/teclas, cancelamento e estado da continuação.

Os ensaios nativos desta revisão são registrados separadamente. Testes de matemática e estado não provam DPI, captura de cursor, famílias de conexão, Undo/Redo nem interação dentro do Revit.
