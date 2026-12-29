#!/usr/bin/env python3
"""Vérifie le modèle compilé depuis NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2_slug/dictyostelium_hybrid_v2_slug.ni.

Contrôle la grille (150×150, 3672 amibes), les 8 comportements de déplacement regroupés en
un bloc, la mesure Agregation, les deux modificateurs déclenchés par measure("Agregation",
"densite") comparée à une variable globale, les 5 systèmes d'équations et les 3 variables.

Usage : python3 verify_slug.py <dictyostelium_hybrid_v2_slug.nbd2>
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
        fail("argument attendu : modèle .nbd2 compilé depuis dictyostelium_hybrid_v2_slug.ni")
    document = json.load(open(sys.argv[1], encoding="utf-8"))
    model = document["model"]
    sim = document["simulation"]

    check(sim.get("width") == 150 and sim.get("height") == 150, "grille 150×150")
    agents = sim.get("agents", [])
    check(len(agents) == 22500, "22500 cases dans simulation.agents")
    check(sum(1 for v in agents if v >= 0) == 3672, "3672 amibes occupées")

    check(len(model.get("grains", [])) == 1, "1 agent Amibe")
    properties = {p["name"]: p.get("default") for p in model["grains"][0].get("properties", [])}
    check(set(properties) == {"act", "rep", "dens", "agg", "fate", "stage"}, "6 propriétés d'agent")
    check(len(model.get("fields", [])) == 2, "2 champs (cAMP, devMap)")

    behaviours = model.get("behaviours", [])
    check(len(behaviours) == 8, "8 comportements de déplacement")
    for behaviour in behaviours[:4]:
        check(behaviour.get("probability") == 0.08, "chimiotaxie p=0.08")
        check(behaviour.get("actions") == "Move(0, 0, 0, 1, 0)" or behaviour["actions"].startswith("Move(0, 0, 0, "),
              "action Move")
    for behaviour in behaviours[4:]:
        check(behaviour.get("probability") == 0.12, "chimiotaxie prestalk p=0.12")
        check("get(\"fate\")>0.5" in behaviour.get("formula", ""), "condition fate > 0.5")

    measures = model.get("measures", [])
    check(len(measures) == 1 and measures[0]["name"] == "Agregation", "mesure Agregation")
    agg = {p["name"]: p for p in measures[0].get("properties", [])}
    check(agg["densite"].get("operation") == "mean" and agg["densite"].get("property") == "agg",
          "densite = mean(agg)")

    variables = {v["name"]: v.get("value") for v in model.get("variables", [])}
    check(set(variables) == {"phase", "seuilAgreg", "seuilCulm"}, "3 variables globales")

    modifiers = model.get("modifiers", [])
    check(len(modifiers) == 2, "2 modificateurs")
    check(modifiers[0]["formula"] == '(get(P, "phase")<0.5) && (measure("Agregation", "densite")>get(P, "seuilAgreg"))',
          "modificateur 1 : phase < 0.5 et mesure > seuilAgreg")
    check(modifiers[0].get("actions") == 'set(P, "phase", 1)', "modificateur 1 : set(P, phase, 1)")
    check("measure(\"Agregation\", \"densite\")>get(P, \"seuilCulm\")" in modifiers[1]["formula"],
          "modificateur 2 : mesure > seuilCulm")
    check("Set(B, 0, OFF)" in modifiers[1]["actions"] and "Set(B, 7, OFF)" in modifiers[1]["actions"],
          "modificateur 2 : éteint les comportements 0..7")

    systems = model.get("equationSystems", [])
    check(len(systems) == 5, "5 systèmes d'équations")
    kinds = [s.get("kind", "ode") for s in systems]
    check(kinds == ["field", "ode", "ode", "ode", "ode"], f"natures des systèmes : {kinds}")
    targets = [(s.get("target", {}).get("kind"), s.get("target", {}).get("properties")) for s in systems]
    check(targets[1] == ("agent", ["act", "rep"]), "système FHN sur act, rep")
    check(targets[2] == ("agent", ["dens"]), "système dens")
    check(targets[3] == ("agent", ["agg"]), "système agg")
    check(targets[4] == ("agent", ["fate", "stage"]), "système fate, stage")
    check(systems[0]["initial"].get("cAMP") == "0", "initial cAMP = 0")

    print("OK slug : 3672 amibes, 8 comportements, mesure Agregation, 2 modificateurs, 5 systèmes")


if __name__ == "__main__":
    main()
