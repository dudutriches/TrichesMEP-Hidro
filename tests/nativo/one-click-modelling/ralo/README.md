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

### Aparência da família

As bancadas de caixa e ralo capturam o desenho das famílias ainda presentes na planta e na vista 3D escolhida. Para comparar uma louça detalhada, acrescente `-ArquivoBacia $rfaDaBacia` ao comando `abrir`. Para a Deca Carrara P.606, use também `-ApoioBacia parede`. A bancada instala a peça na face interna da parede e exige que a boca de descarga aponte para o piso. Outras famílias hospedadas por face admitem `-ApoioBacia piso`. O recibo registra a orientação da descarga e o resultado da comparação de tipo, posição e conexões das peças originais do Urbitá.

Depois de abrir, execute `& $executor @qa -Acao evidencia`. A pasta `vista-*/imagens/<execução>` reúne uma referência nativa da planta, anterior ao rollback, e a prévia posterior. Compare os arquivos de mesmo sufixo para ver o conjunto, a bacia ou o ralo no mesmo enquadramento. Pressione Espaço, aguarde a mudança de opção e repita `evidencia`. Execute `abrir3d`, aguarde o desenho e faça outra `evidencia` antes de `fechar`. Os recibos identificam a vista, a família, o tipo e a origem gráfica. Em planta, a conferência exige segmentos da família. Em 3D, exige faces trianguladas.

Para uma captura da janela inteira do Revit, a ação `enquadrar` aproxima as peças da opção atual e mantém a barra de comparação visível. A ação `fechar` recupera o enquadramento anterior ao ensaio.

A opção `-MedirZoom` em `abrir` compara o desenho da bacia em dois enquadramentos antes do rollback. No recibo `comparacaoZoom`, as diagonais indicam a distância visível e o SHA-256 permite comparar as coordenadas XY de todos os segmentos da família nos dois níveis de zoom.

### Joelhos e derivações

Com a prévia aberta, execute `evidencia` após cada alternativa de interesse e novamente após `abrir3d`. O campo `montagem` compara as conexões desenhadas com as instâncias nativas observadas durante as transações do Revit. Confira família, tipo, DN, nível, ângulo do joelho, coordenadas das portas e tubos aos quais elas se ligam. Os eixos aparados dos tubos são conferidos em modelo com tolerância de 1 mm. O recibo distingue trechos conceituais e pendências de catálogo das conexões que o Revit conseguiu montar.

A ação `enquadrarConexao` aproxima um par de conexões, com preferência por uma derivação e um joelho. `imagensConexoes` identifica as capturas individuais da opção atual. A verificação de fechamento exige que todos os tubos e conexões temporários observados tenham desaparecido.

Com a bancada aberta na planta, execute `& .\tests\nativo\one-click-modelling\vista\matriz.ps1 @qa -Sonda ralo` (ou `-Sonda caixa`). O script percorre todas as opções em planta e 3D, gera um índice dos recibos com as aferições de tubos e conexões, e fecha a bancada restaurando a vista e a seleção.

Para repetir a comparação de economia de tubo e curvas na saída da caixa, consulte [a referência da Carrara no Urbitá e os comandos de medição](../vista/rota-da-caixa.md).
