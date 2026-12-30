# Configuration déclarative de PAUL (assistant IA et MCP)

PAUL peut être configuré **sans être démarré** à partir d'un fichier JSON déclaratif. C'est le
chemin prévu pour un agent ou une IA externe qui déploie NetBioDyn Forever et PAUL depuis leurs
dépôts git et qui doit régler l'assistant IA et les serveurs MCP avant lancement.

## Fichier de configuration

Exemple complet : `paul.config.example.json` à la racine du dépôt NISMA. Le fichier réel doit
rester **hors du dépôt** (par exemple `~/.config/paul/paul.config.json` ou
`/etc/paul/paul.config.json`) et être lisible par l'utilisateur de PAUL uniquement s'il contient
une clé en clair ; préférer `apiKeyFile` ou une variable d'environnement.

```json
{
  "version": 1,
  "assistant": {
    "url": "http://127.0.0.1:11434/v1",
    "model": "modele-a-configurer",
    "apiKey": "${PAUL_ASSISTANT_API_KEY}",
    "enabled": true,
    "reasoningEffort": "medium",
    "maxTokens": 8192
  },
  "mcpServers": [
    {
      "name": "arxiv",
      "icon": "📄",
      "command": "/home/utilisateur/.local/bin/uvx",
      "arguments": ["arxiv-mcp-server"],
      "enabled": true
    }
  ]
}
```

### Champs

- `version` : optionnel, doit valoir `1` s'il est présent.
- `assistant` : objet optionnel ; chaque champ absent **conserve** la valeur enregistrée :
  - `url` : point d'API http(s) ; chaîne vide efface l'URL (assistant désactivé) ;
  - `model` : nom du modèle ;
  - `apiKey` : clé API en clair ou référence `${NOM_VARIABLE}` ; une chaîne vide efface la clé ;
  - `apiKeyFile` : chemin d'un fichier contenant la clé (relatif au fichier de configuration,
    absolu ou `~/…`), fin de ligne ignorée ; exclusif avec `apiKey` non vide ;
  - `enabled` : `true`/`false` (sinon l'activation suit la validité URL + modèle) ;
  - `reasoningEffort` : `auto`, `minimal`, `low`, `medium`, `high`, `xhigh` (selon le modèle) ;
  - `maxTokens` : plafond de tokens 64–128 000 ; `0` revient au défaut (4096).
- `mcpServers` : liste optionnelle ; si elle est présente, elle **remplace** toute la liste
  enregistrée (`[]` la vide). Chaque serveur :
  - `name` : 1–32 caractères, sans `__`, unique ;
  - `icon` : icône affichée en mode replié (défaut `🔌`) ;
  - `command` : commande locale absolue de préférence (`uvx`, `npx`, etc.) ; pas d'expansion `~` ;
  - `arguments` : liste de chaînes, un argument par entrée (pas de shell intermédiaire) ;
  - `enabled` : `true` par défaut.

Les références `${NOM_VARIABLE}` sont développées depuis l'environnement dans `url`, `model`,
`apiKey`, `apiKeyFile` et `reasoningEffort` ; une variable absente est une erreur. La clé API
n'est jamais affichée dans la sortie des commandes ci-dessous.

## Appliquer sans démarrer PAUL

Les commandes se lancent depuis le dépôt NISMA (ou avec un chemin absolu vers la DLL) et
n'ouvrent **aucun serveur** :

```bash
# Valide le fichier et les champs contre les règles de PAUL, sans rien écrire
dotnet NISMA_Ide/bin/Release/net8.0/nisma-ide.dll --validate-config /chemin/paul.config.json

# Valide puis écrit les réglages utilisateur (fichier de réglages en permissions 600)
dotnet NISMA_Ide/bin/Release/net8.0/nisma-ide.dll --apply-config /chemin/paul.config.json
```

- La validation s'effectue d'abord sur une copie temporaire des réglages : une configuration
  invalide ne modifie jamais les réglages existants ;
- `--apply-config` écrit dans le fichier de réglages de PAUL (`~/.config/paul/settings.json`
  ou celui désigné par `PAUL_SETTINGS_FILE`) ; le lancement suivant de PAUL utilise
  directement l'assistant et les MCP configurés ;
- code de sortie `0` succès, `1` erreur de lecture/validation/écriture, `2` usage incorrect ;
- `--validate-config` et `--apply-config` ne sont présents que dans la version locale avec
  assistant (`NismaAssistant` actif).

## Exemple de déploiement par un agent externe

```bash
# 1. Déployer les deux dépôts (NISMA et NetBioDyn_Forever) et construire les deux projets
cd NetBioDyn_Simulators/NISMA
dotnet build NISMA.sln -c Release
cd ../Centyllion/NetBioDyn_Forever
./gradlew --offline

# 2. Écrire la configuration hors dépôt (clé par variable d'environnement ou apiKeyFile)
install -m 600 /chemin/paul.config.json ~/.config/paul/paul.config.json

# 3. Valider et appliquer sans démarrer PAUL
cd ../../NISMA
dotnet NISMA_Ide/bin/Release/net8.0/nisma-ide.dll --validate-config ~/.config/paul/paul.config.json
dotnet NISMA_Ide/bin/Release/net8.0/nisma-ide.dll --apply-config ~/.config/paul/paul.config.json

# 4. Lancer PAUL (et éventuellement NetBioDyn Forever) quand tout est prêt
bash ../launch.sh
```

Pour une configuration MCP complète, tenir compte de la machine cible : la commande `uvx` ou
`npx` doit exister et être accessible par l'utilisateur qui lance PAUL ; le nom du modèle et
le point d'API doivent être joignables depuis cette machine. Les serveurs MCP ne sont lancés
par PAUL que s'ils sont `enabled` et qu'une demande de l'assistant ou le bouton « Brancher tous
les MCP » les sollicite.
