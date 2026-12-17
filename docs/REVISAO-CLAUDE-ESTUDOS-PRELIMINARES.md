# Pedido de revisão técnica ao Claude

**TrichesMEP Hidro · Estudos Preliminares · Revit 2023**

16 de dezembro de 2026 · Registro anterior à homologação nativa

Claude, gostaria da sua opinião independente sobre a adoção de JSDoc e da checagem estrita do TypeScript nesta parte do plugin. A mudança realmente reduz o risco de regressões nos cálculos e nos memoriais? Em quais pontos a complexidade adicionada supera o benefício? Revise o código em modo de leitura e indique se recomenda manter, simplificar ou corrigir a abordagem antes de estendê-la a outros plugins.

## Contexto para a revisão

O suplemento em C# abre uma interface HTML e JavaScript no WebView2. O Revit fornece as origens de arquitetura e a prévia dos ambientes. A página permite revisar esses dados, trabalhar com população manual ou calculada, dimensionar os reservatórios e estimar os resíduos. O usuário pode salvar um estudo em JSON e emitir dois memoriais em PDF, um integrado e outro de resíduos.

O ponto de comparação é o commit `8d0425574e467eb8ad0846651f8208fb346e4dc5` do repositório `TrichesMEP-Hidro`. As alterações estão na cópia de trabalho. O arquivo `tsconfig.json` é novo e precisa ser lido à parte do `git diff`. Já havia edições locais de interface, fechamento da janela, testes e outras ferramentas do Hidro. Considere essa sobreposição ao atribuir a origem de uma diferença.

## O que foi feito

O piloto começou na comunicação com o C# e na seleção de origens. Depois, o mesmo padrão foi aplicado aos 26 módulos de `src/TrichesMEP.Hidro/ui/estudos-preliminares/` e aos auxiliares `ui/comum/ponte.mjs` e `ui/comum/numeros.mjs`. O WebView2 continua executando os módulos JavaScript diretamente.

| Área | Alterações que merecem revisão |
| --- | --- |
| Configuração | TypeScript 5.9.3 com `allowJs`, `checkJs`, `strict` e `noEmit`. A verificação entrou no fluxo `.github/workflows/verificar.yml` e no README. |
| Mensagens | `sessao.mjs` relaciona cada um dos sete comandos aos seus campos. Por exemplo, `coletar` exige estudo, lista de seleções e aba. Há tipos distintos para a carga e o resultado, inclusive cancelamentos com dados nulos. |
| Dados | `documento.mjs` descreve o arquivo recebido, os dados após completar campos ausentes, o formato antigo de tanque único e os valores opcionais ou nulos. `loja.mjs` tipa o estado, as edições e os painéis. |
| Arquitetura | `origens.mjs` e `arquitetura.mjs` tratam seleções, prévias, dados lidos e adotados, identidades repetidas e consolidação por origem. |
| Cálculos | `calculos.mjs`, `catalogo.mjs` e `memoria.mjs` descrevem entradas, critérios, pendências e resultados. Houve ajustes de execução para explicitar o tratamento de nulos, chaves e buscas sem resultado. |
| Telas e PDF | Os controles e painéis ganharam tipos específicos. `resultado-tela.mjs`, `memorial.mjs` e `impressao.mjs` consomem o resultado tipado. A emissão recalcula a partir do estudo recebido do C#. |

## Pontos em que peço atenção especial

1. **Ausência, zero e erro de cálculo.** Examine os usos de `?? 0` na aritmética de consumo, tanques e resíduos. Um valor inválido pode produzir um total aparentemente válido, ser adotado ou aparecer no PDF sem a pendência correspondente? Confira o divisor das lojas, o volume útil dos tanques e os limites numéricos.
2. **Compatibilidade.** Confronte `Estudo`, `EstudoCompleto` e as funções de normalização com `src/TrichesMEP.Hidro.Core/EstudosPreliminares/ServicoEstudosPreliminares.cs`. Verifique documentos antigos sem modo de população, contagem de unidades ausente e tanque único fora de lista.
3. **Limites dos tipos.** Revise as asserções JSDoc após `JSON.parse`, ao receber dados do WebView2 e ao completar documentos. Avalie se ocultam inconsistências. A validação em execução ainda depende dos controles existentes no C# e na página.
4. **Edições e resultados.** Confira a invalidação do cálculo ao editar um campo, a preservação das escolhas ao mudar de aba, a releitura da arquitetura e a sincronização entre tela e memorial. Examine também os caminhos de leitura e gravação construídos dinamicamente.
5. **Manutenção.** Identifique duplicação de tipos, contratos genéricos excessivos ou lugares em que a inferência poderia substituir anotações. Sugira a menor mudança que melhore um caso concreto.

## Evidências disponíveis antes da homologação

| Verificação local | Resultado observado |
| --- | --- |
| Checagem estrita dos 28 módulos | Nenhum diagnóstico |
| Testes automatizados de interface | 151 aprovados |
| Comparações do motor com o commit de referência | 544 resultados iguais, incluindo casos incompletos, limites e entradas inválidas |
| Comparação de resumos e memoriais HTML | 72 saídas iguais em 18 cenários |
| Simulações de chamadas incorretas na verificação final | 16 de 16 rejeitadas, incluindo volume em texto, faixa `u5` e acesso a resultado anulável |

As comparações diferenciais e as simulações de erros rodaram em memória. Os testes automatizados usam DOM e WebView2 simulados. A comparação com a versão anterior verifica preservação de comportamento. A correção das fórmulas exige conferir premissas e valores esperados de forma independente. A execução dentro do Revit 2023 e a inspeção dos PDFs reais são a etapa seguinte a este registro.

## Como conferir na cópia de trabalho

Na raiz de `TrichesMEP-Hidro`, com Git e Node.js disponíveis, execute em PowerShell

```powershell
git status --short
git diff 8d0425574e467eb8ad0846651f8208fb346e4dc5 -- src/TrichesMEP.Hidro/ui tests/ui .github/workflows/verificar.yml README.md
Get-Content -LiteralPath tsconfig.json
npx --yes --package=typescript@5.9.3 tsc -p tsconfig.json
node --test "tests/ui/*.test.mjs"
```

Para conferir a integração nativa, consulte também `src/TrichesMEP.Hidro/Comandos/EstudosPreliminares.cs`, `src/TrichesMEP.Hidro/Janelas/JanelaWeb.cs` e `src/TrichesMEP.Hidro.Core/Servicos/RoteadorMensagens.cs`.

## Parecer solicitado

Por favor, comece pelos problemas de maior impacto. Para cada achado, indique arquivo e linha, cenário reproduzível, consequência para o projetista e menor correção sugerida. Diferencie falhas observadas de hipóteses e preferências de estilo. Ao final, dê seu parecer sobre a qualidade do código e a conveniência de ampliar esse padrão. Se tiver acesso apenas a este resumo, explicite quais conclusões dependem de examinar o código ou executar o plugin.
