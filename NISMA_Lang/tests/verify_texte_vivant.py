#!/usr/bin/env python3
"""Vérifie le modèle Texte_vivant.nbd2 (Brusselator confiné par un masque « Joyeux Noël »).

Usage : python3 verify_texte_vivant.py <Texte_vivant.nbd2>
"""

import json
import sys


def check(condition, message):
    if not condition:
        print("ECHEC :", message)
        sys.exit(1)


def main():
    if len(sys.argv) < 2:
        print("argument attendu : Texte_vivant.nbd2")
        return 2
    data = json.load(open(sys.argv[1], encoding="utf-8"))
    model = data["model"]
    sim = data["simulation"]
    check(len(sim["agents"]) == 6200, "grille 200x31")
    check([f["name"] for f in model["fields"]] == ["Texte", "Mot", "V"],
          "champs Texte, Mot, V")
    check(all(f["speed"] == 0 and f["halfLife"] == 0 for f in model["fields"]),
          "diffusion/demi-vie intégrées coupées")
    systems = model["equationSystems"]
    check(len(systems) == 2, "deux systèmes (masque + Brusselator)")
    mask, brusselator = systems
    check(mask["target"] == {"kind": "field", "fields": [1]} and mask["dt"] == 1,
          "système du masque sur Mot")
    check("Mot" in mask.get("initial", {}) and "y==" in mask["initial"]["Mot"]
          and "x>=" in mask["initial"]["Mot"], "condition initiale du masque")
    check(mask["equations"] == [{"state": "Mot", "rate": "0"}], "masque statique")
    check(brusselator["target"] == {"kind": "field", "fields": [0, 2]},
          "Brusselator sur Texte et V")
    check(brusselator["dt"] == 0.2 and brusselator["substeps"] == 2,
          "Brusselator dt 0.2, 2 sous-pas")
    rates = {e["state"]: e["rate"] for e in brusselator["equations"]}
    check("laplacian(Texte)" in rates["Texte"] and "laplacian(V)" in rates["V"],
          "diffusion des deux variables")
    check("10 * Texte * Texte * V" in rates["Texte"]
          and "0.25 * Texte - Texte * Texte * V" in rates["V"],
          "réaction de Brusselator dans le masque")
    check("(1 - Mot) * 3 * Texte" in rates["Texte"], "sink hors masque")
    initials = brusselator.get("initial", {})
    check("field(1)" in initials.get("Texte", "") and "field(1)" in initials.get("V", ""),
          "initialisation du Brusselator à partir du masque")
    check(len(model.get("behaviours", [])) == 0, "aucun comportement")
    print("texte_vivant : masque « Joyeux Noël » et Brusselator confiné validés")
    return 0


if __name__ == "__main__":
    sys.exit(main())
