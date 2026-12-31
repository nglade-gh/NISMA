# Travailler dans PAUL

## Démarrage

Les sources s’utilisent depuis le dossier NISMA avec le SDK .NET 8. Sous Linux, Windows ou macOS, lancer `dotnet run --project NISMA_Ide --no-launch-profile --urls http://localhost:5080` puis ouvrir [PAUL](http://localhost:5080/). Le lanceur du déploiement local reste utilisable. La commande directe n’exige aucun fournisseur IA. Git en ligne de commande est nécessaire pour le versionnement avec le serveur local.

Dans Réglages → Home, choisir un dossier dédié aux projets. Dans Réglages → Assistant IA, renseigner l’adresse de base du service et le nom du modèle. Un établissement peut fournir un service compatible avec `/chat/completions`. La découverte via `/models` reste facultative. Les outils dépendent de la prise en charge des appels de fonctions par le modèle. Un adaptateur CLI facultatif peut être paramétré avec `PAUL_CODEX_BIN`, `PAUL_CODEX_ENDPOINT` et `PAUL_CODEX_MODEL`. Aucun compte particulier n’est nécessaire pour l’éditeur.

## Exemple de fusion

1. Ouvrir le projet de destination depuis le Home. Dans Assistant → Espace de travail, cocher deux références. Les autres projets restent repérables par leur nom. L’assistant peut demander un fichier précis du projet actif ou d’une référence cochée.
2. Choisir le script de l’éditeur, le texte sélectionné ou les fichiers cochés. Sans fichier coché, ce dernier choix joint uniquement le message et son historique. **Voir l’envoi** présente les données de départ. Le modèle reçoit aussi les instructions de PAUL, les noms des références et les outils autorisés. Les réponses d’outils peuvent compléter la conversation. La lecture d’un document via le Home se limite à 16 000 caractères, avec indication de troncature.
3. Pour appliquer des modifications, activer Lecture / écriture. Les lignes vertes sont ajoutées, les rouges retirées. On peut refuser, accepter, créer une variante, ou accepter le lot des éditions déjà présentées, sauf en confirmation systématique. L’annulation couvre la dernière édition si le texte n’a pas changé depuis. La compilation peut enregistrer le modèle en écriture. La lecture seule conserve la compilation en mémoire.
4. Dans Git, initialiser le dépôt si nécessaire. Enregistrer les fichiers sur disque, cocher les modifications et donner un message. La première validation crée la branche initiale. Un champ d’identité est disponible pour un commit manuel. Pour un commit commandé par l’assistant, configurer au préalable l’identité Git du dépôt ou du compte. L’assistant ne pousse rien sur un serveur.
5. Pour changer de branche, enregistrer les éditeurs et valider les fichiers. Utiliser un dépôt de projet simple et de confiance. Les dépôts liés, les index déjà préparés et certaines configurations externes sont refusés par le service local. Ne pas initialiser de dépôt imbriqué dans un autre dépôt partagé sans en convenir avec les collègues.

## Permissions

Le profil initial est Chercheur, en lecture seule, avec validation des actions critiques et commandes limitées au projet. Les profils Élève, Enseignant, Chercheur et Expert sont modifiables dans Réglages → Permissions. Les colonnes de profil changent les valeurs communes de cette installation. La colonne Projet et les cases MCP sont propres au projet. Les préférences sont stockées à côté du fichier de réglages du compte. Le journal local du navigateur conserve les 200 dernières opérations par projet, sans enregistrer le contenu des messages, fichiers ou commandes.

Le mode sans confirmation supprime les validations des appels d’outils autorisés. Les interdictions, le périmètre des dossiers, le branchement explicite des MCP et l’activation du shell système restent distincts. Ces profils sont des préférences locales, pas un contrôle d’identité d’établissement. Le gestionnaire de projets et le terminal manuel restent sous le contrôle de l’utilisateur.

Le terminal pédagogique désactive les commandes. En mode scientifique, `pwd`, `ls` et `cat fichier` fonctionnent sans dépendance supplémentaire. Les autres commandes exigent une image locale. Le projet est monté en lecture seule. Le mode Expert conserve cette limite jusqu’à l’activation explicite du système, qui donne au shell les droits du compte courant. Les commandes ponctuelles utilisent le shell de la plateforme. La session interactive historique requiert Python et un PTY Unix. Sous Windows, utiliser les commandes ponctuelles.

## Connecteurs et calculs

Dans Réglages → Assistant IA, ajouter les préréglages utiles, enregistrer puis confirmer **Brancher tous les MCP**. Ne tester que des programmes connus. Un test démarre réellement le programme. Les serveurs personnalisés enregistrés restent utilisables et rejoignent les préréglages (`saved:<nom>`) : leurs outils sont présentés au modèle avec les autres, sous réserve des permissions et confirmations du projet. Les préréglages intégrés limitent leurs outils à la consultation ou au calcul isolé. Les MCP de recherche utilisent le réseau et reçoivent les termes de la requête. Les programmes tiers ne sont pas tous isolés du système et leurs dépendances ne sont pas toutes figées. Contrôler les versions sur les postes administrés.

- Python 3.10 ou plus récent est conseillé pour les connecteurs intégrés. Utiliser `PAUL_PYTHON` pour indiquer un exécutable. Les préréglages externes indiquent leurs besoins en uvx ou npx.
- Bibliographie et données scientifiques disponibles dans le catalogue — PubMed, Europe PMC, arXiv, Semantic Scholar, Crossref, HAL, OpenAlex, Zotero, UniProt, Swiss-Prot, ChEBI, BioModels et Reactome. Configurer au besoin `PAUL_OPENALEX_KEY`, `PAUL_ZOTERO_USER` et `PAUL_ZOTERO_KEY`. ResearchGate reste une [recherche manuelle](https://www.researchgate.net/search/publication) compte tenu de ses [conditions d’utilisation](https://www.researchgate.net/terms-of-service).
- GitHub et GitLab recherchent des dépôts publics. Les autres outils web sont Fetch, DuckDuckGo et Brave Search.
- Google Drive et iCloud Drive lisent les fichiers texte disponibles localement dans un dossier synchronisé nommé `PAUL`. Définir `PAUL_GOOGLE_DRIVE_DIR` ou `PAUL_ICLOUD_DIR` avec le chemin absolu de ce sous-dossier. Ces connecteurs ne montent aucun compte cloud.
- Pour Python, R, Julia, C++ et .NET, construire une fois l’image depuis NISMA_Ide avec `docker build -t paul-science:local -f Dockerfile.science .` ou la commande Podman équivalente. Le moteur doit accepter les conteneurs Linux. L’image peut être remplacée avec `PAUL_SCIENCE_IMAGE`. Les calculs MCP ne montent aucun dossier hôte. Les limites prévues sont de 25 secondes, 768 Mio, un processeur et 64 processus, avec réseau désactivé. Voir la [documentation des options d’exécution](https://docs.docker.com/engine/containers/run/). Aucun repli automatique sur le shell hôte.

## La Forge

Servir l’export sous HTTPS. Pour le reconstruire, utiliser le script publish_static.sh de NISMA avec le SDK et le workload WebAssembly requis. Voir [le choix d’architecture](PAUL-ARCHITECTURE.md). L’onglet Git du site travaille dans le dossier local sélectionné. Enregistrer les fichiers de l’éditeur dans ce dossier pour qu’ils soient versionnés. L’export seul n’exécute ni assistant, ni terminal, ni MCP locaux.
