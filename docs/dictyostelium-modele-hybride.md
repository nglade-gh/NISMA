# Dictyostelium discoideum — centres pulsatiles, relais, spirales et agrégation

Ce document accompagne `NetBioDyn_Models/Projects/Dictyostelium_hybrid/dictyostelium_hybrid.ni` et le modèle compilé
`NetBioDyn_Models/Projects/Dictyostelium_hybrid/Dictyostelium_hybrid.nbd2`. La variante zoomée `dx = 0.5` est décrite dans
`docs/dictyostelium-modele-hybride-v2.md` (`NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2/dictyostelium_hybrid_v2.ni`,
`NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2/Dictyostelium_hybrid_v2.nbd2`). La version 1 décrite ici remplace le modèle
précédent, qui donnait surtout une agrégation globale par un oscillateur FHN homogène bruité,
sans centres pulsatiles localisés ni spirales stables.

## 1. Mécanisme biologique représenté

Chez *D. discoideum*, après carence, les amibes deviennent excitables au cAMP : une cellule
activée synthétise et sécrète un pulse de cAMP, les cellules voisines le relayent (boucle
positive récepteur–adénylate cyclase) puis entrent en phase réfractaire (désensibilisation du
récepteur, dégradation par phosphodiestérase). La réponse peut être oscillatoire dans les
régions où les cellules sont les plus avancées dans leur développement, excitable ailleurs.

Le modèle est hybride :
- **chaque amibe** porte un oscillateur excitable FitzHugh-Nagumo (`act`, `rep`) avec une
  entrée logarithmique du cAMP extracellulaire (Noorbakhsh et al. 2015 ; Sgro et al. 2015) ;
- **un champ extracellulaire** `cAMP` diffuse et est dégradé ; la sécrétion est un événement
  pulsatile de la cellule active (`act > 0`) ;
- **une carte statique** `devMap` (second champ, invisible) représente l'hétérogénéité
  développementale initiale : un amas d'amibes plus avancées (gain d'excitabilité plus élevé)
  et un îlot moins excitable. Cette désynchronisation est le mécanisme invoqué par Lauzeral,
  Halloy & Goldbeter (1997) pour l'apparition spontanée de spirales : des cellules
  simultanément excitables, oscillantes et moins excitables cassent les fronts concentriques,
  dont les extrémités s'enroulent en spirale ;
- **la chimiotaxie** est discrète, lente (probabilité 0.04 par pas et par direction) et
  restreinte au front montant du cAMP (`rep <= 0`), ce qui évite le paradoxe du dos de l'onde
  (Vidal-Henriquez & Gholami 2018).

Aucun champ pacemaker ni sécrétion imposée n'est utilisé : les centres pulsatile émergent du
couplage entre les amibes et le cAMP extracellulaire.

## 2. Équations

Pour chaque amibe $i$ :

$$
\begin{aligned}
\frac{dA_i}{dt} &= A_i - \frac{A_i^3}{3} - R_i
  + \max\!\left(0.1,\; 1 + 4\,(D(x_i,y_i) - 0.5)\right)\,
    0.5\ln\!\left(1 + \frac{S_i}{0.02}\right), \\
\frac{dR_i}{dt} &= 0.2\,(A_i - 0.5 R_i + 1).
\end{aligned}
$$

Pour le champ extracellulaire $S = $ `cAMP` :

$$
\frac{\partial S}{\partial t} =
  3\nabla^2 S - 2S - 0.2\,S\,\mathbf{1}_{\text{occupée}}
  + \mathbf{1}_{\text{occupée}}\left[0.05 + 1.0\,\Theta(A_i)\right],
$$

où $\Theta(A_i)=1$ si $A_i>0$ (cellule en décharge) et $0$ sinon. Le terme $-0.2S$ sur les cases
occupées représente la phosphodiestérase membranaire ; il évite l'emballement du cAMP dans les
amas denses (Vidal-Henriquez & Gholami 2018).

La carte développementale statique `devMap` vaut initialement :

$$
D(x,y) = 0.5
 + 0.45\max\!\left(0,1-\frac{(x-27.2)^2+(y-30.4)^2}{9.6^2}\right)
 - 0.35\max\!\left(0,1-\frac{(x-46.4)^2+(y-32)^2}{8.8^2}\right)
 + 0.05\,\xi,
$$

avec $\xi\sim U(-0.5,0.5)$ par case ; `d(devMap)/dt = 0`. L'amas avancé est centré en
$(27.2,30.4)$, l'îlot moins excitable en $(46.4,32)$ sur la grille $80\times80$.

## 3. Paramètres et intégration

