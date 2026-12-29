# NISMA — Documentation technique du projet

**NISMA** (NetBioDyn Instructions for Simulation and Model Authoring) est une
bibliothèque C# (.NET 8.0) qui capture le modèle objet des simulations
NetBioDyn, le sérialise au format `.netbiodyn` et génère les fichiers de
simulation importables dans **Centyllion**.

Ce document décrit l'état actuel du code (commenté exhaustivement en XML),
le schéma `.netbiodyn` (aligné sur le schéma Kotlin `ModelAndSimulation`
de `centyllion-app`), les exemples, les règles de validation Centyllion,
la méta-modélisation et les contraintes d'import connues.

---

## 1. Structure du projet

```
NISMA/
├── README.md                      # Historique de développement
├── modelisation.md                # Sémantique du format JSON (rappel)
├── PROJECT_DOCUMENTATION.md       # ← Ce fichier
├── models/                        # Fichiers de test (.json, .netbiodyn)
├── NISMA_Core/                    # Bibliothèque métier (projet console de démo)
│   ├── NISMA_Core.csproj          # Liste explicite des 7 fichiers compilés (cf. §6.7)
│   ├── Grain.cs                   # Classe Grain (+ classe BoundaryConditions, cf. §2.4)
│   ├── Behaviour.cs               # Classe Behaviour + Predicate/AgentCountPredicate/FieldPredicate/Reaction
│   ├── Field.cs                   # Classe Field (champ / grille, propriété toric, parois)
│   ├── ModelElements.cs           # Blocs d'exécution, mesures, géométries, exports, transferts
│   ├── Simulation.cs              # Simulation + SimulationSettings (état initial)
│   ├── JsonUtils.cs               # Sérialisation .netbiodyn (NbdModel/Model + JsonUtils.SaveNbd)
│   ├── ModelWrapper.cs            # Wrapper legacy, non compilé (cf. §6.7)
│   ├── Program.cs                 # Point d'entrée de démo, non compilé (cf. §6.7)
│   └── sub classes/
│       ├── GrainModel.cs          # GrainModel + méta-modélisation (non compilé)
│       ├── FieldTools.cs          # Paires production/influence/perméabilité
│       └── Database.cs            # Constantes : icônes FontAwesome 5.0.9, couleurs CSS, directions
└── Exemples/
    ├── SimSimple/NISMA_Core/      # Exemple 1 : pas d'héritage
    ├── SimMoyen/NISMA_Core/       # Exemple 2 : héritage + comportements génériques
    ├── SimComplexe/NISMA_Core/    # Exemple 3 : champs + nombreux agents
    └── SimAutoPulse/NISMA_Core/   # Exemple 4 : réimplémentation d'autopulse_gradient.netbiodyn
```

Chaque exemple est un projet autonome (`nbd.csproj`, .NET 8.0) qui crée un
modèle, un état initial de simulation et l'écris dans `models/*.netbiodyn`.

---

## 2. Format `.netbiodyn` (schéma Centyllion)

Le format `.netbiodyn` est un JSON dont la racine correspond exactement à la
classe Kotlin `ModelAndSimulation` (`centyllion-app/core/.../model.kt`) :

```jsonc
{
  "model": {                      // GrainModel
    "name": "…",
    "description": "…",
    "grains":       [ /* Grain[] */ ],
    "behaviours":   [ /* Behaviour[] */ ],
    "executionBlocks": [ /* ExecutionBlock[] */ ],
    "fields":       [ /* Field[] */ ],
    "modifiers":    [ /* SimulationModifier[] */ ],
    "measures":     [ /* Measure[] */ ],
    "geometries":   [ /* Geometry[] */ ],
    "exports":      [ /* Export[] */ ]
  },
  "simulation": {                 // Simulation
    "name": "…",
    "description": "…",
    "settings": {
      "size": 100,                // taille d'un côté de la grille (préréglage carré)
      "customWidth": 0,           // > 0 avec customHeight : grille rectangulaire
      "customHeight": 0,          // omis quand 0
      "showGrid": true,
      "gridTextureUrl": null,
      "backgroundColor": null
    },
    "agents": [ /* Int[] */ ],    // taille = settings.size * settings.size
    "assets":  [ /* Asset3d[] */ ],
    "width": 100,                 // = settings.size
    "height": 100,                // = settings.size
    "depth": 1
  },
  "thumbnail": ""                 // String (vignette, souvent vide)
}
```

### 2.1 `model` — le modèle de simulation

