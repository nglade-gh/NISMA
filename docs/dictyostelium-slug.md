# Dictyostelium hybride v2 — phase slug

Fichier livré : `NetBioDyn_Models/Dictyostelium_hybrid_v2_slug.nbd2`
(le fichier `Dictyostelium_hybrid_v2.nbd2` original n'est pas modifié).

## Principe

Le modèle reprend le Dictyostelium hybride v2 (grille 150×150, 3672 amibes, champs `cAMP` et
`devMap`, oscillateur FHN `act`/`rep`, chimiotaxie) et ajoute une **seconde phase multicellulaire**
déclenchée par un modificateur de simulation, puis une **troisième phase de culmination**.

1. **Phase 0 — agrégation** : comportements de chimiotaxie 0–3 actifs comme dans v2.
   Une nouvelle propriété `dens` est mise à jour par une EDO d'agent :
   `dens ← (count(0) + 1) / 9`, c'est-à-dire la densité locale d'amibes dans le voisinage 3×3.
   La mesure `Agregation` calcule la moyenne de `dens` sur toute la grille.
2. **Phase 1 — slug** : le modificateur `Passage en phase slug (agregation detectee)` déclenche
   quand `phase < 0.5` et `measure("Agregation", "densite") > get(P, "seuilAgreg")`.
   Il passe `phase` à 1, mémorise `slugStart = step`, désactive les comportements 0–3
   (chimiotaxie) et active les comportements 4–5 (migration).
3. **Phase 2 — culmination** : le modificateur `Culmination du slug` déclenche quand
   `phase` vaut 1 et `step > slugStart + dureeSlug`. Il passe `phase` à 2 et désactive la migration.

## Propriétés d'agent

- `dens` : densité locale (voisinage 3×3, bornée par la dynamique à `(count+1)/9`).
- `fate` : destin de différenciation, cible `1` (prestalk) à droite de l'axe `slugAx`,
  `2` (prespore) à gauche, `0` hors agrégat (`dens <= 0.30`).
- `stage` : stade affiché, cible `1`/`2` en phase slug, puis `3` (tige) pour `fate < 1.5`
  et `4` (spores) pour `fate > 1.5` en culmination. `displayProperty = "stage"`.

Les deux propriétés sont intégrées par une EDO d'agent à taux `0.8` :

```
fate_target  = gate_phase1 * gate_densite * (1 + 1 / (1 + e^((x - axe(t)) / 0.5)))
              + gate_phase2 * fate
stage_target = gate_phase1 * fate
              + gate_phase2 * gate_fate * (4 - 1 / (1 + e^((fate - 1.5) * 10)))
```

avec `axe(t) = slugAx + 0.05 * (step - slugStart)`, `gate_densite = min(1, max(0, (dens - 0.30) / 0.002))`
et `gate_fate = min(1, max(0, (fate - 0.30) / 0.40))`.
L'axe mobile accompagne la dérive du centre de gravité de l'agrégat : les étiquettes restent
spatialement ordonnées malgré les échanges de propriétés liés aux déplacements.

## Comportements de migration

- `Migration prestalk` (id 4, probabilité 0.80) : `phase == 1`, `fate < 1.5`, `dens > 0.30`,
  `x < 146`, action `Move(0, 0, 0, 1, 0)`.
- `Migration prespore` (id 5, probabilité 0.70) : même chose avec `fate > 1.5`.

## Variables globales réglables

| Variable | Défaut | Rôle |
|---|---:|---|
| `seuilAgreg` | `0.27` | seuil de la moyenne de `dens` déclenchant la phase slug |
| `dureeSlug` | `180` | durée de la phase slug en pas avant culmination |
| `slugAx` | `104` | position initiale de l'axe prestalk/prespore |
| `phase` | `0` | 0 agrégation, 1 slug, 2 culmination |
| `slugStart`, `culmStart` | `0` | pas de début de phase, renseignés par les modificateurs |

## Validation observée (JVM, 150×150, 3672 amibes)

- Diagnostic du modèle : aucun problème bloquant.
- Déclenchement de la phase slug vers le pas ~70 ; culmination vers le pas ~250.
- Phase slug : environ 900–1050 amibes `stage=1` (prestalk) et 500–650 `stage=2` (prespore),
  le reste restant non différencié ; le front prestalk se déplace vers +x
  (centre de gravité `preCx` d'environ 94 à 105–108 avant culmination).
- Culmination : environ 646 amibes `stage=3` (tige) et 711 `stage=4` (spores) à 360 pas,
  valeurs stables ; environ 3 % d'amibes restent dans un état frontière intermédiaire.

## Limites et pistes

- Modèle phénoménologique : le tri actif prestalk/prespore (différences d'adhésion et de
  motilité) n'est pas représenté ; la ségrégation spatiale est imposée par l'axe et la
  densité locale, pas par une séparation émergente des deux populations.
- La mesure `Agregation` est une moyenne globale de la densité locale ; un capteur circulaire
  centré sur l'agrégat principal serait plus sélectif si l'on veut un déclenchement strictement
  « au centre ».
- La migration est une dérive biaisée vers +x (`Move`), avec une vitesse moyenne dépendant de
  l'encombrement ; `slugAx` et la vitesse de l'axe (`0.05` par pas) sont à accorder si l'on
  change la taille de grille ou la durée de la phase slug.
- Les ondes cAMP et l'oscillateur FHN restent présents pendant la phase slug mais ne pilotent
  pas la motilité du slug dans cette version.

## Repères bibliographiques

- Aubry L., Firtel R. A., « Insights into morphogenesis from a simple developmental system »,
  *Nature Reviews Molecular Cell Biology*, 2004.
- Siegert F., Weijer C. J., « Three-dimensional scroll waves organize Dictyostelium slugs »,
  *PNAS*, 1992.
- Siegert F., Weijer C. J., « Spiral and concentric waves organize multicellular Dictyostelium
  mounds », *Current Biology*, 1995.
- Vasiev B., Weijer C. J., « Modeling chemotactic cell sorting during Dictyostelium discoideum
  mound formation », *Biophysical Journal*, 1999.
- Dormann D., Weijer C. J., « The control of chemotactic cell movement during Dictyostelium
  morphogenesis ».
- « Modelling of Dictyostelium discoideum slug migration », *Journal of Theoretical Biology*, 2003.
- Odell G. M., Bonner J. T., « Movement of the Dictyostelium discoideum slug », 1986.
