using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace NISMA_Ide;

#if NISMA_ASSISTANT
/// <summary>Corps des routes /api/assistant/models et /api/assistant/test.</summary>
public sealed record AssistantProbeRequest(string? Url, string? ApiKey, string? Model);

/// <summary>Niveaux de réflexion annoncés (ou estimés) pour un modèle.</summary>
public sealed record AssistantReasoningInfo(
    string[] SupportedEfforts,
    string? DefaultEffort,
    bool? DefaultEnabled,
    bool? Mandatory,
    bool SupportsMaxTokens,
    string Source);

public sealed record AssistantModelInfo(string Id, AssistantReasoningInfo Reasoning);

public sealed record AssistantProbeResult(
    bool Ok,
    string? Error,
    int Status,
    string[] Models,
    List<AssistantModelInfo> ModelInfos,
    long LatencyMs,
    bool UsedChatFallback);

/// <summary>
/// Accès générique aux points d'API compatibles OpenAI utilisés par l'assistant PAUL :
/// GET /models pour la détection des modèles et de leurs niveaux de réflexion, POST
/// /chat/completions en repli pour tester la connexion quand /models n'existe pas.
/// Les erreurs renvoyées ne contiennent jamais la clé d'API.
/// </summary>
public static class AssistantUpstream
{
    public static readonly string[] StandardEfforts = { "none", "minimal", "low", "medium", "high", "xhigh", "max" };

    private static readonly HttpClient Http = new();

    public static bool IsValidApiUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        return Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    public static bool IsOpenRouter(string url)
    {
        try
        {
            var host = new Uri(url).Host.ToLowerInvariant();
            return host == "openrouter.ai" || host.EndsWith(".openrouter.ai", StringComparison.Ordinal);
        }
        catch { return false; }
    }

    public static bool IsOpenAi(string url)
    {
        try
        {
            var host = new Uri(url).Host.ToLowerInvariant();
            return host == "api.openai.com" || host.EndsWith(".openai.com", StringComparison.Ordinal);
        }
        catch { return false; }
    }

    public static string NormalizeUrl(string? raw)
    {
        var value = (raw ?? "").Trim();
        return value.TrimEnd('/');
    }

