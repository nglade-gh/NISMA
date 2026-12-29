#!/usr/bin/env python3
"""Vérifie le modèle compilé depuis NetBioDyn_Models/Projects/Systems_demo/systems_demo.ni.

Contrôle la section # systems : cibles agent / variables / champ(s), équations
dont le taux est conservé tel quel, noyaux Lenia et SmoothLife, identifiants et
absence des clés optionnelles au défaut.

Usage : python3 verify_systems.py <systems_demo.nbd2>
"""

import json
import sys


def fail(message):
    print("ECHEC :", message)
    sys.exit(1)


def check(condition, message):
    if not condition:
        fail(message)


def close(a, b):
    return isinstance(a, (int, float)) and abs(a - b) < 1e-9


def main():
    if len(sys.argv) < 2:
        fail("argument attendu : modèle .nbd2 compilé depuis NetBioDyn_Models/Projects/Systems_demo/systems_demo.ni")
    model = json.load(open(sys.argv[1], encoding="utf-8"))["model"]

    systems = model.get("equationSystems", [])
    check(len(systems) == 6, f"6 systèmes attendus, trouvé {len(systems)}")
    allowed = {"name", "description", "id", "enabled", "kind", "target", "equations",
               "initial", "method", "dt", "substeps", "kernel"}
    for system in systems:
        extra = set(system) - allowed
        check(not extra, f"clés inconnues dans le système {system.get('name')} : {extra}")
        check(system["kind"] in ("ode", "field", "formula", "kernel"), "kind valide")
        check(system["method"] == "euler", "méthode toujours euler")
        check("equations" in system, "equations toujours présent")
        if system["name"] != "Décroissance":
            check("description" not in system, "description absente")
        check("enabled" not in system, "enabled=true omis")
        check("substeps" not in system, "substeps=1 omis par défaut")

    first = systems[0]
    check(first["name"] == "Décroissance", "premier système : Décroissance")
    check("id" not in first, "l'identifiant 0 est omis")
    check(first["kind"] == "ode", "Décroissance : kind ode")
    check(first["target"] == {"kind": "agent", "grain": 0, "properties": ["v"]},
          "Décroissance : cible agent 0, propriété v")
    check(first["equations"] == [{"state": "v", "rate": "-v"}],
          "Décroissance : équation v, taux conservé")
    check(close(first["dt"], 0.5), "Décroissance : dt 0.5")
    check("kernel" not in first, "Décroissance : pas de noyau")
    check("initial" not in first, "Décroissance : pas de condition initiale (ode)")

    oscillator = systems[1]
    check(oscillator.get("id") == 1, "Oscillateur : id 1")
    check(oscillator["kind"] == "ode", "Oscillateur : kind ode")
    check(oscillator["target"] == {"kind": "variables", "variables": ["x", "y"]},
          "Oscillateur : cible variables x et y")
    check(oscillator["equations"] == [
        {"state": "x", "rate": "y"},
        {"state": "y", "rate": "-x"},
    ], "Oscillateur : deux équations dans l'ordre")
    check(close(oscillator["dt"], 0.1), "Oscillateur : dt 0.1")
    check("initial" not in oscillator, "Oscillateur : pas de condition initiale (ode)")

    heat = systems[2]
    check(heat["kind"] == "field", "Chaleur : kind field")
    check(heat["target"] == {"kind": "field", "fields": [3]},
          "Chaleur : champ Heat (id 3)")
    check(heat["equations"] == [
        {"state": "Heat", "rate": "0.2 * laplacian(Heat)"},
    ], "Chaleur : taux laplacian conservé tel quel")
    check(close(heat["dt"], 0.05), "Chaleur : dt 0.05")

    coupled = systems[3]
    check(coupled["target"] == {"kind": "field", "fields": [1, 2]},
          "Diffusion couplée : champs A et B (ids 1 et 2)")
    check(coupled["equations"] == [
        {"state": "A", "rate": "0.1 * laplacian(A) - 0.2 * A * B"},
        {"state": "B", "rate": "0.1 * laplacian(B) + 0.2 * A * B"},
    ], "Diffusion couplée : équations A et B conservées")
    check(coupled.get("initial") == {"A": "1.0", "B": "0.05"},
          "Diffusion couplée : conditions initiales des deux champs")

    lenia = systems[4]
    check(lenia["kind"] == "kernel", "Lenia : kind kernel")
    check(lenia["target"] == {"kind": "field", "fields": [0]},
          "Lenia : champ State")
    check(lenia["equations"] == [], "Lenia : equations vide")
    check(close(lenia["dt"], 0.1), "Lenia : dt 0.1")
    check(lenia.get("initial") == {"State": "0.5 + 0.1 * sin(0.2 * x) * cos(0.2 * y)"},
          "Lenia : condition initiale du champ cible conservée")
    k = lenia["kernel"]
    check(set(k) == {"preset", "radius", "core", "rank", "beta", "growth", "mu", "sigma"},
          f"Lenia : clés du noyau exactes, trouvé {sorted(k)}")
    check(k["preset"] == "lenia" and k["radius"] == 13 and k["core"] == "polynomial"
          and k["rank"] == 1 and k["beta"] == [1] and k["growth"] == "gaussian",
          "Lenia : réglages du noyau")
    check(close(k["mu"], 0.15) and close(k["sigma"], 0.015),
          "Lenia : mu et sigma")

    smooth = systems[5]
    check(smooth["kind"] == "kernel", "SmoothLife : kind kernel")
    check(smooth["target"] == {"kind": "field", "fields": [4]},
          "SmoothLife : champ Life")
    check(smooth["equations"] == [], "SmoothLife : equations vide")
    check("initial" not in smooth, "SmoothLife : initial omis quand vide")
    k = smooth["kernel"]
    check(set(k) == {"preset", "radius", "innerRadius", "birth1", "birth2",
                     "survival1", "survival2", "alphaN", "alphaM"},
          f"SmoothLife : clés du noyau exactes, trouvé {sorted(k)}")
    check(k["preset"] == "smoothlife" and k["radius"] == 9 and k["innerRadius"] == 3,
          "SmoothLife : rayons outer 9 et inner 3")
    check(close(k["birth1"], 0.278) and close(k["birth2"], 0.365)
          and close(k["survival1"], 0.267) and close(k["survival2"], 0.445)
          and close(k["alphaN"], 0.028) and close(k["alphaM"], 0.147),
          "SmoothLife : seuils birth/survival/alpha")

    print("systems : systèmes d'équations et noyaux vérifiés")


if __name__ == "__main__":
    main()
