# Transformação de CAD na prévia em planta

Com uma planta da cópia **Urbita-Botao-R54-QA** aberta no Revit 2023, execute o [runner de vista](../vista/rodar.ps1) com o par de DLLs Release e um template métrico de peça hidrossanitária baseada em nível.

```powershell
& .\vista\rodar.ps1 -Acao validarCad -Ponte $ponte -PastaBuild $release -PastaQa $pastaQa -ModeloFamilia $templateRft
```

Execute a partir de `tests/nativo/one-click-modelling`. A sonda importa uma marca DXF assimétrica em uma família, coloca duas instâncias a 0° e 47° e verifica seus quatro segmentos em plantas de linhas ocultas e aramado. A referência vem das curvas da família já posicionada pelo Revit. Cada extremidade deve coincidir em XY com erro inferior a 0,01 mm. O recibo registra os MVIDs, o maior erro de cada caso e o rollback do documento.

Para verificar também os círculos simbólicos da bacia Deca Carrara, acrescente `-ArquivoBacia $carraraRfa -ApoioBacia parede`. Com o círculo desenhado na própria RFA, a sonda verifica a recuperação do símbolo inteiro e cinco situações que devem manter o recorte ou a corda original. Elas abrangem o intervalo parcial, a corda fora do diâmetro, a aresta física isolada, uma reta que coincide com o diâmetro e uma curva também presente na geometria independente da vista. A bancada de vista compara a imagem nativa e a prévia completa da peça.
