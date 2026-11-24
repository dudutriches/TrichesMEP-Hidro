# Ramal da caixa sifonada no Urbitá

A bancada comparou as revisões 6006 e 6102 no Revit 2023, com a bacia Deca Carrara P.606, saída DN 100, e a caixa UnMEP 150 × 150 × 50, saída DN 50. Os recibos da planta confirmaram duas tomadas de ventilação e a reversão das instâncias temporárias nas seis alternativas de ambas as revisões.

| Implantação | Ramal comum | Giro da caixa em 6102 | Joelhos da caixa 6006 → 6102 | Tubo da caixa 6006 → 6102 (mm) | Tubos da rede inteira 6006 → 6102 (mm) |
|---|---|---:|---:|---:|---:|
| Atual | A | 0° | 1 → 0 | 1.341 → 209 | 6.175 → 3.867 |
| Direita da bacia | A | −135° | 0 → 0 | 1.542 → 392 | 5.329 → 3.192 |
| Esquerda da bacia | A | +45° | 3 → 0 | 1.882 → 277 | 5.973 → 2.994 |
| Atual | B | 0° | 1 → 0 | 2.635 → 666 | 8.025 → 4.786 |
| Direita da bacia | B | −45° | 3 → 0 | 1.882 → 277 | 5.973 → 2.994 |
| Esquerda da bacia | B | +135° | 0 → 0 | 1.542 → 392 | 5.329 → 3.192 |

Cada comprimento soma eixos de tubos físicos após o encaixe das conexões. O total inclui os tubos de ventilação. O corpo das conexões fica fora da soma. Um joelho pertence ao ramal da caixa quando as suas duas bocas estão fisicamente ligadas aos tubos desse ramal. Os recibos também permitem conferir o ângulo pelas direções reais dos conectores, os diâmetros e a queda dos eixos aparados. A [referência numérica](carrara-6006.json) preserva as medidas sem arredondamento, as contagens, os ângulos e o hash de cada recibo original.

### Repetir a medição no Revit

Na bancada da caixa com a Carrara hospedada na parede, execute a matriz na planta e use o índice devolvido pelo script. Os exemplos pressupõem que `$qa` já contém as pastas da bancada, da ponte e do build.

```powershell
$vista = '.\tests\nativo\one-click-modelling\vista'
$indice = & "$vista\matriz.ps1" @qa -Sonda caixa
$matriz = Get-Content -Raw -Encoding UTF8 -LiteralPath $indice | ConvertFrom-Json
$recibos = $matriz.resultados | Where-Object vista -eq planta |
    ForEach-Object { Join-Path (Split-Path $indice) $_.evidencia }
& "$vista\medir-ramal-caixa.ps1" -Evidencias $recibos -Referencia "$vista\carrara-6006.json" |
    ConvertTo-Json -Depth 6
```

O resultado identifica cada alternativa pelo nome, mesmo se mudar de posição na lista. As diferenças são medidas novas menos medidas do 6006. Compare os totais apenas quando `completa` for verdadeiro. Para a vista 3D, substitua `planta` por `3d`. Para reconstituir a referência antiga usando os seis recibos originais, passe `-Carrara6006`. Somente essa bancada histórica permite identificar a caixa pelo DN 50 exclusivo entre os tubos de esgoto.

### Comparação antes da inserção no Revit

`RotaCompactaSanitariaTests` compara o comprimento de eixo projetado com o Core do pacote 6006 para cada posição, incluindo a rotação de toda a instalação em 27° e 113°. Também cobre a descarga de ralo seco em uma entrada real da caixa e a indisponibilidade de entradas para dois ralos. No cenário sem caixa, pia e lava-louça escoam pela rede de gordura, tanque e lavadora pela rede de serviço. Em dois arranjos espelhados, a revisão 6102 reduziu a contagem de 22 para 18 joelhos por alternativa e os eixos totais de 18,27–18,57 m para 10,72–11,07 m, preservando as quatro tomadas de ventilação. Os valores de projeto incluem a parte do eixo que será substituída pelos corpos das conexões. Cada caso grava os resultados individuais A/B na saída do teste xUnit.
