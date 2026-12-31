# Glossaire des commandes

> **Langage NISMA en mode legacy** : ne pas modifier le langage ; voir
> [`NOTICE-LANGAGE.md`](NOTICE-LANGAGE.md). Un collaborateur extérieur ou une IA
> peut créer une branche et ouvrir une pull request vers `master` (NISMA) ou
> `main` (NetBioDyn Forever), sans pouvoir pousser ni fusionner sur ces
> branches protégées.

Une entrée par mot du langage, dans l'ordre alphanumérique : d'abord les symboles et les
sections, puis les mots de A à Z. Chaque entrée donne la syntaxe exacte, ce que la commande
produit, et le piège ordinaire.

Les formes marquées **refusé** existent dans le vocabulaire du prototype mais ne sont pas
traduisibles en `.nbd2` : le compilateur les rejette avec un message explicite plutôt que de
les approximer.

**PAUL** (*Prototyping Agents and Universes Lab*) n'est pas un mot du langage : c'est l'éditeur
et la couche d'organisation d'un projet de recherche entier, au-dessus de NISMA (*NetBioDyn
Instructions for Simulation and Model Authoring*, le langage `.ni`) et de NetBioDyn Forever
(moteur `.nbd2`). Voir `docs/projets-recherche.md`.

## Symboles et sections

### `#`
Ouvre une section. Le nom qui suit décide de ce que la suite du script décrit. L'ordre des
sections est imposé : `declare`, `variables`, `measures`, `geometries`, `exports`, `modifiers`, `model`,
`process` si besoin, `systems` (alias `solvers`) si besoin, `start`.

### `# declare`
Ce qui existe : grille, graine, agents, types, tags, champs, productions.
Exemple : `# declare` puis `grid 60 60`.

### `# geometries`
Géométries : blocs `## nom` contenant `shape` et `target`. Vient après `# measures` et
avant `# exports`.

### `# measures`
Mesures (capteurs) : blocs `## nom` contenant `shape`, `property`, `cadence`. Vient après
`# declare`.

### `# variables`
Variables globales typées : une ligne `variable NOM TYPE VALEUR` par variable. Vient juste
après `# declare` et avant `# measures`. Exemple : `variable seuil double 2.5`.

### `# exports`
Exports CSV : blocs `## nom` contenant `file`, `separator`, `decimal`, `predicate`,
`column`. Vient après `# geometries`.

### `# modifiers`
Événements globaux, hors de toute cellule. Vient après `# declare` et avant `# model`.
Exemple : `every 10 steps: add 5 Food in square (2,2)-(10,10)`.

### `# model`
Les comportements : naissances, morts, transformations, productions.
Exemple : `Cell dies when finds Cell > 3`.

### `# process`
Machine à états d'un type. Chaque `##` nomme un état, et chaque état devient un agent
distinct dans le fichier produit (`Cell.Infected`).
Exemple : `# process Cell` puis `## Infected`.

### `# systems` (alias `# solvers`)
Systèmes d'équations différentielles et noyaux. Chaque système commence par
`system "Nom" ode|field|kernel …`, suivi de ses lignes `d(état)/dt = taux` et, pour un
système `field` ou `kernel`, de lignes `initial Champ = expression`. Les expressions sont
recopiées telles quelles dans `model.equationSystems`. Vient après `# process` et avant
`# start`. Exemple : `NetBioDyn_Models/Projects/Systems_demo/systems_demo.ni`.

### `# start`
État initial de la grille. Exemple : `800 Cell random`.

### `##`
Ouvre un bloc nommé dans `# model`, `# process`, `# measures`, `# geometries` ou
`# exports`. Le nom devient un préfixe dans le fichier produit (`infection/3`) ou le nom de
l'objet déclaré. Un bloc ne crée aucune variable.

### `@nom` / `@end_nom`
Ouvre / ferme un label : ensemble nommé de comportements, modificateurs, champs, mesures,
géométries et exports. Exemple : `@simu`, puis `@end_simu` ; imbrication possible
(`@special` dans `@simu`). Si le contenu est indenté, l'indentation définit la portée et
`@end_nom` reste recommandé ; sinon `@end_nom` est obligatoire. Noms uniques, sans préfixe
`end_`. Voir `activate` / `deactivate` et `without`. Les systèmes d'équations ne sont pas
des membres activables : `Set` ne connaît pas de code système (un label peut les englober
sans les basculer).

