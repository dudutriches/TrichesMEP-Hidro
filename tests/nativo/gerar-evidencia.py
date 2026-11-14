# Gera docs/testes/tracado-robustez-<pacote>-<data>.json: cenarios nativos com os nomes e SHA-256 dos recibos locais.
# Uso: python gerar-evidencia.py <arquivo de saida>. A cada pacote novo, acrescentar os cenarios e atualizar o pacote.
import hashlib, io, json, os, re, subprocess, sys

# Recibos do harness: ficam fora do git, em .local do clone principal (tambem quando o script roda de um worktree).
comum = subprocess.run(['git', '-C', os.path.dirname(os.path.abspath(__file__)), 'rev-parse', '--path-format=absolute', '--git-common-dir'],
                       capture_output=True, encoding='utf-8', check=True).stdout.strip()
recibos = os.path.join(os.path.dirname(comum), '.local', 'ensaios-revit', 'robustez', 'recibos')
saida = sys.argv[1]
arquivos = sorted(os.listdir(recibos))

def sha(nome):
    return hashlib.sha256(open(os.path.join(recibos, nome), 'rb').read()).hexdigest()

def colher(padroes):
    nomes = [n for n in arquivos if any(re.match(p, n) for p in padroes)]
    return [{'arquivo': n, 'sha256': sha(n)} for n in nomes]

