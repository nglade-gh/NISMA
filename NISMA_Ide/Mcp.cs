using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace NISMA_Ide;

#if NISMA_ASSISTANT
/// <summary>Erreur d'un serveur MCP ou du client stdio.</summary>
public sealed class McpException : Exception
{
    public McpException(string message) : base(message) { }
}

/// <summary>Outil exposé par un serveur MCP distant.</summary>
public sealed record McpRemoteTool(string Name, string? Description, JsonElement InputSchema);

/// <summary>Outil MCP prêt à être présenté au modèle (nom préfixé mcp__serveur__outil).</summary>
public sealed record McpToolDescriptor(
    string ServerName,
    string ToolName,
    string FullName,
    string? Description,
    JsonElement InputSchema);

/// <summary>Résultat texte d'un appel tools/call.</summary>
public sealed record McpCallResult(string Text, bool IsError);

public sealed record McpInitInfo(string ProtocolVersion, string ServerName);

/// <summary>
/// Client MCP minimal en transport stdio : JSON-RPC 2.0 délimité par lignes sur stdin/stdout.
/// Un processus serveur par déclaration ; arrêt propre de l'arbre de processus à la fermeture.
/// </summary>
public sealed class McpStdioClient : IAsyncDisposable
{
    private static readonly JsonElement EmptyObjectSchema =
        JsonDocument.Parse("{\"type\":\"object\",\"properties\":{}}").RootElement.Clone();

    private readonly McpServerConfig _config;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly object _stderrLock = new();
    private readonly Queue<string> _stderr = new();
    private Process? _process;
    private StreamWriter? _stdin;
    private StreamReader? _stdout;
    private Task? _readTask;
    private Task? _stderrTask;
    private bool _disposed;
    private int _nextId;

    public McpStdioClient(McpServerConfig config)
    {
        _config = config;
    }

    public bool IsAlive => !_disposed && _process is { HasExited: false };

