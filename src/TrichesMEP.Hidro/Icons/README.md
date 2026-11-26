# Ícones Hidro

Ilustrações próprias geradas para esta interface em 13/11/2026 a partir da referência visual fornecida pelo usuário: tubos cinza, conexões azuis em perspectiva e setas de fluxo. Não foram extraídos ícones ou código do plugin de referência.

`originais/` mantém os PNGs transparentes completos. `tools/preparar-icones.ps1` produz apenas os tamanhos de distribuição: 16/32 px na faixa e 128 px na dica expandida. O pacote inclui somente esses derivados.

O preparo elimina as margens quase transparentes da exportação (alfa até 8/255) e centraliza a ilustração sem deformá-la. A arte ocupa 90% da área útil, que desconta 1 px de margem nos ícones da faixa e 4 px na dica expandida. Os originais permanecem intactos. O Revit ajusta imagens grandes ao espaço nativo de 32 px; aumentar o arquivo sozinho não amplia esse espaço.

## Ferramentas MEP

O menu e seus 23 comandos usam os PNGs transparentes de `originais/`. Cada nome corresponde ao campo `icone` em `faixa.json`. O [Tê aprovado](originais/te.png) é a referência de material e iluminação. Seu PVC azul acetinado, as bocas ocas e as sombras nos encaixes acompanham o joelho do ícone Traçar Ramal. Os símbolos verdes indicam movimento ou acréscimo, os vermelhos indicam desconexão ou remoção e as guias em azul-marinho indicam alinhamento ou declividade.

Para revisar uma arte no ImageGen, use o Tê como referência de acabamento e o desenho do comando como referência de geometria, orientação e símbolos. Salve o PNG com fundo transparente em `originais/<nome>.png` e execute `tools/preparar-icones.ps1` para gerar as versões de 16, 32 e 128 px.

Os giros de 45°, 90° e 180° compartilham [a peça e a seta](originais/bases/girar-angulo.png). Execute `tools/compor-icones-de-giro.ps1` para compor os três ângulos no mesmo ponto e, em seguida, `tools/preparar-icones.ps1`. Para a faixa de 16 px, o preparo usa as miniaturas de `originais/16px/`, com algarismos desenhados na grade de pixels.

Tê, Alinhar ramal e Aparar ramal usam a mesma ilustração nas duas versões de cada comando. A versão com declividade acrescenta o [sinal de porcentagem](originais/bases/porcentagem.png) no canto inferior esquerdo. Depois de revisar uma das três artes de base, execute `tools/preparar-icones.ps1 -ComporDeclividade` para recompor essas variantes e gerar os tamanhos da faixa.

Nos cotovelos para a esquerda e para a direita, a vista em planta e a entrada voltada para baixo dão a mesma referência para ler o sentido da curva.

Os XAMLs em `originais/mep/` documentam as composições anteriores. O script `tools/desenhar-icones-mep.ps1` exporta essas referências para `artifacts/icones-mep-xaml/`.

A [prancha de Ferramentas MEP](../../../docs/ferramentas-mep-icones.png) apresenta os 24 ícones nos três tamanhos, na ordem do menu.

A janela de Estudos usa imagens próprias em `ui/estudos-preliminares/`, porque o domínio local do WebView só expõe a pasta `ui/`. Este preparo não as altera.
