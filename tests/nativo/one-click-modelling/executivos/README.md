# Comparação com banheiros executivos

O ensaio executa o gerador de implantações do Core com a bacia e a caixa sifonada nas coordenadas do projeto. A entrada é um JSON local com uma lista de casos. Cada caso tem uma `chave`, uma `caixa`, uma `bacia` e um `destino`. Cada boca informa `id` do elemento, `entidadePorta` para identificar o conector dentro do ensaio, `p` com [X, Y, Z] em mm, `d` com a normal unitária externa e `dn` em mm. Nas peças a normal aponta para a tubulação. No receptor ela aponta para o ramal que chega.

Para formar a referência, siga as conexões físicas da caixa e da bacia até comprovar que desembocam na mesma junção. Use como destino a extremidade de montante do tubo DN 100 imediatamente depois da junção. Confira a direção de fluxo, as unidades e o sistema. Mantenha as peças na posição executiva e registre quantos joelhos existem entre a saída da caixa e a junção. A bancada de cálculo pressupõe a remoção dos ramais comparados até a boca receptora.

```powershell
& .\comparar.ps1 -Core $dllCore -Casos $arquivoDeCaso -Saida $pastaDeEvidencias -DestinoFixo
```

Sem `-DestinoFixo`, o ensaio roda só o modo livre. O `CompararBanheiros.cs` lê o Core pelo `RetratoAlternativaSanitaria` e só compila contra um Core que o tenha. A regressão sem Revit de `tests/regressao` compila este mesmo arquivo e o roda nos dois modos, contra a base e o Core novo ([README](../../../regressao/README.md)). O arquivo `livre.jsonl` inclui a distância entre a extremidade proposta pelo gerador e a extremidade executiva. O arquivo `fixo.jsonl` exige que a alternativa chegue ao único destino informado com erro máximo de 0,01 mm. A ordem das opções é a do comando para aparelhos fixos. A contagem de joelhos considera as mudanças de direção entre dois segmentos sanitários do próprio ramal da caixa.

Este ensaio mede eixos e topologia no Core. A verificação das bolsas, das famílias de conexão e da estrutura vinculada é feita dentro do Revit, no ensaio de montagem.

### Montagem no Revit 2023

Use uma cópia do RVT, fechada, e mantenha outro documento ativo no Revit. No JSON, `modelo` é o caminho da cópia. Em cada caso, `caixa` e `bacia` são listas ordenadas de IDs. Cada lista começa no aparelho, segue as ligações físicas e termina na junção comum. O `destino` é o tubo imediatamente a jusante, admitindo luvas ou reduções entre a junção e o tubo. Os IDs abaixo são ilustrativos.

```json
{
  "modelo": "C:\\QA\\Banheiros.rvt",
  "casos": [{
    "chave": "banheiro-01",
    "caixa": [101, 111, 120],
    "bacia": [102, 112, 120],
    "destino": 121,
    "bocaEsperada": 0,
    "montagensMinimas": 1
  }]
}
```

```powershell
& ..\destinos\rodar.ps1 -CompararExecutivo -PastaBuild $build -Ponte $ponte -PastaQa $pastaQa -Configuracao $casos -Evidencia $resultado -TimeoutSeconds 720
```

O ensaio mede as declividades existentes da caixa e da bacia por portas fisicamente conectadas. Em seguida, libera temporariamente as bocas da seleção e do receptor, fixa as posições dos aparelhos e chama o planejamento e a montagem usados na prévia. O resultado registra a boca, as famílias montadas, as declividades após aparo e os motivos das recusas. O campo opcional `tuboCriticoEsperado` verifica se o diagnóstico público da seleção intacta menciona o ID de um tubo com queda insuficiente. Uma verificação estrutural parcial fica registrada em cada montagem. Ao final, o ensaio reverte as transações e confere as conexões e o inventário.

Defina `verificarSolidosReducao` como `true` nos casos que ensaiam uma redução excêntrica. Após a ligação ao coletor, a bancada compara os sólidos de cada par de famílias instaladas nessa montagem, incluindo luvas, buchas e outros componentes compartilhados. O campo `solidosReducao` registra o número de pares, o maior volume comum em mm³ e eventuais falhas do cálculo de interseção. Uma opção aprovada pelo comando que falhe nessa conferência reprova o ensaio.

Depois da ligação ao coletor, a bancada registra também as portas dos tubos da prévia. O campo `continuidade` identifica os pares de segmentos sucessivos em cada ramal e a ligação das tomadas de ventilação ao esgoto. Cada vínculo precisa ser recíproco no Revit, diretamente ou por uma conexão física, com até 0,5 mm entre as faces conectadas. Uma emenda aberta torna a alternativa incompleta.
