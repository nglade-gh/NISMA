# Projets de recherche PAUL

**PAUL** — *Prototyping Agents and Universes Lab* — est l'**éditeur** et la couche qui organise
et ingère un projet de recherche entier : son descripteur `<Projet>.paul` (XML) et toutes ses ressources
(script, modèle compilé, documentation, données, bibliographie). **NISMA** — *NetBioDyn
Instructions for Simulation and Model Authoring* — est le **langage** dans lequel on écrit le
modèle (`<Projet>.ni` → `.nbd2`) ; NetBioDyn Forever l'exécute : **PAUL est au-dessus des deux**.

```
PAUL (éditeur ; projet de recherche : descripteur .paul + ressources)
  └─ NISMA (langage .ni, compilateur)
       └─ NetBioDyn Forever / Endless Bloom (moteur .nbd2)
```

Un projet de recherche réunit, dans un dossier de `NetBioDyn_Models/Projects/`, le code NISMA
(`.ni`), le modèle compilé (`.nbd2`) et les ressources qui s'y rattachent (documentation, images,
PDF, bibliographie…). L'atelier NISMA lit ces projets : la liste déroulante « exemples » propose les
projets qui portent un script, et l'onglet **Projet** (panneau de droite) affiche leurs fichiers.

## 1. Arborescence

```
Centyllion/NetBioDyn_Forever/NetBioDyn_Models/   # versionné dans le dépôt NetBioDyn Forever
  Projects/
    <Projet>/
      <Projet>.paul       description du projet (obligatoire, XML)
      <Projet>.ni         script NISMA (optionnel : un projet peut n'être qu'un modèle)
      <Projet>.nbd2       modèle compilé (ou <Projet>.netbiodyn historique)
      README.md           documentation libre (optionnel)
      figure.png          ressource (optionnel)
      article.pdf         ressource (optionnel)
      references.bib      ressource (optionnel)
      captures/           captures du projet (NetBioDyn Forever)
      exports/            exports CSV du projet (NetBioDyn Forever)
  Old_Models/
    <AncienProjet>/       modèles NetBioDyn non portables vers NISMA (archivés)
  captures/               captures d'écran de NetBioDyn Forever (<modèle>/<modèle>__<pas>.jpg)
  galerie/                galerie personnelle (galerie.json + vignettes)
  exports/                exports CSV des modèles
```

- Le nom du dossier est l'identifiant du projet (`GoL_Engine`, `Dictyostelium_hybrid_v2`…).
- Les projets actifs vivent sous `Projects/` ; les fichiers d'un projet sont à plat dans son
dossier (pas de sous-dossier).
- `captures/`, `galerie/` et `exports/` sont les dossiers de travail de NetBioDyn Forever
(images capturées, galerie personnelle, exports CSV) : ils ne contiennent pas de projet.
- `Old_Models/` contient les modèles `.netbiodyn` de l'ancien NetBioDyn, non portables vers
  NISMA : ils gardent leur description XML et restent consultables, mais ne sont pas proposés
  comme exemples.

## 2. Descripteur du projet (`<Projet>.paul`)

Le descripteur PAUL (`<Projet>.paul`, contenu XML ; un ancien `<Projet>.xml` reste lu en repli) décrit le projet et **la liste de ses fichiers associés**
(le script `.ni` en premier).
Un fichier n'est visible dans l'atelier que s'il est déclaré dans ce fichier.

```xml
<?xml version="1.0" encoding="utf-8"?>
<project id="Ising_domains" title="Ising — croissance de domaines" script="ising_domains.ni">
  <description>Ising zéro température (majorité 8 voisins) : deux types de spins…</description>
  <files>
    <file name="ising_domains.ni" kind="script"/>
    <file name="Ising_domains.nbd2" kind="model"/>
    <file name="README.md" kind="documentation"/>
    <file name="domaines.png" kind="image"/>
  </files>
</project>
```

| Attribut / élément | Rôle |
|---|---|
| `id` | identifiant du projet (nom du dossier) |
| `title` | titre lisible, affiché dans l'onglet Projet et la liste des exemples |
| `script` | nom du fichier `.ni` compilé par l'atelier (facultatif) |
| `description` | description courte |
| `files/file/@name` | nom du fichier dans le dossier du projet |
| `files/file/@kind` | nature du fichier (voir §4) |

## 3. Ajouter un projet à la main

