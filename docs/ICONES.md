# Ícones e botões do Hidro

A branch `feat/icones-modelagem` amplia os três botões próprios de 76 para 104 DIP e o desenho visível de 32 para 48 DIP. A altura do botão permanece em 72 DIP. A margem vertical da imagem foi retirada para preservar o texto abaixo dela.

O ícone de Traçar Ramal reúne vaso com caixa acoplada, joelho, caixa sifonada e tubo de saída. A [arte original](../src/TrichesMEP.Hidro/Icons/originais/tracar-ramal.png) tem 1254 × 1254 pixels e transparência. Foi criada com `image_gen`; o [prompt](../src/TrichesMEP.Hidro/Icons/originais/tracar-ramal.prompt.md) acompanha o arquivo. O script existente prepara variantes de 16, 32 e 128 pixels.

A faixa carrega 128 pixels, com escala lógica inicial de 32 DIP. O controle visual local apresenta essa fonte em 48 DIP com proporção preservada. Isso evita o recorte observado ao fornecer diretamente uma imagem de 128 DIP ao botão nativo. A imagem pequena e a ilustração do tooltip permanecem independentes.

## Verificação em 13/11/2026

- A primeira tentativa de alta resolução foi reprovada visualmente por recorte. O instalador R05 foi bloqueado; seu pacote ficou preservado para rastreabilidade.
- A escala corrigida de 32 DIP passou nos 44 testes do Loader e na conferência visual dentro do Revit 2023.
- O ensaio nativo R8 ampliou as três imagens para 48 × 48 DIP. Cada imagem ficou dentro do botão de 104 × 72 DIP; todos os rótulos permaneceram dentro dele e abaixo da imagem, sem sobreposição.
- R8 preservou as fontes, os bindings, os comandos, a largura dos botões e os documentos. Nenhum documento emitiu `DocumentChanged`; nenhum salvamento foi solicitado.
- A conferência visual CUA aprovou os três desenhos de 48 DIP, completos e com rótulos legíveis. Sair para a aba Arquitetura e retornar ao Hidro preservou o tamanho ampliado.
- O ensaio R9 executou a fonte real de `ImagensFaixa.cs` do commit `3893d1e`, ligada a um helper da sessão. O controlador preserva 48 DIP também ao recolher para guias e expandir novamente. A conferência visual e o inspector somente leitura confirmaram 48 × 48 DIP nos três controles após esse ciclo. A preferência original de navegação da faixa foi restaurada.
- O Loader final passou em **48 testes**. O pacote R07 compilou sem erros; houve avisos NU1900 porque a consulta de vulnerabilidades do NuGet estava indisponível. Seus 70 arquivos foram verificados por SHA-256.

Esses ensaios aplicam o visual à sessão atual. Não substituem a instalação permanente nem comprovam a inicialização do novo Loader após reiniciar o Revit. Os recibos completos permanecem fora do Git por conterem inventários de documentos.

## Instalação

O usuário escolheu manter o Revit aberto. A instalação permanente exige fechar o Revit, pois o Windows mantém o Loader carregado e bloqueado. O instalador preparado faz backup do Loader, do manifesto e de `current.txt`, verifica os hashes e usa o instalador existente com atualização explícita do Loader. Ele não fecha nem salva documentos.

Pacote local: `artifacts/qa-0.2.0-r07/0.2.0_20261113_r07`, assembly `0.2.0.2517`. Executar `artifacts/qa-0.2.0-r07/Instalar-R07.ps1` somente com o Revit fechado. O controlador aplicado à sessão atual dura até o encerramento desse processo; a instalação em disco continua na R04 até executar o instalador.

O [resumo de evidência](testes/icones-48dip-20261113.json) registra medidas, hashes e limites. O carregamento do novo Loader no próximo início do Revit e outros ambientes de DPI permanecem pendentes.
