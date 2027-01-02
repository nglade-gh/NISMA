# Langues de l'interface PAUL

PAUL possède un sélecteur de drapeau dans la barre supérieure (à côté du bouton **PAUL atelier**),
affichant le drapeau et le nom de la langue dans sa langue (par exemple « 🇮🇹 Italiano »),
complété par un bouton 📄 pour télécharger le **modèle de langue**.
Langues fournies : français 🇫🇷, anglais 🇬🇧, italien 🇮🇹, allemand 🇩🇪,
espagnol 🇪🇸, portugais 🇵🇹, arabe 🇸🇦, chinois simplifié 🇨🇳, japonais 🇯🇵 et coréen 🇰🇷.
Langues supplémentaires : vietnamien 🇻🇳, indonésien 🇮🇩, swahili 🇰🇪, hindi 🇮🇳, bengali 🇧🇩, thaï 🇹🇭, ourdou 🇵🇰 (RTL), haoussa 🇳🇬, amharique 🇪🇹, turc 🇹🇷, persan 🇮🇷 (RTL), polonais 🇵🇱, ukrainien 🇺🇦, roumain 🇷🇴, wolof 🇸🇳, kinyarwanda 🇷🇼, quechua 🇵🇪, guarani 🇵🇾.

## Modules de langue

Chaque langue est un **module JSON** autonome dans `NISMA_Ide/wwwroot/langues/` (interface, aide, tutoriels) :

- `index.json` : liste des langues (code, libellé, drapeau, direction) ;
- `<code>.json` : module d'une langue ;
- `_template.json` : modèle complet à télécharger (interface + aide), en français.

Structure d'un module :

```json
{
  "schema": 1,
  "kind": "paul-language",
  "source": "fr-FR",
  "code": "it-IT",
  "label": "Italiano",
  "flag": "🇮🇹",
  "direction": "ltr",
  "author": "",
  "version": "1.0",
  "interface": { "Créer un projet": "Crea un progetto" },
  "help": {
    "topics": [
      { "id": "guide", "title": "Guida del modellatore", "html": "<h1>…</h1>" }
    ]
  },
  "tutorials": [
    { "id": "01-premier-modele", "title": "1. Primo modello…", "summary": "…", "models": 1, "html": "<h1>…</h1>" }
  ]
}
```

- `interface` : dictionnaire dont la clé est le texte français d'origine ; `i18n.js` l'applique
  aux nœuds de texte et aux attributs `title`, `placeholder`, `aria-label` et `alt`, hors blocs
  `code`, `pre`, `kbd`, zones de saisie et corps d'aide déjà localisé.
- `help.topics` : aide complète (guide, référence du langage, glossaire) rendue en HTML pour la
  langue ; elle remplace la réponse de `/api/help` côté interface.
- `tutorials` : les six tutoriels (titre, résumé, HTML) rendus pour la langue ; ils remplacent
  `/api/tutorials` dans l'interface, le bouton **Tutoriel** et les boutons « Ouvrir dans
  l'éditeur » étant traduits par le module.
- `terminology` : glossaire scientifique optionnel (niveau 3, désactivé par défaut) ; activé dans
  **Réglages → Langues**, il complète la traduction de l'interface.
- `commands` : table préparée pour le niveau 4 (commandes NetBioDyn et mots-clés NISMA),
  désactivée par défaut ; elle est chargée et exposée par `window.PAUL_I18N.commandValue`.
- Le choix est enregistré dans `localStorage` sous la clé `paulLanguage` et recharge la page ;
  la langue par défaut suit `navigator.language` si elle est supportée, sinon le français.
- L'arabe ne renverse pas l'interface : `<html>` reste en `dir="ltr"` ; seule la direction du texte arabe est appliquée (`unicode-bidi: plaintext` en CSS, `dir="auto"` sur les champs de saisie).
- **Réglages → Divers** (`paulLanguageSettings` dans `localStorage`) permet de régler :
  interface + pédagogie (niveaux 1–2, regroupés, actifs par défaut), terminologie scientifique
  (niveau 3, désactivé), commandes NetBioDyn et langage NISMA (niveau 4, désactivé), et l'alphabet
  des noms/éditeur (latin par défaut ou alphabet de la langue). Désactiver les niveaux 1–2
  revient à l'interface, l'aide et les tutoriels en français source ; les niveaux 3 et 4 restent
  indépendants. Le compilateur NISMA accepte déjà les noms Unicode (lettres de toute écriture) ;
  le niveau 4 n'est pas encore branché sur le compilateur (langage NISMA gelé).
- **Les commandes NetBioDyn** (prédicats, actions, formules), **le langage NISMA** et les clés
  JSON `.nbd2` restent en anglais tant que le niveau 4 n'est pas activé (table préparée) ; les
  niveaux 1, 2 et 3 sont traduits.
- `i18n.js` ne contient plus de dictionnaires : il charge `langues/index.json` puis le module
  de la langue active.

## Créer et proposer une langue

1. Télécharger `_template.json` depuis le bouton 📄 de la barre supérieure.
2. Renommer le fichier avec le code de la langue (par exemple `nl-NL.json`), renseigner `code`,
   `label`, `flag`, `direction`, `author` et `version`.
3. Traduire les valeurs de `interface` et les champs `help` sans modifier les clés.
4. Proposer le module sur le forum **La Forge Edu** aux mainteneurs (Pascal Ballet et
   Nicolas Glade), qui vérifient et intègrent le fichier dans `langues/` et `index.json`.

## Tests

`python3 NISMA_Ide/tests/verify_i18n.py` vérifie les dix modules, leurs interfaces, l'aide,
le modèle téléchargeable, le chargement de `i18n.js` et la direction du texte arabe sans renversement de l'interface.
