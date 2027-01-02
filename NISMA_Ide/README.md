# NISMA — atelier

Un IDE pour le langage NISMA : éditeur avec coloration syntaxique, compilation par
**NISMA Core**, sortie `.nbd2` téléchargeable. Un seul processus, aucune dépendance
externe, aucun build front-end.

## Lancer

```
cd NISMA
/workspace/dotnet/dotnet run --project NISMA_Ide
```

puis ouvrir <http://127.0.0.1:5080>. Le port se change avec `--urls` :

En service local, si aucune origine n'est configurée, les retours de NetBioDyn Forever depuis
`http://localhost:8081` et `http://127.0.0.1:8081` sont acceptés par défaut ;
`NISMA_ALLOWED_RETURN_ORIGINS` ou `./launch.sh --nf-origin` remplacent cette liste.

```
/workspace/dotnet/dotnet run --project NISMA_Ide --urls http://0.0.0.0:5080
```

Rien à installer : `Microsoft.NET.Sdk.Web` est dans le SDK 8, l'interface est du HTML,
du CSS et du JavaScript servis tels quels. Pas de `npm`, pas de bundler, pas d'étape de
compilation côté navigateur.

### Déploiement derrière un reverse proxy (sous-chemin)

Le client JavaScript appelle `api/...` en relatif à la page (et non `/api/...`), tandis que le
service ASP.NET expose ses routes `/api/...` à sa racine. Il fonctionne donc à la racine d'un
hôte comme dans un sous-chemin, à condition que le proxy **retire le préfixe** :

```nginx
location /nisma/ {
    proxy_pass http://127.0.0.1:5080/;   # barre finale : /nisma/api/compile -> /api/compile
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-Proto $scheme;
}
```

L'URL publiée (et `nisma.json` de NetBioDyn) doit finir par une barre finale
(`https://virtulab.univ-brest.fr/nisma/`) : sans elle, les chemins relatifs `api/...` partent
du répertoire parent. L'origine autorisée pour la session liée se règle par
`NISMA_ALLOWED_RETURN_ORIGINS` (ou `appsettings.json`) avec l'origine exacte de NetBioDyn
(`https://<forge>`, sans chemin).

## Ce que fait l'atelier

- **Coloration syntaxique** lexicale : sections (`#`), blocs (`##`), lignes d'instruction, mots-clés,
  types (mots capitalisés), nombres, chaînes, opérateurs, commentaires `//`.
- **Indentation des labels** : `Entrée` après une ligne d'ouverture `@nom` (hors `@end_`)
  ajoute deux espaces ; les lignes suivantes gardent l'indentation courante ; `Maj+Tab`
  retire jusqu'à deux espaces en tête de ligne. Les scripts sans label ne sont pas concernés.
- **Autocomplétion** : `Tab` puis `Tab` rapidement sur un mot (ou `Ctrl+Espace`) ouvre une
  liste de suggestions au curseur. Elle propose les sections (`# declare`, `# systems`…), les
  mots-clés, constantes, fonctions, extraits de lignes prêts à l'emploi, et les noms déclarés
  dans le buffer courant : agents, champs, variables, tags, propriétés et labels `@nom`.
  `↑`/`↓` choisissent, `Tab` ou `Entrée` insère, `Échap` ferme ; cliquer sur une entrée
  l'insère aussi. Si la ligne commence par `- `, le tiret est conservé. L'autocomplétion est
  entièrement côté navigateur : elle fonctionne en mode service comme en export statique,
  sans modifier le compilateur.
- **Compilation** par `Ctrl+Entrée` ou le bouton ; le résultat s'affiche dans l'onglet **Log**
  (résumé chiffré puis problèmes) ; les onglets de droite sont, dans l'ordre : Projet, Assistant,
  Log, Réglages, Aide.
- **Langues** : sélecteur de drapeau dans la barre supérieure pour français, anglais, italien,
  allemand, espagnol, portugais, arabe, chinois simplifié, japonais et coréen ; choix dans
  `localStorage` (`paulLanguage`), arabe en direction de texte RTL sans renverser l'interface (LTR). Les traductions (interface **et aide**)
  sont des modules JSON dans `wwwroot/langues/` chargés par `i18n.js` ; le bouton 📄 télécharge
  `langues/_template.json` à proposer via le forum La Forge Edu. Les commandes et le langage
  NISMA restent en anglais.

- **Erreurs situées** : la ligne fautive est surlignée dans la marge et dans le texte, le
  message est cliquable et place le curseur sur la ligne.
- **Enregistrer sous** du `.nbd2` par `Ctrl+S` ou le bouton : le sélecteur natif
  (`showSaveFilePicker`, File System Access API) laisse choisir le nom proposé
  (`model "…"`, sinon `modele.nbd2`) et l'emplacement. Le handle du fichier enregistré est
  gardé dans IndexedDB et repassé en `startIn` au sélecteur suivant, qui rouvre donc dans
  le dernier dossier utilisé ; l'option `id: 'nisma-nbd2'` sert la même mémoire quand le
  handle n'est pas disponible. Sans l'API (Firefox, contexte non sécurisé) ou si elle
  échoue, repli sur le téléchargement Blob + lien `download`, donc sans restriction à
  Chrome ni Edge ; un clic annulé laisse la simulation inchangée.
