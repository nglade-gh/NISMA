// Dictyostelium discoideum — agrégation hybride : oscillateur excitable par amibe + cAMP extracellulaire.
//
// Chaque amibe porte deux variables internes (activateur A, répresseur R) décrites par le
// circuit excitable de FitzHugh-Nagumo utilisé pour le réseau de signalisation de D. discoideum
// (Sgro et al., Mol. Syst. Biol. 11, 779, 2015 ; Noorbakhsh et al., Phys. Rev. E 91, 062711, 2015) :
//   dA/dt = A - A^3/3 - R + I(S) + bruit
//   dR/dt = eps * (A - gamma*R + C)
// avec la fonction de prétraitement logarithmique I(S) = a * ln(1 + S/K), le signal
// extracellulaire S (champ cAMP) et une sécrétion pulsatile des cellules actives (A > 0),
// un relargage basal et une dégradation extracellulaire. L'extension spatiale remplace le
// milieu bien agité par un champ diffusant (laplacien) ; la chimiotaxie discrète sur le
// gradient de cAMP et les amibes ponctuelles reprennent le couplage hybride de Savill &
// Hogeweg (J. Theor. Biol. 184, 229-235, 1997) et Martiel & Goldbeter (Biophys. J. 52,
// 807-828, 1987). Aucun champ pacemaker n'est imposé : les centres émetteurs émergent des
// amibes elles-mêmes.
//
// Paramètres adimensionnés : eps = 0.2, gamma = 0.5, C = 1, a = 0.058, K = 1e-5 (Sgro 2015 ;
// Noorbakhsh 2015). Le bruit gaussien est tiré par case à chaque sous-pas (amplitude 0.6 avec
// dt = 0.05, soit une intensité effective sigma ~ 0.6*sqrt(dt) ~ 0.13 par unité de temps,
// proche du sigma = 0.15 des articles). La concentration S est bornée dans [0,1] par le moteur :
// la dégradation J = 2, le relargage basal alpha0 = 0.15 par case occupée et la décharge
// pulsatile 0.5 par amibe active sont les paramètres de ce modèle grille (la valeur absolue de
// J n'est pas celle des expériences en suspension, seul le rapport source/J fixe le niveau
// de cAMP ; le choix de J = 2 garde Euler explicite stable à dt = 0.05).
// Les deux systèmes avancent de 0.4 unité de temps adimensionnée par pas de simulation
// (8 sous-pas de 0.05) ; un cycle de pulses dure environ 16 pas.
# declare
model "Dictyostelium — agrégation hybride (oscillateur FHN par amibe)" description "Chaque amibe est un oscillateur excitable qui sécrète du cAMP par pulses ; le cAMP extracellulaire diffuse et dégrade ; chimiotaxie discrète vers le gradient"
grid 80 80
update parallel
seed 1
property act double -1.3
property rep double -0.6
agent Amibe [Orange] with act -1.3, rep -0.6
field cAMP [HotPink] diff 0 life 0

# model
## chimiotaxie vers le gradient de cAMP (déplacement discret d'une case par pas)
Amibe -> Amibe when cAMP at (1, 0) > cAMP and cAMP at (1, 0) >= cAMP at (-1, 0) and cAMP at (1, 0) >= cAMP at (0, -1) and cAMP at (1, 0) >= cAMP at (0, 1) p 0.2 ; move right
Amibe -> Amibe when cAMP at (-1, 0) > cAMP and cAMP at (-1, 0) > cAMP at (1, 0) and cAMP at (-1, 0) >= cAMP at (0, -1) and cAMP at (-1, 0) >= cAMP at (0, 1) p 0.2 ; move left
Amibe -> Amibe when cAMP at (0, -1) > cAMP and cAMP at (0, -1) > cAMP at (1, 0) and cAMP at (0, -1) > cAMP at (-1, 0) and cAMP at (0, -1) >= cAMP at (0, 1) p 0.2 ; move up
Amibe -> Amibe when cAMP at (0, 1) > cAMP and cAMP at (0, 1) > cAMP at (1, 0) and cAMP at (0, 1) > cAMP at (-1, 0) and cAMP at (0, 1) > cAMP at (0, -1) p 0.2 ; move down

# systems
// Signal extracellulaire : diffusion + dégradation + sécrétion des amibes (basale et pulsatile)
system "cAMP extracellulaire" edp euler dt 0.05 substeps 8 on field cAMP
  initial cAMP = 0
  d(cAMP)/dt = 2 * laplacian(cAMP) - 2 * cAMP + (agent(x, y) >= 0 ? (0.15 + 0.5 * (get("act") > 0 ? 1 : 0)) : 0)

// Circuit excitable de chaque amibe : entrée logarithmique I(S) + bruit blanc gaussien
system "Oscillateur FHN des amibes" ode euler dt 0.05 substeps 8 on agent Amibe
  d(act)/dt = act - act * act * act / 3 - rep + 0.058 * ln(1 + field(0) / 0.00001) + 0.6 * rand("double", "gauss", 0, 1)
  d(rep)/dt = 0.2 * (act - 0.5 * rep + 1)

# start
1920 Amibe random
