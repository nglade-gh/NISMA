using System.Text.Json;
using System.Text.Json.Serialization;

namespace NISMA_Ide;

/// <summary>Corps de POST /api/project/{id}/model et /api/home/model : modèle compilé à écrire.</summary>
public sealed record ModelSaveRequest(string? Name, string? Nbd2);

/// <summary>Corps de PUT /api/project/{id}/file/{name} et /api/home/file : texte à enregistrer.</summary>
public sealed record TextSaveRequest(string? Content);

/// <summary>Corps de POST /api/settings : home et, en construction standalone, assistant IA.</summary>
public sealed record SettingsRequest(
    string? Home,
    string? AssistantUrl,
    string? AssistantModel,
    string? AssistantApiKey,
    bool ClearAssistantApiKey,
    bool? AssistantEnabled);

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

    public SettingsStore(string contentRoot)
    {
        _contentRoot = contentRoot;
        _file = ResolveFile();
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
    public string? SavedAssistantUrl => _saved.AssistantUrl;

    public string? SavedAssistantModel => _saved.AssistantModel;

    public string? SavedAssistantApiKey => _saved.AssistantApiKey;

    public bool? SavedAssistantEnabled => _saved.AssistantEnabled;

    /// <summary>
    /// Enregistre le point d'API IA, le modèle et la clé. Une clé vide (ou null) conserve la clé
    /// existante ; <paramref name="clearApiKey"/> la vide explicitement. Retourne une erreur ou null.
    /// </summary>
    public string? SetAssistant(string? url, string? model, string? apiKey, bool clearApiKey, bool? enabled)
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
        return Save() ? null : "écriture des réglages impossible : " + _file;
    }
#endif

    public sealed class Saved
    {
        [JsonPropertyName("home")] public string? Home { get; set; }
        [JsonPropertyName("assistantUrl")] public string? AssistantUrl { get; set; }
        [JsonPropertyName("assistantModel")] public string? AssistantModel { get; set; }
        [JsonPropertyName("assistantApiKey")] public string? AssistantApiKey { get; set; }
        [JsonPropertyName("assistantEnabled")] public bool? AssistantEnabled { get; set; }
    }
}
