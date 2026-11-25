# Tempo até o quadro da prévia

Abra uma cópia de QA com uma planta, corte ou vista 3D e duas ou mais configurações completas para comparar. Prepare as peças visíveis, no mesmo pavimento, com o uso e a boca de destino inequívocos. A medição aciona o mesmo comando do botão e a mesma ação que a tecla Espaço. Começa com a seleção pronta e termina após confirmar a revisão desenhada pelo DirectContext3D. A abertura do RVT e o tempo de transporte pela ponte ficam fora da medida.

Use a configuração JSON do ensaio de destinos com os campos `documento`, `aparelhos`, `destinos` e `rodadas`. As bocas devem estar livres na cópia. A sonda percorre as configurações e revisita as duas primeiras. Compare o tempo e a assinatura da montagem entre revisões usando a mesma máquina, documento, vista, zoom e carga no Revit. A assinatura registra o tipo, o sistema e os eixos dos tubos e as bocas e símbolos das conexões. As coordenadas são arredondadas ao milésimo de milímetro.

A assinatura visual registra a posição de cada aresta e triângulo, incluindo as famílias selecionadas e as conexões. A comparação independe da ordem de exportação das primitivas e dos IDs temporários do Revit. Cada amostra exige que o primeiro quadro da configuração tenha sido desenhado, que as famílias e conexões estejam presentes e que todas as bocas solicitadas estejam fisicamente ligadas.

```powershell
& ..\destinos\rodar.ps1 -Fonte .\TaskCommand.cs -PastaBuild $build -Ponte $ponte -PastaQa $fila -Configuracao $config -Evidencia $recibo
& ..\destinos\rodar.ps1 -Fonte .\Invalidacao.cs -PastaBuild $build -Ponte $ponte -PastaQa $fila -Configuracao $config -Evidencia $reciboInvalidacao
python .\comparar.py --antes $base1 $base2 --depois $nova1 $nova2 --saida $resumo
```

Use caminhos diferentes para os recibos de execuções alternadas. O comparador calcula mediana e extremos por etapa e retorna código 1 se a montagem ou o desenho diferir entre as revisões.

O campo `reaproveitou` verifica se a prévia recebeu exatamente a mesma geometria dos aparelhos da última abertura. O comparador mostra separadamente as aberturas com captura e as reaberturas com reaproveitamento. Na planta de QA, `Invalidacao.cs` verifica a troca da captura após editar e reverter uma propriedade do projeto, mudar o zoom ou a seleção e isolar temporariamente os aparelhos.
