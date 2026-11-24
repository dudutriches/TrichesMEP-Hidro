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
