#if NISMA_ASSISTANT
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace NISMA_Ide;

/// <summary>Fichier de configuration déclaratif de PAUL (assistant IA et serveurs MCP).</summary>
public sealed class PaulConfigFile
{
    [JsonPropertyName("version")] public int? Version { get; set; }
    [JsonPropertyName("assistant")] public PaulAssistantConfig? Assistant { get; set; }
    [JsonPropertyName("mcpServers")] public List<McpServerConfig>? McpServers { get; set; }
}

public sealed class PaulAssistantConfig
{
    [JsonPropertyName("url")] public string? Url { get; set; }
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("apiKey")] public string? ApiKey { get; set; }
    [JsonPropertyName("apiKeyFile")] public string? ApiKeyFile { get; set; }
    [JsonPropertyName("enabled")] public bool? Enabled { get; set; }
    [JsonPropertyName("reasoningEffort")] public string? ReasoningEffort { get; set; }
    [JsonPropertyName("maxTokens")] public int? MaxTokens { get; set; }
}

/// <summary>
/// Applique un fichier de configuration PAUL sans démarrer le serveur (--apply-config) ou le
/// valide seulement (--validate-config). La validation s'effectue d'abord sur une copie
/// temporaire des réglages pour ne jamais modifier les réglages réels en cas d'erreur.
/// </summary>
public static class PaulConfigImport
{
    private static readonly Regex EnvPattern = new(@"\$\{([A-Za-z_][A-Za-z0-9_]*)\}", RegexOptions.Compiled);

    public static (int Code, string Message) Run(string mode, string configPath, string contentRoot)
    {
        var apply = mode == "--apply-config";
        try
        {
            if (!File.Exists(configPath))
                return (1, $"fichier de configuration introuvable : {configPath}");
            PaulConfigFile? config;
            try
            {
                config = JsonSerializer.Deserialize<PaulConfigFile>(File.ReadAllText(configPath),
                    new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true,
                        ReadCommentHandling = JsonCommentHandling.Skip,
                        AllowTrailingCommas = true,
                    });
            }
            catch (JsonException ex)
            {
                return (1, $"JSON invalide dans {configPath} : {ex.Message}");
            }
            if (config is null) return (1, "configuration vide");
            if (config.Version is int version && version != 1)
                return (1, $"version de configuration non prise en charge : {version} (attendu 1)");

            var baseDir = Path.GetDirectoryName(Path.GetFullPath(configPath)) ?? contentRoot;
            var assistant = config.Assistant;
            string? apiKey = null;
            var clearApiKey = false;
            if (assistant is not null)
            {
                if (!string.IsNullOrWhiteSpace(assistant.ApiKey) &&
                    !string.IsNullOrWhiteSpace(assistant.ApiKeyFile))
                    return (1, "assistant.apiKey et assistant.apiKeyFile ne peuvent pas être définis ensemble");
                string? keyFile = null;
                if (!string.IsNullOrWhiteSpace(assistant.ApiKeyFile))
                {
                    var expandedFile = Expand(assistant.ApiKeyFile!, "assistant.apiKeyFile");
                    var file = Path.IsPathRooted(expandedFile)
                        ? expandedFile
                        : Path.GetFullPath(Path.Combine(baseDir, expandedFile));
                    if (file == "~" || file.StartsWith("~" + Path.DirectorySeparatorChar) ||
                        expandedFile.StartsWith("~/"))
                        file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                            expandedFile.TrimStart('~', '/', '\\'));
                    if (!File.Exists(file))
                        return (1, $"assistant.apiKeyFile introuvable : {file}");
                    try
                    {
                        apiKey = File.ReadAllText(file).Trim().Trim('\r', '\n');
                    }
                    catch (Exception ex)
                    {
                        return (1, $"lecture impossible de assistant.apiKeyFile : {ex.Message}");
                    }
                    if (apiKey.Length == 0)
                        return (1, "assistant.apiKeyFile est vide");
                    keyFile = file;
                }
                else if (assistant.ApiKey is not null)
                {
                    if (assistant.ApiKey.Length == 0)
                    {
                        clearApiKey = true;
                        apiKey = null;
                    }
                    else
                    {
                        apiKey = Expand(assistant.ApiKey, "assistant.apiKey");
                        if (apiKey.Length == 0)
                            return (1, "assistant.apiKey se résout en chaîne vide");
                    }
                }
            }