- **Charger un script local** par le bouton **Charger…** ou `Ctrl+O` : un sélecteur de fichier
  lit un `.ni` (ou `.txt`) sur disque, demande confirmation avant de remplacer un script non vide,
  puis le place dans l'éditeur. La sortie compilée précédente est invalidée : il faut recompiler
  avant de pouvoir l'envoyer ou l'enregistrer sous ce nouveau nom.
- **Projet PAUL** : chaque projet de recherche est un projet *PAUL* (*Prototyping Agents and
  Universes Lab*), la couche qui organise et ingère un projet entier au-dessus de NISMA et de
  NetBioDyn Forever (voir `docs/projets-recherche.md`). L'onglet **Projet**, la boîte de création
  et la fenêtre **À propos** le nomment.
- **Fenêtre de gauche : onglets de fichiers** : le premier onglet (non fermable) est l'**onglet
  du script `.ni`**, nommé d'après le fichier (`demo.ni`, sinon `Sans titre.ni`) ; il est éditable.
  Aucun onglet nommé « Éditeur » : un **double-clic** sur le `.ni` du projet active cet onglet
  (un autre `.ni` du projet y est chargé). Un **double-clic** sur un autre fichier ouvre un onglet
  fermable (`×`) : images et PDF, **Markdown éditable par défaut** (source surlignée, bouton
  « Enregistrer », bascule Édition/Visualisation avec rendu HTML, images relatives et mermaid),
  et tout fichier texte/code **coloré selon son extension** — NISMA (`.ni`), PlantUML/UML
  (`.puml`, `.plantuml`, `.uml`), Mermaid (`.mmd`), Graphviz (`.dot`), XML (`.xml`, `.paul`),
  HTML, JSON (`.json`, `.nbd2`), Markdown, Python, Julia, C/C++, C#, Java, Kotlin, JavaScript/TS,
  CSS, shell, R, YAML, TOML/INI, SQL, LaTeX/BibTeX, Makefile. Un **simple clic** n'ouvre que
  l'aperçu miniature sous l'explorateur (coloré, bouton « Ouvrir dans un onglet »). Changer de
  projet ferme les onglets de fichiers ouverts. L'onglet `.nbd2` (JSON compilé) reste supprimé.
  Les modifications sont enregistrées dans le fichier par `PUT /api/project/{id}/file/{name}`
  ou `PUT /api/home/file?path=&name=` (bouton « Enregistrer le `.ni` » dans l'en-tête,
  « Enregistrer » pour un `.md`, `Ctrl+S` dans un `.md`, enregistrement automatique du `.ni` lié
  à une compilation réussie) ; en version statique l'enregistrement est indisponible (message).
- **Exemples** = projets de recherche de `NetBioDyn_Models/Projects/` qui portent un script `.ni`
  (un dossier par projet, décrit par `<Projet>.paul` ; voir `docs/projets-recherche.md`). La liste
  déroulante affiche l'identifiant du projet ; charger un exemple invalide aussi l'ancienne
  sortie compilée.
