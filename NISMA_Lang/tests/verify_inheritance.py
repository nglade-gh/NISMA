#!/usr/bin/env python3
"""Vérifie l'héritage partiel : tags et propriétés transmis, puis retirés par `without`.

Scénario : `Base` porte deux tags (Active, Mobile) et deux propriétés (masse 20, energie 100).
- `Sleek is Base with masse 5 without Mobile, energie` : masse redéfinie, energie retirée ;
- `Dormant is Base without Active` : le tag Active ne descend pas ;
- `Frozen is Base without croissance` : le comportement du bloc « croissance » ne s'étend pas.

Usage : python3 verify_inheritance.py [chemin du dépôt]
"""

import json
import pathlib
import subprocess
import sys

ROOT = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()
SCRIPT = ROOT / ".." / "NetBioDyn_Models" / "Projects" / "Heritage" / "heritage.ni"
OUT = ROOT / ".." / "NetBioDyn_Models" / "Projects" / "Heritage" / "heritage.nbd2"


def main():
    if not SCRIPT.exists():
        print(f"script absent : {SCRIPT}")
        return 2
    run = subprocess.run(
        ["dotnet", "run", "--project", str(ROOT / "NISMA_Lang" / "NISMA_Lang.csproj"),
         "--no-build", "--", str(SCRIPT), "-o", str(OUT)],
        capture_output=True, text=True,
    )
    if run.returncode != 0:
        print("la compilation a échoué :")
        print(run.stdout + run.stderr)
        return 1

    model = json.loads(OUT.read_text(encoding="utf-8"))["model"]
    grains = {g["name"]: g for g in model["grains"]}
    failures = []

    def props(name):
        return {p["name"]: p["default"] for p in grains[name].get("properties", [])}

    # propriétés héritées
    if props("Base") != {"masse": "20", "energie": "100"}:
        failures.append(f"Base devrait porter masse et energie, a {props('Base')}")
    if props("Dormant") != {"masse": "20", "energie": "100"}:
        failures.append(f"Dormant devrait hériter des deux propriétés, a {props('Dormant')}")

    # propriétés redéfinie puis retirée
    if props("Sleek") != {"masse": "5"}:
        failures.append(f"Sleek devrait garder masse 5 seule, a {props('Sleek')}")

    # comportements : croissance pour Base, Sleek, Dormant — pas Frozen
    croissance = [b for b in model["behaviours"] if str(b["name"]).startswith("croissance/")]
    reactives = sorted(b["mainReactiveId"] for b in croissance)
    if reactives != [0, 1, 2]:
        failures.append(f"croissance devrait viser 0, 1, 2 (Frozen exclu), vise {reactives}")

    # comportements : activation par le tag Active — Base, Sleek, Frozen — pas Dormant
    activation = [b for b in model["behaviours"] if str(b["name"]).startswith("activation/")]
    reactives = sorted(b["mainReactiveId"] for b in activation)
    if reactives != [0, 1, 3]:
        failures.append(f"activation (tag Active) devrait viser 0, 1, 3 (Dormant exclu), vise {reactives}")

    if failures:
        print("échec :")
        for failure in failures:
            print("  -", failure)
        return 1

    print("héritage partiel : propriétés, tags et comportements vérifiés")
    return 0


if __name__ == "__main__":
    sys.exit(main())