E = 'entrada real (SendInput) com diagnóstico da sessão pela ponte'
P = 'pedido pela ponte (mesmos métodos da sessão), sem entrada real'
PE = 'pedido pela ponte (mesmos métodos da sessão) e entrada real (SendInput)'
cenarios = [
 # ------------------------------------------------------------ robustez
 ('enter-mantido', 'r20', 'defeito demonstrado na R04 e corrigido', E,
  'Na R04 a repetição do Enter que confirmou chegava ao Revit como "repetir último comando" e reabria a ferramenta. '
  'Na r20 a tecla é escoada até a soltura: nenhum Enter chegou ao Revit, uma montagem só, eventos desinscritos.',
  [r'r04-17-', r'r20-1[3-7]-']),
 ('cliques-rapidos', 'r20', 'aprovado', E,
  'Clique triplo fixa o destino uma vez. Clique duplo em "Confirmar e continuar" cria uma montagem só.',
  [r'r20-2[0-6]-']),
 ('foco-na-barra', 'r21', 'defeito corrigido e aprovado', E,
  'Com o foco na barra a prévia segue o cursor e o clique na planta fixa o ponto indicado.',
  [r'r21-0[1-7]-']),
 ('esc-apos-confirmar-e-continuar', 'r24', 'defeito corrigido e aprovado',
  PE + ': Esc por mensagem na fila da thread do Revit, foco na barra e na vista por clique real. '
  'Exceção: em r22-13, clique real e Esc pelo teclado global',
  'Esc logo após "Confirmar e continuar": o trecho confirmado fica, só a prévia sai e a sessão encerra. '
  'Ensaiado com o foco na barra e na vista, e com as duas ações pendentes no mesmo ciclo.',
  [r'r22-0[4-5]-', r'r22-1[0-4]-', r'r24-4[0-3]-', r'r24-5[0-6]-']),
 ('pan-com-botao-central', 'r24', 'aprovado', E,
  'A sessão sobrevive ao pan; a prévia volta ao ponto do modelo sob o cursor; nada é criado. '
  'Depois do pan o clique fixa exatamente o ponto do modelo indicado.',
  [r'r24-6[0-9]-', r'r24-8[0-4]-']),
 ('zoom-durante-o-clique', 'r24', 'aprovado', E,
  'Roda e clique com 0 a 14 ms de intervalo, nas duas ordens: a fixação é recusada com aviso e nenhum destino '
  'diferente do indicado é fixado.',
  [r'r24-7[0-6]-', r'r24-8[5-6]-']),
 ('foco-em-outro-painel-do-revit', 'r27', 'defeito demonstrado na r25/r26 e corrigido', E,
  'Com o foco no Navegador de projeto, RefreshActiveView não repinta a planta (3 chamadas sem desenho); '
  'UpdateAllOpenViews repinta. Na r27 a prévia segue o cursor, Espaço alterna, o primeiro clique fixa e, ao encerrar, '
  'a prévia some da tela.',
  [r'r25-', r'r26-', r'r27-0[1-9]-', r'r27-1[0-1]-']),
 ('campo-de-propriedades-em-edicao', 'r27', 'aprovado', E,
  'Com um campo de Propriedades em edição a sessão pausa (sem tomar o foco nem teclas). Retoma quando o Revit sai da edição.',
  [r'r27-7[0-7]-']),
 ('outro-aplicativo-em-primeiro-plano', 'r27', 'aprovado', E,
  'Com outro aplicativo na frente e o cursor sobre a planta o destino não muda; ao voltar ao Revit a prévia retoma.',
  [r'r27-8[0-7]-']),
 ('dialogo-nativo-durante-a-sessao', 'r27, r32, r34 e r36', 'aprovado', E,
  'O lembrete nativo de salvamento abriu durante a sessão, cinco vezes. Foi cancelado sem salvar; a sessão continuou.',
  [r'r27-6[0-8]-', r'r32-0[1-5]-', r'r35-09-', r'r36-17-', r'r37-07-']),
 ('troca-de-vista', 'r27', 'aprovado', PE + ' para mover o cursor e fechar o aviso com Enter',
  'Ativar outra vista encerra a sessão com aviso; prévia, entrada e eventos são liberados; modelo intacto.',
  [r'r27-2[0-8]-']),
 ('edicao-externa-do-modelo', 'r27', 'aprovado', PE + ' para mover o cursor e fechar o aviso com Enter',
  'Uma transação externa encerra a sessão com aviso; só os elementos da edição externa foram acrescentados; '
  'uma segunda edição não alcança a sessão encerrada.',
  [r'r27-3[0-8]-']),
 ('troca-de-documento', 'r27', 'aprovado', PE + ' para mover o cursor e fechar o aviso com Enter',
  'Abrir e ativar outro documento encerra a sessão com aviso; ao voltar, a sessão encerrada não reage.',
  [r'r27-4[0-8]-']),
 ('fechamento-do-documento', 'r29', 'aprovado', PE + ' para mover o cursor; fechamento pelo comando nativo Fechar',
  'Fechar o documento da sessão (cópia QA2, sem salvar) encerra tudo sem diálogo e sem erro no log; '
  'o Revit segue aberto e o outro documento fica idêntico.',
  [r'r29-0[5-9]-', r'r29-1[0-7]-']),
 # ------------------------------------------------------------ curva real
 ('curva-real-do-tipo-de-tubo', 'r24', 'aprovado nos dois tipos ensaiados',
  'pedido pela ponte (mesmos métodos da sessão), sem entrada do harness. De r24-11 a r24-16 a sessão seguiu o cursor '
  'movido fora do harness e encerrou sem pedido pela ponte; refeito com o cursor parado fora da planta '
  '(r24-20 a r24-23 e r24-30 a r24-38)',
  'A prévia desenha a curva lida de uma montagem de ensaio revertida: curva genérica no tipo Standard e curva DWV '
  'no tipo PVC - Sanitary. O ensaio deixa IDs e rede idênticos.',
  [r'r24-0[1-6]-', r'r24-1[0-6]-', r'r24-2[0-3]-', r'r24-3[0-8]-']),
 # ------------------------------------------------------------ captura
 ('captura-de-ponta-compativel', 'r28', 'aprovado', E,
  'Perto de uma ponta livre paralela e deslocada o destino passa a ser a ponta; ficam só as rotas que chegam '
  'alinhadas (início e central).',
  [r'r28-2[0-1]-']),
 ('recusas-com-motivo', 'r28', 'aprovado', E,
  'Outro sistema, DN 50, cota 12,1 mm fora (com a declividade que encaixaria) e ponta virada: sem rota, motivo na tela, '
  'modelo intacto. Ao afastar o cursor volta o ponto livre.',
  [r'r28-2[2-6]-']),
 ('ponto-livre-pelo-botao-direito', 'r28', 'aprovado', E,
  'Junto da ponta compatível, o botão direito fixa o ponto do clique sem prender; o esquerdo prende e '
  '"Confirmar e continuar" fica desabilitado.',
  [r'r28-3[0-2]-']),
 ('ligacao-paralela-e-desfazer', 'r28', 'aprovado', E,
  'Enter cria 3 tubos, 2 curvas e 2 luvas; as 6 portas ficam ligadas e as duas pontas deixam de estar livres. '
  'Ctrl+Z restaura IDs e rede exatos; Ctrl+Y devolve o estado ligado.',
  [r'r28-3[3-9]-']),
 ('ligacao-em-linha', 'r28', 'aprovado', E, 'Ramal reto ligado à ponta em linha.', [r'r28-b-']),
 ('ligacao-a-45-graus', 'r28', 'aprovado', E, 'Só o desvio no final é oferecido; os dois tubos novos ficam ligados à ponta.', [r'r28-c-']),
 ('falha-com-reversao', 'r28', 'aprovado', E,
  'Ponta em tubo de 20 mm, curto demais para a luva: a conferência recusa, a montagem é revertida e IDs e rede '
  'ficam idênticos; a sessão mantém o destino e mostra o motivo.',
  [r'r28-d-']),
 ('inclinacao-diferente-avisada', 'r28, r29 e r32', 'aprovado', E,
  'Ramal a 1% em ponta plana: o Revit liga ajustando o último tubo em 0,26 mm. A partir da r29 o ajuste é avisado '
  'antes de confirmar.',
  [r'r28-e-', r'r29-0[0-3]-', r'r32-0[6-9]-', r'r32-1[0-1]-']),
 ('tolerancia-da-luva-medida', 'r32', 'medido', P,
  'Ponta plana e ramal inclinado: a montagem de ensaio une a 1%, 1,2% e 1,4% (0,80°) e falha a 1,6%, 1,8% e 2% (0,92° ou mais).',
  [r'r32-2[0-5]-']),
 ('origem-desalinhada-recusada', 'r33', 'aprovado', P,
  'Ponta que sobe no sentido do ramal e ponta plana com 2%: a sessão não abre e o motivo traz as duas inclinações.',
  [r'r33-0[1-3]-']),
 # ------------------------------------------------------------ textos sobre a planta
 ('cartao-faixa-e-alternativas', 'r30 a r33', 'aprovado', E,
  'Cartão junto do cursor (verde, âmbar com aviso, vermelho com motivo), faixa de atalhos no topo da vista e '
  'alternativas tracejadas. O clique atravessa o cartão e chega à planta; a janela sob o cursor continua sendo a vista.',
  [r'r30-0[1-2]-', r'r31-0[5-8]-', r'r32-0[5-9]-', r'r32-1[0-1]-', r'r33-0[4-8]-']),
 ('comando-pela-faixa-e-declividade', 'r32', 'aprovado', E,
  'Botão real da faixa, escolha da ponta, janela de declividade já preenchida pelo DN e "1.5" com ponto aceito; '
  'origem e parâmetros registrados no log do produto.',
  [r'r32-1[2-6]-']),
 # ------------------------------------------------------------ r34
 ('nova-tentativa-de-origem', 'r34', 'aprovado', E,
  'Ponta já ligada escolhida pelo botão da faixa: o motivo aparece e a escolha se repete, sem voltar ao botão.',
  [r'r34-01-']),
 ('declividade-abaixo-do-minimo', 'r34', 'aprovado', E,
  '"0.5" em DN 100 avisa que está abaixo do mínimo usual e só segue na segunda confirmação.',
  [r'r34-0[2-3]-']),
 ('cartao-junto-do-topo', 'r34', 'aprovado', E,
  'Junto do topo da vista o cartão passa para baixo do cursor.',
  [r'r34-04-']),
 ('resultado-com-as-pecas', 'r34', 'aprovado', E,
  'Depois do Enter a faixa fica 5 s com o que foi criado, com família e tipo das peças, e some; o log registra o mesmo.',
  [r'r34-0[5-7]-']),
 # ------------------------------------------------------------ r35: achados da revisão do código
 ('esc-seguido-de-enter', 'r35', 'defeito demonstrado na r34 e corrigido',
  'pedido pela ponte (mesmos métodos da sessão); Enter por mensagem na fila da thread do Revit; entrada real (SendInput) '
  'só no preparo: Revit à frente com o cursor em 1500, 700, e clique em Cancelar no lembrete de salvamento',
  'Encerrar e, antes de a sessão fechar, Enter na vista. Na r34 o ramal era criado depois do cancelamento '
  '(22.331 para 22.339 elementos). Na r35 a sessão encerra e o modelo fica igual.',
  [r'r35-0[3-9]-', r'r35-1[0-8]-']),
 ('espaco-sem-destino', 'r35', 'aprovado',
  'pedido pela ponte (mesmos métodos da sessão); Espaço por mensagem na fila da thread do Revit. Antes de r35-20, '
  'entrada real sem recibo (entrada.ps1 sem -Recibo, então opcional): Revit à frente e cursor em 300, 900',
  'Espaço sem destino indicado não muda a mensagem da barra.',
  [r'r35-2[0-3]-']),
 ('foco-com-destino-fixado', 'r35', 'defeito corrigido e aprovado', E,
  'Destino fixado, clique no Navegador de projeto (foco fora da vista) e cursor de volta à planta sem clicar: '
  'o foco volta à vista, Espaço alterna a rota e Enter confirma (3 tubos, 1,91 m). A vista ativa não mudou.',
  [r'r35-2[4-8]-']),
 ('zoom-com-o-cursor-parado', 'r35', 'defeito demonstrado na r34 e corrigido', E,
  'Cursor a 110 mm de uma ponta compatível a 5 mm/px (alcance de 120 mm), um passo da roda sem mover o mouse (alcance de 104 mm). '
  'Na r34 a tela continuou mostrando a ponta presa e o clique fixou o ponto livre. Na r35 a prévia reavalia nos dois '
  'sentidos do zoom e o clique fixa o que a tela mostra.',
  [r'r35-3[0-9]-', r'r35-40-']),
 ('clique-durante-o-zoom-reavalia', 'r35', 'aprovado', E,
  'Clique e roda no mesmo milissegundo: a fixação é recusada com aviso, a captura é reavaliada no enquadramento novo '
  'e o aviso continua na tela 3 s depois, com o cursor parado.',
  [r'r35-4[1-8]-']),
 ('ponta-recusada-na-mesma-posicao', 'r35', 'defeito demonstrado na r34 e corrigido', E,
  'Tubo vertical solto sobre a ponta de um tubo compatível. Na r34 a captura parava na ponta vertical e recusava. '
  'Na r35 prende na ponta compatível e o Enter liga os dois tubos (conferido no log do produto).',
  [r'r35-49-', r'r35-5[0-8]-', r'r35-9[3-7]-']),
 ('ligacao-com-ponta-0-3-mm-abaixo', 'r35', 'aprovado', E,
  'Ponta de destino 0,3 mm abaixo da cota de chegada (dentro da tolerância de 0,5 mm da captura): a luva liga, '
  'as duas portas do tubo novo ficam conectadas e o último tubo se inclina até a ponta.',
  [r'r35-59-', r'r35-6[0-4]-']),
 ('caixa-de-texto-wpf-em-edicao', 'r35', 'defeito demonstrado na r34 e corrigido', E,
  'Foco no campo de busca do Revit (caixa de texto WPF na janela principal) e cursor sobre a planta. Na r34 o foco era '
  'tomado pela vista. Na r35 a sessão espera, o foco fica no campo e um clique na planta retoma.',
  [r'r35-6[5-9]-', r'r35-7[0-2]-', r'r35-7[6-9]-', r'r35-8[0-1]-']),
 ('motivo-da-falha-ao-alternar', 'r35', 'aprovado', E,
  'Montagem recusada (ponta em tubo curto demais para a luva) e Espaço: a rota seguinte aparece sem o motivo da anterior.',
  [r'r35-7[3-5]-']),
 ('comando-pela-faixa-na-r35', 'r35', 'aprovado', E,
  'Botão real da faixa com a vista encaixada: a conferência nova da janela da vista passa, a ponta é escolhida e a sessão abre.',
  [r'r35-8[2-3]-']),
 ('sem-rota-e-volta', 'r35', 'aprovado', E,
  'Cursor atrás da saída: sem rota e sem prévia, com o motivo. De volta à frente, a prévia é desenhada de novo.',
  [r'r35-8[4-5]-']),
 ('barra-e-faixa-acompanham-a-vista', 'r35', 'aprovado', E,
  'Janela do Revit restaurada, estreitada e maximizada de novo com a sessão aberta: a barra e a faixa acompanham a área '
  'da vista, a faixa quebra em três linhas na vista de 489 px e a sessão continua ativa.',
  [r'r35-8[7-9]-', r'r35-9[8-9]-', r'r35-a[0-1]-']),
 ('confirmar-e-continuar-na-r35', 'r35', 'aprovado', E,
  'Clique real em "Confirmar e continuar": um tubo criado, a sessão segue da ponta nova com a prévia desenhada e '
  'Esc encerra mantendo o trecho confirmado.',
  [r'r35-b[0-5]-']),
 ('esc-encerra-na-r35', 'r35', 'aprovado',
  'Esc pela ponte, por mensagem na fila da thread do Revit; diagnóstico da sessão pela ponte; posição da janela pelo Windows; '
  'entrada real (SendInput) só antes do Esc: abertura das duas sessões pela faixa, tubo e Enter (na r36, com a declividade '
  'digitada) e os ensaios anteriores de cada sessão (cursor sobre a vista, e em r35-86 o fim do arrasto até a borda direita '
  'caiu na janela de outro aplicativo que cobre a vista; na r36, clique em Cancelar no lembrete de salvamento, cliques para '
  'fixar e em "Confirmar e continuar" e a barra arrastada pelo título)',
  'Esc encerra a sessão sem criar nada.',
  [r'r35-8[2-9]-', r'r35-9[0-1]-', r'r36-1[3-9]-', r'r36-2[0-6]-']),
 # ------------------------------------------------------------ r36: achados da segunda revisão
 ('ensaio-da-curva-reprovado', 'r36', 'defeito demonstrado na r35 e corrigido', P,
  'Tipo de tubo próprio da QA sem curva nas preferências: o ensaio falha, a sessão abre com o aviso e só oferece o ramal reto. '
  'Na r35 todo destino sem rota mostrava o texto do ensaio. Na r36, no eixo da saída vale o motivo com a medida '
  '(reta curta, atrás da saída) e fora do eixo vale o texto do ensaio.',
  [r'r35-c[0-9]-', r'r35-d0-', r'r36-0[1-9]-', r'r36-1[0-2]-']),
 ('declividade-com-enter-mantido', 'r36', 'aprovado', E,
  '"0.5" em DN 100 e Enter mantido (três pressões sem soltar): o aviso aparece e a janela continua aberta. '
  'Trocar para "0.4" e confirmar avisa de novo com o valor novo; a segunda confirmação abre a sessão a 0,4%.',
  [r'r36-1[3-68]-']),
 ('barra-cresce-para-cima', 'r36', 'aprovado', E,
  '"Confirmar e continuar" põe o resultado no rodapé: o topo da barra sobe 59 px e a base fica em 1963, dentro da vista (1975).',
  [r'r36-19-', r'r36-20-']),
 ('barra-arrastada-fica-onde-foi-deixada', 'r36', 'aprovado', E + '; posição da janela pelo Windows',
  'Sem arrastar, a barra já crescida acompanha a vista quando a janela do Revit é estreitada e devolvida. Arrastada pelo título, '
  'fica no lugar nas duas mudanças; a faixa continua acompanhando a vista.',
  [r'r36-2[1-3]-']),
 ('cartao-em-vista-estreita', 'r36', 'aprovado', E + '; posição da janela pelo Windows',
  'Vista de 489 px, cursor em x = 800 e mensagem de 766 px: o cartão encosta na borda esquerda da vista (x = 705), acima do cursor, e fica na tela.',
  [r'r36-24-']),
 ('captura-e-ligacao-na-r36', 'r36', 'aprovado', P,
  'Destino junto de uma ponta compatível: capturada, confirmada e ligada (1 tubo, 1,50 m, luva); conferido no log do produto.',
  [r'r36-2[7-9]-', r'r36-3[0-2]-']),
 # ------------------------------------------------------------ r37: achados da terceira revisão
 ('declividade-primeiro-enter', 'r37', 'defeito demonstrado na r36 e corrigido', E,
  'Segunda abertura da janela de declividade na mesma sessão do Revit. Na r36 o primeiro Enter era ignorado e a janela ficava aberta. '
  'Na r37 um Enter abre a sessão. Com "0.5" e a tecla 5 ainda presa quando o Enter desce, o Enter mantido mostra o aviso e não o confirma; '
  'um segundo Enter abre a sessão a 0,5%.',
  [r'r37-0[2-4]-', r'r37-08-', r'r37-1[4-6]-', r'r37-2[3-9]-', r'r37-3[0-2]-']),
 ('barra-com-seis-linhas-acompanha', 'r37', 'defeito demonstrado na r36 e corrigido',
  'pedido pela ponte (mesmos métodos da sessão) para fixar, ajustar o destino, continuar e confirmar, para abrir a terceira '
  'sessão e para encerrar a da r36; posição da janela pelo Windows; entrada real (SendInput) na abertura das duas primeiras '
  'sessões pela faixa, tubo e Enter, no clique em Cancelar no lembrete de salvamento e no movimento do cursor antes de devolver a janela',
  'Destino fixado em ponta plana com o aviso de inclinação (seis linhas na barra). Na r36 a barra crescia para baixo, passava da vista '
  'e ficava para trás quando a janela do Revit mudava. Na r37 ela cresce para cima (base em 1964, vista até 1975) e acompanha a vista '
  'estreitada. A janela só foi devolvida depois de o destino ser solto, com a barra já curta, que voltou ao canto. Com o resultado no '
  'rodapé e seis linhas, a base continua no lugar.',
  [r'r37-0[2-4]-', r'r37-0[7-9]-', r'r37-1[0-2]-', r'r37-1[4-9]-', r'r37-2[0-2]-', r'r37-3[3-8]-']),
 ('cartao-cabe-na-vista-estreita', 'r37', 'aprovado', E + '; posição da janela pelo Windows',
  'Vista de 489 px: o cartão quebra em três linhas, ocupa 487 px e fica inteiro dentro da vista, com o cursor no meio e junto da borda direita.',
  [r'r37-2[0-2]-']),
]

