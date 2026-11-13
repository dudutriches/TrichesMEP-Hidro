# Interface de Estudos Preliminares — 13/11/2026

Refinamento solicitado a partir do aplicativo local Recalque, referência `recalque-potavel_49.html`.

## Direção aplicada

- Seções com superfície própria e cabeçalho delimitado; títulos de 23 px e números de 16 px em selo de 36 px.
- Hanken Grotesk e Bricolage Grotesque reutilizadas dos arquivos locais já distribuídos com os memoriais.
- Campos de 15 px, controles com altura mínima de 42 px, valores de resumo de 28 px e unidades menores.
- Navegação lateral com seção atual; abaixo de 850 px, navegação horizontal. Nenhuma seção é ocultada.
- Azul para água e verde para resíduos. Temas escuro e claro; foco de teclado visível.
- Imagem de reservatório e documento de 72 px no cabeçalho (56 px em áreas menores que 520 px).
- Janela solicitada de 1280 × 860 DIP, limitada à área de trabalho, redimensionável até 780 × 520 DIP.

O espaço nativo de `LargeImage` do Revit permanece em 32 px. O preparo remove margens transparentes mantendo a proporção: Estudos passa de 25 × 21 para 30 × 27 px visíveis, Diagnóstico de 27 × 28 para 29 × 30 e Traçar Ramal de 24 × 26 para 29 × 30. Originais preservados. A imagem da janela é copiada para dentro de `ui`, raiz publicada pelo WebView2.

## Limites da alteração

Estado, critérios, cálculos, coleta e conteúdo dos memoriais não foram modificados neste refinamento. `estudos-impressao.css` conserva as regras anteriores completas e é carregado somente em `print`, antes de `memorial.css`. A capa e a logo dos memoriais permanecem intactas.

## Verificação

- 77 testes Node aprovados, incluindo adoção explícita, preservação de dados manuais e emissão dos memoriais.
- Compilação Release sem erros ou avisos.
- Preparo dos ícones executado no PowerShell 5.1, determinístico; PNGs 16/32/128 com transparência.
- Inspeção em navegador: largura ampla e prévias reais em iframes de 1280, 780 e 390 px. Temas claro e escuro, navegação e cabeçalhos conferidos. Sem transbordamento horizontal da página; tabelas e navegação estreita têm rolagem própria.
- Contraste calculado sobre estilos renderizados: rótulos 9,52:1 no escuro e 5,83:1 no claro; ação principal 7,94:1 e 6,38:1. Avisos estáticos do detector misturavam regras de impressão e temas; as combinações renderizadas foram verificadas separadamente.
- Revisão independente corrigiu o caminho da imagem no host virtual e confirmou equivalência literal das regras de impressão anteriores.

A prova de navegador não substitui o clique no botão instalado nem o teste do coletor dentro do Revit. Evidências nativas são registradas separadamente.
