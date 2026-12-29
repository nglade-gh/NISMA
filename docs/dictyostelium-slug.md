# Dictyostelium hybride v2 — phase slug auto-organisée

Fichier livré : `NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2_slug/Dictyostelium_hybrid_v2_slug.nbd2` (le modèle original
`Dictyostelium_hybrid_v2.nbd2` n'est pas modifié). Test : `DictyosteliumSlugModelTest.kt`.

## 1. Principe

Le modèle reprend le Dictyostelium hybride v2 (grille 150 × 150, 3672 amibes, champs `cAMP` et
`devMap`, oscillateur FHN `act`/`rep`, chimiotaxie sur quatre voisins) et lui ajoute une **phase
multicellulaire différenciée** qui **émerge** de l'agrégation, sans aucune horloge de phase et sans
direction privilégiée :

1. **Phase 0 — agrégation.** Les comportements de chimiotaxie 0–3 de v2 sont actifs. Une EDO
   d'agent calcule la densité locale 3×3 `dens`, une seconde en calcule l'intégrale lente `agg`
   (constante de temps ≈ 400 pas) qui filtre les oscillations cAMP.
2. **Phase 1 — slug.** Déclenchée par le **seul** franchissement de `mean(agg) > seuilAgreg`
   (modificateur 0). Le destin se différencie à partir de la densité locale : cœur dense → prestalk
   (1), couronne → prespore (2), hors agrégat → 0 ; `stage` suit `fate`. Le cœur prestalk devient un
   **pacemaker** (biais de l'oscillateur FHN) : l'agrégation se poursuit et la densité continue de
   monter.
3. **Phase 2 — culmination.** Déclenchée par `mean(agg) > seuilCulm` (modificateur 1, seuil plus
   élevé). Les amibes différenciées passent en tige (3) ou spores (4) et tous les comportements de
   déplacement sont éteints (`Set(B, 0..7, OFF)`).

Aucun déclencheur ne contient `step`, `dureeSlug`, `slugStart`, `culmStart`, `slugAx`, ni de
comparaison sur `x`/`y` : les deux modificateurs lisent uniquement `measure("Agregation", "densite")`.

## 2. Propriétés d'agent et variables

| Nom | Type | Défaut | Rôle |
|---|---|---|---|
| `dens` | réel | 0.17 | densité locale 3×3, `(count(0) + 1) / 9` |
| `agg` | réel | 0.17 | densité locale intégrée lentement, `agg' = (dens − agg) × 0.0025` |
| `fate` | réel | 0 | destin : 0 indifférencié, 1 prestalk, 2 prespore |
| `stage` | réel | 0 | stade affiché : 1/2 en phase slug, 3 tige, 4 spores (`displayProperty = "stage"`) |

| Variable globale | Défaut | Rôle |
|---|---:|---|
| `phase` | 0 | 0 agrégation, 1 slug, 2 culmination |
| `seuilAgreg` | 0.293 | seuil de `mean(agg)` déclenchant la phase slug |
| `seuilCulm` | 0.330 | seuil de `mean(agg)` déclenchant la culmination |

## 3. Équations

EDO d'agent (Euler explicite, `dt = 1`, un sous-pas) :

```
dens  ← dens + ((count(0) + 1) / 9 − dens)
agg   ← agg  + ((dens − agg) × 0.0025)

p1 = phase        (0 ≤ phase ≤ 1)        p2 = phase − 1   (0 ≤ p2 ≤ 1)
dense_gate = min(1, max(0, (dens − 0.32) / 0.01))
core_score = 1 / (1 + e^((0.50 − dens) / 0.03))
fate_target  = p1 × dense_gate × (2 − core_score) + p2 × fate
stage_target = p1 × fate + p2 × min(1, max(0, (fate − 0.30) / 0.40)) × (4 − 1 / (1 + e^((fate − 1.5) × 10)))
fate  ← fate  + (fate_target  − fate)  × 0.8
stage ← stage + (stage_target − stage) × 0.8
```

Biais pacemaker du cœur prestalk dans l'oscillateur FHN de v2 :

```
dA/dt = A − A³/3 − R + max(0.1, 1 + 4 (devMap − 0.5)) × 0.5 ln(1 + S/0.02)
        + 0.6 × G(fate)        G(fate) = min(1, max(0, 2 (fate − 0.5))) × min(1, max(0, 2 (1.5 − fate)))
```

`G` vaut 1 pour `fate = 1` (prestalk) et 0 ailleurs : le cœur prestalk s'excite spontanément et
redevient la source des vagues de cAMP, ce qui prolonge l'agrégation pendant la phase slug. Le
terme est symétrique en espace : il ne privilégie aucune direction.

## 4. Comportements et mesure

- 0–3 : chimiotaxie v2 d'origine (`p = 0.08`), le long du gradient de cAMP, condition `rep <= 0`.
- 4–7 : même action `Move` et même condition de gradient, réservée aux prestalk
  (`0.5 < fate < 1.5`), `p = 0.12` (mobilité accrue, sans direction fixe).
- Mesure `Agregation` (rectangle pleine grille) : `densite = mean(agg)` (utilisée par les
  modificateurs), `densiteLocale = mean(dens)` (diagnostic).

## 5. Validation dans le moteur NF

Course longue de **3200 pas** (sonde JVM temporaire, 150 × 150, 3672 amibes, supprimée depuis) ;
diagnostic du modèle vide ; les 3672 amibes sont conservées.

| Pas | phase | `mean(dens)` | `mean(agg)` | prestalk | prespore | tige | spores |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 0 | 0 | 0.170 | 0.170 | 0 | 0 | 0 | 0 |
| 900 | 0 | 0.316 | 0.287 | 0 | 0 | 0 | 0 |
| 1000 | 1 | 0.325 | 0.295 | 643 | 1433 | 0 | 0 |
| 1500 | 1 | 0.326 | 0.314 | 697 | 1387 | 0 | 0 |
| 1900 | 1 | 0.343 | 0.329 | 767 | 1433 | 0 | 0 |
| 2000 | 2 | 0.349 | 0.333 | 36 | 0 | 729 | 1454 |
| 3200 | 2 | 0.349 | 0.348 | 36 | 0 | 729 | 1454 |

- **Phase slug** : déclenchée entre 900 et 1000 pas, uniquement par `mean(agg)` (0.293).
- **Culmination** : déclenchée entre 1900 et 2000 pas, uniquement par `mean(agg)` (0.330).
- `cAMP` reste borné (`max` 0.7–1.0) ; le champ et l'oscillateur FHN continuent de fonctionner
  après la culmination, seuls les déplacements sont éteints.
- En phase slug, la densité locale moyenne continue de monter (0.325 → 0.343) grâce au pacemaker
  prestalk : l'agrégation se poursuit réellement pendant la phase slug.
- Différenciation : la proportion prestalk/prespore tend vers ~35 % / 65 % ; le cœur dense est
  majoritairement prestalk ; la couronne est prespore.
- Le test `DictyosteliumSlugModelTest` vérifie la structure (aucun `step`/`dureeSlug`/`slugAx`/`x`
  dans les déclencheurs), l'absence de déclenchement précoce en 40 pas et la différenciation à
  seuil abaissé en 80 pas (paire processus JVM, ~30 s).

### Ce qui a été essayé pour la migration collective

Toutes les variantes suivantes ont été testées par course JVM 150 × 150 (phase slug forcée dès le
pas 1) avec suivi de l'agrégat le plus gros (centroïde, taille, déplacement par fenêtre de 25 pas)
et n'ont montré **aucune translation cohérente** de l'agrégat (centroïde stationnaire à ±2 cases,
oscillation sans direction persistante) :

1. pacemaker prestalk seul (biais FHN 0.6) ;
2. + marche aléatoire des prestalk (4 directions, p = 0.05) ;
3. chimiotaxie renforcée (`p = 0.20`) ;
4. source de cAMP continue dans le cœur prestalk (0.4) + chimiotaxie prestalk désactivée ou
   renforcée (p = 0.30) ;
5. destin verrouillé (hystérésis) ou recalculé à chaque pas.

Cause structurelle : dans ce moteur, un agent ne se déplace que vers une case **vide** (ou échange
sa place avec un agent de même type), et il n'y a ni adhésion ni pression. Un agrégat compact ne
peut donc pas être poussé ; la chimiotaxie vers un organisateur interne ne fait que le compacter.
La migration d'un agrégat exigerait un signal situé **devant** l'agrégat (comme la pointe du slug
réel, qui est à l'avant du corps et émet les vagues vers l'arrière : Vasiev & Weijer 2003), ou une
adhésion/pression absente du moteur actuel. Le modèle livré se limite donc à ce qui émerge
réellement : différenciation et tri spatial auto-organisés, déclenchés par la densité.

## 6. Limites

- **Pas de migration collective** de l'agrégat (voir §5) : le slug se différencie et se trie
  spatialement, il ne se translate pas. C'est une limite du moteur (exclusion stérique sans
  adhésion ni pression) plus qu'un réglage de paramètres.
- La densité globale sature (≈ 0.34–0.35) : les deux seuils sont proches du plateau, donc
  sensibles à un changement de dynamique d'agrégation. Les valeurs 0.293 / 0.330 sont celles
  mesurées sur le modèle livré.
- Le moteur donne des trajectoires très légèrement différentes d'une exécution à l'autre
  (parallélisme) : sur trois courses de 150 × 150, la phase slug est déclenchée entre ~950 et
  ~1100 pas et la culmination entre ~1900 et ~2000 pas. La marge reste suffisante (seuil de
  phase slug à ~0.01 sous la saturation de la phase 0, seuil de culmination à ~0.02–0.03 sous le
  plateau final).
- Le déclenchement est une mesure globale (`mean(agg)` sur toute la grille) : il ne détecte pas un
  agrégat particulier mais la progression moyenne de l'agrégation.
- Modèle phénoménologique : le tri prestalk/prespore est piloté par la densité locale, pas par une
  différence réelle de propriétés d'adhésion ou de chimiotaxie entre les deux types (la
  chimiotaxie prestalk accrue est un empirical ajout).
