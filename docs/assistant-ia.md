# Assistant IA de PAUL — connexion, modèles et niveaux de réflexion

Ce document décrit le choix d'implémentation de l'assistant IA de PAUL (version locale
seulement ; l'export statique n'embarque pas de backend). Pour configurer l'assistant et les
MCP hors interface (agent externe, déploiement automatisé), voir `docs/config-fichier.md`
(fichier JSON déclaratif appliqué par `--apply-config`, sans démarrer PAUL). Il s'appuie sur les spécifications
publiques des API compatibles OpenAI consultées le 29 décembre 2026 :

- OpenAI, *List models* (`GET /v1/models`) :
  https://developers.openai.com/api/reference/resources/models/methods/list/
  (réponse `{data:[{id, object, created, owned_by}], has_more, ...}`, en-tête
  `Authorization: Bearer …`) ;
- OpenAI, *Reasoning models* :
  https://developers.openai.com/api/docs/guides/reasoning
  (en Chat Completions, le paramètre est `reasoning_effort` au niveau supérieur ; les valeurs
  dépendent du modèle et peuvent inclure `none`, `minimal`, `low`, `medium`, `high`, `xhigh`,
  `max` ; température et `top_p` doivent être retirés pour les modèles de raisonnement) ;
- OpenRouter, *Reasoning Tokens* :
  https://openrouter.ai/docs/guides/best-practices/reasoning-tokens
  (objet `reasoning` avec `effort` ou `max_tokens` ; `GET /api/v1/models` peut exposer par
  modèle `reasoning.supported_efforts`, `default_effort`, `default_enabled`, `mandatory`,
  `supports_max_tokens` ; `supported_efforts: null` signifie que tous les niveaux sont acceptés) ;
- Ollama, *Thinking* : https://docs.ollama.com/capabilities/thinking
  (`/api/show` renvoie `thinking: {values, default}` ; les valeurs peuvent être des chaînes
  nommées ou des booléens) ;
- Ollama, *OpenAI compatibility* :
  https://docs.ollama.com/api/openai-compatibility
  (`reasoning_effort` et `reasoning.effort` acceptés, `max_completion_tokens` prioritaire sur
  `max_tokens`).

## Ce que fait PAUL

### Configuration

Onglet **Réglages > Assistant IA** : point d'API compatible OpenAI, modèle, clé d'API (saisie
masquée, jamais renvoyée par l'API ni journalisée), bouton « Détecter les modèles », bouton
« Tester la connexion », liste **Niveau de réflexion** et bouton « Enregistrer l'assistant ».
Les réglages sont stockés dans `~/.config/paul/settings.json` (permissions 600 sur Unix), et
priment sur `appsettings.json` et les variables `NISMA_ASSISTANT_*`. La clé n'est exposée que
par le booléen `apiKeySet`.

Le niveau de réflexion accepte `` (défaut du modèle), `none`, `minimal`, `low`, `medium`,
`high`, `xhigh`, `max` ; il est enregistré sous `assistantReasoningEffort` (variable
`NISMA_ASSISTANT_REASONING_EFFORT`). La liste est filtrée sur les niveaux annoncés pour le
modèle sélectionné ; les niveaux détectés sont affichés avec le défaut éventuel.

### Espaces de travail, permissions et Git

Les préférences propres au projet sont stockées dans un fichier voisin de `settings.json`
(`.workspaces.json`, permissions 600) et jamais dans le dépôt. Le profil initial est
**Chercheur en lecture seule** : l'assistant consulte et compile en mémoire, mais les
outils d'écriture (`create_file`, `edit_file`, `edit_editor`, `delete_file`,
`create_folder`, `git_commit`) ne sont transmis que si l'interrupteur
**Lecture / écriture** est activé dans l'onglet Assistant ou Réglages → Assistant IA.
Les profils Élève, Enseignant, Chercheur et Expert et leurs surcharges par projet sont
décrits dans `PAUL-ESPACES.md` ; les interdictions et la lecture seule priment sur les
surcharges.