Dans une condition de modificateur : `@simu is active` (tous les membres actifs),
`@simu is inactive` (aucun actif), `@simu is partially active` (ou `partly active` :
au moins un actif et au moins un inactif). Développé en `IsActive(code, id)` ; test d'état
réservé aux modificateurs (refusé dans une condition de comportement).

### `-`
Ancienne marque d'objet, **facultative** : chaque ligne non vide est désormais une
instruction. Un tiret (ou une étoile) en tête reste accepté et ignoré pour les anciens
scripts.

### `//`
Commentaire, jusqu'à la fin de la ligne. Ignoré par le compilateur.

### `->`
Transforme : `A -> B` remplace l'agent `A` par `B`. Forme longue : `A reacts into B`.

### `;`
Sépare la règle de ses actions. `Cell -> Debris when finds Virus ; set IL2 0`.

### `[Couleur]`
Couleur facultative d'un agent ou d'un champ, entre crochets, après le nom :
`agent Cell [Lime]`. Sans couleur, NISMA en tire une dans la palette vive de Centyllion, en
évitant celles déjà prises.

**caractère** — ce qu'un type transmet à ses descendants : un tag ou une propriété. Un
comportement écrit sur le type s'étend aussi aux descendants. `without` en retire.

**déshériter** — `agent X is Parent without Mobile` : `X` ne reçoit pas le caractère nommé.
Trois sortes : un tag, une propriété, un comportement (désigné par son bloc).

**héritage partiel** — héritage d'un parent dont on refuse certains caractères. Le reste
descend normalement ; l'héritage complet reste la règle quand aucune clause `without` n'est
écrite.

**propriété** — caractéristique typée d'un agent, déclarée par `property masse 20`
(`double` par défaut) ou `property rotation matrix2 [[1, 0], [0, 1]]`, attachée par
`with masse 20` et écrite dans l'agent du fichier produit. Types : `uint`, `int`, `bool`,
`double`, `positiveDouble`, `string`, `vector2`, `vector3`, `matrix2`, `matrix3`. Elle
s'hérite comme un tag.

**Any** — « n'importe quel agent » dans une formule, sentinelle `-3`. Comme réactif d'une ligne
de réaction, il désigne une case voisine occupée quel que soit son agent ; comme réactif
principal, le comportement s'applique à tout agent. Jamais comme produit.

**asNumeric** — conversion d'un texte en nombre, `asNumeric(texte[, encodage])`. Encodages :
`"parse"` (le texte entier), `"prefix"` (le nombre en tête), `"hash"` (empreinte dans [0, 1),
stable, pour colorer par une propriété de texte), `"length"` (longueur). Alias `as.numeric`.

**formule** — texte d'expression évalué par le simulateur, recopié tel quel par NISMA : le
compilateur ne l'interprète pas. Opérateurs et fonctions mathématiques, de texte et de booléens
s'y écrivent partout ; les fonctions qui dépendent d'une case, seulement là où une case existe.

## Mots, de A à Z

### `absorbs`
Influence d'un agent sur un champ : `Agent absorbs CHAMP VALEUR`. C'est le contraire de
`produces` — l'agent consomme ou repousse au lieu d'apporter.

### `abstract`
Déclare un type qui n'apparaît jamais sur la grille et sert seulement à grouper :
`abstract Immune is Cell`. Une règle écrite sur un type abstrait est distribuée à tous ses
descendants concrets.

### `activate`
Action d'un modificateur qui rallume tous les comportements d'un bloc `##` : `activate infection`.
Exemple : `- at step 100: activate croissance`. Dans le `.nbd2`, elle devient un `Set(B, id, ON)` par
comportement du bloc. `activate self` rallume le modificateur courant (`Set(M, id, ON)`). `activate @label` rallume
l'ensemble nommé par un label (`Set(B|M|F|S|G|X, id, ON)` pour chaque membre ; voir `@nom`).
Exemple : `- at step 100: activate @init`. Symétrique : `deactivate`.

