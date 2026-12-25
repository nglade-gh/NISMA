#!/usr/bin/env python3
"""Vérifie Texte_vivant_auto.nbd2 : support bistable + Brusselator confiné.

Usage : python3 verify_texte_vivant_auto.py <Texte_vivant_auto.nbd2>
"""

import json
import sys


def check(condition, message):
    if not condition:
        print("ECHEC :", message)
        sys.exit(1)


def main():
    if len(sys.argv) < 2:
        print("argument attendu : Texte_vivant_auto.nbd2")
        return 2
    data = json.load(open(sys.argv[1], encoding="utf-8"))
    model = data["model"]
    check(len(data["simulation"]["agents"]) == 6200, "grille 200x31")
    check([f["name"] for f in model["fields"]] == ["Texte", "Mot", "V"],
          "champs Texte, Mot, V")
    systems = model["equationSystems"]
    check(len(systems) == 2, "deux systèmes (support + Brusselator)")
    support, brusselator = systems
    check(support["target"] == {"kind": "field", "fields": [1]} and support["dt"] == 0.2,
          "support bistable sur Mot")
    srate = support["equations"][0]["rate"]
    check(support["equations"][0]["state"] == "Mot"
          and "laplacian(Mot)" in srate and "Mot * (1 - Mot) * (Mot - 0.42)" in srate,
          "réaction-diffusion bistable du support (pas un masque figé)")
    check(srate != "0", "le support n'est pas statique")
    check("Mot" in support.get("initial", {}) and "y==" in support["initial"]["Mot"],
          "condition initiale du support")
    check(brusselator["target"] == {"kind": "field", "fields": [0, 2]},
          "Brusselator sur Texte et V")
    check(brusselator["dt"] == 0.2 and brusselator["substeps"] == 2,
          "Brusselator dt 0.2, 2 sous-pas")
    rates = {e["state"]: e["rate"] for e in brusselator["equations"]}
    check("10 * Texte * Texte * V" in rates["Texte"]
          and "0.25 * Texte - Texte * Texte * V" in rates["V"],
          "réaction de Brusselator")
    check("(1 - Mot) * 3 * Texte" in rates["Texte"], "puits hors support")
    print("texte_vivant_auto : support bistable auto-entretenu et Brusselator validés")
    return 0


if __name__ == "__main__":
    sys.exit(main())
