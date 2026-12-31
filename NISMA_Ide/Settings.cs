using System.Text.Json;
using System.Text.Json.Serialization;

namespace NISMA_Ide;

/// <summary>Corps de POST /api/project/{id}/model et /api/home/model : modèle compilé à écrire.</summary>
public sealed record ModelSaveRequest(string? Name, string? Nbd2);

/// <summary>Corps de PUT /api/project/{id}/file/{name} et /api/home/file : texte à enregistrer.</summary>
public sealed record TextSaveRequest(string? Content);

/// <summary>Création d'un fichier texte : nom relatif et contenu (projets et home).</summary>
public sealed record FileCreateRequest(string? Name, string? Content);

public sealed record HomeFileCreateRequest(string? Path, string? Name, string? Content);

/// <summary>Lien URL (projet ou home) : nom et URL.</summary>
public sealed record LinkRequest(string? Path, string? Name, string? Url);

/// <summary>Suppression d'un lien (path de dossier pour le home, name du lien).</summary>
public sealed record LinkDeleteRequest(string? Path, string? Name);

/// <summary>Lien symbolique : cible et nom relatif (path de dossier pour le home).</summary>
public sealed record SymlinkRequest(string? Path, string? Name, string? Target);

/// <summary>Ajout d'un fichier du disque (copie ou lien symbolique) à un projet / dossier du home.</summary>
public sealed record AttachRequest(string? Path, string? Source, string? Name, bool Symlink);

/// <summary>Nom relatif d'un fichier ou dossier (duplication, création de dossier).</summary>
public sealed record FileNameRequest(string? Name);

public sealed record HomeNameRequest(string? Path, string? Name);

/// <summary>Déplacement d'un fichier ou dossier vers un dossier relatif (vide = racine).</summary>
public sealed record MoveRequest(string? Source, string? Target);

public sealed record HomeMoveRequest(string? Path, string? Source, string? Target);

public sealed record RenameRequest(string? Path, string? Name, string? NewName);

public sealed record ProjectRenameRequest(string? NewName);

/// <summary>Contenu JSON du fichier de types de fichiers (Réglages).</summary>
public sealed record FileTypesRequest(string? Content);

/// <summary>Corps de POST /api/settings : home et, en construction standalone, assistant IA.</summary>
public sealed record SettingsRequest(
    string? Home,
    string? AssistantUrl,
    string? AssistantModel,
    string? AssistantApiKey,
    bool ClearAssistantApiKey,
    bool? AssistantEnabled,
    string? AssistantReasoningEffort,
    int? AssistantMaxTokens,
    List<McpServerConfig>? McpServers, bool? AssistantWrite = null, string? AssistantConfirmation = null);

/// <summary>Serveur MCP stdio déclaré par l'utilisateur (commande locale + arguments).</summary>
public sealed class McpServerConfig
{
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("icon")] public string? Icon { get; set; }
    [JsonPropertyName("command")] public string? Command { get; set; }
    [JsonPropertyName("arguments")] public List<string>? Arguments { get; set; }
    [JsonPropertyName("enabled")] public bool? Enabled { get; set; }
}

