# NISMA — guide du modélisateur

> **Langage NISMA en mode legacy.** Ce langage ne doit pas être modifié par
> d'autres auteurs que Nicolas Glade, y compris par une IA ou un agent : voir
> [`NOTICE-LANGAGE.md`](NOTICE-LANGAGE.md). Un collaborateur extérieur ou une
> IA peut créer une branche et ouvrir une pull request vers `master` (NISMA)
> ou `main` (NetBioDyn Forever), mais ne peut pas pousser ni fusionner sur ces
> branches protégées. Toute évolution du langage doit être autorisée et
> validée par Nicolas Glade.

Ce guide décrit le langage NISMA tel qu'il est **aujourd'hui implémenté**, pas tel qu'il
devrait être un jour. Chaque exemple de ce document a été compilé et exécuté.

Un script décrit une simulation complète ; le compilateur en produit un fichier `.nbd2`
que NetBioDyn ouvre et fait tourner. Vingt lignes de texte remplacent plusieurs
kilo-octets de JSON.

```
# declare
grid 50 50
agent Cell [Lime]

# model
Cell spawns when finds 3 Cell
Cell dies when finds Cell < 2 or finds Cell > 3

# start
178 Cell random
```

## 1. Premier essai

```
cd NISMA
/workspace/dotnet/dotnet run --project NISMA_Lang -- NetBioDyn_Models/Projects/GoL_Engine/game_of_life.ni -o /tmp/gol.nbd2
```

Le compilateur affiche ce qu'il a compris :

```
écrit /tmp/gol.nbd2
1 agent(s), 0 champ(s), 2 comportement(s), 0 modificateur(s), 2500 cellule(s)
```

Ouvrez `/tmp/gol.nbd2` dans Centyllion : le modèle se charge, les deux comportements sont
dans l'explorateur, la grille est peuplée. Le fichier produit est un `.nbd2` ordinaire —
rien dans NetBioDyn ne sait qu'il vient d'un script.

Si le script contient une faute, le compilateur la nomme et s'arrête, sans rien écrire :

```
erreur : ligne 9: « Active » est ambigu : A, B répondent tous à ce nom. Nommez l'agent voulu.
```

## 2. Les sections

Un script se lit comme un document : `#` pour une section, `##` pour un bloc nommé.
**Chaque ligne non vide est une instruction : aucun tiret n'est nécessaire.** Les
commentaires commencent par `//`.

| Section | Ce qu'on y met |
|---|---|
| `# declare` | la grille, la graine, les agents, les types, les tags, les champs |
| `# variables` | les variables globales typées (nom, type, valeur initiale) |
| `# measures` | les capteurs (formes, propriétés, cadence), en blocs `## nom` |
| `# geometries` | les géométries (formes, cibles agent/champ), en blocs `## nom` |
| `# exports` | les exports CSV (fichier, séparateurs, prédicat, colonnes), en blocs `## nom` |
| `# modifiers` | les actions globales : tous les N pas, au pas N, sous condition |
| `# model` | les comportements, groupés en blocs si on veut |
| `# process` | les processus (états, durées, transitions) |
| `# systems` (alias `# solvers`) | les systèmes d'équations (agents, variables, champs) et noyaux Lenia / SmoothLife |
| `# start` | qui est où au premier pas |

L'ordre est imposé ; une section vide peut être omise. **L'indentation ne veut rien
dire** : elle ne sert qu'à l'œil. Une instruction se poursuit sur la ligne suivante si
celle-ci commence par `and`, `or`, `;`, `,` ou `)`, ou si une parenthèse reste ouverte.
Un tiret ou une étoile en tête reste accepté (ignoré) pour les anciens scripts.

## 3. Déclarer ce qui existe

```
# declare
model "Immunité" description "Cellules infectées et réponse immune"
grid 60 60
update parallel
seed 7

agent Cell [Lime]
agent Virus [Crimson] mob 1
agent Debris [Grey] walls

abstract Immune is Cell
agent RestImmune is Immune
agent ActImmune is Immune with Active
tag Active

field IL2 diff 0.3 life 4 dirs 8
Cell produces IL2 1.0
```