- **Ouvrir un projet** : un seul bouton **« Ouvrir un projet… »** (explorateur intégré : départ
  sur le home des projets réglable dans l'onglet **Réglages**, badge « projet PAUL » sur les
  dossiers qui portent un descripteur ; un clic sur le dossier ou sur son `.paul` ouvre le
  projet). **« ↑ Remonter » permet de parcourir tout le système de fichiers** au-delà du home
  (chemins absolus acceptés par l'API) ; en export statique, sélecteur de dossier du navigateur.
  Un `.ni` chargé par « Ouvrir… » ouvre son projet s'il existe ; sinon NISMA propose de créer le
  projet manquant (`POST /api/projects/create` : dossier, `<Projet>.paul`, script, `captures/`,
  `exports/`).
- **Onglet Projet** (panneau de droite) : titre, description, **arbre des sous-dossiers et
  fichiers** du projet courant (chemins relatifs, indentation). Un simple clic ouvre l'aperçu
  miniature sous l'arbre (image, PDF, Markdown rendu, texte coloré ; hauteur minimale 400 px pour
  les images/PDF/textes/Markdown) ; un double-clic ouvre l'onglet correspondant. Les fichiers
  servis sont ceux déclarés dans le XML (`GET /api/projects`, `GET
  /api/project/{id}/file/{name}`). Les `.md` ont une **bascule Markdown (code) / WYSIWYG**
  (barre d'outils : sections H1–H3, paragraphe, gras/italique, listes, citation, code, lien,
  image envoyée au projet, ligne horizontale) ; le rendu Markdown résout les images relatives et
  dessine les blocs ```mermaid (`wwwroot/vendor/mermaid.min.js`, copie locale).
- **Actions de l'explorateur** (projets modifiables : home local ou `Projects/` serveur) :
  boutons **Ajouter**, **Créer** et **Nouveau dossier…**. Chaque fichier porte `✎` (renommer ;
  absent pour `.nbd2` ; sur `.ni`, renomme le projet : dossier, `<Projet>.paul`, `id`/`title`,
  `.ni` et `.nbd2` associés), `⇄` (déplacer), `⧉` (dupliquer) et une croix rouge `✕`
  (**« Enlever du projet »**, avec confirmation : le fichier reste sur le disque et devient
  invisible via `<removed><entry name="…"/></removed>` ; un dossier part dans `.removed/`).
  « Créer » présente une **liste déroulante** des types templatés (tri alphabétique) et crée le
  fichier avec son template dans le dossier choisi. Les `.nbd2` ne sont jamais éditables.
- **Réglages en sous-onglets** : Home, Assistant IA, Styles, Types de fichiers (JSON des types
  éditables/ouvrables + templates, enregistrement et retour aux défauts, `.nbd2` non éditable
  imposé).
- **Ouvrir un projet / Ajouter** : un seul bouton **Ouvrir un projet…** (fenêtre d'exploration :
  clic sur un dossier « projet PAUL » ou sur son fichier `.paul` = ouverture). Le bouton
  **Ajouter** propose **Un fichier** (explorateur du home avec case **« En tant que lien
  symbolique »**, décochée par défaut) ou **Une URL** (titre + URL http(s) → lien 🌐, clic =
  onglet sous-navigateur iframe, suppression par croix rouge). Plus de boutons séparés « Ajouter
  un lien » / « Lien symbolique ».
- **Explorateur sans visionneuse permanente** : après 1 seconde de survol d'un fichier, une
  infobulle affiche sa miniature ; un clic ouvre directement un onglet (édition si éditable et
  non lié, visualisation sinon). Boutons « Ouvrir dans un onglet » / « Ouvrir dans l'éditeur »
  supprimés. L'image insérée en WYSIWYG est ajoutée au projet, affichée et écrite dans le code
  Markdown ; la même image peut être insérée plusieurs fois sans erreur de doublon.
- **Persistance** du script courant dans `localStorage` ; un rechargement ne perd rien. Une
  session liée à NetBioDyn a son propre brouillon (`nisma.ide.session.<nonce>`) et s'ouvre sur un
  éditeur vide si aucune source ne lui a été transmise.
- **À propos** : le titre `PAUL` est un bouton qui ouvre une fenêtre donnant les deux noms
  complets avec leurs initiales mises en valeur : **PAUL — Prototyping Agents and Universes Lab**
  (l'éditeur et le projet de recherche, au-dessus de NISMA et de NetBioDyn Forever) puis
  **NISMA — NetBioDyn Instructions for Simulation and Model Authoring** (le langage), l'auteur, la version — date et heure de construction plus commit court — et le lien du
  dépôt. Les valeurs viennent de `GET /api/about`, qui lit le commit dans le dépôt git
  contenant le binaire et la date dans le fichier de l'assemblage ; si git est absent, le
  commit est annoncé « inconnu » plutôt qu'inventé.

## Réglages (onglet Réglages)

- **Home des projets NetBioDyn** : répertoire de départ de l'explorateur « Ouvrir un dossier… ».
  Par défaut le dossier `NetBioDyn_Models` du dépôt (calculé pour l'utilisateur courant, donc
  propre à chaque poste) ; champ absolu, `~` accepté, bouton « Home par défaut ». Enregistré
  dans `~/.config/paul/settings.json` (permissions 600 sur Unix ; surcharge de chemin pour les
  tests : `PAUL_SETTINGS_FILE`), jamais dans le dépôt. L'assistant IA et les serveurs MCP peuvent
  aussi être configurés **sans démarrer PAUL** par un fichier JSON déclaratif :
  `nisma-ide.dll --validate-config <fichier>` puis `--apply-config <fichier>` ; schéma, champs,
  précédence, `apiKeyFile`/`${VAR}` et exemple de déploiement : `docs/config-fichier.md` et
  `paul.config.example.json` ; test `tests/verify_config_import.py`.
- **Assistant IA (construction standalone seulement)** : champs point d'API compatible OpenAI
  (le chemin `/chat/completions` est ajouté), modèle (liste déroulante alimentée par la
  détection), niveau de réflexion, et clé d'API (saisie masquée, jamais réaffichée : l'API
  n'expose que `apiKeySet`). Boutons « Détecter les modèles » (`POST /api/assistant/models`),
  « Tester la connexion » (`POST /api/assistant/test`) et « Effacer la clé ». La liste des
  niveaux de réflexion vient des métadonnées du fournisseur (OpenRouter, Ollama), ou d'une
  estimation clairement signalée, ou reste vide si rien n'est annoncé ; détails et choix dans
  `docs/assistant-ia.md`. Les réglages enregistrés priment sur `appsettings.json` et les
  variables `NISMA_ASSISTANT_*` ; l'assistant devient actif (onglet Assistant) dès que l'URL
  et le modèle sont valides, sans redémarrage. Champ **Plafond de tokens** (64–128 000, défaut
  4096, vide = défaut/`NISMA_ASSISTANT_MAX_TOKENS`), enregistré lui aussi dans les réglages.
  Bouton bleu **Aide** en haut du panneau (dialogue d'aide détaillée : installation `uv`,
  exemples arXiv/PubMed/fetch/DuckDuckGo/Semantic Scholar/Brave, dépannage). Section
  **Serveurs MCP (stdio)** : liste déroulante de modèles prêts à l'emploi (`GET /api/mcp/presets`,
  « Personnalisé », modèles historiques `fetch`, `arxiv`, `pubmed`, `ddg`, `semantic-scholar`,
  `brave-search`, connecteurs scientifiques intégrés `crossref`, `hal`, `github`, `gitlab`,
  `europe-pmc`, `openalex`, `zotero`, `uniprot`, `swissprot`, `chebi`, `biomodels`, `reactome`,
  `python`, `r`, `julia`, `cpp`, `dotnet`, `google-drive`, `icloud`, et serveurs personnalisés
  enregistrés `saved:<nom>`) et bouton « Ajouter ce serveur MCP » qui crée un élément
  prérempli ; liste repliable (accordéon icône + nom, champs nom, icône, commande, arguments un
  par ligne, activé dans le corps déplié), bouton « Tester » par serveur (`POST /api/mcp/test`),
  ajout/suppression et enregistrement avec l'assistant ; 32 serveurs au plus. Les outils MCP
  sont exposés au modèle sous `mcp__<serveur>__<outil>` et exécutés côté backend PAUL
  (`POST /api/mcp/call`), pas dans le navigateur ; seule la transport stdio est gérée pour
  l'instant (pas de HTTP/OAuth). Les **serveurs personnalisés** sont réautorisés après
  branchement explicite (outils exposés avec confirmation), tandis que les préréglages intégrés
  limitent leurs outils à la consultation ou au calcul isolé. Détails et sécurité :
  `docs/assistant-ia.md`.
  Dans l'onglet **Assistant**, le bouton **« Brancher tous les MCP »** (`Plug all MCP`,
  `POST /api/mcp/connect`, en-tête `X-Paul-Connect: confirmed`) demande confirmation, démarre
  et branche tous les serveurs activés, puis affiche le nombre de serveurs/outils et les
  erreurs éventuelles.
- **Apparence** (client, stockée dans `localStorage` sous `paul.style`, visible aussi en export
  statique) : profil de couleur **Clair / Sombre**, profil de **coloration syntaxique**
  (Classique, Vif, Monokai, Solarized, Contraste), **police** de l'éditeur (monospace système,
  Fira Code/JetBrains Mono/Cascadia, Menlo/Consolas, sans-serif, serif) et **taille** (9–28 px,
  ligne = 1,6 × taille), bouton « Réinitialiser l'apparence ».
- En export statique, les réglages serveur (home, assistant IA) sont remplacés par un message.

Endpoints : `GET /api/settings` (`home`, `defaultHome`, `standalone`, et `assistant` en
standalone avec `url`, `model`, `apiKeySet`, `enabled`, `reasoningEffort`, `maxTokens`,
`write`, `confirmation`, `mcpServers`), `POST /api/settings` (`home`, `assistantUrl`,
`assistantModel`, `assistantApiKey`, `clearAssistantApiKey`, `assistantEnabled`,
`assistantReasoningEffort`, `assistantMaxTokens`, `assistantWrite`,
`assistantConfirmation`, `mcpServers`), `GET /api/mcp/presets`, `POST /api/mcp/test`,
`POST /api/mcp/call`, `POST /api/mcp/connect`, `POST /api/workspace`,
`POST /api/workspace/run`, `POST /api/assistant/action`, `POST /api/assistant/models`,
`POST /api/assistant/test`, `GET /api/home/browse?path=`,
`GET /api/home/folder?path=`, `GET /api/home/file?path=&name=` ; tout chemin hors du home ou
remontant (`..`, absolu) est refusé. Tests : `verify_settings.py` et
`verify_standalone_settings.py`.

## Assistant IA (version locale avec backend ; absent de l'export statique)

Deux versions déployables de PAUL, distinguées dans l'onglet **Réglages** :

- **locale** (valeur par défaut, `dotnet run --project NISMA_Ide` ou
  `dotnet build NISMA.sln`) : backend complet — assistant IA compilé (`NismaAssistant=true`),
  réglages/home, projets modifiables, transfert NetBioDyn par `postMessage` et par jeton
  (`/api/handoff`). L'endpoint IA reste **optionnel** : il n'est actif que si un service
  compatible OpenAI est configuré (champs de Réglages ou `NISMA_ASSISTANT_*`). Sans
  configuration, `/api/assistant/config` renvoie `{available:false}` et l'onglet reste masqué.
  `-p:NismaAssistant=false` permet encore un service sans aucun endpoint `/api/assistant*`.
- **statique** (`./publish_static.sh dist/static`) : aucun backend, pas d'assistant, pas de
  jeton de transfert, écritures de projets désactivées ; destinée à VirtuLab / La Forge
  Éducation. Seul le retour `postMessage` de la session liée fonctionne (origines listées
  dans `nisma-config.json`).

Variables d'environnement (ou section `Nisma:Assistant:*` dans `appsettings.json`, sans
commiter de secret) ; les champs de l'onglet **Réglages** (fichier utilisateur, cf. plus haut)
priment quand ils sont renseignés :

| Variable | Rôle |
|---|---|
| `NISMA_ASSISTANT_URL` | URL de base compatible OpenAI, ex. `https://api.openai.com/v1` ou `http://127.0.0.1:11434/v1` (Ollama) |
| `NISMA_ASSISTANT_MODEL` | nom du modèle |
| `NISMA_ASSISTANT_API_KEY` | clé envoyée en `Authorization: Bearer` (optionnelle pour un modèle local) |
| `NISMA_ASSISTANT_ENABLED` | `false` pour désactiver explicitement |
| `NISMA_ASSISTANT_REASONING_EFFORT` | `none`, `minimal`, `low`, `medium`, `high`, `xhigh`, `max` (vide = défaut du modèle) |
| `NISMA_ASSISTANT_TIMEOUT_SECONDS` | délai maximal, défaut 60 s |
| `NISMA_ASSISTANT_MAX_TOKENS` | plafond de réponse (réponse + raisonnement), défaut 4096, max 128 000 ; le réglage enregistré dans l'onglet Réglages est prioritaire |