    private async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_process is not null) return;
        cancellationToken.ThrowIfCancellationRequested();
        var command = _config.Command ?? "";
        if (command.Length == 0) throw new McpException("commande MCP vide");
        var info = new ProcessStartInfo
        {
            FileName = command,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in _config.Arguments ?? new List<string>())
            info.ArgumentList.Add(argument ?? "");
        try
        {
            var process = new Process { StartInfo = info };
            if (!process.Start())
                throw new McpException("lancement du serveur MCP impossible");
            _process = process;
            _stdin = process.StandardInput;
            _stdout = process.StandardOutput;
            _readTask = Task.Run(ReadStdoutAsync);
            _stderrTask = Task.Run(ReadStderrAsync);
        }
        catch (Exception error) when (error is not McpException and not OperationCanceledException)
        {
            throw new McpException("lancement du serveur MCP impossible : " + error.Message);
        }
        await Task.CompletedTask;
    }

    private async Task ReadStderrAsync()
    {
        try
        {
            while (_process is not null && _process.StandardError is not null &&
                   !_cts.IsCancellationRequested)
            {
                var line = await _process.StandardError.ReadLineAsync(_cts.Token);
                if (line is null) break;
                AppendStderr(line);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            AppendStderr("stderr : " + error.Message);
        }
    }

    private async Task ReadStdoutAsync()
    {
        try
        {
            while (_stdout is not null && !_cts.IsCancellationRequested)
            {
                var line = await _stdout.ReadLineAsync(_cts.Token);
                if (line is null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;
                HandleLine(line);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            AppendStderr("lecture stdout : " + error.Message);
        }
        FailPending(new McpException("serveur MCP arrêté" + StderrSuffix()));
    }

    private void HandleLine(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (!root.TryGetProperty("id", out var idElement)) return;
            // Réponse à une requête du client (id numérique) ou requête du serveur (méthode présente).
            if (root.TryGetProperty("method", out var methodElement))
            {
                var id = idElement.Clone();
                var method = methodElement.ValueKind == JsonValueKind.String
                    ? methodElement.GetString() ?? ""
                    : "";
                if (method == "ping")
                    _ = SendServerResponseAsync(id, new Dictionary<string, object?>());
                else
                    _ = SendServerErrorAsync(id, -32601, "méthode non prise en charge par PAUL");
                return;
            }
            if (idElement.ValueKind != JsonValueKind.Number || !idElement.TryGetInt32(out var requestId)) return;
            if (!_pending.TryRemove(requestId, out var completion)) return;
            if (root.TryGetProperty("error", out var error))
                completion.TrySetException(new McpException(DescribeRpcError(error)));
            else if (root.TryGetProperty("result", out var result))
                completion.TrySetResult(result.Clone());
            else
                completion.TrySetResult(default);
        }
        catch (JsonException error)
        {
            AppendStderr("JSON-RPC invalide : " + error.Message);
        }
    }

    private async Task SendServerResponseAsync(JsonElement id, object? result)
    {
        try
        {
            var message = new Dictionary<string, object?>
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["result"] = result ?? new Dictionary<string, object?>(),
            };
            await WriteLineAsync(JsonSerializer.Serialize(message));
        }
        catch { /* le flux est peut-être déjà fermé */ }
    }

    private async Task SendServerErrorAsync(JsonElement id, int code, string message)
    {
        try
        {
            var payload = new Dictionary<string, object?>
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["error"] = new Dictionary<string, object?> { ["code"] = code, ["message"] = message },
            };
            await WriteLineAsync(JsonSerializer.Serialize(payload));
        }
        catch { /* le flux est peut-être déjà fermé */ }
    }

    private async Task WriteLineAsync(string line)
    {
        await _writeLock.WaitAsync(_cts.Token);
        try
        {
            if (_stdin is null) throw new McpException("entrée standard du serveur MCP indisponible");
            await _stdin.WriteLineAsync(line);
            await _stdin.FlushAsync();
        }
        catch (Exception error) when (error is not McpException and not OperationCanceledException)
        {
            throw new McpException("écriture vers le serveur MCP impossible : " + error.Message);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task<JsonElement> RequestAsync(string method, object? parameters, int timeoutMs,
        CancellationToken cancellationToken)
    {
        if (!IsAlive) throw new McpException("serveur MCP non démarré");
        var id = Interlocked.Increment(ref _nextId);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = completion;
        var message = new Dictionary<string, object?>
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = method,
        };
        if (parameters is not null) message["params"] = parameters;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMs);
        using var registration = timeout.Token.Register(() =>
            completion.TrySetException(new McpException(
                $"délai dépassé pour {method} ({timeoutMs} ms)" + StderrSuffix())));
        try
        {
            await WriteLineAsync(JsonSerializer.Serialize(message));
            return await completion.Task;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private async Task NotifyAsync(string method, object? parameters = null)
    {
        var message = new Dictionary<string, object?>
        {
            ["jsonrpc"] = "2.0",
            ["method"] = method,
        };
        if (parameters is not null) message["params"] = parameters;
        await WriteLineAsync(JsonSerializer.Serialize(message));
    }

    public async Task<McpInitInfo> InitializeAsync(int timeoutMs, CancellationToken cancellationToken)
    {
        await StartAsync(cancellationToken);
        var result = await RequestAsync("initialize", new Dictionary<string, object?>
        {
            ["protocolVersion"] = "2025-11-25",
            ["capabilities"] = new Dictionary<string, object?>(),
            ["clientInfo"] = new Dictionary<string, object?>
            {
                ["name"] = "PAUL",
                ["version"] = "1.0",
            },
        }, timeoutMs, cancellationToken);
        var protocol = "";
        var server = "";
        if (result.ValueKind == JsonValueKind.Object)
        {
            if (result.TryGetProperty("protocolVersion", out var version) &&
                version.ValueKind == JsonValueKind.String)
                protocol = version.GetString() ?? "";
            if (result.TryGetProperty("serverInfo", out var serverInfo) &&
                serverInfo.ValueKind == JsonValueKind.Object &&
                serverInfo.TryGetProperty("name", out var serverName) &&
                serverName.ValueKind == JsonValueKind.String)
                server = serverName.GetString() ?? "";
        }
        await NotifyAsync("notifications/initialized");
        return new McpInitInfo(protocol, server);
    }

    public async Task<List<McpRemoteTool>> ListToolsAsync(int timeoutMs, CancellationToken cancellationToken)
    {
        var tools = new List<McpRemoteTool>();
        string? cursor = null;
        for (var page = 0; page < 10; page++)
        {
            var parameters = cursor is null
                ? new Dictionary<string, object?>()
                : new Dictionary<string, object?> { ["cursor"] = cursor };
            var result = await RequestAsync("tools/list", parameters, timeoutMs, cancellationToken);
            if (result.ValueKind == JsonValueKind.Object &&
                result.TryGetProperty("tools", out var array) &&
                array.ValueKind == JsonValueKind.Array)
            {
                foreach (var tool in array.EnumerateArray())
                {
                    if (tool.ValueKind != JsonValueKind.Object) continue;
                    if (!tool.TryGetProperty("name", out var nameElement) ||
                        nameElement.ValueKind != JsonValueKind.String) continue;
                    var name = (nameElement.GetString() ?? "").Trim();
                    if (name.Length == 0) continue;
                    string? description = null;
                    if (tool.TryGetProperty("description", out var descriptionElement) &&
                        descriptionElement.ValueKind == JsonValueKind.String)
                        description = descriptionElement.GetString();
                    var schema = EmptyObjectSchema;
                    if (tool.TryGetProperty("inputSchema", out var inputSchema) &&
                        inputSchema.ValueKind == JsonValueKind.Object)
                        schema = inputSchema.Clone();
                    tools.Add(new McpRemoteTool(name, description, schema));
                }
            }
            cursor = result.ValueKind == JsonValueKind.Object &&
                     result.TryGetProperty("nextCursor", out var nextCursor) &&
                     nextCursor.ValueKind == JsonValueKind.String
                ? nextCursor.GetString()
                : null;
            if (string.IsNullOrEmpty(cursor)) break;
        }
        return tools;
    }

    public async Task<McpCallResult> CallToolAsync(string name, JsonElement arguments, int timeoutMs,
        CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["arguments"] = arguments,
        };
        var result = await RequestAsync("tools/call", parameters, timeoutMs, cancellationToken);
        var isError = result.ValueKind == JsonValueKind.Object &&
                      result.TryGetProperty("isError", out var flag) &&
                      flag.ValueKind == JsonValueKind.True;
        return new McpCallResult(ExtractContent(result), isError);
    }

    private static string ExtractContent(JsonElement result)
    {
        if (result.ValueKind != JsonValueKind.Object) return result.GetRawText();
        if (result.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
        {
            var parts = new List<string>();
            foreach (var item in content.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    parts.Add(item.GetString() ?? "");
                    continue;
                }
                if (item.ValueKind != JsonValueKind.Object) continue;
                var type = item.TryGetProperty("type", out var typeElement) &&
                           typeElement.ValueKind == JsonValueKind.String
                    ? typeElement.GetString() ?? ""
                    : "";
                switch (type)
                {
                    case "text":
                        if (item.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                            parts.Add(text.GetString() ?? "");
                        break;
                    case "image":
                    case "audio":
                        var mime = item.TryGetProperty("mimeType", out var mimeElement) &&
                                   mimeElement.ValueKind == JsonValueKind.String
                            ? mimeElement.GetString()
                            : "";
                        parts.Add($"[{type} {(string.IsNullOrEmpty(mime) ? "binaire" : mime)}]");
                        break;
                    case "resource":
                        if (item.TryGetProperty("resource", out var resource) &&
                            resource.ValueKind == JsonValueKind.Object)
                        {
                            if (resource.TryGetProperty("text", out var resourceText) &&
                                resourceText.ValueKind == JsonValueKind.String)
                                parts.Add(resourceText.GetString() ?? "");
                            else if (resource.TryGetProperty("uri", out var uri) &&
                                     uri.ValueKind == JsonValueKind.String)
                                parts.Add(uri.GetString() ?? "");
                            else
                                parts.Add(resource.GetRawText());
                        }
                        break;
                    case "resource_link":
                        if (item.TryGetProperty("uri", out var linkUri) &&
                            linkUri.ValueKind == JsonValueKind.String)
                            parts.Add(linkUri.GetString() ?? "");
                        break;
                    default:
                        parts.Add(item.GetRawText());
                        break;
                }
            }
            if (parts.Count > 0) return string.Join("\n", parts);
        }
        if (result.TryGetProperty("structuredContent", out var structured))
            return structured.GetRawText();
        return result.GetRawText();
    }

    private static string DescribeRpcError(JsonElement error)
    {
        if (error.ValueKind == JsonValueKind.Object)
        {
            var message = error.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                ? m.GetString() ?? ""
                : "";
            var code = error.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number
                ? c.GetRawText()
                : "";
            if (message.Length > 0) return code.Length > 0 ? $"{message} (code {code})" : message;
        }
        return error.GetRawText();
    }

    private void AppendStderr(string line)
    {
        lock (_stderrLock)
        {
            _stderr.Enqueue(line.Length > 500 ? line[..500] : line);
            while (_stderr.Count > 20) _stderr.Dequeue();
        }
    }

    private string StderrSuffix()
    {
        lock (_stderrLock)
        {
            if (_stderr.Count == 0) return "";
            var tail = string.Join(" | ", _stderr.TakeLast(5));
            return " — " + (tail.Length > 500 ? tail[..500] : tail);
        }
    }

    private void FailPending(Exception error)
    {
        foreach (var key in _pending.Keys.ToList())
        {
            if (_pending.TryRemove(key, out var completion))
                completion.TrySetException(error);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try { _stdin?.Close(); } catch { }
        try
        {
            if (_process is { HasExited: false })
                _process.Kill(entireProcessTree: true);
        }
        catch { }
        try
        {
            if (_process is not null)
            {
                using var timeout = new CancellationTokenSource(2000);
                await _process.WaitForExitAsync(timeout.Token);
            }
        }
        catch { }
        FailPending(new McpException("client MCP fermé"));
        try { if (_readTask is not null) await Task.WhenAny(_readTask, Task.Delay(300)); } catch { }
        try { if (_stderrTask is not null) await Task.WhenAny(_stderrTask, Task.Delay(100)); } catch { }
        _process?.Dispose();
        _writeLock.Dispose();
        _cts.Dispose();
    }
}

/// <summary>Modèle de serveur MCP prêt à l'emploi proposé dans les réglages.</summary>
public sealed record McpPresetInfo(
    string Id,
    string Label,
    string Description,
    string Name,
    string Icon,
    string Command,
    List<string> Arguments,
    bool Enabled);

/// <summary>Catalogue des serveurs MCP stdio prêts à l'emploi (commandes uvx/npx résolues).</summary>
public static class McpPresets
{
    public static List<McpPresetInfo> All(IReadOnlyList<McpServerConfig>? saved = null)
    {
        var uvx = FindExecutable("uvx") ?? "uvx";
        var npx = FindExecutable("npx") ?? "npx";
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(home)) home = Environment.GetEnvironmentVariable("HOME") ?? "";
        var braveKey = string.IsNullOrEmpty(home)
            ? "brave.key"
            : Path.Combine(home, ".config", "paul", "brave.key");
        var presets = new List<McpPresetInfo>
        {
            new("fetch", "Fetch — lire une URL",
                "Lit une page ou un fichier en ligne à partir de son URL et le convertit en Markdown. Aucune clé.",
                "fetch", "🌐", uvx, new List<string> { "mcp-server-fetch" }, true),
            new("arxiv", "arXiv — articles scientifiques",
                "Recherche, résumés, téléchargement et lecture d'articles arXiv. Aucune clé.",
                "arxiv", "📄", uvx, new List<string> { "arxiv-mcp-server" }, true),
            new("pubmed", "PubMed — littérature biomédicale",
                "Recherche et notices PubMed via NCBI E-utilities. Aucune clé obligatoire (NCBI_EMAIL/NCBI_API_KEY optionnels).",
                "pubmed", "🩺", uvx, new List<string> { "pubmed-access-mcp" }, true),
            new("ddg", "DuckDuckGo — recherche web",
                "Recherche web et lecture de pages via DuckDuckGo, sans clé API.",
                "ddg", "🔎", uvx, new List<string> { "duckduckgo-mcp-server" }, true),
            new("semantic-scholar", "Semantic Scholar — citations",
                "Recherche d'articles, citations, auteurs et recommandations (clé API optionnelle).",
                "semantic-scholar", "🎓", uvx, new List<string> { "s2-mcp-server" }, true),
            new("brave-search", "Brave Search — web (clé API)",
                "Recherche web Brave ; renseigner le fichier de clé API indiqué (permis 600). Nécessite Node/npx.",
                "brave-search", "💡", npx,
                new List<string>
                {
                    "-y", "@brave/brave-search-mcp-server", "--transport", "stdio",
                    "--brave-api-key-file", braveKey,
                }, true),
        };
        if (saved is not null)
        {
            foreach (var server in saved)
            {
                var name = server.Name?.Trim() ?? "";
                if (name.Length == 0 || string.IsNullOrWhiteSpace(server.Command)) continue;
                var arguments = server.Arguments ?? new List<string>();
                var alreadyDefined = presets.Any(preset =>
                    string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(preset.Command, server.Command, StringComparison.Ordinal) &&
                    preset.Arguments.SequenceEqual(arguments));
                if (alreadyDefined) continue;
                presets.Add(new McpPresetInfo(
                    "saved:" + name,
                    $"{server.Icon ?? "🔌"} {name} — personnalisé",
                    "Serveur MCP personnalisé enregistré : " + server.Command +
                    (arguments.Count > 0 ? " " + string.Join(" ", arguments) : ""),
                    name,
                    string.IsNullOrWhiteSpace(server.Icon) ? "🔌" : server.Icon!,
                    server.Command!,
                    arguments.ToList(),
                    server.Enabled ?? true));
            }
        }
        return presets;
    }

    public static string? FindExecutable(string name)
    {
        var directories = new List<string>();
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        directories.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home))
        {
            directories.Add(Path.Combine(home, ".local", "bin"));
            directories.Add(Path.Combine(home, ".cargo", "bin"));
        }
        directories.AddRange(new[] { "/opt/homebrew/bin", "/usr/local/bin", "/usr/bin", "/bin" });
        foreach (var directory in directories.Distinct())
        {
            try
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
            catch { }
        }
        return null;
    }
}