- `agent NOM` crée un agent. La couleur est **facultative**, entre crochets :
  `agent Cell [Lime]`. Sans couleur, NISMA en tire une dans la palette vive de
  Centyllion, en évitant celles déjà prises — la règle exacte de NetBioDyn quand on crée
  un agent. Le tirage suit `seed`, donc deux compilations donnent le même fichier.
  Attributs facultatifs : `mob` (probabilité de mouvement), `life` (demi-vie), `icon`,
  `size`, `desc`, et `walls` (bords imperméables au lieu du tore par défaut).
- `abstract NOM is PARENT` crée un type qui **n'existe pas** dans le fichier produit : il ne
  sert qu'à regrouper des agents (`abstract Immune is Cell`). Un sous-type reçoit les tags, les
  propriétés et les comportements de son parent ; la clause `without` en retire (`agent Sleek is
  Base with masse 5 without Mobile, energie`, cf. LANGAGE.md §11bis). `abstract NOM` sans parent
  déclare une famille racine.
- `agent NOM is PARENT with TAG` crée un sous-type. Le mot `is` remplace le symbole `<`,
  désormais refusé. Un seul parent, couleur facultative après les tags
  (`agent ActImmune is Immune with Active [Crimson]`). Sans couleur, il reçoit la sienne :
  deux agents distincts doivent se distinguer sur la grille.
- `property NOM VALEUR` déclare une propriété numérique (`double`) ; la forme typée
  `property NOM TYPE VALEUR` accepte `uint`, `int`, `bool`, `double`, `positiveDouble`,
  `string`, `vector2`, `vector3`, `matrix2` et `matrix3` :
  `property rotation matrix2 [[1, 0], [0, 1]]`. Les vecteurs s'écrivent `[a, b]` ou
  `(a, b)`, les matrices `[[a, b], [c, d]]` ou `((a, b), (c, d))`.
- `field NOM [Couleur] diff D life L dirs 4|8` : couleur facultative, `diff` la vitesse de
  diffusion (0 à 1, `0` par défaut), `life` la demi-vie en pas (`0` ou `Inf` pour une demi-vie
  infinie), `dirs` le nombre de directions (4 ou 8).
- `Agent produces CHAMP VALEUR` : production. `absorbs` pour l'influence, `lets` pour la
  perméabilité.

Les tags peuvent être déclarés après les agents qui les portent : le compilateur lit
toutes les déclarations avant de résoudre les noms.

## 3bis. Mesures, géométries, exports

Trois sections s'ajoutent après `declare`, chacune organisée en blocs `## nom`.

```
# measures
## Zone
shape circle 15 15 8
property proies count Proie
property masse_totale sum masse
cadence 2

# geometries
## Mur
shape line 5 5 20 0
target agent Predateur open
target field IL2 dirichlet 0.5

# exports
## Suivi
file "suivi.csv"
separator semicolon
predicate "step % 2 == 0"
column pas step
column proies agent_count Proie
column zone measure Zone proies
column libre formula number "step * 2"
```

Formes : `shape point X Y`, `shape line X Y W H`, `shape rect X1 Y1 X2 Y2`,
`shape circle CX CY R`, `shape stencil X Y "texte"` ; `mode sub` retire les cases,
`outline` ne garde que le contour (rect/circle).

Mesures : `property NOM count|density AGENT`, `property NOM sum|mean|min|max PROPRIETE`,
`property NOM area`, `cadence N`, `disabled`, `description "…"`, `id N`.

Géométries : `target agent AGENT open|blocked [predicate "…"]` (`all` pour tous),
`target field CHAMP neumann|transparent|dirichlet [valeur] [predicate "…"]`.

Exports : `file "nom.csv"` obligatoire, `separator tab|comma|semicolon|pipe|slash`,
`decimal dot|comma`, `predicate "…"`, et des colonnes :
`step`, `total_agents`, `agent_count AGENT`, `agent_position_x [AGENT]`,
`agent_position_y [AGENT]`, `agent_property PROPRIETE AGRÉGAT [AGENT]`,
`measure MESURE PROPRIETE`, `field CHAMP AGRÉGAT`,
`formula [number|boolean|string] "…"`.

Le détail et les exemples complets sont dans `LANGAGE.md` §5bis et
`NetBioDyn_Models/Projects/Capteurs/capteurs.ni`.