Endpoints (uniquement si compilés et configurés) :

- `GET /api/assistant/config` → `{available, model, reasoningEffort}` (aucune clé, aucune URL
  amont ; état recalculé à chaque appel après un changement dans Réglages) ;
- `GET/POST /api/assistant/models` → liste `{id, reasoning:{supportedEfforts, defaultEffort,
  defaultEnabled, mandatory, supportsMaxTokens, source}}` ; le POST accepte `{url?, apiKey?,
  model?}` pour tester une configuration non encore enregistrée ;
- `POST /api/assistant/test` (même corps optionnel) → `{ok, error?, latencyMs, message,
  modelPresent?, models?}` ; `GET /models` d'abord, repli `POST /chat/completions` minuscule
  si `/models` répond 404/405 ;
- `POST /api/assistant` avec `{messages:[{role:"user"|"assistant",content}], script?, selection?,
  compileError?, project?, projectId?, projectTitle?, projectDescription?,
  projectFiles?:[{name,kind,content?,truncated?,size?}]}` → `{ok:true, reply, model,
  reasoningEffort?}` ou `{ok:false, error}`. Le service ajoute un prompt système NISMA, le
  contexte **sélectionné dans l'espace de travail** (script, sélection ou fichiers cochés,
  filtré par les permissions du projet ; plafonds 200 fichiers / 60 000 par fichier /
  180 000 au total), le script/sélection/dernière erreur selon le contexte, appelle
  `<URL>/chat/completions` avec la clé côté serveur et ne la transmet jamais au navigateur.
  Le profil par défaut est Chercheur en lecture seule ; l'écriture s'active par l'interrupteur
  **Lecture / écriture**.
  Un niveau de réflexion est transmis via `reasoning_effort` (OpenAI et compatibles) ou
  `reasoning.effort` (OpenRouter), sans `temperature` ; OpenAI reçoit `max_completion_tokens`.

