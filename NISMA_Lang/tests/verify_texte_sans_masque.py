#!/usr/bin/env python3
"""Vérifie Texte_sans_masque.nbd2 : deux champs oscillants, ni masque ni agent placé.

Usage : python3 verify_texte_sans_masque.py <Texte_sans_masque.nbd2>
"""

import json
import sys


def check(condition, message):
    if not condition:
        print("ECHEC :", message)
        sys.exit(1)


def main():
    if len(sys.argv) < 2:
        print("argument attendu : Texte_sans_masque.nbd2")
        return 2
    data = json.load(open(sys.argv[1], encoding="utf-8"))
    model = data["model"]
    sim = data["simulation"]
    check(len(sim["agents"]) == 6200 and all(a == -1 for a in sim["agents"]),
          "grille 200x31 sans aucun agent placé")
    check(model.get("grains", []) == [], "aucun type d'agent déclaré dans le modèle")
    check([f["name"] for f in model["fields"]] == ["Texte", "V"],
          "deux champs seulement (Texte, V), aucun champ masque")
    check(len(model.get("behaviours", [])) == 0, "aucun comportement")
    systems = model["equationSystems"]
    check(len(systems) == 1, "un seul système couplé")
    system = systems[0]
    check(system["kind"] == "field" and system["target"] == {"kind": "field", "fields": [0, 1]},
          "EDP couplée sur Texte et V")
    check(system["dt"] == 0.2 and system["substeps"] == 2, "dt 0.2, 2 sous-pas")
    rates = {e["state"]: e["rate"] for e in system["equations"]}
    check("laplacian(Texte)" in rates["Texte"] and "laplacian(V)" in rates["V"],
          "diffusion des deux champs")
    check("Texte * Texte / (Texte * Texte + 0.0064)" in rates["Texte"],
          "autocatalyse seuillée (fond stable à zéro)")
    check("10 * Texte * Texte * V" in rates["Texte"] and "0.25 * Texte - Texte * Texte * V" in rates["V"],
          "réaction de Brusselator")
    initials = system.get("initial", {})
    check("y==" in initials.get("Texte", "") and "x>=" in initials.get("Texte", ""),
          "texte dans la condition initiale du champ lui-même")
    check(not any(f["name"].lower().startswith("mot") for f in model["fields"]),
          "aucun champ de support/masque")
    print("texte_sans_masque : deux champs auto-entretenus, sans masque ni agent, validés")
    return 0


if __name__ == "__main__":
    sys.exit(main())
