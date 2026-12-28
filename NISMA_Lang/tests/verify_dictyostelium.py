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
    check(len(hs["agents"]) == 6400, "hybride : grille 80x80")
    check(hs["agents"].count(0) == 3840, "hybride : 3840 amibes (densite 0.6)")
    check([f["name"] for f in hm["fields"]] == ["cAMP", "devMap"], "hybride : champs cAMP et devMap")
    check(all(f["speed"] == 0 and f["halfLife"] == 0 for f in hm["fields"]),
          "hybride : diffusion et demi-vie intégrées coupées au profit de l'EDP")
    check(hm["fields"][1].get("opacity") == 0, "hybride : devMap invisible")
    props = {p["name"]: p["default"] for p in hm["grains"][0]["properties"]}
    check(props == {"act": "-1.3", "rep": "-0.6"}, f"hybride : propriétés FHN act/rep, trouvé {props}")
    check(len(hm["equationSystems"]) == 2, "hybride : deux systèmes (EDP cAMP+devMap + ODE des amibes)")

    field_sys, ode_sys = hm["equationSystems"]
    check(field_sys["kind"] == "field" and field_sys["target"] == {"kind": "field", "fields": [0, 1]},
          "hybride : EDP ciblant cAMP et devMap")
    check(field_sys["dt"] == 0.05 and field_sys["substeps"] == 8, "hybride : EDP dt 0.05, 8 sous-pas")
    frates = {e["state"]: e["rate"] for e in field_sys["equations"]}
    frate = frates["cAMP"]
    check("laplacian(cAMP)" in frate, "hybride : diffusion de cAMP")
    check("agent(x, y)" in frate and 'get("act")' in frate,
          "hybride : sécrétion localisée par l'occupation et l'état actif de l'amibe")
    check("0.2 * cAMP" in frate, "hybride : dégradation membranaire locale")
    check(frates["devMap"] == "0", "hybride : devMap statique")
    check(field_sys["initial"]["cAMP"] == "0", "hybride : condition initiale cAMP")
    init_dev = field_sys["initial"]["devMap"]
    check("max(0" in init_dev and "rand(" in init_dev,
          "hybride : carte développementale initiale avec deux bosses et bruit")
    check("27.2" in init_dev and "46.4" in init_dev, "hybride : amas avancé et îlot moins excitable")

    check(ode_sys["kind"] == "ode", "hybride : second système de nature ODE")
    check(ode_sys["target"] == {"kind": "agent", "grain": 0, "properties": ["act", "rep"]},
          "hybride : ODE ciblant act et rep de l'amibe")
    check(ode_sys["dt"] == 0.05 and ode_sys["substeps"] == 8, "hybride : ODE dt 0.05, 8 sous-pas")
    orates = {e["state"]: e["rate"] for e in ode_sys["equations"]}
    check("field(0)" in orates["act"] and "ln(1 + field(0) / 0.02)" in orates["act"],
          "hybride : entrée logarithmique du cAMP extracellulaire I(S)")
    check("field(1)" in orates["act"] and "1 + 4 * (field(1) - 0.5)" in orates["act"],
          "hybride : gain d'excitabilité modulé par devMap")
    check("rand" not in orates["act"], "hybride : pas de bruit dans FHN (hétérogénéité portée par devMap)")
    check("act - 0.5 * rep + 1" in orates["rep"], "hybride : répresseur couplé à l'activateur")

    behaviours = hm["behaviours"]
    check(len(behaviours) == 4, "hybride : quatre règles de chimiotaxie")
    check(all(b.get("probability") == 0.04 for b in behaviours), "hybride : probabilité 0.04")
    check(all(b["mainReactiveId"] == 0 and b["mainProductId"] == 0 for b in behaviours),
          "hybride : l'amibe se transforme en elle-même")
    actions = sorted(b.get("actions", "") for b in behaviours)
    check(actions == sorted([
        "Move(0, 0, 0, 1, 0)", "Move(0, 0, 0, -1, 0)",
        "Move(0, 0, 0, 0, 1)", "Move(0, 0, 0, 0, -1)",
    ]), f"hybride : déplacements cardinaux, trouvé {actions}")
    formulas = [b.get("formula", "") for b in behaviours]
    check(all('get("rep")<=0' in f for f in formulas), "hybride : mouvement sur le front montant (rep <= 0)")
    check(any("field(0, 1, 0)>field(0)" in f for f in formulas), "hybride : compare cAMP à droite au centre")
    check(any("field(0, -1, 0)>field(0)" in f for f in formulas), "hybride : compare cAMP à gauche au centre")
    check(any("field(0, 0, -1)>field(0)" in f for f in formulas), "hybride : compare cAMP en haut au centre")
    check(any("field(0, 0, 1)>field(0)" in f for f in formulas), "hybride : compare cAMP en bas au centre")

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
    print("dictyostelium : hybride (centres pulsatiles FHN + devMap + spirales) et référence EDP continue validés")


if __name__ == "__main__":
    main()