Sécurité : POST limité aux origines de même origine ou à `Nisma:AllowedReturnOrigins`
(origines NF autorisées), 20 requêtes par 5 minutes et par IP, corps limité à 600 000
caractères, 40 messages max, script tronqué à 80 000 caractères ; les réponses d'erreur ne
révèlent ni la clé ni le corps amont. L'interface (`onglet Assistant`) n'apparaît que si
`session-config.assistant` vaut `true` et que `/api/assistant/config` répond `available:true`.
La zone de saisie envoie avec **Entrée**, insère une nouvelle ligne avec **Maj+Entrée** ; pendant
une réponse, `/steer message` ajoute une demande au fil (transmise au prochain pas de la boucle).
Le modèle dispose d'outils exécutés par l'interface, **filtrés par la politique du projet**
et par l'interrupteur Lecture / écriture : `suggest_editor`, `compile_script`, `list_files`,
`read_file`, `open_file`, `create_file`, `create_folder`, `edit_file`, `edit_editor`,
`delete_file` (retrait non destructif), `git_status`, `git_commit`, `terminal_run`,
`list_home`, `read_home`, selon une boucle `tools`/`tool_calls`/`tool` plafonnée à 8 tours ;
auxquels s'ajoutent les outils des serveurs MCP branchés (`mcp__<serveur>__<outil>`) exécutés
côté serveur PAUL (serveurs personnalisés compris, avec confirmation). En lecture seule, les
outils mutants ne sont pas transmis. Le modèle dispose aussi de la documentation officielle
en lecture seule : `list_docs`, `search_docs`, `read_doc` (`GET /api/docs`,
`POST /api/docs/search`, `POST /api/docs/read`) couvrent les textes NISMA (`GUIDE.md`,
`LANGAGE.md`, `GLOSSAIRE.md`, `README.md`, `docs/*.md`, `tutoriels/*.md`) et NetBioDyn
Forever (`README.md`, `PROJECT_DOCUMENTATION.md`, `GEOMETRY.md`, `MESURES.md`, `help.html`
converti en texte, etc.) ; lecture paginée (12 000 caractères par défaut, 20 000 maximum,
`nextOffset`). Le dépôt NF est résolu à côté de NISMA ou par `PAUL_NF_ROOT`. Détails :
`docs/assistant-ia.md` et [le guide des espaces de travail](PAUL-ESPACES.md).

Le terminal local offre les modes pédagogique, scientifique et expert. Le shell système
demande une activation spécifique. Le service utilise `/api/workspace/run` pour les
commandes ponctuelles et les opérations Git. L’export statique utilise un dépôt sur
l’appareil de l’utilisateur, sans shell ni MCP. Voir [le choix d’architecture](PAUL-ARCHITECTURE.md).