## 3ter. Variables globales et matrices

La section `# variables`, juste après `# declare` et avant `# measures`, déclare des
variables globales typées. Elles se lisent par `get(P, nom)` dans les conditions et les
formules, et s'écrivent par `set(P, nom, valeur)` dans les actions et les méta-actions.

```
# declare
model "Variables" description "Seuil global et matrice de rotation"
grid 30 30
property rotation matrix2 [[1, 0], [0, 1]]
agent Proie [Lime] with rotation ((0, 1), (-1, 0))

# variables
variable seuil double 2.5
variable actif bool true
variable etiquette string "cellule"
variable cible vector2 (4, 5)
variable orientation matrix2 ((0, -1), (1, 0))
variable repere matrix3 [[1, 0, 0], [0, 1, 0], [0, 0, 1]]

# modifiers
every 5 steps: set(P, seuil, get(P, seuil) + 0.5)
when get(P, actif) is true everywhere: pause

# model
## croissance
Proie spawns when finds Proie >= 2 and get(P, seuil) > 1
Proie dies when get(P, actif) is true

# start
10 Proie random
```

- `variable NOM TYPE VALEUR` : types `uint`, `int`, `bool`, `double`, `positiveDouble`,
  `string`, `vector2`, `vector3`, `matrix2`, `matrix3` ; une chaîne s'écrit entre
  guillemets ; les vecteurs acceptent `[a, b]` et `(a, b)`, les matrices
  `[[a, b], [c, d]]` et `((a, b), (c, d))`.
- `get(P, seuil) > 1` ou `get(P, actif)` dans une condition ; `get(P, seuil)` seul dans une
  formule ou une expression d'action.
- `set(P, seuil, get(P, seuil) + 0.5)` dans un modificateur ou une action de comportement.
- Les matrices et vecteurs sont aussi des types de propriété (`property`, `with`) ; les
  opérations `+`, `-`, `*`, `transpose`, `det`, `inverse`, `abs` sont celles du moteur
  NetBioDyn. Exemple complet : `NetBioDyn_Models/Projects/Variables/variables.ni`.

## 4. Écrire ce qui se passe

Cinq formes, pas une de plus.

```
# model
Cell produces IL2 1.0

Cell spawns when finds 3 Cell
Cell dies when finds Cell < 2 or finds Cell > 3
Virus -> Debris when finds Cell > 0
neighbour Virus -> Debris when finds Virus
```

| Forme | Sens |
|---|---|
| `A produces F V` | production du champ F par A |
| `A spawns` | une cellule vide devient A |
| `A dies` | l'agent disparaît |
| `A -> B` | A devient B (forme longue : `A reacts into B`) |
| `neighbour A -> B` | un voisin A devient B |

Une ligne peut porter une étiquette, qui devient le nom du comportement dans NetBioDyn :

```
Birth: Cell spawns when finds 3 Cell
```

Sans étiquette, le nom est fabriqué (`Cell spawns`, `Cell -> Debris`), et préfixé par le
nom du bloc s'il y en a un.

Une règle `neighbour` n'a **pas** de réactif principal : elle décrit une ligne de
réaction, ce qui se passe chez un voisin. C'est exactement la différence entre « cette
cellule devient » et « son voisin devient ».

Après `;`, une action peut aussi écrire une propriété ou déplacer l'agent :

```
# model
Tete -> Tete when (etat is "a" or etat is "b") and x < 23 and valeur at (0, 1) is true ; set etat "b" ; set valeur at (0, 1) false ; move right
```

| Action | Effet |
|---|---|
| `set masse 30` | écrit la propriété `masse` de l'agent |
| `set valeur at (0, 1) false` | écrit la propriété d'un voisin, à l'offset `(dx, dy)` |
| `set masse masse / 2` | expression numérique sur la propriété courante |
| `set valeur rand("bool", "bernoulli", 0.4)` | tirage aléatoire (lois de NetBioDyn) |
| `move right` / `left` / `up` / `down` | déplace l'agent d'une case |

Un texte s'écrit entre guillemets. `move` et `set PROP` sont refusés dans une règle
`neighbour` (pas d'agent principal) et dans un modificateur ; une condition de
modificateur ne lit pas de propriété d'agent. Sur une grille non torique (attribut
`walls`), borner `x`/`y` dans la condition avant de lire un offset : NetBioDyn enroule
les décalages.

