# Dictyostelium discoideum — modèle hybride à oscillateurs excito-secrétoires

Ce document accompagne `NISMA/scripts/dictyostelium_hybrid.ni` et le modèle compilé
`NetBioDyn_Models/Dictyostelium_hybrid.nbd2`. Il remplace l'ancienne version hybride
« EDP cAMP/réfractoriness + champ pacemaker imposé », qui ne donnait pas d'oscillation ni
d'émission pulsatile portée par les amibes.

## 1. Ce qui manquait dans l'ancien modèle

L'ancien modèle depuis `scripts/dictyostelium_hybrid.ni` (Savill & Hogeweg 1997 / Morpheus
M0034) écrivait une réaction de type excitable sur `cAMP` et `Refr` uniquement dans les cases
occupées, mais :

- deux disques `Pace` fixes imposaient les centres d'agrégation ;
- aucune amibe ne portait d'état interne excitable ni d'oscillation autonome ;
- la sécrétion n'était pas un événement pulsatile de chaque cellule, seulement un terme
  algébrique dépendant de `cAMP`.

Le nouveau modèle donne à **chaque amibe** un circuit excitable interne (activateur et
répresseur) avec entrée logarithmique du cAMP extracellulaire et bruit, et fait de la
sécrétion de cAMP un événement pulsatile de la cellule active. Aucun champ pacemaker n'est
imposé : les centres émetteurs et les pulses périodiques émergent du couplage entre cellules
et du milieu extracellulaire diffusant.

## 2. Équations

Pour chaque amibe $i$ :

$$
\begin{aligned}
\frac{dA_i}{dt} &= A_i - \frac{A_i^3}{3} - R_i + I(S_i) + \eta_i(t), \\
\frac{dR_i}{dt} &= \varepsilon\,(A_i - \gamma R_i + C),
\end{aligned}
$$

avec la fonction de prétraitement logarithmique (détection des changements de facteur du
cAMP extracellulaire) :

$$
I(S) = a\,\ln\!\left(1 + \frac{S}{K}\right).
$$

Pour le champ extracellulaire $S(x,y)$ (champ `cAMP`, borne $[0,1]$ dans le moteur) :

$$
\frac{\partial S}{\partial t} = D_s \nabla^2 S - J S
  + \mathbf{1}_{\text{case occupée}}\left[
      \alpha_0 + \rho\,\Theta(A_i)
    \right],
$$

où $\Theta(A_i)=1$ si $A_i>0$ (cellule en décharge) et $0$ sinon. Le terme
$\alpha_0$ est le relargage basal ; le terme $\rho\,\Theta(A_i)$ est la décharge pulsatile
d'une amibe active. Les amibes se déplacent ensuite vers la plus forte concentration de cAMP
parmi leurs quatre voisins (quatre règles de chimiotaxie discrète, probabilité 0.2 par
direction, une case par pas).

## 3. Paramètres et origine

| Paramètre | Valeur | Origine / justification |
|---|---|---|
| $\varepsilon$ | 0.2 | Sgro et al. (2015), Noorbakhsh et al. (2015) |
| $\gamma$ | 0.5 | idem |
| $C$ | 1 | idem |
| $a$ | 0.058 | module logarithmique, idem |
| $K$ | $10^{-5}$ | idem |
| amplitude du bruit | 0.6 par sous-pas ($dt=0.05$) | $\sigma_{\text{eff}}\approx 0.6\sqrt{dt}\approx 0.13$ par unité de temps, proche de $\sigma=0.15$ des articles |
| $D_s$ | 2 (pas de grille 1) | extension spatiale ; $D_s\,dt=0.1<0.25$ pour Euler explicite |
| $J$ | 2 | dégradation du champ borné $[0,1]$ ; $J\,dt=0.1$, stable |
| $\alpha_0$ | 0.15 | relargage basal par case occupée ; fixe le niveau de repos $S_0\approx\alpha_0\rho/J$ |
| $\rho$ | 0.5 par amibe active | décharge pulsatile pendant la phase $A_i>0$ |
| grille | 80 × 80, 1920 amibes | densité locale initiale $\approx 0.30$ |
| intégration | Euler explicite, $dt=0.05$, 8 sous-pas | 0.4 unité de temps adimensionnée par pas de simulation |