/// <summary>
/// Réglages de PAUL, par utilisateur : home des projets NetBioDyn et, en construction standalone
/// seulement, point d'API IA et clé. Fichier JSON hors dépôt (~/.config/paul/settings.json ou
/// PAUL_SETTINGS_FILE pour les tests), permissions 600 sur Unix. La clé n'est jamais renvoyée au
/// client : seule sa présence est exposée (<c>apiKeySet</c>).
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _contentRoot;
    private readonly string _file;
    private Saved _saved;

    public SettingsStore(string contentRoot, string? fileOverride = null)
    {
        _contentRoot = contentRoot;
        _file = string.IsNullOrWhiteSpace(fileOverride) ? ResolveFile() : Path.GetFullPath(fileOverride!);
        _saved = Load(_file);
    }

    /// <summary>Home par défaut, calculé pour l'utilisateur : le dossier NetBioDyn_Models du dépôt.</summary>
    public string DefaultHome
    {
        get
        {
            var models = Projects.Folder(_contentRoot);
            if (models is not null) return Path.GetFullPath(models);
            var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(user, "NetBioDyn_Models");
        }
    }

    /// <summary>Home courant (réglage enregistré, sinon home par défaut).</summary>
    public string Home => string.IsNullOrWhiteSpace(_saved.Home) ? DefaultHome : _saved.Home!;

    /// <summary>Fichier de réglages de l'utilisateur (surchargeable par PAUL_SETTINGS_FILE).</summary>
    public string FilePath => _file;

    private static string ResolveFile()
    {
        var overridePath = Environment.GetEnvironmentVariable("PAUL_SETTINGS_FILE");
        if (!string.IsNullOrWhiteSpace(overridePath)) return Path.GetFullPath(overridePath);
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(root))
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(root, "paul", "settings.json");
    }

    private static Saved Load(string file)
    {
        try
        {
            if (!File.Exists(file)) return new Saved();
            return JsonSerializer.Deserialize<Saved>(File.ReadAllText(file), JsonOptions) ?? new Saved();
        }
        catch
        {
            return new Saved();
        }
    }

    /// <summary>
    /// Valide et enregistre le home : chemin absolu (ou « ~ ») vers un dossier existant.
    /// Une chaîne vide/null revient au home par défaut. Retourne un message d'erreur ou null.
    /// </summary>
    public string? SetHome(string? raw)
    {
        if (raw is null) return null; // champ absent : home inchangé
        if (string.IsNullOrWhiteSpace(raw))
        {
            _saved.Home = null;
            return Save() ? null : "écriture des réglages impossible : " + _file;
        }
        var value = raw.Trim();
        if (value == "~" || value.StartsWith("~/", StringComparison.Ordinal) || value.StartsWith("~\\", StringComparison.Ordinal))
        {
            var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            value = value.Length > 2 ? Path.Combine(user, value[2..]) : user;
        }
        string full;
        try
        {
            if (!Path.IsPathFullyQualified(value)) return "le home doit être un chemin absolu";
            full = Path.GetFullPath(value);
        }
        catch (Exception error)
        {
            return "chemin invalide : " + error.Message;
        }
        if (!Directory.Exists(full)) return "dossier introuvable : " + full;
        _saved.Home = full;
        return Save() ? null : "écriture des réglages impossible : " + _file;
    }

    /// <summary>Fichier utilisateur des types de fichiers (templates) : ~/.config/paul/filetypes.json.</summary>
    public string FileTypesPath
    {
        get
        {
            var overridePath = Environment.GetEnvironmentVariable("PAUL_FILETYPES_FILE");
            if (!string.IsNullOrWhiteSpace(overridePath)) return Path.GetFullPath(overridePath);
            var dir = Path.GetDirectoryName(_file);
            return string.IsNullOrEmpty(dir) ? "filetypes.json" : Path.Combine(dir, "filetypes.json");
        }
    }

    /// <summary>Texte des types de fichiers : fichier utilisateur s'il existe, sinon défaut du dépôt.</summary>
    public (string Content, bool IsDefault, string Path) GetFileTypes()
    {
        try
        {
            if (File.Exists(FileTypesPath))
                return (File.ReadAllText(FileTypesPath), false, FileTypesPath);
        }
        catch (Exception) { /* repli sur le défaut */ }
        var defaultPath = Path.Combine(_contentRoot, "default-filetypes.json");
        string content = "{\n  \"types\": []\n}\n";
        try
        {
            if (File.Exists(defaultPath)) content = File.ReadAllText(defaultPath);
        }
        catch (Exception) { /* vide */ }
        return (content, true, FileTypesPath);
    }

    /// <summary>Valide et enregistre le fichier de types de fichiers (JSON, 600 sur Unix).</summary>
    public string? SetFileTypes(string? content)
    {
        if (content is null) return "contenu manquant";
        if (content.Length > 500_000) return "fichier trop volumineux (500 Ko au plus)";
        try
        {
            using var document = JsonDocument.Parse(content);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("types", out var types) ||
                types.ValueKind != JsonValueKind.Array)
                return "format attendu : {\"types\": [...]}";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in types.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) return "chaque type doit être un objet";
                if (!item.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(idElement.GetString()))
                    return "chaque type a besoin d'un identifiant « id »";
                var id = idElement.GetString()!.Trim();
                if (!seen.Add(id)) return "identifiant de type en double : " + id;
                if (!item.TryGetProperty("extensions", out var extensionsElement) ||
                    extensionsElement.ValueKind != JsonValueKind.Array || extensionsElement.GetArrayLength() == 0)
                    return "le type « " + id + " » doit déclarer au moins une extension dans « extensions »";
                var editable = item.TryGetProperty("editable", out var editableElement) &&
                               editableElement.ValueKind == JsonValueKind.True;
                foreach (var extension in extensionsElement.EnumerateArray())
                {
                    if (extension.ValueKind != JsonValueKind.String) return "extensions doivent être des chaînes (type « " + id + " »)";
                    var ext = extension.GetString()!.Trim().ToLowerInvariant();
                    if (!ext.StartsWith(".", StringComparison.Ordinal) || ext.Length < 2)
                        return "extension invalide dans le type « " + id + " » : " + ext;
                    if ((ext == ".nbd2" || ext == ".netbiodyn") && editable)
                        return "un modèle .nbd2 ne peut pas être marqué éditable";
                }
                if (item.TryGetProperty("template", out var templateElement) &&
                    templateElement.ValueKind != JsonValueKind.String)
                    return "le template du type « " + id + " » doit être une chaîne";
            }
        }
        catch (JsonException error)
        {
            return "JSON invalide : " + error.Message;
        }
        try
        {
            var dir = Path.GetDirectoryName(FileTypesPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var temp = FileTypesPath + ".tmp";
            File.WriteAllText(temp, content);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, FileTypesPath, overwrite: true);
            return null;
        }
        catch (Exception error)
        {
            return "écriture des types de fichiers impossible : " + error.Message;
        }
    }

    /// <summary>Supprime le fichier utilisateur des types de fichiers (retour au défaut du dépôt).</summary>
    public string? ClearFileTypes()
    {
        try
        {
            if (File.Exists(FileTypesPath)) File.Delete(FileTypesPath);
            return null;
        }
        catch (Exception error)
        {
            return "suppression impossible : " + error.Message;
        }
    }

    private bool Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_file);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var temp = _file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_saved, JsonOptions));
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, _file, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

