# Traçado interativo — plano de implementação

> **For agentic workers:** execução nesta sessão com tarefas independentes delegadas, integração e revisão final. Autorização do usuário já recebida.

**Goal:** prévia móvel, alternativas de rota, destino ajustável e continuação pela última ponta.
**Architecture:** Core calcula alternativas e conversão de coordenadas; sessão Revit modeless mantém estado e coordena entrada, desenho e montagem em contexto da API.
**Tech Stack:** C#/.NET Framework 4.8, Revit 2023, WPF, DirectContext3D e APIs Win32 restritas à thread.
**Spec:** ../specs/2026-11-13-tracado-interativo-design.md

## Restrições globais e revisão

- Preservar o destino, DN e declividade, sem elementos durante a prévia.
- Não misturar pixels físicos e DIP; verificar orientação e zoom.
- Cliques e teclas fora da vista não devem ser tomados de outro comando.
- Confirmar exige destino fixado e desenho válido; entrada repetida não duplica montagem.
- Mudança do modelo/vista encerra a sessão; rollback e continuação não retêm conectores obsoletos.

## Etapas

- [x] Core: acrescentar `AlternativaRamal` e `TracadoRamal.CalcularAlternativas` preservando `TentarCalcular`; testes de destino, queda, lados, eixo rotacionado, mínimo, duplicatas e entradas inválidas. Criar projeção de cursor testável sem Revit.
- [x] Entrada e estado: `EntradaViewportRamal` captura movimento/cliques/atalhos somente na vista da sessão; política testável e remoção determinística do hook. Não chamar API Revit no callback.
- [x] Montagem e desenho: `PreviaRamal.Atualizar/Ocultar` aceita 2–4 pontos e reinicia confirmação de desenho; `MontadorRamal.Montar` monta todos os vértices e retorna IDs do tubo/conector finais, após conferência.
- [x] Sessão e barra: `SessaoTracadoRamal` coordena cursor, destino fixo, alternativas, confirmação/continuação e invalidadores; `BarraTracadoRamal` apresenta estado e ações. `TracarRamal` inicia a sessão depois da seleção inicial e declividade.
- [x] Verificar: testes Core/Loader/UI, build Release, revisão independente. Preparar/rodar QA nativo somente se a sessão estiver livre, em cópia própria. Instalar somente após verificações apropriadas, registrar limites de prova e publicar a branch de desenvolvimento.

## Critérios de aceitação

Três alternativas quando há espaço; uma reta alinhada; todas terminam no destino mostrado. Clique fixa sem criar; ajuste retoma cursor; confirmar cria uma montagem; continuar usa a ponta final real. Esc antes da confirmação não altera o modelo. Falha reverte a montagem inteira. A prévia e a entrada são removidas em todos os encerramentos.

## Resultado

R04 instalada e ensaiada no Revit 2023. As quatro funções solicitadas, entrada pelo botão, cancelamento, montagem, continuação e Undo/Redo foram verificadas em QA própria. Escopo, limites e evidências: [TRACADO-INTERATIVO.md](../../TRACADO-INTERATIVO.md) e [resumo nativo](../../testes/tracado-interativo-r04-20261113.json). Os três documentos anteriores foram preservados; a QA permanece aberta e sem salvar as duas montagens de teste.
