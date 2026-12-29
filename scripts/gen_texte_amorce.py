#!/usr/bin/env python3
"""Génère « Texte avec amorçage » : forçage du support sur les premiers pas, puis relâche."""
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

script = f'''// Texte avec amorçage — forçage du support sur les premiers pas, puis relâche.
//
// Pendant les 40 premiers pas (step < 40), le support `Mot` est tiré vers la forme cible
// par un terme de forçage 8*(Amorce - Mot) ; `Amorce` porte le pochoir du texte mais son
// équation le vide dès le pas 40 (d(Amorce)/dt = -2*Amorce), et le forçage s'arrête : plus
// aucun masque n'agit. Le support est ensuite maintenu par sa propre réaction-diffusion
// bistable (0.02*laplacian + Mot(1-Mot)(Mot-0.42)), et le Brusselator Texte/V continue de
// l'animer à l'intérieur des lettres.
// Au départ Mot vaut 0.5 partout (aucune forme) : c'est bien le forçage initial qui écrit
// le texte ; on contrôle ensuite que la forme tient sans forçage et sans pochoir actif.
# declare
model "Texte avec amorçage — Joyeux Noël" description "Le texte est forcé dans le support pendant 40 pas, puis le forçage est coupé : le support bistable maintient la forme et le Brusselator l'anime"
grid {grid_w} {grid_h}
seed 1
field Texte [Gold] diff 0 life 0
field Mot [White] diff 0 life 0
field V [DodgerBlue] diff 0 life 0
field Amorce [Grey] diff 0 life 0

# systems
system "Support : amorçage puis réaction-diffusion" edp euler dt 0.2 substeps 2 on fields Mot, Amorce
  initial Mot = 0.5
  initial Amorce = ({expr}) ? 1 : 0
  d(Mot)/dt = 0.02 * laplacian(Mot) + Mot * (1 - Mot) * (Mot - 0.42) + ((step < 40) ? 8 * (Amorce - Mot) : 0)
  d(Amorce)/dt = (step < 40) ? 0 : -2 * Amorce

system "Brusselator confiné" edp euler dt 0.2 substeps 2 on fields Texte, V
  initial Texte = (({expr}) ? (0.65 + 0.05 * sin(0.4 * x + 0.3 * y)) : 0)
  initial V = (({expr}) ? (0.385 + 0.03 * cos(0.4 * x + 0.3 * y)) : 0)
  d(Texte)/dt = 0.03 * laplacian(Texte) + Mot * (0.65 + 0.04 * sin(0.25 * x + 0.2 * y) - 3.5 * Texte + 10 * Texte * Texte * V) - (1 - Mot) * 3 * Texte
  d(V)/dt = 0.01 * laplacian(V) + Mot * (0.25 * Texte - Texte * Texte * V) - (1 - Mot) * 3 * V
'''
out = Path(__file__).resolve().parents[2] / "NetBioDyn_Models" / "Projects" / "Texte_amorce" / "texte_amorce.ni"
out.write_text(script, encoding="utf-8")
print(f"écrit {out} ({grid_w}x{grid_h}, {len(runs)} segments de masque)")
