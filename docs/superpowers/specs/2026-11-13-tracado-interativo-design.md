# Traçado interativo — escopo aprovado

O usuário autorizou prévia acompanhando o cursor, alternativas de rota, ajuste do destino e continuação pela última ponta, inspirados numa ferramenta de terceiros.

Decisão de implementação: evoluir o comando existente em uma sessão modeless, com DirectContext3D, Idling e ExternalEvent. Reutilizar o padrão próprio de captura restrita à thread e à janela da vista; callbacks de entrada não chamam a API Revit. Nenhuma dependência binária de plugins de terceiros nem do TrichesMEP SPDA.

Fluxo: selecionar ponta livre sanitária e declividade; mover o cursor na planta; Espaço alterna a rota; clique fixa o destino; a barra permite ajustar o destino, confirmar ou confirmar e continuar. Esc encerra a prévia. Cada confirmação corresponde a uma transação e um passo de Desfazer; encerrar a sessão mantém somente os trechos já confirmados.

Rotas: reta quando alinhado (tolerância existente de 25 mm); desvio 45° no final (dois trechos), no início ou central (três trechos, saída paralela ao tubo original). Apresentar somente alternativas distintas e geometricamente válidas, todas no mesmo destino, com DN herdado e declividade contínua. Sem rotas para trás, ligações em aparelhos/rede de destino, dimensionamento automático, colisões ou ventilação nesta etapa.

O cursor é convertido da área real da UIView para coordenadas da planta, respeitando orientação, pan e zoom. Fixar o destino congela coordenadas de modelo, não pixels. Não atribuir precisão de snap nativo à posição livre do cursor. A barra informa comprimento, queda, cota final e estado. Apenas a confirmação explícita cria elementos; o clique no modelo fixa o ponto.

Segurança: mudanças de documento, vista ou modelo invalidam a sessão; não manter transação aberta durante navegação. Revalidar origem antes de montar; rollback integral em falha. Continuação obtém o conector final real por ID após montagem. Retirar desenho, hooks e eventos ao sair. Não interromper trabalho em andamento no Revit para executar QA.

Alternativas consideradas: manter PickPoint e confirmação modal não atende à prévia móvel; reimplementar toda a ferramenta de terceiros amplia o escopo. A sessão interativa reutilizando o montador cobre o pedido e conserva as verificações existentes.
