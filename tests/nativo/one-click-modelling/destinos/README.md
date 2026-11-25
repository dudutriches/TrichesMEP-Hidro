# Destinos reais no Revit 2023

Use uma cópia de QA e informe em `rodar.ps1` a pasta do build, da ponte e da fila de QA, o JSON de configuração e o caminho do recibo. O script verifica o MVID dos binários. A bancada libera as bocas dentro de um grupo de transações, chama a leitura da seleção e o gerador do comando e solicita a montagem física de cada alternativa. No fechamento confere a contagem dos elementos, as posições e ligações das bocas de referência, o estado de modificação e a seleção.

A configuração abaixo ilustra o formato. Substitua os IDs pelos do modelo de QA. Cada destino é um par com o ID do elemento e o número da boca.

```json
{
  "nome": "Banheiro com coletor existente",
  "documento": "Projeto-QA",
  "aparelhos": [101, 102],
  "destinos": [[201, 0]],
  "minimoDeOpcoesCompletas": 1
}
```

Para o controle de cota, use `elevarMm` e `motivoEsperado` para verificar a recusa. A opção `delimitarRecintoDeControle` introduz quatro paredes temporárias para os ensaios de reposicionamento. Para o teste de cozinha e lavanderia em um segundo documento, informe uma cópia local `Leitura-*.rvt` no campo `copia`. Em `origens`, dê um par de elemento e boca por aparelho. Duas famílias de ponto de descarga da cópia ativa são então posicionadas nas coordenadas dessas bocas na cópia de leitura. O campo `destinos` continua referindo-se aos elementos instalados nessa cópia de leitura. A opção `liberarGruposNoControle` testa o efeito do agrupamento no modelo de QA. O recibo identifica quando o controle foi usado.
