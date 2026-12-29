# TODO — NISMA / PAUL (état au 30 décembre 2026)

À lire avec `CONTINUATION.md` (racine du workspace) et `INSTALL.md` (commun NISMA / NetBioDyn
Forever).

## En cours / à finir

### Générateurs autonomes Python / Julia (point 12 de la demande PAUL)
- [ ] Retester `Lenia_solver` après le correctif `_safe_exp` (`scripts/nisma_codegen.py`,
      `scripts/nisma_templates/runtime_py.py.tmpl`).
- [ ] Écrire le générateur **Julia** (`generate_julia` est référencé dans `write_project` mais
      n'existe pas encore) : runtime `.jl`, `Project.toml`, options.
- [ ] Intégrer à PAUL : route de génération et fenêtre/options (Python/Julia ; sortie graphique
      aucune / client HTML / intégrée ; GPU OpenCL-CUDA-WGSL ; solveur déclaré ou natif RK4),
      écriture dans le projet (`generated/python` ou `generated/julia`), rafraîchissement de
      l'explorateur.
- [ ] Tests et documentation des générateurs ; options GPU actuellement acceptées mais repli CPU
      seulement (le signaler).

### Points reportés / perfectionnements
- [ ] Mode export **statique** de PAUL : le bouton « Ouvrir un projet… » ouvre encore le
      sélecteur de dossier du navigateur (`webkitdirectory`) ; il ne permet pas de cliquer un
      fichier `.paul` seul. À uniformiser si utile (sans backend).
- [ ] NF sans File System Access (Firefox/HTTP, téléchargement simple) : « Enregistrer sous »
      télécharge le `.nbd2` sans `.paul` ni captures/exports dans un dossier de projet ; le pont
      `save_bridge.py` crée le `.paul` et les sous-dossiers, mais les captures restent
      téléchargées. Prévoir un repli explicite si nécessaire.
- [ ] NF « Ouvrir un projet » prend le premier `.nbd2` si le `.paul` déclare un modèle sous un
      autre nom que `<Projet>.nbd2` (un seul `.nbd2` par projet en pratique) ; lire le
      descripteur pour choisir le `kind="model"` serait plus robuste.
- [ ] Missions initiales non commencées :
  - [ ] conversion des 39 `.netbiodyn` de `Old_Models/` en `.ni` ;
  - [ ] NetBioDyn Forever ouvrant un projet NISMA (mission 3) ;
  - [ ] générateurs Python/Julia (mission 4, ci-dessus).

## Fait récemment (ne pas refaire)
- [x] Interface PAUL (30-12) : annulation des fenêtres d'ajout, navigation au-delà du home
      (chemins absolus jusqu'à `/`), renommage fichier/projet (`.nbd2` non renommable, `.ni` =
      renommage complet du projet), liste déroulante des types de création, « Enlever du projet »
      non destructif (fichier conservé + `<removed>` dans le `.paul`, dossier dans `.removed/`),
      images Markdown WYSIWYG insérées et sérialisées, même image insérée plusieurs fois.
- [x] Bibliothèque de modèles/projets déplacée dans le dépôt NF
      (`Centyllion/NetBioDyn_Forever/NetBioDyn_Models/`), suivie par git ; chemins PAUL/NF
      adaptés (repli sur l'ancien dossier racine).
- [x] Projets NF/PAUL : `Projects.Create` crée `captures/` et `exports/` ; NF « Ouvrir un
      projet » / « Enregistrer sous » (dossier) créent `.nbd2` + `.paul` + `captures/` +
      `exports/` et adoptent le dossier comme dossier de travail ; `save_bridge.py` crée
      `.paul` + sous-dossiers en repli.
- [x] Interface PAUL : un seul bouton « Ouvrir un projet… » (dossier projet ou `.paul`) ;
      « Ajouter » → choix Fichier (explorateur, case « En tant que lien symbolique » décochée par
      défaut) ou URL ; disparition des boutons « Ajouter un lien » / « Lien symbolique ».
- [x] Miniature en infobulle après 1 seconde de survol ; clic sur fichier = onglet direct
      (édition si éditable et non lié, visualisation sinon) ; suppression des boutons
      « Ouvrir dans un onglet » / « Ouvrir dans l'éditeur ».
- [x] Gestion d'erreur des réponses non JSON dans `mutateProject` (message HTTP explicite au lieu
      de `Failed to execute 'json' on 'Response'`).
- [x] Liens URL et liens symboliques (API, lecture seule, duplication, export statique sans
      chemin cible) ; test `verify_file_ops.py` = 46 contrôles.
- [x] `publish_static.sh` rend l'export lisible (`chmod -R a+rX`) pour rsync.
- [x] `INSTALL.md` commun dupliqué dans les deux dépôts, avec §6.3 co-déploiement statique Forge
      Éducation PAUL/NISMA + NetBioDyn Forever sans backend.
