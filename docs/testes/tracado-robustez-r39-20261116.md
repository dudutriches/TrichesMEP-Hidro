# Traçado interativo — R39, 16/11/2026

Pacote `0.2.0_20261116_r39`, assembly `0.2.0.2549`, commit do pacote `5063273e76308c49a98277a3eefa157e8e8a0fb4`. Instalado e carregado no Revit 2023. Os ícones de reservatório/documento e vaso permaneceram após reabrir o aplicativo, conforme observação visual CUA.

Offline: **361 Core + 48 Loader + 87 interface = 496 testes aprovados**. Manifesto com 70 arquivos conferidos. [Evidência estruturada](tracado-robustez-r39-20261116.json): 33 recibos com SHA-256, 17 comparações exatas de inventário/rede e quatro montagens medidas. Caminhos dos recibos são relativos à raiz do repositório; ficam em `.local/r39-20261116/recibos`.

| Cenário | Resultado e evidência |
|---|---|
| Ajustar no mesmo pixel | API, recibo 006: cursor invalidado, mesma ponta recapturada e primeiro clique coerente; nenhum elemento criado. O gesto completo por mouse não foi repetido. |
| Dois pedidos pendentes | API, 009: `PedirPelaVista` preserva o primeiro destino antes de `ProcessarAcao`. Não percorre mensagens Windows nem a política de entrada. |
| Falha de montagem e nova tentativa | 011–015: alvo de 20 mm fixado pela API; **Confirmar** pela UI reverte exatamente IDs/rede, mantém destino e mostra o motivo. **Ajustar destino** pela UI retorna à prévia; novo destino pela API e **Confirmar** criam 1 tubo e 1 conexão, continuando pela ponta real. |
| Esc, Desfazer e Refazer | 015–018: Esc preserva a montagem; Desfazer restaura a base e Refazer restaura a montagem com hashes exatos. |
| Clique duplo e alternância | 020–021: duplo clique fixa sem criar; Espaço alterna a rota e botão direito não cria com destino fixado. |
| Clique e Enter continuam | 022–024: clique posterior cria 3 tubos e 3 conexões; o primeiro clique seguinte só fixa. Enter cria 2 tubos e 2 conexões. A sessão segue pela ponta final real nas duas montagens. |
| Desfazer por montagem | 025–027: Esc mantém ambas; dois Desfazer retiram uma montagem por vez, restaurando os hashes dos estados anteriores. |
| Captura e ligação | 029–031: ponta `892390:0` capturada e fixada sem criar. A confirmação cria 1 tubo e 2 conexões; as duas portas do tubo novo estão conectadas e a sessão encerra. |
| Fluxo pelo botão | 032–033: **Traçar Ramal**, seleção da ponta `892453:1`, declividade de 1% e início da prévia pela UI. Esc encerra sem mudar IDs/rede. |

As sessões dos casos 005–031 foram iniciadas pelo harness; as ações UI indicadas foram realizadas por CUA. Os recibos registram estado após as ações, não uma gravação contínua da entrada.

Após arrastar a barra, o primeiro clique observado deixou a captura móvel (029); o seguinte fixou (030). Sem estado imediatamente anterior ao primeiro clique, não há defeito nem causa confirmados. A suspensão da entrada até o próximo `Idling` é uma hipótese. Nos recibos 022/024, o aviso de destino atrás da saída pertence à prévia móvel após continuar; a montagem concluída é demonstrada pelos elementos e pelos IDs da nova origem.

Somente a cópia QA estava aberta na sessão retomada, processo 22084. Base: 492 tubos; preparação: 4 tubos; estado final: 498 tubos, com duas montagens mantidas. A QA ficou aberta e modificada, sem sessão de traçado ativa. `project_saved=false`, `qa_saved=false`. O recibo 001 pertence à sessão anterior e não entra nas comparações da reabertura.

O arquivo RVT em disco tem última gravação em `2026-11-13T18:48:29.4758053Z`, anterior ao ensaio, e SHA-256 final `9271c1db5d183aa5ea0d85dc7d23256feab80e1279f4a83baaabd4a9f3dbfa69`. Não há hash inicial: não se declara igualdade entre hashes de disco antes/depois.

Pendentes: clique triplo; Esc no instante exato da montagem; gesto físico de recaptura no mesmo pixel; caminho de mensagens Windows para pedidos pendentes e controle com o segundo pedido após processar o primeiro. Permanecem os limites históricos de DPI, segundo monitor, famílias, diâmetros e aparelhos. A execução não repete integralmente a matriz r20–r37.
