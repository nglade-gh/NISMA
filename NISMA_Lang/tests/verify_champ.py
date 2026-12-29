#!/usr/bin/env python3
"""Vérifie le modèle compilé depuis NetBioDyn_Models/Projects/Champ_formule/champ_formule.ni (nature Champ).

Usage : python3 verify_champ.py <champ_formule.nbd2>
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
        fail("argument attendu : modèle .nbd2 compilé depuis NetBioDyn_Models/Projects/Champ_formule/champ_formule.ni")
    model = json.load(open(sys.argv[1], encoding="utf-8"))["model"]
    systems = model.get("equationSystems", [])
    check(len(systems) == 1, f"1 système attendu, trouvé {len(systems)}")
    system = systems[0]
    check(system["kind"] == "formula", "nature formula")
    check(system["target"] == {"kind": "field", "fields": [0]}, "cible champ Wave")
    check(system["equations"] == [{
        "state": "Wave",
        "rate": "0.5 + 0.5 * sin(0.2 * x + 0.1 * step) - current",
    }], "taux conservé")
    check(system["initial"] == {"Wave": "0.2"}, "condition initiale du champ")
    check(system["method"] == "euler", "méthode euler")
    check(system["dt"] == 1, "dt 1")
    field = model["fields"][0]
    check(field["name"] == "Wave", "champ Wave")
    check("formula" not in field, "le champ n'a plus de formule")
    check(field["speed"] == 0.2 and field["halfLife"] == 10, "diffusion et demi-vie conservées")
    print("champ : nature formula, champ sans formule, diffusion et demi-vie conservées")


if __name__ == "__main__":
    main()
