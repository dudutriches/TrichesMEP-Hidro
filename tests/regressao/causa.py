# Explica as diferencas do analisar.py entre dois Cores com a saida do Causa.exe (<pasta>\causa\*.tsv).
# Uso: python -I -X utf8 causa.py <rodada>\base <rodada>\novo <pasta de saida>
# Grava explicacao.tsv na pasta de saida. O regressao.ps1 -Causa roda o Causa.exe e chama este script.
# 1) Confere que os 7 campos do Causa batem com o TSV do Comparar (<pasta>\varredura) nos dois Cores.
# 2) Classifica cada geometria como o analisar.py e, nas opcoes da base que sumiram do novo, aponta a regra do #30 ou do #31.
# 3) Conta, em cada Core, as opcoes fora das regras novas (quebra em linha, chegada reta, te ate a juncao, pendencia).
import collections
import glob
import os
import re
import sys

pastas = {"base": sys.argv[1], "novo": sys.argv[2]}
saida = sys.argv[3]
base, novo = "base", "novo"
CABE = 9.6  # o mesmo do analisar.py
# shortcut: copia de TracadoRamal.LimiteDeAlinhamentoGraus (#31), acertar aqui quando o Core mudar o valor
LIMITE = 0.81
# shortcut: copia de PlanejadorSanitario.MinimoDoTeAteJuncao (#30), acertar aqui quando o Core mudar a tabela
TE_MIN = {40: 184, 50: 130, 75: 153}


def ler(arq, causa):
    saida = []
    for linha in open(arq, encoding="utf-8-sig"):
        linha = linha.rstrip("\r\n")
        if not linha:
            continue
        partes = linha.split("\t")
        ops = []
        for o in (partes[2].split("|") if len(partes) > 2 and partes[2] else []):
            c = o.split(";")
            if not causa:
                ops.append(o)
                continue
            assert len(c) == 15, (arq, o)
            folga = float(c[3]) if re.match(r"^-?[\d.]+$", c[3]) else None
            ops.append(dict(comparar=";".join(c[:7]), curvas=int(c[1]), comp=float(c[2]), folga=folga, onde=c[4],
                            sig=c[7], quebra=float(c[8]), quebraOnde=c[9], bocaAng=float(c[10]), bocaDecl=float(c[11]),
                            te=float(c[12]), npend=int(c[13]), pend=c[14]))
        saida.append((partes[0], partes[1], ops))
    return saida


def cabe(o):
    return o["folga"] is None or o["folga"] >= CABE


def melhor(ops):
    return min(((o["curvas"], round(o["comp"])) for o in ops if cabe(o)), default=None)


def fora(o, dn):
    """Regras do #30 e do #31 que a opcao descumpre."""
    r = []
    if o["npend"] > 0:
        r.append("pendencia: " + re.sub(r"\d+", "N", o["pend"])[:60])
    if o["quebra"] > LIMITE:
        r.append("quebra>0,81 " + o["quebraOnde"])
    if 0 <= o["bocaAng"] < 3 and o["bocaDecl"] > LIMITE:
        r.append("chegada reta>0,81")
    if 0 <= o["te"] < TE_MIN[dn] - 1e-6:
        r.append("te<minimo")
    return r


def tipo(r):
    """Agrupa a regra pelo PR: #31 (quebra, chegada, pendencia) ou #30 (te)."""
    return "#30" if r == "te<minimo" else "#31"


grupos = collections.OrderedDict()
for arq in sorted(glob.glob(os.path.join(pastas[base], "causa", "*.tsv"))):
    nome = os.path.basename(arq)[: -len(".tsv")]
    grupos.setdefault(re.sub(r"-s\d+$", "", nome), []).append(nome)
if not grupos:
    sys.exit("nenhum .tsv em " + os.path.join(pastas[base], "causa"))