| Propriété | Type | Note |
|---|---|---|
| `name` / `description` | `string` | |
| `agents` | `Agent[]` | id ≥ 0, `color` CSS, `icon` FontAwesome, `invisible`, `size` ∈ [1,5], `halfLife` ≥ 0, `movementProbability` ∈ [0,1], `allowedDirection` (8 directions), `fieldProductions`/`fieldInfluences` ∈ [-1,1] par champ, `fieldPermeable` ∈ [0,1] par champ, `boundaryConditions` (parois `left/right/top/bottom`, défaut torique, cf. §2.4), `properties` (`[{name, type, default}]`, propriétés typées héritées du type parent, cf. LANGAGE.md §11bis ; types `uint`, `int`, `bool`, `double`, `positiveDouble`, `string`, `vector2`, `vector3`, `matrix2`, `matrix3`) |
| `behaviours` | `Behaviour[]` | `id` (affiché `Nom (id)`, cible de `Set(B, id, ON|OFF)`, omis si 0), `enabled` (défaut `true`, écrit seulement si `false`), `mainReactiveId` **obligatoire** (≥ 0), `probability` ∈ [0,1], `agePredicate` {`op`,`constant`} et `agePredicates` (lignes supplémentaires « âge de la simulation », ET entre elles), `fieldPredicates`, `reaction[]` (chaque réaction : `reactiveId`, `productId`, `allowedDirection`, `sourceReactive` = héritage d'âge, cf. §2.5), `fieldInfluences`, `formula` (condition optionnelle), `actions` (listes d'actions impératives optionnelles, omises si vides), `agentCountPredicates` (prédicats de count sur les voisins, cf. §2.4) |
| `fields` | `Field[]` | `description`, `speed` ∈ [0,1], `halfLife` ≥ 0, `formula` (évaluée dynamiquement), `opacity` ∈ [0,100] (défaut 100, omis à 100 ; n'affecte que l'affichage), `toric` (défaut `true` = torique, cf. §2.4) |
| `modifiers` | `SimulationModifier[]` | `formula` (condition, évaluée **une fois par pas**, hors case courante), `actions` (méta-actions, cf. §2.6), `probability` ∈ [0,1] (défaut 1), `enabled` (défaut `true`, écrit seulement si `false`), `id` (cible de `Set(M, id, ON|OFF)`, omis si 0) |
| `executionBlocks` | `ExecutionBlock[]` | blocs d'exécution (`behaviours`, probabilité, prédicats, `enabled`) ; omis si vide |
| `measures` | `Measure[]` | capteurs : formes `point`/`line`/`rect`/`circle`/`stencil` (`mode` `add`/`sub`, `fill`), propriétés (`operation`, `agent`, `property`), `cadence`, `enabled` |
| `geometries` | `Geometry[]` | masque de formes et table de `targets` `agent` (`agent`, `open`, `predicate`) ou `field` (`field`, `mode` `n`/`t`/`d`, `value`, `predicate`) ; ancienne clé `boundaries` lue pour migration |
| `exports` | `Export[]` | colonnes typées CSV (`source`, `formula`, `measure`, `measureProperty`, `agent`, `property`, `aggregate`, `field`), `fileName`, séparateurs, `predicate` |
| `variables` | `GlobalVariable[]` | variables globales typées (`name`, `type` omis si `double`, `value` omis si `"0"`), cf. §2.8 |

Champs associés (alignés sur NF, décembre 2026) : `agents[].initialAge`,
`agents[].properties[].type` (`double` par défaut, omis), `behaviours[].transfers` et
`reactions[].transfers` (`PropertyTransfer`), `behaviours[].boundaryConditions`,
`behaviours[].grainProxy` (`agentId`, `kind`), `fields[].walls` (`FieldWalls` :
`left`/`right`/`top`/`bottom` ∈ `TORIC`/`NEUMANN`/`DIRICHLET`, valeurs Dirichlet),
`simulation.seed` et `settings.saturationMin`. Les classes correspondantes sont dans
`NISMA_Core/ModelElements.cs` et `NISMA_Core/JsonUtils.cs` les nettoie sans perte.

**`fieldPredicates` — format objet.** Chaque prédicat de champ est sérialisé
comme un objet `{ "first": <idChamp>, "second": { "op": "…", "constant": n } }`
et non comme un tableau. Côté NISMA, la classe `FieldPredicate` porte les
propriétés `First` (id du champ) et `Second` (un `Predicate`) ; le convertisseur
`FieldPredicateConverter` (dans `JsonUtils.cs`) garantit la forme objet attendue
par Centyllion lors de la (dé)sérialisation.

### 2.2 `simulation` — l'état initial

- **`settings.size`** : taille d'un côté de la grille (préréglage carré).
- **`settings.customWidth`** / **`settings.customHeight`** : taille personnalisée,
  utilisée à la place de `size` quand les deux sont > 0 ; omises quand nulles.
  `width` / `height` de `simulation` doivent refléter la taille effective
  (`customWidth`/`customHeight` si elles sont définies, `size` sinon).
- **`settings.showGrid`**, **`settings.gridTextureUrl`**, **`settings.backgroundColor`** :
  affichage de la grille (booléen, défaut `true`) et décoration ; écrits seulement
  s'ils diffèrent du défaut.
- **`agents`** : vecteur plat de `Int` de longueur **`size * size`**
  (contrainte `agentsSize = size * size` de Centyllion). Chaque case vaut
  `-1` (case vide) ou l'**id d'un agent**.
- **`width`/`height`/`depth`** : redondants avec `settings.size` / `depth`
  (marqués « TODO remove from serialization » côté Kotlin) mais toujours
  émis pour compatibilité.
- **`assets`** : liste d'`Asset3d` (généralement vide).

`JsonUtils.cs` (`NbdUtils.SaveNbd`) assemble le bloc complet
`{ model, simulation, thumbnail }` ; la cohérence `agents.Length == size²`
doit être garantie par le code créant la simulation (chaque `Program.cs`
construit `Agents` en conséquence, cf. commentaires de section).

### 2.3 Écarts entre le cœur et les exemples

| Aspect | `NISMA_Core/` (cœur) | Exemples |
|---|---|---|
| `fieldPredicates` | sérialisés `{first, second}` via `FieldPredicateConverter` | idem (identiques au cœur) |
| `Simulation` | constructeur avec `Asset3d` (démo de `ToString`) | mêmes classes, usage direct |
| `Agent`/`Behaviour` | `[JsonIgnore(WhenWritingDefault)]` sur les propriétés optionnelles | SimAutoPulse : `[JsonIgnore(Condition = WhenWritingDefault)]` sur les propriétés par défaut |

### 2.4 Contrat de sérialisation des options de bordure et de count (2026-11-12)

Alignement sur le contrat d'écriture de CentyllionExtend (Kotlin
`@EncodeDefault(EncodeDefault.Mode.ALWAYS)` sur les champs correspondants).
Règles d'écriture :

