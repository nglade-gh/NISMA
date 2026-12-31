# Comment rapprocher PAUL, NISMA et NetBioDyn ?

## Recommandation

Je choisirais **A pour le parcours de modélisation**, avec **B en complément facultatif pour les usages de recherche**. Dans une classe, ouvrir un modèle, le modifier, le compiler et revenir à la simulation doit fonctionner dans la même fenêtre. Un laboratoire qui a besoin d’outils externes peut ajouter un service local. Les deux usages peuvent partager le compilateur, les formats des fichiers et les tests.

Ce document est une proposition d'architecture pour la suite ; l'état livré de la branche (espaces de travail, permissions, Git et connecteurs MCP) est décrit dans `PAUL-ESPACES.md`. Il ne crée ni plugin NetBioDyn ni MCP de pilotage du simulateur.

## Les deux options

| Question | A · PAUL et NISMA intégrés à NetBioDyn | B · Applications séparées et serveurs MCP |
| --- | --- | --- |
| Que voit l’utilisateur ? | Un atelier accessible depuis le modèle courant, avec un retour direct au simulateur. | Deux applications reliées par une session. Un service supplémentaire gère les outils externes. |
| Que peut héberger La Forge ? | L’éditeur, le compilateur WebAssembly, les exemples et le Git du navigateur. | Les interfaces web. Les programmes locaux, les secrets et les calculs isolés demandent une machine d’exécution. |
| Quelle maintenance ? | Une interface d’intégration stable à définir. Les versions peuvent être testées ensemble. | Des versions indépendantes. Il faut gérer la découverte, les origines, les erreurs réseau et la compatibilité des échanges. |
| Quels risques ? | Un plugin chargé dans la page partage les droits de son hôte. Un blocage du compilateur peut figer l’interface. | Chaque programme externe ajoute des droits, des dépendances et un risque de divulgation. MCP ne confine pas le processus. |
| Travail scientifique | Bon pour rejouer localement une version précise d’un modèle et comparer les résultats. | Adapté aux bibliothèques institutionnelles, aux calculs longs et aux environnements spécialisés. |

## Un même scénario pour les départager

Pour fusionner deux modèles, créer un troisième projet actif et cocher les deux sources en lecture seule. Choisir les scripts utiles, comparer les propositions, compiler et enregistrer un commit dans le troisième projet. Les sources doivent rester inchangées. Le journal indique les opérations effectuées.

Avec A, NetBioDyn fournit à l’atelier le modèle courant et un identifiant de révision. L’atelier renvoie le modèle compilé accompagné des diagnostics. Si la révision a changé entre-temps, l’utilisateur compare les versions avant de remplacer son travail. Un processus de calcul du navigateur (Web Worker) évite de bloquer le dessin. Conserver un mode autonome de PAUL permet de travailler sans ouvrir le simulateur.

Avec B, la session existante transporte le modèle. Le service local peut joindre une IA universitaire, interroger une bibliothèque ou exécuter un calcul isolé. Si le service tombe, l’édition et la compilation locale doivent rester disponibles. Aucun identifiant confidentiel ne doit entrer dans un paquet statique ou dans le dépôt du modèle.

## Décisions à prendre avant une migration

1. Définir les échanges minimaux entre éditeur et simulateur, avec identifiant de projet, révision, source, diagnostics et résultat compilé. Tester le même jeu de fichiers en .NET et en WebAssembly.
2. Distinguer les droits de consultation, de modification et d’exécution. Garder les préférences personnelles hors du projet partagé. Une branche Git transporte les modèles, jamais les autorisations du collègue.
3. Vérifier la réouverture d’une ancienne version, une fusion de deux références, une perte de réseau et un conflit d’édition avant d’abandonner le fonctionnement autonome.
4. Si l’objectif devient **zéro processus local supplémentaire**, conserver le cœur de A et accepter que le shell, les MCP stdio et l’authentification confidentielle côté serveur sortent du périmètre de la page statique. Un service institutionnel existant peut prendre en charge certains outils, sous réserve d’une authentification adaptée au navigateur.

## Git dans un site statique

Le dépôt réside sur l’appareil qui ouvre le site. L’onglet Git demande l’accès à une copie locale du projet, indépendante des exemples publiés. Le navigateur doit autoriser la lecture et l’écriture du dossier, y compris de son sous-dossier `.git`. L’accès dépend de [showDirectoryPicker et de la compatibilité du navigateur](https://developer.mozilla.org/en-US/docs/Web/API/Window/showDirectoryPicker). La version statique utilise [isomorphic-git avec un adaptateur de fichiers](https://isomorphic-git.org/docs/en/plugin_fs).

Un commit ne modifie ni le site publié ni le dépôt GitLab de La Forge. Le partage entre collègues est une opération distincte. Un historique conservé dans le même dossier ne remplace pas une sauvegarde indépendante. Éviter les écritures concurrentes d’un client Git et du navigateur sur la même copie.
