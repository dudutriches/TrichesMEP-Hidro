# Ícones Hidro

Ilustrações próprias geradas para esta interface em 13/11/2026 a partir da referência visual fornecida pelo usuário: tubos cinza, conexões azuis em perspectiva e setas de fluxo. Não foram extraídos ícones ou código do plugin de referência.

`originais/` mantém os PNGs transparentes completos. `tools/preparar-icones.ps1` produz apenas os tamanhos de distribuição: 16/32 px na faixa e 128 px na dica expandida. O pacote inclui somente esses derivados.

O preparo elimina as margens quase transparentes da exportação (alfa até 8/255) e centraliza a ilustração sem deformá-la. As ferramentas MEP, a lista Ventilação e a variante `tracar-ramal-faixa` usam até 14, 30 e 124 px, respectivamente, nos três tamanhos. Os demais desenhos usam 90% da área útil anterior. Use `tools/preparar-icones.ps1 -SomenteAmpliados` para regenerar as artes da faixa de modelagem.

## Ferramentas MEP

O menu e seus 23 comandos usam os PNGs transparentes de `originais/`. Cada nome corresponde ao campo `icone` em `faixa.json`. O [Tê aprovado](originais/te.png) é a referência de material e iluminação. Seu PVC azul acetinado, as bocas ocas e as sombras nos encaixes acompanham o joelho do ícone Traçar Ramal. Os símbolos verdes indicam movimento ou acréscimo, os vermelhos indicam desconexão ou remoção e as guias em azul-marinho indicam alinhamento ou declividade.

Para revisar uma arte no ImageGen, use o Tê como referência de acabamento e o desenho do comando como referência de geometria, orientação e símbolos. Salve o PNG com fundo transparente em `originais/<nome>.png` e execute `tools/preparar-icones.ps1` para gerar as versões de 16, 32 e 128 px.

Os giros de 45°, 90° e 180° compartilham [a peça e a seta](originais/bases/girar-angulo.png). Execute `tools/compor-icones-de-giro.ps1` para compor os três ângulos no mesmo ponto e, em seguida, `tools/preparar-icones.ps1`. Para a faixa de 16 px, o preparo usa as miniaturas de `originais/16px/`, com algarismos desenhados na grade de pixels.

Tê, Alinhar ramal e Aparar ramal usam a mesma ilustração nas duas versões de cada comando. A versão com declividade acrescenta o [sinal de porcentagem](originais/bases/porcentagem.png) no canto inferior esquerdo. Depois de revisar uma das três artes de base, execute `tools/preparar-icones.ps1 -ComporDeclividade` para recompor essas variantes e gerar os tamanhos da faixa.

Nos cotovelos para a esquerda e para a direita, a vista em planta e a entrada voltada para baixo dão a mesma referência para ler o sentido da curva.

A boca frontal e o tubo cinza de entrada dos cotovelos verticais vêm do [original para cima](originais/cotovelo-cima.png). A [vista do corpo voltado para baixo](originais/bases/cotovelo-baixo-render.png) mostra o arco contínuo e a borda inferior da saída. A parede do tubo encobre a abertura na vista de cima. Execute `tools/compor-cotovelo-vertical.ps1` para registrar a vista no eixo da entrada fixa e compor a seta. Depois execute `tools/preparar-icones.ps1 -SomenteAmpliados`. Um enquadramento fixo para o par mantém a boca na mesma posição nas três resoluções.

Os XAMLs em `originais/mep/` documentam as composições anteriores. O script `tools/desenhar-icones-mep.ps1` exporta essas referências para `artifacts/icones-mep-xaml/`.

A [prancha de Ferramentas MEP](../../../docs/ferramentas-mep-icones.png) apresenta os 24 ícones nos três tamanhos, na ordem do menu. Ela é anterior ao ajuste de peso de 17/12/2026: hoje, 14 desenhos estão menores na arte de 128 px do que na prancha.

Os desenhos compactos do menu encolhem na arte de 128 px conforme a tabela `$fatorMenuMep` de `tools/preparar-icones.ps1`. Assim, todos ficam com a mesma tinta do Tê. Ao trocar ou acrescentar uma arte do menu, meça a tinta de novo e ajuste a tabela. O teste `DesenhosDoMenuMepNaoPassamDaTintaDoTe` falha se um desenho passar de 640 DIP². A regra completa está em [ICONES.md](../../../docs/ICONES.md).

A janela de Estudos usa imagens próprias em `ui/estudos-preliminares/`, porque o domínio local do WebView só expõe a pasta `ui/`. Este preparo não as altera.

## Lista Ventilação

O item Ventilar Ramal usa `ventilar-ramal`. As artes da lista (`originais/ventilacao.png`, o terminal de ventilação em vista frontal) e do Conectar Prumada (`originais/conectar-prumada.png`) não vieram do ImageGen. O script `tools/desenhar-icones-3d.ps1 -Icone <ventilacao|conectar-prumada>` monta a cena em 3D e usa as rampas de cor medidas no Tê aprovado. Depois de mudar o script, rode-o para o ícone alterado e execute `tools/preparar-icones.ps1 -SomenteAmpliados`.

## Analisar Shafts

A arte `originais/analisar-shafts.png` também vem de `tools/desenhar-icones-3d.ps1`, com `-Icone analisar-shafts`. O filtro `-SomenteAmpliados` não a inclui, porque prepara só Traçar Ramal e as listas da Modelagem. Sem o filtro, o preparo regrava todos os ícones da pasta. Para gerar só os três tamanhos dela:

1. Copie o original para a subpasta `originais\` de uma pasta temporária.
2. Execute `tools/preparar-icones.ps1 -PastaIcones <pasta temporária>`.
3. Copie os três `analisar-shafts_*.png` de volta para esta pasta.
