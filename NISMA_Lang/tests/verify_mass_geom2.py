#!/usr/bin/env python3
"""Vérifie le modèle compilé depuis NetBioDyn_Models/Projects/Mass_geom2/mass_geom2.ni.

Démo fondée sur MASS_geom2 (Galerie de NetBioDyn Forever) : deux agents avec une
propriété masse, règles de masse par prédicat et action de propriété, trois capteurs,
deux géométries à prédicat de masse (>= 15 et >= 20) et un export CSV.

Usage : python3 verify_mass_geom2.py <mass_geom2.nbd2>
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
        fail("argument attendu : modèle .nbd2 compilé depuis NetBioDyn_Models/Projects/Mass_geom2/mass_geom2.ni")
    data = json.load(open(sys.argv[1], encoding="utf-8"))
    model = data["model"]
    simulation = data["simulation"]

    check(simulation.get("width") == 100 and simulation.get("height") == 100,
          "grille 100 x 100 (width/height explicites)")
    agents = simulation["agents"]
    check(len(agents) == 10000, "10 000 cellules")
    check(agents.count(0) == 70 and agents.count(1) == 8, "70 Proie et 8 Predateur au départ")

    grains = {g["name"]: g for g in model["grains"]}
    proie = {p["name"]: p for p in grains["Proie"]["properties"]}
    pred = {p["name"]: p for p in grains["Predateur"]["properties"]}
    check(proie["masse"].get("default") == "10", "Proie.masse : 10")
    check(pred["masse"].get("default") == "20", "Predateur.masse : 20")
    check(abs(grains["Proie"].get("movementProbability", 0) - 0.8) < 1e-6,
          "Proie mobile à 0.8")
    check(grains["Predateur"].get("movementProbability") == 1, "Predateur mobile à 1")

    behaviours = {b["name"]: b for b in model["behaviours"]}
    check(set(behaviours) == {"croissance/1", "predation/2", "mort/3", "division/4"},
          "4 comportements dans 4 blocs")
    check(behaviours["croissance/1"]["formula"] == 'get("masse")<25',
          "croissance : prédicat sur la propriété masse")
    check(behaviours["croissance/1"]["actions"] == 'set("masse", 0, 0, get("masse")+1)',
          "croissance : set masse masse + 1")
    check(behaviours["predation/2"]["formula"] == '(get("masse")<30) && (count(0)>=1)',
          "predation : masse < 30 et une Proie voisine")
    check(behaviours["predation/2"]["actions"] == 'set("masse", 0, 0, get("masse")+2)',
          "predation : set masse masse + 2")
    check(behaviours["mort/3"]["formula"] == '(get("masse")>=25) && (count(1)>=1)',
          "mort : proie mûre près d'un prédateur")
    check(behaviours["mort/3"].get("actions") is None, "mort : aucune action")
    check(behaviours["division/4"]["formula"] == 'get("masse")>=30',
          "division : masse >= 30")
    check(behaviours["division/4"]["actions"] == 'set("masse", 0, 0, get("masse")/2)',
          "division : set masse masse / 2")

    measures = {m["name"]: m for m in model["measures"]}
    check(set(measures) == {"Mesure masses", "Mesure predateurs", "Mesure Age moyen"},
          "trois mesures de MASS_geom2")
    for measure in measures.values():
        shapes = measure["shapes"]
        check(shapes[0] == {"type": "circle", "cx": 49, "cy": 53, "radius": 19},
              f"{measure['name']} : cercle (49, 53) r 19")
        check(shapes[1] == {"type": "rect", "x1": 40, "y1": 70, "x2": 59, "y2": 72,
                            "mode": "sub"}, f"{measure['name']} : rectangle retiré")
    masses = measures["Mesure masses"]["properties"][0]
    check(masses == {"name": "mesure_masses", "operation": "sum", "property": "masse"},
          "Mesure masses : somme de masse")
    preds = measures["Mesure predateurs"]["properties"][0]
    check(preds == {"name": "mesure_predateurs", "grain": 1},
          "Mesure predateurs : comptage des Predateur")
    age = measures["Mesure Age moyen"]["properties"][0]
    check(age == {"name": "age_moyen", "operation": "mean", "property": "age"},
          "Mesure Age moyen : moyenne de age")

    geometries = {g["name"]: g for g in model["geometries"]}
    check(set(geometries) == {"Géométrie_Cell", "Géométrie_Mb"}, "deux géométries")
    cell = geometries["Géométrie_Cell"]
    check(cell["shapes"] == [
        {"type": "rect", "x1": 29, "y1": 30, "x2": 69, "y2": 69},
        {"type": "circle", "cx": 49, "cy": 53, "radius": 19, "mode": "sub"},
    ], "Géométrie_Cell : anneau rectangulaire")
    check(cell["targets"] == [
        {"type": "agent", "grain": 0, "predicate": 'get("masse")>=15'},
        {"type": "agent", "grain": 1},
    ], "Géométrie_Cell : Proie si masse >= 15, Predateur fermé")
    mb = geometries["Géométrie_Mb"]
    check(mb["shapes"] == [{"type": "line", "x": 38, "y": 70, "w": 22, "h": 0}],
          "Géométrie_Mb : ligne (38, 70) + 22")
    check(mb["targets"] == [
        {"type": "agent", "grain": 0, "predicate": 'get("masse")>=20'},
        {"type": "agent", "grain": 1},
    ], "Géométrie_Mb : Proie si masse >= 20, Predateur fermé")

    exports = {e["name"]: e for e in model["exports"]}
    export = exports["Export de données"]
    check(export["fileName"] == "export_0.csv" and export["predicate"] == "step%10==0",
          "export : export_0.csv toutes les 10 étapes")
    check(export["columns"] == [
        {"name": "Proies", "source": "agent_count", "grain": 0},
        {"name": "Predateurs", "source": "agent_count", "grain": 1},
        {"name": "Masses", "source": "agent_property", "property": "masse", "aggregate": "sum"},
        {"name": "ageAt_15_15", "formula": "ageAt(15,15)"},
    ], "export : quatre colonnes de MASS_geom2")

    print("mass_geom2 : 2 agents massifs, 4 règles sur la masse, 3 capteurs, "
          "2 géométries à prédicat (15, 20), 1 export vérifiés")


if __name__ == "__main__":
    main()