| JSON | Règle d'écriture | Règle de lecture (rétrocompatible) |
|---|---|---|
| `agents[].boundaryConditions` `{left,right,top,bottom}` | omis si l'agent est torique partout ; sinon **les 4 parois sont toujours écrites** explicitement | parois absentes = `true` : un fichier legacy partiel (ex. `{"left":false}`) reste lisible |
| `fields[].toric` | omis si `true` ; écrit `false` seulement si imperméable | absent = torique |
| `behaviours[].agentCountPredicates` `[ {agentId,op,count} ]` | omis si liste vide ; chaque prédicat présent **écrit toujours** `agentId`, `op` et `count` (même aux valeurs par défaut) | liste absente = vide |

Sémantique :

- `boundaryConditions` : chaque paroi autorise l'agent à traverser la bordure
  correspondante (retour torique). Défaut : torique dans les 4 directions.
  L'asymétrie est autorisée (ex. `left:false, right:true` : un agent du bord
  gauche ne traverse pas en allant à gauche, un agent du bord droit traverse
  en allant à droite).
- `toric` (champ) : `false` = bordure imperméable, la diffusion ne traverse
  pas les bords de la grille (au mieux, sans solveur numérique dédié).
- `agentCountPredicates` : prédicat sur le nombre de voisins ; `agentId < 0`
  compte tout agent voisin occupé (8 directions, valeur 0-8) ; `op` ∈
  `Equals`, `NotEquals`, `LessThan`, `LessThanOrEquals`, `GreaterThan`,
  `GreaterThanOrEquals`.

Côté C# : classes `BoundaryConditions` (`Agent.cs`) et `AgentCountPredicate`
(`Behaviour.cs`), propriétés nullable `Agent.BoundaryConditions`
(+ `EffectiveBoundaryConditions`), `Field.Toric` (+ `IsToric`),
`Behaviour.AgentCountPredicates`. `JsonUtils.SaveNbd` applique le nettoyage
correspondant (suppression si valeur par défaut/vide). Détails complets dans
README §4.1ter. Vérifié par build de la solution et test console (16/16).

---

### 2.5 Contrat de round-trip complet (2026-11-20)

Toute la sauvegarde CentyllionExtend doit survivre à un chargement puis une
réécriture par NISMA, **quel que soit le mode d'édition** (normal ou expert) :
la sérialisation porte sur le modèle, pas sur l'interface.

Clés ajoutées au modèle C# pour ne plus les perdre :