### `add`
Action d'un modificateur : dépose des agents dans une forme, ou ajoute une contribution à un
champ.
Syntaxes : `add N AGENT in square|rect|circle (…) [outline]`, `add N AGENT on line (…)-(…)`,
`add AGENT at (x,y)`, et pour les champs `add field CHAMP rect|circle|line|point|world …`
(options `force`, `hardness`, `size`, `fill/outline`, `exclude`).
Exemples : `- every 5 steps: add 3 Food in square (5,5)-(15,15)` ;
`- at step 2: add field Signal circle (25,25) 5 force 0.3 exclude all`.
Dans le `.nbd2`, `add … in square` est compilé en `AddAgent(rect, 0, agent, N, x1, y1, x2, y2)`
et `add field …` en `AddField(forme, champ, …, force=…, …)`.

### `erase`
Action d'un modificateur : efface des agents ou gomme/remplit un champ.
Agents : `erase AGENT in rect|circle … [outline]`, `erase AGENT on line …`,
`erase AGENT at (x,y)`, `erase all AGENT`, `erase agents in …` (tous les types).
Champs : `erase field CHAMP rect|circle|line|point|world … [options]` (gomme avec le profil
de poids), `erase field CHAMP` ou `erase field all` (vide un champ ou tous les champs).
Dans le `.nbd2` : `EraseAgent(…)` ou `EraseField(…)`.

### `fill`
Action d'un modificateur de champ : `fill field CHAMP at (x,y) [force 0..1] [effect replace|add]
[exclude all|none|AGENT]`. Remplissage 4-connexe depuis la case cliquée ; les agents exclus
sont des murs. Compilé en `FillField(champ, x, y, …)`.

### `field` (dans `set field`, `add field`, `erase field`, `fill field`)
Désigne une action de dessin de champ réservée aux modificateurs ; le champ est un nom déclaré
ou `all`. Les options suivent la forme : `force 0..1`, `hardness 0..1`, `size N` (point et
line), `outline` / `fill true|false` (rect, circle, world), `effect replace|add` (fill),
`exclude all|none|AGENT`. Voir `LANGAGE.md` §8ter.

### `after`
Sortie d'état après une durée : `dies after 6 steps`. Se combine avec `stays` pour exprimer
un séjour puis une disparition.

### `age`
Âge de l'agent courant, en pas depuis sa création ou depuis l'entrée dans son état.
S'emploie comme une grandeur : `age > 10`.

### `agent`
Déclare un type d'agent concret.
Syntaxe : `agent NOM [Couleur] [is PARENT] [with TAG] [mob p] [life n] [icon nom]
[size n] [walls] [desc "texte"]`.
Exemple : `agent Virus [Crimson] mob 1`.

### `alpha`
Option du noyau SmoothLife : `alpha AN AM` (seuils moyens). Dans le JSON : `alphaN` et
`alphaM`.

### `and`
Conjonction de deux conditions. Synonyme : `&&`.

### `any`
Dans un comptage de voisins : au moins un voisin occupé, quel qu'il soit.
Exemple : `Cell dies when finds any`.

### `at step`
Dans un modificateur : événement à un pas précis. `at step 30` devient `step == 30`.

### `at (dx, dy)`
Lecture ou écriture d'une propriété sur une case voisine, dans une condition ou une action :
`valeur at (0, 1) is true`, `set valeur at (-1, 1) true`. Offsets bornés à −1..1. NetBioDyn
enroule le décalage sur la grille : sur un modèle non torique (`walls`), borner `x`/`y` dans la
condition avant de lire un voisin. Utilisable aussi dans une formule : `get("valeur", 0, 1)`.

### `becomes`
Dans un processus : passage d'un état à un autre. `becomes Active` depuis l'état courant.
Une périodicité peut s'y ajouter : `becomes Active every 3 steps`.

### `beta`
Option du noyau Lenia : `beta b1 b2 …` (liste de nombres, défaut `[1.0]`).

### `birth`
Option du noyau SmoothLife : `birth b1 b2` (seuils de naissance, défaut
`0.278 0.365`).

### `cadence`
Dans une mesure : pas entre deux échantillons, `cadence 2` (défaut 1).

### `capture`
Action : prend une image de la simulation. Utilisable dans un modificateur
(`at step 40: capture`) ou après une règle.

### `column`
Dans un export : `column NOM SOURCE …` ajoute une colonne. Sources : `step`,
`total_agents`, `agent_count`, `agent_position_x`, `agent_position_y`, `agent_property`,
`measure`, `field`, `formula`.

### `core`
Option du noyau Lenia : `core polynomial|exponential|rectangular` (défaut
`polynomial`).

### `decimal`
Marque décimale d'un export : `decimal dot` (défaut) ou `decimal comma`.

### `deactivate`
Action d'un modificateur qui éteint tous les comportements d'un bloc `##` : `deactivate machine`.
Exemple : `- when get(P, fini) is true everywhere: deactivate machine`. Dans le `.nbd2`, elle devient
un `Set(B, id, OFF)` par comportement du bloc. `deactivate self` éteint le modificateur qui porte
l'action (`Set(M, id, OFF)`) : `- when get(P, fini) is true everywhere: deactivate machine ; deactivate self`.
`deactivate @label` éteint tous les membres activables du label ; `deactivate @init without
@special` exclut un ou plusieurs sous-labels (`without @a, @b`).
Symétrique : `activate`. `self` n'est valide que dans l'action d'un modificateur.

