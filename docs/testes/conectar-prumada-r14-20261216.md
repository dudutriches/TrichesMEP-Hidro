# Conectar Prumada: ensaio pelo botão no Revit (r14, 16/12/2026)

- **Pacote:** `0.2.1_20261216_r14`, assembly `0.2.1.10014`.
- **Commit:** `2dde05e26f75a987a460dc3c3a33b094f52d0a77`. O código de produto é o mesmo da rodada r2 da sonda: `git diff accf177 2dde05e -- src` não mostra nada.
- **SHA-256 do `manifesto.sha256`:** `724DD570CD4B20D2EC68750D264F90D80DD6E6AAE4094744E09934777515624E`.
- **Revit:** 2023 (23.0.10.18).

O ensaio foi feito por mouse e teclado, na interface do Revit, com o pacote instalado. Os cenários foram montados antes pela Ponte, com `tests/nativo/conectar-prumada/Preparar.cs`.

## Estado inicial

- **Modelo:** `Urbita-ConectarPrumada-QA.rvt`, cópia nova de `qa-hidro-20261120/leitura-urbita/Urbita-base.rvt` numa pasta de QA. O modelo não é compartilhado.
- **Preparo:** o preparo criou seis cenários e duas vistas, a `QA Conectar Prumada - planta` e a `QA Conectar Prumada - 3D`. Depois, salvou a cópia e a abriu na tela, na planta. A cópia ficou com 27109 elementos. A contagem de tubos não foi registrada.
- **Nível de ensaio:** `NÍVEL CANTEIRO - FASE 0`.
- **Tipo:** `UnMEP - PVC Esgoto Série Normal`.
- **Sistemas:** ventilação em `1.4_Esg. Ventilação`, esgoto em `1.0_Esg. Primário`.

| Cenário | Ids | Para quê |
|---|---|---|
| S1-dois-L | ramal 14350431, ponta 14350455, prumada 14350469 | Duas formas de L. Enter de ida e de volta. |
| S2-um-L | ramal 14350472, ponta 14350494, prumada 14350507 | Só um L cabe. |
| S3-dois-L | ramal 14350510, ponta 14350532, prumada 14350545 | Esc entre os cliques e Esc depois da ligação. |
| S4-troca-de-vista | ramal 14350548, ponta 14350570, prumada 14350583 | Troca de vista com o comando aberto. |
| V1-ventilar-ramal | ramal 14350586 | Ventilar Ramal pela lista nova. |
| I1-criar-inspecao | coluna 14350590, coletor 14350594 | Regressão da Criar Inspeção Vertical. |

## Operações e resultados

| Passo | Resultado |
|---|---|
| Faixa | Passou. O log registra "6 botões e 32 comandos" (eram 31). `Ventilação▾` fica depois do One Click Modelling, com o ícone do Ventilar Ramal e a dica "Ventile um ramal de esgoto ou ligue a ventilação à prumada.". A lista tem o Ventilar Ramal e o Conectar Prumada, cada um com ícone e dica. |
| Ventilar Ramal pela lista (V1) | Passou. A janela "Qual sistema de ventilação usar?" listou três sistemas, e foi escolhido o `1.4_Esg. Ventilação`. A ventilação montou. O Enter virou o lado, e outro Enter o voltou. O Esc encerrou. |
| Sessão 1: S1 | Passou. A janela abriu com 1,20. A ligação montou, e a barra de status mostrou "Última: junção a 1,20 m de NÍVEL CANTEIRO - FASE 0.". O Enter montou o outro L, e outro Enter voltou ao primeiro. |
| Sessão 1: S2 | Passou. O clique na ponta do S2 confirmou o S1, e a ligação do S2 montou. O Enter mostrou "Só um L cabe até esta prumada." e não mudou a ligação. |
| Sessão 1: S3, Esc entre os cliques | Passou. O clique na ponta do S3 confirmou o S2. O Esc antes do clique na prumada encerrou o comando. O S2 ficou inteiro, e o S3 não foi tocado. |
| Sessão 2: S3, Esc depois da ligação | Passou. A ligação montou, e o Esc logo depois a manteve. |
| Sessão 3: S4 e troca de vista | Passou. O S4 montou na planta. Com o comando aberto, a aba da vista 3D foi ativada, e um tubo de ventilação foi clicado nela. Apareceu "A vista mudou. Abra o Conectar Prumada de novo na vista em que vai trabalhar.", e o comando encerrou. O S4 ficou. |
| Desfazer e Refazer | Passou. A lista do Desfazer tinha uma entrada "Conectar prumada" por ligação, quatro ao todo. Um Ctrl+Z desfez a ligação do S4 inteira, e as outras ficaram. O Ctrl+Y a refez. |
| Criar Inspeção Vertical (I1), na vista 3D | Passou. Coluna, coletor e janela com A = 150 mm. A inspeção montou no pé da coluna. |

