#!/usr/bin/env python3
"""Vérifie les exemples magnétiques et mécaniques compilés depuis scripts/*.ni.

Usage :
  python3 verify_magnetic_mechanical.py <Ising_domains.nbd2> <XY_spins.nbd2> \
      <Lattice_gas.nbd2> <Membrane_wave.nbd2>
"""

import json
import sys


def fail(message):
    print("ECHEC :", message)
    sys.exit(1)


def check(condition, message):
    if not condition:
        fail(message)


def load(path):
    try:
        return json.load(open(path, encoding="utf-8"))
    except Exception as error:
        fail(f"lecture de {path} : {error}")


def check_ising(data):
    model, simulation = data["model"], data["simulation"]
    check(simulation["settings"].get("size") == 100, "Ising : grille 100x100")
    check(len(simulation["agents"]) == 10000, "Ising : 10 000 cases")
    check([g["name"] for g in model["grains"]] == ["Up", "Down"], "Ising : deux types de spins")
    check([g["color"] for g in model["grains"]] == ["Crimson", "DeepSkyBlue"],
          "Ising : deux couleurs de spins")
    check(set(simulation["agents"]) == {0, 1}, "Ising : grille pleine, spins 0 et 1")
    counts = simulation["agents"].count(0), simulation["agents"].count(1)
    check(counts[0] > 4000 and counts[1] > 4000, "Ising : mélange initial des deux spins")
    behaviours = model["behaviours"]
    check(len(behaviours) == 2, "Ising : deux règles de majorité")
    first, second = behaviours
    check(first["mainReactiveId"] == 0 and first["mainProductId"] == 1,
          "Ising : Up -> Down")
    check(second["mainReactiveId"] == 1 and second["mainProductId"] == 0,
          "Ising : Down -> Up")
    check(first["agentCountPredicates"] == [{"grainId": 0, "op": "LessThan", "count": 4}],
          "Ising : Up bascule si moins de 4 voisins Up")
    check(second["agentCountPredicates"] == [{"grainId": 1, "op": "LessThan", "count": 4}],
          "Ising : Down bascule si moins de 4 voisins Down")
    check(not model.get("equationSystems") and not model.get("fields"),
          "Ising : automate d'agents pur")


def check_xy(data):
    model, simulation = data["model"], data["simulation"]
    check(simulation["settings"].get("size") == 60, "XY : grille 60x60")
    check(simulation["settings"].get("displayProperty") == "angle",
          "XY : propriété d'affichage angle")
    check(len(simulation["agents"]) == 3600 and set(simulation["agents"]) == {0},
          "XY : un spin par case")
    grain = model["grains"][0]
    check(grain["name"] == "Spin", "XY : type Spin")
    check(grain["properties"] == [{"name": "angle", "default": "0"}],
          "XY : propriété scalaire angle")
    behaviours = model["behaviours"]
    check(len(behaviours) == 1, "XY : une initialisation aléatoire")
    behaviour = behaviours[0]
    check(behaviour.get("formula") == "step==1", "XY : initialisation au premier pas")
    actions = behaviour.get("actions", "")
    check(actions.startswith('set("angle", 0, 0, rand("double","uniform"'),
          "XY : angle tiré uniformément")
    check(behaviour["mainReactiveId"] == 0 and behaviour["mainProductId"] == 0,
          "XY : Spin -> Spin conserve l'agent")
    systems = model["equationSystems"]
    check(len(systems) == 1, "XY : un système d'équations")
    system = systems[0]
    check(system["kind"] == "ode", "XY : relaxation par EDO")
    check(system["target"] == {"kind": "agent", "grain": 0, "properties": ["angle"]},
          "XY : EDO sur la propriété angle de Spin")
    check(system["dt"] == 0.1 and system.get("substeps", 1) == 1, "XY : dt 0.1")
    rate = system["equations"][0]["rate"]
    check(system["equations"][0]["state"] == "angle", "XY : état angle")
    check(rate.count('sin(get("angle",') == 8, "XY : couplage aux huit voisins")


def check_lattice_gas(data):
    model, simulation = data["model"], data["simulation"]
    check(simulation["settings"].get("size") == 80, "Gaz : grille 80x80")
    check(len(simulation["agents"]) == 6400, "Gaz : 6400 cases")
    check(simulation["agents"].count(0) == 1600, "Gaz : 1600 particules")
    check(len(model["grains"]) == 1 and model["grains"][0]["name"] == "Particle",
          "Gaz : un seul type de particule")
    behaviours = model["behaviours"]
    check(len(behaviours) == 4, "Gaz : quatre directions")
    check(all(b.get("probability") == 0.25 for b in behaviours),
          "Gaz : quatre directions équiprobables")
    check(all(b["mainReactiveId"] == 0 and b["mainProductId"] == 0 for b in behaviours),
          "Gaz : Particle -> Particle")
    actions = sorted(b.get("actions", "") for b in behaviours)
    check(actions == sorted([
        "Move(0, 0, 0, 1, 0)", "Move(0, 0, 0, -1, 0)",
        "Move(0, 0, 0, 0, -1)", "Move(0, 0, 0, 0, 1)",
    ]), f"Gaz : déplacements cardinaux, trouvé {actions}")
    check(not model.get("equationSystems") and not model.get("fields"),
          "Gaz : mécanique discrète pure")


def check_membrane(data):
    model, simulation = data["model"], data["simulation"]
    check(simulation["settings"].get("size") == 100, "Membrane : grille 100x100")
    check([f["name"] for f in model["fields"]] == ["u", "w"],
          "Membrane : déplacement u et vitesse w")
    check(model["fields"][1].get("opacity") == 40, "Membrane : vitesse semi-transparente")
    check(all(f.get("speed") == 0 and f.get("halfLife") == 0 for f in model["fields"]),
          "Membrane : pas de diffusion intégrée")
    systems = model["equationSystems"]
    check(len(systems) == 1, "Membrane : un système")
    system = systems[0]
    check(system["kind"] == "field", "Membrane : EDP")
    check(system["target"] == {"kind": "field", "fields": [0, 1]},
          "Membrane : cible u et w")
    check(system["dt"] == 0.1 and system.get("substeps") == 2,
          "Membrane : dt 0.1, deux sous-pas")
    check("0.5 +" in system["initial"]["u"] and system["initial"]["w"] == "0.5",
          "Membrane : conditions initiales autour de 0,5")
    rates = {e["state"]: e["rate"] for e in system["equations"]}
    check(rates["u"] == "0.1 * (w - 0.5)", "Membrane : du/dt = 0.1 (w - 0.5)")
    check(rates["w"] == "10 * laplacian(u) - 0.02 * (w - 0.5)",
          "Membrane : équation d'onde amortie")
    check(not model.get("behaviours"), "Membrane : EDP scalaire sans agents")


def main():
    if len(sys.argv) < 5:
        fail("arguments attendus : Ising_domains.nbd2 XY_spins.nbd2 Lattice_gas.nbd2 Membrane_wave.nbd2")
    check_ising(load(sys.argv[1]))
    check_xy(load(sys.argv[2]))
    check_lattice_gas(load(sys.argv[3]))
    check_membrane(load(sys.argv[4]))
    print("exemples magnétiques et mécaniques validés : Ising, XY, gaz sur réseau, membrane")


if __name__ == "__main__":
    main()