## 4bis. Transformer plusieurs cases en une seule réaction

Le bloc `## behaviour ... "Nom"` de `# model` décrit un **comportement
mécanique** : NetBioDyn vérifie que toutes les cases requises sont disponibles
et applique le centre et ses voisins en un seul comportement. C'est la forme
de référence pour exprimer un comportement simultané ; les blocs `## growth`
ordinaires restent des groupes de règles naturelles.

```
# declare
grid 5 5
property masse 10
agent Pivot [Blue]
agent A [Green] with masse 20
agent "B mobile" [Red] with masse 30 mob 0.1 directions left right down

# model
## behaviour 0 "Échange"
enabled yes
description "un voisin A laisse la place à un B mobile"
probability 0.25
count A >= 1
main Pivot -> Pivot
neighbour A -> -1 source 0
neighbour -1 -> "B mobile" source 1 directions right down
transfer masse copy 2 to 3

# start
Pivot in (2,2)
A in (1,2)
```

Le pivot reste en place. Avec une probabilité commune de 0,25, un voisin A
disparaît et un B mobile apparaît dans une case vide à droite ou en bas du
pivot ; le nouveau B hérite de l'âge de A (`source 1`) et de la propriété
`masse` lue sur A (`transfer masse copy 2 to 3`).

- En-tête : `## behaviour [numéro] "Nom"` dans `# model`. Le nom est entre
  guillemets ; le numéro est facultatif et, s'il est présent, doit valoir
  l'indice du comportement à partir de zéro, après expansion des règles
  précédentes. Un nouveau titre `##` ou une nouvelle section termine le bloc.
- Écrivez une seule ligne `main` pour le centre et jusqu'à huit lignes
  `neighbour`, une par case voisine distincte. La flèche sépare l'état initial
  de l'état final. `-1` désigne une case vide de chaque côté de la flèche.
- Utilisez un nom d'agent concret (entre guillemets s'il contient des espaces)
  ou son numéro à partir de zéro dans l'ordre des agents concrets déclarés.
- `source 0` désigne le centre, `source 1` le premier voisin et ainsi de suite ;
  `source -1` désactive l'héritage d'âge. C'est la forme héritée de
  l'héritage d'âge ; pour les propriétés, préférez `transfer` ci-dessous.
  Par défaut, le centre conserve son âge s'il était occupé et les produits
  voisins démarrent sans âge hérité.
- `directions` s'écrit en dernier sur un voisin (`left`, `up`, `right`, `down`,
  `leftUp`, `rightUp`, `rightDown`, `leftDown`) ; omis, NetBioDyn utilise ses
  quatre directions orthogonales par défaut. Sur un agent, `directions` limite
  sa mobilité.
- `enabled yes|no` (défaut `yes`), `probability 0..1` (défaut `1`),
  `description "…"`, `formula "…"` et `actions "…"` : `formula` et `actions`
  sont recopiées telles quelles dans le `.nbd2` et évaluées par NetBioDyn.
  Plusieurs lignes `actions` sont réunies par `; `.
- `count AGENT OPÉRATEUR N` ajoute un comptage de voisins : `AGENT` est un nom
  ou un numéro, `-1` compte tous les voisins occupés et `-2` les cases vides ;
  `OPÉRATEUR` vaut `is`, `is not`, `<`, `<=`, `>`, `>=`. Plusieurs lignes
  `count` sont combinées par ET.
- `transfer` (ou `transfers`) `PROPRIÉTÉ copy|transfer|add|sub SOURCE [to
  PRODUIT]` remplit la clé `transfers` du `.nbd2` : `SOURCE` est numéroté à
  partir de 1 (`1` = centre, `2` = premier voisin, …) et `PRODUIT` à partir de
  1 (`1` = produit principal, `2` = produit de la première ligne `neighbour`, … ;
  omis = produit de la ligne). `age` est la propriété par défaut.

## 5. Décrire les conditions

`finds` compte les voisins ; le reste compare une grandeur.

