#!/usr/bin/env python3
"""Vérifie le modèle compilé depuis NetBioDyn_Models/Projects/Capteurs/capteurs.ni.

Contrôle les trois sections ajoutées au langage : mesures (formes et propriétés),
géométrie (formes et cibles agent/champ) et export (fichier, séparateurs, colonnes).

Usage : python3 verify_capteurs.py <capteurs.nbd2>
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
        fail("argument attendu : modèle .nbd2 compilé depuis NetBioDyn_Models/Projects/Capteurs/capteurs.ni")
    model = json.load(open(sys.argv[1], encoding="utf-8"))["model"]

    measures = model.get("measures", [])
    check(len(measures) == 2, f"2 mesures attendues, trouvé {len(measures)}")
    zone = measures[0]
    check(zone["name"] == "Zone", "la première mesure doit être Zone")
    check(len(zone["shapes"]) == 3, "Zone doit avoir 3 formes")
    check(zone["shapes"][0]["type"] == "circle", "première forme : cercle")
    check(zone["shapes"][1].get("mode") == "sub", "deuxième forme : mode sub")
    check(zone["shapes"][2].get("fill") is False, "troisième forme : contour (fill=false)")
    check(zone.get("cadence") == 2, "Zone : cadence 2")
    props = {p["name"]: p for p in zone["properties"]}
    check(props["proies"].get("operation") is None, "count est la valeur par défaut de operation")
    check(props["proies"].get("grain") == 0, "proies compte le grain 0")
    check(props["masse_totale"].get("operation") == "sum", "masse_totale : sum")
    check(props["masse_totale"].get("property") == "masse", "masse_totale : propriété masse")
    check(props["surface"].get("operation") == "area", "surface : area")
    check(measures[1].get("id") == 1, "la deuxième mesure doit avoir l'identifiant 1")

    geometries = model.get("geometries", [])
    check(len(geometries) == 1, "1 géométrie attendue")
    mur = geometries[0]
    check(mur["name"] == "Mur", "nom de la géométrie")
    check(mur["shapes"][0]["type"] == "line", "forme de géométrie : line")
    targets = mur["targets"]
    check(len(targets) == 5, "5 cibles attendues")
    check(targets[0]["type"] == "agent" and targets[0].get("grain") == 0
          and not targets[0].get("open", False), "Proie bloquée")
    check(targets[1]["type"] == "agent" and targets[1].get("grain") == 1
          and targets[1].get("open") is True, "Predateur ouvert")
    check("grain" not in targets[2] and targets[2].get("predicate") == 'get("masse")>10',
          "cible agent all avec prédicat")
    check(targets[3]["type"] == "field" and targets[3].get("field") == 0
          and targets[3].get("mode") == "d" and targets[3].get("value") == 0.5,
          "cible champ dirichlet")
    check(targets[4]["type"] == "field" and "field" not in targets[4]
          and "mode" not in targets[4] and targets[4].get("predicate") == "field(0)>0",
          "cible champ all neumann avec prédicat")

    exports = model.get("exports", [])
    check(len(exports) == 1, "1 export attendu")
    export = exports[0]
    check(export["name"] == "Suivi", "nom de l'export")
    check(export.get("fileName") == "suivi.csv", "fichier de l'export")
    check(export.get("separator") == "semicolon", "séparateur de colonnes")
    check(export.get("decimalSeparator") == "comma", "marque décimale")
    check(export.get("predicate") == "step % 2 == 0", "prédicat de l'export")
    columns = {c["name"]: c for c in export["columns"]}
    check(columns["pas"].get("source") == "step", "colonne step")
    check(columns["total"].get("source") == "total_agents", "colonne total_agents")
    check(columns["proies"].get("source") == "agent_count"
          and columns["proies"].get("grain") == 0, "colonne agent_count")
    check(columns["x"].get("source") == "agent_position_x"
          and columns["x"].get("grain") == 1, "colonne agent_position_x")
    check(columns["y"].get("source") == "agent_position_y"
          and "grain" not in columns["y"], "colonne agent_position_y sans grain")
    check(columns["masse"].get("source") == "agent_property"
          and columns["masse"].get("property") == "masse"
          and columns["masse"].get("aggregate") == "sum"
          and columns["masse"].get("grain") == 0, "colonne agent_property")
    check(columns["zone"].get("source") == "measure"
          and columns["zone"].get("measure") == 0
          and columns["zone"].get("measureProperty") == "proies", "colonne measure")
    check(columns["champ"].get("source") == "field"
          and columns["champ"].get("field") == 0
          and columns["champ"].get("aggregate") == "mean", "colonne field")
    check(columns["libre"].get("formula") == "step * 2"
          and "type" not in columns["libre"], "colonne formule numérique")
    check(columns["bool"].get("formula") == "true"
          and columns["bool"].get("type") == "boolean", "colonne formule booléenne")

    print("capteurs : mesures, géométrie et export vérifiés")


if __name__ == "__main__":
    main()
