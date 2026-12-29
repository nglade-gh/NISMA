#!/usr/bin/env python3
"""Génère un masque texte 5x7 et un script NISMA Brusselator confiné correspondant."""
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

script = f'''// Texte vivant — « Joyeux Noël » confiné dans un champ réaction-diffusion oscillant.
//
// Un masque statique `Mot` porte le texte (pixels 5x7, échelle 3). Un Brusselator
// (Prigogine & Lefever, J. Chem. Phys. 48, 1695, 1968) oscille dans les seules cases du
// masque ; le champ affiché `Texte` est l'activité U du Brusselator (0,65 ± fluctuations),
// ramenée à 0 hors du masque. Le motif de lettres reste donc lisible, tandis que des ondes
// et fluctuations internes parcourent les traits (régime oscillant supercritique, b = 2.5,
// a = 0.65 spatialement modulé de ±0.04 pour briser la synchronisation). La diffusion est
// faible (0.03 pour U, 0.01 pour V) pour que les traits de 3 cases conservent leur dynamique.
// Champs : Texte (id 0, affiché), Mot (id 1, masque), V (id 2, inhibiteur).
// Systèmes : EDP statique pour le masque (initial Mot = texte, d(Mot)/dt = 0) puis EDP du
// Brusselator (dt 0.2, 2 sous-pas) ; `initial` lit field(1) après l'initialisation du masque.
# declare
model "Texte vivant — Joyeux Noël" description "Brusselator oscillant confiné par un masque « Joyeux Noël » : lettres persistantes et fluctuations internes visibles"
grid {grid_w} {grid_h}
seed 1
field Texte [Gold] diff 0 life 0
field Mot [White] diff 0 life 0
field V [DodgerBlue] diff 0 life 0

# systems
system "Masque Joyeux Noël" edp euler dt 1 substeps 1 on field Mot
  initial Mot = ({expr}) ? 1 : 0
  d(Mot)/dt = 0

system "Brusselator confiné" edp euler dt 0.2 substeps 2 on fields Texte, V
  initial Texte = (field(1) > 0.5 ? (0.65 + 0.05 * sin(0.4 * x + 0.3 * y)) : 0)
  initial V = (field(1) > 0.5 ? (0.385 + 0.03 * cos(0.4 * x + 0.3 * y)) : 0)
  d(Texte)/dt = 0.03 * laplacian(Texte) + Mot * (0.65 + 0.04 * sin(0.25 * x + 0.2 * y) - 3.5 * Texte + 10 * Texte * Texte * V) - (1 - Mot) * 3 * Texte
  d(V)/dt = 0.01 * laplacian(V) + Mot * (0.25 * Texte - Texte * Texte * V) - (1 - Mot) * 3 * V
'''

out = Path(__file__).resolve().parents[2] / "NetBioDyn_Models" / "Projects" / "Texte_vivant" / "texte_vivant.ni"
out.write_text(script, encoding="utf-8")
print(f"écrit {out} ({grid_w}x{grid_h}, {len(runs)} segments de masque)")