| Paramètre | Valeur | Rôle / justification |
|---|---|---|
| grille | 80 × 80, 3840 amibes | densité 0.6, au-dessus du seuil de percolation pour le relais |
| `act`, `rep` initiaux | -1.3, -0.6 | état de repos de l'oscillateur FHN |
| $\varepsilon$, $\gamma$, $C$ | 0.2, 0.5, 1 | circuit FHN (Noorbakhsh et al. 2015 ; Sgro et al. 2015) |
| préprocessing | $0.5\ln(1+S/0.02)$ | module logarithmique renormalisé sur le champ borné $[0,1]$ |
| gain développemental | $\max(0.1, 1+4(D-0.5))$ | hétérogénéité entre amibes avancées / retardataires |
| diffusion cAMP | 3 (pas de grille) | propagation de proche en proche ; $D\,dt=0.15<0.25$ |
| dégradation libre / membranaire | 2 / 0.2 | dégradation extracellulaire et phosphodiestérase locale |
| sécrétion | 0.05 basale + 1.0 si $A>0$ | pulse de cAMP par amibe activée |
| chimiotaxie | p = 0.04, `rep <= 0` | migration lente vers le gradient, front montant seulement |
| intégration | Euler explicite, dt = 0.05, 8 sous-pas | 0.4 unité de temps par pas de simulation ; stabilité vérifiée |

## 4. Vérification dans le moteur NF (28 décembre 2026)

Modèle compilé par NISMA puis chargé par une sonde JVM éphémère dans
`NetBioDyn_Forever` (sonde supprimée après contrôle) :

- diagnostic du modèle : vide ;
- 1000 pas joués : les 3840 amibes sont conservées ; `devMap` reste dans [0.14, 0.96] ;
- activité : 2.1 % d'amibes actives au pas 100, 24.6 % au pas 200, 30.9 % au pas 400,
  28.4 % au pas 600, 33.0 % au pas 1000 ; `cAMP` max 0.33–0.46 ;
- cohérence spatiale : fronts successifs visibles ; capture au pas 200 = centre + anneau
  concentrique, puis bras spiralés aux pas 600–800 autour de l'îlot moins excitable ;
- agrégation : variance du nombre d'amibes dans une fenêtre 5×5 de **5.59** au pas 1 à
  **7.19** au pas 100, **12.17** au pas 500 et **22.62** au pas 1000 ; les amibes se
  concentrent autour du centre pulsatile ;
- `NISMA_Lang/tests/verify_dictyostelium.py` contrôle la structure du modèle (deux champs,
  deux systèmes, GRADIENT/relais, probabilité 0.04, condition `rep <= 0`, cibles, etc.).

## 5. Limites

- Modèle adimensionné et borné ($S\in[0,1]$) ; les concentrations ne sont pas en µM.
- Une seule amibe par case (le moteur NetBioDyn ne superpose pas les agents) ; la densité
  locale d'amibes est donc plafonnée à 1 par case.
- `devMap` est une carte spatiale statique du champ, pas une propriété portée par chaque
  amibe : un amibe qui migre vers une autre zone lit le gain de sa nouvelle position. Le
  déplacement étant lent (p = 0.04), l'effet reste faible sur 1000 pas.
- La position de l'amas avancé et celle de l'îlot moins excitable sont fixées par les
  conditions initiales (hétérogénéité développementale), avec un bruit de ±0.025 ; aucune
  nouvelle nucléation aléatoire de centre n'est ajoutée en cours de simulation.
- Pas de représentation explicite des streams multicellulaires ni de la montée en mound ;
  la chimiotaxie est un pas discret par case.
- Le bruit n'est présent que dans la carte initiale ; la dynamique est déterministe à graine
  fixée (`seed 1`).

## 6. Bibliographie

1. J.-L. Martiel, A. Goldbeter. *A model based on receptor desensitization for cyclic AMP
   signaling in Dictyostelium cells.* Biophysical Journal **52**(5), 807–828 (1987).
   doi:10.1016/S0006-3495(87)83275-7.
2. A. E. Sgro, D. J. Schwab, J. Noorbakhsh, T. Mestler, P. Mehta, T. Gregor. *From
   intracellular signaling to population oscillations: bridging size- and time-scales in
   collective behavior.* Molecular Systems Biology **11**(1), 779 (2015).
   doi:10.15252/msb.20145352.
3. J. Noorbakhsh, D. J. Schwab, A. E. Sgro, T. Gregor, P. Mehta. *Modeling oscillations
   and spiral waves in Dictyostelium populations.* Physical Review E **91**, 062711 (2015).
   doi:10.1103/PhysRevE.91.062711.
4. J. Lauzeral, J. Halloy, A. Goldbeter. *Desynchronization of cells on the developmental path
   triggers the formation of spiral waves of cAMP during Dictyostelium aggregation.*
   PNAS **94**(17), 9153–9158 (1997). doi:10.1073/pnas.94.17.9153.
5. T. Gregor, K. Fujimoto, N. Masaki, S. Sawai. *The onset of collective behavior in social
   amoebae.* Science **328**(5981), 1021–1025 (2010). doi:10.1126/science.1183415.
6. E. Vidal-Henriquez, A. Gholami. *Spontaneous center formation in Dictyostelium
   discoideum.* arXiv:1812.08061 (2018) — centres dans les zones de densité élevée, relais
   dans les zones de faible densité, spirales après rupture des fronts, chimiotaxie sur le
   front montant, phosphodiestérase membranaire.
7. N. J. Savill, P. Hogeweg. *Modelling morphogenesis: from single cells to crawling slugs.*
   Journal of Theoretical Biology **184**(3), 229–235 (1997). doi:10.1006/jtbi.1996.0237.
8. J. J. Tyson, K. A. Alexander, V. Manoranjan, J. D. Murray. *Spiral waves of cyclic AMP in
   a model of slime mold aggregation.* Physica D **34**, 193–207 (1989).
