# Indicação de tubo de queda no Revit 2023

O ensaio monta uma prumada DN 100 com três entradas, outra coluna lisa e um tubo de ventilação. Ele verifica a escolha da boca pelo corpo do tubo, a pré-seleção, a continuidade entre segmentos, a desambiguação e as recusas por DN, sistema e pavimento. Uma espera está 2,44 m abaixo das outras e pertence ao mesmo nível cadastrado. Na coluna lisa, a bancada confirma a conexão física das três portas da nova junção e compara as duas extremidades e suas ligações externas depois do rollback.

Use uma cópia de QA com os tipos de tubo, luva e tê DN 100 e o sistema de ventilação carregados. O modelo precisa ter pelo menos um nível mais de 3,05 m acima das peças. O arquivo de configuração do runner de destinos deve incluir o caminho absoluto da `copia`, o título de QA em `documento`, os IDs de uma bacia e uma caixa sifonada em `aparelhos`, nessa ordem, e um tubo sanitário de referência com a sua boca em `destinos`. O exemplo abaixo usa IDs fictícios. As alturas de ensaio das peças são controladas.

```json
{
  "copia": "C:\\QA\\Banheiro-QA.rvt",
  "documento": "Banheiro-QA",
  "aparelhos": [101, 102],
  "destinos": [[201, 0]]
}
```

Execute o runner `../destinos/rodar.ps1` com os argumentos usuais de compilação, ponte, configuração e recibo e acrescente `-Fonte <caminho deste diretório>/TaskCommand.cs`. O recibo registra 12 verificações e a restauração da contagem de elementos e do estado de modificação do documento.

## Descarga da bacia selecionada junto com os aparelhos

Execute o mesmo runner com `-Fonte <caminho deste diretório>/DescargaDaBacia.cs` e mantenha aberta a planta identificada no JSON. Informe `documento` e `vista` com os nomes exatos, `bacia`, `caixa`, `lavatorio`, `descarga` e `alimentacao` com os IDs dos elementos e `bocaCaixa` com o índice do conector de saída da caixa. O cenário requer uma descarga vertical DN 100 ligada diretamente à bacia, aberta por baixo, cuja derivação ficaria acima da cota disponível da caixa sifonada.

A bancada responde ao diálogo real do comando com Ignorar, Cancelar e Usar. Ao ignorar, ela interrompe a execução quando o comando volta a pedir o destino. Ao usar, ela compara os milímetros da mensagem com a diferença calculada a partir dos conectores do modelo. A seleção inicial e o estado do documento são conferidos depois do rollback.
