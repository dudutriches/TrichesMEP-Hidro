"""Resumo das execucoes da bancada das ferramentas MEP.
Uso: python -I analisar.py <pasta dos recibos> <saida.md> [--comparar]
Para cada execucao (meta.json, antes.json, depois.json, log.txt): criados, apagados, alterados e o log condensado.
Recibos do Hidro ficam em pastas <execucao>-proprio-<data>. Com --comparar, cada execucao com recibo dos dois alvos
ganha a comparacao: deslocamentos dos elementos do caso (tolerancia de 1 mm), pecas criadas por categoria e tipo
de peca (sistemas de tubulacao contados a parte), ligacoes entre os papeis, dialogos do Revit e geometria dos tubos
criados por cotovelos e extensao."""
import glob
import json
import math
import os
import re
import sys


def carregar(caminho):
    with open(caminho, encoding='utf-8-sig') as f:
        return json.load(f)


def fmt(v):
    return '(' + ', '.join('%.0f' % x for x in v) + ')'


def delta(a, b):
    return [b[i] - a[i] for i in range(3)]


def resumo(e):
    s = '#%d %s' % (e['id'], e.get('categoria') or e.get('classe'))
    if e.get('papel'):
        s += ' [%s]' % e['papel']
    if e.get('familia'):
        s += ' %s : %s' % (e['familia'], e.get('tipo'))
    elif e.get('tipo'):
        s += ' %s' % e['tipo']
    if e.get('parte'):
        s += ' (%s)' % e['parte']
    if e.get('dnMm'):
        s += ' DN %.0f' % e['dnMm']
    if e.get('deMm'):
        s += ' %s -> %s, %.0f mm' % (fmt(e['deMm']), fmt(e['paraMm']), e.get('comprimentoMm', 0))
    if e.get('declividade'):
        s += ', decl. %.4f' % e['declividade']
    if e.get('redeId') is not None:
        s += ', rede %d' % e['redeId']
    if e.get('pontoMm'):
        s += ' em %s' % fmt(e['pontoMm'])
    if e.get('angulosGraus'):
        s += ', angulos ' + ', '.join('%s=%.1f' % kv for kv in e['angulosGraus'].items())
    return s


def ligacoes(e):
    return {c['id']: tuple(sorted((r['dono'], r['porta']) for r in c.get('refs', []))) for c in e.get('conectores', [])}


def alteracoes(a, d):
    out = []
    for k in ('deMm', 'paraMm', 'pontoMm'):
        if k in a and k in d and max(abs(x) for x in delta(a[k], d[k])) > 0.5:
            out.append('%s %s -> %s (delta %s)' % (k[:-2], fmt(a[k]), fmt(d[k]), fmt(delta(a[k], d[k]))))
    for k in ('dnMm', 'declividade', 'tipo', 'familia', 'sistemaTipo', 'rotacaoGraus', 'redeId'):
        if a.get(k) != d.get(k):
            out.append('%s %s -> %s' % (k, a.get(k), d.get(k)))
    if a.get('angulosGraus') != d.get('angulosGraus'):
        out.append('angulos %s -> %s' % (a.get('angulosGraus'), d.get('angulosGraus')))
    la, ld = ligacoes(a), ligacoes(d)
    for c in sorted(set(la) | set(ld)):
        if la.get(c) != ld.get(c):
            out.append('porta %s: %s -> %s' % (c, list(la.get(c, ())) or 'livre', list(ld.get(c, ())) or 'livre'))
    return out


RUIDO = re.compile(r'Testando par|REJEITADO|={10,}')


def linhas_log(texto):
    linhas, ruido = [], 0
    for linha in texto.splitlines():
        if RUIDO.search(linha):
            ruido += 1
            continue
        m = re.match(r'\[\d{4}-\d\d-\d\d (\d\d:\d\d:\d\d)\.\d+\] \[(\w+)\] (.*)', linha)
        linhas.append(('%s %s%s' % (m.group(1), '' if m.group(2) == 'INFO' else m.group(2) + ' ', m.group(3))) if m else linha)
    return linhas, ruido


