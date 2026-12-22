# Sonda do Conectar Prumada

Ensaio no Revit 2023 do montador do Conectar Prumada (`MontadorConexaoPrumada.Montar`), pela Ponte Claude. Chama o montador por reflexão, como a sonda do Ventilar Ramal, em casos de uma cópia de QA.

**Antes de rodar, peça a autorização do usuário**, dizendo o modelo, a cópia de QA e que tudo é desfeito e fechado sem salvar. Cada envio pela Ponte pede autorização de novo.

## O que a sonda faz

- Abre só a cópia de QA que o `rodar.ps1` cria (o nome tem de conter `QA`) e recusa se ela já estiver aberta.
- Confere o MVID dos binários em memória contra os que o `rodar.ps1` copiou.
- Cada caso roda num `TransactionGroup` e termina em `RollBack`. Cada montagem roda num grupo próprio, que a sonda desfaz ou mantém (só onde o caso precisa de uma peça já montada). O grupo geral também termina em `RollBack`.
- Fecha o documento sem salvar. O recibo traz `restaurado` (as contagens de antes e de depois) e, por caso, `restaurado` e `ok`.
- A ponta livre vem de `MontadorVentilacaoRamal.Montar` num ramal de esgoto DN 100 (ventilação DN 50, a 1%), ou é um tubo desenhado direto onde o caso pede.
- A prumada é um tubo vertical DN 100, do mesmo tipo, no sistema de ventilação, de -0,5 m a +3 m do nível mais baixo. Medidas u, v, a e b: as da Task 1, a partir da ponta.

## Casos

| Caso | Montagem | Esperado |
|---|---|---|
| `l1-planta` | a = 1000, b = 500, forma 0, planta | SegueEVira; junção a 1,20 m; topo 45°; pé 89,43°; subida no prumo; prumada em dois trechos, no mesmo eixo e DN; tubo clicado esticado, sem luva |
| `l2-planta` | a = 1000, b = 500, forma 1 | ViraESegue |
| `troca-de-l` | forma 0, desfazer, forma 1, desfazer, forma 0, desfazer | contagens de `l1-planta`; prumada inteira depois de cada RollBack |
| `reto-3d` | a = 1000, b = 30, vista 3D ortográfica | Reto, a única forma |
| `u-atras` | a = -600, b = 400 | ViraESegue, lado +u |
| `segunda-mesma-prumada` | `l1-planta` mantido e uma segunda ponta chegando pelo mesmo lado da 1ª (b = 2000) | junção a 1,50 m num lado livre, ou a recusa dos lados |
| `luva-perto` | prumada com luva a 1,25 m | junção a 1,55 m |
| `espera-serve` | monta a 1,40 m e apaga o joelho, a subida e os horizontais | NaEspera, nenhum corte novo, no pedido de 1,40 m exato e no de 1,30 m |
| `espera-abaixo` | braço livre a 0,90 m e pedido de 1,20 m | aviso com "0,90 m"; corte a 1,20 m |
| `espera-sem-L` | b = 0 e espera voltada para +u | recusa "Nenhum L chega à espera" |
| `outro-sistema` | prumada num segundo sistema de ventilação, duplicado | liga; sistemas antes e depois no recibo |
| `recusas:*` | `prumada-dn40`, `ponta-descendo`, `nada-cabe` (prumada 30 mm atrás da ponta e 600 mm ao lado: |a| < 75 mm, nenhuma forma cabe), `dn40-sem-y40` (tipo sem junções) e `ponta-alta` (ponta a +1,10 m, altura de 1,20 m; há um pavimento 0,36 m acima do nível de ensaio, que a 0,25 m daria a recusa de altura livre) | o motivo da tabela da Task 4; modelo, prumada e regras iguais às de antes |
| `diagonal` | tubo a 30° do eixo X, a = 1000, b = 500, forma 0 | monta como `l1-planta`; sem a recusa "deslocaria o eixo" |
| `luva-na-ponta` | tubo desenhado a 0% | luva entre o tubo e o trecho a 1%, quebra de até 0,573°; família e ângulo no recibo |
| `reto-2pc` | como `reto-3d`, tubo a 2% | joelho do pé com 88,85° ± 0,5° |
| `tomada-no-corpo` | tomada (`NewTakeoffFitting`) a 2,0 m, pedido de 1,85 m | a leitura inclui a tomada; a junção fica a 3 DN ou mais dela. Se o tipo não aceitar tomada, `naoTestado` |
| `l1-espelho` | a = 1000, b = -500, forma 0, planta | como `l1-planta`, com a junção do outro lado (+v); mesmos ângulos e cotas |
| `nivel-auxiliar` | como `l1-planta`, com um pavimento criado 50 mm acima do piso | monta com a junção a 1,20 m, sem recusa por falta de altura (o nível abaixo da altura pedida não é teto). Se o Revit recusar criar o nível, ou ele não nascer a 50 mm (±1 mm) de `ProjectElevation` acima do de ensaio, `naoTestado` com as duas cotas |

Toda montagem confere ainda a cota da junção medida no modelo (o ponto em que o eixo do braço encontra o eixo da prumada, a até 1 mm da altura informada) e o aclive de 0,999% ou mais em cada horizontal novo e no tubo esticado.

