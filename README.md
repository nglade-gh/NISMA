# NISMA — NetBioDyn Instructions for Simulation and Model Authoring

> **Langage NISMA en mode legacy.** Le langage (`NISMA_Lang/`, `GUIDE.md`,
> `LANGAGE.md`) ne doit pas être modifié par d'autres auteurs que Nicolas Glade,
> y compris par une IA ou un agent. Un collaborateur extérieur ou une IA peut
> créer une branche et ouvrir une pull request vers `master` (NISMA) ou `main`
> (NetBioDyn Forever), mais ne peut pas pousser ni fusionner sur ces branches
> protégées : voir [`NOTICE-LANGAGE.md`](NOTICE-LANGAGE.md).

**Rôle** : outil de simulation multi-agents (enseignement) compris entre
`NetBioDyn_Simulators` et `centyllion.com`. NISMA capture le modèle objet des
simulations NetBioDyn, sérialise les fichiers JSON, puis fournit un langage de
script `NISMA` pour générer des simulations plus puissantes que l'interface graphique.

**État** : projet développé et fonctionnel (WIP). Code C# compilable, sérialisation
JSON/opérationnelle, tests passés. Nouveau : développement complet par l'assistant.

**Langage** : `LANGAGE.md` (spécification), `GUIDE.md` (mode d'emploi du modélisateur),
`GLOSSAIRE.md` (une entrée par commande, ordre alphanumérique), `tutorials/` (six tutoriels
progressifs), `NISMA_Lang/` (prototype du compilateur : script `.ni` → `.nbd2`) et
`NISMA_Ide/` (atelier web avec coloration syntaxique, aide et tutoriels),
`docs/revue-langages.md` (revue des familles de langages et décisions de conception).
Lancer l'atelier :
`dotnet run --project NISMA_Ide` puis <http://127.0.0.1:5080>.

---


## Projets de recherche

**PAUL** (*Prototyping Agents and Universes Lab*) est l'éditeur et la couche qui organise un
projet de recherche entier (descripteur `<Projet>.paul` et ressources : script, modèle,
documentation, données, bibliographie). **NISMA** (*NetBioDyn Instructions for Simulation and
Model Authoring*) est le langage qui décrit le modèle (`.ni` → `.nbd2`), exécuté par NetBioDyn
Forever : PAUL est au-dessus des deux. Détail : `docs/projets-recherche.md`.

Depuis NISMA, chaque modèle vit dans un **projet de recherche** : un dossier de
`NetBioDyn_Models/Projects/<Projet>/` contenant le script `.ni`, le modèle compilé `.nbd2` et, en option,
un `README.md`, des images, un PDF, une bibliographie `.bib`, un diagramme `.puml`, un lien
`.url`… Chaque projet est décrit par `<Projet>.paul` (XML, ancien `.xml` lu en repli ; titre, description, script, liste des
fichiers associés). Les modèles `.netbiodyn` non portables sont rangés dans
`NetBioDyn_Models/Old_Models/`. L'atelier NISMA propose les projets à script dans la liste des
exemples et un onglet **Projet** qui liste et ouvre leurs fichiers. Détail, schéma XML et types
de fichiers acceptés : `docs/projets-recherche.md`.

Réglages de l'éditeur (onglet **Réglages** de PAUL) : home des projets NetBioDyn pour
l'explorateur « Ouvrir un dossier… » et, en construction standalone seulement, point d'API IA et
clé (`~/.config/paul/settings.json`) ; l'assistant IA et les serveurs MCP peuvent aussi être
configurés par fichier déclaratif sans démarrer PAUL (`--validate-config` / `--apply-config`,
`docs/config-fichier.md`, exemple `paul.config.example.json`) ; détail dans `NISMA_Ide/README.md`.

## 1. Architecture du projet

```
NISMA/
├── log.pdf                      # Journal de développement
├── modelisation.md              # Sémantique du format JSON
├── questions.txt                # Questions de conception
├── XML/
│   └── models.xml               # Schéma XSD (brouillon)
├── models/                      # Fichiers de test et exemples
│   ├── nisma_format.json        # Format NISMA (format de test)
│   ├── sample_test.json         # Modèle de test généré
│   ├── all.json                 # Exemple NetBioDyn (format d'origine)
│   └── ... (.netbiodyn, .json)
├── NISMA_Core/                  # Projet C# console (.NET 8.0)
│   ├── .gitignore
│   ├── Behaviour.cs
│   ├── Field.cs
│   ├── Grain.cs
│   ├── JsonUtils.cs
│   ├── Modifier.cs              # Modificateurs (prédicat global, méta-actions)
│   ├── ModelElements.cs         # Blocs d'exécution, mesures, géométries, exports
│   ├── GlobalVariable.cs        # Variables globales typées (nom, type, valeur)
│   ├── Simulation.cs            # Réglages, assets, simulation
│   ├── NISMA_Core.csproj        # Liste explicite des fichiers compilés
│   ├── sub classes/
│   │   ├── Database.cs          # Icônes FontAwesome, couleurs CSS, directions
│   │   └── FieldTools.cs        # Productions/influences/perméabilités
│   └── UML/
│       ├── model.pu
│       └── model uml.png
└── .git/
```

---

## 2. Développement — ce qui a été fait

### 2.1 `Agent.cs` — corrections et améliorations

- **Correction syntaxe** : `[XmlElement\"invisible\"]` → `[XmlElement(\"invisible\")]`
- **Types corrigés** : `uint Id` → `int Id` (centyllion utilise `Int`)
- **Suppression de `colorC`** : passage à un `string Color` direct (plus simple)
- **Ajout de propriétés manquantes** :
  - `AllowedDirections` : `List<string>` (par défaut `Left, Up, Right, Down`)
  - `FieldProductions`, `FieldInfluences`, `FieldPermeable` :
    `Dictionary<int, float>` (champ→valeur)
- **Types corrigés** : `halfLife` et `movementProbability` passés de `uint`/`float`
  à `int`/`double` pour matching avec centyllion
- **Constructeurs** : ajout de constructeurs complets (id, name, color, icon,
  movementProbability)
- **Sérialisation JSON** : `[JsonPropertyName]` ajouté à toutes les propriétés

### 2.2 `Behaviour.cs` — complétion majeure

- **Correction** : `[XmlRoot("agents")]` → `[XmlRoot("behaviours")]`
- **Ajout de propriétés manquantes** :
  - `AgePredicate` : `Predicate` (opérateur + constante)
  - `FieldPredicates` : `List<FieldPredicate>` (champId → prédicat)
  - `Reaction` : `List<Reaction>` (réaction d'un comportement)
  - `FieldInfluences` : `Dictionary<int, float>`
- **Types corrigés** : `probability` passé de `float` à `double`
- **Classes associées** :
  - `Predicate` : `Op` (Operator enum) + `Constant` (double)
  - `FieldPredicate` : `FieldId` + `Predicate`
  - `Reaction` : `ReactiveId`, `ProductId`, `SourceReactive`, `AllowedDirections`
  - `Operator` enum : `Equals, NotEquals, LessThan, LessThanOrEquals, GreaterThan, GreaterThanOrEquals`
    (avec `[JsonStringEnumConverter]` pour la sérialisation)

### 2.3 `Field.cs` — corrections

- `halfLife` : `uint` → `int`
- Ajout de `Invisible` et `Formula` propriétés
- Ajout de constructeurs avec `speed`, `halfLife`

### 2.4 `GrainModel.cs` — nouveau

- Classe `GrainModel` dans `sub classes/` :
  - `Name`, `Description`, `Agents`, `Behaviours`, `Fields`
  - Méthodes utilitaires : `GrainForId`, `FieldForId`, `HasField`
  - `[JsonPropertyName]` pour le matching JSON

### 2.5 `JsonUtils.cs` — amélioration

- `Load<T>` et `Save<T>` pour la sérialisation JSON générique
- Utilise `System.Text.Json` avec `[JsonPropertyName]` pour le mapping

### 2.6 `Program.cs` — tests fonctionnels

- Test 1 : création d'un agent complet
- Test 2 : création d'un comportement avec `agePredicate`, `fieldPredicates`, `reaction`
- Test 3 : création d'un champ avec `formula`
- Test 4 : sérialisation/désérialisation JSON
- Test 5 : chargement d'un modèle (`models/nisma_format.json`)
- Test 6 : sauvegarde d'un modèle (`models/sample_test.json`)
- Test 7 : méta-modèle avec héritage et comportements génériques (cf. 6.4)

### 2.7 `nbd.csproj` — correction

- Suppression de l'ItemGroup dupliqué (`Compile Include`)
- Build OK, avertissements uniquement (SYSLIB1224 sur les attributs JsonSerializable)

### 2.8 `FieldTools.cs` — correction

- Types `uint` → `int` pour correspondre au modèle centyllion

### 2.9 Sauvegarde : conditions aux limites et prédicats de count (2026-11-12)

Alignement de NISMA sur les changements de sauvegarde de CentyllionExtend
(conditions aux limites par agent, champ torique/imperméable, prédicats de
count sur les voisins) :

- `Agent.cs` : nouvelle classe `BoundaryConditions` (`left/right/top/bottom`,
  défaut `true`, `IsToric`) + propriété nullable `Agent.BoundaryConditions`
  + aide `Agent.EffectiveBoundaryConditions`.
- `Field.cs` : propriété `Toric` (nullable, défaut torique) + aide `IsToric`.
- `Behaviour.cs` : nouvelle classe `AgentCountPredicate` (`agentId` défaut -1,
  `op`, `count`) + propriété nullable `Behaviour.AgentCountPredicates`.
- `JsonUtils.cs` (`SaveNbd`) : nettoyage — `boundaryConditions` supprimé si
  toutes les parois sont `true`, `toric` supprimé si `true`,
  `agentCountPredicates` supprimé si vide.

Contrat d'écriture (identique à CentyllionExtend) : `boundaryConditions`
omis si torique partout, sinon les 4 parois explicites ; `toric` écrit
seulement si `false` ; `agentCountPredicates` omis si vide, chaque prédicat
écrit toujours `agentId`/`op`/`count`. Les fichiers legacy à
`boundaryConditions` partiel restent lisibles (parois absentes = `true`).

Vérification : build de la solution NISMA (0 erreur, 0 avertissement) + test
console dédié (16/16 assertions : écriture, nettoyage, round-trip, lecture
legacy). Documentation : README §4.1ter et PROJECT_DOCUMENTATION §2.4.

### 2.10 Alignement sur le modèle NF — mesures, géométries, exports, blocs (2026-12-18)

Le format `.nbd2` de NetBioDyn Forever a gagné quatre familles d'objets et quelques champs
d'agent/comportement/champ. `NISMA_Core` les connaît désormais dans `ModelElements.cs` et les
nettoie dans `JsonUtils.SaveNbd` sans perte au round-trip :

- `model.executionBlocks` — blocs d'exécution (`name`, `description`, `enabled`, `probability`,
  `formula`, `agePredicates`, `agentCountPredicates`, `fieldPredicates`, `behaviours`) ;
- `model.measures` — capteurs (`Measure` : `id`, `name`, `shapes`, `properties`, `cadence`,
  `enabled`, `description`) ; formes `point`, `line`, `rect`, `circle`, `stencil` (discriminant
  `type`, `mode` `add`/`sub`, `fill` booléen) ; propriétés de mesure `name`, `operation`
  (`count`, `sum`, `mean`, `min`, `max`, `density`, `area`), `agent`, `property` ;
- `model.geometries` — géométries (`Geometry` : `id`, `name`, `shapes`, `targets`, ancienne
  forme `boundaries`) ; cibles `agent` (`agent`, `open`, `predicate`) ou `field` (`field`,
  `mode` `n`/`t`/`d`, `value`, `predicate`) ;
- `model.exports` — exports CSV (`Export` : `id`, `name`, `fileName`, `separator`,
  `decimalSeparator`, `predicate`, `columns`) ; colonnes `ExportColumn` (`name`, `type`,
  `source`, `formula`, `measure`, `measureProperty`, `agent`, `property`, `aggregate`, `field`).

Champs de modèle alignés en même temps : `Agent.InitialAge`, type des propriétés d'agent
(`GrainProperty.Type`, défaut `double`), `Agent.Size`/`MovementProbability` en `double`,
`Behaviour.BoundaryConditions`, `Behaviour.GrainProxy`, `Behaviour.Transfers` (et sur chaque
`Reaction`), `Field.Walls` (`FieldWalls` Neumann/torique/Dirichlet + valeurs), `Simulation.Seed`,
`SimulationSettings.SaturationMin`.

Côté langage, le compilateur émet les noms d'actions harmonisés de NF : un modificateur
`add N Agent in square (x1,y1)-(x2,y2)` produit désormais
`AddAgent(rect, 0, agent, N, x1, y1, x2, y2)` (l'identifiant du monde est `0`), et non plus
`AddRect(...)`, supprimé côté NF. `SetField(...)`, `Pause()` et `Capture()` restent valides ;
les méta-actions de comportement utilisent la forme `AddProduct(...)` / `Remove(...)` / `Move(...)`.

Vérification : `dotnet build NISMA.sln` (0 erreur, 0 avertissement) et round-trip sémantique
identique des 4 modèles `Gallery/*.nbd2` de NF, plus un modèle de test couvrant toutes les
nouvelles clés (formes, cibles, colonnes, blocs, transferts, parois, graine).

### 2.11 Langage : sections mesures, géométries, exports et fin du tiret obligatoire (2026-12-18)

- Le tiret en tête d'une instruction n'est plus requis : chaque ligne non vide est un objet.
  Un tiret ou une étoile en tête reste accepté et ignoré pour les anciens scripts ; les
  `scripts/*.ni` et les exemples de la documentation sont écrits sans tiret.
- Trois sections s'ajoutent dans l'ordre `declare`, `measures`, `geometries`, `exports`,
  `modifiers`, `model`, `process`, `start`. Chacune utilise des blocs `## nom`.
- `# measures` : `shape` (point/line/rect/circle/stencil, `mode sub`, `outline`),
  `property NOM count|density AGENT`, `property NOM sum|mean|min|max PROPRIETE`,
  `property NOM area`, `cadence N`, `disabled`, `description`, `id`.
- `# geometries` : `shape` et `target agent AGENT open|blocked [predicate "…"]` (`all`),
  `target field CHAMP neumann|transparent|dirichlet [valeur] [predicate "…"]`.
- `# exports` : `file "nom.csv"` (obligatoire), `separator`, `decimal`, `predicate`, et
  `column NOM` pour les sources `step`, `total_agents`, `agent_count`, `agent_position_x`,
  `agent_position_y`, `agent_property`, `measure`, `field`, `formula`.
- Exemple complet : `NetBioDyn_Models/Projects/Capteurs/capteurs.ni` ; syntaxe détaillée dans `LANGAGE.md` §5bis et
  `GUIDE.md` §3bis. Les identifiants (`id`) suivent l'ordre de déclaration sauf `id N`.

Vérification : compilation de `NetBioDyn_Models/Projects/Capteurs/capteurs.ni` vers un `.nbd2` contenant les trois
collections, contrôle des clés produites, et compilation des scripts existants sans
tiret.

### 2.12 Variables globales, matrices et propriétés typées (2026-12-18)

NetBioDyn Forever a ajouté des variables globales typées et les matrices comme types de
propriété. NISMA s'aligne :

- `NISMA_Core/GlobalVariable.cs` et `Model.Variables` reproduisent `model.variables`
  (`name`, `type` omis si `double`, `value` omis si `"0"`), nettoyé par `JsonUtils.SaveNbd` ;
  la collection vide est omise.
- `NISMA_Core/GrainProperty.Type` reconnaît aussi `matrix2` et `matrix3` (en plus de
  `uint`, `int`, `bool`, `double`, `positiveDouble`, `string`, `vector2`, `vector3`).
- Le langage naturel gagne la section `# variables` (entre `# declare` et `# measures`) :
  `variable NOM TYPE VALEUR`, avec validation des littéraux (`uint`, `int`, `bool`, `double`,
  `positiveDouble`, `string`, `vector2`, `vector3`, `matrix2`, `matrix3`). Vecteurs
  `[a, b]`/`(a, b)`, matrices `[[a, b], [c, d]]`/`((a, b), (c, d))`.
- `property NOM VALEUR` reste numérique (`double`) ; `property NOM TYPE VALEUR` ajoute le
  type, et `with propriete VALEUR` accepte nombres, chaînes, vecteurs et matrices. Les
  valeurs sont validées à la compilation ; `GrainProperty.Type` est écrit sauf pour
  `double`.
- Conditions : `get(P, nom)` (ou comparé à un nombre, un booléen, une chaîne) dans `# model`
  et les modificateurs `when ... everywhere`. Actions et méta-actions : `set(P, nom, valeur)`
  dans les comportements et les modificateurs.
- Exemple : `NetBioDyn_Models/Projects/Variables/variables.ni` ; documentation : `LANGAGE.md` §5ter, `GUIDE.md` §3ter,
  `GLOSSAIRE.md`, tutoriel `06-variables-et-matrices.md`.

Vérification : `dotnet build NISMA.sln` (0 erreur, 0 avertissement), compilation de
`NetBioDyn_Models/Projects/Variables/variables.ni` et contrôle des clés `model.variables`, `properties[].type`, formules
`get(P, "nom")` et actions `set(P, "nom", valeur)`.

### 2.13 Propriétés en condition et en action, déplacement, aléatoire (2026-12-18)

- Conditions de comportement : `PROP op VALEUR` (`masse >= 30`, `etat is "a"`,
  `valeur at (0, 1) is true`), `is not` pour la différence, `x`/`y`/`z` comparables ;
  refusées dans un modificateur.
- Actions : `set PROP VALEUR`, `set PROP at (dx, dy) VALEUR` (littéral, expression
  numérique sur la propriété, ou `rand("bool", "bernoulli", p)` etc.), `move right|left|up|down`.
- `deactivate BLOC` / `activate BLOC` basculent tous les comportements d'un bloc `##`.
- `# start` : nouvelle forme `Agent in rect (x1, y1)-(x2, y2)` qui remplit toutes les cases du
  rectangle, coins inclus ; une bande horizontale s'écrit en une instruction
  (`Bande in rect (0, 1)-(23, 1)`).
- Démos : `NetBioDyn_Models/Projects/TuringMachine/turing.ni` (bande non torique, un seul type `Bande` à propriété booléenne,
  tête textuelle à quatre états, mouvements gauche/droite, `# start` en `in rect`,
  initialisation aléatoire par `rand`, modificateur sur la variable globale `fini`) et
  `NetBioDyn_Models/Projects/Mass_geom2/mass_geom2.ni`.
- Audit des actions, méta-actions et prédicats de NF face à NISMA : `docs/actions-predicats-nf.md`
  (naturel, mécanique, liste fermée de ce qui reste au niveau mécanique).
- Atelier (`NISMA_Ide`) : « Télécharger » devient « Enregistrer sous » — sélecteur natif,
  nom et emplacement choisis, dernier dossier retenu, repli Blob + `download`.

Vérification : `dotnet build NISMA.sln` (0 erreur, 0 avertissement) ; `verify_turing.py`,
`verify_mass_geom2.py`, `verify_variables.py` et les autres `verify_*.py` passent ;
`NetBioDyn_Models/Projects/TuringMachine/turing.ni` simulé dans le moteur Centyllion (NF) ramène tous les TRUE à gauche.

---

### 2.14 Session liée à NetBioDyn : configuration et jeton de transfert (2026-12-19)

L'atelier peut être ouvert par NetBioDyn Forever dans un onglet lié : `from=netbiodyn`, `nf_origin`,
`nf_url`, `session` (nonce d'onglet) et, dans le fragment, `#source=` (source `.ni` en base64url
UTF-8, effacée de l'URL et jamais envoyée au serveur). `GET /api/session-config` publie le mode
(`service`) et la liste des origines de retour autorisées (section `Nisma:AllowedReturnOrigins`,
ou variable `NISMA_ALLOWED_RETURN_ORIGINS` séparée par des virgules). En service local, si aucune
origine n'est configurée, `http://localhost:8081` et `http://127.0.0.1:8081` sont acceptées par
défaut ; une origine explicitement configurée remplace cette liste. Une origine non listée rend
l'ouverture ordinaire.

Le retour du modèle compilé se fait par `postMessage` quand l'ouvrant est joignable, sinon par
jeton éphémère : `POST /api/handoff` (`{nbd2, source, summary, notes, session, target_origin}`,
origine cible allowlistée) rend `{ok, id}` ; `GET /api/handoff/{id}` exige l'en-tête `Origin` égal
à l'origine cible, pose `Access-Control-Allow-Origin` (cette origine seulement), `Vary: Origin` et
`Cache-Control: no-store`, puis supprime le jeton (usage unique, TTL 10 min, 200 jetons au plus,
modèle ≤ 5 Mo, source ≤ 1 Mo). Aucune authentification, aucun cookie. L'interface garde son
brouillon par session (`nisma.ide.session.<nonce>`) et un bouton **Envoyer et revenir à NetBioDyn
Forever** désactivé tant que la compilation courante n'est pas à jour ; il ferme l'onglet NISMA
après le transfert. Le bouton **Charger…** (`Ctrl+O`) lit un `.ni` local. Voir `NISMA_Ide/README.md`.

### 2.15 Export statique de l'atelier : compilateur WASM (2026-12-19)

`NISMA_Wasm` (projet net8.0 `browser-wasm`, hors solution) expose un seul `[JSExport]`
`NISMA_Wasm.Program.Compile(script)` qui rend le même contrat JSON que `POST /api/compile`
(`ok`, `nbd2`, `notes`, `summary`, `error {line, message}`) en appelant les mêmes `NISMA_Lang` et
`NISMA_Core` ; il reprend leurs sources (`Compiler.cs`, `Parser.cs`, `Lexer.cs`, `Literals.cs`,
`Syntax.cs`, `ProcessSyntax.cs`) car `NISMA_Lang` est un exécutable non self-contained, et
conserve `NISMA_Core`/`NISMA_Wasm` entiers au trimming (`TrimmerRootAssembly`).
`NISMA_Ide --export-static <dossier>` (classe `StaticExport`) copie `wwwroot`, le bundle
`_framework/`, écrit `data/examples.json`, `data/help.json`, `data/tutorials.json`,
`data/tutorials/<id>.json`, `data/about.json` et `nisma-config.json` (`mode: "static"`,
`allowedReturnOrigins` depuis `NISMA_ALLOWED_RETURN_ORIGINS`) ; `publish_static.sh` enchaîne
publish WASM + export. `app.js` lit `nisma-config.json` puis bascule sur les JSON locaux et
`nisma-wasm.js` (compilation WASM) ; en session liée, statique = `postMessage` seulement (pas de
jeton). Mesures et vérifications : `NISMA_Ide/README.md` (4,9 Mo décompressés, 1,78 Mo gzip,
démarrage ≈ 0,37 s, scripts identiques au CLI au SHA-256 près).

### 2.16 Modificateur qui se désactive lui-même ; actions multiples sur une ligne (2026-12-19)

Un modificateur peut désormais porter plusieurs actions séparées par `;` sur sa ligne
(`when CONDITION: action1 ; action2`), et l'action `deactivate self` (symétrique `activate self`)
l'éteint lui-même dans le `.nbd2` par `Set(M, id, OFF)` (id = rang du modificateur, 0 pour le
premier). `self` est refusé hors d'un modificateur (message explicite). `ModifierDecl.Actions`
est une liste, `Parser.ActionsText` sépare sur `;` comme pour les comportements,
`Compiler.AddModifiers` joint les `CompileAction(..., modifierId: index)`. La démo
`NetBioDyn_Models/Projects/TuringMachine/turing.ni` s'éteint après avoir éteint le bloc `machine` (`deactivate machine ;
deactivate self`) ; `verify_turing.py` contrôle `Set(M, 0, OFF)`.

### 2.17 Labels `@nom` : ensembles nommés et portée par indentation (2026-12-19)

- Un label `@nom` … `@end_nom` (noms uniques, préfixe `end_` réservé) regroupe tous les
  objets activables déclarés entre ses bornes, à travers les sections : comportements `B`,
  modificateurs `M`, champs `F`, mesures `S`, géométries `G`, exports `X`. Les sous-labels
  appartiennent au parent ; `activate` / `deactivate @label` (et `without @sous_label, …`)
  se développent en `Set(B|M|F|S|G|X, id, ON|OFF)` triés par type puis id.
- Portée : si le premier contenu est indenté plus que `@nom`, l'indentation ferme le label
  au retour à l'indentation du label ; `@end_nom` reste accepté. Sinon `@end_nom` est obligatoire. Les scripts
  sans label ne changent pas (indentation ignorée ailleurs).
- `Lexer` : `LogicalItem.Labels` (pile de labels actifs), marqueurs `@nom` au Parser,
  `SignificantLines` conserve l'indentation (espaces, tabulation = 2), `TokKind.Label`,
  fermeture `@end_nom` avec validation de la pile ; `Syntax` : `LabelInfo`, labels portés par
  `Rule`, `ModifierDecl`, `FieldDecl`, `MeasureDecl`, `GeometryDecl`, `ExportDecl`,
  `TransitionDecl`, `StateReactionDecl` ; `Compiler` : `_labelInfos` / `_labelMembers`,
  actions compilées en seconde passe (`CompilePendingActions`) pour les références avant,
  `without` vérifie la descendance. Tests : `NetBioDyn_Models/Projects/Labels/labels.ni` + `verify_labels.py` ;
  vérifié dans le moteur NF (champ, mesure, géométrie, export, comportements, modificateurs).
- Conditions : dans la condition d'un modificateur, `@label is active` (tous actifs),
  `@label is inactive` (aucun actif) ou `@label is partially active` (mélange) se développe
  en `IsActive(B|M|F|S|G|X, id)` combinaisons ; test d'état refusé dans un comportement,
  comme `IsActive` dans NF. `activate` / `deactivate` sont aussi réservés aux modificateurs.
- Atelier : indentation automatique de deux espaces après Entrée sur une ligne `@nom`
  (Maj+Tab retire deux espaces) dans `NISMA_Ide/wwwroot/app.js`.

### 2.18 Systèmes d'équations : section `# systems` (2026-12-21)

- Nouvelle section `# systems` (alias `# solvers`) où chaque déclaration `system "Nom"
  ode|edp|field|kernel|formula|champ` décrit un système d'équations compilé dans `equationSystems` du `.nbd2` :
  `edp` est l'alias de `field` (nature EDP), `champ` l'alias de `formula` (nature Champ : taux
  ajouté à la diffusion, la production et la demi-vie intégrées) ;
  cible `on agent`, `on variables` ou `on field`/`on fields`, méthode `euler` (seule),
  `dt`, `substeps`, `description`, `disabled`, `initial Champ = expression` (champs et noyaux
  seulement), et pour un noyau `lenia` ou `smoothlife` les paramètres de préréglage.
- `NISMA_Core/EquationSystems.cs` et `JsonUtils.cs` reproduisent le schéma NF
  (`equationSystems`, `kind`, `target`, `equations`, `kernel`, `initial` omis si vide) ;
  les champs cibles sont référencés par leur id, les états ODE par le nom de propriété ou de
  variable. Les expressions sont transmises telles quelles, la validation sémantique reste
  dans NF ; les variables globales de `# variables` y sont lisibles par leur nom nu
  (`Du * laplacian(U)` dans `NetBioDyn_Models/Projects/Turing_spots/turing_spots.ni`) ou par `get(P, nom)`.
- `Syntax.cs`, `Lexer.cs`, `Parser.cs`, `Compiler.cs` : lexèmes et grammaire de la section,
  construction de l'AST puis sérialisation JSON ; `NISMA_Ide/wwwroot/app.js` : coloration et
  autocomplétion. Exemples `NetBioDyn_Models/Projects/Systems_demo/systems_demo.ni`, `NetBioDyn_Models/Projects/Champ_formule/champ_formule.ni`, modèles portés `NetBioDyn_Models/Projects/Lenia_solver/lenia.ni`,
  `NetBioDyn_Models/Projects/SmoothLife_solver/smoothlife.ni`, réaction-diffusion `NetBioDyn_Models/Projects/Turing_spots/turing_spots.ni` et Dictyostelium
  `NetBioDyn_Models/Projects/Dictyostelium_pde/dictyostelium_pde.ni` (EDP continue, opérateur `chemotaxis`) et
  `NetBioDyn_Models/Projects/Dictyostelium_hybrid/dictyostelium_hybrid.ni` (centres pulsatiles : FHN par amibe, cAMP extracellulaire,
  carte `devMap` d'hétérogénéité développementale, spirales et agrégation ; doc
  `docs/dictyostelium-modele-hybride.md`) et `NetBioDyn_Models/Projects/Dictyostelium_hybrid_v2/dictyostelium_hybrid_v2.ni` (zoom
  `dx = 0.5`, grille 100 × 100, 1500 amibes ; doc `docs/dictyostelium-modele-hybride-v2.md`),
  et les exemples magnétiques et
  mécaniques `NetBioDyn_Models/Projects/Ising_domains/ising_domains.ni`, `NetBioDyn_Models/Projects/XY_spins/xy_spins.ni`, `NetBioDyn_Models/Projects/Lattice_gas/lattice_gas.ni` et
  `NetBioDyn_Models/Projects/Membrane_wave/membrane_wave.ni`, tests `NISMA_Lang/tests/verify_systems.py`,
  `NISMA_Lang/tests/verify_champ.py`, `NISMA_Lang/tests/verify_kernels.py`,
  `NISMA_Lang/tests/verify_turing_spots.py`, `NISMA_Lang/tests/verify_dictyostelium.py`,
  `NISMA_Lang/tests/verify_dictyostelium_v2.py`,
  `NISMA_Lang/tests/verify_magnetic_mechanical.py`, `NISMA_Lang/tests/verify_texte_vivant.py`
  et `NISMA_Lang/tests/verify_texte_vivant_auto.py`, `verify_texte_sans_masque.py` et
  `verify_texte_amorce.py` (exemples `NetBioDyn_Models/Projects/Texte_vivant/texte_vivant.ni`, `NetBioDyn_Models/Projects/Texte_vivant_auto/texte_vivant_auto.ni`,
  `NetBioDyn_Models/Projects/Texte_sans_masque/texte_sans_masque.ni` et `NetBioDyn_Models/Projects/Texte_amorce/texte_amorce.ni`, générés par
  `scripts/gen_texte*.py`, doc `docs/texte-vivant.md`). Les `.nbd2` d'exemple sont rangés dans `NetBioDyn_Models/`.
- Documentation : `LANGAGE.md` (§ `# systems`, noyaux, conditions initiales), `GUIDE.md`,
  `GLOSSAIRE.md`.

### 2.19 Dessin des agents et des champs en méta-actions (2026-12-24)

Le langage naturel des modificateurs couvre maintenant les gestes de dessin de NetBioDyn,
compilés vers le langage harmonisé de NF :

- **Agents** : `add N AGENT in square|rect|circle (…) [outline]`, `add N AGENT on line
  (x1,y1)-(x2,y2)`, `add AGENT at (x,y)`, `erase AGENT …`, `erase all AGENT`,
  `erase agents in …` (tous les types). `outline` émet `fill=false` ; `square` = `rect`,
  `disc` = `circle`.
- **Champs** : `set field CHAMP rect|circle|line|point|world …`, `add field CHAMP …`,
  `erase field CHAMP …`, `fill field CHAMP at (x,y) …`, `erase field CHAMP` /
  `erase field all` / `clear field CHAMP` / `clear fields`.
  Le champ est un nom déclaré ou `all` (tous les champs). Formes : `rect (x1,y1)-(x2,y2)`,
  `circle (x,y) rayon`, `line (x1,y1)-(x2,y2)`, `point (x,y)`, `world`.
  Options : `force 0..1`, `hardness 0..1`, `size N` (point/line), `outline` / `fill
  true|false` (rect/circle/world), `effect replace|add` (fill), `exclude all|none|AGENT`.
- **Compilation** : `SetField(rect, 0, 2, 2, 10, 10, force=0.8, hardness=0.5, fill=false,
  exclude=All)`, `FillField(1, 12, 12, force=0.5, effect=Add, exclude=All)`,
  `EraseField(world, All)`, `AddAgent(rect, 0, 0, 5, 1, 1, 4, 4, false)`,
  `EraseAgent(world, 0, 0)`. Toutes ces formes sont refusées dans une action de comportement :
  ce sont des méta-actions de modificateur.
- **Documentation** : `LANGAGE.md` §8ter, `GUIDE.md`, `GLOSSAIRE.md`,
  `docs/actions-predicats-nf.md`. `NISMA_Lang/Compiler.cs` porte
  `TryCompileDrawingAction`, `CompileFieldDrawingAction` et `TryCompileAgentDrawingAction`.

Vérification : `dotnet build NISMA.sln` (0 erreur, 0 avertissement), compilation couverte par
`NISMA_Lang/tests/verify_dessin.py` (options dupliquées refusées) et chargement + exécution du
`.nbd2` dans le moteur NF (parsing, exclusion, `oneStep()`, valeurs de champ contrôlées) ;
voir `CONTINUATION.md`.

### 2.20 Modèles de champs purs sans agent (2026-12-25)

Le compilateur n'exige plus au moins un agent : la vérification `aucun agent déclaré : une
simulation doit avoir au moins un agent` est supprimée. Un modèle qui ne déclare que des
champs et des systèmes d'équations (`field`, `formula`, `kernel`, `edp`) compile avec
`0 agent(s)` ; `# start` n'est pas requis ; les conditions qui référencent un agent
(`finds`, comportements, réactions, actions d'agent) continuent d'émettre leurs erreurs
habituelles. Les modèles `.nbd2` sans `grains` chargent et s'exécutent dans le moteur NF
(vérifié sur `Texte_vivant.nbd2`, `Texte_vivant_auto.nbd2`, `Texte_sans_masque.nbd2`).
Les scripts de champs purs (`texte_vivant*.ni`, `texte_sans_masque.ni`, `smoothlife.ni`,
`lenia.ni`, `turing_spots.ni`, `champ_formule.ni`, `dictyostelium_pde.ni`) ne déclarent
plus l'agent factice `Cell`. Documentation : `LANGAGE.md` § `# declare`.

### 2.21 Autocomplétion de l'atelier NISMA (2026-12-25)

L'éditeur `NISMA_Ide` propose une autocomplétion lexicale et contextuelle, sans dépendance
et sans changement de service : `Tab` puis `Tab` rapidement sur un mot (ou `Ctrl+Espace`)
ouvre une liste au curseur. Suggestions : sections `#…`, mots-clés, constantes, fonctions,
extraits de lignes, et noms déclarés dans le buffer courant (agents, champs, variables, tags,
propriétés, labels `@nom`). `↑`/`↓` naviguent, `Tab`/`Entrée` insèrent, `Échap` ferme ; le
style `- ` des déclarations et l'indentation sont conservés. Les commentaires `//` et les
sections `#` sont reconnus pour filtrer. Fichiers : `NISMA_Ide/wwwroot/index.html`
(`#completion`), `app.css`, `app.js` (voir `NISMA_Ide/README.md`). Fonctionne en mode
service et en export statique. Vérifié au navigateur (Chromium) : double `Tab` sur `ag` →
liste, `# dec` → `# declare`, `ca` avec `field cAMP` déclaré → `cAMP` (`champ`) en tête,
`Ctrl+Espace`, flèches et `Entrée`.

### 2.22 Endpoint IA de l'atelier — versions locale et statique (2026-12-27, maj 2026-12-31)

Deux versions déployables de PAUL :
- **locale** (défaut, `dotnet run --project NISMA_Ide` ou `dotnet build NISMA.sln`) : backend
  complet — compilation serveur, projets/home modifiables, échanges NetBioDyn (`postMessage`
  et jeton `/api/handoff`), assistant IA compilé (`NismaAssistant=true`) et optionnel ;
- **statique** (`./publish_static.sh dist/static`) : aucun backend, compilation WASM dans le
  navigateur, pas d'assistant, pas de jeton de transfert (seul `postMessage` avec
  `allowedReturnOrigins`), écritures de projets désactivées ; Git local par dossier choisi
  (File System Access) sur l'appareil. C'est la version pour VirtuLab/La Forge Éducation.

L'onglet **Réglages** affiche le mode courant. L'assistant n'est actif que si
`NISMA_ASSISTANT_URL` et `NISMA_ASSISTANT_MODEL` sont configurés (champs de Réglages ou
`NISMA_ASSISTANT_API_KEY` optionnelle, jamais exposée) ; `-p:NismaAssistant=false` permet
encore un service sans IA. L'assistant consulte aussi la documentation officielle en lecture
seule (`list_docs`, `search_docs`, `read_doc`, lecture paginée, `PAUL_NF_ROOT` pour le dépôt
NF) et travaille dans un **espace de travail** par projet : profil par défaut Chercheur en
**lecture seule**, interrupteur **Lecture / écriture** pour autoriser les mutations, contexte
limité au script, à la sélection ou aux fichiers cochés, projets de référence en lecture
seule. Les profils, surcharges et le journal local sont décrits dans `PAUL-ESPACES.md` ;
l'agent `git` local (`/api/workspace/run`) gère `init`, `status`, `commit`, `branch`,
`switch` sans publication.

Routes : `GET /api/assistant/config` et `POST /api/assistant` (proxy OpenAI-compatible
`/chat/completions`, prompt système NISMA, contexte sélectionné, limites de taille, origine
et débit ; détection des modèles et test via `/api/assistant/models` et `/api/assistant/test`,
niveaux de réflexion par modèle). L'interface ajoute un onglet **Assistant** avec historique,
envoi par Entrée / nouvelle ligne par Maj+Entrée, commande `/steer`, revue diff des
modifications, journal et outils filtrés par la politique du projet (`compile_script`,
`suggest_editor`, `list_files`, `read_file`, `open_file`, `list_home`, `read_home`,
`create_file`, `create_folder`, `edit_file`, `edit_editor`, `delete_file`, `git_status`,
`git_commit`, `terminal_run`, outils documentaires). Le terminal suit le projet courant :
modes pédagogique (désactivé), scientifique (commandes projet, conteneur sans réseau pour
les calculs) et expert (session interactive et shell système après activation explicite).
Un client **MCP stdio** (32 serveurs au plus, préréglages scientifiques, serveurs
personnalisés réautorisés et branchés avec confirmation, outils `mcp__serveur__outil`
exécutés côté backend) complète l'ensemble. Documentation : `docs/assistant-ia.md`,
`docs/terminal.md`, `NISMA_Ide/PAUL-ESPACES.md`, `NISMA_Ide/PAUL-ARCHITECTURE.md`.
`session-config.assistant` signale la disponibilité sans 404 en construction publique. Un
NISMA local peut se relier à un NF personnel via
`NISMA_ALLOWED_RETURN_ORIGINS`/`Nisma:AllowedReturnOrigins` et `nisma.json` (§6.2 de
`INSTALL.md`). Fichiers : `NISMA_Ide/Program.cs`, `NISMA_Ide.csproj`,
`NISMA_Ide/Workspace.cs`, `NISMA_Ide/ProjectOperations.cs`, `NISMA_Ide/AssistantAccess.cs`,
`wwwroot/index.html`, `app.css`, `app.js`, `browser-git.js`, `NISMA_Ide/README.md`.

### 2.23 Conditions : lecture d'une propriété de mesure (2026-12-29)

- Une condition (de comportement ou de modificateur `when ... everywhere`) peut lire une
  propriété d'une mesure : `measure("Agregation", "densite") > get(P, seuil)` ou
  `measure("Agregation", "densite") > 0.293`. La formule produite garde l'appel
  `measure("Nom", "propriete")` tel quel ; la mesure et sa propriété sont vérifiées à la
  compilation (`mesure « X » inconnue`, `la mesure « X » n'a pas la propriété « y »`).
- Implémentation : `MeasureRefCond` (`NISMA_Lang/Syntax.cs`), `ConditionReader.ReadMeasureRef`
  (`Parser.cs`), `Compiler.MeasureRefFormula` (`Compiler.cs`). C'est ce qui permet les
  déclencheurs par seuil de densité du modèle slug (`Dictyostelium_hybrid_v2_slug`).
- Documentation `LANGAGE.md` §8, `GUIDE.md` §5 ; test `verify_slug.py`.

### 2.24 Onglets coloriés, `.ni`/`.md` éditables, apparence (2026-12-29)

- Le premier onglet de la fenêtre de gauche est désormais **le script `.ni` lui-même** (nommé
  d'après le fichier, « Sans titre.ni » sinon) : plus d'onglet « Éditeur ». Ouvrir un `.ni`
  l'active en édition ; un `.md` s'ouvre dans un onglet **éditable par défaut** (source surlignée,
  bouton « Enregistrer », bascule « Visualisation » avec rendu HTML/images/mermaid).
- **Coloration syntaxique** des onglets visualiseurs et de la mini-vue : NISMA, PlantUML/UML,
  Mermaid, Graphviz, XML/HTML, JSON, Markdown, Python, Julia, C/C++, C#, Java, Kotlin,
  JavaScript/TS, CSS, shell, R, YAML, TOML/INI, SQL, LaTeX/BibTeX, Makefile ; moteurs locaux
  (`highlightCode`/`languageOf` dans `app.js`, aucune dépendance externe).
- **Enregistrement** des fichiers texte : `PUT /api/project/{id}/file/{name}` et
  `PUT /api/home/file?path=&name=` (`Projects.SaveFile`, `HomeBrowser.SaveFile`, corps
  `{content}`, 200/400/404/413, texte existant uniquement, UTF-8 sans BOM) ; bouton
  « Enregistrer le `.ni` » dans l'en-tête, enregistrement automatique du `.ni` lié à une
  compilation réussie ; indisponible en version statique (message).
- **Apparence** dans l'onglet Réglages (client, `localStorage` `paul.style`, aussi en statique) :
  thème Clair/Sombre, profil de coloration (Classique, Vif, Monokai, Solarized, Contraste), police
  et taille (9–28 px) de l'éditeur.
- Fichiers : `NISMA_Ide/wwwroot/{index.html,app.css,app.js}`, `Projects.cs`, `HomeBrowser.cs`,
  `Program.cs`, `Settings.cs` ; tests : `verify_project_resources.py` (28), `verify_settings.py`
  (38), vérification navigateur CDP (thème, coloration, édition/enregistrement `.ni` et `.md`).

### 2.26 Scripts de lancement local `launch.sh` (2026-12-29)

`NISMA/launch.sh` construit et lance PAUL (actions `--build`, `--deploy`, `--launch`, `--stop`,
`--status`, `--logs`, `--open` ; défaut = build + déploiement du service local sur 5080, assistant
inclus). Options de test de déploiement : `--static` (export WASM sans backend, même port),
`--service`, `--no-assistant` (`-p:NismaAssistant=false`), `--port N`, `--nf-origin LIST`
(origines NF autorisées, séparées par des virgules), `--no-build`. Serveur lancé en arrière-plan
(PID/journal dans `$XDG_RUNTIME_DIR/paul-launch-<uid>/`), attente de la santé HTTP avant retour.
Scripts jumeaux : `Centyllion/NetBioDyn_Forever/launch.sh` (bundle web + `serve.py`, options
`--nisma-url` qui surcharge `/nisma.json` sans modifier le fichier suivi, `--no-php`, `--port`) et
`NetBioDyn_Simulators/launch.sh` à la racine (orchestre les deux, `--static`, `--no-assistant`,
`--port-nisma`, `--port-nf`, `--nf-origin`, `--nisma-url`, `--keep-nisma-json`, `--launch` ouvre
Chromium sur les deux pages). `serve.py` accepte `--nisma-url URL` (route `/nisma.json` surchargée
en mémoire pour les tests).

### 2.25 Liaison statique PAUL/NISMA–NetBioDyn (2026-12-29)

- Export statique avec origines autorisées :
  `DOTNET=/workspace/dotnet/dotnet ./publish_static.sh dist/static https://origine-nf` (ou éditer
  `allowedReturnOrigins` dans `nisma-config.json`).
- Côté PAUL (`app.js`) : si l'ouvrant NetBioDyn est joignable, envoi `postMessage` comme en
  service ; en statique sans ouvrant, repli **même origine** par `localStorage`
  (`nisma.handoff.<session>` + `?from=nisma&handoff=local&nisma=…&session=…`) puis repli **autre
  origine** par fragment `#nisma-handoff=<base64url(JSON {ok, nbd2, source, session})>` (plafond
  700 000 caractères). Sinon message invitant à « Enregistrer sous » et importer le `.nbd2`.
- Côté NetBioDyn Forever : `nisma.json`, `version.json`, `bugreport.json`, `css/…` et
  `js/…` sont désormais lus en **chemins relatifs** (hébergement sous un sous-chemin possible) ;
  `NismaProtocol.base64UrlDecode`, `NismaSession.pendingHandoff` et
  `ShowPage.consumePendingNismaHandoff` consomment le fragment et le transfert local. Test bout en
  bout navigateur avec export statique réel : `postMessage` (nbd2 1 502 caractères reçu, origine
  et session vérifiées), repli fragment (payload décodé, `ok`, session) et repli même origine
  (`localStorage` relu) vérifiés.

### 2.27 Explorateur PAUL : fichiers, dossiers, types, onglets (2026-12-29)

- **Ouvrir un projet** : un seul bouton **« Ouvrir un projet… »** ; la fenêtre d'exploration
  liste les dossiers et les descripteurs `.paul` : un clic sur un dossier contenant un projet ou
  sur son fichier `.paul` ouvre directement le projet (un dossier ordinaire s'ouvre pour
  continuer à naviguer). **« ↑ Remonter » parcourt tout le système de fichiers** au-delà du home
  (chemins absolus acceptés par l'API browse/folder) ; « Annuler » ferme la fenêtre. En export
  statique, le bouton garde le sélecteur de dossier.
- **Arbre du projet** : sous-dossiers et fichiers imbriqués (indentation), responsives ; le
  bouton **« Ajouter »** propose **Un fichier** ou **Une URL** : « Un fichier » ouvre
  l'explorateur système (départ : home, remontée jusqu'à la racine ; « Annuler » referme) avec
  la case **« En tant que lien symbolique »** (décochée par défaut : copie du fichier ; cochée :
  lien symbolique, lecture seule), « Une URL » ouvre le formulaire titre + URL. Les boutons sont
  complétés par **« Créer »** (liste déroulante des types/templates, triée par libellé) et
  **« Nouveau dossier… »**.
- **Actions par ligne** : `✎` renommer, `⇄` déplacer, `⧉` dupliquer (fichiers, à gauche de la
  croix), `✕` rouge **« Enlever du projet »** (fichier ou dossier) avec **fenêtre de
  confirmation**. Le renommage est refusé pour `.nbd2` ; sur un `.ni`, `✎` renomme **tout le
  projet** (dossier, `<Projet>.paul`, attribut `id`/`title`, `.ni` et `.nbd2` associés,
  attribut `script` et entrées du descripteur). « Enlever du projet » **ne détruit pas** les
  fichiers : un fichier reste sur le disque et devient invisible dans PAUL (`<removed><entry
  name="…"/></removed>` dans le `.paul`) ; un dossier est déplacé dans le sous-dossier caché
  `.removed/` du projet. Le déplacement se fait aussi par **glisser-déposer** sur un dossier, sur
  l'en-tête du projet ou sur la zone « racine du projet » (sans confirmation).
- **API** (projets `Projects/` et dossiers du home) : `POST /api/project/{id}/folder`,
  `/create`, `/duplicate`, `/move`, `DELETE /api/project/{id}/file/{**name}` et `/folder/{**name}`
  (miroir `/api/home/{folder,create,duplicate,move}` et `DELETE /api/home/{file,folder}`);
  descripteur `.paul` et script `.ni` protégés ; validation des chemins, refus des collisions.
- **Types de fichiers** : `NISMA_Ide/default-filetypes.json` (surcharge utilisateur
  `~/.config/paul/filetypes.json` ou `PAUL_FILETYPES_FILE`, éditable dans **Réglages > Types de
  fichiers**, `GET/PUT/DELETE /api/filetypes`). Chaque type déclare `id`, `label`, `extensions`,
  `language`, `kind`, `editable`, `wysiwyg`, `template`. Un `.nbd2`/`.netbiodyn` ne peut jamais
  être déclaré éditable (refus à l'enregistrement et garde-fou côté client). Types fournis :
  Markdown, XML, UML/PlantUML, Mermaid, texte, Python, Julia, JSON, YAML, TOML/INI, HTML, CSS,
  SQL, LaTeX, BibTeX, C/C++, C#, JavaScript, shell, R, script NISMA.
- **Édition** : les fichiers déclarés `editable` s'ouvrent en onglet d'édition (coloration,
  « Enregistrer », `Ctrl+S`) ; les `.md`/types `wysiwyg` ont en plus une **bascule WYSIWYG**
  (barre d'outils : H1–H3, paragraphe, gras, italique, listes, citation, code, lien, image
  envoyée au projet, ligne horizontale) qui resérialise le Markdown au retour. L'image insérée
  est ajoutée au projet, **affichée dans le WYSIWYG** et **écrite dans le code Markdown**
  (`![alt](image.png)`) ; la même image peut être insérée plusieurs fois (fichier réutilisé sans
  erreur de doublon).
- **Réglages** en sous-onglets **Home**, **Assistant IA**, **Styles**, **Types de fichiers**.
- **Langues de l'interface et de l'aide** : sélecteur de drapeau dans la barre supérieure, dix
  langues (français, anglais, italien, allemand, espagnol, portugais, arabe, chinois simplifié,
  japonais, coréen, vietnamien, indonésien, swahili, hindi, bengali, thaï, ourdou, haoussa, amharique, turc, persan, polonais, ukrainien, roumain, wolof, kinyarwanda, quechua, guarani), choix mémorisé dans `localStorage`, arabe en direction de texte RTL
  sans renverser l'interface. Les traductions sont des **modules JSON** dans
  `NISMA_Ide/wwwroot/langues/` (interface, aide, tutoriels, terminologie et commandes), chargés
  par `i18n.js` ; le bouton 📄 télécharge le modèle `_template.json` à compléter et à proposer via
  le forum La Forge Edu. **Réglages → Divers** règle les niveaux optionnels (interface+pédagogie
  1–2 actif par défaut, terminologie 3 et commandes/langage 4 désactivés par défaut) et l'alphabet
  (latin par défaut ou alphabet de la locale). Les commandes NetBioDyn et le langage NISMA
  restent en anglais tant que le niveau 4 n'est pas branché sur le compilateur. Détail :
  `docs/langues.md`.
- **Onglets de droite** dans l'ordre : **Projet**, **Assistant**, **Log** (résumé de compilation
  + problèmes), **Réglages**, **Aide**. La compilation ouvre l'onglet Log ; ouvrir/charger un
  fichier ne quitte plus l'onglet Projet.
- **Miniatures au survol** : plus de visionneuse permanente sous l'arbre ; après **1 seconde**
  de survol du nom d'un fichier, une infobulle affiche la miniature (image, PDF, Markdown rendu,
  texte coloré ; hauteur ~400 px). Un clic sur un fichier l'ouvre directement dans un onglet
  (édition si le type est éditable et non lié, visualisation sans édition sinon) ; les boutons
  « Ouvrir dans un onglet » et « Ouvrir dans l'éditeur » ont été supprimés.
- **Liens URL de projet** (2026-12-29, refonte 30-12 : ajout via **Ajouter > Une URL**) :
  titre + URL http/https uniquement, déclaration `<links><link name="…" url="…"/></links>` dans
  le descripteur `.paul`, liste dans l'arbre avec icône 🌐, suppression avec confirmation (croix
  rouge). Un clic sur le lien ouvre un onglet **sous-navigateur** : barre d'URL en lecture seule,
  iframe en bac à sable, bouton « Recharger » et lien « Ouvrir dans un onglet du navigateur »
  (repli si le site refuse l'intégration X-Frame-Options/CSP). API :
  `POST/DELETE /api/project/{id}/link` et `/api/home/link` (`{name,url}` ; refus des URL non
  http(s), des doublons et des noms invalides).
- **Liens symboliques** (version locale, 2026-12-29, refonte 30-12 : case à cocher dans
  **Ajouter > Un fichier**) : le fichier choisi dans l'explorateur du home est soit copié, soit
  lié symboliquement dans le dossier du projet et déclaré dans le `.paul` (`linked="true"`,
  `linkTarget=…`). API unifiée `POST /api/project/{id}/attach` et `/api/home/attach`
  (`{source,name,symlink}`). L'entrée porte l'icône
  🔗 : un clic affiche la **cible** dans une fenêtre d'information ; l'édition/enregistrement
  d'un fichier lié est refusé côté serveur (`400`) et masqué côté interface ; la duplication
  recrée un lien symbolique ; la suppression du lien ne touche pas la cible ; l'export statique
  copie le contenu comme fichier ordinaire sans exposer le chemin cible. API :
  `POST /api/project/{id}/symlink` et `/api/home/symlink` (`{name,target}`), et
  `POST /api/project/{id}/attach` / `/api/home/attach` (`{source,name,symlink}`) pour ajouter
  un fichier copié ou lié depuis l'explorateur ; `GET /api/home/browse` renvoie aussi
  `files`, `location` (chemin absolu courant) et `parent` (chemin absolu, remontée jusqu'à `/`)
  pour la fenêtre unique d'ouverture/ajout ; `POST /api/project/{id}/rename`,
  `/rename-project`, `/api/home/rename`, `/rename-project`.
- **Projets et NF** (2026-12-30) : `Projects.Create` crée aussi `captures/` et `exports/` ; la
  bibliothèque de modèles et projets NISMA est désormais **versionnée dans le dépôt
  NetBioDyn Forever** (`Centyllion/NetBioDyn_Forever/NetBioDyn_Models/`, ancien emplacement
  racine toujours accepté en repli). Côté NF, « Ouvrir un projet » et « Enregistrer sous »
  (dossier de projet) écrivent `<Nom>.nbd2` + `<Nom>.paul`, créent `captures/` et `exports/` et
  adoptent le dossier comme dossier de travail (captures, journal, exports dans le projet) ;
  `save_bridge.py` crée le `.paul` et les sous-dossiers en repli hors File System Access.
- **Tests** : `NISMA_Ide/tests/verify_file_ops.py` (51 contrôles API home + projet + types +
  liens URL + liens symboliques), CDP : arbre/actions, duplication, création Markdown, bascule
  WYSIWYG aller-retour (`<h1>Titre</h1>` → `# Titre`), déplacement, suppression avec
  confirmation, miniature (400 px), sous-onglets Réglages, ajout/suppression de lien URL,
  onglet sous-navigateur, icône 🔗 et chemin, lecture seule d'un fichier lié.

## 3. Modèle objet

### 3.1 `Agent` — entité active

| Propriété | Type | Obligatoire | Plage |
|---|---|---|---|
| `id` | `int` | oui | >= 0 |
| `name` | `string` | oui | — |
| `color` | `string` (CSS) | oui | 145+ couleurs |
| `icon` | `string` | oui | FontAwesome 5.0.9 |
| `invisible` | `bool` | non | booléen |
| `size` | `double` | non | [1, 5] |
| `description` | `string` | non | texte libre |
| `halfLife` | `int` | non | >= 0 |
| `initialAge` | `int` | non | âge initial des agents (défaut 0, omis si 0) |
| `movementProbability` | `double` | non | [0, 1] |
| `allowedDirections` | `List<string>` | non | 8 directions |
| `fieldProductions` | `Dictionary<int,float>` | non | champ→valeur |
| `fieldInfluences` | `Dictionary<int,float>` | non | champ→valeur |
| `fieldPermeable` | `Dictionary<int,float>` | non | champ→valeur |
| `boundaryConditions` | `BoundaryConditions` | non | `{left,right,top,bottom}` (bool, défaut `true` = torique) ; omis si toutes les parois sont ouvertes |
| `properties` | `List<GrainProperty>?` | non | `[{name, type, default}]` ; `type` vaut `double` par défaut et est omis alors ; types : `uint`, `int`, `bool`, `double`, `positiveDouble`, `string`, `vector2`, `vector3`, `matrix2`, `matrix3` |

### 3.2 `Behaviour` — règle de réaction

| Propriété | Type | Obligatoire | Plage |
|---|---|---|---|
| `name` | `string` | oui | — |
| `id` | `int` | non | identifiant cible de `Set(B, id, ON\|OFF)` ; omis si 0 |
| `enabled` | `bool` | non | défaut `true` ; écrit seulement si `false` |
| `description` | `string` | non | — |
| `probability` | `double` | non | [0, 1] (par défaut 1) |
| `agePredicate` | `Predicate` | non | `{op, constant}` (conservé pour rétrocompatibilité) |
| `agePredicates` | `List<Predicate>` | non | lignes supplémentaires « âge de la simulation » ; omis si vide ; toutes ET entre elles et avec `agePredicate` |
| `formula` | `string` | non | formule de condition, ex. `count(0)>=3 && count(0)<5` |
| `actions` | `string` | non | actions impératives (`AddProduct`, `Remove`, `Move`, `SetField`…) ; méta-actions interdites ici |
| `fieldPredicates` | `List<FieldPredicate>` | non | `champId → prédicat` |
| `mainReactiveId` | `int` | oui | >= 0 |
| `mainProductId` | `int` | non | >= 0 |
| `sourceReactive` | `int` | non | >= -1 |
| `fieldInfluences` | `Dictionary<int,float>` | non | champ→valeur |
| `reaction` | `List<Reaction>` | non | liste de réactions ; chaque réaction peut porter `transfers` (`property`, `operation`, `sourceReactive`, `targetProduct`) |
| `agentCountPredicates` | `List<AgentCountPredicate>` | non | omis si vide ; chaque prédicat `{agentId, op, count}` est toujours écrit en entier (cf. §4.1ter) |
| `transfers` | `List<PropertyTransfer>?` | non | lignes « Propriétés » du produit principal ; remplace `sourceReactive` |
| `boundaryConditions` | `BoundaryConditions?` | non | parois du voisinage visible ; omis si torique partout |
| `grainProxy` | `GrainProxyBehaviour?` | non | lien d'un comportement engendré vers le proxy d'agent (`agentId`, `kind` `movement`/`half_life`) ; omis si absent |

### 3.3 `Field` — structure d'espace

| Propriété | Type | Obligatoire | Plage |
|---|---|---|---|
| `id` | `int` | non | >= 0 |
| `name` | `string` | oui | — |
| `color` | `string` (CSS) | oui | — |
| `invisible` | `bool` | non | booléen |
| `allowedDirections` | `List<string>` | non | 8 directions |
| `speed` | `float` | non | [0, 1] (par défaut 0.8) |
| `halfLife` | `int` | non | >= 0 (par défaut 10) |
| `toric` | `bool` | non | défaut `true` (torique) ; `false` = bordure imperméable ; omis si `true` |
| `walls` | `FieldWalls?` | non | parois par côté (`left/right/top/bottom` : `TORIC`, `NEUMANN`, `DIRICHLET`, plus `leftValue` etc. pour Dirichlet) ; omis si absent |
| `formula` | `string` | non | formule (évaluée dynamiquement) |

### 3.4 `GrainModel` — modèle de simulation

```json
{
  "name": "Modèle de test",
  "description": "Description",
  "grains": [ /* Grain[] */ ],
  "behaviours": [ /* Behaviour[] */ ],
  "executionBlocks": [ /* ExecutionBlock[] */ ],
  "fields": [ /* Field[] */ ],
  "modifiers": [ /* SimulationModifier[] */ ],
  "measures": [ /* Measure[] */ ],
  "geometries": [ /* Geometry[] */ ],
  "exports": [ /* Export[] */ ],
  "variables": [ /* GlobalVariable[] */ ]
}
```

Les collections `executionBlocks`, `fields`, `modifiers`, `measures`, `geometries`,
`exports` et `variables` sont omises quand elles sont vides. Les éléments `Measure`,
`Geometry`, `Export`, leurs formes et leurs cibles sont décrits au §2.10 et dans
`NISMA_Core/ModelElements.cs` ; les variables globales au §2.12 et dans
`NISMA_Core/GlobalVariable.cs`.

### 3.6 Raster initial dessiné des champs (`simulation.fieldInitial`)

L'éditeur Centyllion peut enregistrer, pour un champ, les valeurs peintes à la main dans le
modèle : `simulation.fieldInitial` est une liste optionnelle d'objets
`{ "fieldId": 0, "cells": { "<index>": <valeur> } }`, où `index = y * width + x` et la valeur
est bornée à `[minField, 1]`. Le raster est appliqué **après** les formules `initial` des
systèmes d'équations au premier pas, conservé par le rewind et visible au pas 0. Il est omis
quand il est vide ; les scripts NISMA ne l'émettent pas, mais le type `FieldInitialCells` et la
propriété `Simulation.FieldInitial` existent dans `NISMA_Core/Simulation.cs`. Les valeurs
peintes lorsque la simulation est au-delà du pas 0 (état courant) ne sont pas dans le fichier.

### 3.5 `GlobalVariable` — variable globale typée

| Propriété | Type | Obligatoire | Remarque |
|---|---|---|---|
| `name` | `string` | oui | identifiant `[A-Za-z_][A-Za-z0-9_]*` ; `P` réservé |
| `type` | `string` | non | `double` par défaut (omis) ; `uint`, `int`, `bool`, `positiveDouble`, `string`, `vector2`, `vector3`, `matrix2`, `matrix3` |
| `value` | `string` | non | valeur initiale ; `"0"` par défaut (omis) ; lue par `get(P, "nom")` |

---

## 4. Sérialisation

### 4.1 JSON — `JsonUtils<T>`

```csharp
public class JsonUtils<T>
{
    public T Load(string path);   // Lecture + désérialisation JSON
    public void Save(string path, object obj); // Écriture + sérialisation JSON
}
```

Utilise `System.Text.Json` avec `[JsonPropertyName]` pour le mapping.

### 4.1bis Champ `updatePlan`

Le modèle porte un plan de mise à jour optionnel, stocké dans `model` après `description`
et avant `agents` :

| Valeur | Signification | Sérialisation |
|---|---|---|
| `"Parallel"` (défaut) | Calculs depuis l'état initial du pas | champ absent |
| `"Sequential"` | Applications immédiates, ordre aléatoire | `"updatePlan": "Sequential"` |

- Classe : `Model.UpdatePlan` (`NISMA_Core.Model`), constantes `Model.ParallelUpdatePlan`
  et `Model.SequentialUpdatePlan`, propriété `Model.IsSequential`.
- `JsonUtils.SaveNbd` retire le champ si sa valeur n'est pas `"Sequential"`.

### 4.1ter Contrat de sérialisation des champs de bordure et de count (2026-11-12)

Alignement sur le contrat d'écriture de CentyllionExtend (Kotlin
`@EncodeDefault(ALWAYS)` sur les champs correspondants). Trois nouveaux
membres :

| JSON | Classe C# | Règle d'écriture | Règle de lecture |
|---|---|---|---|
| `agents[].boundaryConditions` | `Agent.BoundaryConditions` (nullable) + classe `BoundaryConditions` (`Left/Right/Top/Bottom`, défaut `true`, `IsToric`) | omis si toutes les parois sont ouvertes ; sinon **les 4 parois sont toujours écrites** | parois absentes = `true` (les fichiers legacy partiels ex. `{"left":false}` restent lisibles) ; `Agent.EffectiveBoundaryConditions` renvoie le défaut torique si nul |
| `fields[].toric` | `Field.Toric` (nullable) + `Field.IsToric` | omis si `true` ; écrit `false` seulement si imperméable | absent = torique |
| `behaviours[].agentCountPredicates` | `Behaviour.AgentCountPredicates` (nullable) + classe `AgentCountPredicate` (`GrainId` défaut -1, `Op` défaut `"GreaterThanOrEquals"`, `Count`) | omis si liste vide ; chaque prédicat présent **écrit toujours** `agentId`, `op` et `count` | liste absente = null |

`agentId < 0` sur un prédicat de count = « tout agent voisin occupé »
(8 directions, bornes 0-8).

`JsonUtils.SaveNbd` applique le nettoyage correspondant : suppression de
`boundaryConditions` si toutes les parois sont `true`, suppression de
`toric` si `true`, suppression de `agentCountPredicates` si vide.

Vérifié par test console (16 assertions) : écriture du nouveau format,
nettoyage, round-trip de (dé)sérialisation et lecture d'un fichier
legacy CentyllionExtend à `boundaryConditions` partiel.

### 4.2 XML — `XmlSerializer`

Les classes portent `[Serializable]` et `[XmlRoot(...)]` pour la compatibilité XML.

---

## 5. Exemple de simulation

Fichier `models/nisma_format.json` :

```json
{
  "name": "Fourmis",
  "description": "Agent bleus et rouges",
  "updatePlan": "Sequential",
  "grains": [
    {
      "id": 0,
      "name": "Bleu",
      "color": "Blue",
      "icon": "square-full",
      "halfLife": 0,
      "movementProbability": 1,
      "allowedDirections": ["Right", "RightUp", "RightDown"]
    }
  ],
  "behaviours": [
    {
      "name": "Bouge",
      "probability": 1,
      "agePredicate": { "op": "GreaterThanOrEquals", "constant": 50 },
      "mainReactiveId": 0,
      "mainProductId": 0,
      "sourceReactive": -1,
      "reaction": [{
        "reactiveId": 0,
        "productId": 0,
        "sourceReactive": -1,
        "allowedDirections": ["Left", "Up", "Right", "Down"]
      }]
    }
  ],
  "fields": [
    {
      "id": 0,
      "name": "F-Bleu",
      "color": "Blue",
      "speed": 0.8,
      "halfLife": 10,
      "formula": "(1+sin(step/25))/2"
    }
  ]
}
```

---

## 6. Construction et test

### 6.1 Prérequis

- .NET 8.0 SDK (installé à `/workspace/dotnet`)
- Variables d'environnement :
  - `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`
  - `PATH=/workspace/dotnet:$PATH`

### 6.2 Commandes

```bash
# Construire le noyau (bibliothèque utilisée par tous les exemples)
dotnet build NISMA_Core/NISMA_Core.csproj

# Compiler un script NISMA en modèle .nbd2
dotnet run --project NISMA_Lang -- NetBioDyn_Models/Projects/GoL_Engine/game_of_life.ni -o game_of_life.nbd2

# L'atelier web (coloration, compilation, téléchargement)
dotnet run --project NISMA_Ide
```

La solution complète se construit par `dotnet build NISMA.sln`.

### 6.3 Résultats des tests (historique, ancien programme de test supprimé)

```text
=== Test 1 : Agent complet ===
Agent créé : { "id": 0, "name": "Agent", "color": "DarkGoldenRod", ... }

=== Test 2 : Comportement complet ===
Comportement créé : { "name": "Cristallisation", "agePredicate": { "op": "GreaterThanOrEquals", "constant": 50 }, ... }

=== Test 3 : Champ ===
Champ créé : { "id": 0, "name": "Champ", "speed": 0.8, "halfLife": 10, "formula": "(1+sin(step/25))/2" }

=== Test 4 : Sérialisation JSON ===
Agent en JSON : { "id": 0, "name": "Agent", ... }

=== Test 5 : Chargement d'un modèle ===
Chargement réussi : 2 agents, 1 comportements, 1 champs
  Agent : Agent (id=0), Agent : Agent 1 (id=1)
  Comportement : Cristallisation (mainReactiveId=0)
  Champ : Champ (id=0, speed=0.8)

=== Test 6 : Modèle complet sauvegardé ===
Modèle sauvegardé dans models/sample_test.json
```

### 6.4 Test 7 : Méta-modèle avec héritage et comportements génériques

**Description** :
Mapper la relation d'héritage entre types d'agents et générer
automatiquement toutes les combinaisons de comportements concrets.

**Exemple** :
- Types abstraits : `lymphocyte` (hérite de rien), `CelluleCible` (hérite de rien)
- Sous-types concrets :
  - `LA`, `LB` → héritiers de `lymphocyte`
  - `A`, `B`, `C` → héritiers de `CelluleCible`
- Comportement générique : `Lymphocyte-Cible` s'applique à la catégorie `["lymphocyte", "CelluleCible"]`

**Résultat** :
- **5 agents concrets générés** : LA (id=0), LB (id=1), A (id=2), B (id=3), C (id=4)
- **6 comportements générés** :
  - LA-A, LA-B, LA-C
  - LB-A, LB-B, LB-C

Chaque comportement généré est une réaction entre l'agent actif (LA/LB) et le
agent cible (A/B/C), avec les IDs de réactions et de produits automatiquement assignés.

---

## 7. Schéma XSD (XML/models.xml)

Le fichier `XML/models.xml` est un schéma XSD partiel pour la validation XML des
descripteurs de simulation. Il est encore en brouillon et doit être complété.

### 7.1 Structure actuelle

```xml
<schema xmlns="http://www.w3.org/2001/XMLSchema"
        targetNamespace="http://www.univ-grenoble-alpes.fr/somethingsomething">

  <element name="models" type="nbd:Model"/>
  <complexType name="Model">
    <sequence>
      <element name="grains" type="nbd:Grains" minOccurs="0" maxOccurs="unbounded"/>
      <element name="behaviours" type="nbd:Behaviours" minOccurs="0" maxOccurs="unbounded"/>
      <element name="fields" type="nbd:Fields" minOccurs="0" maxOccurs="unbounded"/>
    </sequence>
  </complexType>
  <!-- ... Types : Grains, Behaviours, Fields, Pairs, react, Formulae ... -->
</schema>
```

### 7.2 Types

- `Agents` : `id`, `name`, `color`, `icon`, `invisible`, `size`, `description`,
  `halfLife`, `movementProbability`, `allowedDirections`, `fieldProductions`,
  `fieldInfluence`, `fieldPermeable`.
- `Behaviours` : `name`, `probability`, `agePredicate`, `mainReactiveId`,
  `mainProductId`, `sourceReactive`, `reaction`, `fieldInfluences`.
- `Fields` : `id`, `name`, `color`, `allowedDirections`, `speed`, `halfLife`,
  `formula`.
- `Pairs` : `id`, `value`.
- `react` : `op`, `constant`.
- `Formulae` : TO DO.

---

## 8. Historique git

```
* 971213e  réorganisation et edits de grains et fieldTools
* 28e352d  test
* a6af342  initial shenanigans
* ddd88f2  minor correction
* 4ddb30e  xsd rough draft, NOT sure of choices but made them anyway
* 7bc361b  mental gymnastics
* dda7e6c  Delete Program.cs
* 157b560  Delete global.json
* 2dd6887  Delete test.csproj
* 0cc2af1  Delete test.sln
* 22e637b  this is better
* cd511b1  initial commit
```

---

## 9. Roadmap

| Tâche | Statut |
|---|---|
| Modèle objet Agent/Behaviour/Field | ✅ Terminé |
| Sérialisation JSON (JsonUtils<T>) | ✅ Terminée et testée |
| Sérialisation XML | ⚠️ Partielle (XSD en brouillon) |
| Méta-modèle avec héritage + comportements génériques | ✅ Terminé (Test 7) |
| Langage NISMA (scripting) | ⏳ À venir |
| Validation / tests | ✅ Terminée (tests passés) |
| Documentation | ✅ Terminée |

---

*Auteur : étudiante (originelle) + développement par l'assistant.*
*Dernière mise à jour : 2026-11-12 — conditions aux limites (`boundaryConditions`, `toric`) et prédicats de count (`agentCountPredicates`) dans le modèle et la sauvegarde.*