def situacao(meta, log):
    classe = meta['classe']
    resultado = r'(Succeeded|Cancelled|Failed)\s*$'
    if meta.get('alvo') == 'proprio':
        # O titulo do perfil ja e uma regex (grau e acentos podem ser curingas).
        padrao = r'\bfim ' + classe + ' ' + resultado
    else:
        padrao = r'\bCONCLU\S+: ' + re.escape(classe) + ' - ' + resultado
    m = re.search(padrao, log, re.MULTILINE)
    if meta.get('canceladoPelaBancada') and not (m and m.group(1) == 'Cancelled' and 'recusado:' in log):
        return 'cancelado pela bancada'
    return m.group(1) if m else 'sem fim no log'


def alvo_da_pasta(d):
    return 'proprio' if '-proprio-' in os.path.basename(d) else 'referencia'


def recibo(d):
    meta = carregar(os.path.join(d, 'meta.json'))
    antes = carregar(os.path.join(d, 'antes.json'))['retrato']
    depois = carregar(os.path.join(d, 'depois.json'))['retrato']
    with open(os.path.join(d, 'log.txt'), encoding='utf-8') as f:
        log = f.read()
    return meta, antes, depois, log


def pontos(e):
    """Pontos que descrevem a posicao: extremos ou ponto de insercao, e a origem de cada conector."""
    p = {}
    for k in ('deMm', 'paraMm', 'pontoMm'):
        if e.get(k):
            p[k] = e[k]
    for c in e.get('conectores', []):
        p['conector %s' % c['id']] = c['xyzMm']
    return p


def por_papel(retrato):
    return {e['papel']: e for e in retrato['elementos'] if e.get('papel')}


def ancora(papeis):
    """Primeiro ponto do primeiro papel: tira a posicao do caso na grade, que muda entre sessoes."""
    return next(iter(pontos(papeis[sorted(papeis)[0]]).values()))


def peca(e):
    return '%s%s' % (e.get('categoria') or e.get('classe'), (' ' + e['parte']) if e.get('parte') else '')


def topologia(retrato):
    ids = {e['id']: e for e in retrato['elementos']}
    rot = {i: e.get('papel') or 'novo ' + peca(e) for i, e in ids.items()}

    def boca(e, porta):
        # Na peça contam a porta e a direção dela: as mesmas ligações com outra porta em cada lado são uma peça virada.
        # A grade só translada os casos, então a direção se compara entre sessões. O + 0.0 tira o zero negativo.
        if not e.get('parte'):
            return rot[e['id']]
        d = next((x['direcao'] for x in e['conectores'] if x['id'] == porta), None)
        return '%s porta %s %s' % (rot[e['id']], porta, tuple(round(x, 1) + 0.0 for x in d) if d else '')

    return {tuple(sorted((boca(e, c['id']), boca(ids[r['dono']], r['porta']))))
            for e in retrato['elementos'] for c in e.get('conectores', []) for r in c.get('refs', []) if r['dono'] in ids}


COMANDOS_DE_SAIDA = {'cotoveloCima', 'cotoveloBaixo', 'cotoveloEsquerda', 'cotoveloDireita', 'extensao'}
EXECUCOES = {e['id']: e for e in carregar(os.path.join(os.path.dirname(__file__), 'casos.json'))['execucoes']}
CASOS_DE_PONTA = {i: e for i, e in EXECUCOES.items() if 'verificarPonta' in e}


def tubos_de_saida(meta, retrato, base, tol):
    """Origem relativa da boca ligada e vetor até a livre. IDs e ordem dos extremos podem variar entre sessões."""
    saidas = []
    elementos = {e['id']: e for e in retrato['elementos']}
    for tubo in elementos.values():
        if tubo['id'] <= meta['maiorIdAntes'] or tubo['classe'] != 'Pipe':
            continue
        portas = tubo['conectores']
        ligadas = [c for c in portas if c['conectado']]
        livres = [c for c in portas if not c['conectado']]
        if len(ligadas) != 1 or len(livres) != 1 or len(ligadas[0]['refs']) != 1:
            raise ValueError('tubo #%s deveria ter uma boca ligada e uma livre' % tubo['id'])
        ref = ligadas[0]['refs'][0]
        peca_ligada = elementos[ref['dono']]
        boca = next((c for c in peca_ligada['conectores'] if c['id'] == ref['porta']), None)
        if boca is None or math.dist(boca['xyzMm'], ligadas[0]['xyzMm']) > tol:
            raise ValueError('boca do tubo #%s não coincide com a boca da peça ligada' % tubo['id'])
        de, para = sorted([tubo['deMm'], tubo['paraMm']], key=lambda p: math.dist(p, boca['xyzMm']))
        if math.dist(de, boca['xyzMm']) > tol or math.dist(para, livres[0]['xyzMm']) > tol:
            raise ValueError('extremos do tubo #%s não coincidem com os conectores' % tubo['id'])
        saidas.append((delta(base, de), delta(de, para), tubo['comprimentoMm'], tubo['dnMm']))
    return saidas


