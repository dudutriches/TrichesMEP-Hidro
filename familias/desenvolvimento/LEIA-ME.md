# Construtor da família `Shaft_Sugerido_TrichesMEP`

A família marca, no modelo do Revit 2023, um local de shaft sugerido pelo TrichesMEP Hidro. Esta pasta cria a RFA pela Ponte (add-in local que executa DLLs de comando no Revit) e guarda o que dá para conferir sem o Revit.

**Verificada em 26/12/2026 no Revit 2023 (23.0.10.18).** A [família do plugin](../../src/TrichesMEP.Hidro/familias/Shaft_Sugerido_TrichesMEP.rfa) passou em 132 conferências de construção e 150 de reabertura e uso em projeto, sem avisos. A inspeção das cinco imagens confirmou o preenchimento nos quatro tamanhos, o giro de 30° e o tubo visível sobre a hachura. O 3D permaneceu igual ao da versão sem preenchimento.

| Arquivo | Função |
|---|---|
| `especificacao.json` | O que a família tem: parâmetros com GUID, planos, aparência, casos de flexão |
| `Comando.cs` | Entrada (`TaskCommand.Run`), recibo, tabelas de parâmetros e casos, peças comuns |
| `Preparar.cs` | Modo `preparar`: lê a família irmã e ensaia o desenho da planta |
| `Construir.cs` | Modo `construir`: cria, flexiona, limpa e salva a RFA |
| `Verificar.cs` | Modo `verificar`: reabre uma cópia e a ensaia num projeto em memória, com imagens |
| `rodar.ps1` | Compila e, só com `-Ponte`, envia o pedido |
| `conferir-offline.ps1` | Compara a especificação com o construtor, sem Revit |

GUID e nome de parâmetro ficam só na tabela `Campos`, em `Comando.cs`. Ao mudar um valor, mude também `especificacao.json` e rode `conferir-offline.ps1`.

## Antes de rodar no Revit

- Peça autorização ao usuário. O comando abre e fecha documentos na sessão dele.
- Deixe o Revit 2023 aberto e ocioso, com a Ponte ativa.
- O ensaio passou com o Revit na tela Início. Se a exportação ativar o projeto em memória e impedir seu fechamento, o recibo reprova. Nesse caso, repita com um projeto descartável salvo ativo para que o comando possa devolver o foco a ele.
- O modelo genérico métrico PTB precisa do template de item de detalhe métrico em português ou inglês para obter o tipo de região preenchida.
- A sessão precisa de um arquivo de parâmetros compartilhados configurado. O comando troca esse caminho durante a criação e o devolve. Se não houver nenhum, o Revit pode recusar a volta para vazio, e o recibo reprova.
- A Ponte só aceita DLL e pasta dentro das pastas autorizadas. Sem `-Raiz`, a execução fica na pasta da própria Ponte.

## Ordem

Na raiz do repositório:

```powershell
$familia = '.\familias\desenvolvimento'
$ponte = 'C:\caminho\PonteRevit'

# Sem Revit
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$familia\conferir-offline.ps1"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$familia\rodar.ps1" -SomenteCompilar

# 1. Ensaio do desenho da planta. -FamiliaIrma é opcional
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$familia\rodar.ps1" -Ponte $ponte -Modo preparar -FamiliaIrma 'C:\caminho\Furação Retangular Laje_TrichesMEP.rfa'

# 2. A DLL fica na Ponte. Para a RFA, use uma pasta existente fora do perfil.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$familia\rodar.ps1" -Ponte $ponte -Modo construir -PastaSaida 'C:\ProgramData\TrichesMEP-Hidro\Familias'

# 3. Verificação da RFA construída
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$familia\rodar.ps1" -Ponte $ponte -Modo verificar -Construcao 'C:\ProgramData\TrichesMEP-Hidro\Familias\shaft-<id>\<carimbo>\construcao.json'
```

1. **Preparar.** Leia `tecnicaIndicada` em `preparacao.json`. Se ela for diferente de `TecnicaDasDiagonais`, troque a constante no topo de `Construir.cs` e `planta.tecnica` em `especificacao.json`, e rode `conferir-offline.ps1`. Se as três reprovarem no mesmo passo, o defeito é daquele passo, e não do desenho da planta. Compare também a planta e as subcategorias da família irmã com as desta.
2. **Construir.** Só siga com `ok: true`. Reprovada, a RFA fica na pasta para exame, e `rodar.ps1` recusa verificá-la.
3. **Verificar.** Compile com a mesma técnica da construção. Confira os sete planos da técnica A e o piso acabado fixado em Z = 0. O tipo de região deve ter preenchimento sólido verde claro, sem máscara, em segundo plano.
4. **Olhar.** Abra cada imagem da pasta de saída. O comando só prova que o arquivo existe; `verificacaoVisual` sai sempre como pendente. A aparência e a subcategoria são aprovadas pelo usuário.
5. **Publicar.** Copie a RFA para o destino e confira o SHA-256 com o de `construcao.json`. Não abra nem salve a RFA no destino: o Revit criaria uma `.0001.rfa` ao lado.

`rodar.ps1` sai com erro se o recibo reprovar. Se o prazo da Ponte vencer (540 s), consulte antes de repetir: `& "$ponte\send.ps1" -Status <id> -AsJson`.