A lista do Desfazer terminou assim, de cima para baixo:
1. "Criar inspeção no pé da coluna";
2. "Conectar prumada", quatro vezes;
3. "Ventilar ramal: trocar lado", duas vezes;
4. "Ventilar ramal".

A captura final da vista 3D mostra os seis cenários depois do ensaio.

## ID do Ventilar Ramal na faixa

O nome do botão continua `TrichesMEPHidro_VentilarRamal`. O Revit identifica o comando pelo caminho na faixa, e o caminho mudou:
- **Antes** (de um journal anterior): `CustomCtrl_%CustomCtrl_%TrichesMEP Hidro%Modelagem%TrichesMEPHidro_VentilarRamal`.
- **Agora:** `CustomCtrl_%CustomCtrl_%CustomCtrl_%TrichesMEP Hidro%Modelagem%TrichesMEPHidro_Ventilacao%TrichesMEPHidro_VentilarRamal`.

O desenho já previa esse efeito. Um atalho de teclado ou um botão da barra de acesso rápido ligado ao Ventilar Ramal precisa ser refeito. Nesta máquina, nenhum usava o ID antigo.

## Estado final

- **Documento alterado?** Sim, pelo ensaio. Foi fechado sem salvar (Arquivo > Fechar > Não). No disco, a cópia ficou como o preparo a salvou.
- **Contagens finais:** não foram medidas, porque o ensaio foi feito pela interface, sem a Ponte. Os elementos criados aparecem na captura final e na lista do Desfazer.

## Log do dia

Trecho de `%APPDATA%\TrichesMEP.Hidro\logs\2026-12-16.log`, com o caminho da pasta de ícones abreviado:

```
17:41:36.312 [INFO] [loader] Aba TrichesMEP Hidro criada com 6 botões e 32 comandos; ícones de …\versoes\0.2.1_20261216_r14\Icons.
17:43:26.987 [ERRO] [loader] Ampliação das imagens do Hidro indisponível neste layout; tamanho original preservado.
17:45:43.580 [INFO] [loader] Executando TrichesMEP.Hidro.Comandos.VentilarRamal da versão 0.2.1_20261216_r14.
17:46:55.373 [INFO] [loader] Executando TrichesMEP.Hidro.Comandos.ConectarPrumada da versão 0.2.1_20261216_r14.
17:48:33.128 [INFO] [loader] Executando TrichesMEP.Hidro.Comandos.ConectarPrumada da versão 0.2.1_20261216_r14.
17:52:05.239 [INFO] [loader] Executando TrichesMEP.Hidro.Comandos.ConectarPrumada da versão 0.2.1_20261216_r14.
17:53:44.101 [INFO] [loader] Executando TrichesMEP.Hidro.Comandos.FerramentasMep.CriarInspecao da versão 0.2.1_20261216_r14.
17:54:03.369 [INFO] Criar inspeção no pé da coluna: chegada 14350590, coletor 14350594, A=150 mm.
17:54:04.888 [INFO] fim Criar Inspeção Vertical Succeeded
```

- O `[ERRO]` da ampliação das imagens não vem desta versão. Ele aparece nos logs desde 24/11, uma vez por sessão, e também às 11:01 deste dia, antes da r14.
- Como o Ventilar Ramal, o Conectar Prumada registra no log só recusas e falhas. Por isso, as ligações que montaram não têm linha no log.

## Não conferido

A bolsa e a ponta do joelho de 45° não foram examinadas de perto na vista.

## Pendente

O Conectar Prumada ainda usa o ícone do Ventilar Ramal, como o desenho prevê até a arte própria existir. O pedido da arte está em `src/TrichesMEP.Hidro/Icons/originais/conectar-prumada.prompt.md` e é rodado no Codex.

## Evidências

Os arquivos ficam em `.local/ensaios-revit/conectar-prumada/`, fora do git.

| Arquivo | SHA-256 |
|---|---|
| `20261216-preparo.json` | `49EF99E120CC4E2DF7B31163A0D21D340898234E3059A531F3C420FA046AC1F9` |
| `20261216-r14-3d.jpg` | `775B6182E3A670472252B771298ED354F6D557DBF5A6E6666858432F98D3B352` |
| `20261216-r14-log.txt` | `2130ACC1D6C6019A977897D1FC35C566B9943AECD98059CF0DD9F888419BEFB9` |

A rodada anterior, pela sonda, está em [conectar-prumada-sonda-20261216.md](conectar-prumada-sonda-20261216.md).