L'onglet **Assistant** propose **Espace de travail** : le Home est explorable par nom,
les projets de référence se cochent en lecture seule et le contexte envoyé est le script
de l'éditeur, la sélection ou une liste de fichiers cochés (`context` vaut `script`,
`selection` ou `files`). Sans fichier coché en mode `files`, seul le message et son
historique partent. **Voir l'envoi** affiche les données de la prochaine requête et le
journal local conserve les 200 dernières opérations par projet sans le contenu des
messages, fichiers ou commandes.

L'onglet **Git** versionne le dépôt local du projet courant via `/api/workspace/run`
(`init`, `status`, `commit`, `branch`, `switch`) sans publication ; l'export statique
utilise un dossier local choisi dans le navigateur (`browser-git.js`, File System Access).
Les commits manuels acceptent un nom et un courriel ; un commit demandé par l'assistant
exige une identité Git configurée dans le dépôt ou le compte.

### Test de connexion

`POST /api/assistant/test` (corps optionnel `{url, apiKey, model}` ; les champs vides
retombent sur les réglages enregistrés) :

1. `GET <url>/models` avec `Authorization: Bearer <clé>` si une clé est configurée ;
2. si cette route renvoie 404/405 et qu'un modèle est fourni, repli sur un mini
   `POST <url>/chat/completions` (`max_tokens: 1`) pour vérifier que Chat Completions répond ;
3. réponse : `{ok, error?, latencyMs, message?, modelPresent?, models:[{id, reasoning}]}`.

Les erreurs HTTP sont traduites (401 clé refusée, 403 accès refusé, 404 route absente, 429
débit/quota) sans jamais répéter la clé.

### Détection des modèles et des niveaux de réflexion

`POST /api/assistant/models` (ou `GET` avec les réglages enregistrés) appelle
`GET <url>/models` et renvoie pour chaque modèle :

- `reasoning.source = "metadata"` : métadonnées explicites du fournisseur ;
  - OpenRouter : `reasoning.supported_efforts` (ou tous les niveaux si `null`),
    `default_effort`, `default_enabled`, `mandatory`, `supports_max_tokens` ; `none` est
    retiré quand `mandatory` vaut `true` ;
  - Ollama : si le service expose `/api/tags`, PAUL interroge `/api/show` pour chaque modèle
    (40 premiers, délai court) et reprend `thinking.values` / `thinking.default` quand ils
    sont présents ;
- `reasoning.source = "provider"` : le fournisseur annonce la réflexion
  (`capabilities.reasoning` ou `supported_parameters` contenant `reasoning`,
  `reasoning_effort`, `include_reasoning`) mais pas la liste des niveaux ;
- `reasoning.source = "heuristic"` : estimation **explicitement signalée dans l'interface**
  pour les familles OpenAI de raisonnement (`o1`, `o3`, `o4`, `gpt-5`, `gpt-6`, `codex`) :
  `low`, `medium`, `high`, `xhigh` ;
- `reasoning.source = "none"` : ni métadonnées ni estimation ; l'interface l'indique et ne
  propose que « Défaut du modèle ».

PAUL n'invente pas de niveau pour un modèle inconnu : les niveaux non annoncés restent
absents de la liste, et l'utilisateur peut toujours laisser le défaut du modèle.

### Interface de saisie et commandes

