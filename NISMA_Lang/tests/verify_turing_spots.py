#!/usr/bin/env python3
"""Vérifie le modèle NISMA Turing (spots stationnaires) compilé en .nbd2.

Usage : python3 verify_turing_spots.py <Turing_spots.nbd2>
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
        fail("argument attendu : <Turing_spots.nbd2>")
    data = json.load(open(sys.argv[1], encoding="utf-8"))
    model = data["model"]
    simulation = data["simulation"]

    check(simulation["width"] == 100 and simulation["height"] == 100,
          "grille 100×100 attendue")
    check(simulation["settings"].get("size") == 100, "taille 100 attendue")

    fields = model.get("fields", [])
    check([f["name"] for f in fields] == ["U", "V"], "deux champs U et V attendus")
    for field in fields:
        check(field.get("speed") in (0, 0.0) and field.get("halfLife") in (0, 0.0),
              "diffusion et demi-vie intégrées nulles")

    systems = model.get("equationSystems", [])
    check(len(systems) == 1, "un seul système d'équations attendu")
    system = systems[0]
    check(system["kind"] == "field", "système de type field attendu")
    check(system["target"] == {"kind": "field", "fields": [0, 1]},
          "cible des deux champs U et V attendue")
    check(system["method"] == "euler", "méthode euler attendue")
    check(abs(system["dt"] - 0.02) < 1e-12, "dt 0.02 attendu")
    check(set(system["initial"]) == {"U", "V"}, "conditions initiales de U et V")
    rates = {eq["state"]: eq["rate"] for eq in system["equations"]}
    check(set(rates) == {"U", "V"}, "une équation par champ attendue")
    check(rates["U"].startswith("Du * laplacian(U)") and "+ 0.02 - U + 25 * U * U * V" in rates["U"],
          "réaction-diffusion de Schnakenberg pour U avec Du global")
    check(rates["V"].startswith("Dv * laplacian(V)") and "+ 0.18 - 25 * U * U * V" in rates["V"],
          "réaction-diffusion de Schnakenberg pour V avec Dv global")
    variables = {v["name"]: v["value"] for v in model.get("variables", [])}
    check(variables.get("Du") == "0.5" and variables.get("Dv") == "10",
          "variables globales Du=0.5 et Dv=10 attendues")
    print("turing_spots : système de réaction-diffusion 100×100 vérifié")


if __name__ == "__main__":
    main()