### `desc`
Description courte d'un agent, en attribut : `agent Cell [Lime] desc "cellule cible"`.

### `description`
Description textuelle, dans la déclaration du modèle :
`model "Immunité" description "Cellules infectées et réponse immune"`.

### `dies`
Disparition de l'agent. `Cell dies when finds Cell > 3`, ou `dies after 6 steps` dans un
état.

### `diff`
Vitesse de diffusion d'un champ, de 0 à 1 : `field IL2 diff 0.3 life 4 dirs 8`.

### `dirs`
Directions de diffusion d'un champ : `4` (orthogonales) ou `8` (avec les diagonales).

### `disabled`
Dans un bloc `##` de mesure, géométrie ou export : désactive l'objet (`enabled=false`).

### `dt`
Pas de temps d'un système d'équations : `dt 0.05` dans l'en-tête `system`
(défaut 1.0). Il est écrit dans `model.equationSystems[].dt`.

### `euler`
Méthode d'intégration, seule acceptée : `system "Nom" ode euler dt 0.5 …` ou
`method euler` (défaut `euler`).

### `every`
Période : `every 3 steps` devient `step % 3 == 0`. S'emploie dans un modificateur, ou sur
une sortie d'état. Un effet (`produces`, `moves`) ne prend pas de période : le compilateur le
refuse et propose un modificateur.

### `everywhere`
Portée globale d'une condition de modificateur : `when IL2 < 0.01 everywhere: pause`
interroge la grille entière, pas le voisinage d'une cellule.

### `field`
Déclare un champ continu.
Syntaxe : `field NOM [Couleur] diff D life L dirs 4|8 [opacity N]`.
Exemple : `field Grass diff 0.2 life 6 dirs 4`.

### `file`
Dans un export : `file "nom.csv"` fixe le nom du fichier CSV (obligatoire).

### `finds`
Compte les voisins, ou désigne un ensemble de voisins. Ne compte jamais la case centrale.
`finds 3 Cell`, `finds Cell < 2`, `finds Cell`, `finds any`, `finds nothing`,
`finds only Cell, Virus`.

### `get`
Lecture d'une variable globale dans une condition ou une formule : `get(P, NOM)`.
Exemple : `Proie dies when get(P, actif) is true`. Dans une formule brute, le nom peut être
écrit sans guillemets ou entre guillemets ; la variable doit être déclarée dans
`# variables`.

### `grid`
Taille de la grille : `grid 60 60` pour soixante colonnes et soixante lignes.

### `growth`
Option du noyau Lenia : `growth gaussian|polynomial|rectangular` (défaut
`gaussian`).

### `icon`
Forme de l'icône d'un agent, en attribut : `agent Cell icon circle`.

### `id`
Dans un bloc `##` de mesure, géométrie ou export : identifiant explicite (`id 2`), sinon
attribué dans l'ordre de déclaration.