Lien avec un NetBioDyn personnel : ajouter l'origine exacte du NF personnel (même machine ou
non, ex. `http://localhost:8081` ou `https://mon-nf.example`) dans
`NISMA_ALLOWED_RETURN_ORIGINS` (ou `Nisma:AllowedReturnOrigins`) au démarrage de NISMA, et
déclarer l'URL publique de NISMA dans le `nisma.json` du NF personnel (barre finale
comprise). L'export statique (`publish_static.sh`) n'embarque pas l'assistant.

## Session liée à NetBioDyn

NISMA reste utilisable seul, sans paramètre : c'est le mode autonome (étudiants, URL nue). Quand
NetBioDyn Forever l'ouvre, l'URL porte
`from=netbiodyn&nf_origin=…&nf_url=…&session=<nonce>` et, si le modèle a une source, le fragment
`#source=<base64url(UTF-8)>` ; le fragment est lu puis effacé de l'URL (`history.replaceState`), il
n'est jamais envoyé au serveur. Le paramètre `session` est un nonce par onglet ; NetBioDyn exige
qu'il accompagne le retour. Les origines acceptées sont celles de `GET /api/session-config` :
sans `nf_origin` dans cette liste, l'URL est traitée comme une ouverture ordinaire (aucun bandeau,
aucun bouton d'envoi).

En session liée, un bandeau bleu « Session liée à NetBioDyn Forever » s'affiche et un bouton
**Envoyer et revenir à NetBioDyn Forever** apparaît dans l'en-tête. Il reste désactivé tant que la
source courante n'a pas été compilée (ou après son édition). Côté NetBioDyn, le bouton **NISMA
editor** et le bouton **Back to the NISMA editor** du bandeau verrouillé ne sont accessibles
qu'en modes Avancé et Expert, jamais en Débutant. Si l'ouverture vient de NetBioDyn mais
que son origine n'est pas allowlistée, NISMA affiche à la place un bandeau d'avertissement
explicite (origine refusée et variable à renseigner) au lieu de traiter la page comme une simple
ouverture autonome. Au clic :

- si `window.opener` est joignable, NISMA envoie
  `{type:'nisma:model', version:1, session, nbd2, source, summary, notes}` par `postMessage` à
  l'origine `nf_origin` exacte, donne le focus à NetBioDyn puis ferme l'onglet NISMA pour
  revenir à la page NetBioDyn Forever ;
- sinon (ouvrant fermé ou NISMA ouverte sans ouvrant), elle crée un jeton à usage unique :
  `POST /api/handoff` (`{nbd2, source, summary, notes, session, target_origin}`) puis ouvre
  `nf_url?from=nisma&handoff=<id>&nisma=<origine NISMA>&session=<nonce>` (nouvel onglet, ou même
  onglet si la fenêtre est refusée ; si un nouvel onglet est ouvert, l'onglet NISMA se ferme
  aussi). NetBioDyn lit ensuite le jeton par `GET /api/handoff/<id>`, avec l'en-tête `Origin`
  qui doit être l'origine cible.

En mode autonome (NISMA ouverte sans NetBioDyn), aucun retour n'est possible : compiler, puis
**Enregistrer sous** le `.nbd2` et l'importer dans NetBioDyn Forever. Pour le transfert direct,
rouvrir NISMA par le bouton **NISMA editor** de NetBioDyn.

**Configuration serveur** — les origines NetBioDyn autorisées se déclarent par la variable
d'environnement `NISMA_ALLOWED_RETURN_ORIGINS` (liste séparée par des virgules) ou par la section
`Nisma:AllowedReturnOrigins` d'`appsettings.json` :

```bash
NISMA_ALLOWED_RETURN_ORIGINS="http://localhost:8081,https://netbiodyn.example" \
  dotnet run --project NISMA_Ide --urls http://0.0.0.0:5080
```

Sans origine déclarée, `POST /api/handoff` refuse tout jeton et `GET` ne renvoie pas d'en-tête CORS :
le lien `postMessage` fonctionne quand même, le repli par jeton non. Aucune authentification :
l'autorité est l'origine allowlistée, le nonce d'onglet et le caractère éphémère du jeton (mémoire,
TTL 10 min, usage unique, `Cache-Control: no-store`, `Vary: Origin`, plafond de 200 jetons et de
5 Mo pour le modèle, 1 Mo pour la source). Le mode statique n'a pas ces routes ; il utilise
`postMessage` si l'onglet NetBioDyn est toujours l'ouvrant, et sinon deux replis sans serveur :

- **même origine** (NetBioDyn et PAUL servis par le même hôte:port) : le modèle est déposé dans
  `localStorage` (`nisma.handoff.<session>`) et NetBioDyn est ouvert avec
  `from=nisma&handoff=local&nisma=<origine>&session=<nonce>` ; NetBioDyn lit et supprime la clé ;
- **autre origine** : le modèle part dans le fragment
  `nf_url#nisma-handoff=<base64url(JSON {ok, nbd2, source, session})>` (plafond 700 000
  caractères, soit ~530 Ko de JSON) ; NetBioDyn décode, valide (`ok`, tailles, nonce) puis efface
  le fragment. Le fragment n'est jamais envoyé au serveur.

