#!/usr/bin/env python3
"""Vérifie le modèle compilé depuis NetBioDyn_Models/Projects/Variables/variables.ni.

Contrôle la section # variables, les propriétés typées (vecteurs et matrices),
les conditions get(P, nom) et les actions set(P, nom, valeur).

Usage : python3 verify_variables.py <variables.nbd2>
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
        fail("argument attendu : modèle .nbd2 compilé depuis NetBioDyn_Models/Projects/Variables/variables.ni")
    model = json.load(open(sys.argv[1], encoding="utf-8"))["model"]

    variables = {v["name"]: v for v in model.get("variables", [])}
    check(len(variables) == 10, f"10 variables attendues, trouvé {len(variables)}")
    check(variables["seuil"].get("value") == "2.5" and "type" not in variables["seuil"],
          "seuil : double est le type par défaut, omis")
    check(variables["actif"].get("type") == "bool" and variables["actif"].get("value") == "true",
          "actif : bool")
    check(variables["etiquette"].get("type") == "string"
          and variables["etiquette"].get("value") == "cellule", "etiquette : string")
    check(variables["cible"].get("type") == "vector2"
          and variables["cible"].get("value") == "[4, 5]", "cible : vector2")
    check(variables["direction"].get("type") == "vector3"
          and variables["direction"].get("value") == "[1, 0, -1]", "direction : vector3")
    check(variables["orientation"].get("type") == "matrix2"
          and variables["orientation"].get("value") == "[[0, -1], [1, 0]]",
          "orientation : matrix2 avec parenthèses acceptées")
    check(variables["repere"].get("type") == "matrix3"
          and variables["repere"].get("value") == "[[1, 0, 0], [0, 1, 0], [0, 0, 1]]",
          "repere : matrix3")
    check(variables["taille"].get("type") == "uint" and variables["taille"].get("value") == "3",
          "taille : uint")
    check(variables["offset"].get("type") == "int" and variables["offset"].get("value") == "-1",
          "offset : int")
    check(variables["force"].get("type") == "positiveDouble"
          and variables["force"].get("value") == "0.5", "force : positiveDouble")

    grains = {g["name"]: g for g in model["grains"]}
    props = {p["name"]: p for p in grains["Proie"]["properties"]}
    check(props["position"].get("type") == "vector2" and props["position"].get("default") == "[2, 3]",
          "propriété position : vector2 surchargée dans with")
    check(props["rotation"].get("type") == "matrix2"
          and props["rotation"].get("default") == "[[0, 1], [-1, 0]]",
          "propriété rotation : matrix2 surchargée dans with")
    check("type" not in props["gain"] and props["gain"].get("default") == "2",
          "propriété gain : double par défaut, type omis")

    behaviours = {b["name"]: b for b in model["behaviours"]}
    check('get(P, "seuil")' in behaviours["croissance/1"]["formula"],
          "condition de croissance lisant seuil")
    check(behaviours["croissance/2"]["formula"] == 'get(P, "actif")==true',
          "condition booléenne get(P, actif)")
    check(behaviours["mutation/3"].get("actions") == 'set(P, "seuil", 0)',
          "action de comportement set(P, seuil, 0)")

    modifiers = {m["name"]: m for m in model["modifiers"]}
    check(modifiers["modifier/1"]["actions"] == 'set(P, "seuil", get(P,seuil) + 0.5)',
          "méta-action set(P, seuil, get(P, seuil) + 0.5)")
    check(modifiers["modifier/2"]["formula"] == 'get(P, "seuil")>3',
          "méta-prédicat get(P, seuil) > 3")
    check(modifiers["modifier/3"]["formula"] == 'get(P, "actif")==true',
          "méta-prédicat booléen get(P, actif) is true")

    print("variables : variables globales, matrices et accès get/set vérifiés")


if __name__ == "__main__":
    main()