- Les concentrations restent adimensionnées et bornées dans `[0, 1]`.

## 7. Repères bibliographiques

- Siegert F., Weijer C. J. (1992). Three-dimensional scroll waves organize *Dictyostelium* slugs.
  *PNAS* 89(14), 6433–6437. doi:10.1073/pnas.89.14.6433
- Siegert F., Weijer C. J. (1995). Spiral and concentric waves organize multicellular *Dictyostelium*
  mounds. *Current Biology* 5(8), 937–943.
- Dormann D., Vasiev B., Weijer C. J. (1998). Propagating waves control *Dictyostelium discoideum*
  morphogenesis. *Biophysical Chemistry* 72(1–2), 21–35.
- Dormann D., Vasiev B., Weijer C. J. (2001). The control of chemotactic cell movement during
  *Dictyostelium* morphogenesis. *Phil. Trans. R. Soc. Lond. B* 356(1413), 983–991.
- Vasiev B., Weijer C. J. (1999). Modeling chemotactic cell sorting during *Dictyostelium
  discoideum* mound formation. *Biophysical Journal* 76(2), 595–605.
- Vasiev B., Weijer C. J. (2003). Modelling of *Dictyostelium discoideum* slug migration.
  *Journal of Theoretical Biology* 223(3), 347–359. doi:10.1016/S0022-5193(03)00103-6