La zone de saisie suit le comportement des assistants standards : **Entrée** envoie le message
(le bouton « Envoyer » reste disponible), **Maj+Entrée** insère un retour à la ligne. Pendant
qu'une réponse est en cours, `/steer <message>` met de côté une demande supplémentaire :
elle est affichée dans le fil (« ↪ steer : … ») et transmise au modèle au prochain pas de la
boucle (après les appels d'outils en cours), sans attendre la fin de la réponse. Hors requête
en cours, `/steer` est traité comme un message ordinaire.

### Outils de l'éditeur

Le serveur transmet au fournisseur (champ `tools` du Chat Completions) les outils autorisés
par la politique du projet actif ; le client PAUL les exécute dans l'interface, puis renvoie
les résultats au modèle (rôle `tool`, boucle limitée à 8 tours). En lecture seule, seuls les
outils de consultation, `suggest_editor` et `compile_script` (en mémoire) sont exposés. Chaque
outil mutant demande la confirmation prévue par le projet ; l'écriture doit être autorisée
par l'interrupteur **Lecture / écriture**.

- `suggest_editor` : propose une nouvelle version du script pour comparaison, sans le modifier ;
- `compile_script` : compile le script courant ; en lecture seule le résultat reste en
  mémoire, en lecture / écriture le `.nbd2` et le `.ni` lié sont enregistrés ;
- `list_files`, `read_file`, `open_file` : consultent ou ouvrent les fichiers déclarés du
  projet ; `open_file` n'ouvre que des scripts NISMA ;
- `list_home`, `read_home` : consultent le Home par chemin relatif ou un fichier d'un projet
  de référence coché ; les fichiers hors Home, les liens, les fichiers cachés et les noms de
  secrets sont refusés ;
- `create_file`, `create_folder` : créent un fichier ou un sous-dossier dans le projet courant ;
- `edit_file` : modifie un fichier existant (contenu complet ou `old`/`new` ciblé, avec
  `replace_all` optionnel) ; les `.nbd2` et fichiers liés restent non modifiables et un
  fichier `.ni` ouvert avec des modifications non enregistrées doit passer par `edit_editor` ;
  une revue diff permet d'accepter, refuser, créer une variante ou accepter le lot des
  éditions d'une même réponse ;
- `edit_editor` : modifie le tampon courant de l'éditeur (sans l'écrire sur le disque) ;
- `delete_file` : retire un fichier du projet (retrait non destructif : le fichier reste sur
  le disque), soumis à la confirmation et au droit de suppression ;
- `git_status`, `git_commit` : lisent l'état ou créent un commit local des seuls fichiers
  demandés via `/api/workspace/run`, sans pousser sur un serveur ;
- `terminal_run` : passe par `/api/workspace/run` (`op: "command"`) dans le périmètre du
  projet. En mode scientifique/expert projet, seuls `pwd`, `ls`/`dir` et `cat` répondent
  sans conteneur ; les autres commandes exigent Podman/Docker et l'image `paul-science`
  (réseau désactivé, projet monté en lecture seule). En mode Expert avec shell système
  explicitement activé, le shell de la plateforme est utilisé. Détails et limites dans
  `docs/terminal.md` ;
- `list_docs`, `search_docs`, `read_doc` : consultent la documentation officielle (voir
  ci-dessous) ; ils fonctionnent **sans projet ouvert**.

Les outils d'édition ne s'exécutent que dans un projet modifiable (ni export statique ni
dossier local du navigateur) et après autorisation d'écriture ; `compile_script`, les outils
de documentation et les outils du Home fonctionnent aussi sans projet. Chaque appel et son
résultat sont visibles dans le fil de l'assistant. L'interface de revue des modifications, le
journal local et le contexte sélectionné sont décrits dans `PAUL-ESPACES.md`.

### Documentation NISMA et NetBioDyn pour l'assistant

