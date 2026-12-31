# NISMA — langage de description de simulations

> **Langage NISMA en mode legacy.** Sa grammaire, son compilateur et sa
> documentation ne doivent pas être modifiés par d'autres auteurs que Nicolas
> Glade, y compris par une IA ou un agent : voir
> [`NOTICE-LANGAGE.md`](NOTICE-LANGAGE.md). Un collaborateur extérieur ou une IA
> peut créer une branche et ouvrir une pull request vers `master` (NISMA) ou
> `main` (NetBioDyn Forever), sans pouvoir pousser ni fusionner sur ces
> branches protégées. En dehors de son accord explicite,
> les autres contributeurs et agents doivent se limiter à lire, signaler ou
> proposer un patch hors du dépôt.

Proposition de langage, à discuter avant toute implémentation.

**PAUL** (*Prototyping Agents and Universes Lab*) est l'éditeur et la couche d'organisation d'un
projet de recherche entier — son descripteur `<Projet>.paul` (XML) et ses ressources
(script, modèle, documentation, données, bibliographie). **NISMA** (*NetBioDyn Instructions for
Simulation and Model Authoring*) est le **langage** qui décrit le modèle (`<Projet>.ni` → `.nbd2`),
NetBioDyn Forever l'exécute ; PAUL est au-dessus des deux.

## 0. Doctrine

NISMA n'est pas un `.nbd2` en jolie écriture, avec une propriété de dispatch en plus.
C'est un langage qui décrit des **processus temporo-spatiaux** — des agents qui traversent
des états, y demeurent, agissent sur leur voisinage — et qui les **réduit** à NetBioDyn.

Deux règles, dont tout le reste découle.

**La temporalité est celle du processus, pas celle de la boucle.** « reste infectée 4 pas »
est une propriété du phénomène décrit. Que cela devienne `age >= 4` dans le fichier produit
est un détail de compilation, et le langage n'a pas à en parler. Imposer `step % 4 == 0` à
un biologiste, c'est lui faire écrire la boucle du moteur à la place de son modèle.

**Aucune forme n'est acceptée sans traduction.** Ce que NetBioDyn ne sait pas porter est
refusé à la compilation, avec un message qui dit pourquoi et comment l'écrire autrement.
Jamais d'approximation silencieuse : un modèle qui compile est un modèle dont chaque ligne
existe dans le `.nbd2`.

Le compilateur tient cette seconde promesse mécaniquement. `nisma script.ni --audit` rend,
ligne par ligne, ce que chaque déclaration est devenue :

```
ligne 9 : AgentDecl → agent « Cell » remplacé par ses états
ligne 20 : StayDecl → garde age >= 4 sur les sorties de « Cell.Infected »
ligne 21 : TransitionDecl → comportement « Infected -> Sick »
```

et une déclaration non traduite fait échouer la compilation.

Ce que NetBioDyn sait porter du temps est plus large qu'on ne le croit, et le langage le
suit (cf. §17bis) : les **rythmes réguliers**, les **échéances relatives à l'agent** et les
**actions spatio-temporelles** des modificateurs sont tous traduisibles. Ce qui reste hors
de portée est plus étroit : une **file d'échéances partagée** entre agents, où l'ordre des
dates compte, et le temps réel. Le §17bis le dit ligne par ligne.

---

## 1. Objectif et non-objectifs

**Objectif** : décrire une simulation complète — agents, champs, comportements, état
initial, réglages — dans un texte court et lisible, et produire un fichier `.nbd2`
valide pour NetBioDyn. Le langage apporte ce que NetBioDyn ne sait pas exprimer :
des **types abstraits** et des **tags**, qui donnent du polymorphisme aux
comportements.

**Non-objectifs** : exécuter la simulation (c'est NetBioDyn qui le fait), remplacer
les formules de NetBioDyn (elles restent la cible), permettre une expressivité
arbitraire (le langage est volontairement fermé).

**Contrainte de complétude** : tout modèle `.nbd2` existant doit pouvoir être exprimé
dans ce langage — pas de façon unique, plusieurs scripts pouvant produire le même
modèle, mais sans perte. C'est ce qui impose les deux niveaux du §3.

## 2. Principe directeur

1. **Vocabulaire fermé.** Une vingtaine de mots-clés, refus de tout le reste.
2. **Déclaratif, pas impératif.** On décrit ce qui existe et ce qui se passe ; on
   n'ordonne pas des étapes.
3. **Rien n'est implicite.** Toute résolution incertaine (un produit qui pourrait être
   deux agents) est une **erreur**, jamais un choix par défaut.
4. **Le fichier se lit comme un document.** Sections en titres, une instruction par
   ligne : la
   forme du texte dit sa structure.

## 3. Deux niveaux, une seule cible

La complétude et la lisibilité se contredisent si on les demande au même niveau. Le
langage a donc deux niveaux, et **le premier se compile dans le second** :

**Niveau naturel** (§5 à §11) — ce que le modélisateur écrit : `when`, `finds`,
`spawns`, `with`, tags. Il couvre les modèles courants et masque les identifiants, les
sentinelles et les noms de prédicats.

**Niveau mécanique** (§14) — un décalque du format `.nbd2`, un mot par clé JSON,
formules brutes comprises. Il n'est pas destiné à être écrit à la main, sauf pour un cas
marginal ; il garantit qu'**aucun modèle existant n'est inexprimable**.

Conséquence : l'outil peut convertir un `.nbd2` en script mécanique. On part d'un modèle
existant, jamais d'une page blanche, et la conversion est le meilleur test de complétude
du langage.

## 4. Structure et mise en page

**Un `#` ouvre une section, un `##` ouvre un bloc nommé.** La hiérarchie est portée
par les titres, comme dans un document Markdown ; l'indentation n'a **aucune valeur
syntaxique** et ne sert qu'à la lisibilité. **Chaque ligne non vide est une instruction :
aucun tiret n'est nécessaire.** Un tiret ou une étoile en tête reste toléré pour relire
les scripts écrits avant ce changement.

```
# declare
agent Cell lime
agent Virus crimson mob 1

# model
## growth
Cell spawns when finds 3 Cell
Cell dies when finds Cell < 2 or finds Cell > 3
```

Les sections, dans cet ordre, toutes facultatives sauf `declare` :

| Section | Contenu |
|---|---|
| `# declare` | grille, graine, agents, types, tags, champs, productions |
| `# variables` | variables globales typées (nom, type, valeur initiale) |
| `# measures` | capteurs et propriétés de mesure, en blocs `## nom` |
| `# geometries` | géométries (masques et cibles), en blocs `## nom` |
| `# exports` | exports CSV et leurs colonnes, en blocs `## nom` |
| `# modifiers` | actions globales, périodiques ou conditionnelles |
| `# model` | comportements, éventuellement groupés en blocs `##` |
| `# process` | processus (états, durées, transitions) |
| `# systems` (alias `# solvers`) | systèmes d'équations (agents, variables, champs) et noyaux Lenia/SmoothLife |
| `# start` | état initial |

Règles :

- Les sections ne peuvent pas être déplacées. Une section vide est permise.
- Une ligne est un objet et peut se poursuivre sur plusieurs lignes, à condition
  que la continuation soit **explicite** (§4bis).
- Le tiret de tête n'est plus requis (`-` ou `*` sont acceptés et ignorés s'ils sont
  présents).
- Les commentaires utilisent `//` : le dièse est réservé aux titres.
- Les lignes vides sont ignorées ; deux objets séparés par une ligne vide restent dans
  la même section.
- Un rapport d'erreur cite **la ligne du script** : c'est le script qu'on corrige.

Ce choix a une conséquence utile : l'indentation n'étant pas structurelle, un mélange
d'espaces et de tabulations ne peut pas produire d'erreur invisible — le défaut classique
des langages à indentation significative.

## 4bis. Lignes longues

Une ligne peut courir sur plusieurs lignes, mais **jamais par simple indentation** : une
indentation plus forte ne signifie rien, sinon on retombe sur le défaut des langages à
indentation significative. La continuation est décidée par le lexique, selon trois
règles.

**1. La ligne suivante commence par un opérateur de liaison** — `and`, `&&`, `or`, `||`,
`;`, `,`, `)` — **ou la ligne courante se termine par l'un d'eux**. L'objet se poursuit
dans les deux cas : un connecteur en fin de ligne annonce visiblement une suite.

```
neighbour Virus -> Debris when finds Cell > 0
  and finds Virus
  and IL2 < 0.1
  ; set IL2 0
  ; capture
```

**2. Une parenthèse reste ouverte à la fin de la ligne.** L'objet se poursuit jusqu'à la
parenthèse fermante.

```
Cell -> Debris when (finds Cell < 2
      or finds Virus > 3)
```

**3. Un `\` en fin de ligne.** Échappatoire pour les cas où aucune des deux règles ne
s'applique — rare, mais il en faut une.

Règles de lecture :

- Les lignes vides et les commentaires `//` sont ignorés quand on cherche la
  continuation : ils ne cassent ni ne prolongent un objet.
