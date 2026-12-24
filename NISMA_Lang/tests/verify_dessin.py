#!/usr/bin/env python3
"""Vérifie le dessin naturel des agents et des champs en méta-actions.

Compile un script temporaire couvrant les verbes et options vers un `.nbd2`, contrôle les
chaînes d'actions canoniques, puis vérifie qu'une option donnée deux fois (ou `outline` +
`fill`) est refusée par le compilateur comme elle l'est par NF.

Usage : python3 verify_dessin.py [racine du dépôt]
"""

import json
import os
import pathlib
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()
SCRIPT = ROOT / "NISMA_Lang" / "NISMA_Lang.csproj"
DOTNET = os.environ.get("DOTNET", "dotnet")

VALID = """# declare
model "Dessin"
grid 20 20
seed 1
agent Wall [Violet]
field Champ [Orange]
field Lime [Lime]

# modifiers
at step 1: set field Champ rect (2,2)-(10,10) force 0.8 hardness 0.5 outline exclude all
at step 2: add field Champ circle (10,10) 4 force 0.3
at step 3: erase field Champ line (0,0)-(15,10) size 3 hardness 0.75 exclude Wall
at step 4: fill field Lime at (12,12) force 0.5 effect add exclude all
at step 5: erase field all
at step 6: clear field Champ
at step 7: add 5 Wall in square (1,1)-(4,4) outline
at step 8: erase agents in rect (1,1)-(4,4) outline
at step 9: erase all Wall

# start
Wall in (0,0)
"""

DUPLICATE = """# declare
model "Dessin doublon"
grid 20 20
agent Wall [Violet]
field Champ [Orange]

# modifiers
at step 1: set field Champ rect (2,2)-(10,10) outline fill true

# start
Wall in (0,0)
"""


def compile_script(directory, name, text):
    source = directory / f"{name}.ni"
    output = directory / f"{name}.nbd2"
    source.write_text(text, encoding="utf-8")
    return subprocess.run(
        [DOTNET, "run", "--project", str(SCRIPT), "--no-build", "--",
         str(source), "-o", str(output)],
        capture_output=True, text=True,
    ), output


def main():
    failures = []
    with tempfile.TemporaryDirectory(prefix="nisma-dessin-") as tmp:
        directory = pathlib.Path(tmp)
        run, output = compile_script(directory, "valid", VALID)
        if run.returncode != 0:
            failures.append("le script valide n'a pas compilé : " + (run.stdout + run.stderr))
        else:
            model = json.loads(output.read_text(encoding="utf-8"))["model"]
            actions = [m["actions"] for m in model["modifiers"]]
            expected = [
                "SetField(rect, 0, 2, 2, 10, 10, force=0.8, hardness=0.5, fill=false, exclude=All)",
                "AddField(circle, 0, 10, 10, 4, force=0.3)",
                "EraseField(line, 0, 0, 0, 15, 10, size=3, hardness=0.75, exclude=0)",
                "FillField(1, 12, 12, force=0.5, effect=Add, exclude=All)",
                "EraseField(world, All)",
                "EraseField(world, 0)",
                "AddAgent(rect, 0, 0, 5, 1, 1, 4, 4, false)",
                "EraseAgent(rect, 0, 1, 1, 4, 4, false)",
                "EraseAgent(world, 0, 0)",
            ]
            if actions != expected:
                failures.append(f"actions produites inattendues :\n  {actions}\nattendu :\n  {expected}")
        duplicate, _ = compile_script(directory, "duplicate", DUPLICATE)
        if duplicate.returncode == 0:
            failures.append("outline + fill aurait dû être refusé par le compilateur")
        elif "donnée deux fois" not in (duplicate.stdout + duplicate.stderr):
            failures.append("le refus de l'option dupliquée ne donne pas le message attendu : "
                            + (duplicate.stdout + duplicate.stderr))
    if failures:
        for failure in failures:
            print("ECHEC :", failure)
        return 1
    print("dessin : actions de champ et d'agents, options et refus des doublons validés")
    return 0


if __name__ == "__main__":
    sys.exit(main())