doc = {
 'schemaVersion': 1,
 'date': '2026-11-13',
 'status': 'cenarios_nativos_executados_aprovados_com_limites_residuais',
 'product': {'branch': 'feat/tracado-robustez', 'package': '0.2.0_20261113_r37', 'assemblyVersion': '0.2.0.2547', 'revit': '2023'},
 'offline': {'buildErrors': 0, 'buildWarnings': 0, 'corePassed': 336, 'loaderPassed': 48, 'interfacePassed': 87},
 'ambiente': {'dpi': 192, 'escalaDeTela': '200% (3840 x 2160)', 'documentoDeEnsaio': 'cópia QA própria, aberta, modificada e nunca salva',
              'segundoDocumento': 'cópia QA2 própria, usada só para troca e fechamento de documento, fechada sem salvar'},
 'evidencePolicy': {
   'origem': 'Recibos locais do harness de robustez e observações de tela feitas pelo agente executor.',
   'privacidade': 'Os recibos completos ficam fora do repositório; aqui constam nomes de arquivo, SHA-256 e resumos.',
   'comparacaoDeModelo': 'Hash dos IDs de todos os elementos e hash da rede canônica de tubos, portas e referências, sem tolerância.'},
 'cenarios': [{'id': i, 'pacote': p, 'resultado': r, 'prova': t, 'resumo': s, 'recibos': colher(pad)} for (i, p, r, t, s, pad) in cenarios],
 'estadoFinal': {'documentosAbertos': 1, 'qaModificadaENaoSalva': True, 'arquivoQaEmDiscoInalterado': True,
                 'elementos': 22421, 'tubos': 571, 'sessaoAtiva': False, 'hookAtivo': False, 'previaRegistrada': False},
 'pendentes': [
   'Outras escalas de tela: só 200% (192 DPI) foi ensaiado; o cartão e a faixa não foram vistos a 100% e 150% nem em segundo monitor.',
   'Limite exato da luva entre 0,80° e 0,92°; medido só com o tipo Standard e DN 100.',
   'Coincidência milimétrica entre o contorno da curva na prévia e a peça criada não foi medida; a comparação foi visual.',
   'Captura só de ponta livre de tubo reto. Aparelhos, junção em tubo, reduções e ventilação continuam fora.',
   'Troca de lado do cartão em vista larga: vista só junto do topo; a borda direita da planta fica sob uma janela de outro aplicativo nesta máquina.',
   'Recusa do comando com a aba da vista destacada da janela principal: não ensaiada (só o caminho com a vista encaixada).',
   'Teto de 400 traços por trecho e dica do botão Alternar: só por leitura do código.',
   'Painel web de outro add-in com o foco (classe Chrome_): não ensaiado; o ensaio da caixa de texto usou o campo de busca do Revit.',
   'Sessão viva numa versão antiga do pacote enquanto outra é instalada: o botão da versão nova abre uma segunda sessão.'],
 'fullHomologationClaimed': False,
}
vazios = [c['id'] for c in doc['cenarios'] if not c['recibos']]
assert not vazios, vazios
# A prova tem de dizer se houve entrada real do harness, tambem a do preparo. O -Recibo e obrigatorio desde eba1964,
# e o recibo .entrada.txt e gravado antes do primeiro evento desde f144411; antes, so no fim, e a entrada interrompida
# no meio nao deixava recibo. O historico da sessao de ensaio, em 13/11, tem entradas sem recibo:
# - duas chamadas diretas sem -Recibo: 21:51:13, antes de r35-20 (espaco-sem-destino, em SEM_RECIBO), e 21:52:56,
#   entre r35-34 e r35-35 (cenario que ja tem recibos de entrada);
# - seis chamadas com -Recibo paradas pelo Esc que elas mesmas enviavam, antes de gravar o recibo: r04-07, r04-19,
#   r20-02, r20-27, r21-27 e r23-21. Nenhum padrao de cenario cobre esses nomes.
# Entrada feita fora do harness nao deixa recibo: vai na prova a mao, sem a expressao "entrada real".
SEM_RECIBO = {'espaco-sem-destino'}
divergentes = [c['id'] for c in doc['cenarios']
               if (c['id'] in SEM_RECIBO or any(r['arquivo'].endswith('.entrada.txt') for r in c['recibos']))
               != ('entrada real' in c['prova'] and 'sem entrada real' not in c['prova'])]
assert not divergentes, divergentes
io.open(saida, 'w', encoding='utf-8', newline='\n').write(json.dumps(doc, ensure_ascii=False, indent=2) + '\n')
# Um recibo pode servir a dois cenarios: o total de referencias e maior que o de recibos.
print(len(doc['cenarios']), 'cenarios;', sum(len(c['recibos']) for c in doc['cenarios']), 'referencias a',
      len({r['arquivo'] for c in doc['cenarios'] for r in c['recibos']}), 'recibos')
