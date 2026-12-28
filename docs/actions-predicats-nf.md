# Actions, méta-actions et prédicats de NetBioDyn Forever face à NISMA

Inventaire fait le 18 décembre 2026 sur l'arbre de `NetBioDyn_Forever` (`main` = `fde3d791`) :
`core/src/commonMain/kotlin/com/centyllion/model/actions.kt` (table `actionArities`,
`availableActions`, `availableGridCommands`, `isMetaAction`),
`core/src/commonMain/kotlin/com/centyllion/model/evaluator.kt` (fonctions dynamiques, tests
d'état, prédicats d'ensemble), `core/src/commonMain/kotlin/com/centyllion/expression/Stdlib.kt`
(fonctions). Côté NISMA : `NISMA_Lang/{Parser,Compiler}.cs`, `LANGAGE.md` §8, §8bis, §9 et §14.

NISMA a deux niveaux :

- le **niveau naturel**, seul documenté ici comme « sucre » (`finds`, `set`, `move`…) ;
- le **niveau mécanique** (`LANGAGE.md` §14) : `formula "…"` et `actions "…"` reçoivent le texte
  Centyllion tel quel, et `grid W x H agents "…"` la grille. **Tout ce que comprend NF y passe** :
  aucune action ni fonction n'est inexprimable, la colonne « mécanique » le dit sans détour.

Statut : **naturel** = écriture NISMA dédiée ; **mécanique** = pas de sucre, texte NF recopié
dans `formula`/`actions`; **absent** = ni l'un ni l'autre (aucun cas restant).

## 1. Actions de comportement (NF `parseActionFormula(allowMeta = false)`)

