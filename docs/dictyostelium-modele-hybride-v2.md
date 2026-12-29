# Dictyostelium discoideum — modèle hybride, version 2 (zoom spatial, dx = 0.5)

Ce document accompagne `NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2/dictyostelium_hybrid_v2.ni` et le modèle compilé
`NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2/Dictyostelium_hybrid_v2.nbd2`. Il conserve la mécanique de la version 1
(`NetBioDyn_Models/Projects/Dictyostelium_hybrid/dictyostelium_hybrid.ni`, documentée dans `docs/dictyostelium-modele-hybride.md`)
mais change le **pas spatial de la grille** pour zoomer sur une région de la simulation de
référence.

## 1. Principe du zoom

| | Version 1 (référence) | Version 2 (zoom) |
|---|---:|---:|
| grille | 80 × 80 | 100 × 100 |
| pas spatial `dx` | 1 | **0.5** |
| étendue physique | 80 × 80 | 50 × 50 (fenêtre `[12, 62] × [6, 56]`) |
| densité physique | 0.6 amibe / unité² | 0.6 amibe / unité² (conservée) |
| nombre d'amibes | 3840 | **1500** |
| occupation des cases | 60 % | **15 %** |

La grille garde une résolution voisine de 100 × 100, mais chaque case représente deux fois moins
de longueur physique : le même champ de 100 × 100 cases couvre un domaine 2× plus petit. À
densité physique égale, le nombre d'amibes est divisé par 4 et l'occupation des cases par 4
(15 %), ce qui laisse les amibes individuelles et leurs déplacements lisibles à l'écran.

La fenêtre zoomée est centrée sur les deux structures de la carte développementale de la
version 1 : l'amas avancé et l'îlot moins excitable.

## 2. Rescaling des équations

Avec `dx = 0.5` (`dx² = 0.25`), les termes de l'EDP sont transformés pour conserver la même
physique dans les unités de la version 1 :

- **diffusion** : le laplacien discret est en cases, donc
  `D_lattice = D_phys / dx² = 3 / 0.25 = 12` ;
- **dégradation membranaire locale** et **sécrétion par case occupée** : ce sont des quantités
  par unité d'aire, multipliées par `1/dx² = 4` → `0.8` et `0.2 + 4.0 * Θ(act)` ;
- **dégradation libre** `-2 * cAMP` : déjà par unité de volume, inchangée ;
- **EDO FHN** `act`, `rep` : locale à l'amibe, le temps physique est inchangé
  (`dt = 0.05`, 8 sous-pas = 0.4 par pas) ;
- **chimiotaxie** : pour conserver la vitesse physique, la probabilité est divisée par `dx`
  (`0.04 / 0.5 = 0.08`) ; un déplacement reste d'une case fine (0.5 unité physique).

Équations écrites dans la version 2 :

$$
\frac{\partial S}{\partial t}
= 12\,\Delta_{\text{grille}} S - 2S
  - 0.8\,S\,\mathbf{1}_{\text{occupée}}
  + \mathbf{1}_{\text{occupée}}\left[0.2 + 4.0\,\Theta(A_i)\right],
$$

et pour chaque amibe, inchangé :

$$
\begin{aligned}
\frac{dA_i}{dt} &= A_i - \frac{A_i^3}{3} - R_i
  + \max\!\left(0.1,\; 1 + 4\,(D(x_i,y_i) - 0.5)\right)\,
    0.5\ln\!\left(1 + \frac{S_i}{0.02}\right), \\
\frac{dR_i}{dt} &= 0.2\,(A_i - 0.5 R_i + 1).
\end{aligned}
$$

La carte `devMap` est la même fonction physique, exprimée dans les coordonnées de la grille
zoomée : amas avancé en `(30.4, 48.8)` de rayon 19.2 cases (soit `(27.2, 30.4)` et 9.6 unités
de référence), îlot moins excitable en `(68.8, 52.0)` de rayon 17.6 cases (soit `(46.4, 32)`
et 8.8 unités de référence), avec le même bruit de ±0.025 par case.

## 3. Intégration

| Paramètre | Valeur | Contrainte |
|---|---|---|
| EDP cAMP | `dt = 0.016`, 25 sous-pas soit 0.4 par pas | stabilité explicite 5 points : `D_lattice·dt = 12 × 0.016 = 0.192 < 0.25` |
| ODE FHN | `dt = 0.05`, 8 sous-pas soit 0.4 par pas | inchangé |
| chimiotaxie | `p = 0.08` par pas et par direction, `rep <= 0` | vitesse physique conservée (`p·dx = 0.04`) |

## 4. Validation dans le moteur NF

Modèle compilé par NISMA, chargé par une sonde JVM temporaire dans `NetBioDyn_Forever` (sonde
supprimée après contrôle) :

- diagnostic : vide ; les **1500 amibes** sont conservées sur 800 pas ;
- `devMap` reste dans `[0.13, 0.97]` ;
- activité : 15.2 % d'amibes actives au pas 100, 27.8 % au pas 200, 30.9 % au pas 400,
  23.0 % au pas 500, 38.2 % au pas 700 ; `cAMP` max 0.51–0.74 ;
- migration : **48 à 64 déplacements chimiotactiques par pas** (≈ 3–4 % des amibes par pas),
  distance moyenne à l'amas avancé 37.8 → 37.0 cases sur 800 pas ; la variance du nombre
  d'amibes par fenêtre 5×5 passe de 3.87 à 5.18 (agrégation plus lente qu'en v1, cohérente avec
  une densité physique identique mais une résolution plus fine) ;
- débit JVM observé : environ **50 ms/pas** contre ~23 ms/pas pour la v1 (EDP à 25 sous-pas au
  lieu de 8 sur 100 × 100 cases).
- navigateur (Chromium, import du `.nbd2` dans NF) : le modèle se charge (100 × 100, 1500
  amibes, quatre comportements à 0.080), la course démarre sans erreur de journal (~8 pas/s
  mesurés pendant l'essai) ;
- `NISMA_Lang/tests/verify_dictyostelium_v2.py` vérifie la structure et les coefficients
  rescaleés ; `dotnet build NISMA.sln` reste sans erreur.

## 5. Limites

- Le domaine physique est plus petit : les bords de la fenêtre zoomée ne reproduisent pas les
  bords de la grille 80 × 80 originale ; les structures restent loin des bords.
- La densité d'occupation est volontairement basse (15 %) : l'agrégation est plus lente et la
  variance 5×5 plus faible qu'en v1 ; c'est le prix d'une observation claire des amibes.
- Les concentrations restent adimensionnées et bornées dans `[0, 1]` ; les termes locaux plus
  forts près d'une amibe rapprochent localement `cAMP` du plafond (max observé 0.74).
- Même mécanisme biologique que la v1 : FHN par amibe, `devMap` statique, sécrétion pulsatile,
  chimiotaxie sur le front montant (`rep <= 0`) ; références dans
  `docs/dictyostelium-modele-hybride.md`.