### `in`
Placement d'un agent sur une case : `RestImmune in (5,5)` en pose **un**. La forme avec
compteur (`10 RestImmune in (5,5)`) est refusée par le prototype ; pour un lot, c'est
`N Agent random`. `Agent in rect (x1,y1)-(x2,y2)` remplit le rectangle, coins inclus
(une bande d'une ligne s'écrit `Bande in rect (0, 1)-(23, 1)`). Dans une action,
`add N AGENT in square (x1,y1)-(x2,y2)` désigne un rectangle.

### `initial`
Condition initiale d'un système `field` ou `kernel` : `initial Champ = expression`,
évaluée case par case au pas 1. Les champs absents gardent leur valeur courante ;
interdit pour un système `ode`. La clé JSON `initial` (objet champ → expression) est
omise si aucune condition n'est écrite.

### `inner`
Option du noyau SmoothLife : `inner N` (rayon intérieur, défaut 3 ; clé JSON
`innerRadius`).

### `into`
Seconde moitié de la forme longue de transformation : `A reacts into B`.

### `is`
Deux emplois, séparés par la section où ils vivent.
Héritage, dans `# declare` : `agent ActImmune is Immune` déclare `ActImmune` comme sous-type
de `Immune` ; `abstract Immune is Cell` fait de même pour un type abstrait. C'est le seul
opérateur d'héritage : le symbole `<` est refusé.
Égalité, dans une condition : `finds Cell is 3` vaut `finds Cell == 3` ; sur une propriété :
`valeur at (0, 1) is true`, `etat is "a"`. La négation s'écrit `is not` (`etat is not "a"` vaut
`etat != "a"`). Synonymes : `==` et `!=`.

### `kernel`
Type de système d'équations sans équations `d/dt`, à noyau de réaction-diffusion :
`system "Nom" kernel lenia dt 0.1 on field Champ …` ou `kernel smoothlife …`. Le champ
cible reçoit les réglages dans `kernel` du JSON et peut porter une ligne `initial`.

### `lets`
Perméabilité d'un agent à un champ : `Agent lets CHAMP VALEUR`.

### `life`
Demi-vie. Pour un agent : nombre de pas avant de disparaître, en attribut. Pour un champ :
demi-vie de la valeur en pas : `field Grass diff 0.2 life 6 dirs 4`.

### `matrix2` / `matrix3`
Types de propriété ou de variable globale pour une matrice carrée 2×2 ou 3×3. Valeur :
`[[a, b], [c, d]]` ou `((a, b), (c, d))` (idem 3×3).

### `mob`
Probabilité de mouvement d'un agent, attribut de `# declare` : `agent Virus mob 1`.

### `model`
Ouvre la déclaration du modèle et lui donne son nom :
`- model "Jeu de la vie" description "Automate cellulaire de Conway"`.

