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
- [ ] Ajout de fichiers depuis un chemin hors du home dans « Ajouter > Un fichier » : la fenêtre
      d'exploration est ancrée sur le home PAUL ; un chemin absolu / une navigation hors home
      n'est pas proposé dans l'interface (les API `attach`/`symlink` l'acceptent).
- [ ] Missions initiales non commencées :
  - [ ] conversion des 39 `.netbiodyn` de `Old_Models/` en `.ni` ;
  - [ ] NetBioDyn Forever ouvrant un projet NISMA (mission 3) ;
  - [ ] générateurs Python/Julia (mission 4, ci-dessus).

## Fait récemment (ne pas refaire)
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
