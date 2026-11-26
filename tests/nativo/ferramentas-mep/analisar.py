"""Resumo das execucoes da bancada das ferramentas MEP.
Uso: python -I analisar.py <pasta dos recibos> <saida.md>
Para cada execucao (meta.json, antes.json, depois.json, log.txt): criados, apagados, alterados e o log condensado."""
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


def bloco(d):
    meta = carregar(os.path.join(d, 'meta.json'))
    antes = carregar(os.path.join(d, 'antes.json'))['retrato']
    depois = carregar(os.path.join(d, 'depois.json'))['retrato']
    with open(os.path.join(d, 'log.txt'), encoding='utf-8') as f:
        log = f.read()
    A = {e['id']: e for e in antes['elementos']}
    D = {e['id']: e for e in depois['elementos']}
    criados = [D[i] for i in sorted(D) if i > meta['maiorIdAntes']]
    apagados = depois.get('ausentes', [])
    alterados = [(A[i], alteracoes(A[i], D[i])) for i in sorted(A) if i in D]
    alterados = [(e, x) for e, x in alterados if x]
    m = re.search(r'CONCLU\S+: \S+ - (\w+)', log)
    status = m.group(1) if m else ('cancelado pela bancada' if meta.get('canceladoPelaBancada') else 'sem fim no log')
    linha = '| %s | %s | %s | %s | %d | %d | %d |' % (meta['execucao'], meta['comando'], meta['caso'], status,
                                                      len(criados), len(apagados), len(alterados))
    b = ['## %s · %s · %s' % (meta['execucao'], meta['comando'], meta['caso']), '',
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
    pasta, saida = sys.argv[1], sys.argv[2]
    tabela, blocos = [], []
    # Uma execucao repetida conta pelo recibo mais recente (o nome da pasta termina na data e hora).
    ultimos = {}
    for d in sorted(glob.glob(os.path.join(pasta, 'E*-*'))):
        ultimos[os.path.basename(d).split('-')[0]] = d
    for d in [ultimos[k] for k in sorted(ultimos)]:
        try:
            linha, texto = bloco(d)
            tabela.append(linha)
            blocos.append(texto)
        except (OSError, ValueError, KeyError) as e:
            blocos.append('## %s\n\nRecibo incompleto: %s\n' % (os.path.basename(d), e))
    with open(saida, 'w', encoding='utf-8') as f:
        f.write('# Bancada das ferramentas MEP: execuções\n\n'
                '| Execução | Comando | Caso | Resultado | Criados | Apagados | Alterados |\n|---|---|---|---|---|---|---|\n')
        f.write('\n'.join(tabela) + '\n\n' + '\n'.join(blocos))
    print('ok %d execucoes -> %s' % (len(tabela), saida))


if __name__ == '__main__':
    main()