### `move`
Déplace l'agent du comportement d'une case : `move right`, `move left`, `move up`, `move down`
(`Move(id, dx, dy)`). Refusé dans une règle `neighbour` (pas d'agent principal à déplacer) et dans
un modificateur.

### `moves`
Effet de déplacement dans un état de processus : `moves 0.1`. Permanent tant que l'agent est
dans l'état.

### `mu`
Option du noyau Lenia : `mu 0.15` (défaut 0.15).

### `near`
Valeur d'un champ chez un voisin. **Refusé** : non traduisible en `.nbd2`. Le compilateur
renvoie vers le niveau mécanique, où la formule s'écrit directement.

### `neighbour`
Sujet d'une règle : agit sur un voisin, pas sur la cellule courante.
`neighbour Virus -> Debris when finds Virus`.

### `not`
Négation d'une condition. Synonyme : `!`. Exemple : `Cell dies when not (finds Cell >= 2)`.

### `nothing`
Aucun voisin occupé : `Cell spawns when finds nothing`.

### `ode`
Type de système d'équations différentielles ordinaires : `system "Nom" ode euler dt 0.5
on agent Agent` ou `on variables`, suivi des lignes `d(état)/dt = taux`. Les cibles
doivent être numériques ; `initial` est refusé.

### `only`
Aucun type de voisin hors de la liste : `finds only Cell, Virus`.

### `opacity`
Opacité d'affichage d'un champ, en pourcentage : `field IL2 diff 0.3 life 4 dirs 8 opacity 40`.

### `or`
Disjonction de deux conditions. Synonyme : `||`.

### `outer`
Option du noyau SmoothLife : `outer N` (rayon extérieur, défaut 9 ; clé JSON
`radius`).

### `p`
Probabilité d'une règle : en tête de ligne (`p 0.2`) ou en tête de bloc, où elle s'applique
à chaque règle du bloc, indépendamment.

### `pause`
Action : met la simulation en pause. Utilisable dans un modificateur :
`when IL2 < 0.01 everywhere: pause`.

### `predicate`
Dans une géométrie (`target … predicate "…"`) ou un export (`predicate "…"`) : formule
booléenne facultative.

### `process`
Section de processus : `# process Cell`. Un seul processus par type.

### `produces`
Production d'un champ par un agent : `Cell produces IL2 1.0`. Permanent : aucun rythme.

### `rand`
Tirage aléatoire dans une action de propriété : `set valeur rand("bool", "bernoulli", 0.4)`. Lois :
`rand("int", "uniform", a, b)`, `rand("double", "gauss", m, s)`, `rand("double", "exponential", taux)`,
`rand("int", "poisson", m)`, `rand("bool", "bernoulli", p)` (ou `"binomial"`),
`rand("int", "binomial", n, p)`, `rand("string", n, "ACGT")`. Le flux est propre à chaque case :
reproductible à graine égale. Le type produit doit correspondre à la propriété.

### `random`
Placement au hasard dans `# start` : `800 Cell random` pose huit cents cellules sur des
cases libres. Le tirage suit `seed`, donc il est reproductible.

### `rect`
Rectangle de `# start` : `Agent in rect (x1,y1)-(x2,y2)` pose un agent sur **chaque** case
du rectangle, coins inclus, dans l'ordre des y puis des x. Une bande horizontale tient en
une instruction : `Bande in rect (0, 1)-(23, 1)`. Les coordonnées sont vérifiées contre la
grille ; un coin à l'envers est accepté, le rectangle est le même.

### `rank`
Option du noyau Lenia : `rank N` (défaut 1).

### `reacts`
Forme longue de la transformation : `A reacts into B`.

### `remembers`
Mémoire par agent. **Refusé** : une cellule de `.nbd2` ne connaît que son agent et son âge.

### `seed`
Graine du hasard : `seed 42`. Deux compilations de la même graine produisent le même
fichier, couleurs tirées comprises.

### `separator`
Séparateur de colonnes d'un export : `separator tab` (défaut), `comma`, `semicolon`, `pipe`
ou `slash`.

### `set`
Action sur un champ de la cellule courante : `set CHAMP VALEUR` (`; set IL2 0`), sur une propriété de
l'agent ou d'un voisin : `set etat "c"`, `set valeur at (0, 1) false`, `set masse masse / 2`
(expression numérique sur la même propriété), ou écriture d'une variable globale :
`set(P, NOM, VALEUR)` (`set(P, seuil, get(P, seuil) + 0.5)`), variable déclarée dans `# variables`.
Une propriété texte s'écrit entre guillemets, un booléen `true`/`false` ; la valeur d'un `set`
de propriété peut aussi être un tirage `rand(...)` du bon type.

### `shape`
Forme d'une mesure ou d'une géométrie : `shape point X Y`, `line X Y W H`,
`rect X1 Y1 X2 Y2`, `circle CX CY R`, `stencil X Y "texte"`, avec `mode sub` ou `outline`.

### `sigma`
Option du noyau Lenia : `sigma 0.015` (défaut 0.015).

### `size`
Taille relative de l'icône d'un agent, en attribut : `agent Cell icon circle size 1.4`.

### `spawns`
Naissance : une cellule vide devient l'agent. `Cell spawns when finds 3 Cell`.

### `stays`
Durée de séjour dans un état : `stays 4 steps`. Se compile en `age >= 4` sur les sorties de
l'état, l'âge étant remis à zéro à l'entrée.

### `step`
Numéro du pas courant. S'emploie dans une condition (`step % 3 == 0`) et dans les
modificateurs (`at step 30`, `every 5 steps`).

### `substeps`
Nombre de sous-pas par pas d'un système : `substeps N` (défaut 1, omis alors dans le
JSON).

