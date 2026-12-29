#!/usr/bin/env python3
"""Vérifie le modèle compilé depuis NetBioDyn_Models/Projects/Labels/labels.ni.

Labels @nom : @init (champ Signal + mesure Proies), @simu (géométrie Zone, export Suivi,
modificateurs, comportements croissance et predation) et son sous-label @special
(comportement predation). Les actions se développent en Set(B|M|F|S|G|X, id, ON|OFF) :
- M0 (activate @simu) : tous les membres, y compris le sous-label @special (B1) ;
- M1 (when @init is active) : IsActive(F, 0) && IsActive(S, 0) ;
- M2 (deactivate @init) : Set(F, 0, OFF); Set(S, 0, OFF) ;
- M3 (deactivate @simu without @special) : tout @simu sauf B1.

Usage : python3 verify_labels.py <labels.nbd2>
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
        fail("argument attendu : modèle .nbd2 compilé depuis NetBioDyn_Models/Projects/Labels/labels.ni")
    data = json.load(open(sys.argv[1], encoding="utf-8"))
    model = data["model"]

    behaviours = model["behaviours"]
    check(len(behaviours) == 2, f"2 comportements attendus, trouvé {len(behaviours)}")
    check(behaviours[0]["name"] == "croissance/1", "B0 = croissance/1")
    check(behaviours[1]["name"] == "predation/2", "B1 = predation/2 (sous-label @special)")

    fields = model.get("fields", [])
    measures = model.get("measures", [])
    geometries = model.get("geometries", [])
    exports = model.get("exports", [])
    modifiers = model.get("modifiers", [])
    check(len(fields) == 1 and fields[0]["name"] == "Signal", "champ Signal (F0)")
    check(len(measures) == 1 and measures[0]["name"] == "Proies", "mesure Proies (S0)")
    check(len(geometries) == 1 and geometries[0]["name"] == "Zone", "géométrie Zone (G0)")
    check(len(exports) == 1 and exports[0]["name"] == "Suivi", "export Suivi (X0)")
    check(len(modifiers) == 4, f"4 modificateurs attendus, trouvé {len(modifiers)}")

    by_id = {entry.get("id", 0): entry for entry in modifiers}
    check(by_id[0].get("actions") ==
          "Set(B, 0, ON); Set(B, 1, ON); Set(M, 0, ON); Set(M, 1, ON); Set(M, 2, ON); "
          "Set(M, 3, ON); Set(G, 0, ON); Set(X, 0, ON)",
          "activate @simu : B0+B1 (sous-label inclus), M0..M3, G0, X0 en ON")
    check(by_id[1].get("formula") == "IsActive(F, 0) && IsActive(S, 0)",
          "when @init is active : IsActive(F, 0) && IsActive(S, 0)")
    check(by_id[1].get("actions") == 'set(P, "phase", 1)',
          "when @init is active : action set(P, phase, 1)")
    check(by_id[2].get("actions") == "Set(F, 0, OFF); Set(S, 0, OFF)",
          "deactivate @init : F0 et S0 en OFF")
    check(by_id[3].get("actions") ==
          "Set(B, 0, OFF); Set(M, 0, OFF); Set(M, 1, OFF); Set(M, 2, OFF); Set(M, 3, OFF); "
          "Set(G, 0, OFF); Set(X, 0, OFF)",
          "deactivate @simu without @special : B0, M0..M3, G0, X0 en OFF, B1 exclu")
    check("B, 1" not in by_id[3].get("actions", ""),
          "without @special exclut bien le comportement predation")

    print("labels : @init, @simu, @special, 6 types, condition d'état et exclusion without vérifiés")


if __name__ == "__main__":
    main()