L'assistant dispose d'un catalogue en lecture seule (`NISMA_Ide/Docs.cs`, liste blanche de
fichiers du dépôt — aucun autre chemin n'est lisible) :

- **NISMA** : `GUIDE.md`, `LANGAGE.md`, `GLOSSAIRE.md`, `README.md`,
  `PROJECT_DOCUMENTATION.md`, tous les `docs/*.md` et `tutorials/*.md` (ids `nisma/...`) ;
- **NetBioDyn Forever** : `README.md`, `PROJECT_DOCUMENTATION.md`, `GEOMETRY.md`, `MESURES.md`,
  `TRACE_DONNEES.md`, `AFFICHAGE_GRILLE.md`, `INTEGRATION_NISMA.md`, `OPTIMISATIONS.md`,
  `PORTAGE.md`, `README_Centyllion_Structure.md`, `INSTALL.md`, `diagrams/README.md` et
  `web/webroot/help.html` converti en texte (ids `nf/...`).

Le dépôt NF est cherché dans `../Centyllion/NetBioDyn_Forever` (ou `../NetBioDyn_Forever`) à
côté du dépôt NISMA ; la variable `PAUL_NF_ROOT` permet de désigner un autre chemin. S'il est
absent, seuls les documents NISMA apparaissent dans le catalogue.

Outils et routes (version locale avec assistant) :

- `list_docs` / `GET /api/docs` → `{ok, docs:[{id, title, source, chars}]}` ;
- `search_docs` / `POST /api/docs/search` `{query, source?, limit?}` → extraits avec `id`,
  `title`, `source`, `line`, `snippet` (2 caractères minimum, 1 à 30 résultats, filtre
  `nisma`, `netbiodyn`/`nf` ou `all`) ;
- `read_doc` / `POST /api/docs/read` `{id, offset?, limit?}` → `{ok, id, title, source,
  content, offset, totalChars, nextOffset}` ; lecture paginée (défaut 12 000 caractères, bornes
  500–20 000), `nextOffset` indique la suite à demander.

Le prompt système annonce ces outils et demande de consulter la documentation avant de répondre
sur la syntaxe NISMA ou le fonctionnement de NetBioDyn. Les routes sont refusées hors origine
autorisée et soumises à la limitation de débit de l'assistant. Test : `tests/verify_docs.py`.

### Envoi d'un message

`POST /api/assistant` accepte `messages`, `script`, `selection`, `compileError`, `project`
(chemin relatif au Home), ainsi que les métadonnées `projectId`, `projectTitle`,
`projectDescription` et `projectFiles` (`[{name, kind, content?, truncated?, size?}]`).
Le contexte envoyé dépend de l'espace de travail du projet : script de l'éditeur
(`context: "script"`), sélection (`selection`) ou fichiers cochés (`files`). Les projets de
référence ne sont lisibles que s'ils sont cochés ; le serveur filtre `projectFiles` selon
`policy.Documents` et les références autorisées. Les plafonds restent 200 fichiers,
60 000 caractères par fichier et 180 000 caractères au total ; au-delà, le contenu est marqué
tronqué ou non joint. Le script éditeur courant, la sélection et la dernière erreur de
compilation ne sont joints que dans les contextes qui les autorisent. Voir
`PAUL-ESPACES.md` et `NISMA_Ide/PAUL-ARCHITECTURE.md` pour le protocole cadre.

Quand un niveau de réflexion est sélectionné :

- OpenAI : `reasoning_effort` au niveau supérieur, `max_completion_tokens`, sans `temperature` ;
- OpenRouter : `reasoning: {effort: "..."}`, sans `temperature` ;
- autres services compatibles : `reasoning_effort`, `max_tokens`, sans `temperature`.

Sans niveau de réflexion, le comportement précédent est conservé (`temperature: 0.2`,
`max_tokens`). Le plafond de réponse vaut par défaut **4096** tokens (réponse et raisonnement
confondus) : avec l'ancien défaut de 1200, un modèle de raisonnement pouvait consommer tout le
budget en réflexion et renvoyer un contenu vide (`finish_reason: "length"`).

Le plafond se règle dans **Réglages → Assistant IA → Plafond de tokens** (champ numérique) :
- valeur enregistrée dans les réglages utilisateur (prioritaire) ;
- sinon `NISMA_ASSISTANT_MAX_TOKENS` ou `Nisma:Assistant:MaxTokens` (64 à 128 000 ; défaut 4096) ;
- champ vidé → retour au défaut ou à la variable d'environnement ;
- une valeur de 0 avec l'API réinitialise aussi le réglage.
Le plafond est transmis au fournisseur dans `max_tokens` (ou `max_completion_tokens` chez OpenAI) ;
il reste soumis à la limite propre du modèle (fenêtre de contexte et sortie maximale).

En cas de réponse vide, PAUL réessaie une fois avec un plafond plus élevé (8192 ou 16 000, tant
que le plafond courant est inférieur à 16 000) en conservant les outils, puis sans les outils si
le service refuse ou ignore encore la requête ; l'erreur finale précise `finish_reason=length` ou
« le modèle n'a renvoyé que du raisonnement » au lieu de « réponse IA vide ou invalide ».

Limites : corps 600 000 caractères, 40 messages, 20 000 caractères par
message, 80 000 pour le script, 10 000 pour la sélection, 4 000 pour l'erreur, 100 000 pour
la réponse ; 20 requêtes par 5 minutes et par IP ; origines autorisées comme les autres
routes d'écriture.

### Serveurs MCP (stdio)

PAUL peut se connecter à des serveurs **Model Context Protocol** en transport **stdio** (JSON-RPC
2.0 délimité par lignes sur stdin/stdout). C'est un client MCP minimal : `initialize`
(`protocolVersion` annoncée `2025-11-25`), `notifications/initialized`, `tools/list` (pagination
par `nextCursor`, 10 pages au plus) et `tools/call`. Les ressources, prompts, échantillonnage et
le transport Streamable HTTP/OAuth ne sont pas encore gérés.

Configuration dans **Réglages → Assistant IA → Serveurs MCP (stdio)** (32 serveurs au plus) :

- **Nom** : 1 à 32 caractères, lettres/chiffres/`-`/`_`/`.` sans `__`, unique (sert au préfixe
  des outils) ;
- **Icône** : emoji ou symbole court (8 caractères au plus, `🔌` par défaut), affiché dans
  l'en-tête replié de l'élément ;
- présentation en **liste repliable** : chaque serveur est un élément accordéon (en-tête icône +
  nom, clic pour ouvrir/fermer ; un nouveau serveur s'ouvre déplié, les serveurs enregistrés
  sont repliés par défaut) ;
- un bouton bleu **Aide** en haut du panneau Réglages → Assistant IA ouvre une aide détaillée
  (dialogue) : installation de `uv`, exemples arXiv/PubMed/fetch/DuckDuckGo/Semantic Scholar/
  Brave, dépannage et sécurité ;
- une liste déroulante **Serveur MCP prêt à l'emploi** (`GET /api/mcp/presets`) propose
  « Personnalisé » (saisie manuelle), les modèles historiques `fetch`, `arxiv`, `pubmed`,
  `ddg`, `semantic-scholar`, `brave-search`, et les connecteurs scientifiques intégrés
  (`crossref`, `hal`, `github`, `gitlab`, `europe-pmc`, `openalex`, `zotero`, `uniprot`,
  `swissprot`, `chebi`, `biomodels`, `reactome`, `python`, `r`, `julia`, `cpp`, `dotnet`,
  `google-drive`, `icloud`) : le clic sur « Ajouter ce serveur MCP » crée un élément prérempli
  (nom, icône, commande résolue sur la machine, arguments) à tester puis enregistrer ; tout
  serveur **personnalisé enregistré** rejoint aussi cette liste (`saved:<nom>`, icône et
  configuration conservées) ;
- dans l'onglet **Assistant**, le bouton **« Brancher tous les MCP »** (`Plug all MCP`,
  `POST /api/mcp/connect`, en-tête `X-Paul-Connect: confirmed`) demande confirmation, démarre
  et branche tous les serveurs MCP activés, puis affiche le nombre de serveurs/outils
  disponibles et les éventuelles erreurs (les serveurs désactivés sont ignorés et comptés).
  Les **serveurs personnalisés** sont branchés comme les préréglages et leurs outils sont
  présentés au modèle ; les préréglages intégrés limitent leurs outils à la consultation ou
  au calcul isolé (`McpManager.Approved`). Chaque appel MCP reste soumis à la confirmation
  et aux permissions du projet ;