            // Valider sur une copie temporaire des réglages (sans toucher aux vrais).
            var realStore = new SettingsStore(contentRoot);
            var tempDir = Path.Combine(Path.GetTempPath(), "paul-config-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var tempFile = Path.Combine(tempDir, "settings.json");
                if (File.Exists(realStore.FilePath)) File.Copy(realStore.FilePath, tempFile);
                var probe = new SettingsStore(contentRoot, tempFile);
                var validationError = ApplyTo(probe, assistant, apiKey, clearApiKey, config.McpServers);
                if (validationError is not null) return (1, validationError);
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch (Exception) { /* ignore */ }
            }

            if (!apply)
            {
                var summary = Describe(assistant, config.McpServers);
                return (0, "Configuration PAUL valide : " + summary);
            }
            var error = ApplyTo(realStore, assistant, apiKey, clearApiKey, config.McpServers);
            if (error is not null) return (1, error);
            return (0, "Configuration PAUL appliquée depuis " + Path.GetFullPath(configPath) + " : " +
                Describe(assistant, config.McpServers) + "\nRéglages : " + realStore.FilePath);
        }
        catch (Exception ex)
        {
            return (1, "échec de la configuration : " + ex.Message);
        }
    }

    private static string? ApplyTo(SettingsStore store, PaulAssistantConfig? assistant, string? apiKey,
        bool clearApiKey, List<McpServerConfig>? servers)
    {
        if (assistant is not null)
        {
            var url = assistant.Url is null ? null : Expand(assistant.Url, "assistant.url");
            var model = assistant.Model is null ? null : Expand(assistant.Model, "assistant.model");
            var reasoning = assistant.ReasoningEffort is null
                ? null
                : Expand(assistant.ReasoningEffort, "assistant.reasoningEffort");
            var error = store.SetAssistant(url, model, apiKey, clearApiKey, assistant.Enabled, reasoning,
                assistant.MaxTokens);
            if (error is not null) return error;
        }
        if (servers is not null)
        {
            var error = store.SetMcpServers(servers);
            if (error is not null) return error;
        }
        return null;
    }

    private static string Describe(PaulAssistantConfig? assistant, List<McpServerConfig>? servers)
    {
        var parts = new List<string>();
        if (assistant is not null)
        {
            var fields = new List<string>();
            if (assistant.Url is not null) fields.Add("url");
            if (assistant.Model is not null) fields.Add("model");
            if (assistant.ApiKey is not null || assistant.ApiKeyFile is not null) fields.Add("clé API");
            if (assistant.Enabled is not null) fields.Add("enabled=" + (assistant.Enabled.Value ? "true" : "false"));
            if (assistant.ReasoningEffort is not null) fields.Add("reasoningEffort=" + assistant.ReasoningEffort);
            if (assistant.MaxTokens is not null) fields.Add("maxTokens=" + assistant.MaxTokens);
            parts.Add("assistant (" + (fields.Count == 0 ? "inchangé" : string.Join(", ", fields)) + ")");
        }
        if (servers is not null)
        {
            var enabled = servers.Count(server => server.Enabled ?? true);
            parts.Add($"mcpServers : {servers.Count} serveur(s), {enabled} activé(s)");
        }
        return parts.Count == 0 ? "aucune section (aucun changement)" : string.Join(" ; ", parts);
    }

    private static string Expand(string value, string field)
    {
        var missing = new List<string>();
        var result = EnvPattern.Replace(value, match =>
        {
            var name = match.Groups[1].Value;
            var env = Environment.GetEnvironmentVariable(name);
            if (env is null)
            {
                missing.Add(name);
                return match.Value;
            }
            return env;
        });
        if (missing.Count > 0)
            throw new InvalidOperationException($"variable(s) d'environnement manquante(s) pour {field} : " +
                string.Join(", ", missing.Distinct()));
        return result;
    }
}
#endif
