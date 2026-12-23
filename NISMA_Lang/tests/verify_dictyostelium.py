#!/usr/bin/env python3
"""Vérifie les deux modèles Dictyostelium compilés depuis scripts/dictyostelium_*.ni.

Usage : python3 verify_dictyostelium.py <Dictyostelium_hybrid.nbd2> <Dictyostelium_pde.nbd2>
"""

import json
import sys


def fail(message):
    print("ECHEC :", message)
    sys.exit(1)


def check(condition, message):
    if not condition:
        fail(message)


def main():
    if len(sys.argv) < 3:
        fail("arguments attendus : Dictyostelium_hybrid.nbd2 et Dictyostelium_pde.nbd2")

    hybrid = json.load(open(sys.argv[1], encoding="utf-8"))
    hm = hybrid["model"]
    hs = hybrid["simulation"]
    check(len(hs["agents"]) == 10000, "hybride : grille 100x100")
    check(hs["agents"].count(0) == 3000, "hybride : 3000 amibes")
    check([f["name"] for f in hm["fields"]] == ["cAMP", "Refr", "Pace"], "hybride : trois champs")
    check(all(f["speed"] == 0 and f["halfLife"] == 0 for f in hm["fields"]),
          "hybride : diffusion intégrée coupée au profit de l'EDP")
    hs_sys = hm["equationSystems"][0]
    check(hs_sys["kind"] == "field", "hybride : nature EDP")
    check(hs_sys["target"] == {"kind": "field", "fields": [0, 1, 2]}, "hybride : cible cAMP, Refr, Pace")
    check(hs_sys["dt"] == 0.025 and hs_sys["substeps"] == 2, "hybride : dt 0.025, 2 sous-pas")
    rates = {e["state"]: e["rate"] for e in hs_sys["equations"]}
    check("laplacian(cAMP)" in rates["cAMP"], "hybride : diffusion de cAMP")
    check("agent(x, y)" in rates["cAMP"] and "agent(x, y)" in rates["Refr"],
          "hybride : la densité locale est l'occupation des amibes")
    check(rates["Pace"] == "0", "hybride : champ pacemaker constant")
    check(hs_sys["initial"]["cAMP"] == "0" and hs_sys["initial"]["Refr"] == "0.125",
          "hybride : conditions initiales cAMP et réfractoriness")
    check("< 9" in hs_sys["initial"]["Pace"], "hybride : deux disques pacemakers")

    behaviours = hm["behaviours"]
    check(len(behaviours) == 4, "hybride : quatre règles de chimiotaxie")
    check(all(b.get("probability") == 0.2 for b in behaviours), "hybride : probabilité 0.2")
    check(all(b["mainReactiveId"] == 0 and b["mainProductId"] == 0 for b in behaviours),
          "hybride : l'amibe se transforme en elle-même")
    actions = sorted(b.get("actions", "") for b in behaviours)
    check(actions == sorted([
        "Move(0, 0, 0, 1, 0)", "Move(0, 0, 0, -1, 0)",
        "Move(0, 0, 0, 0, 1)", "Move(0, 0, 0, 0, -1)",
    ]), f"hybride : déplacements cardinaux, trouvé {actions}")
    formulas = [b.get("formula", "") for b in behaviours]
    check(any("field(0, 1, 0)>field(0)" in f for f in formulas), "hybride : compare cAMP à droite au centre")
    check(any("field(0, -1, 0)>field(0)" in f for f in formulas), "hybride : compare cAMP à gauche au centre")
    check(any("field(0, 0, -1)>field(0)" in f for f in formulas), "hybride : compare cAMP en haut au centre")
    check(any("field(0, 0, 1)>field(0)" in f for f in formulas), "hybride : compare cAMP en bas au centre")
    check(all("field(0" in f for f in formulas), "hybride : formules compilées en field(id, dx, dy)")

    pde = json.load(open(sys.argv[2], encoding="utf-8"))
    pm = pde["model"]
    ps = pde["simulation"]
    check(len(ps["agents"]) == 10000 and all(a == -1 for a in ps["agents"]),
          "EDP : aucun agent placé")
    check([f["name"] for f in pm["fields"]] == ["cAMP", "Refr", "n", "Pace"],
          "EDP : quatre champs")
    sys_pde = pm["equationSystems"][0]
    check(sys_pde["kind"] == "field" and sys_pde["target"] == {"kind": "field", "fields": [0, 1, 2, 3]},
          "EDP : cible les quatre champs")
    prates = {e["state"]: e["rate"] for e in sys_pde["equations"]}
    check("chemotaxis(n, cAMP, 0.625, 2.8)" in prates["n"],
          "EDP : terme de chimiotactisme avec l'opérateur chemotaxis")
    check(sys_pde["initial"]["n"] == "0.3", "EDP : densité initiale 0.3")
    check(len(pm.get("behaviours", [])) == 0, "EDP : aucun comportement")
    print("dictyostelium : hybride (EDP + 3000 amibes) et référence EDP continue validés")


if __name__ == "__main__":
    main()
