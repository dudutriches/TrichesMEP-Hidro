# Compara, geometria a geometria, as saidas de Comparar.exe de dois Cores.
# Uso: python -I -X utf8 analisar.py <rodada>\base <rodada>\novo [detalhes]
# Le <pasta>\varredura\*.tsv de cada lado; as pastas sao as que o regressao.ps1 grava.
import collections
import glob
import os
import re
import sys

pasta_base, pasta_novo = (os.path.join(p, "varredura") for p in sys.argv[1:3])
base, novo = "base", "novo"
detalhes = int(sys.argv[3]) if len(sys.argv) > 3 else 0
CABE = 9.6  # mm de tubo entre pecas; 9,9 escondia a rota DN 40 de 120 mm (9,65 de tubo)


def ler(arq):
    saida = collections.OrderedDict()
    for n, linha in enumerate(open(arq, encoding="utf-8-sig")):
        linha = linha.rstrip("\r\n")
        if not linha:
            continue
        partes = linha.split("\t")
        ops = []
        for o in (partes[2].split("|") if len(partes) > 2 and partes[2] else []):
            c = o.split(";")
            folga = float(c[3]) if re.match(r"^-?[\d.]+$", c[3]) else None
            ops.append(dict(nome=c[0], curvas=int(c[1]), comp=float(c[2]), folga=folga, onde=c[4], livre=c[5], virada=c[6], bruto=o))
        saida[(n, partes[0])] = ops
    return saida


def melhor(ops):
    boas = [o for o in ops if o["folga"] is None or o["folga"] >= CABE]
    return min(((o["curvas"], round(o["comp"])) for o in boas), default=None)


grupos = collections.OrderedDict()
for arq in sorted(glob.glob(os.path.join(pasta_base, "*.tsv"))):
    nome = os.path.basename(arq)[: -len(".tsv")]
    outro = os.path.join(pasta_novo, nome + ".tsv")
    if not os.path.exists(outro):
        sys.exit("falta " + outro)
    grupos.setdefault(re.sub(r"-s\d+$", "", nome), []).append((arq, outro))
if not grupos:
    sys.exit("nenhum .tsv em " + pasta_base)

for g, pares in grupos.items():
    c = collections.Counter()
    exemplos = collections.defaultdict(list)
    curtas = [collections.Counter(), collections.Counter()]
    for a, b in pares:
        A, B = ler(a), ler(b)
        assert list(A) == list(B), "geometrias diferentes em " + a
        for k in A:
            x, y = A[k], B[k]
            c["geometrias"] += 1
            for i, ops in enumerate((x, y)):
                c["opcoes%d" % i] += len(ops)
                for o in ops:
                    if o["folga"] is not None and o["folga"] < CABE:
                        curtas[i][re.sub(r"=.*", "", o["onde"])] += 1
            mx, my = melhor(x), melhor(y)
            c["com rota %s>%s" % ("S" if x else "N", "S" if y else "N")] += 1
            c["com rota que cabe %s>%s" % ("S" if mx else "N", "S" if my else "N")] += 1
            if [o["bruto"] for o in x] != [o["bruto"] for o in y]:
                c["opcoes mudaram"] += 1
                t = ("perdeu a que cabia" if mx and not my else "ganhou uma que cabe" if my and not mx else
                     "nenhuma cabe" if not mx else "melhor igual" if mx == my else "melhor pior" if my > mx else "melhor melhor")
                c["  " + t] += 1
                exemplos[t].append((k[1], mx, my))
    print("== %s: %s -> %s" % (g, base, novo))
    for k in sorted(c):
        print("   %s = %d" % (k, c[k]))
    print("   opcoes que nao cabem (folga<%.1f mm) base: %s" % (CABE, dict(curtas[0])))
    print("   opcoes que nao cabem (folga<%.1f mm) novo: %s" % (CABE, dict(curtas[1])))
    for t, l in exemplos.items():
        for e in l[:detalhes]:
            print("     [%s] %s | %s -> %s" % ((t,) + e))