| NF | NISMA naturel | Statut |
|---|---|---|
| `set(P, nom, valeur)` | `set(P, nom, valeur)` | naturel |
| `set("prop", adresse, valeur)` | `set PROP VALEUR`, `set PROP at (dx, dy) VALEUR` (adresse `reactive` = la case de l'agent, `at (dx,dy)` = un voisin, ±1) | naturel pour ces deux adresses ; `product(n)` / `created(n)` : mécanique |
| `copy`, `transfer`, `add`, `sub` entre deux adresses | — | mécanique (`copy("poids", reactive(2), product(1))`…) |
| `Move(grain, dx1, dy1, dx2, dy2)` | `move right|left|up|down` = `Move(id, 0, 0, ±1/0)` | naturel pour ce cas ; autre grain ou autre déplacement : mécanique |
| `SetField(field, dx, dy, valeur)` | `set CHAMP VALEUR` (case courante, valeur numérique) | naturel pour ce cas ; offset ou expression : mécanique |
| `AddField(field, dx, dy, delta)` | — | mécanique |
| `ClearField(field, dx, dy)` | — | mécanique |
| `AddProduct(grain, dx, dy)` | — | mécanique |
| `AddProduct(grain, N)` | — | mécanique |
| `Remove(grain, dx, dy)` | — | mécanique |
| `Pause()` | `pause` | naturel |
| `Pause(durée)` | — | mécanique |
| `RunOneStep`, `RunNStep(n)`, `Rewind`, `Restart` | — | mécanique (méta-actions, modificateurs) |
| `Capture()` | `capture` | naturel |
| `WriteExport(id)` | — | mécanique |
| `Set(B, id, ON\|OFF)` | `activate BLOC` / `deactivate BLOC` (tous les comportements du bloc `##`) | naturel par bloc ; id isolé : mécanique |
| `Set(M\|F\|S\|G\|X, id, ON\|OFF)` | — | mécanique |
| `SetBoundary(A\|B\|F, [id,] L\|R\|U\|D, N\|T\|D[, valeur])` | — | mécanique |
| `SetGeometryBoundary(G, id, champ, mode[, valeur])` | — | mécanique |
| `AddAgent(rect, id, grain, N, x1, y1, x2, y2)` | `add N AGENT in square (x1,y1)-(x2,y2) [outline]` | naturel ; `outline` = `fill false` |
| `AddAgent(circle\|line\|point, …)` | `add N AGENT in circle …`, `add N AGENT on line …`, `add AGENT at (x,y)` | naturel |
| `EraseAgent(rect\|circle\|line\|point, …)` | `erase AGENT in rect|circle … [outline]`, `on line`, `at (x,y)` ; `erase all AGENT`, `erase agents in …` | naturel |
| `EraseAgent(world, id, grain)` | `erase AGENT`, `erase AGENT everywhere`, `erase all AGENT` | naturel |
| `SetField(shape, champ, …)` / `AddField(shape, …)` / `EraseField(shape, …)` / `FillField(champ, x, y, …)` (méta-actions, modificateur) | `set|add|erase field CHAMP forme … options`, `fill field CHAMP at (x,y) …`, `erase field all`, `clear field CHAMP` | naturel (voir `LANGAGE.md` §8ter) |
| `AddSensor`, `EraseSensor`, `SelectSensor`, `CopySensor`, `CutSensor`, `EraseSelectionSensor`, `FlushSelectionSensor`, `UnselectSensor`, `PasteSensor`, `PasteAndFlushSensor`, `AsAgent` | — | mécanique |
| Commandes de grille (`Show`, `Hide`, `Select`, `Cut`, `Copy`, `EraseSelection`, `Paste`, `FlushSelection`, `Unselect`, `PasteAndFlush`, `Rotate`, `FlipX`, `FlipY`, `AllowToricSelection`, `AllowOverwriting`) | — | mécanique |

Rappels de sémantique NF que le traducteur NISMA respecte :

- une action de comportement agit sur la case du comportement : `move right` émet
  `Move(id, 0, 0, 1, 0)`, `set valeur at (0, 1) true` émet `set("valeur", 0, 1, true)`;
- les offsets sont bornés à −1..1 ; NF enroule les décalages (`offsetIndex`), d'où le bornage
  `x`/`y` dans les conditions d'un modèle à parois fermées ;
- `set PROP at (dx, dy) VALEUR` accepte un littéral du type, une expression numérique sur la
  même propriété et un `rand(...)` du bon type ; les adresses `reactive`/`product`/`created`
  sont hors du niveau naturel.

## 2. Prédicats et conditions

| NF (formule) | NISMA naturel | Statut |
|---|---|---|
| `count(id)`, `count({ids})`, `finds` | `finds 3 Cell`, `finds Cell < 2`, `finds Cell`, `finds any` | naturel |
| `hasOnly({…})` | `finds only Cell, Virus` | naturel |
| `onAgent(id, dx, dy)`, `onAgent({ids})`, `onAgent({ids}, dx, dy)`, `hasAnyOf`, `hasAllOf`, `hasExactly` | — | mécanique |
| `countEmpty()` | `finds nothing` couvre « aucun voisin occupé » ; le compte exact | naturel pour ce cas ; nombre exact : mécanique |
| `count(id, x, y)`, `count({ids}, x, y)` | — | mécanique |
| `field(id)`, `field(id, dx, dy)` | `IL2 > 1`, `IL2 in near > 0.2` | naturel |
| `field(id, x, y)` absolu (modificateur, export) | — | mécanique |
| `age(n)`, `age(dx, dy)`, `ageAt(x, y)` | `age > 10` (âge de l'agent) ; les autres formes : mécanique | naturel pour `age` de l'agent / un bornage simple ; le reste mécanique |
| `x`, `y`, `z`, `current`, `step` | `x`, `y`, `z`, `step`, `at step N` | naturel (comportements ; `x/y/z` refusés en condition de modificateur) |
| `get(P, nom)` | `get(P, nom)` (comparé à nombre, booléen, texte) | naturel |
| `get("prop")`, `get("prop", dx, dy)` | `PROP op VALEUR`, `PROP at (dx, dy) op VALEUR`, `is`, `is not` | naturel |
| `get("prop", reactive(n))`, `product(n)`, `created(n)` | — | mécanique |
| `measure(id, "propriété")` | — | mécanique (dans `# exports`, `measure`/`measure_property` existent en colonnes) |
| `IsActive`, `IsBehaviourActive`, `IsModifierActive`, `IsVisible`, `IsToricSelectionOn`, `IsOverwritingOn`, `GetBoundaryType`, `GetBoundaryValue` | — | mécanique (modificateurs seulement) |
| `count(id)` / `count({ids})` global, `count(-1)` global (export) | colonnes `agent_count` / `total_agents` de `# exports` ; formule : mécanique | naturel par les colonnes d'export |
| `rand(...)` | `set PROP rand(...)` (bool, int, double, string) | naturel comme valeur de `set PROP`; ailleurs : mécanique |
| `not`, `and`, `or`, `xor`, `!`, `&&`, `\|\|` | `not`/`!`, `and`/`&&`, `or`/`\|\|` ; `xor` : mécanique | naturel sauf `xor` |
| `+ - * / // % ^`, ternaire `a ? b : c`, comparaisons | comparaisons simples et connecteurs dans les conditions ; arithmétique : mécanique | partiel |
| `abs cos sin tan asin acos atan floor ceil round ln log min max pi e` | — | mécanique |
| `length`, `subStr`, `extract`, `insert`, `asNumeric`, `as.numeric` | — | mécanique |
| `add`, `dot`, `cross`, `det`, `inverse`, `transpose`, `elementAt` (vecteurs, matrices) | — | mécanique |
| littéraux vecteur/matrice dans `# variables` et les propriétés | `[a, b]`/`(a, b)`, `[[a, b], [c, d]]`/`((a, b), (c, d))` | naturel |

## 3. Opérations de modèle

| NF | NISMA naturel |
|---|---|
| `produces` / `absorbs` / `lets` | `A produces F v`, `A absorbs F v`, `A lets F v` |
| `spawns`, `dies`, `A -> B`, `neighbour A -> B` | mêmes formes (`reacts into` accepté) |
| `boundaryConditions` d'un agent | attribut `walls` (quatre parois fermées) |
| `updatePlan` | `update parallel` / `update sequential` |
| `seed` | `seed N` |
| `variables` (typées, matrices) | `# variables`, `variable NOM TYPE VALEUR` |
| `measures`, `geometries`, `exports` | `# measures`, `# geometries`, `# exports` |
| `agents` de la simulation | `# start` : `N Agent random`, `Agent in (x,y)`, `Agent in rect (x1,y1)-(x2,y2)` ; grille complète : niveau mécanique |

## 4. Ce que le niveau naturel ne couvre pas encore

Liste fermée, chacune écrivable dès aujourd'hui en `formula "…"` / `actions "…"` (§14) :

1. `copy`/`transfer`/`add`/`sub` de propriétés entre adresses, et `set` sur `product(n)`/`created(n)`.
2. `AddProduct`, `Remove`, et les actions de cellule `AddField`/`ClearField`/`SetField` hors du cas
   `set CHAMP valeur` (les méta-actions de champ `SetField`/`AddField`/`EraseField`/`FillField`
   sont, elles, couvertes par le naturel §8ter).
3. Les méta-actions de forme `AddAgent`/`EraseAgent` sont couvertes par le naturel (formes,
   `outline`) ; les options `size`/`hardness` des agents n'existent pas.
4. Toutes les méta-actions de capteurs et de grille (`Select`, `Copy`, `Cut`, `Paste`,
   `SetBoundary`, …), `WriteExport`, `Pause(durée)`, `RunOneStep`, `RunNStep`, `Rewind`, `Restart`.
5. `Set(M|F|S|G|X, id, ON|OFF)` par identifiant isolé.
6. Prédicats `onAgent`, `hasAnyOf`/`hasAllOf`/`hasExactly`, `count(id, x, y)`, `countEmpty()`
   au nombre exact, `age(n)`, `age(dx, dy)`, `ageAt(x, y)`, `agent(x, y)`, `measure(...)`,
   les tests d'état `IsActive`/`IsVisible`/`GetBoundaryType`… ; le comptage global passe par
   `count(id)` / `count({ids})` / `count(-1)`.
7. Arithmétique dans les conditions naturelles, `xor`, fonctions mathématiques, de texte,
   vectorielles et matricielles.

## 5. Ce que la machine de Turing a demandé et qui manquait

- Lire une propriété d'un voisin dans une condition : `PROP at (dx, dy) op VALEUR`
  (`valeur at (-1, 1) is false`), avec `is`/`is not` ; `x`/`y` comparables.
- Écrire une propriété de l'agent ou d'un voisin : `set PROP [at (dx, dy)] VALEUR`.
- Déplacer l'agent du comportement : `move right|left|up|down`.
- Un tirage aléatoire par case dans une valeur de propriété : `set valeur rand("bool",
  "bernoulli", 0.4)`.
- Remplir une bande entière en une instruction : `Bande in rect (0, 1)-(23, 1)` (§9).
- Éteindre un bloc de règles à la fin : `deactivate machine` sur la variable globale `fini`.

Côté NF, le correctif d'affichage du 18 décembre (`fde3d791`) rend enfin lisible une propriété
booléenne : `numericProperty` acceptait `Integer`, `Real` et `Text` mais renvoyait `null` pour
`Bool` et `Vector`, si bien que prendre `valeur` dans la barre d'affichage faisait disparaître
tous les agents (la bande restait en fond), et la normalisation par plage peignait une bande
entièrement FALSE à saturation 1.0 (elle se lisait « que des 1 »). Un booléen vaut maintenant
0/1 sur une échelle fixe : FALSE au minimum, TRUE au maximum.