total = collections.Counter()
explicacoes = collections.Counter()
sem_causa = []
residuos = {base: collections.Counter(), novo: collections.Counter()}
piora = collections.defaultdict(list)
linhas = []
for g, nomes in grupos.items():
    dn = int(re.match(r"dn(\d+)", g).group(1)) if g.startswith("dn") else 50
    c = collections.Counter()
    for nome in nomes:
        A = ler(os.path.join(pastas[base], "causa", nome + ".tsv"), True)
        B = ler(os.path.join(pastas[novo], "causa", nome + ".tsv"), True)
        for core, causa in ((base, A), (novo, B)):
            comp = ler(os.path.join(pastas[core], "varredura", nome + ".tsv"), False)
            assert [(i, s) for i, s, _ in comp] == [(i, s) for i, s, _ in causa], "geometrias diferentes em " + nome
            for (_, _, x), (_, _, y) in zip(comp, causa):
                assert x == [o["comparar"] for o in y], ("Causa difere do Comparar", nome, core, x)
            for _, _, ops in causa:
                for o in ops:
                    residuos[core]["opcoes"] += 1
                    for r in fora(o, dn):
                        residuos[core][re.sub(r" .*", "", r) if not r.startswith("pendencia") else "pendencia"] += 1
        assert [i for i, _, _ in A] == [i for i, _, _ in B]
        for (gid, _, x), (_, _, y) in zip(A, B):
            c["geometrias"] += 1
            if [o["comparar"] for o in x] == [o["comparar"] for o in y]:
                continue
            mx, my = melhor(x), melhor(y)
            t = ("perdeu a que cabia" if mx and not my else "ganhou uma que cabe" if my and not mx else
                 "nenhuma cabe" if not mx else "melhor igual" if mx == my else "melhor pior" if my > mx else "melhor melhor")
            c[t] += 1
            if t in ("melhor pior", "melhor melhor"):
                piora[(t, my[0] - mx[0])].append(my[1] - mx[1])
            # Duas opcoes podem ter o mesmo esgoto com nomes diferentes (caixa em linha e bolsas aproximadas): casa por lista.
            sy = collections.defaultdict(list)
            for o in y:
                sy[o["sig"]].append(o)
            sx = {o["sig"] for o in x}
            # Opcoes da base que sairam (a assinatura do esgoto nao existe no novo) e o que cada uma descumpre.
            sairam = [o for o in x if o["sig"] not in sy]
            mudaram = [o for o in x if o["sig"] in sy and o["comparar"] not in [n["comparar"] for n in sy[o["sig"]]]]
            entraram = [o for o in y if o["sig"] not in sx]
            # As que importam para a categoria: a melhor da base (pior, perdeu) ou todas que sairam (as demais).
            if t in ("perdeu a que cabia", "melhor pior"):
                alvo = [o for o in x if cabe(o) and (o["curvas"], round(o["comp"])) == mx]
            else:
                alvo = sairam + mudaram
            motivos = set()
            inexplicadas = 0
            for o in alvo:
                if o["sig"] in sy and o["comparar"] in [n["comparar"] for n in sy[o["sig"]]]:
                    motivos.add("a melhor da base continua")
                    inexplicadas += 1
                elif o["sig"] in sy:
                    n = sy[o["sig"]][0]
                    motivos.add("mesma rota, medida mudou (%d>%d curvas)" % (o["curvas"], n["curvas"]))
                    inexplicadas += 1
                else:
                    r = fora(o, dn)
                    motivos.update(tipo(m) + " " + m for m in r)
                    if not r:
                        # Sem regra violada: a opcao saiu porque outra entrou no lugar? Mostra o que entrou.
                        inexplicadas += 1
            if t in ("ganhou uma que cabe", "melhor melhor", "nenhuma cabe", "melhor igual") and not alvo:
                motivos.add("so entraram opcoes")
            chave = " + ".join(sorted({re.sub(r" (quebra|chegada|te|pendencia).*", "", m) for m in motivos})) or "nenhum"
            explicacoes[(t, chave if not inexplicadas else "INEXPLICADA")] += 1
            if inexplicadas:
                sem_causa.append((g, gid, t, mx, my, sorted(motivos), [o["comparar"] + " | " + o["sig"] for o in alvo],
                                  [o["comparar"] + " | " + o["sig"] for o in entraram]))
            linhas.append("\t".join([g, gid, t, str(mx), str(my), "; ".join(sorted(motivos)),
                                     str(len(sairam)), str(len(entraram)), str(len(mudaram))]))
    print("== %s: %s" % (g, ", ".join("%s=%d" % kv for kv in c.items())))
    total.update(c)

print("\n== total: %s" % ", ".join("%s=%d" % kv for kv in total.items()))
print("\n== geometrias por categoria e PR que explica (a melhor da base em 'perdeu' e 'pior'; as que sairam nas demais):")
for (t, chave), n in sorted(explicacoes.items()):
    print("   %-20s %-12s %d" % (t, chave, n))
print("\n== melhor opcao que cabe, novo menos base: curvas a mais (geometrias; mediana, menor e maior diferenca de comprimento em mm):")
for (t, dc), l in sorted(piora.items()):
    l = sorted(l)
    print("   %-14s %+d curvas: %d (mediana %+d, de %+d a %+d)" % (t, dc, len(l), l[len(l) // 2], l[0], l[-1]))
print("\n== opcoes fora das regras novas, por Core (quebra em linha, chegada reta, te ate a juncao, pendencia):")
for core in (base, novo):
    print("   %s: %s" % (core, dict(residuos[core])))
detalhe = collections.Counter()
for l in linhas:
    for m in l.split("\t")[5].split("; "):
        if m:
            detalhe[(l.split("\t")[2], m)] += 1
print("\n== motivos (uma geometria conta em cada motivo que tem):")
for (t, m), n in sorted(detalhe.items()):
    print("   %-20s %-60s %d" % (t, m, n))
print("\n== inexplicadas: %d" % len(sem_causa))
for e in sem_causa[:12]:
    print("   [%s] %s | %s: %s -> %s | %s" % (e[0], e[1], e[2], e[3], e[4], e[5]))
    for o in e[6][:3]:
        print("        base: " + o)
    for o in e[7][:3]:
        print("        novo: " + o)
with open(os.path.join(saida, "explicacao.tsv"), "w", encoding="utf-8", newline="\n") as f:
    f.write("grupo\tgeometria\tcategoria\tmelhor base\tmelhor novo\tmotivos\tsairam\tentraram\tmudaram\n")
    f.write("\n".join(linhas) + "\n")
