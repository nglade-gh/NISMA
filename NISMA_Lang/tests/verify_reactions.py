#!/usr/bin/env python3
"""Après dotnet build, lancer python3 NISMA_Lang/tests/verify_reactions.py [nisma.dll]."""

import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

DLL = (Path(sys.argv[1]) if len(sys.argv) > 1 else
       Path(__file__).resolve().parents[1] / "bin/Debug/net8.0/nisma.dll")

DECLARATIONS = """# declare
grid 5 5
agent Pivot [Blue]
agent A [Green]
agent "B mobile" [Red] mob 0.1 directions left right down
"""


def compile_script(script, error=None, declarations=None):
    with tempfile.TemporaryDirectory() as folder:
        source = Path(folder) / "test.ni"
        output = source.with_suffix(".nbd2")
        source.write_text((DECLARATIONS if declarations is None else declarations) + script, encoding="utf-8")
        result = subprocess.run([os.environ.get("DOTNET", "dotnet"), DLL, source, "-o", output],
                                text=True, capture_output=True)
        if error is not None:
            assert result.returncode == 2 and error in result.stderr, (script, result.stderr)
            assert not output.exists()
            return
        assert result.returncode == 0, result.stderr
        return json.loads(output.read_text(encoding="utf-8"))["model"]


def main():
    model = compile_script("""# modifiers
at step 1: deactivate @test
# model
@test
## behaviour 0 "Échange"
main Pivot -> Pivot
neighbour A -> -1
neighbour -1 -> "B mobile" source 1 directions right down
probability 0.123456789
@end_test
## behaviour of A
A dies
## behaviour 2 "Chute"
main 0 -> -1 source -1
neighbour -1 -> 0 source 0 directions down
# start
"B mobile" in (1,1)
""")
    grain = model["grains"][2]
    assert grain["name"] == "B mobile" and abs(grain["movementProbability"] - 0.1) < 1e-6
    assert grain["allowedDirection"] == ["Left", "Right", "Down"]
    exchange, ordinary, fall = model["behaviours"]
    assert exchange["name"] == "Échange" and abs(exchange["probability"] - 0.123456789) < 1e-6
    assert {k: v for k, v in exchange.items() if k != "probability"} == {
        "name": "Échange",
        "mainReactiveId": 0, "mainProductId": 0, "sourceReactive": 0,
        "reaction": [
            {"reactiveId": 1},
            {"productId": 2, "sourceReactive": 1, "allowedDirection": ["Right", "Down"]},
        ],
    }
    assert model["modifiers"][0]["actions"] == "Set(B, 0, OFF)"
    assert ordinary["id"] == 1 and ordinary["mainReactiveId"] == 1
    assert fall == {
        "id": 2, "name": "Chute", "mainReactiveId": 0,
        "reaction": [{"productId": 0, "sourceReactive": 0, "allowedDirection": ["Down"]}],
    }

    header = '# model\n## behaviour "Test"\n'
    birth = compile_script(header + 'main -1 -> 0\nprobability 0\n')["behaviours"][0]
    assert birth == {"name": "Test", "mainProductId": 0, "probability": 0}

    # Syntaxe de référence complète : enabled, description, formula, actions, count, transfers.
    full_declarations = """# declare
grid 5 5
property masse 10
agent Pivot [Blue]
agent A [Green]
agent "B mobile" [Red] mob 0.1 directions left right down
"""
    full = compile_script("""# model
## behaviour 0 "Complet"
enabled no
description "description du comportement"
formula "step >= 1"
actions "SetField(0, 0, 0, 1)"
count A >= 1
count -2 < 5
transfer masse copy 2 to 3
transfer age add 1
probability 0.5
main Pivot -> Pivot
neighbour A -> -1 source 0
neighbour -1 -> "B mobile" source 1 directions right down
# start
Pivot in (2,2)
A in (1,2)
""", declarations=full_declarations)["behaviours"][0]
    assert full["name"] == "Complet" and full["probability"] == 0.5 and full["enabled"] is False
    assert full["description"] == "description du comportement"
    assert full["formula"] == "step >= 1" and full["actions"] == "SetField(0, 0, 0, 1)"
    assert full["agentCountPredicates"] == [
        {"grainId": 1, "op": "GreaterThanOrEquals", "count": 1},
        {"grainId": -2, "op": "LessThan", "count": 5},
    ]
    assert full["transfers"] == [{"operation": "add"}]
    assert full["reaction"] == [
        {"reactiveId": 1, "sourceReactive": 0},
        {"productId": 2, "sourceReactive": 1, "allowedDirection": ["Right", "Down"],
         "transfers": [{"property": "masse", "sourceReactive": 2}]},
    ]
    for body, error in [
        ("neighbour A -> A", "main manquante"),
        ("main A -> A\nmain A -> A", "main répété"),
        ("main A -> A\nprobability 1.1", "probabilité hors"),
        ("main A -> 3", "agent inconnu"),
        ("main A -> A source 1", "source hors"),
        ("main -1 -> A source 0", "case vide"),
        ("main A -> A\nneighbour A -> A directions north", "direction inconnue"),
        ("main A -> A\nneighbour A -> A directions down Down", "direction répétée"),
        ("main A -> A" + "\nneighbour A -> A" * 9, "huit voisins"),
        ("main A -> A\nenabled pe", "enabled yes|no"),
        ("main A -> A\ncount 99 > 1", "agent inconnu"),
        ("main A -> A\ntransfer age copy 2", "source de transfert hors"),
        ("main A -> A\ntransfer age copy 1 to 2", "produit cible hors"),
    ]:
        compile_script(header + body, error)
    print("OK réactions simultanées")


if __name__ == "__main__":
    main()
