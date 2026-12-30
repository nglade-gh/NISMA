# Terminal local de PAUL

Le terminal est disponible **uniquement dans la version locale avec backend** (`NismaAssistant=true`,
service sur `localhost`). L'export statique Forge Éducation n'a ni backend, ni terminal, ni
exécution de commandes : le bouton **Terminal** est masqué (`session-config.terminal` vaut
`false` en statique et en build `-p:NismaAssistant=false`). Les routes `/api/terminal/*`
refusent toute requête dont l'adresse distante n'est pas une adresse de boucle locale
(`127.0.0.1` / `::1`) et vérifient l'origine.

## Interface

- Bouton **Terminal** dans la barre supérieure (version locale uniquement).
- Le panneau s'ouvre **en bas de la fenêtre d'édition**, au-dessus du séparateur horizontal
  `.terminal-splitter` : glisser le séparateur pour régler la hauteur (mémorisée dans
  `localStorage`, clé `paul.terminalHeight`).
- Boutons : **Effacer** (vide l'affichage, la session continue), **Masquer** (ferme le panneau
  mais **pas la session** : la WebSocket reste ouverte, xterm conserve son tampon et le shell
  continue), **Arrêter** (ferme la session et tue le processus).
- Le terminal s'ouvre dans la **racine du projet PAUL courant** : l'ouverture d'un projet
  (depuis le home, un exemple ou un descripteur `.paul`) reconnecte le terminal à la session du
  projet et son shell démarre dans le dossier du projet. Le frontend envoie l'identifiant du
  projet (`project`) et son chemin relatif au home (`path`) ; le backend valide le dossier
  (descripteur `.paul` présent, dans le home ou chemin absolu). Sans projet identifié, le
  terminal s'ouvre dans le home PAUL (`settings.home`).

## Style

Dans **Réglages → Styles → Terminal** : couleur de fond, couleur du texte, police (même liste que
l'éditeur) et taille de police. Ces réglages sont stockés avec l'apparence dans `localStorage`
(`paul.style`) et appliqués à xterm en direct.

## Envoi depuis l'éditeur

- **Alt+R** : envoie la **sélection** du textarea éditable actif (script `.ni` ou autre fichier
  éditable ouvert) au programme lancé dans le terminal (R, Python, Julia, shell, futur
  interpréteur NISMA).
- **Alt+Shift+R** : envoie **tout le contenu** du textarea actif, même sans sélection.
- Le texte est envoyé au flux du PTY avec un retour à la ligne et une ligne vide finale, pour
  que les blocs indentés s'exécutent aussi dans un REPL Python. Le terminal ne connaît pas
  l'interpréteur : c'est le programme lancé (par exemple `python3`, `R`, `julia`) qui exécute.
- Si le terminal est masqué, l'envoi le réaffiche, se connecte si nécessaire, puis focalise le
  terminal.

## Backend

- Pont `NISMA_Ide/pty_bridge.py` (Python 3, `pty.fork`) : lance le shell (`$SHELL` ou
  `/bin/bash`) dans un vrai pseudo-terminal, transmet les octets bruts sur stdout et reçoit sur
  stdin des lignes JSON `{type:"input", data:<base64>}` et `{type:"resize", cols, rows}`.
  Linux/macOS uniquement pour l'instant (pas de ConPTY Windows).
- `TerminalManager` conserve une session par projet ; `TerminalSession` attache la WebSocket,
  rejoue un tampon de sortie (200 Ko) à la reconnexion, relaie l'entrée et le redimensionnement.
  La fermeture du socket courant termine la session ; masquer l'interface ne la ferme pas.
- WebSocket : `GET /api/terminal/ws?project=<id>&cols=N&rows=M` (sortie binaire, entrée JSON
  texte). Fermeture : `POST /api/terminal/close` `{project}`.
- Outil assistant `terminal_run` : exécute une commande dans un PTY ponctuel au dossier du
  projet (`python3 <bridge> --cwd ... --command ...`), renvoie `{ok, exitCode, output}` avec
  délai 30 s et sortie tronquée à 20 000 caractères. Une confirmation est toujours demandée
  par l'interface ; `POST /api/terminal/run` est la route correspondante, elle-même limitée au
  loopback et à la même origine.
- Sorties : les séquences ANSI sont nettoyées pour l'outil assistant ; le terminal interactif
  conserve les couleurs et le curseur.

## Tests

- `NISMA_Ide/tests/verify_terminal.py` : session-config terminal, exécution `pwd` dans le
  dossier PAUL, sortie Python, code de sortie, commande vide refusée, WebSocket interactif
  (entrée/sortie PTY, redimensionnement).
- Vérifications navigateur : affichage xterm, prompt, Alt+R (sélection) et Alt+Shift+R
  (fichier entier), masquage/réaffichage sans fermeture de WebSocket, séparateur redimensionné
  et mémorisé, couleurs/police/taille appliquées.

## Limites

- Pas de terminal dans l'export statique ni dans un build sans assistant.
- Pas encore de ConPTY Windows.
- Un terminal est une exécution de code arbitraire : ne jamais exposer le service PAUL local
  au-delà de `localhost`.