Si aucune voie n'aboutit (fenêtre refusée ou modèle trop volumineux), PAUL affiche le message
d'utilisation de « Enregistrer sous » puis d'import du `.nbd2` dans NetBioDyn.

**Vérification** — `python3 NISMA_Ide/tests/verify_session.py` (après `dotnet build NISMA.sln`) démarre
le service sur un port libre avec une liste d'origines de test et exerce `/api/session-config`,
`/api/handoff` et `/api/handoff/{id}` : refus d'origine, plafonds de taille, en-têtes CORS,
usage unique, plafond de 200 jetons (228 contrôles). L'aide et les exemples sont inchangés.

## Export statique (option)

En plus du service, NISMA peut être publié comme dossier statique, sans serveur pour la
compilation : c'est le troisième usage de l'étude (`INTEGRATION_NISMA.md` §3bis/§3ter côté NF).

```bash
cd NISMA
./publish_static.sh dist/static "https://netbiodyn.example"      # origines NF autorisées
# ou : NISMA_ALLOWED_RETURN_ORIGINS="https://netbiodyn.example" ./publish_static.sh dist/static
python3 -m http.server 8080 -d dist/static
```

Prérequis : SDK .NET 8 ou plus récent avec le workload `wasm-tools` de **sa** version
(`dotnet workload install wasm-tools`) sur la machine qui construit l'export. `publish_static.sh`
lit la version du SDK (`dotnet --version`) et publie `NISMA_Wasm` dans la TFM correspondante —
`net8.0` sur SDK 8, `net9.0` sur SDK 9, `net10.0` sur SDK 10 — pour utiliser le workload
installé de ce SDK. Sur SDK 9/10, cibler explicitement net8.0 demande le workload séparé
`wasm-tools-net8` et l'option `NISMA_WASM_TFM=net8.0 ./publish_static.sh …`. Le script publie
`NISMA_Wasm` (`[JSExport]` autour de `NISMA_Lang` + `NISMA_Core`, `-c Release -r browser-wasm`),
puis `NISMA_Ide --export-static` assemble le dossier en passant le `_framework` de cette TFM
(`--wasm`) ; sans `--wasm`, l'export cherche la TFM publiée la plus récente qui possède un
`dotnet.js` :

- `index.html`, `app.css`, `app.js`, `nisma-wasm.js` (copie de `wwwroot`) ;
- `_framework/` : runtime .NET + compilateur WASM (≈ 4,6 Mo décompressés, `dotnet.js` compris) ;
- `data/` : `examples.json` (les projets à script), `projects.json` (tous les projets) et
  `projects/<id>/` (leurs fichiers, pour l'onglet Projet), `help.json` (`GUIDE`, `LANGAGE`,
  `GLOSSAIRE` rendus par `Documentation.cs`), `tutorials.json` et `tutorials/<id>.json`,
  `about.json` ;
- `nisma-config.json` : `{mode: "static", allowedReturnOrigins, about}` ; `app.js` le lit au
  démarrage et bascule sur `data/*.json` + le compilateur WASM ; sans lui, il interroge
  `/api/session-config` (service).