def comparar_tubos(ref, proprio, base_ref, base_pro, tol):
    try:
        esperados = tubos_de_saida(ref[0], ref[2], base_ref, tol)
        restantes = tubos_de_saida(proprio[0], proprio[2], base_pro, tol)
    except (KeyError, ValueError) as e:
        return ['tubos novos: %s' % e]
    achados = []
    for origem, vetor, comprimento, dn in esperados:
        for i, (o, v, c, d) in enumerate(restantes):
            if (math.dist(origem, o) <= tol and math.dist(vetor, v) <= tol
                    and abs(comprimento - c) <= tol and abs(dn - d) <= 0.01):
                restantes.pop(i)
                break
        else:
            achados.append('faltou tubo na origem relativa %s, vetor %s, comprimento %.2f mm, DN %.2f' %
                           (fmt(origem), fmt(vetor), comprimento, dn))
    for origem, vetor, comprimento, dn in restantes:
        achados.append('tubo inesperado na origem relativa %s, vetor %s, comprimento %.2f mm, DN %.2f' %
                       (fmt(origem), fmt(vetor), comprimento, dn))
    return achados


def conferir_ponta(meta, antes, depois, log, tol=1.0):
    """Confere o caso mesmo quando ainda existe recibo de um só alvo."""
    ex = CASOS_DE_PONTA.get(meta['execucao'])
    if not ex:
        return []
    if (meta['caso'], meta['comando']) != (ex['caso'], ex['comando']):
        return ['caso ou comando diferente do previsto']
    regra = ex['verificarPonta']
    situ = situacao(meta, log)
    tubo = por_papel(antes).get('tubo')
    if not tubo or meta.get('selecaoNoLancamento') != [tubo['id']]:
        return ['pré-seleção não corresponde ao tubo deste caso']
    livres = [c for c in tubo['conectores'] if not c['conectado']]
    if regra == 'recusa':
        erros = []
        if len(livres) != 1 or livres[0]['direcao'][2] < 0.999:
            erros.append('a prumada não começou com uma única boca livre voltada para cima')
        if situ != 'Cancelled' or (meta.get('alvo') == 'proprio' and not re.search(r'recusado: [^\r\n]*ponta vertical', log, re.I)):
            erros.append('recusa não comprovada pelo comando (%s)' % situ)
        if antes['elementos'] != depois['elementos'] or depois.get('ausentes'):
            erros.append('o modelo mudou durante a recusa')
        return erros
    if situ != 'Succeeded':
        return ['cotovelo sem sucesso comprovado (%s)' % situ]
    if regra == 'livre':
        if len(livres) != 1 or livres[0]['direcao'][2] < 0.999:
            return ['a prumada não começou com uma única boca livre voltada para cima']
        alvo = livres[0]
    else:
        if len(livres) != 2:
            return ['o tubo não começou com duas bocas livres']
        alvo = min(livres, key=lambda c: math.dist(c['xyzMm'], tubo[regra]))
        passos = [p for p in (meta.get('passos') or []) if p]
        if len(passos) != 1 or not passos[0].get('achou') or not passos[0].get('clique'):
            return ['clique na ponta não confirmado pela bancada']
        destino = ex['passos'][0]['clique']
        previsto = [a + destino['t'] * (b - a) for a, b in zip(tubo['deMm'], tubo['paraMm'])]
        if (passos[0].get('destino') != destino or not passos[0].get('pontoMm')
                or math.dist(passos[0]['pontoMm'], previsto) > tol):
            return ['destino do clique não comprovado no recibo']
    atual = por_papel(depois).get('tubo')
    if not atual or atual['id'] != tubo['id']:
        return ['tubo original ausente após a execução']
    portas = {c['id']: c for c in atual['conectores']}
    for c in tubo['conectores']:
        d = portas.get(c['id'])
        if c['id'] == alvo['id']:
            if not d or not d['conectado'] or not d['refs']:
                return ['a ponta indicada ficou sem ligação']
        elif (not d or math.dist(c['xyzMm'], d['xyzMm']) > tol
              or ligacoes(tubo)[c['id']] != ligacoes(atual)[c['id']]):
            return ['a outra ponta mudou de posição ou de ligação']
    try:
        saidas = tubos_de_saida(meta, depois, alvo['xyzMm'], tol)
    except (KeyError, ValueError) as e:
        return [str(e)]
    if len(saidas) != 1 or abs(saidas[0][2] - 500) > tol:
        return ['não foi criado um único tubo com 500 mm desde a boca ligada']
    novos = {e['id']: e for e in depois['elementos'] if e['id'] > meta['maiorIdAntes']}
    # Só percorre peças novas a partir da ponta pedida, inclusive luvas inseridas pelo roteamento.
    fila = [r['dono'] for r in portas[alvo['id']]['refs']]
    rede = set()
    while fila:
        id_ = fila.pop()
        if id_ in rede or id_ not in novos:
            continue
        rede.add(id_)
        fila.extend(r['dono'] for c in novos[id_].get('conectores', []) for r in c['refs'])
    if not any(novos[i]['classe'] == 'Pipe' for i in rede) or not any(novos[i].get('parte') == 'Elbow' for i in rede):
        return ['a ponta indicada não leva ao cotovelo e ao tubo novos']
    vetor = saidas[0][1]
    if regra == 'livre':
        if abs(vetor[2]) > tol:
            return ['a saída lateral da prumada não ficou horizontal']
    else:
        dx, dy, _ = alvo['direcao']
        if math.dist(vetor, [-500 * dy, 500 * dx, 0]) > tol:
            return ['o cotovelo não virou para a esquerda da ponta indicada']
    return []