| Clé | Type C# | Règle d'écriture |
|---|---|---|
| `reaction[].sourceReactive` | `int?` (`Reaction.SourceReactive`) | omis si `< 0` ; `0` conservé (héritage d'âge depuis le réactif principal) |
| `behaviours[].agePredicates` | `List<Predicate>?` (`Behaviour.AgePredicates`) | omis si vide ; chaque ligne est un `{op, constant}` comme `agePredicate` (ET avec lui) |
| `agents[].invisible` | `bool?` (`Agent.Invisible`) | omis si `false` |
| `fields[].description` | `string?` (`Field.Description`) | omis si vide |
| `simulation.settings.{showGrid,gridTextureUrl,backgroundColor}` | `bool?`/`string?` | `showGrid` omis si `true`, chaînes omises si vides |
| `simulation.assets[].{opacity,x,y,z,xScale,yScale,zScale,xRotation,yRotation,zRotation}` | `double?` | omis si absents (`name` n'est pas écrit par Centyllion) |

Corrections de nettoyage complémentaires : `BoundaryConditions.IsToric` porte
`[JsonIgnore]` (il était écrit dans le fichier) ; les chaînes vides `color`/`name`
des agents, comportements et champs et les collections vides
`model.agents|behaviours|fields` ne sont plus écrites.

**Vérification** : un fichier synthétique produit par le sérialiseur Kotlin
(tous les prédicats, réactions avec `sourceReactive`, actions, formule,
`toric`, `boundaryConditions`, `updatePlan` séquentiel, `settings`) est chargé
par `NISMA_Core`, réécrit par `JsonUtils.SaveNbd`, puis comparé nœud par nœud au
fichier d'origine : 0 clé perdue, 0 clé ajoutée, 0 valeur modifiée.
`model.name` et `model.description` sont désormais **conservés** quand ils sont
renseignés et omis quand ils sont vides ou blancs, exactement comme Centyllion
les écrit : les supprimer sans condition faisait perdre le titre et la
description de tout modèle produit par l'interface web dès qu'il passait par
NISMA. Les 44 modèles de `NetBioDyn_Models/` ne portent ni l'un ni l'autre, donc
leur sortie reste identique.

**Compatibilité** : les fichiers anciens (sans ces clés) restent lisibles
(valeurs par défaut). Les fichiers produits par cette version contiennent des
clés que `centyllion-app` d'origine refuse (son `Json` par défaut n'active pas
`ignoreUnknownKeys`) : ils ne sont donc pas chargeables par l'ancienne version,
ce qui est accepté.

---

### 2.6 Modificateurs de simulation et méta-actions (2026-11-23)

Un **modificateur** porte une condition (`formula`) et des **méta-actions**
(`actions`) agissant sur la simulation entière. Il est évalué **une seule fois
par pas**, après les comportements, et sa condition est évaluée **hors de toute
case courante** : on y dispose de `step`, `agent(x, y)`, `age(x, y)`,
`count(id, x, y)`, `field(id, x, y)` et des fonctions de test
`IsActive(id)`, `IsInactive(id)`, `IsInUse(id)`, `IsNotInUse(id)` — mais pas de
`x`, `y`, `z`, ni de `age(n)`, `count(agentId)` ou `field(id)` sans coordonnées.

Méta-actions admises dans `actions` (et **interdites** dans `actions` d'un
comportement, où le validateur les refuse), dans le langage harmonisé de NF :

- agents : `AddAgent(rect|circle|line|point|world, id, agent, N…[, fill])`,
  `EraseAgent(rect|circle|line|point|world, id, [agent,] …[, fill])` ;
- champs : `SetField(rect|circle|line|point|world, champ, …)` (remplacer), `AddField(...)`
  (ajouter), `EraseField(...)` (gommer), `FillField(champ, x, y, …)` (remplir), avec options
  nommées `force=`, `hardness=`, `size=`, `fill=`, `effect=`, `exclude=` ;
- capteurs : `AddSensor(rect|circle|line|point|world, id, sensor, N…[, fill])`,
  `EraseSensor(rect|circle|line|point|world, id, [sensor,] …[, fill])` ;
- divers : `Pause()`, `Capture()`, `RunOneStep()`, `Rewind()`, `Restart()`,
  `WriteExport(id)` ;
- activation : `Set(B|M|F|S|G|X, id, ON|OFF)` (comportement, modificateur, champ,
  mesure, géométrie, export) ;
- bornes : `SetBoundary(A|B|F, [id,] L|R|U|D, N|T|D[, valeur])` et
  `SetBoundary(G, id, champ, N|T|D[, valeur])`.

Sémantique utile pour les exemples : `AddAgent` tire les positions parmi les
**cases vides** de la zone (tirage sans remise, au plus N) ; une méta-action ne s'exécute
qu'**une fois par modificateur et par pas**. Exemple complet, au format `.nbd2` :

```json
"modifiers": [
  { "name": "Modificateur", "formula": "step == 10",
    "actions": "AddAgent(rect, 0, 1, 50, 10, 10, 20, 20), Set(M, 0, OFF)" }
]
```

Ce modificateur ajoute cinquante agents de type 1 dans le rectangle
(10,10)-(20,20) au pas 10, puis s'éteint lui-même. Les méta-actions de comportement
utilisent `AddProduct(agent, dx, dy)` (dans le voisinage) ou `AddProduct(agent, N)`,
`Remove(id, dx, dy)`, `Move(…)`, `SetField(…)`, `AddField(…)`, `ClearField(…)`.

**Extension de fichier.** Centyllion enregistre désormais en **`.nbd2`** ; le
contenu est le même JSON que `.netbiodyn`, que les fichiers historiques restent
lisibles (bouton « Charger » / « Import »).

### 2.7 Langage naturel : mesures, géométries, exports et tiret facultatif (2026-12-18)

Le compilateur `NISMA_Lang` accepte trois sections supplémentaires, dans l'ordre
`declare`, `variables`, `measures`, `geometries`, `exports`, `modifiers`, `model`, `process`, `start` :

- `# measures` : blocs `## nom` avec `shape point|line|rect|circle|stencil …`,
  `property NOM count|density|sum|mean|min|max|area …`, `cadence`, `disabled`,
  `description`, `id` ;
- `# geometries` : blocs `## nom` avec `shape …` et
  `target agent AGENT open|blocked [predicate "…"]` (`all`), ou
  `target field CHAMP neumann|transparent|dirichlet [valeur] [predicate "…"]` ;
- `# exports` : blocs `## nom` avec `file "nom.csv"` (obligatoire), `separator`,
  `decimal`, `predicate`, `disabled`, `description`, `id` et des lignes
  `column NOM <source> …` (`step`, `total_agents`, `agent_count`,
  `agent_position_x`, `agent_position_y`, `agent_property`, `measure`, `field`,
  `formula`).

Les formes, cibles et colonnes sont converties en `MeasureShape`, `BoundaryTarget` et
`ExportColumn` (`NISMA_Core/ModelElements.cs`) ; les noms d'agents, champs et mesures sont
résolus à la compilation ; les identifiants sont attribués dans l'ordre de déclaration sauf
`id N`. Spécification et exemples : `LANGAGE.md` §5bis, `GUIDE.md` §3bis,
`NetBioDyn_Models/Projects/Capteurs/capteurs.ni`.

Le tiret de tête des objets n'est plus exigé par le lexeur : chaque ligne non vide est un
objet logique. Un tiret ou une étoile en tête reste accepté et retiré pour lire les anciens
scripts ; les scripts, tutoriels et exemples de la documentation sont désormais sans tiret.

### 2.8 Variables globales, matrices et propriétés typées (2026-12-18)

- **Schéma** : `Model.Variables` (`NISMA_Core/GlobalVariable.cs`) sérialise `model.variables`
  avec `name`, `type` (omis si `double`) et `value` (omis si `"0"`). La collection vide est
  omise. Les types de valeur sont ceux de NF : `uint`, `int`, `bool`, `double`,
  `positiveDouble`, `string`, `vector2`, `vector3`, `matrix2`, `matrix3`.
- **Propriétés d'agent** : `GrainProperty.Type` porte ces mêmes types, matrices comprises ;
  `property NOM VALEUR` reste `double`, `property NOM TYPE VALEUR` déclare un type explicite,
  et les valeurs de `with` acceptent vecteurs et matrices. Chaque littéral est validé à la
  compilation par `NISMA_Lang/Literals.cs` (formes `[a, b]`/`(a, b)` et
  `[[a, b], [c, d]]`/`((a, b), (c, d))`).
- **Langage** : section `# variables` avec `variable NOM TYPE VALEUR` ; conditions
  `get(P, NOM)` (éventuellement comparée à un nombre, un booléen ou une chaîne) ; actions et
  méta-actions `set(P, NOM, VALEUR)`. Les noms de variables sont résolus à la compilation.
- **Exemple** : `NetBioDyn_Models/Projects/Variables/variables.ni` ; documentation : `LANGAGE.md` §5ter, `GUIDE.md`
  §3ter, `GLOSSAIRE.md`, tutoriel `06-variables-et-matrices.md`.

### 2.9 Propriétés en condition, actions de propriété, déplacement, aléatoire (2026-12-18)

- **Conditions** : `PROP op VALEUR` (nombre, booléen, texte entre guillemets) lit une
  propriété de l'agent sur sa case ; `PROP at (dx, dy) op VALEUR` lit celle d'une case
  voisine (offset borné à −1..1) ; `is` / `is not` valent `==` / `!=` ; `x`, `y`, `z`
  sont comparables dans une condition de comportement. Prix à payer : NetBioDyn enroule
  les offsets ; sur un modèle non torique (`walls`), la condition borne `x`/`y` avant la
  lecture. Une propriété lue dans la condition d'un modificateur est refusée avec un
  message explicite.
- **Actions** : `set PROP VALEUR` et `set PROP at (dx, dy) VALEUR` écrivent une propriété
  de l'agent ou d'un voisin ; `VALEUR` est un littéral du type, une expression numérique
  sur la même propriété (`set masse masse / 2` → `get("masse")/2`) ou un tirage `rand`
  compatible (`rand("bool", "bernoulli", 0.4)`). Les chaînes sont ré-émises entre
  guillemets par le lecteur de jetons.
- **Déplacement** : `move right|left|up|down` émet `Move(id, 0, 0, dx, dy)` pour l'agent
  du comportement ; refusé dans une règle `neighbour` et dans un modificateur.
- **Formules** : `get("prop", dx, dy)` ; `x`/`y`/`z` et `step` dans les formules de
  comportement. La grille non carrée est écrite explicitement dans `simulation.width` /
  `simulation.height` (sans quoi Centyllion la ramène à 100×100).
- **Démos** : `NetBioDyn_Models/Projects/TuringMachine/turing.ni` (bande non torique d'un seul type `Bande` à propriété
  booléenne `valeur`, remplie par `Bande in rect (0, 1)-(23, 1)`, tête `Tete` à quatre états
  textuels, huit règles `move right`/`left`, initialisation aléatoire par `rand`, modificateur
  `deactivate machine` sur la variable `fini`) et `NetBioDyn_Models/Projects/Mass_geom2/mass_geom2.ni` (fondé sur la galerie
  `MASS_geom2`). Contrôles : `NISMA_Lang/tests/verify_turing.py` et `verify_mass_geom2.py`.
- **`# start`** : `Agent in rect (x1, y1)-(x2, y2)` remplit le rectangle, coins inclus.
- **Audit** : `docs/actions-predicats-nf.md` recense les actions, méta-actions et prédicats de
  NF et leur équivalent NISMA (naturel ou mécanique §14). Côté NF, l'affichage d'une propriété
  booléenne lit désormais 0/1 sur une échelle fixe (`fde3d791`), sans quoi la barre d'affichage
  faisait disparaître les agents et peignait une bande FALSE à saturation 1.0.
- **Atelier** : le bouton « Télécharger » devient « Enregistrer sous » (sélecteur natif,
  nom et emplacement choisis, dernier dossier retenu par handle IndexedDB + `startIn`,
  repli Blob + `download`), voir `NISMA_Ide/README.md`.

### 2.10 Modificateur auto-désactivé et actions multiples (2026-12-19)

- `# modifiers` accepte plusieurs actions par ligne, séparées par `;` ; `Parser.ActionsText`
  produit une liste (`ModifierDecl.Actions`), `Compiler.AddModifiers` combine les actions
  compilées en `"; "`.
- `deactivate self` / `activate self` : uniquement dans l'action d'un modificateur, émet
  `Set(M, id, OFF|ON)` avec l'`id` du modificateur (`index` dans la liste, 0 par défaut) ;
  refusé dans un comportement et hors modificateur. `self` n'est pas réservé ailleurs.
- `NetBioDyn_Models/Projects/TuringMachine/turing.ni` : `when get(P, fini) is true everywhere: deactivate machine ; deactivate self` ;
  `verify_turing.py` attend `Set(B, 1..8, OFF); Set(M, 0, OFF)` ; vérifié dans le moteur NF
  (modificateur éteint au pas suivant la pose de `fini`, comportements 1..8 éteints, bande triée).

### 2.11 Labels `@nom` et portée par indentation (2026-12-19)

- `@nom` ouvre un label, `@end_nom` le ferme ; portée explicite ou par indentation (si le
  premier contenu est indenté plus que le label, le déindent ferme ; `@end_nom` accepté).
  Noms uniques ; préfixe `end_` réservé ; code sans label inchangé.
- Le label rassemble les objets activables de toutes les sections (`B`, `M`, `F`, `S`, `G`,
  `X`) ; un sous-label est inclus dans son parent. `activate` / `deactivate @label [without
  @sous_label, …]` s'étendent en `Set(code, id, ON|OFF)` (ordre B, M, F, S, G, X puis id).
  Les labels ne figurent pas dans le `.nbd2` ; ce ne sont pas des blocs d'exécution EB.
- Implémentation : `Lexer.SignificantLines` garde l'indentation, `Lexer.Read` tient la pile
  d'`OpenLabel` et émet un marqueur `@nom` (`LogicalItem.Labels` = parents), `Parser` remplit
  `Script.Labels` et attache les labels aux règles, modificateurs, déclarations mesurées/
  géométries/exports/champs et sorties de processus ; `Compiler` construit `_labelInfos` /
  `_labelMembers`, diffère toutes les actions (`CompilePendingActions`) pour les références
  avant, valide `without` par descendance. `TokKind.Label` dans `Tokenize`.
- Conditions : `LabelStateCond` (`@label is active|inactive|partially active`) dans
  `ConditionReader`, compilé par `Compiler.LabelStateFormula` en `IsActive(...)` ; refusé
  dès qu'une condition est compilée avec `cellContext: true` (comportement), accepté dans
  la condition d'un modificateur. `activate`/`deactivate` (bloc, self, label) sont
  désormais refusés dans une action de comportement (méta-actions NF).
- Atelier : `app.js` ajoute l'indentation de deux espaces après Entrée sur `@nom` (hors
  `@end_`) et Maj+Tab retire deux espaces. Tests : `NetBioDyn_Models/Projects/Labels/labels.ni`,
  `NISMA_Lang/tests/verify_labels.py` ; vérification JVM NF temporaire sur les six types
  et la condition `@init is active`.