Cada execução ganha uma pasta nova, `<raiz>\shaft-<id>`, com a DLL, `pedido.json` e `saida\<carimbo>\`. Com `-PastaSaida`, a construção grava os resultados em `<pasta de saída>\shaft-<id>\<carimbo>\`. O recibo da Ponte fica em `.local\ensaios-revit\familia-shaft\<id>\recibo-da-ponte.json`.

**Caminho dentro da RFA.** O Revit grava na RFA o caminho em que ela foi salva. Publique só uma RFA construída fora do perfil do usuário. `construcao.json` diz se achou o caminho do perfil no arquivo (`rfaGuardaCaminhoDoPerfil`).

## O que cada recibo prova

Todo recibo traz a versão do Revit, cada conferência com `OK` ou `FALHA` e o valor medido, os avisos do Revit e as notas. `ok` só é verdadeiro sem falha, sem aviso e sem erro. Todos comparam o título e o estado de modificação dos documentos do usuário antes e depois, e o arquivo de parâmetros compartilhados da sessão. O recibo leva só a quantidade de documentos, nunca o título.

| Recibo | Prova | Não prova |
|---|---|---|
| `preparacao.json` | Quais das três técnicas aceitam todas as travas e acompanham 210 × 210, 1500 × 400 e a volta, com as coordenadas das pontas e o resultado de cada passo. O que a família irmã tem | A família final |
| `construcao.json` | Cada passo da criação; nos quatro casos, com commit: um sólido, volume, limites em X, Y e Z, valores, pontas das linhas e nenhum aviso. Termina no padrão, sem aviso gravado no documento. Bytes e SHA-256 da RFA | O que ficou gravado no arquivo; o comportamento em projeto |
| `verificacao.json` | Na cópia reaberta: GUIDs, dados, grupos, padrões, opções, planos, material, subcategoria, visibilidade e prévia. No projeto: tipo com Autor e Versão, quatro instâncias, uma girada 30°, dez parâmetros gravados e relidos pelo GUID, sólido e limites, planta com as linhas e sem o volume, Situação trocada numa só e nenhum aviso novo. RFA intacta | A aparência: isso é de quem abre as imagens |

## Desenho da planta

Em planta, a região preenchida verde clara (RGB 174, 226, 197) acompanha os quatro planos laterais. As bordas da região são invisíveis para preservar o contorno verde do shaft. Mantenha **Desenhar em primeiro plano** desligado. Mesmo sem máscara, uma região sólida em primeiro plano encobriu o tubo de teste. O volume aparece em 3D e fica desligado em planta.

O contorno e as diagonais usam a técnica A. O modo `preparar` compara as três alternativas abaixo.

- **A:** seis linhas simbólicas, com cada ponta alinhada aos planos. É a preferida. A lista de pares aceitos por `NewAlignment` na documentação não traz plano com ponto.
- **A2:** as mesmas linhas, com cada ponta alinhada às linhas do contorno. O par linha com ponto está na lista.
- **B:** mescla de 2 mm no piso, visível só em planta. Não depende de ponta de linha, mas aparece no 3D: a API não oferece desligar uma forma só no 3D.

São 20 alinhamentos nas linhas: quatro nas linhas do contorno e 16 nas pontas. A ponta do contorno recebe só o plano que falta, porque a linha já está presa ao outro.

## Conferências da API nos recibos

| Chamada | Onde aparece |
|---|---|
| `NewAlignment` com a ponta de uma linha simbólica (`GetEndPointReference`), a plano ou a linha | "travar a ponta…" |
| `NewAlignment` de linha simbólica inteira com plano | "travar o contorno em…" |
| `NewBlend` com perfis retangulares travados (só na técnica B) | "travar a mescla em…" |
| `SymbolicCurve.Subcategory` com `Category.GetGraphicsStyle` | "subcategoria da linha…" |
| `Category.LineColor` e `SetLineWeight` | "cor…" e "espessura… da subcategoria" |
| `FamilyElementVisibility` com `IsShownInTopBottom` e `IsShownInPlanRCPCut` desligados | "vistas do volume" e "a planta não mostra o volume" |
| `ExternalDefinitionCreationOptions.Description` e `FamilyManager.SetDescription` | "descrição de…" |
| `SketchPlane.Create` com o id do nível | "plano de esboço no nível de referência" |
| `Application.FamilyTemplatePath` | campo `template` |
| `ROOM_CALCULATION_POINT` | "opção ROOM_CALCULATION_POINT" |
| Texto de várias linhas com quebra e Comprimento negativo | "gravar Observações (Shaft)", "gravar Sobra de queda (Shaft)" e "os dez parâmetros, pelo GUID" |
| `ViewPlan.Create` e `ElementTransformUtils.RotateElement` | "criar a planta do nível" e "girar o caso…" |
| `get_Geometry` de planta para ler linhas simbólicas e o estilo delas | "contorno e diagonais…" e "linhas da planta na subcategoria" |

## O que não foi testado

- Os estilos de vista dos projetos do escritório. O teste usa um tubo nativo em projeto métrico descartável.
- A dica dos parâmetros ao passar o mouse: a API do Revit 2023 grava a descrição, mas não a lê de volta da RFA.
- As setas de arraste. Planos com referência nomeada e cota de instância mostram setas na planta, e um arraste sem querer muda a largura ou a profundidade.
- O template em inglês, usado só se o português faltar.
- Projeto que já tem outra versão da família. O plugin não substitui a carregada; `Versão` diz qual é.