/// <summary>
/// Gestionnaire des serveurs MCP déclarés dans les réglages de PAUL : un processus par serveur
/// activé, outils mis en cache, appels sérialisés par serveur.
/// </summary>
public sealed class McpManager : IAsyncDisposable
{
    public const int MaxResultChars = 20_000;
    private const int InitializeTimeoutMs = 60_000;
    private const int ListTimeoutMs = 20_000;
    private const int CallTimeoutMs = 60_000;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, McpSession> _sessions = new(StringComparer.OrdinalIgnoreCase);

    private sealed class McpSession
    {
        public McpServerConfig Config { get; init; } = new();
        public McpStdioClient Client { get; init; } = null!;
        public List<McpRemoteTool> Tools { get; init; } = new();
        public string Signature { get; init; } = "";
    }

    private static string Signature(McpServerConfig config)
    {
        return (config.Name ?? "") + "\u001f" + (config.Command ?? "") + "\u001f" +
               string.Join("\u001e", config.Arguments ?? new List<string>());
    }

    private static string CleanName(string value)
    {
        var builder = new StringBuilder();
        foreach (var ch in value)
            builder.Append(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_');
        return builder.ToString();
    }

    public static string ToolFullName(string serverName, string toolName)
    {
        var full = "mcp__" + CleanName(serverName) + "__" + CleanName(toolName);
        return full.Length <= 64 ? full : full[..64];
    }

    private async Task<McpSession> GetSessionAsync(McpServerConfig config, CancellationToken cancellationToken)
    {
        var name = config.Name ?? "mcp";
        var signature = Signature(config);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_sessions.TryGetValue(name, out var existing) &&
                existing.Signature == signature && existing.Client.IsAlive)
                return existing;
            if (existing is not null)
            {
                _sessions.Remove(name);
                await existing.Client.DisposeAsync();
            }
            var client = new McpStdioClient(config);
            try
            {
                await client.InitializeAsync(InitializeTimeoutMs, cancellationToken);
                var tools = await client.ListToolsAsync(ListTimeoutMs, cancellationToken);
                var session = new McpSession
                {
                    Config = config,
                    Client = client,
                    Tools = tools,
                    Signature = signature,
                };
                _sessions[name] = session;
                return session;
            }
            catch
            {
                await client.DisposeAsync();
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(List<McpToolDescriptor> Tools, List<string> Errors)> ListToolsAsync(
        IReadOnlyList<McpServerConfig> configs, CancellationToken cancellationToken)
    {
        var descriptors = new List<McpToolDescriptor>();
        var errors = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var config in configs)
        {
            if (!(config.Enabled ?? true)) continue;
            try
            {
                var session = await GetSessionAsync(config, cancellationToken);
                var serverName = config.Name ?? "mcp";
                foreach (var tool in session.Tools)
                {
                    var fullName = ToolFullName(serverName, tool.Name);
                    if (!seen.Add(fullName)) continue;
                    descriptors.Add(new McpToolDescriptor(
                        serverName, tool.Name, fullName, tool.Description, tool.InputSchema));
                }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                errors.Add($"{config.Name}: {ErrorMessage(error)}");
            }
        }
        return (descriptors, errors);
    }

    public async Task<McpCallResult> CallToolAsync(IReadOnlyList<McpServerConfig> configs, string fullName,
        string argumentsJson, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new McpException("outil MCP manquant");
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
        }
        catch (JsonException error)
        {
            throw new McpException("arguments JSON invalides : " + error.Message);
        }
        using (document)
        {
            var arguments = document.RootElement;
            if (arguments.ValueKind != JsonValueKind.Object)
                throw new McpException("les arguments d'un outil MCP doivent être un objet JSON");
            var failures = new List<string>();
            foreach (var config in configs)
            {
                if (!(config.Enabled ?? true)) continue;
                var serverName = config.Name ?? "mcp";
                try
                {
                    var session = await GetSessionAsync(config, cancellationToken);
                    var tool = session.Tools.FirstOrDefault(item =>
                        ToolFullName(serverName, item.Name) == fullName);
                    if (tool is null) continue;
                    var result = await session.Client.CallToolAsync(tool.Name, arguments.Clone(),
                        CallTimeoutMs, cancellationToken);
                    var text = result.Text;
                    if (text.Length > MaxResultChars) text = text[..MaxResultChars] + "\n… (tronqué)";
                    return new McpCallResult(text, result.IsError);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    failures.Add($"{serverName}: {ErrorMessage(error)}");
                }
            }
            var detail = failures.Count > 0 ? " — " + string.Join(" ; ", failures) : "";
            throw new McpException("outil MCP inconnu : " + fullName + detail);
        }
    }