### 2.12 Systèmes d'équations : section `# systems` (2026-12-21)

- `# systems` (alias `# solvers`) déclare des objets `system "Nom" ode|edp|field|kernel|formula|champ` compilés
  dans le tableau `equationSystems` du `.nbd2` (`edp` alias de `field`, nature EDP ; `champ`
  alias de `formula`, nature Champ) : `on agent` (propriétés d'un type d'agent),
  `on variables` (variables globales) ou `on field`/`on fields` (champs) ; méthode `euler`,
  `dt`, `substeps`, `description`, `disabled` ; `initial Champ = expression` pour les champs
  et noyaux ; paramètres `lenia`/`smoothlife` pour un noyau.
- Schéma C# `NISMA_Core/EquationSystems.cs` aligné sur NF (clés omises par défaut,
  `initial` absent s'il est vide) et sérialisé par `JsonUtils.cs`. Les taux et conditions
  initiales restent des chaînes formulées pour NF ; NISMA ne les ré-évalue pas.
- Grammaire et compilation dans `NISMA_Lang` (`Syntax`, `Lexer`, `Parser`, `Compiler`),
  coloration/autocomplétion dans l'atelier. Exemples `NetBioDyn_Models/Projects/Systems_demo/systems_demo.ni`,
  `NetBioDyn_Models/Projects/Champ_formule/champ_formule.ni`, `NetBioDyn_Models/Projects/Lenia_solver/lenia.ni`, `NetBioDyn_Models/Projects/SmoothLife_solver/smoothlife.ni`,
  `NetBioDyn_Models/Projects/Turing_spots/turing_spots.ni`, `NetBioDyn_Models/Projects/Dictyostelium_pde/dictyostelium_pde.ni` (EDP continue, opérateur
  `chemotaxis`), `NetBioDyn_Models/Projects/Dictyostelium_hybrid/dictyostelium_hybrid.ni` (oscillateur FHN par amibe + cAMP extracellulaire
  + carte `devMap` d'hétérogénéité développementale pour centres pulsatiles et spirales, doc
  `docs/dictyostelium-modele-hybride.md`), et les exemples
  magnétiques et mécaniques `NetBioDyn_Models/Projects/Ising_domains/ising_domains.ni`, `NetBioDyn_Models/Projects/XY_spins/xy_spins.ni`,
  `NetBioDyn_Models/Projects/Lattice_gas/lattice_gas.ni`, `NetBioDyn_Models/Projects/Membrane_wave/membrane_wave.ni` ; tests `verify_systems.py`,
  `verify_champ.py`, `verify_kernels.py`, `verify_turing_spots.py`, `verify_dictyostelium.py`
  et `verify_magnetic_mechanical.py` ; documentation
  `LANGAGE.md`, `GUIDE.md`, `GLOSSAIRE.md`. Les `.nbd2` d'exemple sont rangés dans
  `NetBioDyn_Models/`.

