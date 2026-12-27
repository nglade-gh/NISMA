#!/usr/bin/env python3
"""Vérifie Texte_amorce.nbd2 : forçage du support sur les 40 premiers pas puis relâche.

Usage : python3 verify_texte_amorce.py <Texte_amorce.nbd2>
"""

import json
import sys


def check(condition, message):
    if not condition:
        print("ECHEC :", message)
        sys.exit(1)


def main():
    if len(sys.argv) < 2:
        print("argument attendu : Texte_amorce.nbd2")
        return 2
    data = json.load(open(sys.argv[1], encoding="utf-8"))
    model = data["model"]
    sim = data["simulation"]
    check(model.get("grains", []) == [], "aucun type d'agent déclaré")
    check(len(sim["agents"]) == 6200 and all(a == -1 for a in sim["agents"]),
          "grille 200x31 sans agent placé")
    check([f["name"] for f in model["fields"]] == ["Texte", "Mot", "V", "Amorce"],
          "champs Texte, Mot, V, Amorce")
    systems = model["equationSystems"]
    check(len(systems) == 2, "deux systèmes (support + Brusselator)")
    support, brusselator = systems
    check(support["target"] == {"kind": "field", "fields": [1, 3]},
          "support Mot et pochoir Amorce")
    check(support["initial"].get("Mot") == "0.5", "Mot démarre uniforme à 0.5")
    check("y==" in support["initial"].get("Amorce", ""), "pochoir initial")
    rates = {e["state"]: e["rate"] for e in support["equations"]}
    check("step < 40" in rates["Mot"] and "8 * (Amorce - Mot)" in rates["Mot"],
          "forçage limité aux 40 premiers pas")
    check("laplacian(Mot)" in rates["Mot"] and "Mot * (1 - Mot) * (Mot - 0.42)" in rates["Mot"],
          "support bistable après relâche")
    check("step < 40" in rates["Amorce"] and "-2 * Amorce" in rates["Amorce"],
          "le pochoir est vidé à partir du pas 40")
    check(brusselator["target"] == {"kind": "field", "fields": [0, 2]},
          "Brusselator sur Texte et V")
    check(brusselator["initial"].get("Texte", "").startswith("((") and "y==" in brusselator["initial"]["Texte"],
          "activité initialisée dans le texte")
    br = {e["state"]: e["rate"] for e in brusselator["equations"]}
    check("Mot * (" in br["Texte"] and "(1 - Mot) * 3 * Texte" in br["Texte"],
          "Brusselator confiné par le support")
    print("texte_amorce : forçage initial puis support bistable et Brusselator validés")
    return 0


if __name__ == "__main__":
    sys.exit(main())