- Weijer C. J. (2004). *Dictyostelium* morphogenesis. *Current Opinion in Genetics & Development*
  14(4), 392–398.
- Gross J. D. (1994). Developmental decisions in *Dictyostelium discoideum*. *Microbiological
  Reviews* 58(3), 330–351.
- Loomis W. F. (1998). Role of PKA in the timing of developmental events in *Dictyostelium* cells.
  *Microbiology and Molecular Biology Reviews* 62(3), 684–694.
- Savill N. J., Hogeweg P. (1997). Modelling morphogenesis: from single cells to crawling slugs.
  *Journal of Theoretical Biology* 184(3), 229–235.

Ce que ces travaux établissent et qui a guidé les choix du modèle :

- les vagues de cAMP sont engendrées par une sécrétion périodique, relayées et adaptées, et les
  cellules remontent le gradient sur le front montant puis s'arrêtent quand il redescend
  (Dormann, Vasiev & Weijer 1998) → condition `rep <= 0` de la chimiotaxie ;
- le slug est organisé par une vague de type scroll et sa progression est produite par des vagues
  initiées à la pointe et propageant le mouvement vers l'arrière (Siegert & Weijer 1992 ;
  Vasiev & Weijer 2003) → biais pacemaker du cœur prestalk, sans direction imposée ;
- le tri prestalk/prespore résulte d'une chimiotaxie et d'une excitabilité différentielles
  (Vasiev & Weijer 1999 ; Weijer 2004) → chimiotaxie prestalk accrue ;
- la proportion prespore/prestalk est de l'ordre de 70–80 % / 20–30 % (Gross 1994) → ordre de
  grandeur observé (~65 % / 35 %) ;
- la culmination et la différenciation terminale (tige, spores) sont réglées par la voie PKA
  (Loomis 1998) → phase 2 déclenchée par un second seuil de densité, puis tige/spores.