### 2.13 Dessin des agents et des champs en méta-actions (2026-12-24)

Le compilateur NISMA reconnaît les actions naturelles de dessin dans `# modifiers` et les
traduit vers les méta-actions NF (`AddAgent`, `EraseAgent`, `SetField`, `AddField`,
`EraseField`, `FillField`). Les formes d'agents acceptent `square`/`rect`/`circle`/`line`/
`point` et `outline` (`fill=false`) ; les champs acceptent `rect`, `circle`, `line`, `point`,
`world`, les options nommées `force`, `hardness`, `size`, `fill`, `effect`, `exclude`, et la
cible `all` pour tous les champs. Ces actions sont refusées dans un comportement (elles ne
sont valides que dans un modificateur). Détail de la syntaxe : `LANGAGE.md` §8ter ; code :
`NISMA_Lang/Compiler.cs`, méthodes `TryCompileDrawingAction`, `CompileFieldDrawingAction` et
`TryCompileAgentDrawingAction`. Un script de contrôle (`NISMA_Lang/tests/verify_dessin.py`) compile vers les chaînes d'actions
canoniques ; le `.nbd2` produit a été chargé et exécuté dans le moteur NF (parsing, exclusion,
valeurs de champ après `oneStep()`).

## 3. Les exemples

| Exemple | Fichier généré | Caractéristique |
|---|---|---|
|| **SimSimple** | `simulation_simple.netbiodyn` | Création directe : 4 agents « agriculteurs », 2 comportements, 1 champ. Pas d'héritage, API de base uniquement. |
|| **SimMoyen** | `simulation_moyen.netbiodyn` | Méta-modélisation : hiérarchie `lymphocyte → {LA, LB}` et `CelluleCible → {A, B, C}`, 1 comportement générique `Lymphocyte-Cible`, modèle concret produit par `MetaModel.Generate()` (5 agents, 6 comportements). |
|| **SimComplexe** | `simulation_complexe.netbiodyn` | Modèle volumineux : 12 agents, 8 comportements, 3 champs (formules `sin(step/…)`). Démonstration d'un réseau cellulaire complet. |
|| **SimAutoPulse** | `autopulse_gradient.netbiodyn` | Réimplémentation du modèle neuronal `autopulse_gradient` : 6 agents (axones A/I/0, pulses A/I, Cell), 8 comportements (activation, inhibition latérale, régénération, cycle pulse, agrégation), 2 champs (`influx`, `gradient` avec formule `1/(x+1)`). |
|| **SimEco** | `eco.netbiodyn` | Modèle écologique simple : 5 agents, 9 comportements, 1 champ. |
|| **SimFlux2** | `flux2.netbiodyn` | Modèle de flux sanguin simple : 2 agents, 1 champ. |
|| **SimFlux25Influx** | `flux25_influx.netbiodyn` | Modèle de flux nerveux avec influx : 7 agents, 18 comportements, 5 champs, 10000 agents. |
|| **SimOndesSpirales** | `ondes_spiralles.netbiodyn` | Modèle hormonal complexe : 5 agents (insuline/glucagon), 9 comportements (réactions entre glandes actives/inactives), prédicats d'âge, 1 champ. Biblique exemple pour la simulation cellulaire. |

