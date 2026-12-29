#!/usr/bin/env python3
"""Vérifie le modèle compilé depuis NetBioDyn_Models/Projects/TuringMachine/turing.ni.

Machine de Turing : bande non torique (parois fermées) d'agents Bande (un seul type,
propriété booléenne valeur), tête Tete (propriété texte etat : "a", "b", "c", "d"),
règles dans le bloc machine (mouvements right et left), règle de départ qui tire la
bande au hasard avec rand, et modificateur qui éteint le bloc puis se désactive lui-même
(Set(M, 0, OFF)) quand la variable globale fini passe à true. Programme : réunir tous les
TRUE à gauche.

Usage : python3 verify_turing.py <turing.nbd2>
"""

import json
import random
import sys

WIDTH = 24
TRUE_P = 0.4


def fail(message):
    print("ECHEC :", message)
    sys.exit(1)


def check(condition, message):
    if not condition:
        fail(message)


def simulate(tape, max_steps=5000):
    """Miroir indépendant des règles du script (machine/2 à machine/9).

    tape : liste de booléens. La tête part en x = 0 avec etat "a". Chaque pas, une
    seule règle s'applique (prédicats exclusifs), la tête se déplace à droite ou à
    gauche sans sortir de [0, 23]. Rend (tape finale, pas, état final).
    """
    tape = tape[:]
    x, etat = 0, "a"
    for step in range(1, max_steps + 1):
        swap = x > 0 and not tape[x - 1] and tape[x]
        if etat in ("a", "b"):
            if x == 0:
                x += 1
                continue
            if swap:
                tape[x - 1], tape[x] = True, False
                if x < WIDTH - 1:
                    etat, x = "b", x + 1
                else:
                    etat, x = "c", x - 1
                continue
            # pas d'échange sur cette paire
            if x < WIDTH - 1:
                x += 1
            elif etat == "b":
                etat, x = "c", x - 1
            else:
                return tape, step, "d"
        elif etat == "c":
            if x > 0:
                x -= 1
            else:
                etat, x = "a", 1
        else:
            return tape, step, etat
    return tape, max_steps, etat