def comparar(dref, dpro, tol=1.0):
    """Linha da tabela e achados: o proprio deve repetir o de referencia no mesmo caso."""
    R, P = recibo(dref), recibo(dpro)
    achados = [nome + ': ' + erro for nome, recib in [('referência', R), ('Hidro', P)]
               for erro in conferir_ponta(*recib, tol=tol)]
    ra, pa, rd, pd = por_papel(R[1]), por_papel(P[1]), por_papel(R[2]), por_papel(P[2])
    aref, apro = ancora(ra), ancora(pa)
    comuns = sorted(set(ra) & set(pa))
    # Estado inicial relativo: so com o mesmo ponto de partida os deslocamentos se comparam.
    if any(max(abs(delta(aref, pontos(ra[x])[k])[i] - delta(apro, pontos(pa[x])[k])[i]) for i in range(3)) > tol
           for x in comuns for k in set(pontos(ra[x])) & set(pontos(pa[x]))):
        achados.append('estado inicial diferente entre as duas sessoes')
    desloc_ok = True
    for x in comuns:
        if (x in rd) != (x in pd):
            desloc_ok = False
            achados.append('%s apagado so no %s' % (x, 'proprio' if x in rd else 'de referencia'))
            continue
        if x not in rd:
            continue
        a1, d1, a2, d2 = pontos(ra[x]), pontos(rd[x]), pontos(pa[x]), pontos(pd[x])
        for k in sorted(set(a1) & set(d1) & set(a2) & set(d2)):
            m1, m2 = delta(a1[k], d1[k]), delta(a2[k], d2[k])
            if max(abs(m1[i] - m2[i]) for i in range(3)) > tol:
                desloc_ok = False
                achados.append('%s %s: referencia moveu %s, proprio moveu %s' % (x, k, fmt(m1), fmt(m2)))
    # Sistema de tubulacao e o elemento sem categoria que nasce com ele nao sao pecas; os sistemas contam a parte.
    novos = [[e for e in m[2]['elementos'] if e['id'] > m[0]['maiorIdAntes']] for m in (R, P)]
    cr, cp = [sorted(peca(e) for e in n if e.get('categoria') and e.get('classe') != 'PipingSystem') for n in novos]
    sr, sp = [len([e for e in n if e.get('classe') == 'PipingSystem']) for n in novos]
    if cr != cp:
        achados.append('pecas criadas: referencia %s, proprio %s' % (cr or 'nenhuma', cp or 'nenhuma'))
    tr, tp = topologia(R[2]), topologia(P[2])
    if tr != tp:
        achados.append('ligacoes so na referencia %s; so no proprio %s' % (sorted(tr - tp) or 'nenhuma', sorted(tp - tr) or 'nenhuma'))
    jr = len([j for j in R[0].get('janelas') or [] if j])
    jp = len([j for j in P[0].get('janelas') or [] if j])
    # Dialogo do Revit: classe padrao do Windows e titulo do produto; o aviso de cada plugin tem titulo proprio.
    nativos = lambda m: len([j for j in m.get('janelas') or [] if j and j.get('classe') == '#32770'
                             and (j.get('titulo') or '').startswith('Autodesk Revit')])
    if nativos(R[0]) != nativos(P[0]):
        achados.append('dialogos do Revit: referencia %d, proprio %d' % (nativos(R[0]), nativos(P[0])))
    # Recibo antigo não tem o campo: então não há o que comparar.
    vistas = [x[0].get('vista') for x in (R, P)]
    if all(vistas) and vistas[0] != vistas[1]:
        achados.append('vistas diferentes: referência %s, Hidro %s' % tuple(vistas))
    # Sem isto, dois alvos que recusam sem mexer em nada contariam como iguais num caso que mede a montagem.
    esperado = EXECUCOES.get(P[0]['execucao'], {}).get('esperado')
    for nome, situ in (('referência', situacao(R[0], R[3])), ('Hidro', situacao(P[0], P[3]))):
        if esperado and situ != esperado:
            achados.append('%s: esperado %s, terminou %s' % (nome, esperado, situ))
    # Clique perdido ou passo que faltou nos dois, sem recusa: ninguém agiu, e nada foi medido.
    if situacao(R[0], R[3]) == situacao(P[0], P[3]) == 'cancelado pela bancada':
        achados.append('a bancada cancelou os dois: nada foi medido')
    ok = lambda b: 'ok' if b else 'DIFERE'
    geometria = '—'
    if P[0]['comando'] in COMANDOS_DE_SAIDA:
        tubos = comparar_tubos(R, P, aref, apro, tol)
        geometria = ok(not tubos)
        achados.extend(tubos)
        if situacao(R[0], R[3]) != situacao(P[0], P[3]):
            achados.append('resultados diferentes ao executar o comando')
        elif situacao(P[0], P[3]) not in ('Succeeded', 'Cancelled'):
            achados.append('a execução não comprovou o resultado esperado')
    sistemas = '' if sr == sp else ' (sistemas: referencia %d, proprio %d)' % (sr, sp)
    linha = '| %s | %s | %s | %s (%d jan.) | %s (%d jan.) | %s | %s%s | %s | %s | **%s** |' % (
        P[0]['execucao'], P[0]['comando'], P[0]['caso'], situacao(R[0], R[3]), jr, situacao(P[0], P[3]), jp,
        ok(desloc_ok), ok(cr == cp), sistemas, ok(tr == tp), geometria, 'diferente' if achados else 'igual')
    return linha, achados


