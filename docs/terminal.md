# Terminal local de PAUL

Le terminal est disponible **uniquement dans la version locale avec backend** (`NismaAssistant=true`,
service sur `localhost`). L'export statique Forge Éducation n'a ni backend, ni terminal, ni
exécution de commandes : le bouton **Terminal** est masqué (`session-config.terminal` vaut
`false` en statique et en build `-p:NismaAssistant=false`). Les routes locales refusent toute
requête dont l'adresse distante n'est pas une adresse de boucle locale (`127.0.0.1` / `::1`)
et vérifient l'origine.

## Modes et permissions

Le mode du terminal est réglé **pour le projet courant** dans l'onglet **Assistant** ou
**Réglages → Assistant IA** (liste Terminal ; il est stocké avec les préférences d'espace de
travail du projet, hors dépôt) :

- **Pédagogique** : les commandes sont désactivées.
- **Scientifique** (défaut) : `pwd`, `ls`/`dir` et `cat fichier` répondent sans dépendance.
  Les autres commandes sont exécutées dans un conteneur temporaire `paul-science:local`
  (Podman ou Docker) : réseau désactivé, système de fichiers en lecture seule, projet monté
  en lecture seule dans `/project`, limites mémoire/processus/CPU, utilisateur non privilégié.
  Aucun repli automatique sur le shell hôte n'est fait si le moteur ou l'image manque.
- **Expert** : même périmètre projet que le mode scientifique. La **session interactive**
  (PTY/xterm) et le **shell système** ne sont disponibles qu'après activation explicite de
  l'interrupteur « Commandes système » ; cette activation est refusée hors profil Expert et
  redemandée par projet. Le shell système donne alors les droits du compte courant.

Les profils par défaut (Élève, Enseignant, Chercheur, Expert) et les surcharges par projet
sont décrits dans `PAUL-ESPACES.md`. En profil Chercheur, le terminal scientifique reste
utilisable pour les commandes du projet ; le shell système reste réservé à l'activation
explicite du mode Expert. Les commandes de l'assistant suivent les mêmes permissions et
demandent confirmation selon le niveau de confirmation du projet.

## Interface

- Bouton **Terminal** dans la barre supérieure (version locale uniquement).
- Le panneau s'ouvre **en bas de la fenêtre d'édition**, au-dessus du séparateur horizontal
  `.terminal-splitter` : glisser le séparateur pour régler la hauteur (mémorisée dans
  `localStorage`, clé `paul.terminalHeight`).
- Le panneau affiche le sélecteur de **mode**, un champ de commande du projet (`pwd`, `ls`,
  `cat`, commandes conteneurisées en scientifique) et, si le shell système est activé, le
  bouton **Session interactive** (xterm/PTY). **Effacer** vide l'affichage ; **Masquer**
  ferme le panneau sans fermer une session PTY ; **Arrêter** ferme la session.
- Le terminal s'ouvre dans la **racine du projet PAUL courant** : l'ouverture d'un projet
  (depuis le home, un exemple ou un descripteur `.paul`) reconnecte la session au dossier du
  projet. Le frontend envoie le chemin relatif au home (`project`/`path`) et le backend
  valide le dossier (descripteur `.paul` présent, dans le home ou chemin absolu). Sans
  projet identifié, le mode commande s'ouvre dans le home PAUL (`settings.home`).

## Envoi depuis l'éditeur

- **Alt+R** : envoie la **sélection** du textarea éditable actif au terminal. Si le mode
  interactif n'est pas actif, le texte est placé dans le champ de commande du projet.
- **Alt+Shift+R** : envoie tout le contenu du textarea actif.
- En session interactive, le texte part dans le flux PTY avec un retour à la ligne et une
  ligne vide finale (REPL Python/R/Julia) ; le terminal ne connaît pas l'interpréteur.
- Depuis l'accordéon historique, seul le mode interactif système utilise le PTY.

## Backend et routes

- **Commandes du projet et outil assistant `terminal_run`** : `POST /api/workspace/run`
  (`{project, op:"command", value, confirmed}`). En mode scientifique/expert projet, la
  commande est déléguée à `ProjectOperations.TerminalOperation` (cas `pwd`/`ls`/`cat`, sinon
  conteneur `paul-science:local` ; délai 25 s interne, sortie limitée). En shell système
  activé, la commande est exécutée par le shell de la plateforme dans le dossier du projet.
  La route est limitée au loopback, à la même origine, et vérifie les permissions et la
  confirmation du projet.
- **Session interactive historique** : `GET /api/terminal/ws?project=<id>&path=<rel>&cols=N&rows=M`
  (WebSocket, sortie binaire, entrée JSON) et `POST /api/terminal/run` ne sont autorisés que
  si `WorkspaceStore.CanUseShell` est vrai (profil Expert + shell système activé + droits
  `system` et `terminal` non nuls). `pty_bridge.py` (Python 3, `pty.fork`, Linux/macOS) lance
  `$SHELL` ou `/bin/bash` dans un pseudo-terminal ; `TerminalManager` conserve une session
  par projet et rejoue un tampon de sortie à la reconnexion.
- **Mode conteneur** : `ProjectOperations.TerminalOperation` utilise l'image
  `PAUL_SCIENCE_IMAGE` (défaut `paul-science:local`) et transmet `--network=none`,
  `--read-only`, `--cap-drop=ALL`, `--security-opt=no-new-privileges`, `--user 65534:65534`,
  `--memory=768m`, `--cpus=1`, `--pids-limit=64` et un montage du projet en lecture seule.
  Les variables d'environnement sensibles de PAUL ne sont pas transmises au processus enfant.
- Sorties : les séquences ANSI sont nettoyées pour l'outil assistant ; le terminal
  interactif conserve les couleurs et le curseur.

## Tests

- `NISMA_Ide/tests/verify_terminal.py` : session-config terminal, refus du shell par défaut,
  activation explicite Expert+shell système, exécution `pwd` dans le dossier PAUL, sortie
  Python, code de sortie, commande vide refusée, WebSocket interactif (entrée/sortie PTY,
  redimensionnement). Les contrôles historiques sur `/api/terminal/run` s'appliquent après
  activation explicite du shell système.
- Vérifications navigateur : affichage du panneau, sélecteur de mode, commande projet,
  bascule session interactive système, Alt+R/Alt+Shift+R, séparateur mémorisé et styles.

## Limites

- Pas de terminal dans l'export statique ni dans un build sans assistant.
- Le mode scientifique exige Podman ou Docker et l'image `paul-science` pour autre chose que
  `pwd`, `ls` et `cat`.
- Le shell système est une exécution de code arbitraire avec les droits du compte : ne
  jamais exposer le service PAUL local au-delà de `localhost`, et réserver ce mode aux
  projets de confiance.
- Pas encore de ConPTY Windows pour la session interactive.
