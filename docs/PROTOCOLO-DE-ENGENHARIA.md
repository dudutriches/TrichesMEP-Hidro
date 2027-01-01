# Protocolo de Engenharia Triches no Hidro

Este é o contrato de trabalho do produto para pessoas, Codex e Claude. As regras a seguir funcionam sem plugins instalados. Use Ponytail em toda alteração. Se houver duas soluções corretas, escolha a que preserva os requisitos com menos código e menos lugares para manter.

## Da causa à entrega

1. **Diagnóstico.** Confira branch, estado da árvore e base de destino. Preserve alterações em andamento. Localize a regra, os chamadores, a faixa, os consumidores por reflexão e os testes relevantes. Trate uma orientação técnica como hipótese até confirmar a premissa.
2. **Reprodução.** Para corrigir um defeito, demonstre o caso que falha e mantenha um controle que já funciona. Extraia da obra um exemplo anônimo e mínimo. Varie a ordem, a orientação ou a medida que determina a decisão. Nunca condicione o produto ao nome do cliente, a um ID do modelo ou a uma coordenada da obra.
3. **Implementação.** Reuse o código que já responde pela regra e corrija a causa comum. Preserve unidades, tolerâncias, mensagens e contratos. Remova o código que a mudança tornar obsoleto depois de conferir os consumidores. Comente a restrição externa que o código não consegue mostrar.
4. **Revisão.** Antes de cada PR, faça uma leitura independente do diff. Procure cópias parciais, dependências circulares, erros silenciados, esperas arbitrárias, perda de alternativas e testes enfraquecidos. Corrija os achados e repita as verificações afetadas. Registre no PR a decisão, os controles, as medições e as pendências.
5. **Integração.** Use uma branch curta e PR para a `main`. Aguarde o CI e a autorização de merge específica do PR. Commit e push, merge, instalação e release são ações distintas. Mantenha segredos, dados de clientes, identificadores reais e caminhos pessoais fora do Git e dos relatórios públicos.

## Onde fica cada decisão

| Área | Responsabilidade |
|---|---|
| Core | Regras, custos, dimensionamento, geometria e textos de domínio testáveis sem Revit. Cálculos comuns pertencem à área mais estável que conhece as unidades. |
| Add-in | Ler o modelo, converter unidades e coordenadas, montar e conferir elementos no contexto do Revit. Preservar cancelamento e um único Desfazer por ação. |
| Janelas e web | Entrada, acessibilidade e apresentação. Verificar teclado, cancelamento e a ponte. Evitar uma segunda implementação das contas do Core. |
| Loader | Carregar a versão e encaminhar os comandos. Manter independente do Core e do add-in. |
| Distribuição | Validar manifesto e conteúdo, testar em perfil isolado e preservar versões instaladas. |

## Antes de abrir o PR

Na raiz da cópia de trabalho, use Windows PowerShell 5.1. Para comparar com o destino, informe outra cópia limpa no SHA da base, com suas fontes e verificadores. Não aponte para outra frente com alterações. A cópia de referência deve ser confiável, pois será compilada.

```powershell
# Verificação rápida de arquitetura após editar
dotnet run --project tests/arquitetura -c Release -- --base ..\hidro-base

# Mesma comparação técnica de um PR, sem a autorização remota das referências
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\verificar.ps1 -SemRevit -RaizBase ..\hidro-base

# Estação com DLLs do Revit 2023, sem iniciar o programa
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\verificar.ps1 -RaizBase ..\hidro-base
```

Sem uma segunda cópia, rode o verificador sem `-RaizBase` e confira as comparações incrementais no PR. Os testes com dados privados devem ser repetidos na estação. Informe separadamente falhas, testes pulados e etapas não executadas.

## Verificações do GitHub

O job `core-e-interface` do [workflow](../.github/workflows/verificar.yml) preserva as verificações normais do Core, interface, scripts e pacote simulado. No evento de PR, compara o resultado do merge de teste com o SHA do destino.

| Verificação | Critério de recusa |
|---|---|
| [Arquitetura](../tests/arquitetura/README.md) | Método ou construtor C# novo acima de 25 decisões ou 140 linhas. Aumento de excesso legado em relação à medida da base, mesmo com margem na tabela. Nova exceção ou elevação de teto. |
| Dependências e cópias | Nova ligação entre namespaces que feche um ciclo de símbolos internos resolvidos pelo Roslyn. Aumento de cópias de um corpo completo de método ou construtor C# com pelo menos 80 tokens idênticos. A revisão cobre também trechos parciais, JavaScript, reflexão e símbolos externos. |
| [API](../tests/api-publica/README.md) | Perda de assinatura nos contratos versionados dos três projetos ou na API efetiva do Core do destino. As DLLs do Loader e do add-in são conferidas na estação. |
| [Geometria](../tests/regressao/README.md) | Divergência de saída nos layouts públicos em modo `-SoLayouts`, falha do instrumento ou ausência de resultados utilizáveis. O campo de tempo dos layouts é excluído. A suíte também verifica a referência de prédios sorteados. |
| [Desempenho](../tests/desempenho/README.md) | Aumento da mediana superior a 35% **e** a 2 ms. Investigue aumentos reproduzíveis, inclusive abaixo do limite. Confira mediana, p95, quantidade e geometria das soluções e meça as etapas nativas separadamente. |
| Testes | Falhas na suíte, nos autotestes dos verificadores ou na compilação. O resumo identifica os testes pulados. |

### Referências protegidas

Altere uma referência só com justificativa técnica, evidência comparativa e autorização explícita. O [controle de referências](../tools/conferir-referencias.ps1) abrange os limites de arquitetura, os contratos públicos, os casos de regressão, os prédios sorteados e o contrato do ensaio nativo. Ele considera também remoções e renomeações. O job executa o controle da base do PR. Somente na primeira adoção, enquanto esse arquivo não existe na base, executa o do PR.

Se esses arquivos mudarem, o proprietário do repositório deve comentar no PR a linha `/aprovar-referencias <SHA completo do último commit da branch>` e repetir o job. O próprio job informa a linha exata. O aceite é específico do commit e não dispensa nenhum teste. Agentes não devem emitir essa autorização em nome do proprietário. Mudanças intencionais de regra exigem explicar cada divergência e revisar o critério de comparação antes de integrar. Não substitua a base pelos resultados novos para obter aprovação.

O workflow devolve falha quando um controle reprova. Para impedir o merge na plataforma, a administração precisa exigir o job `core-e-interface` e PR na regra da `main`. O job sinaliza mudanças no próprio workflow e nos verificadores para revisão independente. Para exigir essa revisão mesmo se o YAML mudar, configure também uma regra no repositório.

## Bancada e manutenção

- Se mudar traçado ou implantação, execute a [regressão ampliada](../tests/regressao/README.md) e compare casos antes e depois. Um cálculo aprovado não comprova que as conexões reais montam.
- Para mudanças de leitura, interface, montagem ou gravação, siga a [homologação](HOMOLOGACAO.md). Use cópias descartáveis e autorização específica por sonda. Preserve o Revit do usuário. Informe o que foi compilado e o que realmente foi executado.
- A cada cinco PRs integrados, revise duplicações e dependências introduzidas no período. Na revisão mensal agendada, use as medições para diminuir a dívida e aplique Untangle Codebase na frente autorizada. Antes de cada release, confira a bancada completa e o instalador em perfil de teste. A execução mensal mede o estado atual. As comparações incrementais rodam nos PRs. A agenda do CI não abre o Revit.