def bloco(d):
    meta, antes, depois, log = recibo(d)
    A = {e['id']: e for e in antes['elementos']}
    D = {e['id']: e for e in depois['elementos']}
    criados = [D[i] for i in sorted(D) if i > meta['maiorIdAntes']]
    apagados = depois.get('ausentes', [])
    alterados = [(A[i], alteracoes(A[i], D[i])) for i in sorted(A) if i in D]
    alterados = [(e, x) for e, x in alterados if x]
    status = situacao(meta, log)
    falhas = conferir_ponta(meta, antes, depois, log)
    alvo = meta.get('alvo') or 'referencia'
    resultado = status + (' · DIFERE' if falhas else '')
    linha = '| %s | %s | %s | %s | %s | %d | %d | %d |' % (meta['execucao'], alvo, meta['comando'], meta['caso'], resultado,
                                                           len(criados), len(apagados), len(alterados))
    b = ['## %s · %s · %s · %s' % (meta['execucao'], alvo, meta['comando'], meta['caso']), '',
         'Caso: %s. Classe: `%s`. Resultado no log: **%s**.' % (meta.get('descricao'), meta.get('classe'), status)]
    if meta['execucao'] in CASOS_DE_PONTA:
        b.append('Verificação da ponta e do modelo: **%s**.' % ('DIFERE — ' + '; '.join(falhas) if falhas else 'ok'))
    # O PowerShell grava lista vazia como [null].
    pre = [x for x in meta.get('preSelecao') or [] if x]
    passos = [p for p in meta.get('passos') or [] if p]
    if pre:
        b.append('Pré-seleção: %s.' % ', '.join(pre))
    if passos:
        b.append('Passos: ' + '; '.join('%s%s%s' % (p.get('espera') or '', ' ok' if p.get('achou') else ' NAO VEIO',
                                                   ' + clique' if p.get('clique') and p.get('achou') else '') for p in passos) + '.')
    for j in [j for j in meta.get('janelas') or [] if j]:
        b.append('Janela: "%s" (%s) %s [%s].' % (j.get('titulo'), j.get('classe'), j.get('textos') or '', j.get('acao') or 'registrada'))
    b.append('')
    if criados:
        b += ['Criados:'] + ['- ' + resumo(e) for e in criados] + ['']
    if apagados:
        b += ['Apagados: ' + ', '.join('#%d' % i for i in apagados), '']
    if alterados:
        b += ['Alterados:'] + ['- ' + resumo(e) + ': ' + '; '.join(x) for e, x in alterados] + ['']
    if not (criados or apagados or alterados):
        b += ['Modelo sem alteração nos elementos do caso.', '']
    linhas, ruido = linhas_log(log)
    b += ['Log (%d linhas de teste de pares omitidas):' % ruido, '', '```'] + linhas[:80]
    if len(linhas) > 80:
        b.append('... (%d linhas a mais)' % (len(linhas) - 80))
    b += ['```', '']
    return linha, '\n'.join(b)