def main():
    if len(sys.argv) < 2:
        fail("argument attendu : modèle .nbd2 compilé depuis NetBioDyn_Models/Projects/TuringMachine/turing.ni")
    data = json.load(open(sys.argv[1], encoding="utf-8"))
    model = data["model"]
    simulation = data["simulation"]

    check(model.get("updatePlan") == "Sequential", "plan de mise à jour séquentiel")
    check(simulation.get("width") == WIDTH and simulation.get("height") == 3,
          "grille 24 x 3 (width/height explicites)")

    grains = {g["name"]: g for g in model["grains"]}
    check(set(grains) == {"Bande", "Tete"},
          "deux types seulement : Bande (bande) et Tete")
    bande = {p["name"]: p for p in grains["Bande"]["properties"]}
    check(bande["valeur"].get("type") == "bool" and bande["valeur"].get("default") == "false",
          "Bande.valeur : bool par défaut false")
    tete = {p["name"]: p for p in grains["Tete"]["properties"]}
    check(tete["etat"].get("type") == "string" and tete["etat"].get("default") == "a",
          "Tete.etat : texte, état initial a")
    for name in ("Bande", "Tete"):
        walls = grains[name]["boundaryConditions"]
        check(not any(walls.get(side) for side in ("left", "right", "top", "bottom")),
              f"{name} : parois fermées (non torique)")
    tete_id = grains["Tete"]["id"]
    bande_id = grains["Bande"].get("id", 0)

    variables = {v["name"]: v for v in model.get("variables", [])}
    check(variables["fini"].get("type") == "bool" and variables["fini"].get("value") == "false",
          "variable fini bool false")

    behaviours = {b["name"]: b for b in model["behaviours"]}
    check(len(behaviours) == 9, f"9 comportements attendus, trouvé {len(behaviours)}")
    check(set(behaviours) == {"depart/1"} | {f"machine/{i}" for i in range(2, 10)},
          "bloc depart/1 et bloc machine/2..9")

    depart = behaviours["depart/1"]
    check(depart["formula"] == "step==1", "depart/1 : limité au premier pas")
    check(depart.get("actions") == 'set("valeur", 0, 0, rand("bool","bernoulli",0.4))',
          "depart/1 : tirage aléatoire de valeur par rand (aucune case fixée en dur)")

    expected = {
        "machine/2": ('((get("etat")=="a") || (get("etat")=="b")) && (x==0)',
                      "Move(%d, 0, 0, 1, 0)" % tete_id),
        "machine/3": ('((get("etat")=="a") || (get("etat")=="b")) && (x>0) && (x<23) && '
                      '(get("valeur", -1, 1)==false) && (get("valeur", 0, 1)==true)',
                      'set("etat", 0, 0, "b"); set("valeur", -1, 1, true); '
                      'set("valeur", 0, 1, false); Move(%d, 0, 0, 1, 0)' % tete_id),
        "machine/4": ('((get("etat")=="a") || (get("etat")=="b")) && (x>0) && (x<23) && '
                      '((get("valeur", -1, 1)==true) || (get("valeur", 0, 1)==false))',
                      "Move(%d, 0, 0, 1, 0)" % tete_id),
        "machine/5": ('((get("etat")=="a") || (get("etat")=="b")) && (x==23) && '
                      '(get("valeur", -1, 1)==false) && (get("valeur", 0, 1)==true)',
                      'set("etat", 0, 0, "c"); set("valeur", -1, 1, true); '
                      'set("valeur", 0, 1, false); Move(%d, 0, 0, -1, 0)' % tete_id),
        "machine/6": ('(get("etat")=="b") && (x==23) && '
                      '((get("valeur", -1, 1)==true) || (get("valeur", 0, 1)==false))',
                      'set("etat", 0, 0, "c"); Move(%d, 0, 0, -1, 0)' % tete_id),
        "machine/7": ('(get("etat")=="a") && (x==23) && '
                      '((get("valeur", -1, 1)==true) || (get("valeur", 0, 1)==false))',
                      'set("etat", 0, 0, "d"); set(P, "fini", true)'),
        "machine/8": ('(get("etat")=="c") && (x>0)',
                      "Move(%d, 0, 0, -1, 0)" % tete_id),
        "machine/9": ('(get("etat")=="c") && (x==0)',
                      'set("etat", 0, 0, "a"); Move(%d, 0, 0, 1, 0)' % tete_id),
    }
    for name, (formula, actions) in expected.items():
        b = behaviours[name]
        check(b["formula"] == formula, f"{name} : condition inattendue : {b['formula']}")
        check(b.get("actions") == actions, f"{name} : actions inattendues : {b.get('actions')}")
        check(b.get("mainReactiveId") == tete_id and b.get("mainProductId") == tete_id,
              f"{name} : comportement de la tête sur elle-même")
    check(any("Move(%d, 0, 0, 1, 0)" % tete_id in b.get("actions", "") for b in behaviours.values())
          and any("Move(%d, 0, 0, -1, 0)" % tete_id in b.get("actions", "")
                  for b in behaviours.values()),
          "mouvements explicites à droite et à gauche")

    modifiers = model["modifiers"]
    check(len(modifiers) == 1, "un modificateur")
    mod = modifiers[0]
    check(mod["formula"] == 'get(P, "fini")==true', "le modificateur guette fini")
    check(mod.get("id", 0) == 0, "le modificateur porte l'id 0")
    expected_off = "; ".join(f"Set(B, {i}, OFF)" for i in range(1, 9)) + "; Set(M, 0, OFF)"
    check(mod["actions"] == expected_off,
          "le modificateur éteint les 8 comportements du bloc machine puis se désactive (Set(M, 0, OFF))")

    agents = simulation["agents"]
    row0 = agents[0:WIDTH]
    row1 = agents[WIDTH:2 * WIDTH]
    check(agents[0] == tete_id and row0.count(-1) == WIDTH - 1,
          "une seule tête, en (0, 0)")
    check(all(a == bande_id for a in row1),
          "la ligne y = 1 est entièrement Bande : un seul type d'agent de bande")

    # le programme rassemble les TRUE à gauche, sans en perdre ni en créer
    rng = random.Random(7)
    for trial in range(50):
        tape = [rng.random() < TRUE_P for _ in range(WIDTH)]
        trues = sum(tape)
        final, steps, etat = simulate(tape)
        check(sum(final) == trues, f"essai {trial} : nombre de TRUE conservé")
        check(final == [True] * trues + [False] * (WIDTH - trues),
              f"essai {trial} : tous les TRUE réunis à gauche")
        check(etat == "d", f"essai {trial} : état terminal d")

    print(f"turing : bande non torique d'un seul type, tête à 4 états, "
          f"8 règles aux mouvements gauche/droite, initialisation par rand, "
          f"modificateur sur fini qui s'éteint lui-même vérifiés (50 tirages aléatoires convergent à gauche)")


if __name__ == "__main__":
    main()
