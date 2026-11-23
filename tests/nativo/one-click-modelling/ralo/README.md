# Bancada nativa do ralo linear

Abra uma planta da cópia **Urbita-Botao-R54-QA** no Revit 2023. O ensaio usa o mesmo executor e o mesmo controle de câmera e seleção da [bancada de vista](../vista/rodar.ps1). Rode os comandos abaixo a partir da raiz do repositório e ajuste os caminhos para sua instalação.

```powershell
$executor = '.\tests\nativo\one-click-modelling\vista\rodar.ps1'
$qa = @{
    PastaBuild = 'D:\build\net48'
    Ponte      = 'D:\PonteRevit'
    PastaQa    = 'D:\PonteRevit\qa-hidro-urbita\one-click'
}
$familias = @{
    ArquivoRalo   = 'D:\biblioteca\Ralo Linear Central 85mm - Aminox.rfa'
    ModeloFamilia = 'D:\Revit\Family Templates\English\Metric Plumbing Fixture.rft'
}
& $executor @qa -Acao abrir -Sonda ralo @familias
& $executor @qa -Acao estado
# Pressione Espaço com a vista do Revit em foco.
& $executor @qa -Acao estado
& $executor @qa -Acao fechar
```

`PastaBuild` deve conter o Core e o add-in do mesmo build. Informe o catálogo com o tipo de 100 cm e um template métrico de peça hidrossanitária hospedada por nível. O ensaio cria na pasta de QA uma família de chuveiro com um conector físico de água fria. O uso sifonado do ralo é uma escolha explícita da bancada. Para projetos, confira o desconector do produto especificado.

**Abrir** cria quatro paredes temporárias, instancia o ralo, posiciona o chuveiro junto a uma delas e copia a bacia do Urbitá. A seleção envia as três peças ao coletor usado pelo comando e confirma a boca inferior do catálogo. A matriz de resultados exige duas descargas, rotação do ralo, eixo paralelo à parede oposta e folga de 30 mm. Também confere a cota da boca e a coincidência com o primeiro trecho de esgoto.

A bancada desfaz o grupo de transações antes de mostrar as configurações na vista. **Estado** registra a opção na tela, a posição da peça e os contadores de desenho. **Fechar** encerra a sessão de comparação e restaura a planta, o zoom e a seleção. A pasta de QA recebe os registros JSON de cada etapa.