#if NISMA_ASSISTANT
    public bool WriteAllowed => _saved.AssistantWrite == true;
    public string Confirmation => _saved.AssistantConfirmation is "all" or "none" ? _saved.AssistantConfirmation : "critical";
    public string? SetAccess(bool? write, string? confirmation)
    {
        if (confirmation != null && confirmation is not ("all" or "critical" or "none"))
            return "Politique de confirmation invalide.";
        var old = (_saved.AssistantWrite, _saved.AssistantConfirmation);
        if (write.HasValue) _saved.AssistantWrite = write;
        if (confirmation != null) _saved.AssistantConfirmation = confirmation;
        if (Save()) return null;
        (_saved.AssistantWrite, _saved.AssistantConfirmation) = old;
        return "Impossible d'enregistrer les autorisations.";
    }

    public string? SavedAssistantUrl => _saved.AssistantUrl;

    public string? SavedAssistantModel => _saved.AssistantModel;

    public string? SavedAssistantApiKey => _saved.AssistantApiKey;

    public bool? SavedAssistantEnabled => _saved.AssistantEnabled;

    public string? SavedAssistantReasoningEffort => _saved.AssistantReasoningEffort;

    public int? SavedAssistantMaxTokens => _saved.AssistantMaxTokens;

    /// <summary>
    /// Enregistre le point d'API IA, le modèle et la clé. Une clé vide (ou null) conserve la clé
    /// existante ; <paramref name="clearApiKey"/> la vide explicitement. Retourne une erreur ou null.
    /// </summary>
    public string? SetAssistant(string? url, string? model, string? apiKey, bool clearApiKey, bool? enabled,
        string? reasoningEffort = null, int? maxTokens = null)
    {
        if (url is not null)
        {
            var trimmed = url.Trim();
            if (trimmed.Length > 0 && !(Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
                return "URL d'API invalide (http:// ou https:// attendu)";
            _saved.AssistantUrl = trimmed;
        }
        if (model is not null) _saved.AssistantModel = model.Trim();
        if (clearApiKey) _saved.AssistantApiKey = "";
        else if (!string.IsNullOrWhiteSpace(apiKey)) _saved.AssistantApiKey = apiKey.Trim();
        if (enabled.HasValue) _saved.AssistantEnabled = enabled;
        if (reasoningEffort is not null)
        {
            var level = reasoningEffort.Trim().ToLowerInvariant();
            if (level == "auto") level = "";
            if (level.Length > 0 && !AssistantUpstream.StandardEfforts.Contains(level))
                return "niveau de réflexion invalide : " + reasoningEffort;
            // chaîne vide = « défaut du modèle » explicite, qui prime sur une variable d'environnement
            _saved.AssistantReasoningEffort = level;
        }
        if (maxTokens.HasValue)
        {
            if (maxTokens.Value <= 0)
                _saved.AssistantMaxTokens = null;   // 0 = revenir au plafond par défaut (4096)
            else if (maxTokens.Value < 64 || maxTokens.Value > 128_000)
                return "plafond de tokens invalide (64 à 128000)";
            else
                _saved.AssistantMaxTokens = maxTokens.Value;
        }
        return Save() ? null : "écriture des réglages impossible : " + _file;
    }
    public IReadOnlyList<McpServerConfig> SavedMcpServers =>
        (_saved.McpServers ?? new List<McpServerConfig>()).Select(c => new McpServerConfig
        {
            Name = c.Name,
            Icon = string.IsNullOrWhiteSpace(c.Icon) ? "🔌" : c.Icon,
            Command = c.Command,
            Arguments = (c.Arguments ?? new List<string>()).ToList(),
            Enabled = c.Enabled ?? true,
        }).ToList();

    /// <summary>Normalise et valide une déclaration de serveur MCP stdio.</summary>
    public static McpServerConfig? NormalizeMcpServer(McpServerConfig? raw, bool requireName, out string? error)
    {
        error = null;
        if (raw is null)
        {
            error = "serveur MCP manquant";
            return null;
        }
        var name = (raw.Name ?? "").Trim();
        if (requireName)
        {
            if (name.Length is 0 or > 32 || name.Contains("__") ||
                name.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.')))
            {
                error = "nom de serveur MCP invalide (1 à 32 caractères : lettres, chiffres, - _ . ; sans __)";
                return null;
            }
        }
        else if (name.Length == 0) name = "test";
        var icon = (raw.Icon ?? "").Trim();
        if (icon.Length == 0) icon = "🔌";
        if (icon.Length > 8 || icon.Contains('\n') || icon.Contains('\r'))
        {
            error = "icône de serveur MCP invalide (8 caractères au plus, sans retour à la ligne)";
            return null;
        }
        var command = (raw.Command ?? "").Trim();
        if (command.Length is 0 or > 500 || command.Contains('\n') || command.Contains('\r'))
        {
            error = "commande de serveur MCP invalide";
            return null;
        }
        var arguments = raw.Arguments ?? new List<string>();
        if (arguments.Count > 64)
        {
            error = "trop d'arguments pour le serveur MCP (64 au plus)";
            return null;
        }
        var cleanArguments = new List<string>();
        foreach (var argument in arguments)
        {
            var value = argument ?? "";
            if (value.Length > 1000 || value.Contains('\n') || value.Contains('\r'))
            {
                error = "argument de serveur MCP invalide (1000 caractères au plus, sans retour à la ligne)";
                return null;
            }
            cleanArguments.Add(value);
        }
        return new McpServerConfig
        {
            Name = name,
            Icon = icon,
            Command = command,
            Arguments = cleanArguments,
            Enabled = raw.Enabled ?? true,
        };
    }

    /// <summary>Enregistre la liste des serveurs MCP stdio (16 au plus, noms uniques).</summary>
    public string? SetMcpServers(List<McpServerConfig>? servers)
    {
        if (servers is null) return null;
        if (servers.Count > 32) return "32 serveurs MCP au plus";
        var normalized = new List<McpServerConfig>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in servers)
        {
            var server = NormalizeMcpServer(raw, requireName: true, out var error);
            if (server is null) return error;
            if (!names.Add(server.Name!)) return "nom de serveur MCP en double : " + server.Name;
            normalized.Add(server);
        }
        _saved.McpServers = normalized;
        return Save() ? null : "écriture des réglages impossible : " + _file;
    }
#endif

    public sealed class Saved
    {
        [JsonPropertyName("assistantWrite")] public bool? AssistantWrite { get; set; }
        [JsonPropertyName("assistantConfirmation")] public string? AssistantConfirmation { get; set; }
        [JsonPropertyName("home")] public string? Home { get; set; }
        [JsonPropertyName("assistantUrl")] public string? AssistantUrl { get; set; }
        [JsonPropertyName("assistantModel")] public string? AssistantModel { get; set; }
        [JsonPropertyName("assistantApiKey")] public string? AssistantApiKey { get; set; }
        [JsonPropertyName("assistantEnabled")] public bool? AssistantEnabled { get; set; }
        [JsonPropertyName("assistantReasoningEffort")] public string? AssistantReasoningEffort { get; set; }
        [JsonPropertyName("assistantMaxTokens")] public int? AssistantMaxTokens { get; set; }
        [JsonPropertyName("mcpServers")] public List<McpServerConfig>? McpServers { get; set; }
    }
}
