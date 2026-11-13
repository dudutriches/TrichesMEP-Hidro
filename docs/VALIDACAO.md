# Validação da separação

Este registro trata da extração de TrichesMEP Hidro em 13/11/2026. Provas históricas do TrichesMEP não substituem testes da nova distribuição.

## Pendências funcionais preservadas

- **Projeto ativo:** a partir de 0.2.0, Estudos oferece o próprio projeto e vínculos diretos carregados. As origens podem ser lidas separadamente ou em conjunto, com fase/opção explícitas, IDs separados e prévia revisável. A prova nativa é registrada separadamente dos testes offline.
- **IFC:** aliases incompletos podem ocultar nomes e pavimentos; dados ausentes exigem revisão manual. Não inferir população zero de uma coleta vazia.
- **Diagnóstico:** leitura e relatório não equivalem à homologação automática da rede ou do dimensionamento.
- **Traçar Ramal:** protótipo; não oferece modelagem automática completa de banheiros. A prévia é apresentada após a escolha do destino.

## Homologação nativa necessária

Em uma sessão Revit 2023 de QA, instalar o Hidro e verificar coexistência com as outras disciplinas, carregamento da aba, abertura de Estudos, leitura dos vínculos e exportação dos memoriais. Na branch do ramal, repetir reta, 45°, cancelamento e falha com rollback. Preservar projetos de produção.

Nenhuma instalação na sessão de Revit aberta nem salvamento de projeto está incluído nesta separação.

## Verificações da extração

Resultados locais da `main`, em Release/.NET Framework 4.8:

| Verificação | Resultado |
|---|---|
| Build completo, inclusive RevitDir personalizado sem barra final | 0 erros e 0 avisos |
| Core | 216 aprovados |
| Loader | 40 aprovados |
| Interface Node | 74 aprovados |
| Instalação PowerShell 5.1 com arquivos simulados | 14 verificações aprovadas |
| Cálculos, catálogo, estado, memorial e CSS | SHA-256 idêntico à origem |
| Seis arquivos visuais dos memoriais | SHA-256 idêntico à origem |
| Revisão independente | Caminho das referências normalizado; botão ampliado para 74 DIP com teste de largura |

O teste de instalação verifica coexistência por sentinelas, preservação na reexecução, rejeição de SHA adulterado e rejeição do manifesto antigo renomeado. Não representa carga de assemblies dentro do Revit. O CI roda Core, interface e esse ensaio de instalação; Loader e build completo continuam locais porque precisam das referências do Revit.

## Branch feat/tracar-ramal

Após restaurar somente o protótipo nessa branch: build completo com zero erros/avisos, **230 testes Core e 40 Loader aprovados**. A interface permanece com os mesmos 74 testes e os arquivos de cálculo/memorial inalterados. O ramal acrescenta 14 testes geométricos; não foi homologado novamente no Revit com a identidade Hidro.

O pacote da main foi instalado em uma pasta temporária de QA, com os 30 arquivos do manifesto verificados por SHA-256. Essa cópia não é a pasta de Addins do Revit.