    private static HttpRequestMessage BuildRequest(HttpMethod method, string endpoint, string apiKey, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, endpoint);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (apiKey.Length > 0)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        if (content is not null) request.Content = content;
        return request;
    }

    private static string DescribeHttpStatus(HttpStatusCode status)
    {
        var code = (int)status;
        return code switch
        {
            401 => "clé d'API refusée (HTTP 401)",
            403 => "accès refusé par le service (HTTP 403)",
            404 => "point d'API introuvable (HTTP 404)",
            429 => "quota ou débit dépassé (HTTP 429)",
            _ => "service IA indisponible (HTTP " + code.ToString(CultureInfo.InvariantCulture) + ")",
        };
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value)) return true;
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    private static string? StringValue(JsonElement element, string name)
    {
        return TryGetProperty(element, name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static bool? BoolValue(JsonElement element, string name)
    {
        if (!TryGetProperty(element, name, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    private static string[] StringArray(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array) return Array.Empty<string>();
        var list = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var text = item.GetString();
                if (!string.IsNullOrWhiteSpace(text)) list.Add(text.Trim().ToLowerInvariant());
            }
        }
        return list.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static AssistantReasoningInfo InferReasoning(string id, JsonElement modelElement)
    {
        // 1. Métadonnées explicites du fournisseur (OpenRouter notamment) : champ « reasoning ».
        if (TryGetProperty(modelElement, "reasoning", out var reasoning) && reasoning.ValueKind == JsonValueKind.Object)
        {
            var mandatory = BoolValue(reasoning, "mandatory");
            var defaultEffort = StringValue(reasoning, "default_effort")?.Trim().ToLowerInvariant();
            var defaultEnabled = BoolValue(reasoning, "default_enabled");
            var supportsMaxTokens = BoolValue(reasoning, "supports_max_tokens") ?? false;
            string[] efforts;
            if (TryGetProperty(reasoning, "supported_efforts", out var supported))
            {
                if (supported.ValueKind == JsonValueKind.Null)
                {
                    // « null » signifie que toutes les valeurs d'effort du passage sont acceptées.
                    efforts = StandardEfforts.Where(effort =>
                        !(mandatory == true && effort == "none")).ToArray();
                }
                else
                {
                    efforts = StringArray(supported);
                    if (mandatory == true) efforts = efforts.Where(effort => effort != "none").ToArray();
                }
            }
            else
            {
                efforts = Array.Empty<string>();
            }
            return new AssistantReasoningInfo(efforts, defaultEffort, defaultEnabled, mandatory, supportsMaxTokens, "metadata");
        }

        // 2. Métadonnées « capabilities » ou « supported_parameters » sans liste de niveaux.
        var providerReasoning = false;
        if (TryGetProperty(modelElement, "capabilities", out var capabilities) &&
            TryGetProperty(capabilities, "reasoning", out var capability) &&
            capability.ValueKind == JsonValueKind.True)
            providerReasoning = true;
        if (TryGetProperty(modelElement, "supported_parameters", out var supportedParameters) &&
            supportedParameters.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in supportedParameters.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String) continue;
                var value = item.GetString()?.Trim().ToLowerInvariant() ?? "";
                if (value is "reasoning" or "reasoning_effort" or "include_reasoning") providerReasoning = true;
            }
        }
        if (providerReasoning)
            return new AssistantReasoningInfo(Array.Empty<string>(), null, null, null, false, "provider");

        // 3. Estimation par le nom du modèle (le fournisseur n'annonce rien ; l'interface le signale).
        var lower = id.ToLowerInvariant();
        var looksOpenAiReasoning =
            lower.Contains("gpt-5", StringComparison.Ordinal) ||
            lower.Contains("gpt-6", StringComparison.Ordinal) ||
            lower.Contains("codex", StringComparison.Ordinal) ||
            lower.Contains("/o1", StringComparison.Ordinal) ||
            lower.StartsWith("o1", StringComparison.Ordinal) ||
            lower.Contains("-o1", StringComparison.Ordinal) ||
            lower.Contains("/o3", StringComparison.Ordinal) ||
            lower.StartsWith("o3", StringComparison.Ordinal) ||
            lower.Contains("-o3", StringComparison.Ordinal) ||
            lower.Contains("/o4", StringComparison.Ordinal) ||
            lower.StartsWith("o4", StringComparison.Ordinal) ||
            lower.Contains("-o4", StringComparison.Ordinal);
        if (looksOpenAiReasoning)
            return new AssistantReasoningInfo(new[] { "low", "medium", "high", "xhigh" }, null, null, null, false, "heuristic");

        return new AssistantReasoningInfo(Array.Empty<string>(), null, null, null, false, "none");
    }

    public static async Task<AssistantProbeResult> ListModelsAsync(string url, string apiKey, CancellationToken cancellationToken)
    {
        var started = DateTime.UtcNow;
        if (NormalizeUrl(url) == Program.CodexEndpoint) return await Program.ProbeCodexAsync(cancellationToken);
        var endpoint = NormalizeUrl(url) + "/models";
        using var request = BuildRequest(HttpMethod.Get, endpoint, apiKey);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        HttpResponseMessage response;
        try
        {
            response = await Http.SendAsync(request, timeout.Token);
        }
        catch (OperationCanceledException)
        {
            return new AssistantProbeResult(false, "délai dépassé en interrogeant le service IA", 0,
                Array.Empty<string>(), new List<AssistantModelInfo>(), Elapsed(started), false);
        }
        catch (HttpRequestException error)
        {
            return new AssistantProbeResult(false, "service IA injoignable : " + error.Message, 0,
                Array.Empty<string>(), new List<AssistantModelInfo>(), Elapsed(started), false);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                return new AssistantProbeResult(false, DescribeHttpStatus(response.StatusCode), status,
                    Array.Empty<string>(), new List<AssistantModelInfo>(), Elapsed(started), false);
            }
            try
            {
                var raw = await response.Content.ReadAsStringAsync(timeout.Token);
                using var document = JsonDocument.Parse(raw);
                var root = document.RootElement;
                var items = new List<JsonElement>();
                if (TryGetProperty(root, "data", out var data) && data.ValueKind == JsonValueKind.Array)
                    items.AddRange(data.EnumerateArray());
                else if (root.ValueKind == JsonValueKind.Array)
                    items.AddRange(root.EnumerateArray());

                var ids = new List<string>();
                var infos = new List<AssistantModelInfo>();
                foreach (var item in items)
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var id = StringValue(item, "id");
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    id = id.Trim();
                    if (ids.Contains(id, StringComparer.Ordinal)) continue;
                    ids.Add(id);
                    infos.Add(new AssistantModelInfo(id, InferReasoning(id, item)));
                }

                // Ollama expose les niveaux de réflexion par /api/show ; on enrichit les modèles
                // quand le service répond sur son API native.
                await EnrichOllamaAsync(url, infos, cancellationToken);

                return new AssistantProbeResult(true, null, 200, ids.ToArray(), infos, Elapsed(started), false);
            }
            catch (JsonException)
            {
                return new AssistantProbeResult(false, "réponse du service IA illisible", 0,
                    Array.Empty<string>(), new List<AssistantModelInfo>(), Elapsed(started), false);
            }
            catch (OperationCanceledException)
            {
                return new AssistantProbeResult(false, "délai dépassé en lisant la liste des modèles", 0,
                    Array.Empty<string>(), new List<AssistantModelInfo>(), Elapsed(started), false);
            }
        }
    }

    private static async Task EnrichOllamaAsync(string url, List<AssistantModelInfo> models, CancellationToken cancellationToken)
    {
        if (models.Count == 0) return;
        string origin;
        try
        {
            var uri = new Uri(NormalizeUrl(url));
            // On n'interroge l'API native Ollama que sur un service local ou le port Ollama :
            // pas de requête supplémentaire vers un fournisseur distant (OpenAI, OpenRouter…).
            if (!uri.IsLoopback && uri.Port != 11434 &&
                !uri.Host.Contains("ollama", StringComparison.OrdinalIgnoreCase))
                return;
            origin = uri.GetLeftPart(UriPartial.Authority);
        }
        catch { return; }

        using var tagsTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        tagsTimeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            using var tagsRequest = BuildRequest(HttpMethod.Get, origin + "/api/tags", apiKey: "");
            using var tagsResponse = await Http.SendAsync(tagsRequest, tagsTimeout.Token);
            if (!tagsResponse.IsSuccessStatusCode) return;
            var tagsRaw = await tagsResponse.Content.ReadAsStringAsync(tagsTimeout.Token);
            using var tagsDocument = JsonDocument.Parse(tagsRaw);
            if (!TryGetProperty(tagsDocument.RootElement, "models", out var tags) ||
                tags.ValueKind != JsonValueKind.Array) return;
        }
        catch { return; }

        for (var index = 0; index < models.Count && index < 40; index++)
        {
            if (models[index].Reasoning.Source != "none") continue;
            using var showTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            showTimeout.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                var body = JsonSerializer.Serialize(new { model = models[index].Id });
                using var content = new StringContent(body, Encoding.UTF8, "application/json");
                using var showRequest = BuildRequest(HttpMethod.Post, origin + "/api/show", apiKey: "", content);
                using var showResponse = await Http.SendAsync(showRequest, showTimeout.Token);
                if (!showResponse.IsSuccessStatusCode) continue;
                var raw = await showResponse.Content.ReadAsStringAsync(showTimeout.Token);
                using var document = JsonDocument.Parse(raw);
                if (!TryGetProperty(document.RootElement, "thinking", out var thinking) ||
                    thinking.ValueKind != JsonValueKind.Object) continue;
                var values = Array.Empty<string>();
                if (TryGetProperty(thinking, "values", out var thinkingValues) &&
                    thinkingValues.ValueKind == JsonValueKind.Array)
                    values = StringArray(thinkingValues);
                var defaultValue = StringValue(thinking, "default");
                bool? defaultEnabled = null;
                if (TryGetProperty(thinking, "default", out var def) && def.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    defaultEnabled = def.GetBoolean();
                if (values.Length == 0 && defaultEnabled is null) continue;
                models[index] = new AssistantModelInfo(models[index].Id, new AssistantReasoningInfo(
                    values, defaultValue, defaultEnabled, null, false, "metadata"));
            }
            catch
            {
                // API native absente ou hors délai : on conserve l'estimation par nom.
            }
        }
    }

    /// <summary>
    /// Teste la connexion : d'abord GET /models ; si le service n'expose pas cette route (404/405)
    /// et qu'un modèle est fourni, tente un POST /chat/completions minuscule.
    /// </summary>
    public static async Task<AssistantProbeResult> TestConnectionAsync(
        string url, string apiKey, string? model, CancellationToken cancellationToken)
    {
        var started = DateTime.UtcNow;
        var result = await ListModelsAsync(url, apiKey, cancellationToken);
        if (result.Ok) return result;

        var modelId = (model ?? "").Trim();
        if (modelId.Length > 0 && (result.Status == 404 || result.Status == 405))
        {
            var endpoint = NormalizeUrl(url) + "/chat/completions";
            var payload = new
            {
                model = modelId,
                messages = new[] { new { role = "user", content = "ping" } },
                max_tokens = 1,
                stream = false,
            };
            using var request = BuildRequest(HttpMethod.Post, endpoint, apiKey,
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                using var response = await Http.SendAsync(request, timeout.Token);
                if (response.IsSuccessStatusCode)
                    return new AssistantProbeResult(true, null, 200, new[] { modelId },
                        new List<AssistantModelInfo>(), Elapsed(started), true);
                return new AssistantProbeResult(false, DescribeHttpStatus(response.StatusCode),
                    (int)response.StatusCode, Array.Empty<string>(), new List<AssistantModelInfo>(),
                    Elapsed(started), true);
            }
            catch (OperationCanceledException)
            {
                return new AssistantProbeResult(false, "délai dépassé en testant Chat Completions", 0,
                    Array.Empty<string>(), new List<AssistantModelInfo>(), Elapsed(started), true);
            }
            catch (HttpRequestException error)
            {
                return new AssistantProbeResult(false, "service IA injoignable : " + error.Message, 0,
                    Array.Empty<string>(), new List<AssistantModelInfo>(), Elapsed(started), true);
            }
        }
        return result;
    }

    private static long Elapsed(DateTime started) => (long)(DateTime.UtcNow - started).TotalMilliseconds;
}
#endif