Tous les `Program.cs` sont découpés en sections commentées :
(1) création du modèle, (2) comportements, (3) champs, (4) simulation,
(5) sauvegarde `.netbiodyn`.

---

## 4. Règles de validation Centyllion

Extraites de `centyllion-app/core/.../model/validation.kt`
(`Agent.diagnose`, `Behaviour.diagnose`, `Reaction.diagnose`, `Field.diagnose`) :

**Agent**
- `halfLife` ≥ 0 ;
- `movementProbability` ∈ [0, 1] ;
- `fieldProductions` : valeurs ∈ [-1, 1] (et production bloquée si perméabilité ≤ 0) ;
- `fieldInfluences` : valeurs ∈ [-1, 1] ;
- `fieldPermeable` : valeurs ∈ [0, 1].

**Behaviour**
- **`mainReactiveId` est requis** : doit être ≥ 0 (« Behaviour must have a main reactive ») ;
- `probability` ∈ [0, 1] ;
- `agePredicate.constant` ≥ 0 ;
- constantes des `fieldPredicates` ∈ [0, 1] ;
- `reaction` : `reactiveId`/`productId` (quand ≥ 0) doivent référencer un agent existant ; `allowedDirection` non vide.
- `id` est un identifiant optionnel (cible de `Set(B, id, ON|OFF)`), omis s'il vaut 0 ; `enabled` vaut `true` par défaut et n'est écrit que s'il vaut `false`.

**Field**
- `halfLife` ≥ 0 ;
- `speed` ∈ [0, 1].