- **Commande** et **arguments** (un argument par ligne, sans passer par un shell ; 64 arguments
  au plus) ;
- **Activé** : un serveur désactivé n'est ni lancé ni exposé.

Chaque outil MCP est présenté au modèle sous le nom `mcp__<serveur>__<outil>` (64 caractères au
plus), avec sa description et son `inputSchema` recopié en JSON Schema. Lorsque le modèle appelle
un tel outil, le **navigateur relaie l'appel au backend PAUL** (`POST /api/mcp/call`) : les
serveurs MCP tournent sur la machine de PAUL, pas dans le navigateur. Le résultat (`content` :
texte, ressources ou marqueurs d'images/audio) revient au modèle comme résultat d'outil
(`isError` conservé) ; il est tronqué à 20 000 caractères.

Endpoints et délais :

- `POST /api/mcp/test` (corps = `{name, command, arguments, enabled}`) → démarre le serveur,
  renvoie `{ok, protocolVersion, serverName, tools:[{name, description}]}` et l'arrête ;
- `POST /api/mcp/call` (corps = `{name: "mcp__serveur__outil", arguments: "{\"...\": ...}", project?, confirmed?}`)
  → `{ok, content, isError}` ; l'outil doit être branché (`Connected`), autorisé pour le projet
  et confirmé quand la politique du projet l'exige ;
- démarrage/`initialize` 60 s (premier lancement `npx`/`uvx` compris), `tools/list` 20 s,
  `tools/call` 60 s ; les erreurs d'un serveur
  sont journalisées sans empêcher l'utilisation des autres outils ; l'arrêt de PAUL tue les
  processus MCP enfants.

Sécurité : un serveur MCP stdio est un **programme local arbitraire** exécuté avec les droits de
l'utilisateur. Ne déclarer que des commandes de confiance ; aucun serveur n'est activé par
défaut ; les arguments sont transmis directement (pas d'interprétation shell). Le processus
enfant ne reçoit pas tout l'environnement de PAUL : seuls les variables de base et les
variables utiles au fournisseur choisi (`PAUL_ZOTERO_*`, `PAUL_OPENALEX_KEY`, `NCBI_*`,
`SEMANTIC_SCHOLAR_API_KEY`, `PAUL_GOOGLE_DRIVE_DIR`, `PAUL_ICLOUD_DIR`, `PAUL_SCIENCE_IMAGE`)
lui sont transmises. Les serveurs personnalisés restent autorisés après branchement explicite
mais leurs outils, comme ceux des préréglages, passent par les permissions et confirmations
du projet. Les sorties des serveurs MCP sont des données non fiables pour le modèle (comme
tout contenu web). Les scripts livrés (`assistant_mcp.py`, `science.py`,
`pty_bridge.py`, `codex-reply.schema.json`) sont résolus depuis le répertoire du service et
non depuis le répertoire courant, pour fonctionner quel que soit le lanceur.

Tests : `NISMA_Ide/tests/verify_mcp.py` avec `tests/fake_mcp_server.py` (déclaration, validation
des noms, test, `tools/list`, `tools/call`, `isError`, `inputSchema` exposé au modèle, serveurs
personnalisés réautorisés avec confirmation, chemin de `assistant_mcp.py` résolu depuis la
racine NISMA, serveur désactivé, outil inconnu).

## Tests

- `NISMA_Ide/tests/verify_mcp.py` : client MCP stdio avec un faux serveur
  (`tests/fake_mcp_server.py`) — réglages, test, appels, exposition des outils au modèle,
  serveurs personnalisés et désactivation. Le test est lancé depuis la racine NISMA pour
  vérifier la résolution des scripts livrés.
- `NISMA_Ide/tests/verify_assistant.py` : faux service OpenAI-compatible (modèles avec
  métadonnées, estimation par nom, clé refusée, `/models` en 404 puis repli Chat Completions),
  enregistrement du niveau de réflexion (valide/invalide), détection, test de connexion,
  politique lecture seule par défaut / lecture-écriture, contexte sélectionné et vérification
  du payload amont (`reasoning_effort`, absence de `temperature`, contexte projet).
- `verify_standalone_settings.py` couvre toujours les réglages, la clé et les permissions.