| Écriture | Sens |
|---|---|
| `finds 3 Cell` | exactement trois voisins de type Cell |
| `finds Cell < 2` | moins de deux |
| `finds Cell` | au moins un |
| `finds any` | au moins un voisin occupé, quel qu'il soit |
| `finds nothing` | aucun voisin occupé |
| `finds only Cell, Virus` | aucun type de voisin hors de la liste |
| `IL2 > 1` | valeur du champ sur la cellule courante |
| `age > 10` | âge de l'agent |
| `get(P, seuil) > 1` | variable globale déclarée dans `# variables` |
| `get(P, actif)` | variable booléenne globale |
| `measure("Agregation", "densite") > get(P, seuil)` | propriété d'une mesure déclarée dans `# measures` |
| `masse >= 30` | propriété numérique de l'agent (case courante) |
| `valeur at (0, 1) is true` | propriété lue à l'offset `(dx, dy)` (−1..1) |
| `etat is "a"` / `etat is not "a"` | propriété texte : égalité / différence |
| `x > 0`, `x < 23`, `y`, `z` | coordonnées de l'agent (conditions de comportement seulement) |
| `at step 10` | numéro de pas |
| `not` / `!`, `and` / `&&`, `or` / `||` | combinaison, les deux écritures au choix |
| `( )` | groupement, imbriquable |

Les comptages portent sur les huit voisins ; la case centrale n'est jamais comptée.

Les connecteurs s'écrivent en mots ou en symboles, et rien n'interdit de les mêler :

```
Cell -> Virus when finds Virus >= 3 or (finds Cell < 2 && IL2 > 0.5)
Cell dies when !(finds Cell >= 2) and age > 10
```

Une règle longue se coupe sur plusieurs lignes : il suffit que la ligne suivante commence
par un connecteur, ou que la ligne courante se termine par l'un d'eux.

```
Cell dies when finds Cell >= 2 and
  (finds Virus >= 1 || IL2 > 0.9)
```

Le compilateur choisit la forme la plus éditable dans NetBioDyn : une conjonction de
comptages et de comparaisons de champs devient des prédicats graphiques (`count`, `field`,
`age`), le reste devient une formule. La sémantique est la même ; seule la facilité de
retouche ensuite change.

Un comptage sur un **type** (`finds Cell < 2` quand `Cell` a des sous-types) devient une
somme : `(count(0)+count(3)+count(4))<2`. C'est ce que veut dire « moins de deux cellules,
toutes sortes confondues ».

## 6. Types, tags, polymorphisme

C'est la raison d'être du langage : NetBioDyn ne sait pas écrire « n'importe quelle
cellule immunitaire devient active ».

```
# declare
abstract Immune is Cell
agent RestImmune is Immune
agent ActImmune is Immune with Active
tag Active

# model
Immune -> ActImmune when IL2 > 1
```

`Immune` n'est pas un agent : c'est un nom qui désigne deux agents concrets. Le
comportement est donc **étendu** en deux :

```
activation/1 : RestImmune -> ActImmune   quand IL2 > 1
activation/2 : ActImmune   -> ActImmune  quand IL2 > 1
```

Le compilateur l'annonce, pour qu'on ne s'étonne pas du nombre de comportements produits :

```
note : ligne 21 : « Immune » s'étend en 2 comportements
```

La seconde ligne transforme un agent en lui-même : elle ne change rien à l'état, mais
elle réinitialise son âge. C'est le comportement de NetBioDyn, pas un effet du langage.

**Un produit ambigu est une erreur, jamais un choix.** Si deux agents portent le tag
`Active`, écrire `-> Active` s'arrête :

```
erreur : ligne 9: « Active » est ambigu : A, B répondent tous à ce nom. Nommez l'agent voulu.
```

Il faut décider : soit un seul agent porte le tag, soit on nomme l'agent voulu. Le
compilateur refuse de tirer à pile ou face à votre place.

## 7. Blocs, probabilités, modificateurs

Un `##` ouvre un bloc nommé. Il ne crée aucune variable : il donne un nom à un groupe de
règles, et ce nom devient un préfixe dans le fichier produit (`infection/3`).

```
# model
## infection
p 0.2
neighbour Virus -> Debris when finds Virus
  ; set IL2 0
```

