"""Resumo das execucoes da bancada das ferramentas MEP.
Uso: python -I analisar.py <pasta dos recibos> <saida.md> [--comparar]
Para cada execucao (meta.json, antes.json, depois.json, log.txt): criados, apagados, alterados e o log condensado.
Recibos do Hidro ficam em pastas <execucao>-proprio-<data>. Com --comparar, cada execucao com recibo dos dois alvos
ganha a comparacao: deslocamentos dos elementos do caso (tolerancia de 1 mm), pecas criadas por categoria e tipo
de peca, e ligacoes entre os papeis."""
import glob
import json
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
    for k in ('dnMm', 'declividade', 'tipo', 'familia', 'sistemaTipo', 'rotacaoGraus'):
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
    m = re.search(r'CONCLU\S+: \S+ - (\w+)', log) or re.search(r'\bfim .+? (Succeeded|Cancelled|Failed)\b', log)
    return m.group(1) if m else ('cancelado pela bancada' if meta.get('canceladoPelaBancada') else 'sem fim no log')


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
    return {tuple(sorted((rot[e['id']], rot[r['dono']])))
            for e in retrato['elementos'] for c in e.get('conectores', []) for r in c.get('refs', []) if r['dono'] in ids}


def comparar(dref, dpro, tol=1.0):
    """Linha da tabela e achados: o proprio deve repetir o de referencia no mesmo caso."""
    R, P = recibo(dref), recibo(dpro)
    achados = []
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
    cr = sorted(peca(e) for e in R[2]['elementos'] if e['id'] > R[0]['maiorIdAntes'])
    cp = sorted(peca(e) for e in P[2]['elementos'] if e['id'] > P[0]['maiorIdAntes'])
    if cr != cp:
        achados.append('pecas criadas: referencia %s, proprio %s' % (cr or 'nenhuma', cp or 'nenhuma'))
    tr, tp = topologia(R[2]), topologia(P[2])
    if tr != tp:
        achados.append('ligacoes so na referencia %s; so no proprio %s' % (sorted(tr - tp) or 'nenhuma', sorted(tp - tr) or 'nenhuma'))
    jr = len([j for j in R[0].get('janelas') or [] if j])
    jp = len([j for j in P[0].get('janelas') or [] if j])
    igual = desloc_ok and cr == cp and tr == tp
    ok = lambda b: 'ok' if b else 'DIFERE'
    linha = '| %s | %s | %s | %s (%d jan.) | %s (%d jan.) | %s | %s | %s | **%s** |' % (
        P[0]['execucao'], P[0]['comando'], P[0]['caso'], situacao(R[0], R[3]), jr, situacao(P[0], P[3]), jp,
        ok(desloc_ok), ok(cr == cp), ok(tr == tp), 'igual' if igual else 'diferente')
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
    alvo = meta.get('alvo') or 'referencia'
    linha = '| %s | %s | %s | %s | %s | %d | %d | %d |' % (meta['execucao'], alvo, meta['comando'], meta['caso'], status,
                                                           len(criados), len(apagados), len(alterados))
    b = ['## %s · %s · %s · %s' % (meta['execucao'], alvo, meta['comando'], meta['caso']), '',
         'Caso: %s. Classe: `%s`. Resultado no log: **%s**.' % (meta.get('descricao'), meta.get('classe'), status)]
    # O PowerShell grava lista vazia como [null].
    pre = [x for x in meta.get('preSelecao') or [] if x]
    passos = [p for p in meta.get('passos') or [] if p]
    if pre:
        b.append('Pré-seleção: %s.' % ', '.join(pre))
    if passos:
        b.append('Passos: ' + '; '.join('%s%s%s' % (p.get('espera') or '', ' ok' if p.get('achou') else ' NAO VEIO',
                                                   ' + clique' if p.get('clique') else '') for p in passos) + '.')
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
    # Uma execucao repetida conta pelo recibo mais recente de cada alvo (o nome da pasta termina na data e hora).
    ultimos = {}
    for d in sorted(glob.glob(os.path.join(pasta, 'E*-*'))):
        ultimos[(os.path.basename(d).split('-')[0], alvo_da_pasta(d))] = d
    comparacao = []
    for ex in sorted({k[0] for k in ultimos}) if '--comparar' in sys.argv else []:
        if (ex, 'referencia') in ultimos and (ex, 'proprio') in ultimos:
            try:
                comparacao.append((ex,) + comparar(ultimos[(ex, 'referencia')], ultimos[(ex, 'proprio')]))
            except (OSError, ValueError, KeyError, StopIteration) as e:
                comparacao.append((ex, '| %s | | | | | | | | recibo incompleto: %s |' % (ex, e), []))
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
                    '| Execução | Comando | Caso | Referência | Hidro | Deslocamentos | Peças criadas | Ligações | Veredito |\n'
                    '|---|---|---|---|---|---|---|---|---|\n' + '\n'.join(c[1] for c in comparacao) + '\n\n')
            f.write(''.join('- %s: %s\n' % (ex, '; '.join(a)) for ex, _, a in comparacao if a) + '\n')
        f.write('| Execução | Alvo | Comando | Caso | Resultado | Criados | Apagados | Alterados |\n|---|---|---|---|---|---|---|---|\n')
        f.write('\n'.join(tabela) + '\n\n' + '\n'.join(blocos))
    print('ok %d recibos, %d comparacoes -> %s' % (len(tabela), len(comparacao), saida))


if __name__ == '__main__':
    main()
