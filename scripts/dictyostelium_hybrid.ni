// Dictyostelium discoideum — agrégation hybride EDP + amibes.
// D'après Savill & Hogeweg (1997) / Morpheus M0034, notebook 14.
// EDP : cAMP extracellulaire, réfractoriness (décalée pour rester dans [0,1]),
// et champ fixe des cellules pacemaker. Les amibes sont des agents discrets.
# declare
model "Dictyostelium — agrégation hybride" description "EDP cAMP + réfractoriness + amibes discrètes : chimiotaxie sur le gradient de cAMP"
grid 100 100
update parallel
seed 1
agent Amibe [Orange]
field cAMP [HotPink] diff 0 life 0
field Refr [DodgerBlue] diff 0 life 0
field Pace [Gold] diff 0 life 0

# model
## chimiotaxie
Amibe -> Amibe when cAMP at (1, 0) > cAMP and cAMP at (1, 0) >= cAMP at (-1, 0) and cAMP at (1, 0) >= cAMP at (0, -1) and cAMP at (1, 0) >= cAMP at (0, 1) p 0.2 ; move right
Amibe -> Amibe when cAMP at (-1, 0) > cAMP and cAMP at (-1, 0) > cAMP at (1, 0) and cAMP at (-1, 0) >= cAMP at (0, -1) and cAMP at (-1, 0) >= cAMP at (0, 1) p 0.2 ; move left
Amibe -> Amibe when cAMP at (0, -1) > cAMP and cAMP at (0, -1) > cAMP at (1, 0) and cAMP at (0, -1) > cAMP at (-1, 0) and cAMP at (0, -1) >= cAMP at (0, 1) p 0.2 ; move up
Amibe -> Amibe when cAMP at (0, 1) > cAMP and cAMP at (0, 1) > cAMP at (1, 0) and cAMP at (0, 1) > cAMP at (-1, 0) and cAMP at (0, 1) > cAMP at (0, -1) p 0.2 ; move down

# systems
system "Dictyostelium (cAMP, réfractaire, pacemakers)" edp euler dt 0.025 substeps 2 on fields cAMP, Refr, Pace
  initial cAMP = 0
  initial Refr = 0.125
  initial Pace = (((x - 50) * (x - 50) + (y - 50) * (y - 50) < 9) ? 0.5 : (((x - 25) * (x - 25) + (y - 30) * (y - 30) < 9) ? 0.5 : 0))
  d(cAMP)/dt = 0.0625 * laplacian(cAMP) + ((agent(x, y) >= 0) ? 1 : 0) * (0.5 - ((cAMP < 0.0065) ? 20 * cAMP : ((cAMP < 0.841) ? 0.15 - 3 * cAMP : 15 * (cAMP - 1))) - 4 * Refr)
  d(Refr)/dt = ((agent(x, y) >= 0) ? 1 : 0) * ((cAMP < 0.0065) ? 0.5 : ((cAMP < 0.841) ? 0.0589 : 0.5)) * (0.875 * cAMP - 0.25 * Pace + 0.125 - Refr)
  d(Pace)/dt = 0

# start
3000 Amibe random
