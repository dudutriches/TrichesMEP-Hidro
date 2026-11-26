# Ícones Hidro

Ilustrações próprias geradas para esta interface em 13/11/2026 a partir da referência visual fornecida pelo usuário: tubos cinza, conexões azuis em perspectiva e setas de fluxo. Não foram extraídos ícones ou código do plugin de referência.

`originais/` mantém os PNGs transparentes completos. `tools/preparar-icones.ps1` produz apenas os tamanhos de distribuição: 16/32 px na faixa e 128 px na dica expandida. O pacote inclui somente esses derivados.

O preparo elimina as margens quase transparentes da exportação (alfa até 8/255) e centraliza a ilustração sem deformá-la. A arte ocupa 90% da área útil, que desconta 1 px de margem nos ícones da faixa e 4 px na dica expandida. Os originais permanecem intactos. O Revit ajusta imagens grandes ao espaço nativo de 32 px; aumentar o arquivo sozinho não amplia esse espaço.

## Ferramentas MEP

Os 24 ícones da lista Ferramentas MEP (a lista e um por item, com o nome do campo `icone` do `faixa.json`) são desenhos vetoriais próprios, em projeção isométrica: tubo cinza, conexão azul, seta verde para movimento, vermelha para remoção e azul-marinho para guias e declividade. A fonte é um XAML por ícone em `originais/mep/`, gerado por `tools/gerar-icones-mep.py`. Para alterar um ícone:

1. Ajuste o desenho em `tools/gerar-icones-mep.py` e rode `python -I tools/gerar-icones-mep.py`.
2. `tools/desenhar-icones-mep.ps1` renderiza cada XAML em `originais/<nome>.png` (1024 px, fundo transparente).
3. `tools/preparar-icones.ps1` gera os tamanhos 16, 32 e 128 px de todos os originais.

A janela de Estudos usa imagens próprias em `ui/estudos-preliminares/`, porque o domínio local do WebView só expõe a pasta `ui/`. Este preparo não as altera.
