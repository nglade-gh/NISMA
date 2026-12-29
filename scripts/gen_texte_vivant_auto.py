#!/usr/bin/env python3
"""Génère le modèle « Texte vivant auto-entretenu » (support bistable + Brusselator)."""
from pathlib import Path

GLYPHS = {
    "J": ["00111","00001","00001","00001","10001","10001","01110"],
    "o": ["00000","00000","01110","10001","10001","10001","01110"],
    "y": ["00000","10001","10001","01111","00001","00001","01110"],
    "e": ["00000","00000","01110","10001","11111","10000","01110"],
    "u": ["00000","00000","10001","10001","10001","10001","01111"],
    "x": ["00000","00000","10001","01010","00100","01010","10001"],
    "N": ["10001","11001","10101","10011","10001","10001","10001"],
    "l": ["00100","00100","00100","00100","00100","00100","00110"],
    "ë": ["01010","00000","01110","10001","11111","10000","01110"],
    " ": ["000","000","000","000","000","000","000"],
}
TEXT = "Joyeux Noël"
SCALE = 3
MARGIN_X = 4
MARGIN_Y = 5

rows = []
for gy in range(7):
    line = ""
    for ch in TEXT:
        line += GLYPHS[ch][gy] + "0"
    rows.append(line)
width = len(rows[0])
height = len(rows) * SCALE + 2 * MARGIN_Y
grid_w = width * SCALE + 2 * MARGIN_X
grid_h = height

runs = []
for gy, row in enumerate(rows):
    for suby in range(SCALE):
        y = MARGIN_Y + gy * SCALE + suby
        x = MARGIN_X
        while x < MARGIN_X + width * SCALE:
            col = (x - MARGIN_X) // SCALE
            if row[col] == "1":
                start = x
                while x < MARGIN_X + width * SCALE:
                    c = (x - MARGIN_X) // SCALE
                    if row[c] != "1":
                        break
                    x += 1
                runs.append((start, x - 1, y))
            else:
                x += 1

by_y = {}
for a, b, y in runs:
    by_y.setdefault(y, []).append(f"(x>={a} && x<={b})")
row_terms = [f"(y=={y} && (" + " || ".join(rs) + "))" for y, rs in sorted(by_y.items())]
expr = " || ".join(row_terms)

script = f'''// Texte vivant auto-entretenu — « Joyeux Noël » porté par un support bistable.
//
// Contrairement à `texte_vivant.ni` (masque `Mot` figé à d(Mot)/dt = 0), le support `Mot`
// évolue ici par une réaction-diffusion bistable auto-entretenue :
//   d(Mot)/dt = 0.02 * laplacian(Mot) + Mot * (1 - Mot) * (Mot - 0.42)
// Le texte initial y est un état attracteur : les fronts se stabilisent, un trou ou une
// rainure se referme (vérifié : cellule retirée du masque, 0 -> 1 en 150 pas) et le fond
// reste noir. Aucun masque figé, donc : la forme se maintient par sa propre dynamique.
// Le champ affiché `Texte` reste l'activité U d'un Brusselator oscillant dans les cellules
// du support (a = 0.65 ± 0.04, b = 2.5, Du = 0.03, Dv = 0.01) : fluctuations internes
// visibles. Champs : Texte (id 0), Mot (id 1, support bistable), V (id 2, inhibiteur).
# declare
model "Texte vivant auto-entretenu — Joyeux Noël" description "Support bistable réaction-diffusion auto-entretenu portant « Joyeux Noël », animé par un Brusselator oscillant ; sans masque figé"
grid {grid_w} {grid_h}
seed 1
field Texte [Gold] diff 0 life 0
field Mot [White] diff 0 life 0
field V [DodgerBlue] diff 0 life 0

# systems
system "Support bistable auto-entretenu" edp euler dt 0.2 substeps 2 on field Mot
  initial Mot = ({expr}) ? 1 : 0
  d(Mot)/dt = 0.02 * laplacian(Mot) + Mot * (1 - Mot) * (Mot - 0.42)

system "Brusselator confiné" edp euler dt 0.2 substeps 2 on fields Texte, V
  initial Texte = (field(1) > 0.5 ? (0.65 + 0.05 * sin(0.4 * x + 0.3 * y)) : 0)
  initial V = (field(1) > 0.5 ? (0.385 + 0.03 * cos(0.4 * x + 0.3 * y)) : 0)
  d(Texte)/dt = 0.03 * laplacian(Texte) + Mot * (0.65 + 0.04 * sin(0.25 * x + 0.2 * y) - 3.5 * Texte + 10 * Texte * Texte * V) - (1 - Mot) * 3 * Texte
  d(V)/dt = 0.01 * laplacian(V) + Mot * (0.25 * Texte - Texte * Texte * V) - (1 - Mot) * 3 * V
'''
out = Path(__file__).resolve().parents[2] / "NetBioDyn_Models" / "Projects" / "Texte_vivant_auto" / "texte_vivant_auto.ni"
out.write_text(script, encoding="utf-8")
print(f"écrit {out} ({grid_w}x{grid_h}, {len(runs)} segments de masque)")
