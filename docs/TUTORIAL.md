# Tutorial do TrichesMEP Hidro

Em **TrichesMEP Hidro → Ajuda → Tutorial**, escolha o grupo e o capítulo. O guia abre sem projeto, funciona offline e pode ficar ao lado do Revit durante a consulta. Clicar novamente no botão traz a mesma janela para frente. Feche e abra o tutorial para ver o conteúdo de uma nova versão carregada na sessão.

Pressione **Ctrl+F** ou **/** para buscar comandos e assuntos no índice e no texto dos capítulos, com ou sem acentos. **Enter** abre o primeiro resultado e **Esc** limpa a busca.

Em **Estudos Preliminares**, clique em **Tutorial** para consultar **2.1 Ler e revisar ambientes** na aba **Reservatórios** ou **2.2 Calcular e emitir memoriais** na aba **Resíduos sólidos**. O estudo continua aberto com as alterações pendentes.

Use **←** e **→** ou **Anterior** e **Próximo**. Na busca, as setas movem o cursor. Em uma tabela, rolam as colunas. **Fim** fecha o tutorial. O indicador mostra a posição atual e o ✓ marca cada capítulo aberto com sucesso.

Ao voltar a um traçado ou a uma prévia interativa, clique em uma área livre da barra do comando para retomar o acompanhamento do cursor. Clicar na vista do Revit também devolve o foco, mas no **Traçar Ramal** esse clique pode criar um trecho.

O histórico fica no perfil local do WebView2 do Hidro e é independente do projeto. A escolha de tema usa a preferência de **Estudos**. Se o perfil não permitir gravar o histórico, a janela avisa e a leitura continua.

## Distribuição

O botão exige o novo proxy do Loader. Ao atualizar uma instalação anterior, siga [Instalação](INSTALACAO.md) com o Revit fechado e a atualização do Loader habilitada. A pasta `ui/tutorial` acompanha a versão. O tutorial usa a ponte local para receber versão e tema, salvar a escolha de tema, maximizar e fechar a janela. Nenhuma dessas ações pede acesso ao modelo.

## Manutenção

- O índice em `src/TrichesMEP.Hidro/ui/tutorial/navegacao.mjs` associa cada número a um arquivo em `capitulos`. Preserve os números existentes ao ampliar o guia. Verifique os links `data-ir`, os nomes da faixa e a ordem real das ações no comando.
- Use SVG local com descrição acessível, texto selecionável, foco visível e as cores dos dois temas. A moldura segue o Tutorial do TrichesDoc e usa os controles comuns do Hidro.
- Execute `node --test tests/ui/tutorial.test.mjs` e o [verificador do produto](PROTOCOLO-DE-ENGENHARIA.md). Ao homologar no Revit, abra o tutorial sem projeto e durante um traçado. Confira que a prévia continua ativa e que é possível consultar o guia enquanto a janela de Estudos está aberta. Verifique a retomada após encerrar e reabrir o programa.
