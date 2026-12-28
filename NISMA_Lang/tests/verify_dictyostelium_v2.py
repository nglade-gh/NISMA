#!/usr/bin/env python3
"""Vérifie le modèle Dictyostelium hybride v2 (zoom dx = 0.5).

Usage : python3 verify_dictyostelium_v2.py <Dictyostelium_hybrid_v2.nbd2>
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
    if len(sys.argv) < 2:
        fail("argument attendu : Dictyostelium_hybrid_v2.nbd2")

    data = json.load(open(sys.argv[1], encoding="utf-8"))
    m = data["model"]
    s = data["simulation"]
    check(len(s["agents"]) == 10000, "v2 : grille 100x100")
    check(s["agents"].count(0) == 1500, "v2 : 1500 amibes (densité 0.15 par case fine, 0.6 par unité de référence²)")
    check([f["name"] for f in m["fields"]] == ["cAMP", "devMap"], "v2 : champs cAMP et devMap")
    check(all(f["speed"] == 0 and f["halfLife"] == 0 for f in m["fields"]),
          "v2 : diffusion et demi-vie intégrées coupées au profit de l'EDP")
    check(m["fields"][1].get("opacity") == 0, "v2 : devMap invisible")
    props = {p["name"]: p["default"] for p in m["grains"][0]["properties"]}
    check(props == {"act": "-1.3", "rep": "-0.6"}, f"v2 : propriétés FHN act/rep, trouvé {props}")
    check(len(m["equationSystems"]) == 2, "v2 : deux systèmes (EDP cAMP+devMap + ODE des amibes)")

    field_sys, ode_sys = m["equationSystems"]
    check(field_sys["kind"] == "field" and field_sys["target"] == {"kind": "field", "fields": [0, 1]},
          "v2 : EDP ciblant cAMP et devMap")
    check(field_sys["dt"] == 0.016 and field_sys["substeps"] == 25,
          "v2 : EDP dt 0.016, 25 sous-pas (0.4 par pas, D·dt = 0.192)")
    frates = {e["state"]: e["rate"] for e in field_sys["equations"]}
    frate = frates["cAMP"]
    check("12 * laplacian(cAMP)" in frate, "v2 : diffusion rescaleée D/dx² = 3/0.25 = 12")
    check("agent(x, y)" in frate and 'get("act")' in frate,
          "v2 : sécrétion localisée par l'occupation et l'état actif de l'amibe")
    check("0.8 * cAMP" in frate, "v2 : dégradation membranaire locale rescaleée par 1/dx² = 4")
    check("0.2 + 4.0 * (get(\"act\") > 0 ? 1 : 0)" in frate,
          "v2 : sécrétion localisée rescaleée par 1/dx² = 4")
    check("- 2 * cAMP" in frate, "v2 : dégradation libre inchangée")
    check(frates["devMap"] == "0", "v2 : devMap statique")
    check(field_sys["initial"]["cAMP"] == "0", "v2 : condition initiale cAMP")
    init_dev = field_sys["initial"]["devMap"]
    check("max(0" in init_dev and "rand(" in init_dev,
          "v2 : carte développementale initiale avec deux bosses et bruit")
    check("30.4" in init_dev and "68.8" in init_dev,
          "v2 : centres de devMap ramenés dans la fenêtre zoomée")
    check("368.64" in init_dev and "309.76" in init_dev,
          "v2 : rayons de devMap ramenés dans la fenêtre zoomée (19.2 et 17.6 cases)")

    check(ode_sys["kind"] == "ode", "v2 : second système de nature ODE")
    check(ode_sys["target"] == {"kind": "agent", "grain": 0, "properties": ["act", "rep"]},
          "v2 : ODE ciblant act et rep de l'amibe")
    check(ode_sys["dt"] == 0.05 and ode_sys["substeps"] == 8,
          "v2 : ODE dt 0.05, 8 sous-pas (0.4 par pas)")
    orates = {e["state"]: e["rate"] for e in ode_sys["equations"]}
    check("field(0)" in orates["act"] and "ln(1 + field(0) / 0.02)" in orates["act"],
          "v2 : entrée logarithmique du cAMP extracellulaire I(S)")
    check("field(1)" in orates["act"] and "1 + 4 * (field(1) - 0.5)" in orates["act"],
          "v2 : gain d'excitabilité modulé par devMap")
    check("rand" not in orates["act"], "v2 : pas de bruit dans FHN (hétérogénéité portée par devMap)")
    check("act - 0.5 * rep + 1" in orates["rep"], "v2 : répresseur couplé à l'activateur")

    behaviours = m["behaviours"]
    check(len(behaviours) == 4, "v2 : quatre règles de chimiotaxie")
    check(all(b.get("probability") == 0.08 for b in behaviours),
          "v2 : probabilité 0.08 (p/dx pour conserver la vitesse physique)")
    check(all(b["mainReactiveId"] == 0 and b["mainProductId"] == 0 for b in behaviours),
          "v2 : l'amibe se transforme en elle-même")
    actions = sorted(b.get("actions", "") for b in behaviours)
    check(actions == sorted([
        "Move(0, 0, 0, 1, 0)", "Move(0, 0, 0, -1, 0)",
        "Move(0, 0, 0, 0, 1)", "Move(0, 0, 0, 0, -1)",
    ]), f"v2 : déplacements cardinaux, trouvé {actions}")
    formulas = [b.get("formula", "") for b in behaviours]
    check(all('get("rep")<=0' in f for f in formulas), "v2 : mouvement sur le front montant (rep <= 0)")
    check(any("field(0, 1, 0)>field(0)" in f for f in formulas), "v2 : compare cAMP à droite au centre")
    check(any("field(0, -1, 0)>field(0)" in f for f in formulas), "v2 : compare cAMP à gauche au centre")
    check(any("field(0, 0, -1)>field(0)" in f for f in formulas), "v2 : compare cAMP en haut au centre")
    check(any("field(0, 0, 1)>field(0)" in f for f in formulas), "v2 : compare cAMP en bas au centre")

    print("dictyostelium v2 : zoom dx=0.5, grille 100x100, 1500 amibes validé")


if __name__ == "__main__":
    main()