    public async Task<(string? Error, string ProtocolVersion, string ServerName, List<McpRemoteTool> Tools)>
        TestAsync(McpServerConfig? rawConfig, CancellationToken cancellationToken)
    {
        var config = SettingsStore.NormalizeMcpServer(rawConfig, requireName: false, out var error);
        if (config is null) return (error, "", "", new List<McpRemoteTool>());
        var client = new McpStdioClient(config);
        try
        {
            var init = await client.InitializeAsync(InitializeTimeoutMs, cancellationToken);
            var tools = await client.ListToolsAsync(ListTimeoutMs, cancellationToken);
            return (null, init.ProtocolVersion, init.ServerName, tools);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (ErrorMessage(exception), "", "", new List<McpRemoteTool>());
        }
        finally
        {
            await client.DisposeAsync();
        }
    }

    private static string ErrorMessage(Exception error) =>
        error is McpException ? error.Message : error.GetType().Name + " : " + error.Message;

    public async Task ResetAsync()
    {
        await _gate.WaitAsync();
        List<McpStdioClient> clients;
        try
        {
            clients = _sessions.Values.Select(session => session.Client).ToList();
            _sessions.Clear();
        }
        finally
        {
            _gate.Release();
        }
        foreach (var client in clients) await client.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await ResetAsync();
        _gate.Dispose();
    }
}
#endif
