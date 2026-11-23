# Comparação com banheiros executivos

O ensaio executa o gerador de implantações do Core com a bacia e a caixa sifonada nas coordenadas do projeto. A entrada é um JSON local com uma lista de casos. Cada caso tem uma `chave`, uma `caixa`, uma `bacia` e um `destino`. Cada boca informa `id` do elemento, `entidadePorta` para identificar o conector dentro do ensaio, `p` com [X, Y, Z] em mm, `d` com a normal unitária externa e `dn` em mm. Nas peças a normal aponta para a tubulação. No receptor ela aponta para o ramal que chega.

Para formar a referência, siga as conexões físicas da caixa e da bacia até comprovar que desembocam na mesma junção. Use como destino a extremidade de montante do tubo DN 100 imediatamente depois da junção. Confira a direção de fluxo, as unidades e o sistema. Mantenha as peças na posição executiva e registre quantos joelhos existem entre a saída da caixa e a junção. A bancada de cálculo pressupõe a remoção dos ramais comparados até a boca receptora.

```powershell
& .\comparar.ps1 -Core $dllCore -Casos $arquivoDeCaso -Saida $pastaDeEvidencias -DestinoFixo
```

Para comparar uma revisão anterior à implementação do destino fixo, omita `-DestinoFixo`. O arquivo `livre.jsonl` inclui a distância entre a extremidade proposta pelo gerador e a extremidade executiva. O arquivo `fixo.jsonl` exige que a alternativa chegue ao único destino informado com erro máximo de 0,01 mm. A ordem das opções é a do comando para aparelhos fixos. A contagem de joelhos considera as mudanças de direção entre dois segmentos sanitários do próprio ramal da caixa.

Este ensaio mede eixos e topologia no Core. A verificação das bolsas, das famílias de conexão e da estrutura vinculada é feita dentro do Revit, no ensaio de montagem.