`p 0.2` en tête de bloc s'applique à **chaque règle du bloc, indépendamment** : ce n'est
pas une probabilité de groupe. Une règle qui porte son propre `p` l'emporte.

Les actions suivent `;` et s'exécutent quand la règle se déclenche : `pause`, `capture`,
`set CHAMP VALEUR` (sur la cellule courante), `set(P, NOM, VALEUR)` (variable globale).
Dans un modificateur, les actions de dessin complètent les formes d'agents et de champs :
`add N AGENT in square (x1,y1)-(x2,y2) [outline]`, `add … in circle (x,y) R`, `add … on line`,
`add AGENT at (x,y)`, `erase AGENT …`, et pour les champs `set field CHAMP rect …`,
`add field CHAMP circle …`, `erase field CHAMP line … size 3`, `fill field CHAMP at (x,y)
force 0.7 effect add exclude all`, `erase field all`. Voir `LANGAGE.md` §8ter pour la
grammaire complète et les options (`force`, `hardness`, `size`, `fill/outline`, `effect`,
`exclude`). Le compilateur écrit ces actions dans le langage harmonisé de NetBioDyn Forever
(`add … in square` devient `AddAgent(rect, 0, agent, N, x1, y1, x2, y2)` ; `set field …`
devient `SetField(rect, …)`).

Les modificateurs sont des actions globales, hors de toute cellule :

```
# modifiers
every 10 steps: add 5 Food in square (2,2)-(10,10)
at step 30: capture
when IL2 < 0.01 everywhere: pause
when get(P, fini) is true everywhere: deactivate machine ; deactivate self
at step 1: fill field Signal at (12,12) force 0.8 exclude all
at step 2: erase field Signal line (2,2)-(30,30) size 3 hardness 0.8
```

`every N steps` devient `step % N == 0`, `at step N` devient `step == N` : le fichier
produit reste un `.nbd2` ordinaire, sans mécanisme nouveau. Plusieurs actions d'un même
modificateur se séparent par `;`. `deactivate BLOC` éteint un bloc `##` de `# model` ;
`deactivate self` éteint le modificateur lui-même (`Set(M, id, OFF)`) — utile quand il a fini
son travail, comme dans la machine de Turing (`NetBioDyn_Models/Projects/TuringMachine/turing.ni`).

### Labels `@nom`

Un label nomme une partie du script, pas forcément un bloc `##` : il peut contenir des
comportements, des modificateurs, des mesures, des géométries, des exports et des champs,
sur plusieurs sections. Il s'ouvre par `@nom` et se ferme par `@end_nom` ; s'il est indenté,
l'indentation définit aussi sa portée (et `@end_nom` reste accepté). L'atelier indente
automatiquement la ligne suivant `@nom`.

```
@init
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
  Proie -> Proie when masse < 12
  @special
    ## predation
    Predateur -> Predateur when finds Proie >= 1
  @end_special
@end_simu
```

Un sous-label (`@special` dans `@simu`) appartient aussi à son parent : `deactivate @simu`
l'éteint, `deactivate @simu without @special` l'exclut. Plusieurs exclusions :
`without @a, @b`. Un code sans label n'est pas modifié par cette syntaxe.

La condition d'un modificateur peut lire l'état d'un label : `@init is active` (tous les
membres actifs), `@init is inactive` (aucun), `@simu is partially active` (mélange). Ces
tests d'état ne s'écrivent pas dans la condition d'un comportement :

```
when @init is active everywhere: set(P, phase, 1)
when @simu is partially active everywhere: capture
```

## 7bis. Décrire un processus

Quand un agent traverse des états, la section `# process` remplace avantageusement une
liste de transformations. On y nomme les états, les durées et les effets :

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

Trois choses à savoir :

- `Cell` n'est plus un agent : chaque état devient un agent `Cell.Healthy`,
  `Cell.Infected`, `Cell.Sick`. Le premier état reprend la couleur de l'agent, les autres
  en reçoivent une pour rester visibles sur la grille.
- `stays 4 steps` se compile en `age >= 4` sur les sorties de l'état, et l'entrée dans un
  état remet l'âge à zéro : la durée mesure le séjour, pas la vie de la cellule.
- dans `# start`, `Cell` désigne le premier état déclaré : `800 Cell random` peuple des
  cellules saines.