En statique, la compilation est faite dans la page par `NISMA_Wasm.Program.Compile(script)`, qui
rend le même JSON que `POST /api/compile` (mêmes `NISMA_Lang`/`NISMA_Core`, une seule source) ;
l'onglet Résumé, les onglets `.nbd2`/Problèmes et « Enregistrer sous » sont inchangés. La session
liée reste identique (source en fragment, nonce, bandeau, bouton d'envoi) mais **`postMessage`
seulement** : `/api/handoff` n'existe pas sans serveur ; sans ouvrant, le bouton d'envoi affiche
« envoi impossible en mode statique : rouvrez NISMA depuis NetBioDyn ».

Mesures du 19 décembre 2026 sur chouette (SDK 8, `net8.0`) : dossier complet 4,9 Mo (dont `_framework` 4,6 Mo),
archive gzip 1,78 Mo ; démarrage du runtime ≈ 0,37 s ; première compilation d'un script ≈ 0,9 s,
erreurs de syntaxe en ≈ 25 ms ; sortie **identique octet pour octet** au CLI sur les
`scripts/*.ni`. Limite connue : pas de cache-busting sur `app.js`/`data/*.json`
— servir avec `Cache-Control: no-cache` comme pour tout site statique.

## Aide et tutoriels

L'onglet **Aide** affiche, dans l'interface, les trois textes de référence du dépôt :
`GUIDE.md` (guide du modélisateur), `LANGAGE.md` (référence du langage) et `GLOSSAIRE.md`
(une entrée par commande, en ordre alphanumérique). Le serveur les lit sur le disque et les
rend en HTML — il n'y a aucune copie dans `wwwroot`, donc l'aide affichée est exactement
celle de l'arbre, et modifier un texte suffit à le voir changer.

Les sections sont **repliables** : chaque titre devient une section fermée, avec son
sommaire à gauche et un bouton « Tout déplier ». Une **recherche** filtre le sommaire sur le
titre *et* sur le texte des sections ; quand il ne reste qu'un résultat, sa section s'ouvre
d'elle-même. La structuration se fait sur le HTML rendu, pas dans le Markdown : les trois
textes restent lisibles tels quels dans un éditeur ou sur GitHub.

Le bouton **Tutoriel**, à côté de la liste des exemples, ouvre une fenêtre à deux colonnes :
les tutoriels à gauche, le texte à droite. Les six tutoriels de `NISMA/tutorials/`
apprennent le langage dans l'ordre — premier modèle, champs, types et tags, processus,
modificateurs, variables et matrices. Chaque modèle complet porte un bouton **Ouvrir dans l'éditeur** : le script
est chargé dans l'éditeur et la fenêtre se ferme, il ne reste qu'à compiler.

Les deux pages viennent des routes `GET /api/help`, `GET /api/tutorials` et
`GET /api/tutorials/{id}`. Le rendu Markdown est fait par `Markdown.cs`, une centaine de
lignes écrites à la main pour le sous-ensemble réellement employé par la documentation
(titres, listes, tableaux, blocs de code, gras, italique, liens) : pas de dépendance
ajoutée.

## Architecture

```
navigateur                     NISMA_Ide (ASP.NET)              NISMA_Lang + NISMA_Core
┌──────────────────┐   POST    ┌──────────────────┐   appel    ┌────────────────────┐
│ éditeur + rendu  │ ────────► │ /api/compile     │ ─────────► │ Parser → Compiler  │
│ (HTML/CSS/JS)    │ ◄──────── │ {ok, nbd2, ...}  │ ◄───────── │ JsonUtils.SaveNbd  │
└──────────────────┘   JSON    └──────────────────┘            └────────────────────┘
```

| Route | Rôle |
|---|---|
| `GET /` | l'interface |
| `GET /api/health` | sonde de vie |
| `GET /api/examples` | les scripts de `NISMA/scripts` |
| `GET /api/session-config` | `{mode:"service", allowedReturnOrigins, about}` pour la session liée |
| `POST /api/handoff` | crée un jeton de transfert (origine cible allowlistée) → `{ok, id}` |
| `GET /api/handoff/{id}` | consomme le jeton une seule fois (CORS allowlist, `no-store`) |
| `POST /api/compile` | `{script}` → `{ok, nbd2, notes, summary}` ou `{ok:false, error:{line,message}}` |

Le compilateur n'est **pas** réimplémenté dans le navigateur : l'API, c'est NISMA Core.
C'est le point qui garantit qu'un script compilé ici et un script compilé en ligne de
commande donnent le même fichier, au bit près — et c'est aussi la raison du choix
d'architecture ci-dessous.

### Pourquoi pas Kotlin/JS tout de suite

Kotlin/JS serait le bon choix pour une intégration finale dans Centyllion, qui est déjà
Kotlin/JS. Mais NISMA Core est en C# : un IDE entièrement navigateur demanderait soit une
seconde implémentation du compilateur en Kotlin, soit une compilation de NISMA Core en
WebAssembly. Les deux sont possibles ; aucune ne se justifie avant que la syntaxe soit
stabilisée, parce que deux compilateurs divergent toujours.

L'interface est donc écrite dans un seul fichier `app.js` sans dépendance, volontairement
séparé en trois blocs — surlignage, état, appels — pour pouvoir être porté dans un module
Kotlin/JS sans réécrire la logique. Le jour où Centyllion embarque le compilateur, seul
`fetch('/api/compile')` change de nature : il devient un appel direct.

## Vers une version graphique

Le point d'articulation est déjà là : un script est analysé en un **`Script`** (cf.
`NISMA_Lang/Syntax.cs`), et c'est cet arbre que le compilateur consomme. Une vue
graphique n'a donc pas à produire du texte : elle produit le même arbre.

Chemin prévu, dans l'ordre :

1. **Exposer l'arbre** : `POST /api/parse` → `Script` en JSON (les enregistrements C#
   se sérialisent tels quels, à condition d'annoter les hiérarchies de `Declaration` et
   `Cond` avec `JsonDerivedType`).
2. **Rendre l'arbre** : blocs et cartes à partir de cet objet, coloration partagée avec
   la vue texte.
3. **Éditer les deux sens** : texte → arbre → vue graphique, puis vue graphique → arbre →
   texte. Le format texte reste la source de vérité, et un fichier écrit à la main
   s'ouvre dans la vue graphique sans conversion.

Tant que l'étape 1 n'est pas faite, la vue graphique serait un éditeur de texte déguisé.

## Limites connues

- Le surlignage est **lexical** : il ne sait pas si un nom est déclaré. Un identifiant
  inconnu n'est pas souligné ; c'est le compilateur qui le signale.
- Une seule erreur est rapportée : le compilateur s'arrête à la première, ce qui est
  cohérent avec sa règle « aucun fichier en cas d'erreur ».
- L'autocomplétion est lexicale et fondée sur les déclarations lues dans le buffer, pas sur
  l'arbre du compilateur : elle ne vérifie pas qu'un mot-clé est autorisé à la position
  exacte ni les types ; la compilation reste la référence. Pas de navigation dans le code.
- Pas de tests d'interface automatisés : l'API est testée par `curl`, l'interface a été
  vérifiée dans un navigateur réel (rendu, compilation, erreur située, onglets).