### `survival`
Option du noyau SmoothLife : `survival s1 s2` (seuils de survie, défaut
`0.267 0.445`).

### `system`
Déclare un système d'équations dans `# systems` : `system "Nom" ode|field|kernel … on …`,
puis ses équations `d(état)/dt = taux` et ses éventuelles conditions
`initial Champ = expression`. Exemple : `system "Chaleur" field euler dt 0.05 on field State`.

### `tag`
Étiquette, qui n'est pas un type : `tag Active`. Un agent la porte avec
`agent ActImmune is Immune with Active`.

### `target`
Dans une géométrie : `target agent AGENT open|blocked` ou
`target field CHAMP neumann|transparent|dirichlet [valeur]`, avec `predicate "…"` facultatif.

### `update`
Plan de mise à jour : `update parallel` (défaut) ou `update sequential`.

### `variable`
Déclare une variable globale typée dans `# variables` :
`variable NOM TYPE VALEUR`. Types : `uint`, `int`, `bool`, `double`, `positiveDouble`,
`string`, `vector2`, `vector3`, `matrix2`, `matrix3`. Exemple : `variable seuil double 2.5`.
Elle est lue par `get(P, NOM)` et modifiée par `set(P, NOM, VALEUR)`.

### `vector2` / `vector3`
Types de propriété ou de variable globale pour un vecteur à deux ou trois nombres. Valeur :
`[a, b]` ou `(a, b)` (et `[a, b, c]` / `(a, b, c)`).

### `x`
Coordonnée horizontale de la case de l'agent, en condition de comportement : `x == 0`, `x > 0`,
`x < 23`. Avec `y` et `z`, elle borne un déplacement ou protège une lecture par offset sur une
grille non torique. Refusé dans la condition d'un modificateur.

### `walls`
Bords imperméables pour un agent, au lieu du tore par défaut : `agent Debris [Grey] walls`.

### `waits`
Attente d'événement. **Refusé** : le moteur avance par pas, sans file d'échéances.
Synonyme refusé : `await`.

### `when`
Introduit la condition d'une règle ou d'une sortie d'état :
`- Cell dies when finds Cell > 3`.

### `with`
Introduit les tags d'un sous-type : `agent ActImmune is Immune with Active`.

### `without`
Retire un caractère hérité du parent : `agent Sleek is Base without Mobile, energie`.
Dans une action de label, exclut des sous-labels de la cible : `deactivate @simu without
@special` (plusieurs : `without @a, @b`). Voir `@nom` et `deactivate`.

### `y`
Coordonnée verticale de la case de l'agent, en condition de comportement : `y == 1`, `y > 0`.
Voir `x`. `z` existe pour la troisième dimension.

## Bloc mécanique `## behaviour`

`## behaviour [numéro] "Nom"` dans `# model` déclare un comportement simultané
mécanique (voir `GUIDE.md` §4bis et `LANGAGE.md` §14). Lignes reconnues dans
le bloc :

- `enabled yes|no` : activation (défaut `yes`) ;
- `probability 0..1` : probabilité commune du comportement (défaut `1`) ;
- `description "…"` : description libre ;
- `formula "…"` et `actions "…"` : texte NetBioDyn recopié tel quel ;
- `count AGENT OPÉRATEUR N` : comptage de voisins (`is`, `is not`, `<`, `<=`,
  `>`, `>=` ; `-1` tous les voisins occupés, `-2` cases vides) ;
- `main AGENT -> AGENT [source N]` : ligne principale obligatoire ;
- `neighbour AGENT -> AGENT [source N] [directions …]` : jusqu'à huit lignes
  voisines ; `-1` désigne une case vide ;
- `source 0|1|…|-1` : héritage d'âge historique (0 = centre, 1.. = voisins) ;
- `directions left|up|right|down|leftUp|rightUp|rightDown|leftDown` : limite
  les positions d'un voisin ou la mobilité d'un agent ;
- `transfer` (ou `transfers`) `PROPRIÉTÉ copy|transfer|add|sub SOURCE [to
  PRODUIT]` : clé `transfers` du `.nbd2` (SOURCE 1-based : 1 = centre ;
  PRODUIT 1-based : 1 = produit principal, 2.. = produits des voisins ;
  omis = produit de la ligne).