def main():
    pasta, saida = [a for a in sys.argv[1:] if not a.startswith('--')][:2]
    tabela, blocos = [], []
    # Uma execução repetida conta pelo recibo completo mais recente de cada alvo (o nome da pasta termina na data e hora).
    # O meta.json é gravado por último: sem ele, a execução foi interrompida, e a pasta só conta se não houver outra.
    ultimos = {}
    for d in sorted(glob.glob(os.path.join(pasta, 'E*-*')), key=lambda d: (os.path.exists(os.path.join(d, 'meta.json')), d)):
        ultimos[(os.path.basename(d).split('-')[0], alvo_da_pasta(d))] = d
    comparacao = []
    for ex in sorted({k[0] for k in ultimos if k[0] in EXECUCOES}) if '--comparar' in sys.argv else []:
        if (ex, 'referencia') in ultimos and (ex, 'proprio') in ultimos:
            try:
                comparacao.append((ex,) + comparar(ultimos[(ex, 'referencia')], ultimos[(ex, 'proprio')]))
            except (OSError, ValueError, KeyError, StopIteration) as e:
                comparacao.append((ex, '| %s | | | | | | | | | recibo incompleto: %s |' % (ex, e), []))
    for d in [ultimos[k] for k in sorted(ultimos)]:
        try:
            linha, texto = bloco(d)
            tabela.append(linha)
            blocos.append(texto)
        except (OSError, ValueError, KeyError) as e:
            blocos.append('## %s\n\nRecibo incompleto: %s\n' % (os.path.basename(d), e))
    with open(saida, 'w', encoding='utf-8') as f:
        f.write('# Bancada das ferramentas MEP: execuções\n\n')
        if comparacao:
            f.write('## Comparação: Hidro × referência\n\n'
                    '| Execução | Comando | Caso | Referência | Hidro | Deslocamentos | Peças criadas | Ligações | Geometria dos tubos novos | Veredito |\n'
                    '|---|---|---|---|---|---|---|---|---|---|\n' + '\n'.join(c[1] for c in comparacao) + '\n\n')
            f.write(''.join('- %s: %s\n' % (ex, '; '.join(a)) for ex, _, a in comparacao if a) + '\n')
        f.write('| Execução | Alvo | Comando | Caso | Resultado | Criados | Apagados | Alterados |\n|---|---|---|---|---|---|---|---|\n')
        f.write('\n'.join(tabela) + '\n\n' + '\n'.join(blocos))
    print('ok %d recibos, %d comparacoes -> %s' % (len(tabela), len(comparacao), saida))


if __name__ == '__main__':
    main()