Em todos, o recibo traz o id da rede (`MEPSystem`) da prumada e do tubo antes e depois (`redesAntes` e `redesDepois`): mostra o que o Revit faz com as redes na ligação. Com o mesmo tipo de sistema ele funde as duas redes e o id que fica pode ser o do ramal: a sonda exige as metades da prumada e o tubo numa só rede e grava num INFO qual id ficou (o da prumada, o do tubo ou um novo); o `FluxoTe.PreservarRede` usa, com o mesmo tipo de sistema, a rede da metade mantida depois do commit (a mesma regra vale no Tê e na Junção Ortogonal a 45°). Com tipos diferentes não há fusão: as metades ficam na rede original e o tubo na dele.

## Recibo

JSON em `result`, com `naoTestados[]` (nome e motivo dos casos que não rodaram) e `casos[]`. Cada caso tem `nome`, `esperado`, `verificacoes` (`OK:`, `FALHA:` e `INFO:`), `ok` (`true`, `false` ou `"naoTestado"`), `restaurado`, `naoTestado` (quando for o caso), `erro` (se o caso parou) e `tentativas[]`. `falhas[]` lista só os casos com `ok` falso. Cada tentativa traz:

- a recusa (tipo e texto) ou o `ConexaoMontada` (`formaUsada`, `quantasFormas`, `alturaMm`, `piso`, `subiu`, `naEspera`, `aviso`);
- `variacao` da contagem de elementos e, depois de uma recusa, `intacto`; depois do desfazer, `desfeitoIgual`;
- `trechosAntes` e `trechos` da prumada (cotas acima do nível de ensaio, DN e tipo), `desvioEixoMm` e `dnTrechosMm`;
- `juncaoUsada` e `juncoesDaPrumada` (família, tipo, cota, lado em u e v, inclinação do braço, boca livre);
- `anguloPe`, `anguloTopo`, `prumoSubidaGraus`, `pecasNovas`, `tubosNovos` (com `aclivePct` nos horizontais), `tuboClicado` (`mm`, `esticado`, `aclivePct`), `luva` e `ligacaoEmConexao` (instância e tipo);
- `tuboEntrePecas`, `portasLivresNovas`, `regrasIguais` e `pecasAntes` (a leitura da prumada);
- `redesAntes` e `redesDepois`.

`niveis` no topo mostra `elevacaoMm` e `projetoMm` de cada nível: se forem diferentes, o piso do montador (`ProjectElevation`) e as cotas do modelo não coincidem.

## Como rodar

Com o Revit 2023 aberto, a Ponte ativa e a autorização do usuário:

```
powershell -NoProfile -File tests\nativo\conectar-prumada\rodar.ps1 -PastaBuild <bin\Release\net48 do add-in> -Ponte <pasta da Ponte> -PastaQa <pasta de QA> -ModeloBase <modelo> -Fonte tests\nativo\conectar-prumada\Sonda.cs -Evidencia .local\ensaios-revit\conectar-prumada\<aaaammdd>-r<n>.json
```

O `rodar.ps1` copia o modelo para uma pasta nova em `-PastaQa`, grava os binários com o MVID, compila `Sonda.cs` com o `csc` do .NET Framework 4 (C# 5: sem `$"..."`, `?.`, `nameof` nem membros com `=>`) e envia pela Ponte. Rode na cópia do Urbitá (o joelho dele não tem "Ligação em Conexão") e num modelo cujo joelho tenha o parâmetro; sem esse modelo, registre "não testado".

Para só compilar, sem enviar nada ao Revit, chame o `csc.exe` com as mesmas referências da linha do `rodar.ps1`.

## Preparo do ensaio interativo

`Preparar.cs` monta, numa cópia salva, os cenários do ensaio pelo botão (Task 8). Como a sonda, ele só vai ao Revit com a autorização do usuário.

- O mesmo `rodar.ps1`, com `-Fonte tests\nativo\conectar-prumada\Preparar.cs` e `-PastaBuild` numa pasta com os binários do produto (a da rodada da sonda serve), cria a cópia numa pasta nova e envia o preparo.
- O preparo abre a cópia em segundo plano e monta, com commit, longe do prédio (x = 150 m):

  | Cenário | O que tem | Para quê |
  |---|---|---|
  | `S1-dois-L` | ramal DN 100 com a ventilação do Ventilar Ramal; prumada a a = 1000, b = 500 da ponta | Enter de ida e de volta |
  | `S2-um-L` | o mesmo, com a prumada a a = -600, b = 400 | Enter com um só L dá o aviso |
  | `S3-dois-L` | como o S1 | Esc entre os cliques; Esc depois de uma ligação |
  | `S4-troca-de-vista` | como o S1 | mudar de vista encerra com o aviso |
  | `V1-ventilar-ramal` | ramal DN 100 livre, a 1% | Ventilar Ramal pela lista |
  | `I1-criar-inspecao` | coluna DN 100 descendo até o início de um coletor DN 100 a 1% | regressão da Criar Inspeção Vertical |

- Cria a planta `QA Conectar Prumada - planta` (1:50, nível de detalhe fino, faixa de -1,0 m a +3,5 m do nível, recorte nos cenários) e a 3D `QA Conectar Prumada - 3D`, com caixa de corte. As duas ficam sem modelo de vista e sem filtros, e a planta é a vista inicial.
- Salva a cópia, fecha e a abre na tela (`OpenAndActivateDocument`). O recibo traz os ids, a ponta e o eixo da prumada de cada cenário, em mm a partir do canto dos cenários e do nível de ensaio.
