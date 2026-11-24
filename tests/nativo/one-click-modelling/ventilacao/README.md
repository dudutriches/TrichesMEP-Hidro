# Saídas da alça de ventilação no Revit 2023

O ensaio lê os aparelhos selecionados, indica um tubo de queda como destino e monta cada opção da prévia. Cada rota deve aparecer nas duas saídas da alça: pelo topo do ramal e com tê inclinado + joelho de 45°. Em cada tomada, a bancada mede a elevação da boca lateral do tê, a altura dessa boca sobre o eixo da passagem, o ângulo do joelho e o tubo seguinte, e compara a geometria montada com a forma pedida pela alternativa. Também confere a queda mínima de cada tubo e a chegada à boca escolhida.

Use uma cópia de QA com os tipos de tubo, tê e joelho de esgoto e o sistema de ventilação carregados, e com uma coluna de ventilação ao alcance dos aparelhos. O ensaio abre a cópia indicada em `modelo` e a fecha sem salvar. O arquivo de configuração do runner de destinos deve incluir o caminho absoluto em `modelo`, o título de QA em `documento`, o nome da planta em `planta`, os IDs dos aparelhos em `aparelhos`, o tubo de queda indicado em `coluna`, o elemento e a boca de chegada em `receptor` e `boca`, e o mesmo par em `destinos`. O exemplo abaixo usa IDs fictícios.

```json
{
  "modelo": "C:\\QA\\Banheiro-QA.rvt",
  "documento": "Banheiro-QA",
  "planta": "Pavimento tipo",
  "aparelhos": [101, 102],
  "coluna": 301,
  "receptor": 201,
  "boca": 0,
  "destinos": [[201, 0]]
}
```

Execute o runner `../destinos/rodar.ps1` com os argumentos usuais de compilação, ponte, configuração e recibo e acrescente `-Fonte <caminho deste diretório>/AlcasNoRevit.cs`. O recibo traz uma entrada por opção, com a forma `solicitado` e a forma `fisico` de cada tomada, e registra a restauração da contagem de elementos, das ligações das peças, da vista ativa e da seleção.

Uma saída pode faltar numa rota. O Core a descarta quando o tubo proposto interfere com outra tubulação ou com uma coluna. No banheiro EPM-10679553 do Puerto, por exemplo, a tomada fica sob o braço de esgoto da bacia e só a saída com tê inclinado é oferecida.