Les valeurs absolues de $J$, $\alpha_0$ et $\rho$ sont adaptées au champ borné $[0,1]$ et au
pas de grille : seul le rapport source/dégradation fixe le niveau de cAMP, et le choix
$J=2$ garde l'Euler explicite stable à $dt=0.05$. Le circuit FHN, la fonction $I(S)$ et les
constantes $\varepsilon,\gamma,C,a,K$ sont ceux des articles.

## 4. Vérification dans le moteur NF (24 décembre 2026)

Modèle compilé par NISMA puis chargé par un test JVM éphémère dans
`NetBioDyn_Forever` (test supprimé après contrôle) :

- diagnostic du modèle : vide ;
- 400 pas de simulation : premier pulse coordonné avec 1920 amibes actives, puis
  **23 pulses** détectés entre les pas 67 et 387, d'intervalle **exactement 16 pas** ;
- à l'issue des 400 pas : `cAMP` max 0.126, moyenne 0.0253 ; 3–5 % des amibes actives
  en régime pulsatile (contre 100 % au premier pulse synchronisé) ;
- agrégation : densité locale moyenne (paires occupées / amibes) **0.290 → 0.487**
  (mesurée sur les paires cardinales adjacentes), les 1920 amibes restent présentes ;
- durée du test : environ 50 s (JVM, grille 80 × 80).

Le test de structure `NISMA_Lang/tests/verify_dictyostelium.py` contrôle en plus le schéma
produit (cibles, équations, options, comportements de chimiotaxie).

## 5. Limites

- Le modèle est adimensionné et borné : $S$ est normalisé dans $[0,1]$ ; il ne prédit pas de
  concentrations absolues en µM.
- La chimiotaxie est discrète (une case par pas) et ne décrit ni les streams multicellulaires
  ni la montée en mound.
- La dégradation extracellulaire est un terme linéaire global ($-JS$), sans champ de
  phosphodiestérase explicite.
- Le bruit est un bruit blanc gaussien par case et par sous-pas ; à graine fixée le modèle est
  reproductible, mais la période et l'instant des pulses dépendent de la graine.
- Le premier pulse est synchronisé dans tout le domaine (état initial homogène + bruit) ;
  l'activité pulsatile entretenue qui suit est, elle, hétérogène et émergente.

## 6. Bibliographie

1. J.-L. Martiel, A. Goldbeter. *A model based on receptor desensitization for cyclic AMP
   signaling in Dictyostelium cells.* Biophysical Journal **52**(5), 807–828 (1987).
   doi:10.1016/S0006-3495(87)83275-7.
2. N. J. Savill, P. Hogeweg. *Modelling morphogenesis: from single cells to crawling slugs.*
   Journal of Theoretical Biology **184**(3), 229–235 (1997). doi:10.1006/jtbi.1996.0237.
3. A. E. Sgro, D. J. Schwab, J. Noorbakhsh, T. Mestler, P. Mehta, T. Gregor.
   *From intracellular signaling to population oscillations: bridging size- and time-scales
   in collective behavior.* Molecular Systems Biology **11**(1), 779 (2015).
   doi:10.15252/msb.20145352.
4. J. Noorbakhsh, D. J. Schwab, A. E. Sgro, T. Gregor, P. Mehta.
   *Modeling oscillations and spiral waves in Dictyostelium populations.* Physical Review E
   **91**, 062711 (2015). doi:10.1103/PhysRevE.91.062711.
5. F. Rost, A. Quintero, M. Myllykoski, A. Igolkina, A. Rohde O'Sullivan Freltoft, N. Dixit.
   *Morphogenesis and dynamics of multicellular systems* (implémentation Morpheus du modèle
   Savill & Hogeweg). ECMI Newsletter **52** (2012).
