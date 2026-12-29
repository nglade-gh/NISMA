# Assistant IA de PAUL — connexion, modèles et niveaux de réflexion

Ce document décrit le choix d'implémentation de l'assistant IA de PAUL (version locale
seulement ; l'export statique n'embarque pas de backend). Il s'appuie sur les spécifications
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

### Envoi d'un message

`POST /api/assistant` accepte `messages`, `script`, `selection`, `compileError`, ainsi que le
projet courant : `projectId`, `projectTitle`, `projectDescription` et `projectFiles`
(`[{name, kind, content?, truncated?, size?}]`). Le contexte système contient le manifeste
de **tous** les fichiers déclarés du projet (nom, type, taille, contenu non joint pour les
binaires) puis le contenu texte, avec les plafonds suivants : 200 fichiers, 60 000 caractères
par fichier, 180 000 caractères au total ; au-delà, le manifeste reste complet et le contenu
est marqué tronqué ou non joint. Le script éditeur courant, la sélection et la dernière
erreur de compilation sont ajoutés à part.

Quand un niveau de réflexion est sélectionné :

- OpenAI : `reasoning_effort` au niveau supérieur, `max_completion_tokens`, sans `temperature` ;
- OpenRouter : `reasoning: {effort: "..."}`, sans `temperature` ;
- autres services compatibles : `reasoning_effort`, `max_tokens`, sans `temperature`.

Sans niveau de réflexion, le comportement précédent est conservé (`temperature: 0.2`,
`max_tokens`). Limites : corps 600 000 caractères, 40 messages, 20 000 caractères par
message, 80 000 pour le script, 10 000 pour la sélection, 4 000 pour l'erreur, 100 000 pour
la réponse ; 20 requêtes par 5 minutes et par IP ; origines autorisées comme les autres
routes d'écriture.

## Tests

- `NISMA_Ide/tests/verify_assistant.py` : faux service OpenAI-compatible (modèles avec
  métadonnées, estimation par nom, clé refusée, `/models` en 404 puis repli Chat Completions),
  enregistrement du niveau de réflexion (valide/invalide), détection, test de connexion,
  envoi avec projet complet et vérification du payload amont (`reasoning_effort`, absence de
  `temperature`, contexte projet).
- `verify_standalone_settings.py` couvre toujours les réglages, la clé et les permissions.
