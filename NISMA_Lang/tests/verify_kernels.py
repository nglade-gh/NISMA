#!/usr/bin/env python3
"""Vérifie les modèles NISMA portés de SmoothLife et Lenia.

Usage : python3 verify_kernels.py <smoothlife.nbd2> <lenia.nbd2>

Contrôle la structure des noyaux, les paramètres et les conditions initiales.
Si les modèles NF de référence `Centyllion/{SmoothLife,Lenia}_solver.nbd2` sont
présents à côté du dépôt, le système compilé doit être identique à leur
`equationSystems` (hors métadonnées propres à chaque fichier).
"""

import json
import sys
from pathlib import Path


def fail(message):
    print("ECHEC :", message)
    sys.exit(1)


def check(condition, message):
    if not condition:
        fail(message)


def close(a, b):
    return isinstance(a, (int, float)) and abs(a - b) < 1e-9


def load(path):
    return json.load(open(path, encoding="utf-8"))


def check_common(data, label):
    model = data["model"]
    systems = model.get("equationSystems", [])
    check(len(systems) == 1, f"{label} : un seul système attendu, trouvé {len(systems)}")
    system = systems[0]
    check(system["kind"] == "kernel", f"{label} : kind kernel")
    check(system["target"] == {"kind": "field", "fields": [0]},
          f"{label} : cible champ State (id 0)")
    check(system["equations"] == [], f"{label} : equations vide")
    check(system["method"] == "euler", f"{label} : méthode euler")
    check(set(system["initial"]) == {"State"}, f"{label} : condition initiale de State")
    check(len(system["initial"]["State"]) > 100, f"{label} : condition initiale complète")
    fields = model.get("fields", [])
    check(len(fields) == 1 and fields[0]["name"] == "State",
          f"{label} : un seul champ State")
    check(fields[0].get("speed") in (0, 0.0) and fields[0].get("halfLife") in (0, 0.0),
          f"{label} : diffusion et demi-vie intégrées nulles")
    return system


def compare_reference(system, reference_path, label):
    if not reference_path.exists():
        return
    reference = json.load(open(reference_path, encoding="utf-8"))["model"]["equationSystems"][0]
    for key in ("name", "kind", "target", "equations", "method", "dt", "kernel", "initial"):
        check(system.get(key) == reference.get(key),
              f"{label} : {key} diffère du modèle NF {reference_path.name}")


def main():
    if len(sys.argv) < 3:
        fail("arguments attendus : <smoothlife.nbd2> <lenia.nbd2>")
    smooth = load(sys.argv[1])
    lenia = load(sys.argv[2])

    s = check_common(smooth, "SmoothLife")
    check(close(s["dt"], 1.0), "SmoothLife : dt 1")
    k = s["kernel"]
    check(set(k) == {"preset", "radius", "innerRadius", "birth1", "birth2",
                     "survival1", "survival2", "alphaN", "alphaM"},
          f"SmoothLife : clés du noyau exactes, trouvé {sorted(k)}")
    check(k["preset"] == "smoothlife" and k["radius"] == 9 and k["innerRadius"] == 3,
          "SmoothLife : rayons outer 9 et inner 3")
    check(close(k["birth1"], 0.278) and close(k["birth2"], 0.365)
          and close(k["survival1"], 0.267) and close(k["survival2"], 0.445)
          and close(k["alphaN"], 0.028) and close(k["alphaM"], 0.147),
          "SmoothLife : seuils et largeurs")
    check(smooth["simulation"]["settings"]["size"] == 40, "SmoothLife : 40×40")

    l = check_common(lenia, "Lenia")
    check(close(l["dt"], 0.1), "Lenia : dt 0.1")
    k = l["kernel"]
    check(set(k) == {"preset", "radius", "core", "rank", "beta", "growth", "mu", "sigma"},
          f"Lenia : clés du noyau exactes, trouvé {sorted(k)}")
    check(k["preset"] == "lenia" and k["radius"] == 13 and k["core"] == "polynomial"
          and k["rank"] == 1 and k["beta"] == [1] and k["growth"] == "gaussian",
          "Lenia : réglages du noyau")
    check(close(k["mu"], 0.15) and close(k["sigma"], 0.015), "Lenia : mu et sigma")
    check(lenia["simulation"]["settings"]["size"] == 48, "Lenia : 48×48")

    ref = Path(__file__).resolve().parents[3] / "NetBioDyn_Models"
    compare_reference(s, ref / "SmoothLife_solver.nbd2", "SmoothLife")
    compare_reference(l, ref / "Lenia_solver.nbd2", "Lenia")
    print("smoothlife et lenia : noyaux et conditions initiales vérifiés")


if __name__ == "__main__":
    main()
