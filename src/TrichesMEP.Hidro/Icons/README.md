# Ícones Hidro

Ilustrações próprias geradas para esta interface em 13/11/2026 a partir da referência visual fornecida pelo usuário: tubos cinza, conexões azuis em perspectiva e setas de fluxo. Não foram extraídos ícones ou código do plugin de referência.

`originais/` mantém os PNGs transparentes completos. `tools/preparar-icones.ps1` produz apenas os tamanhos de distribuição: 16/32 px na faixa e 128 px na dica expandida. O pacote inclui somente esses derivados.

O preparo elimina as margens quase transparentes da exportação (alfa até 8/255), centraliza e amplia a ilustração sem deformá-la. Os ícones da faixa conservam 1 px de margem e a dica expandida, 4 px. Os originais permanecem intactos. O Revit ajusta imagens grandes ao espaço nativo de 32 px; aumentar o arquivo sozinho não amplia esse espaço.

O mesmo preparo copia `estudos-preliminares_128.png`, sem conversão adicional, para `ui/estudos-preliminares/estudos-preliminares.png`. A janela usa essa cópia porque o domínio local do WebView só expõe a pasta `ui/`.
