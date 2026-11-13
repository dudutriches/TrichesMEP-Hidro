# Origem e separação

Solicitação: criar TrichesMEP Hidro com repositório próprio, separado de TrichesMEP Furações e SPDA.

Repositório de origem: `dudutriches/TrichesMEP`. Extração seletiva realizada em 13/11/2026. O histórico anterior permanece nesse repositório; o novo inicia com os módulos de Hidro. Nenhuma branch antiga foi removida, renomeada ou integrada automaticamente.

| Origem | Commit | Conteúdo aproveitado |
|---|---|---|
| `hidrossanitario/estudos-preliminares` | `f01d96a4e7b32a3937620ed81050acc6cd06d70e` | Estudos, memoriais, diagnóstico, integração Revit e testes |
| `origin/main` | `a7d47e7b1f6c82fac0c4eb7fe8406a0d0d5ba28b` | Loader e infraestrutura de empacotamento/instalação adaptados |
| `hidrossanitario/tracar-ramal-prototipo` (clone local) | `1e928f2fd85fc7776e9f1da672efda5b439c0822` | Core geométrico, comando, montagem, prévia e testes do ramal |

## Independência

- Assemblies/namespace `TrichesMEP.Hidro`, `TrichesMEP.Hidro.Core` e `TrichesMEP.Hidro.Loader`.
- Aba, proxies, chave AppDomain, caminhos de dados e instalação próprios.
- Apenas geometria e infraestrutura genéricas necessárias foram extraídas; nenhum motor de Furações ou SPDA foi transportado.
- Os recursos gráficos dos memoriais foram preservados. O ícone genérico antes chamado `spda-risco` foi renomeado para `estudos-preliminares`.
- Sem DLLs de plugins de terceiros, modelos de empreendimentos ou resultados privados de QA.

## Limites mantidos

O protótipo Traçar Ramal teve ensaios anteriores no Revit sob a identidade antiga. Isso não comprova instalação, coexistência ou execução desta nova distribuição. A prova nativa deve ser repetida após instalar o Hidro em uma sessão de QA.

A leitura incompleta de um IFC não indica população zero. Dados coletados continuam revisáveis; água e resíduos mantêm critérios próprios. Diagnóstico e Estudos mantêm suas pendências de homologação.