- Une ligne de continuation n'ouvre pas un nouvel objet : elle commence par un
  connecteur (ou la ligne précédente en attend un). Toute autre ligne est un nouvel
  objet.
- Les erreurs citent la **première ligne** de l'objet, et l'analyse reprend à sa dernière
  ligne — une règle multiligne ne décale donc pas les numéros suivants.
- Le style recommandé aligne la continuation sous le texte de l'objet, mais cette
  indentation n'est qu'une convention de lecture.

Pourquoi pas la règle inverse — « la ligne suivante est plus indentée donc elle
continue » ? Parce qu'elle rend le sens dépendant d'un caractère invisible, et qu'une
reformatage malheureux changerait alors la signification du fichier sans rien signaler.

## 5. declare — ce qui existe

```
# declare
grid 100 100
update parallel
seed 42

agent Cell [Lime]
agent Virus [Crimson] mob 1
agent Debris [Grey]

abstract Immune is Cell
agent RestImmune is Immune
agent ActImmune is Immune with Active
tag Active

field IL2 diff 0.3 life 4 dirs 8
field IFN diff 0.2 life 6 dirs 4 opacity 60
```

| Forme | Sens |
|---|---|
| `grid L H` | taille de la grille |
| `update parallel\|sequential` | plan de mise à jour |
| `seed N` | graine aléatoire |
| `agent NOM [COULEUR]` | agent concret, couleur facultative (facultatif : un modèle de champs purs n'en déclare aucun) |
| `agent NOM with T1, masse 20` | tags et propriétés d'un agent sans parent |
| `property NOM VALEUR` | propriété numérique (`double`) d'un agent, avec sa valeur par défaut |
| `property NOM TYPE VALEUR` | propriété typée : `uint`, `int`, `bool`, `double`, `positiveDouble`, `string`, `vector2`, `vector3`, `matrix2` ou `matrix3` |
| `abstract NOM is PARENT` | type abstrait, absent du fichier produit (`NOM` seul : famille racine) |
| `agent NOM is PARENT with T1, T2 [COULEUR]` | sous-type concret, un seul parent |
| `agent NOM is PARENT with T1 without T2` | héritage partiel : reçoit les caractères du parent sauf ceux listés |
| `tag NOM` | caractéristique énumérée |
| `field NOM [COULEUR] diff D life L dirs 4\|8` | champ ; `diff` vaut `0` par défaut, `life` vaut `0` ou `Inf` pour une demi-vie infinie |

**Modèles sans agent.** Aucune déclaration `agent` n'est requise lorsqu'un modèle ne
contient que des champs et des systèmes d'équations (`field`, `formula`, `kernel`, `edp`)
sans agents placés ni comportements : `# start` est alors inutile. Les scripts
`texte_vivant.ni`, `texte_vivant_auto.ni`, `texte_sans_masque.ni`, `smoothlife.ni`,
`lenia.ni`, `turing_spots.ni`, `champ_formule.ni` et `dictyostelium_pde.ni` ne déclarent
plus d'agent factice.

Le mot `is` est le seul opérateur d'héritage : le symbole `<`, utilisé par les versions
antérieures du prototype, est refusé avec un message qui rappelle la forme attendue. `is`
reste l'égalité dans les conditions (`finds Cell is 3`) : les deux emplois ne se rencontrent
pas, l'héritage n'existant que dans `# declare`.

**Attributs de présentation** — `mob` (mobilité), `life` (demi-vie de l'agent), `icon`,
`size`, `desc`. Ils n'ont aucun effet sur la simulation, et c'est pour cela qu'ils vivent
dans `declare` : on peut changer une couleur sans relire le modèle. `opacity` et `wall`
(paroi imperméable) sont les seuls attributs de champ qui changent quelque chose, et ils
restent ici parce qu'ils décrivent le support.

## 5ter. variables — variables globales typées et matrices

La section `# variables`, placée juste après `# declare`, déclare des variables globales
qui peuvent être lues dans les conditions et les formules, et modifiées par une action ou
une méta-action.

```
# variables
variable seuil double 2.5
variable actif bool true
variable etiquette string "cellule"
variable cible vector2 (4, 5)
variable direction vector3 [1, 0, -1]
variable rotation matrix2 ((0, -1), (1, 0))
variable repere matrix3 [[1, 0, 0], [0, 1, 0], [0, 0, 1]]
variable taille uint 3
variable offset int -1
variable poids positiveDouble 0.5
```

| Forme | Sens |
|---|---|
| `variable NOM TYPE VALEUR` | variable globale : nom, type et valeur initiale |
| `get(P, NOM)` | lecture dans une condition (`when get(P, actif) everywhere`) ou une formule |
| `set(P, NOM, VALEUR)` | écriture dans une action de comportement ou une méta-action de modificateur |

Types acceptés : `uint`, `int`, `bool`, `double`, `positiveDouble`, `string`, `vector2`,
`vector3`, `matrix2`, `matrix3`. Une valeur `string` s'écrit entre guillemets ; les
vecteurs acceptent `[a, b]` et `(a, b)` (ou `[a, b, c]` / `(a, b, c)`) ; les matrices
acceptent `[[a, b], [c, d]]` et `((a, b), (c, d))` (ou leurs formes 3×3). Les valeurs sont
validées à la compilation, et un nom ne peut être déclaré deux fois ; `P` est réservé à
l'espace de noms des variables globales.

Dans le fichier produit, la collection est `model.variables` (`{name, type, value}`) ; le
nombre de variables figure dans le résumé du compilateur et de l'atelier. Un rembobinage
de la simulation rétablit la valeur initiale. Les matrices et les vecteurs sont aussi des
types de propriété d'agent :

```
# declare
property position vector2 [0, 0]
property rotation matrix2 [[1, 0], [0, 1]]
agent Cell [Lime] with position (2, 3), rotation ((0, 1), (-1, 0))
```

Dans les formules et les actions brutes (`formula`, `actions` du niveau mécanique, ou
valeurs d'action du niveau naturel), les écritures NetBioDyn `get(P, NOM)` et
`set(P, NOM, VALEUR)` sont recopiées telles quelles. Les opérations matricielles (`m + n`,
`m - n`, `m * n`, `m * v`, `v * m`, scalaire, `transpose(m)`, `det(m)`, `inverse(m)`,
`abs(m)` = déterminant) sont celles du moteur NetBioDyn.

Exemple complet : `NetBioDyn_Models/Projects/Variables/variables.ni`.

## 5quater. systems — systèmes d'équations et noyaux

La section `# systems` (alias `# solvers`) décrit les systèmes d'équations du modèle.
Chaque système commence par `system "Nom" ode|edp|field|kernel|formula|champ …` et ses lignes
d'équation (`edp` est l'alias de `field`, nature EDP ; `champ` est l'alias de `formula`,
nature Champ où le taux s'ajoute à la diffusion et à la demi-vie intégrées du champ)
`d(état)/dt = taux` suivent jusqu'au système suivant. Les expressions de taux sont
recopiées **telles quelles** dans le `.nbd2` : NISMA valide la cible et la cohérence
états/équations, pas les identifiants de la formule (le moteur NetBioDyn les évalue).

```
# systems
system "Décroissance" ode euler dt 0.5 on agent Cell
  d(v)/dt = -v

system "Oscillateur" ode euler dt 0.1 on variables
  d(x)/dt = y
  d(y)/dt = -x

system "Chaleur" edp euler dt 0.05 on field Heat
  initial Heat = 0.5 + 0.25 * sin(0.4 * x)
  d(Heat)/dt = 0.2 * laplacian(Heat)

system "Formule du champ" formula euler dt 1 on field Wave
  initial Wave = 0.2
  d(Wave)/dt = 0.5 + 0.5 * sin(0.2 * x + 0.1 * step) - current

system "Diffusion couplée" field euler dt 0.05 on fields A, B
  initial A = 1.0
  d(A)/dt = 0.1 * laplacian(A) - 0.2 * A * B
  d(B)/dt = 0.1 * laplacian(B) + 0.2 * A * B
  initial B = 0.05

system "Lenia" kernel lenia dt 0.1 on field State radius 13 core polynomial rank 1 beta 1 mu 0.15 sigma 0.015
  initial State = 0.5 + 0.1 * sin(0.2 * x) * cos(0.2 * y)
system "SmoothLife" kernel smoothlife dt 0.1 on field Life inner 3 outer 9 birth 0.278 0.365 survival 0.267 0.445 alpha 0.028 0.147
```

| Forme | Sens |
|---|---|
| `system "Nom" ode … on agent Agent` | cible un agent concret ; chaque état est une propriété numérique de l'agent |
| `system "Nom" ode … on variables` | cible des variables globales déclarées dans `# variables` et numériques |
| `system "Nom" edp … on field Champ` / `on fields A, B` | nature EDP (`field` accepté en alias) : cible un ou plusieurs champs ; chaque champ ciblé a exactement une équation ; opérateurs spatiaux disponibles : `laplacian(C)`, `gradx(C)`, `grady(C)` et `chemotaxis(N, C, chi, g0)` |
| `system "Nom" formula … on field Champ` / `on fields A, B` | nature Champ (`champ` accepté en alias) : même cible, mais le taux s'ajoute à la diffusion, la production et la demi-vie intégrées du champ ; `laplacian` n'est pas disponible |
| `system "Nom" kernel lenia …` | noyau Lenia : `radius`, `core polynomial\|exponential\|rectangular`, `rank`, `beta`, `growth gaussian\|polynomial\|rectangular`, `mu`, `sigma` |
| `system "Nom" kernel smoothlife …` | noyau SmoothLife : `inner`, `outer`, `birth b1 b2`, `survival s1 s2`, `alpha an am` |
| `euler`, `method euler`, `dt N`, `substeps N` | méthode (seule `euler` acceptée), pas de temps (défaut 1.0), sous-pas (défaut 1) |
| `initial Champ = expression` | condition initiale évaluée case par case au pas 1, pour un système `field`/`edp`, `formula`/`champ` ou `kernel` ; interdite pour `ode` ; clé JSON `initial` omise si vide |

Les taux et les conditions initiales peuvent lire les **variables globales** déclarées dans
`# variables` par leur nom nu ou avec `get(P, NOM)` : avec `variable Du double 0.5` et
`variable Dv double 10`, on écrit par exemple `d(U)/dt = Du * laplacian(U) + 0.02 - U + 25 * U * U * V`.
Le moteur NetBioDyn transforme le nom nu en `get(P, "Du")` ; les noms `x`, `y`, `z`, `step` et
`current` restent réservés aux coordonnées de la case, au numéro de pas et à la valeur courante du
champ. Le comptage d'agents utilise une seule fonction, `count` : autour d'une case
`count(id)` compte les huit voisins (`count(-1)` tous, `count(-2)` les cases vides) ;
`count({ids})` somme plusieurs types, `count({ids}, x, y)` compte autour d'une case absolue et
`onAgent({ids})` / `onAgent({ids}, dx, dy)` testent une liste de types. Dans une
EDO sur variables globales ou une formule d'export, `count(id)` et `count({ids})` comptent les
agents des types dans toute la grille et `count(-1)` tous les agents. Les anciens noms d'export `population` et
`totalAgents` sont migrés au chargement vers `count`. Exemple complet : `NetBioDyn_Models/Projects/Turing_spots/turing_spots.ni`
(variables `Du` et `Dv`).

**Opérateurs spatiaux (EDP seulement).** Outre `laplacian champ` (laplacien à cinq points,
pas de grille 1, parois du champ respectées), le moteur expose `gradx(champ)` et
`grady(champ)` (différences centrées, composante normale nulle sur une paroi fermée) et
`chemotaxis(densité, attractif, chi, g0)`, qui calcule
`-div(n · chi · grad(c) / sqrt(1 + (|grad(c)|/g0)^2))` en volumes finis décentrés amont
(flux nul sur une paroi fermée ; le champ `n` doit être ciblé par un système et les deux
premiers arguments sont des champs). Exemple : `d(n)/dt = D_n * laplacian(n) +
chemotaxis(n, cAMP, chi, g0)`. Ces opérateurs sont refusés dans une EDO, un système Champ
ou un noyau. Le notebook 14 (Dictyostelium) est porté par
`NetBioDyn_Models/Projects/Dictyostelium_pde/dictyostelium_pde.ni` (EDP continue) et `NetBioDyn_Models/Projects/Dictyostelium_hybrid/dictyostelium_hybrid.ni`
(oscillateur FHN `act`/`rep` par amibe + champ `cAMP` diffusant avec sécrétion pulsatile,
carte `devMap` d'hétérogénéité développementale, chimiotaxie sur `rep <= 0` ; voir
`docs/dictyostelium-modele-hybride.md`), avec sa variante zoomée
`NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2/dictyostelium_hybrid_v2.ni` (`dx = 0.5`, grille 100 × 100, 1500 amibes ;
`docs/dictyostelium-modele-hybride-v2.md`) ; tests `verify_dictyostelium.py` et
`verify_dictyostelium_v2.py`.

Défauts des noyaux : Lenia `radius 13`, `core polynomial`, `rank 1`, `beta [1.0]`,
`growth gaussian`, `mu 0.15`, `sigma 0.015` ; SmoothLife `inner 3`, `outer 9`,
`birth 0.278 0.365`, `survival 0.267 0.445`, `alpha 0.028 0.147`. Dans le fichier
produit, la collection est `model.equationSystems` ; les identifiants suivent l'ordre de
déclaration (0 omis). Exemples complets : `NetBioDyn_Models/Projects/Systems_demo/systems_demo.ni`, `NetBioDyn_Models/Projects/Champ_formule/champ_formule.ni`, et les modèles portés
`NetBioDyn_Models/Projects/Lenia_solver/lenia.ni` et `NetBioDyn_Models/Projects/SmoothLife_solver/smoothlife.ni` (`verify_systems.py`, `verify_champ.py`,
`verify_kernels.py`).

La variante mécanique (`system 0 kind …`) n'est pas acceptée : seule la forme naturelle
ci-dessus est implémentée. Un label `@nom` peut englober des systèmes, mais ceux-ci ne
sont pas membres activables : les méta-actions `Set` du moteur ne connaissent pas de code
de système.

## 5bis. measures, geometries, exports — la proposition

Les trois familles d'objets ajoutées au format NF ont chacune leur **section** et des
**blocs nommés** `## nom`, sur le même principe que `# process`. L'ordre des sections est
celui du §4 : `declare` d'abord (les agents et les champs y sont déclarés), puis
`measures`, `geometries`, `exports`. Les mesures et les géométries partagent le même
vocabulaire de **formes** ; un export peut citer une mesure par son nom.

### Formes (communes à `measures` et `geometries`)

| Forme | Sens |
|---|---|
| `shape point X Y` | une case |
| `shape line X Y W H` | ligne de `(X,Y)` à `(X+W,Y+H)`, déplacement signé |
| `shape rect X1 Y1 X2 Y2` | rectangle plein, coins inclus |
| `shape circle CX CY R` | disque plein de rayon `R` |
| `shape stencil X Y "texte"` | motif posé en `(X,Y)` (cases non vides) |
| `mode sub` | en fin de ligne : la forme retire ses cases (défaut `mode add`) |
| `outline` | en fin de ligne (`rect`/`circle`) : contour seulement, sans remplissage |

Les formes d'un bloc se composent dans l'ordre : `add` pose, `sub` retire. Une ligne
`shape` = une forme dans l'ordre où elle apparaît.

### `# measures`

```
# measures
## Zone
description "zone centrale"
shape circle 15 15 8
shape rect 12 12 18 18 mode sub
shape rect 0 0 5 5 outline
property proies count Proie
property densite density Proie
property masse_totale sum masse
property masse_moyenne mean masse
property surface area
cadence 2

## Predateurs
shape point 3 3
property preds density Predateur
disabled
```

| Instruction | Sens |
|---|---|
| `property NOM count AGENT` | compte les agents du type dans le masque |
| `property NOM density AGENT` | proportion des cases du masque occupées par ce type |
| `property NOM sum\|mean\|min\|max PROPRIETE` | agrégat d'une propriété d'agent |
| `property NOM area` | surface du masque en cases |
| `cadence N` | pas entre deux échantillons (défaut 1) |
| `disabled` | mesure éteinte (`enabled=false`) |
| `description "…"`, `id N` | description et identifiant explicite (défaut : ordre de déclaration) |

### `# geometries`

```
# geometries
## Mur
shape line 5 5 20 0
target agent Proie blocked
target agent Predateur open
target agent all blocked predicate "get(\"masse\") > 10"
target field IL2 dirichlet 0.5
target field all neumann predicate "field(0) > 0"
```

| Instruction | Sens |
|---|---|
| `target agent AGENT open\|blocked` | un type d'agent (ou `all`) passe ou est bloqué sur la frontière ; `blocked` par défaut |
| `target agent AGENT … predicate "…"` | prédicat facultatif évalué sur la case |
| `target field CHAMP neumann\|transparent` | état du champ sur la frontière |
| `target field CHAMP dirichlet [valeur]` | paroi à valeur imposée (valeur omise = 0) |
| `target field all …` | règle pour tous les champs (dernière cible nommée qui correspond l'emporte) |
| `disabled`, `description "…"`, `id N` | comme pour une mesure |

Un agent bloqué ne peut ni entrer sur une case-frontière ni en sortir ; un type ouvert
la traverse. Un champ voit une paroi (Neumann, transparente ou valeur imposée). Sans
cible correspondante, un agent est bloqué et un champ est Neumann.

### `# exports`

```
# exports
## Suivi
file "suivi.csv"
separator semicolon
decimal comma
predicate "step % 2 == 0"
column pas step
column total total_agents
column proies agent_count Proie
column x agent_position_x Predateur
column y agent_position_y
column masse agent_property masse sum Proie
column zone measure Zone proies
column champ field IL2 mean
column libre formula number "step * 2"
column bool formula boolean "true"
```

| Colonne | Source (`source`) |
|---|---|
| `column NOM step` | `step` |
| `column NOM total_agents` (ou `total`) | `total_agents` |
| `column NOM agent_count AGENT` | `agent_count` |
| `column NOM agent_position_x [AGENT]` / `agent_position_y [AGENT]` | position moyenne (`all` ou absent = tous) |
| `column NOM agent_property PROPRIETE AGRÉGAT [AGENT]` | agrégat `sum\|mean\|min\|max` |
| `column NOM measure MESURE PROPRIETE` | propriété d'une mesure déclarée |
| `column NOM field CHAMP AGRÉGAT` | agrégat d'un champ |
| `column NOM formula [number\|boolean\|string] "FORMULE"` | formule libre (type `number` par défaut) |

`file "nom.csv"` est obligatoire. `separator` vaut `tab` (défaut), `comma`, `semicolon`,
`pipe` ou `slash` ; `decimal` vaut `dot` (défaut) ou `comma`. `predicate "…"` décide si
une ligne est ajoutée au pas courant. `disabled`, `description "…"` et `id N` s'appliquent
aussi à un export.

Les identifiants sont attribués dans l'ordre de déclaration (0, 1, …), sauf `id N`
explicite ; ils sont ce qu'utilisent les méta-actions `Set(S, id, …)`, `Set(G, id, …)`,
`Set(X, id, …)` et `WriteExport(id)` du fichier produit.

## 6. modifiers — ce qui pilote la simulation

Des actions globales, déclenchées par le temps ou par une condition d'ensemble. Elles
deviennent des `modifiers` dans le fichier produit.

```
# modifiers
every 50 steps: add 20 Virus in square (10,10)-(20,20)
at step 10: set IL2 0 everywhere
at step 200: capture
when IL2 < 0.01 everywhere: pause
at step 300: deactivate growth
```

| Déclencheur | Sens |
|---|---|
| `every N steps` | tous les N pas |
| `at step N` | au pas N exactement |
| `when CONDITION everywhere` | dès que la condition tient sur toute la grille |

Actions : celles des comportements (`set PROP VALEUR`, `move right|left|up|down`, cf. §8bis),
plus `pause`, `capture`, `stop`, `activate BLOC`, `deactivate BLOC`, `activate self` /
`deactivate self`, `activate @label` / `deactivate @label [without @sous_label, …]` (cf. §10bis),
`set(P, NOM, VALEUR)` pour modifier une variable globale, et les actions de dessin
(`add … in/on/at …`, `erase …`, `set field …`, `add field …`, `erase field …`,
`fill field …`, `clear field …`, cf. §8ter). La condition de modificateur
accepte aussi `@label is active|inactive|partially active` (tests d'état, cf. §10bis). Une action par
ligne ; deux actions sur la même ligne se séparent par `;` (comme dans un comportement).
Un modificateur n'a pas de case à lui : une condition de modificateur ne lit pas de
propriété d'agent (erreur explicite), et les actions `move` et `set PROP` y sont refusées ;
depuis un modificateur on pilote avec `set(P, …)`, `activate`/`deactivate` et les actions
globales.

`deactivate self` éteint le modificateur qui porte l'action : dans le `.nbd2`, elle devient
`Set(M, id, OFF)` pour l'`id` de ce modificateur (le premier modificateur a l'id 0, omis dans le
JSON comme valeur par défaut). `activate self` est son symétrique. `self` n'a de sens que dans
l'action d'un modificateur ; une règle de comportement ou un autre modificateur ne peuvent pas
désigner « le modificateur courant » autrement que par un bloc `##` de `# model`.

```
# modifiers
every 5 steps: set(P, seuil, get(P, seuil) + 0.5)
when get(P, actif) is true everywhere: pause
when get(P, fini) is true everywhere: deactivate machine ; deactivate self
```

## 7. model — ce qui modélise

```
# model
Cell produces IL2 1.0

## growth
Cell spawns when finds 3 Cell
Cell dies when finds Cell < 2 or finds Cell > 3

## immunity
Immune -> ActImmune when IL2 > 1
neighbour Virus -> Debris when finds Virus; set IL2 0
```

| Forme | Sens |
|---|---|
| `Cell produces F V` | production du champ F |
| `Cell absorbs F V` | influence du champ F |
| `Cell lets F V` | perméabilité au champ F |
| `Cell spawns` | une cellule vide devient Cell |
| `Cell dies` | l'agent disparaît |
| `A -> B` | A devient B ; forme longue `A reacts into B` |
| `neighbour A -> B` | un voisin A devient B (ligne de réaction) |

- Un type abstrait en sujet s'étend de lui-même en un comportement par agent concret
  (§11). `any` reste disponible pour insister.
- Le produit d'une transformation doit être un agent **concret** : sinon erreur, avec la
  liste des candidats.
- `p 0.3` vaut 1 par défaut.
- Les actions suivent `;`, séparées par `;`.

## 8. Conditions

`finds` compte les voisins, `∈` teste l'appartenance à un ensemble :

| Forme | Sens |
|---|---|
| `finds 3 Cell` | exactement trois voisins de type Cell |
| `finds Cell < 2` | moins de deux |
| `finds Cell` | au moins un |
| `finds nothing` | aucun voisin occupé |
| `finds only Cell, Virus` | aucun type hors de ceux-là |
| `IL2 > 1` | champ sur la cellule courante |
| `IL2 at (1, 0) > 0.2` | champ chez un voisin, à l'offset `(dx, dy)` (−1..1) |
| `IL2 at (1, 0) > IL2` | comparaison de deux champs (voisin vs case courante ; `at (dx, dy)` admis des deux côtés) |
| `IL2 in near > 0.2` | champ chez un voisin (non compilé, voir §9ter) |
| `age > 10` | âge de l'agent |
| `at step 10` | numéro de pas |
| `get(P, seuil) > 1` | variable globale déclarée dans `# variables` |
| `get(P, actif)` | variable booléenne globale (condition vraie si elle vaut `true`) |
| `measure("Agregation", "densite") > 0.293` | propriété d'une mesure déclarée dans `# measures` (moyenne globale) |
| `measure("Agregation", "densite") > get(P, seuil)` | propriété de mesure comparée à une variable globale |
| `masse >= 30` | propriété numérique de l'agent sur la case courante |
| `valeur at (0, 1) is true` | propriété d'un agent voisin, lue à l'offset `(dx, dy)` |
| `etat is "a"` / `etat is not "a"` | propriété texte (`is` vaut `==`, `is not` vaut `!=`) |
| `x > 0`, `x < 23`, `y`, `z` | coordonnées de la case de l'agent, en conditions de comportement |
| `Cell ∈ around` | forme symbolique de `finds Cell` |
| `not` / `!`, `and` / `&&`, `or` / `||` | combinaison, les deux écritures admises |
| parenthèses | groupement, imbriquable |

Les comptages portent sur les huit voisins, la case centrale n'est jamais comptée.
`finds only` s'appuie sur `hasOnly` de NetBioDyn.

`measure("Nom", "propriete")` lit une propriété d'une mesure déclarée dans `# measures`
(moyenne globale, sans case) et s'utilise dans une condition comme une grandeur comparée :
la formule produite garde l'appel tel quel, `measure("Agregation", "densite")>get(P, \"seuil\")`.
La mesure et sa propriété sont vérifiées à la compilation ; c'est la forme des déclencheurs
par seuil de densité (voir `NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2_slug/dictyostelium_hybrid_v2_slug.ni`).

Une propriété d'agent ou un champ se lit dans une condition de comportement, sur la case
de l'agent (`masse >= 30`, `IL2 > 0.2`) ou sur une case voisine avec `at (dx, dy)` :
`valeur at (0, 1) is true`, `IL2 at (1, 0) > 0.2`. Un champ peut aussi être comparé à un
autre champ : `IL2 at (1, 0) > IL2` (à droite, `at (dx, dy)` est admis) devient
`field(id, 1, 0) > field(id)` ; c'est ce qui permet d'écrire la chimiotaxie dans le langage
naturel sans formule brute. Les offsets sont bornés à −1..1 ; `in near` et `at (dx, dy)` ne se combinent pas. Le
décalage suit l'indexation de NetBioDyn, qui enroule sur la grille : sur un modèle non
torique (parois fermées, attribut `walls`), la condition doit borner `x`/`y` avant de
lire un voisin (`x > 0 and valeur at (-1, 1) is false`). `x`, `y` et `z` ne sont admis
que dans une condition de comportement, pas dans celle d'un modificateur.

Les connecteurs s'écrivent en mots ou en symboles, et se mêlent sans difficulté :

```
Cell -> Virus when finds Virus >= 3 or (finds Cell < 2 && IL2 > 0.5)
```

La formule produite parenthèse chaque sous-expression —
`(count(1)>=3) || ((count(0)<2) && (field(0)>0.5))` — pour que la précédence soit celle
du script et non celle de l'analyseur qui la relira.

## 8bis. Actions sur les propriétés et déplacements

Dans un comportement, une action peut écrire une propriété de l'agent ou d'un voisin, ou
déplacer l'agent du comportement.

| Forme | Sens |
|---|---|
| `set masse 30` | écrit la propriété `masse` de l'agent (nombre, booléen, texte entre guillemets) |
| `set valeur at (0, 1) true` | écrit la propriété `valeur` d'un voisin, à l'offset `(dx, dy)` |
| `set etat "c"` | chaîne entre guillemets ; `"` et `\` échappés par `\` |
| `set masse masse / 2` | expression numérique sur la propriété : `get("masse")/2` |
| `set valeur rand("bool", "bernoulli", 0.4)` | tirage aléatoire (cf. ci-dessous) |
| `move right`, `move left`, `move up`, `move down` | déplace l'agent d'une case |
| `set CHAMP valeur` | fixe le champ `CHAMP` sur la case courante (`SetField(id, 0, 0, valeur)`) |
| `add CHAMP delta` | ajoute `delta` au champ `CHAMP` sur la case courante (`AddField(id, 0, 0, delta)`) |
| `set(P, nom, valeur)` | écrit une variable globale (cf. §6) |

- `set PROP VALEUR` n'accepte qu'un littéral du type de la propriété, une expression
  numérique sur la même propriété (`+ - * /`, nombres, `get("prop")`), ou un appel `rand`
  compatible avec le type. Un texte s'écrit entre guillemets ; un booléen `true` ou
  `false`.
- `rand` : `rand("int", "uniform", a, b)`, `rand("double", "gauss", m, s)`,
  `rand("double", "exponential", taux)`, `rand("int", "poisson", m)`,
  `rand("bool", "bernoulli", p)` (ou `"binomial"`), `rand("int", "binomial", n, p)`,
  `rand("string", n, "ACGT")`. Le tirage vient du flux de la case : il est reproductible
  à graine égale (la graine du modèle). Types acceptés pour une propriété : `bool` pour
  une propriété booléenne, `int` pour uint/int, `double` pour double/positiveDouble,
  `string` pour texte.
- `move` déplace l'agent du comportement d'une case dans la direction donnée. Refusé dans
  une règle `neighbour` (pas d'agent principal à déplacer) et dans un modificateur.
- Un comportement est exclusif : sa formule décide seule s'il s'applique. Deux règles dont
  les conditions se recouvrent se partagent la probabilité (`p`), ce qui rend un programme
  non déterministe : écrire des conditions disjointes (par exemple un état dans une
  propriété texte) quand on veut un automate déterministe.

## 8ter. Dessin en méta-actions : agents et champs

Dans un modificateur, les actions de dessin reprennent les gestes de la barre de dessin de
NetBioDyn. Elles s'exécutent au début du pas où la condition du modificateur est vraie, sur
la grille courante ; elles sont refusées dans une action de comportement. Le compilateur les
traduit dans le langage harmonisé de NF (`AddAgent`, `EraseAgent`, `SetField`, `AddField`,
`EraseField`, `FillField`).

### Formes d'agents

```
add 20 Cell in square (10,10)-(20,20)        # AddAgent(rect, 0, id, 20, 10, 10, 20, 20)
add 10 Cell in rect (10,10)-(20,20) outline  # contour seul → …, 20, 20, false
add 5 Cell in circle (50,50) 8               # disque ; ajouter outline pour l'anneau
add 10 Cell on line (5,5)-(40,20)            # AddAgent(line, …)
add Cell at (50,50)                          # AddAgent(point, …)
erase Cell in rect (10,10)-(20,20) outline   # EraseAgent(rect, 0, id, …, false)
erase Cell in circle (50,50) 8               # EraseAgent(circle, 0, id, …)
erase Cell on line (5,5)-(40,20)
erase Cell at (50,50)
erase Cell everywhere                         # EraseAgent(world, 0, id)
erase all Cell                                # synonyme
erase agents in square (10,10)-(20,20)        # tous les types
```

`add N …` tire jusqu'à `N` positions parmi les cases vides de la forme (tirage sans remise,
comme `AddAgent`). `square` est synonyme de `rect` ; `disc` de `circle`. Sans `N`, `add Agent …` dépose un seul agent
(forme `point`, ou une seule case tirée dans `rect`/`circle`/`line`). Les coordonnées sont absolues et hors grille
elles sont perdues.

### Champs : peindre, remplir, exclure

```
set field Champ rect (3,3)-(14,14) force 0.8 hardness 0.4 outline exclude all
add field Champ circle (20,20) 5 force 0.2 exclude Wall
erase field Champ line (2,2)-(30,10) size 3 hardness 0.8
set field all world force 0.5                    # tous les champs, toute la grille
erase field Champ                                # vide tout le champ (monde)
erase field all                                  # vide tous les champs
fill field Lime at (12,12) force 0.7 effect add exclude all
```

- Verbes : `set` remplace (`SetField`), `add` ajoute (`AddField`), `erase` gomme
  (`EraseField`, ramène vers 0 selon le poids), `fill` remplit en 4-connexité depuis un clic
  (`FillField`). `erase field CHAMP` sans forme vide le champ entier ; `erase field all` et
  `clear field …` / `clear fields` vident tous les champs ou un champ.
- Cible : un nom de champ déclaré dans `# model`, ou `all` pour tous les champs (comme la
  sélection multiple Ctrl de l'explorateur).
- Formes : `rect (x1,y1)-(x2,y2)`, `circle (x,y) rayon`, `line (x1,y1)-(x2,y2)`,
  `point (x,y)`, `world`. `point` et `line` acceptent `size N` (diamètre de la brosse ronde,
  défaut 1) ; une ligne est la suite des cellules Bresenham tamponnées, donc continue même en
  biais à `size 1`. `rect`, `circle` et `world` acceptent `outline` (ou `fill false`) ;
  `fill true` est le défaut.
- Options : `force 0..1` (défaut 1), `hardness 0..1` (défaut 1 ; 1 = poids 1 partout, 0 = nul
  au bord et maximum au centre), `exclude all | none | AGENT` (défaut `none`). Pour
  `fill field` : `force`, `effect replace | add` (défaut `replace`) et `exclude`. Une case
  d'agent exclu est un **masque strict** : ni peinte ni traversée par le remplissage.
- Le dessin de champ n'a de sens que dans un modificateur : un comportement n'a pas de grille
  globale à peindre et le compilateur refuse ces verbes dans `actions`.

## 9. start — état initial

```
# start
200 Cell random
Cell in (5,5)
Bande in rect (0, 1)-(23, 1)
```

Trois formes seulement :

| Forme | Effet |
|---|---|
| `N Agent random` | N agents sur des cellules libres, tirés avec `seed` |
| `Agent in (x,y)` | un agent sur la case (x,y) |
| `Agent in rect (x1,y1)-(x2,y2)` | toutes les cases du rectangle, coins inclus (une ligne de bande = un rectangle à une ligne) |

Les coordonnées hors grille sont une erreur. Un motif plus complexe se pose par cette forme
de rectangle, ou par la grille complète du niveau mécanique (§14), pas par un fichier dans
le niveau naturel.

## 10. Blocs et portées

Un `##` ouvre un bloc nommé dans `model`, `process`, `measures`, `geometries` ou
`exports`. Il ne crée ni variable ni sous-programme : il donne une **unité de lecture**
et une **unité de pilotage**. Dans `# measures`, `# geometries` et `# exports`, le nom du
bloc est le nom de l'objet produit.

```
# model
## infection
p 0.2
neighbour Virus -> Debris when finds Virus
Cell -> Debris when finds 3 Virus

## growth
Cell spawns when finds 3 Cell
```

1. Les lignes qui suivent appartiennent au bloc jusqu'au `##` suivant ou à la section
   suivante. **Pas d'imbrication** : NetBioDyn ne connaît pas les groupes, et une
   hiérarchie poserait des questions sans réponse (une probabilité de groupe
   s'applique-t-elle à chaque règle, ou au groupe entier ?).
2. Une règle placée avant le premier `##` appartient au bloc implicite `main`.
3. Un `p` en tête de bloc s'applique à **chaque règle du bloc, indépendamment** : c'est
   du sucre, pas une probabilité de groupe. Une règle portant son propre `p` l'emporte.
4. Le nom du bloc préfixe les comportements produits : `infection/1`, `infection/2`. Le
   `.nbd2` reste lisible et un groupe reste identifiable à la relecture.
5. `activate infection` / `deactivate infection` depuis `modifiers` bascule tous les
   comportements du bloc — c'est la raison d'être principale des blocs.

## 10bis. Labels @nom — nommer des parties et des ensembles

Un label `@nom` ouvre une partie de script nommée ; `@end_nom` la ferme. Un label peut
traverser plusieurs sections et contenir plusieurs blocs `##` : il ne change ni l'ordre des
sections ni le sens des blocs `##`. Les noms (lettres, chiffres et `_`, sans préfixe `end_`)
sont uniques dans le script.

**Portée.** Si le premier contenu du label (section, bloc, instruction ou sous-label) est
indenté plus que la ligne `@nom`, le label a une portée d'indentation : il se ferme seul au
retour à la même indentation ou moins ; `@end_nom`, placé à la fermeture, reste accepté et
recommandé. Sinon (corps à la même indentation), il se ferme uniquement sur `@end_nom`, qui
est alors obligatoire. L'atelier NISMA indente automatiquement d'un cran la ligne suivant
`@nom` (Entrée) ; Maj+Tab retire deux espaces. Un script sans label n'est pas concerné :
l'indentation reste sans valeur ailleurs.

**Contenu.** Un label contient les objets **activables** déclarés entre son ouverture et sa
fermeture :

- comportements `B` : règles de `# model` et sorties générées par `# process` ;
- modificateurs `M` ;
- champs `F` ;
- mesures `S` (le bloc `##` est membre du label actif à sa ligne d'en-tête) ;
- géométries `G` ;
- exports `X`.

Agents, types, grille, variables et `# start` ne sont pas des cibles d'activation : ils sont
ignorés sans erreur. Un sous-label appartient aussi à son parent (`@simu` contient `@special`).

**Actions.** Dans une action de modificateur (les actions `Set(...)` sont des méta-actions,
refusées dans les comportements comme dans NF) :

```
activate @init
deactivate @simu
deactivate @simu without @special
activate @a without @b, @c
```

`without` retire les membres du ou des sous-labels cités (uniquement des sous-labels de la
cible, séparés par des virgules ; erreur si le label est inconnu ou n'est pas un sous-label,
ou si l'action ne cible plus rien). Un label sans élément activable est refusé à l'usage.
L'action se développe en `Set(B, id, ON|OFF); Set(M, id, …); Set(F, id, …); Set(S, id, …);
Set(G, id, …); Set(X, id, …)`, dans cet ordre de types puis par id croissant. Les labels sont
donc des ensembles de compilation : le `.nbd2` n'en porte aucune trace et ne contient que
les `Set(…)` ordinaires ; ce ne sont pas des blocs d'exécution de NetBioDyn. Les blocs `##`
et `deactivate bloc` restent inchangés.

```
@init
  # declare
  field Signal [Orange]
  # measures
  ## Proies
    shape rect 0 0 59 59
    property proies count Proie
@end_init

@simu
  # modifiers
  at step 30: deactivate @simu without @special
  # model
  ## croissance
  Proie -> Proie when masse < 12 ; set masse masse + 1
  @special
    ## predation
    Predateur -> Predateur when finds Proie >= 1
  @end_special
@end_simu
```

**Conditions d'état.** Un label se lit aussi dans la condition d'un modificateur, avec
`@nom is active` (tous les membres actifs), `@nom is inactive` (aucun membre actif) ou
`@nom is partially active` / `@nom is partly active` (au moins un actif et au moins un
inactif) :

```
# modifiers
when @init is active everywhere: set(P, phase, 1)
when @simu is partially active everywhere: capture
```

Chaque forme se développe en `IsActive(code, id)` combinés par `&&` (`active`), par
`!IsActive(...) && ...` (`inactive`) ou par `(au moins un || ...) && !(tous && ...)`
(`partially active`). Ce sont des tests d'état : comme `IsActive` dans NF, ils ne
s'écrivent que dans la condition d'un modificateur, pas dans une condition de
comportement (erreur explicite). Un label vide ou inconnu est refusé.

`NetBioDyn_Models/Projects/Labels/labels.ni` est la démo complète ; `NISMA_Lang/tests/verify_labels.py` contrôle les
six types d'objets, le sous-label, la condition `@init is active` et l'exclusion `without`.

## 11. Polymorphisme par les tags

```
# declare
abstract Cell
tag Active
agent RestingCell is Cell
agent ActiveCell is Cell with Active

# model
Immune -> ActiveCell when IL2 > 1
```

**Un type abstrait en sujet désigne l'ensemble de ses agents concrets** et le
comportement est **étendu** en un comportement par agent.

**Le produit doit être unique.** Deux cas :

- un seul agent concret porte le tag → il est choisi ;
- plusieurs le portent → **erreur**, avec la liste :

```
error line 14: "-> Active" is ambiguous: ActiveCell and ActiveTcell both carry the
tag Active. Name the agent you mean, or give the tag to a single one.
```

### Règles d'expansion

1. Seuls le réactif principal et les réactifs de ligne sont polymorphes. Un **produit ne
   l'est jamais** : c'est la source de l'ambiguïté, donc une erreur.
2. Un comportement polymorphe produit autant de comportements concrets que l'extension le
   demande, et le compilateur **annonce le compte** :
   `block immunity, line 3: expands to 3 concrete behaviours`.
3. La probabilité est conservée telle quelle : une cellule ne portant qu'un agent, un
   seul des comportements étendus peut s'appliquer à elle par pas.
4. Les identifiants sont attribués **après expansion**, dans l'ordre de déclaration. Deux
   compilations du même fichier donnent le même `.nbd2`.
5. Types abstraits et tags ne sont **jamais** écrits dans le fichier.

## 11bis. Héritage partiel — refuser un caractère de son parent

Un sous-type reçoit les **caractères** de son parent : ses tags et ses propriétés. La clause
`without` en retire, un par un. Elle accepte les trois sortes de caractères :

```
# declare
tag Active
tag Mobile
property masse 20
property energie 100

abstract Cell
agent Base is Cell with Active, Mobile, masse 20, energie 100
agent Sleek is Base with masse 5 without Mobile, energie
agent Dormant is Base without Active
agent Frozen is Base without croissance
```

| Type | Tags effectifs | Propriétés effectives |
|---|---|---|
| `Base` | Active, Mobile | masse 20, energie 100 |
| `Sleek` | Active | masse 5 *(redéfinie)* |
| `Dormant` | Mobile | masse 20, energie 100 |
| `Frozen` | Active, Mobile | masse 20, energie 100 |

Les règles :

1. **Un tag s'hérite.** `Dormant` porte `Mobile` sans l'avoir écrit ; sans héritage, un tag ne
   servirait qu'à l'agent qui le déclare.
2. **Une propriété s'hérite, et se redéfinit.** `Sleek` remplace la valeur de `masse` sans la
   retirer ; `energie` disparaît de son agent dans le fichier produit.
3. **Un comportement s'hérite**, parce qu'un comportement écrit sur un type s'étend à ses
   descendants (§11). `without croissance` désigne le **bloc** : le comportement n'est pas
   étendu à `Frozen`, les autres descendants le reçoivent.
4. **Un nom inconnu est une erreur.** `without` n'accepte qu'un tag déclaré, une propriété
   déclarée ou le nom d'un bloc (ou d'un libellé) de comportement : un nom mal orthographié
   arrête la compilation au lieu de ne rien retirer en silence.
5. **L'ordre de déclaration ne change rien** pour un sous-type : les tags et les propriétés
   sont résolus sur la chaîne complète des ancêtres, du plus lointain au plus proche.

Les propriétés sont écrites dans l'agent du fichier produit :

```json
"grains": [
  { "name": "Sleek", "color": "Blue", "properties": [{ "name": "masse", "default": "5" }] }
]
```

## 12. Compilation

```
1. Analyse      texte → arbre de syntaxe ; toute faute de vocabulaire est refusée ici
2. Résolution   noms → ensembles d'agents concrets (tags, types abstraits)
3. Expansion    comportements polymorphes → comportements plats
4. Émission     modèle NISMA → JSON .nbd2
5. Validation   règles de Centyllion sur le modèle étendu ; refus si non valide
```

Une erreur arrête la compilation. Aucun fichier n'est écrit tant que les cinq phases
n'ont pas réussi.

## 13. Ce que le langage ne fera pas en v1

- Héritage de corps de comportements.
- Héritage multiple, ou agents appartenant à plusieurs types abstraits.
- Formules libres dans le **niveau naturel** : tout y passe par le vocabulaire. Le niveau
  mécanique (§14) les accepte, sans quoi les modèles existants ne seraient pas
  exprimables.
- Fonctions, variables, boucles : un script décrit un modèle, pas un calcul.

## 14. Niveau mécanique — la garantie de complétude

Le bloc `## behaviour ... "Nom"` de `# model` compile les comportements simultanés avec
`enabled`, `probability`, `description`, `formula`, `actions`, `count`, `main`, `neighbour`,
`source`, `directions` et `transfer`/`transfers` ; son exemple exécutable est au
[guide, §4bis](GUIDE.md#4bis-transformer-plusieurs-cases-en-une-seule-réaction). Les
déclarations utilisent la forme naturelle (`agent Nom [Couleur]`, `field Nom`, `property …`) ;
la syntaxe historique de déclaration mécanique (`agent 0 "C_a" colour …`, `field 0 "pa" …`)
n'est pas compilée et le test de complétude 44/44 reste à faire.

Un mot par clé du format, aucune élégance recherchée. Il existe pour une seule raison :
qu'aucun modèle existant ne soit inexprimable.

```
# declare
grid 5 5
property masse 10
model "coeur" description "modèle de référence"
update sequential
agent Pivot [Blue]
agent A [Green] with masse 20
agent "B mobile" [Red] with masse 30 mob 0.1 directions left right down

# model
## behaviour 0 "Échange"
enabled yes
probability 0.25
description "échange simultané"
formula "step >= 1"
count A >= 1
main Pivot -> Pivot
neighbour A -> -1 source 0
neighbour -1 -> "B mobile" source 1 directions right down
transfer masse copy 2 to 3

# start
Pivot in (2,2)
A in (1,2)
```

Règles :

- `## behaviour` (en minuscules, suivi d'un nom entre guillemets et d'un numéro facultatif)
  ouvre un **comportement mécanique** ; les autres `## nom` restent des groupes de règles
  naturelles (`## growth`, `## behaviour of A`). Un nouveau `##` ou une nouvelle section
  termine le bloc.
- `main` est obligatoire ; `neighbour` accepte jusqu'à huit lignes ; `-1` est la case vide.
  `source` suit la numérotation historique de l'héritage d'âge (0 = centre, 1.. = voisins) ;
  `transfer` suit la numérotation 1-based de `sourceReactive` (1 = centre) et remplit la clé
  `transfers` du `.nbd2`. `directions` s'écrit en dernier sur un voisin.
- `enabled`, `probability`, `description`, `formula`, `actions`, `count` correspondent aux
  clés JSON du même nom ; `actions` et `formula` sont recopiées sans interprétation.
- Toute clé JSON du format a sa forme ici pour le comportement ; les déclarations mécaniques
  historiques et la conversion `.nbd2` → script restent hors du compilateur.
- Les identifiants sont explicites, sentinelles comprises (`-1` case vide, `-2` cases
  vides en comptage, `-3` « Any » — n'importe quel agent, `0` aucun produit).
- `formula` et `actions` acceptent le texte NetBioDyn tel quel : c'est l'échappatoire qui
  rend la complétude possible. Ces textes sont **évalués par le simulateur**, pas par NISMA :
  le compilateur les recopie sans les interpréter, et ne refuse donc aucune fonction.
  Les noms d'actions sont ceux du langage harmonisé de NF : `AddAgent`/`EraseAgent` (formes
  `rect`, `circle`, `line`, `point`, `world`), `SetField`/`AddField`/`EraseField` (formes,
  `force=`, `hardness=`, `size=`, `fill=`, `exclude=`) et `FillField`, `AddSensor`/`EraseSensor`, `AddProduct(agent, dx, dy)`
  ou `AddProduct(agent, N)`, `Set(B|M|F|S|G|X, id, ON|OFF)`, `SetBoundary`, `WriteExport`, etc.
  Les anciens noms (`AddRect`, `Add`, `Unuse`, `Within`…) sont refusés par NF.
- Les clés récentes `executionBlocks`, `measures`, `geometries`, `exports` et `variables`
  sont connues de `NISMA_Core` (voir README §2.10 et §2.12) et émises par le niveau naturel
  (`# measures`, `# geometries`, `# exports`, `# variables`) ; les blocs d'exécution restent
  une clé de lecture du format.

### Le langage des formules

NISMA ne l'évalue pas, mais il faut savoir ce qu'un modèle produit peut contenir. Les
opérateurs et les fonctions se répartissent en deux familles.

| Famille | Écritures | Où |
|---|---|---|
| Opérateurs | `+ - * / // % ^`, comparaisons, `&&`, `\|\|`, `!`, `a ? b : c` | partout |
| Mathématiques | `abs`, `cos`, `sin`, `tan`, `asin`, `acos`, `atan`, `floor`, `ceil`, `round`, `ln`, `log`, `min`, `max`, `pi`, `e` | partout |
| Booléens | `and(a, b)`, `or(a, b)`, `xor(a, b)`, `not(a)` — `xor` n'a pas d'opérateur | partout |
| Textes | `+` et `add` (concaténation dès qu'une chaîne est en jeu), `subStr`, `extract`, `insert`, `length`, `texte[i]` (1-based, hors bornes : chaîne vide) | partout |
| Conversion | `asNumeric(texte[, encodage])`, `as.numeric(…)` — encodages `"parse"`, `"prefix"`, `"hash"` (valeur dans [0, 1), pour colorer par une propriété de texte), `"length"` | partout |
| Dépendantes d'une case | `count`, `onAgent`, `hasAnyOf`/`hasAllOf`/`hasOnly`/`hasExactly`, `field(id[, dx, dy])`, `x`, `y`, `z`, `current`, `get`, `age(n)` | prédicat et actions d'un comportement, formule de champ |
| Variables globales | `get(P, nom)`, `set(P, nom, valeur)` — nom nu ou entre guillemets, variable déclarée dans `# variables` | partout où une formule ou une action est évaluée |
| Matrices | `m + n`, `m - n`, `m * n`, `m * v`, `v * m`, scalaire, `transpose(m)`, `det(m)`, `inverse(m)`, `abs(m)` (déterminant) | formules et actions |
| Toute la grille | `agent(x, y)`, `ageAt(x, y)`, `count(id, x, y)`, `count({ids}, x, y)`, `field(id, x, y)`, `step`, tests d'état `Is*` et `GetBoundary*` | condition d'un modificateur, prédicat de bloc |

L'encodage `"hash"` est ce qui permet de colorer des agents par une propriété de **texte** :
l'affichage par saturation n'encode qu'une propriété numérique, on écrit donc l'empreinte dans
une propriété numérique.

```
actions "set("teinte", product(1), asNumeric(get("code", reactive(1)), "hash"))"
```

La référence complète, contexte par contexte, est le §4.6 de l'aide des applications ; le §4.7
décrit les fonctions de texte et de booléens.
- Ce niveau n'étend rien : un comportement écrit ici vaut un comportement, sans
  polymorphisme. Tags et types abstraits n'y ont pas cours.

### Le test de complétude

```
pour chaque .nbd2 de NetBioDyn_Models/ (44 fichiers) :
    script = convertir(model)      // lecture .nbd2 → niveau mécanique
    sortie = compiler(script)      // niveau mécanique → .nbd2
    comparer(sortie, model)        // égalité sémantique du JSON
```

44/44 exigés. Un échec nomme la clé manquante. La comparaison est **sémantique** (arbre
JSON), pas textuelle : l'ordre des clés n'appartient pas au format.

### Le test de fidélité du niveau naturel

Pour les modèles sans tags ni types abstraits, compiler le script naturel doit produire
**le même JSON** que la conversion mécanique du même fichier. C'est ce test qui garantit
que le sucre ne change pas la sémantique.

## 15. Exemple complet

```
# declare
grid 100 100
seed 42
agent Cell [Lime]
agent Virus [Crimson] mob 1
agent Debris [Grey]
abstract Immune is Cell
agent RestImmune is Immune
agent ActImmune is Immune with Active
tag Active
field IL2 diff 0.3 life 4 dirs 8

# modifiers
every 50 steps: add 20 Virus in square (10,10)-(20,20)
at step 500: capture

# model
Cell produces IL2 1.0

## growth
Cell spawns when finds 3 Cell
Cell dies when finds Cell < 2 or finds Cell > 3

## immunity
Immune -> ActImmune when IL2 > 1
neighbour Virus -> Debris when finds Virus
  and finds Cell > 0
  ; set IL2 0
  ; capture

# start
500 Cell random
20 Virus random
```

Vingt-cinq lignes utiles : deux agents plus un type abstrait et un tag, un champ, deux
blocs nommés, une règle multiligne, un modificateur périodique, l'état initial.

## 16. État de l'implémentation

Un prototype du **niveau naturel** vit dans `NISMA_Lang/` ; `GUIDE.md` en est le mode
d'emploi. Deux scripts compilent et ont été vérifiés :

- `NetBioDyn_Models/Projects/GoL_Engine/game_of_life.ni` — 2 comportements ; les tables de vérité sont identiques à
  celles du modèle de référence `GoL Engine.nbd2`, et la grille animée 60 générations par
  les seuls prédicats produits suit Conway sans divergence ;
- `NetBioDyn_Models/Projects/Immunity/immunity.ni` — type abstrait, tag, champ, blocs ; `Immune -> ActImmune`
  s'étend en 2 comportements, `Cell -> Debris` en 3 (un agent concret qui a des sous-types
  désigne aussi ceux-ci).
- `NetBioDyn_Models/Projects/Capteurs/capteurs.ni` — mesures, géométrie et export : le script de démonstration des
  sections `# measures`, `# geometries` et `# exports` (§5bis) ;
- `NetBioDyn_Models/Projects/Variables/variables.ni` — variables globales typées, propriétés vecteurs/matrices et
  accès `get(P, nom)` / `set(P, nom, valeur)` (§5ter).
- `NetBioDyn_Models/Projects/Systems_demo/systems_demo.ni` — systèmes d'équations (agent, variables, champs, noyaux
  Lenia/SmoothLife) et conditions initiales (§5quater), vérifié par
  `NISMA_Lang/tests/verify_systems.py`.
- Le tiret de tête des objets n'est plus requis : les scripts et tutoriels sont écrits
  sans tiret, un tiret ou une étoile en tête reste accepté et ignoré pour les anciens
  scripts.

### Ce que l'implémentation a précisé

1. **`abstract NOM` sans parent** est autorisé : un type racine est utile et le forcer à
   hériter de quelque chose n'apporte rien.
2. **Un agent concret peut être le parent d'un type abstrait.** `abstract Immune is Cell`
   est la formulation naturelle du modèle immunitaire, et rien n'interdit qu'un agent soit
   à la fois instanciable et général.
3. **Un nom qui désigne plusieurs agents concrets s'étend** : `Cell -> Debris` produit un
   comportement par sous-type, et un comptage sur un type devient la somme des comptages
   (`(count(0)+count(3))<2`). Le compilateur annonce chaque expansion.
4. **Une règle `neighbour` n'a pas de réactif principal.** L'implémentation a montré qu'il
   fallait choisir : `neighbour Virus -> Debris` a d'abord produit un comportement dont le
   réactif principal *et* la ligne de réaction étaient Virus. Le réactif principal est
   désormais vide — sinon la règle dirait deux choses à la fois.
5. **Les tags sont résolus avant les agents** : l'ordre de déclaration ne contraint plus
   l'écriture.
6. **`every N steps` s'écrit `step % N == 0`** dans le fichier produit : `%` existe dans
   les formules de Centyllion, donc aucune mécanique nouvelle n'est nécessaire.

### Écarts assumés avec le texte ci-dessus

- `IL2 in near` n'est pas compilé (les offsets `at (dx, dy)` et les comparaisons de champs le sont) : la formule équivalente existe, la forme naturelle
  attend son tour.
- Le bloc `## behaviour` (§14) compile `enabled`, `probability`, `description`, `formula`,
  `actions`, `count`, `main`, `neighbour`, `source`, `directions` et `transfer`/`transfers`.
  Les déclarations mécaniques historiques et la conversion complète des 44 modèles de
  référence restent à faire.

## 17. Processus — proposition en cours d'essai

Un modèle NetBioDyn se lit aujourd'hui comme une liste de transformations. Ce n'est pas
ainsi qu'un biologiste décrit un phénomène : il raconte un **processus** — une cellule
passe par des états, y reste un certain temps, agit sur son voisinage, puis en sort.

Le prototype accepte une section `# process` qui décrit exactement cela. Exemple complet,
compilé et vérifié (`NetBioDyn_Models/Projects/Infection/infection.ni`) :

```
# process Cell
## Healthy
moves 0.1
becomes Infected when finds Virus >= 1

## Infected
produces IL2 0.4
stays 4 steps
becomes Sick

## Sick
a neighbour Cell becomes Infected when finds Cell >= 1
dies after 6 steps
```

### Ce que chaque ligne veut dire, et ce qu'elle devient

| Écriture | Sens | `.nbd2` |
|---|---|---|
| `## Healthy` | un état du processus | un agent `Cell.Healthy` |
| `moves 0.1` | l'agent se déplace | `movementProbability` de l'agent |
| `produces IL2 0.4` | l'état produit un champ | `fieldProductions` de l'agent |
| `becomes X when C` | sortie d'état gardée | comportement, âge remis à zéro |
| `stays 4 steps` | durée de séjour | `age >= 4` sur les sorties de l'état |
| `dies after 6 steps` | mort différée | comportement vers la case vide, `age >= 6` |
| `a neighbour T becomes U` | action sur un voisin | ligne de réaction, âge du voisin remis à zéro |

Trois décisions de compilation, toutes imposées par le moteur :

1. **un état est un agent**. C'est déjà ce que font les modèles NetBioDyn réels
   (`Axone_A`, `Axone_I`, `Pulse_I` dans Autopulse) : les états y sont des agents, sans le
   dire. NISMA le dit, et nomme les états `Agent.État`.
2. **une durée est un âge**. `stays 4 steps` ne demande rien au moteur : il pose
   `age >= 4` sur les transitions sortantes.
3. **entrer dans un état remet l'âge à zéro**. C'est `sourceReactive = -1`, qui vaut
   « aucune inheritance » : le produit naît avec l'âge 0. Sans cela, la durée mesurerait
   l'âge de la cellule depuis sa création, pas son séjour dans l'état.
   Pour une action sur un voisin, au contraire, le réactif principal reste lui-même avec
   `sourceReactive = 0` : la cellule garde son âge, seul le voisin en reçoit un neuf.

### Ce que cette forme apporte, et ce qu'elle ne règle pas

Elle apporte ce qui manquait : le **processus** est visible. On lit « saine, infectée
pendant 4 pas, malade, meurt après 6 pas » sans reconstituer l'ordre des comportements, et
les états sont nommés.

Elle ne règle pas :

- **les phases parallèles** dans un même état (faire deux choses à des rythmes différents) ;
- **la mémoire par agent** (valeur au pas précédent, compteur propre) : le moteur ne
  connaît que l'agent et l'âge ;
- **la file d'échéances partagée** (deux agents dont les dates s'entrelacent et dont
  l'ordre de traitement change le résultat) : le moteur balaie la grille, il ne saute pas
  d'une date à l'autre ;
- **les états qui ne sont pas des agents** : aujourd'hui un état change l'agent, donc
  l'identité de l'agent — un état qui ne devrait rien changer d'autre coûte une
  transformation.

Ces quatre points sont exactement la frontière entre (A) macro-syntaxe et (B) langage
autonome décrite dans `docs/revue-langages.md` §22.


## 17bis. Événements datés : ce qui est représentable

Trois familles, trois traductions. La distinction n'est pas lexicale : elle décide de ce
que le langage accepte.

| Famille | Exemple | Traduction | Statut |
|---|---|---|---|
| **Rythme régulier** | `becomes Active every 3 steps` | `step % 3 == 0` dans la condition du comportement | accepté |
| Rythme global | `every 50 steps: add 20 Virus in square (10,10)-(20,20)` | modificateur, formule `step % 50 == 0`, action dans la zone | accepté |
| **Échéance relative à l'agent** | `stays 4 steps`, `dies after 6 steps` | `age >= 4`, `age >= 6` | accepté |
| Date absolue | `at step 30: capture` | modificateur, formule `step == 30` | accepté |
| **Action spatio-temporelle** | `when IL2 < 0.01 everywhere: pause` | modificateur dont la formule mêle `step`, `field`, `count` | accepté |
| File d'échéances partagée | deux agents réveillés à des dates entrelacées, l'ordre changeant le résultat | — | **refusé** |
| Temps réel | `after 3.5 seconds` | — | **refusé** |

Le rythme d'un état se vérifie : `NetBioDyn_Models/Projects/Cycle/cycle.ni` déclare une cellule qui ne s'active que
tous les 3 pas et reste active 2 pas ; `verify_cycle.py` rejoue le modèle compilé et mesure
les écarts réels — `[3, 3, 3, 3, 3, 3, 3]` — et la durée de chaque activation — 2 pas.

```
chronologie : 1:q 2:q 3:A 4:A 5:q 6:A 7:A 8:q 9:A 10:A ...
activations aux pas : [3, 6, 9, 12, 15, 18, 21, 24]
rythme respecté : activations tous les 3 pas, durée 2 pas
```

Un rythme se pose sur une **sortie d'état**, jamais sur un effet. `produces IL2 0.4 every
3 steps` est refusé, avec la raison et la solution :

```
erreur : ligne 7: effet « produces » : un effet est permanent, il ne peut pas avoir de
rythme. Utilisez un modificateur (« every N steps: ... » dans # modifiers)
```

Un effet d'état est une propriété de l'agent (production, mobilité, perméabilité) : il n'a
pas d'occurrence, donc pas de rythme. Ce qui se répète, c'est une transition, une action de
voisinage, ou une action globale de modificateur.

La différence entre « rythme » et « file d'échéances » est celle-ci : un rythme est une
**propriété du comportement** (`step % 3 == 0` est évalué pour chaque cellule, indépendamment),
une file est un **objet partagé** dont l'état est l'ordre des dates. Le premier se traduit
par une garde, le second demanderait une structure de données dans le moteur.
