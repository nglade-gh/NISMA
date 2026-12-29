#!/usr/bin/env python3
"""Génère le modèle « Texte auto-entretenu sans masque ni agent » (oscillateur à deux champs)."""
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

script = f'''// Texte auto-entretenu sans masque ni agent — « Joyeux Noël » comme domaine oscillant.
//
// Deux champs seulement, tous deux dynamiques : Texte (U, affiché) et V (inhibiteur).
// C'est un Brusselator à autocatalyse seuillée (le terme d'alimentation a est remplacé par
// a*U²/(U²+K²)) : l'état U=V=0 est stable (le fond reste noir) tandis que la phase non nulle
// donne un cycle limite autour de U~0.65, V~0.385 (a=0.65, b=2.5 : b > 1+a²). Les lettres
// initialisées dans cette phase oscillent donc par elles-mêmes, sans masque, sans support
// séparé et sans agent : la forme est portée par le champ oscillant lui-même. Elle reste
// localisée (le seuil K empêche l'invasion du fond), fluctue fortement (U varie ~0.28-0.62
// dans le texte) et le fond reste à 0. Diffusion faible (0.008 pour U, 0.005 pour V) pour que
// les traits de 3 cases conservent leur forme (aire ~87 % de l'initiale après 300 pas).
# declare
model "Texte auto-entretenu sans masque — Joyeux Noël" description "Deux champs réaction-diffusion seulement : « Joyeux Noël » est un domaine oscillant auto-entretenu, sans masque ni agent"
grid {grid_w} {grid_h}
seed 1
field Texte [Gold] diff 0 life 0
field V [DodgerBlue] diff 0 life 0

# systems
system "Brusselator autocatalytique localisé" edp euler dt 0.2 substeps 2 on fields Texte, V
  initial Texte = (({expr}) ? (0.65 + 0.05 * sin(0.4 * x + 0.3 * y)) : 0)
  initial V = (({expr}) ? (0.385 + 0.03 * cos(0.4 * x + 0.3 * y)) : 0)
  d(Texte)/dt = 0.008 * laplacian(Texte) + 0.65 * Texte * Texte / (Texte * Texte + 0.0064) - 3.5 * Texte + 10 * Texte * Texte * V
  d(V)/dt = 0.005 * laplacian(V) + 0.25 * Texte - Texte * Texte * V
'''
out = Path(__file__).resolve().parents[2] / "NetBioDyn_Models" / "Projects" / "Texte_sans_masque" / "texte_sans_masque.ni"
out.write_text(script, encoding="utf-8")
print(f"écrit {out} ({grid_w}x{grid_h}, {len(runs)} segments de masque)")