- un rythme s'écrit sur une **sortie d'état** : `becomes Active every 3 steps` devient
  `step % 3 == 0` sur cette sortie. Pour un rythme global, on utilise un modificateur. Un
  effet (`produces`, `moves`) ne prend pas de rythme : il est permanent, et le compilateur
  le refuse en indiquant le modificateur à écrire à la place.

CE QUI N'EST PAS ENCORE LÀ : phases parallèles dans un état, mémoire par agent, événements
datés. Ce sont les limites du moteur, pas celles de la syntaxe.

## 7ter. Décrire des équations avec `# systems`

La section `# systems` (on peut aussi écrire `# solvers`) déclare des systèmes
d'équations différentielles sur un agent, des variables globales ou des champs, ainsi
que des noyaux Lenia / SmoothLife :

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

system "Lenia" kernel lenia dt 0.1 on field State radius 13 core polynomial rank 1 beta 1 mu 0.15 sigma 0.015
  initial State = 0.5 + 0.1 * sin(0.2 * x) * cos(0.2 * y)
```

- `ode` cible `on agent Agent` (chaque `d(propriété)/dt` vise une propriété numérique de
  l'agent) ou `on variables` (variables numériques de `# variables`) ;
- `edp` (alias `field`) cible `on field Champ` ou `on fields A, B` : chaque champ ciblé a
  exactement son équation, avec `laplacian`, `gradx`, `grady` et `chemotaxis(n, c, chi, g0)`
  disponibles (les opérateurs de dérivation sont refusés hors EDP) ;
- `formula` (alias `champ`) cible aussi des champs : le taux s'ajoute à la diffusion, la
  production et la demi-vie intégrées du champ, sans `laplacian` ;
- `kernel lenia` accepte `radius`, `core`, `rank`, `beta`, `growth`, `mu`, `sigma` ;
  `kernel smoothlife` accepte `inner`, `outer`, `birth b1 b2`, `survival s1 s2`,
  `alpha an am` ;
- `initial Champ = expression` (systèmes `edp`/`field`, `formula`/`champ` et `kernel`
  seulement) donne la condition initiale évaluée case par case au pas 1 ;