1. Créer `NetBioDyn_Models/Projects/<Projet>/`.
2. Y déposer le script `<Projet>.ni` (et le modèle compilé si disponible).
3. Écrire `<Projet>.paul` avec la liste des fichiers.
4. (Optionnel) déposer un `README.md`, des images, etc., et les déclarer dans `<files>`.

## 4. Types de fichiers acceptés et utiles

L'atelier ouvre sans conversion tout ce qui suit (onglet **Projet**) :

| Nature (`kind`) | Extensions | Ce que l'atelier en fait |
|---|---|---|
| `script` | `.ni` | texte + bouton « Ouvrir dans l'éditeur » |
| `model` | `.nbd2`, `.netbiodyn` | texte (JSON) pour inspection ; le `.nbd2` est aussi ce que produit « Enregistrer sous » |
| `documentation` | `.md` | bascule Édition (source) / Visualisation (HTML rendu : titres, listes, tableaux, images du projet, blocs ```mermaid dessinés par `vendor/mermaid.min.js`) |
| `image` | `.png`, `.jpg`, `.jpeg`, `.gif`, `.svg`, `.webp` | image affichée dans l'onglet |
| `pdf` | `.pdf` | PDF affiché dans un cadre |
| `bibliography` | `.bib`, `.bibtex` | texte (BibTeX) |
| `diagram` | `.puml`, `.plantuml` | texte (PlantUML, à rendre hors atelier) |
| `data` | `.csv`, `.json` | texte |
| `text` | `.txt`, `.xml` | texte |
| `link` | `.url`, `.webloc` | texte (l'URL est lisible et cliquable dans le fichier) |
| `code` | `.py` | texte (scripts d'analyse, générateurs) |
| `notebook` | `.ipynb` | texte (JSON) |
| `resource` | autre | texte si lisible, sinon ignoré |

Recommandations : `README.md` pour la description du travail, `.bib` pour la bibliographie,
`.png`/`.svg` pour les figures, `.pdf` pour un article ou une fiche, `.puml` pour un diagramme de
classes ou de séquence, `.url` pour un lien (article, jeu de données, dépôt) et `.csv` pour un
export de mesures.

## 5. Ouvrir un projet dans l'atelier

- **Dossier** : « Ouvrir un dossier… » ouvre l'explorateur intégré ancré sur le **home des
  projets** réglé dans l'onglet **Réglages** (par défaut le dossier `NetBioDyn_Models` du dépôt) :
  il liste les sous-dossiers du home (badge « projet PAUL » sur ceux qui portent un `.paul`),
  « Ouvrir ce dossier » lit le descripteur et les fichiers par le serveur et charge le `.ni`.
  En export statique, le bouton garde le sélecteur de dossier du navigateur.
- **Aperçu et onglets** : dans l'explorateur, un **simple clic** sur un fichier l'affiche dans la
  mini-vue sous la liste (taille réduite, texte coloré) ; un **double-clic** (ou le bouton
  « Ouvrir dans un onglet ») l'ouvre dans un onglet fermable de la fenêtre de gauche. L'onglet du
  script `.ni` est le premier onglet (nommé d'après le fichier, éditable par défaut) ; ouvrir un
  `.ni` l'active, ouvrir un `.md` l'édite par défaut (bascule Visualisation) et les autres
  textes/codes sont colorés selon l'extension (NISMA, PlantUML/UML, Mermaid, XML/HTML, JSON, YAML,
  Python, Julia, C/C++, C#, Java, Kotlin, JS, CSS, shell, R, SQL, LaTeX, Makefile). Images et PDF
  restent des visualiseurs. Les `.ni` et `.md` ouverts depuis un projet modifiable sont
  enregistrables (`PUT /api/project/{id}/file/{name}` ou `PUT /api/home/file?path=&name=`).
- **Descripteur** : « Ouvrir un projet (.paul)… » lit `<Projet>.paul` (titre, description, liste
  des fichiers déclarés) ; cliquer un fichier demande d'ouvrir le dossier.
- **Script seul** : un `.ni` chargé hors projet déclenche la proposition de créer le projet
  (`<Id>` = nom du script) ; `POST /api/projects/create {id, title, description, script, source}`
  crée le dossier, le descripteur `.paul` et le script (201), refuse un identifiant invalide ou un
  projet existant (400).

### Opérations fichiers et types de fichiers

L'arbre du projet (sous-dossiers inclus) propose : **Ajouter** (ressources existantes),
**Créer** (fichier issu d'un type/template, liste déroulante), **Nouveau dossier…**, et par
ligne `✎` renommer (sauf `.nbd2` ; sur `.ni`, renomme tout le projet : dossier, `.paul`, `.ni`
et `.nbd2` associés), `⇄` déplacer, `⧉` dupliquer un fichier, `✕` **Enlever du projet**
(confirmation ; le fichier reste sur le disque et devient invisible dans PAUL via
`<removed><entry name="…"/></removed>` ; un dossier est déplacé dans `.removed/`). Le
glisser-déposer déplace vers un dossier, l'en-tête ou la racine. Les mêmes
opérations existent par API (`POST /api/project/{id}/folder`, `/create`, `/duplicate`, `/move`,
`/link`, `/symlink`, `DELETE /api/project/{id}/file/{**name}`, `/folder/{**name}`, `/link?name=`,
et leur miroir `/api/home/...`). Les types de fichiers et leurs templates sont dans
`NISMA_Ide/default-filetypes.json`, modifiables dans **Réglages > Types de fichiers**
(`GET/PUT/DELETE /api/filetypes`, fichier utilisateur `~/.config/paul/filetypes.json` ou
`PAUL_FILETYPES_FILE`) ; un `.nbd2` ne peut jamais être marqué éditable.

**Ajouter** ouvre deux choix : **Un fichier** (explorateur du home ; case « En tant que lien
symbolique » décochée par défaut) ou **Une URL**. Les boutons « Ajouter un lien » et « Lien
symbolique » n'existent plus.

**Liens URL** : déclarés dans le descripteur `.paul` sous `<links><link name="Titre"
url="https://…"/></links>` (ou via `POST /api/project/{id}/link` et `/api/home/link` avec
`{name, url}` ; seules les URL `http://` et `https://` sont acceptées). Un clic ouvre l'URL dans
un onglet **sous-navigateur** de l'atelier (iframe + barre d'URL + bouton « Ouvrir dans un onglet
du navigateur » si le site refuse l'intégration) ; suppression par la croix rouge avec
confirmation (`DELETE …/link?name=`).

**Liens symboliques** (version locale uniquement, pas en export statique) : `POST
/api/project/{id}/symlink` ou `/api/home/symlink` avec `{name, target}` (chemin absolu ou `~/…`,
nom optionnel). Le lien est créé dans le dossier du projet et déclaré dans le `.paul`
(`<file name="…" kind="…" linked="true" linkTarget="…"/>`). L'explorateur affiche une icône 🔗
sur l'entrée ; un clic sur l'icône donne le chemin cible. Un fichier lié est en lecture seule
(l'enregistrement répond `400`), sa duplication recrée un lien et sa suppression retire le lien
sans effacer la cible. En export statique, le contenu est copié comme fichier ordinaire et le
chemin cible n'est pas exposé.

### Ajouter une ressource depuis l'explorateur

Dans l'onglet **Projet**, le bouton **« Ajouter »** (visible pour un projet actif
servi par le serveur, masqué pour un projet ouvert depuis un dossier local, en export statique ou
archivé sous `Old_Models/`) ouvre un sélecteur de fichiers multiple. Chaque fichier est envoyé
par `POST /api/project/{id}/file` (multipart, champ `file`), copié dans
`NetBioDyn_Models/Projects/<Id>/` et déclaré dans `<Id>.paul` avec sa `kind` déduite de
l'extension (`.ni` script, `.nbd2` model, `.md` documentation, image, pdf, bibliography, diagram,
data, text, link, code, notebook, sinon resource). Réponses : 201 avec le projet mis à jour,
400 (nom invalide/réservé ou fichier vide, projet archivé), 404 (projet inconnu), 409 (fichier
déjà présent), 413 (plus de 50 Mo). Un nom comportant un chemin est refusé et le descripteur
ne peut pas être écrasé par un envoi.

## 6. Service et export statique

- `GET /api/projects` — liste des projets (`id`, `title`, `description`, `script`, `archived`,
  `files` avec `name`, `kind`, `size`).
- `GET /api/project/{id}/file/{name}` — fichier déclaré du projet, servi avec son type MIME
  (image, PDF, texte). Un fichier non déclaré ou hors du dossier répond 404.
- `GET /api/examples` — projets portant un script `.ni` (`name`, `title`, `project`, `source`).
- En export statique (`--export-static`), les mêmes informations sont écrites dans
  `data/projects.json`, `data/examples.json` et les fichiers copiés sous `projects/<id>/`.
