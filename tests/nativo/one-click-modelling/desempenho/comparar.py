"""Compara recibos do mesmo ensaio nativo, inclusive de rodadas A/B intercaladas."""

import argparse
import json
from pathlib import Path
from statistics import median


def carregar(caminhos):
    recibos = [json.loads(p.read_text(encoding="utf-8-sig")) for p in caminhos]
    if any(r.get("erro") or not r["restaurado"] for r in recibos):
        raise ValueError("O Revit informou falha no ensaio ou na restauração.")
    grupos = {(r["Title"], r["vista"], r["mvid"]) for r in recibos}
    if len(grupos) != 1:
        raise ValueError("Cada grupo precisa usar o mesmo documento, vista e binário.")
    amostras = [a for r in recibos for a in r["amostras"]]
    opcoes = {}
    for a in amostras:
        dados = {k: a[k] for k in ("assinatura", "geometria", "conexoes", "familias", "destinos")}
        if opcoes.setdefault(a["indice"], dados) != dados:
            raise ValueError(f"A montagem ou a representação da opção {a['indice']} variou dentro do mesmo grupo.")
    documento, vista, mvid = grupos.pop()
    return documento, vista, mvid, opcoes, amostras


def tempos(amostras, etapa):
    valores = [a["ms"] for a in amostras if a["etapa"] == etapa]
    if not valores:
        raise ValueError(f"Sem amostras de {etapa}.")
    return {"n": len(valores), "medianaMs": median(valores), "minMs": min(valores), "maxMs": max(valores)}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--antes", nargs="+", required=True, type=Path)
    p.add_argument("--depois", nargs="+", required=True, type=Path)
    p.add_argument("--saida", type=Path)
    args = p.parse_args()
    doc, vista, mvid_a, opcoes_a, antes = carregar(args.antes)
    doc_b, vista_b, mvid_b, opcoes_b, depois = carregar(args.depois)
    if (doc, vista) != (doc_b, vista_b):
        raise ValueError("Os grupos foram medidos em documentos ou vistas diferentes.")
    mesmas = opcoes_a == opcoes_b
    etapas = {}
    for etapa in ("abertura", "primeira troca", "revisita"):
        a, b = tempos(antes, etapa), tempos(depois, etapa)
        etapas[etapa] = {"antes": a, "depois": b, "reducaoPercentual": round(100 * (1 - b["medianaMs"] / a["medianaMs"]), 2)}
    for lado, amostras in (("antes", antes), ("depois", depois)):
        if all("reaproveitou" in a for a in amostras):
            for modo, rotulo in ((False, "sem reaproveitamento"), (True, "reabertura com os mesmos aparelhos")):
                selecao = [a for a in amostras if a["etapa"] == "abertura" and a["reaproveitou"] == modo]
                if selecao:
                    etapas.setdefault(rotulo, {})[lado] = tempos(selecao, "abertura")
    resultado = {"documento": doc, "vista": vista, "revisaoAntes": mvid_a, "revisaoDepois": mvid_b,
                 "opcoesIguais": mesmas, "opcoesAntes": opcoes_a, "opcoesDepois": opcoes_b, "etapas": etapas}
    saida = json.dumps(resultado, ensure_ascii=False, indent=2)
    print(saida)
    if args.saida:
        args.saida.write_text(saida + "\n", encoding="utf-8")
    return 0 if mesmas else 1


if __name__ == "__main__":
    raise SystemExit(main())