**Simulation (à l'import)**
- `agents` doit contenir `settings.size * settings.size` valeurs ;
- les ids dans `agents` doivent référencer des agents existants du modèle.

**Variables globales**
- nom unique, identifiant `[A-Za-z_][A-Za-z0-9_]*`, `P` réservé ;
- valeur lisible dans son type (mêmes formes que les propriétés d'agent) ;
- `get(P, nom)` et `set(P, nom, valeur)` ne référencent que des variables déclarées.

Les fichiers générés par les 4 exemples respectent ces règles (vérification :
10000 agents pour `size = 100`, `mainReactiveId ≥ 0` partout, `fieldPredicates`
au format objet). Le `id` des comportements est optionnel et n'est émis que s'il est
non nul (0 est omis par `JsonUtils.SaveNbd`).

---

## 5. Méta-modélisation NISMA

Implémentée dans `sub classes/GrainModel.cs` (documentée en XML) :

- **`TypeDecl`** — déclaration d'un type : `Name`, `Parent` (null si racine),
  `IsAbstract`. Déclaré via `MetaModel.AddType`.
- **`BehaviourDecl`** — comportement *générique* : `Name`, `Categories`
  (noms de types/catégories), `Reactions` (réactions avec `ReactiveId`/
  `ProductId`/`SourceReactive`/`AllowedDirections`). Déclaré via
  `MetaModel.AddBehaviour`.
- **`MetaModel.Generate()`** — produit un `GrainModel` concret :
  1. un `Agent` par **type concret** (non abstrait), ids assignés
     séquentiellement (mémoire : l'ordre de déclaration des types concrets
     détermine les ids) ;
  2. pour chaque `BehaviourDecl`, un `Behaviour` par **cartesienne** des
     types concrets de chaque catégorie (ex. 2 lymphocytes × 3 cellules cibles
     → 6 comportements), les `mainReactiveId`/`mainProductId`/`reactiveId`/
     `productId` étant résolus vers les ids des agents générés.

C'est ce mécanisme qui alimente SimMoyen (5 agents, 6 comportements générés)
et le Test 7 de `NISMA_Core/Program.cs`.

---

## 6. Import dans Centyllion et contraintes connues

1. **Ouvrir** le fichier `.netbiodyn` dans Centyllion (menu Modèles → Import) :
   Centyllion déserialise directement `ModelAndSimulation` (Kotlinx JSON).
2. Les **noms JSON doivent rester exacts** (`[JsonPropertyName]`) : tout
   renommage casse l'import silencieusement (champs vides par défaut).
3. **`agents` doit être initialisé** (longueur `size²`) : un `agents` vide ou
   tronqué rend la simulation non exécutable à l'import.
4. **`fieldPredicates` au format objet** `{first, second}` : la liste/tableau
   est rejetée par le parseur Centyllion — d'où `FieldPredicateConverter`.
5. **`mainReactiveId ≥ 0`** sur chaque comportement : un comportement sans
   réactif principal est signalé en erreur de validation et le modèle
   n'est pas exécutable.
6. **`thumbnail`** est optionnel (String, vide par défaut) ; `assets` aussi.
7. ⚠️ **Code legacy exclu de la compilation** : `ModelWrapper.cs` (wrapper
   historique `nbd.sub_classes`), `Program.cs` (cahier de tests) et
   `sub classes\GrainModel.cs` (méta-modélisation) ne font pas partie des
   fichiers compilés par `NISMA_Core.csproj` (`EnableDefaultCompileItems=false`
   + liste explicite : `Agent.cs`, `Behaviour.cs`, `Field.cs`, `Simulation.cs`,
   `JsonUtils.cs`, `sub classes\FieldTools.cs`). Le cœur et la solution
   `NISMA.sln` buildent sans erreur (vérifié le 2026-11-12).
8. `NISMA_Core/Program.cs` sert de cahier de charges de l'API : certains
   appels volontairement désynchronisés des signatures actuelles (documenté
   dans le commentaire du fichier).

---

## 7. Compilation et exécution

```bash
export PATH="/workspace/dotnet:$PATH" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build Exemples/SimSimple/NISMA_Core/nbd.csproj    # Build succeeded (0 erreur)
dotnet build Exemples/SimMoyen/NISMA_Core/nbd.csproj     # Build succeeded (0 erreur)
dotnet build Exemples/SimComplexe/NISMA_Core/nbd.csproj  # Build succeeded (0 erreur)
dotnet build Exemples/SimAutoPulse/NISMA_Core/nbd.csproj # Build succeeded (0 erreur)
dotnet build Exemples/SimEco/NISMA_Core/nbd.csproj        # Build succeeded (0 erreur)
dotnet build Exemples/SimFlux2/NISMA_Core/nbd.csproj     # Build succeeded (0 erreur)
dotnet build Exemples/SimFlux25Influx/NISMA_Core/nbd.csproj # Build succeeded (0 erreur)
dotnet build Exemples/SimOndesSpirales/NISMA_Core/nbd.csproj # Build succeeded (0 erreur)
dotnet build NISMA_Core/NISMA_Core.csproj              # Build succeeded (0 erreur)
dotnet build NISMA.sln                                 # Build succeeded (0 erreur)
```

Résultat de vérification (2026-11-12) : **la solution complète
(`NISMA.sln`) et le cœur buildent sans erreur ni avertissement**, avec les
nouvelles propriétés de bordure/count (cf. §2.4) ; les 8 exemples buildent
également sans erreur.

---

*Dernière mise à jour : 2026-11-12 — adaptation du modèle et de la
sauvegarde aux conditions aux limites (`boundaryConditions`, `toric`) et aux
prédicats de count (`agentCountPredicates`) de CentyllionExtend (cf. §2.4) ;
vérification du build de la solution ; corrections d'annotations périmées
(§1, §2.3, §6.7, §7).*


## 8. Service NISMA et session liée à NetBioDyn (2026-12-19)

- `GET /api/session-config` : `{mode: "service", allowedReturnOrigins, about}` ; les origines sont
  lues dans `Nisma:AllowedReturnOrigins` (tableau) ou `NISMA_ALLOWED_RETURN_ORIGINS` (virgules).
- `POST /api/handoff` : corps `{nbd2, source, summary, notes, session, target_origin}`
  (`[JsonPropertyName]` sur `target_origin`) ; refuse une origine non listée, un `nbd2` vide,
  > 5 Mo, une source > 1 Mo, ou plus de 200 jetons vivants ; rend `{ok: true, id}` (24 octets
  aléatoires en hexadécimal).
- `GET /api/handoff/{id}` : exige `Origin == target_origin` (403 sinon), pose les en-têtes CORS
  (`Access-Control-Allow-Origin` exact, `Vary: Origin`, `Cache-Control: no-store`), consomme le
  jeton une seule fois (`TryRemove`) ; 404 inconnu/déjà utilisé, 410 expiré. Le client NetBioDyn
  appelle cette route sans en-tête `Content-Type` pour rester une requête CORS simple.
- Interface (`NISMA_Ide/wwwroot/app.js`) : lecture de `/api/session-config` avant d'accepter les
  paramètres, bandeau « Session liée à NetBioDyn », bouton `#send` désactivé tant que la source
  n'est pas recompilée, envoi `postMessage` ou repli jeton, brouillon `nisma.ide.session.<nonce>`.
- Tests manuels : `curl` sur les routes (allocation, refus d'origine, GET 403/200/404, usage
  unique) et parcours navigateur complet NetBioDyn ↔ NISMA (deux sens, verrou, déverrouillage,
  source périmée) le 19 décembre 2026.

- Test automatisé : `python3 NISMA_Ide/tests/verify_session.py` (service lancé sur un port libre,
  228 contrôles : configuration, refus, plafonds, CORS, usage unique, 200 jetons).

### Export statique

- `NISMA_Wasm` : `[JSExport]` `Compile(script)` pour browser-wasm (TFM = celle du SDK via
  `WasmTargetFramework`), même contrat JSON que
  `/api/compile`, mêmes sources NISMA_Lang (6 fichiers repris, sans son `Program.cs`) et
  NISMA_Core ; assemblé par `publish_static.sh` avec `NISMA_Ide --export-static <dossier>`.
- Dossier exporté : `wwwroot` (`index.html`, `app.css`, `app.js`, `nisma-wasm.js`),
  `_framework/` (WASM), `data/{examples,help,tutorials,about}.json` + `data/tutorials/*.json`,
  `nisma-config.json`. Mesures : 4,9 Mo / 1,78 Mo gzip ; scripts identiques au CLI ;
  `postMessage` seulement (pas de handoff sans serveur).