- les taux sont recopiés tels quels dans le `.nbd2` (`model.equationSystems`) ; les variables
  globales déclarées dans `# variables` y sont lisibles par leur nom nu (`Du * laplacian(U)`) ou
  avec `get(P, Du)`, les noms `x`, `y`, `z`, `step` et `current` restant réservés au moteur.
  Exemples complets : `NetBioDyn_Models/Projects/Systems_demo/systems_demo.ni`, `NetBioDyn_Models/Projects/Champ_formule/champ_formule.ni`,
  `NetBioDyn_Models/Projects/Turing_spots/turing_spots.ni` (variables `Du` et `Dv`), `NetBioDyn_Models/Projects/Dictyostelium_pde/dictyostelium_pde.ni`
  `NetBioDyn_Models/Projects/Dictyostelium_hybrid/dictyostelium_hybrid.ni` (oscillateur excitable par amibe, doc
  `docs/dictyostelium-modele-hybride.md` ; `NetBioDyn_Models/Projects/Dictyostelium_hybrid/dictyostelium_hybrid.ni` porte
  l'hétérogénéité développementale, le relais et les spirales) et
  `NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2/dictyostelium_hybrid_v2.ni` (zoom `dx = 0.5`, 100 × 100, 1500 amibes ; doc
  `docs/dictyostelium-modele-hybride-v2.md`), les modèles portés `NetBioDyn_Models/Projects/Lenia_solver/lenia.ni` et
  `NetBioDyn_Models/Projects/SmoothLife_solver/smoothlife.ni`, et les exemples magnétiques et mécaniques `NetBioDyn_Models/Projects/Ising_domains/ising_domains.ni`,
  `NetBioDyn_Models/Projects/XY_spins/xy_spins.ni`, `NetBioDyn_Models/Projects/Lattice_gas/lattice_gas.ni` et `NetBioDyn_Models/Projects/Membrane_wave/membrane_wave.ni` (vérifiés par
  `verify_systems.py`, `verify_champ.py`, `verify_kernels.py`, `verify_dictyostelium.py`,
  `verify_dictyostelium_v2.py` et `verify_magnetic_mechanical.py`).

## 8. Peupler la grille

```
# start
800 Cell random
40 Virus random
RestImmune in (5,5)
Bande in rect (0, 1)-(23, 1)
```

`N Agent random` place N agents sur des cellules libres, en tirant dans l'ordre des
déclarations ; `seed` rend le tirage reproductible. `Agent in (x,y)` pose **un** agent sur
une case précise : le prototype n'accepte pas encore de compteur devant cette forme
(`10 RestImmune in (5,5)` est refusé). `Agent in rect (x1,y1)-(x2,y2)` remplit toutes les
cases du rectangle, coins inclus — une bande d'une ligne s'écrit donc
`Bande in rect (0, 1)-(23, 1)`, en une instruction. Les valeurs initiales des propriétés
viennent du défaut du type ; pour un mélange aléatoire, une règle de comportement au
premier pas fait `set PROP rand(...)` (voir `NetBioDyn_Models/Projects/TuringMachine/turing.ni`).

## 9. Ce que le prototype ne fait pas encore

Le prototype couvre le cœur du langage, pas son pourtour. Ne sont pas implémentés :

- `IL2 in near` (valeur d'un champ chez un voisin) — utilisez `IL2 at (dx, dy)` ou une
  formule brute ;
- l'import de motif dans `# start` (`from "glider.rle"`) ;
- les actions autres que `pause`, `capture`, `set`, `add CHAMP delta`,
  `set(P, nom, valeur)`, `add … in square` ;
- les attributs de champ `wall` et `torus` ;
- la variante mécanique des systèmes d'équations (`system 0 kind …`) : seule la forme
  naturelle de `# systems` est acceptée ;
- la syntaxe de déclaration mécanique historique (`agent 0 "C_a" colour …`,
  `field 0 "pa" …`) : les déclarations passent par la forme naturelle, tandis que les blocs
  `## behaviour` couvrent `enabled`, `probability`, `description`, `formula`, `actions`,
  `count`, `main`, `neighbour`, `source`, `directions` et `transfer`/`transfers` ;
- la conversion `.nbd2` → script.

Ces limites sont dans le code, pas dans la conception : chaque forme manquante a déjà sa
place dans la grammaire.

## 10. Pour le programmeur

Trois fichiers, trois responsabilités :

| Fichier | Rôle |
|---|---|
| `Lexer.cs` | découpe en objets logiques (sections, lignes, continuations), puis en tokens |
| `Parser.cs` | tokens → `Script` (déclarations, règles, conditions, état initial) |
| `Compiler.cs` | `Script` → `NbdModel` : résolution des noms, expansion, émission |

Ajouter une forme de condition se fait à trois endroits : `ReadAtom` dans le `Parser`,
un cas dans `TryStructured` (forme graphique) et un cas dans `ToFormula` (forme formule).
Oublier le troisième donne une condition silencieusement ignorée — c'est le seul piège
réel de cette architecture, et la raison pour laquelle chaque condition doit être testée
sur les deux chemins.

Garanties tenues par le compilateur :

- **identifiants déterministes** : attribués dans l'ordre de déclaration, après
  expansion ; deux compilations du même script donnent le même fichier ;
- **aucun fichier écrit en cas d'erreur** : les cinq phases passent ou rien ne sort ;
- **erreurs situées** : le numéro de ligne est celui du script, jamais celui du JSON.

Le test du jeu de la vie vérifie les trois choses qui comptent, sans faire confiance au
compilateur :

```
python3 NISMA_Lang/tests/verify_game_of_life.py /tmp/gol.nbd2 \
    "../NetBioDyn_Models/GoL Engine.nbd2"
```

- les tables de vérité des prédicats produits sont comparées à celles du modèle de
  référence de NetBioDyn ;
- la grille produite est animée 60 générations par ces seuls prédicats, et comparée à une
  implémentation de Conway écrite dans le script de test ;
- la structure (un agent, deux comportements) est vérifiée.

Sortie obtenue :

```
table naissance : 000100000
table mort      : 110011111
référence : GoL Engine.nbd2 — tables identiques
grille 50x50, 178 cellules vivantes au départ
60 générations : identiques à Conway, sans divergence
```
