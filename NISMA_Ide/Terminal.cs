using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NISMA_Ide;

#if NISMA_ASSISTANT
/// <summary>Demande d'exécution d'une commande dans le terminal local du projet.</summary>
public sealed record TerminalRunRequest(string? Project, string? Path, string? Command);

/// <summary>Fermeture d'une session de terminal.</summary>
public sealed record TerminalCloseRequest(string? Project, string? Path);

/// <summary>
/// Session de terminal PTY attachée à une WebSocket. Le pont Python (pty_bridge.py) fournit le
/// pseudo-terminal et relaie la sortie brute ; la session survit tant que la WebSocket reste
/// ouverte (le masquage de l'interface ne la ferme pas).
/// </summary>
public sealed class TerminalSession : IAsyncDisposable
{
    private const int MaxHistoryBytes = 200_000;
    private readonly string _key;
    private readonly string _cwd;
    private readonly string _bridgePath;
    private readonly ILogger? _logger;
    private readonly int _cols;
    private readonly int _rows;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly SemaphoreSlim _socketLock = new(1, 1);
    private readonly object _historyLock = new();
    private readonly Queue<byte[]> _history = new();
    private int _historyBytes;
    private Process? _process;
    private StreamWriter? _stdin;
    private Stream? _stdout;
    private WebSocket? _socket;
    private Task? _readTask;
    private Task? _stderrTask;
    private bool _disposed;

    public TerminalSession(string key, string cwd, string bridgePath, int cols, int rows, ILogger? logger)
    {
        _key = key;
        _cwd = cwd;
        _bridgePath = bridgePath;
        _cols = cols;
        _rows = rows;
        _logger = logger;
    }

    public bool IsAlive => !_disposed && _process is { HasExited: false };

    public static string FindPythonForBridge()
    {
        var configured = Environment.GetEnvironmentVariable("PAUL_PYTHON");
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        foreach (var name in new[] { "python3", "python" })
        {
            var found = McpPresets.FindExecutable(name);
            if (!string.IsNullOrEmpty(found)) return found;
        }
        return "python3";
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_bridgePath))
            throw new InvalidOperationException("pont PTY introuvable : " + _bridgePath);
        var info = new ProcessStartInfo
        {
            FileName = FindPythonForBridge(),
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add(_bridgePath);
        info.ArgumentList.Add("--cwd");
        info.ArgumentList.Add(_cwd);
        info.ArgumentList.Add("--cols");
        info.ArgumentList.Add(_cols.ToString());
        info.ArgumentList.Add("--rows");
        info.ArgumentList.Add(_rows.ToString());
        try
        {
            var process = new Process { StartInfo = info, EnableRaisingEvents = true };
            if (!process.Start()) throw new InvalidOperationException("lancement du terminal impossible");
            _process = process;
            _stdin = new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false));
            _stdin.AutoFlush = true;
            _stdout = process.StandardOutput.BaseStream;
            _stderrTask = Task.Run(ReadStderrAsync);
            _readTask = Task.Run(ReadOutputAsync);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw new InvalidOperationException("lancement du terminal impossible : " + error.Message);
        }
        await Task.CompletedTask;
    }

    private async Task ReadStderrAsync()
    {
        try
        {
            var reader = _process?.StandardError;
            if (reader is null) return;
            while (!_cts.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(_cts.Token);
                if (line is null) break;
                if (line.Length > 0) _logger?.LogDebug("terminal {Key} stderr : {Line}", _key, line);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
    }

    private void AppendHistory(byte[] chunk)
    {
        lock (_historyLock)
        {
            _history.Enqueue(chunk);
            _historyBytes += chunk.Length;
            while (_historyBytes > MaxHistoryBytes && _history.Count > 1)
            {
                var removed = _history.Dequeue();
                _historyBytes -= removed.Length;
            }
        }
    }

    private async Task ReadOutputAsync()
    {
        var buffer = new byte[32768];
        try
        {
            while (!_cts.IsCancellationRequested && _stdout is not null)
            {
                int read;
                try
                {
                    read = await _stdout.ReadAsync(buffer.AsMemory(0, buffer.Length), _cts.Token);
                }
                catch (OperationCanceledException) { break; }
                catch (IOException) { break; }
                if (read <= 0) break;
                var chunk = new byte[read];
                Array.Copy(buffer, chunk, read);
                AppendHistory(chunk);
                await SendBinaryAsync(chunk, _cts.Token);
            }
        }
        finally
        {
            if (!_disposed)
            {
                int exitCode = -1;
                try
                {
                    if (_process is not null)
                    {
                        using var wait = new CancellationTokenSource(1500);
                        await _process.WaitForExitAsync(wait.Token);
                        exitCode = _process.ExitCode;
                    }
                }
                catch { }
                await SendExitAsync(exitCode);
            }
        }
    }

    private async Task SendBinaryAsync(byte[] data, CancellationToken cancellationToken)
    {
        WebSocket? socket;
        await _socketLock.WaitAsync(cancellationToken);
        try
        {
            socket = _socket;
            if (socket is null || socket.State != WebSocketState.Open) return;
            await socket.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, cancellationToken);
        }
        catch (Exception) { /* socket fermé */ }
        finally
        {
            _socketLock.Release();
        }
    }

    private async Task SendExitAsync(int exitCode)
    {
        await SendTextAsync(JsonSerializer.Serialize(new { type = "exit", code = exitCode }));
    }

    private async Task SendTextAsync(string text)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        await _socketLock.WaitAsync();
        try
        {
            var socket = _socket;
            if (socket is null || socket.State != WebSocketState.Open) return;
            await socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        catch (Exception) { }
        finally
        {
            _socketLock.Release();
        }
    }

    private async Task WriteBridgeLineAsync(string line)
    {
        await _writeLock.WaitAsync(_cts.Token);
        try
        {
            if (_stdin is null) return;
            await _stdin.WriteLineAsync(line);
            await _stdin.FlushAsync();
        }
        catch (Exception) { /* processus terminé */ }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task HandleClientMessageAsync(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            var type = root.TryGetProperty("type", out var typeElement) &&
                       typeElement.ValueKind == JsonValueKind.String
                ? typeElement.GetString() ?? ""
                : "";
            if (type == "input")
            {
                var data = root.TryGetProperty("data", out var dataElement) &&
                           dataElement.ValueKind == JsonValueKind.String
                    ? dataElement.GetString() ?? ""
                    : "";
                if (data.Length == 0) return;
                var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["type"] = "input",
                    ["data"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(data)),
                });
                await WriteBridgeLineAsync(payload);
            }
            else if (type == "resize")
            {
                var cols = ReadInt(root, "cols", 120);
                var rows = ReadInt(root, "rows", 30);
                cols = Math.Clamp(cols, 20, 500);
                rows = Math.Clamp(rows, 5, 200);
                var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["type"] = "resize",
                    ["cols"] = cols,
                    ["rows"] = rows,
                });
                await WriteBridgeLineAsync(payload);
            }
            else if (type == "ping")
            {
                await SendTextAsync(JsonSerializer.Serialize(new { type = "pong" }));
            }
        }
        catch (JsonException) { }
    }

    private static int ReadInt(JsonElement root, string name, int fallback)
    {
        if (!root.TryGetProperty(name, out var element)) return fallback;
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var value)) return value;
        if (element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), out value)) return value;
        return fallback;
    }

    public async Task AttachAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        await _socketLock.WaitAsync(cancellationToken);
        try
        {
            var previous = _socket;
            _socket = socket;
            if (previous is not null && previous != socket)
            {
                try { await previous.CloseAsync(WebSocketCloseStatus.NormalClosure, "remplacé", CancellationToken.None); }
                catch { }
            }
        }
        finally
        {
            _socketLock.Release();
        }

        // Rejoue le tampon récent pour qu'un terminal réaffiché ou rechargé retrouve son écran.
        List<byte[]> snapshot;
        lock (_historyLock) snapshot = _history.ToList();
        foreach (var chunk in snapshot)
            await SendBinaryAsync(chunk, cancellationToken);

        var buffer = new byte[8192];
        using var message = new MemoryStream();
        try
        {
            while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close) break;
                message.Write(buffer, 0, result.Count);
                if (!result.EndOfMessage) continue;
                var text = Encoding.UTF8.GetString(message.ToArray());
                message.SetLength(0);
                if (result.MessageType == WebSocketMessageType.Text)
                    await HandleClientMessageAsync(text);
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        finally
        {
            var wasCurrent = false;
            await _socketLock.WaitAsync();
            try
            {
                if (_socket == socket)
                {
                    _socket = null;
                    wasCurrent = true;
                }
            }
            finally { _socketLock.Release(); }
            // Un socket remplacé par une nouvelle connexion ne doit pas tuer la session ;
            // seul le socket courant qui se ferme termine le terminal.
            if (wasCurrent) await DisposeAsync();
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
                using var timeout = new CancellationTokenSource(1500);
                await _process.WaitForExitAsync(timeout.Token);
            }
        }
        catch { }
        try
        {
            var socket = _socket;
            if (socket is not null && socket.State == WebSocketState.Open)
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "terminal fermé", CancellationToken.None);
        }
        catch { }
        try { if (_readTask is not null) await Task.WhenAny(_readTask, Task.Delay(300)); } catch { }
        try { if (_stderrTask is not null) await Task.WhenAny(_stderrTask, Task.Delay(200)); } catch { }
        _process?.Dispose();
        _cts.Dispose();
        _writeLock.Dispose();
        _socketLock.Dispose();
    }

    public static string CleanOutput(string raw)
    {
        var text = Regex.Replace(raw, @"\x1B\[[0-9;?]*[ -/]*[@-~]", "");
        text = Regex.Replace(text, @"\x1B\][^\x07]*\x07", "");
        text = text.Replace("\r\n", "\n").Replace("\r", "");
        return text;
    }
}

/// <summary>Gestionnaire des sessions PTY par projet et exécuteur ponctuel pour l'assistant.</summary>
public sealed class TerminalManager : IAsyncDisposable
{
    private readonly string _contentRoot;
    private readonly string _bridgePath;
    private readonly ILogger? _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, TerminalSession> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public TerminalManager(string contentRoot, ILogger? logger = null)
    {
        _contentRoot = contentRoot;
        _logger = logger;
        _bridgePath = Path.Combine(contentRoot, "pty_bridge.py");
    }

    public async Task<TerminalSession> GetOrCreateAsync(string key, string cwd, int cols, int rows,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_sessions.TryGetValue(key, out var existing) && existing.IsAlive)
                return existing;
            if (existing is not null)
            {
                _sessions.Remove(key);
                await existing.DisposeAsync();
            }
            var session = new TerminalSession(key, cwd, _bridgePath, cols, rows, _logger);
            await session.StartAsync(cancellationToken);
            _sessions[key] = session;
            return session;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task CloseAsync(string key)
    {
        TerminalSession? session;
        await _gate.WaitAsync();
        try
        {
            _sessions.Remove(key, out session);
        }
        finally
        {
            _gate.Release();
        }
        if (session is not null) await session.DisposeAsync();
    }

    public async Task<(int ExitCode, string Output, bool TimedOut)> RunCommandAsync(string cwd, string command,
        int timeoutMs, CancellationToken cancellationToken)
    {
        if (!File.Exists(_bridgePath))
            throw new InvalidOperationException("pont PTY introuvable");
        var python = TerminalSession.FindPythonForBridge();
        var info = new ProcessStartInfo
        {
            FileName = python,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add(_bridgePath);
        info.ArgumentList.Add("--cwd");
        info.ArgumentList.Add(cwd);
        info.ArgumentList.Add("--command");
        info.ArgumentList.Add(command);
        using var process = new Process { StartInfo = info };
        try
        {
            if (!process.Start()) throw new InvalidOperationException("lancement de la commande impossible");
        }
        catch (Exception error)
        {
            throw new InvalidOperationException("lancement de la commande impossible : " + error.Message);
        }
        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMs);
        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            timedOut = !cancellationToken.IsCancellationRequested;
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        }
        string stdout = "";
        string stderr = "";
        try { stdout = await stdoutTask; } catch { }
        try { stderr = await stderrTask; } catch { }
        var output = TerminalSession.CleanOutput(stdout);
        var cleanError = TerminalSession.CleanOutput(stderr);
        if (cleanError.Length > 0) output = output.Length > 0 ? output + "\n" + cleanError : cleanError;
        if (output.Length > 20_000) output = output[..20_000] + "\n… (tronqué)";
        var exitCode = 0;
        try { exitCode = process.HasExited ? process.ExitCode : -1; } catch { }
        return (exitCode, output, timedOut);
    }

    public async ValueTask DisposeAsync()
    {
        List<TerminalSession> sessions;
        await _gate.WaitAsync();
        try
        {
            sessions = _sessions.Values.ToList();
            _sessions.Clear();
        }
        finally
        {
            _gate.Release();
        }
        foreach (var session in sessions) await session.DisposeAsync();
        _gate.Dispose();
    }
}

/// <summary>Routes locales du terminal : WebSocket PTY, exécution ponctuelle pour l'assistant.</summary>
public static class TerminalEndpoints
{
    internal static void Map(WebApplication app, TerminalManager manager, SettingsStore settings, string contentRoot, WorkspaceStore spaces)
    {
        app.Map("/api/terminal/ws", async (HttpContext context) =>
        {
            if (!IsLocalRequest(context) || !OriginAllowed(context))
            {
                context.Response.StatusCode = 403;
                await context.Response.WriteAsync("terminal local uniquement");
                return;
            }
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = 400;
                await context.Response.WriteAsync("WebSocket attendu");
                return;
            }
            var projectId = context.Request.Query["project"].ToString();
            var projectPath = context.Request.Query["path"].ToString();
            var key = string.IsNullOrWhiteSpace(projectId)
                ? (string.IsNullOrWhiteSpace(projectPath) ? "home" : "path:" + projectPath.Trim())
                : projectId.Trim();
            var cwd = ResolveCwd(projectId, projectPath, settings, contentRoot);
            if(!spaces.CanUseShell(cwd)){context.Response.StatusCode=403;return;}
            var cols = ParseInt(context.Request.Query["cols"], 120, 20, 500);
            var rows = ParseInt(context.Request.Query["rows"], 30, 5, 200);
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            TerminalSession session;
            try
            {
                session = await manager.GetOrCreateAsync(key, cwd, cols, rows, context.RequestAborted);
            }
            catch (Exception error)
            {
                await socket.CloseAsync(WebSocketCloseStatus.InternalServerError,
                    "terminal indisponible : " + error.Message, CancellationToken.None);
                return;
            }
            await session.AttachAsync(socket, context.RequestAborted);
        });

        app.MapPost("/api/terminal/run", async (HttpContext context) =>
        {
            if (!IsLocalRequest(context) || !OriginAllowed(context))
                return Results.Json(new { ok = false, error = "terminal local uniquement" }, statusCode: 403);
            if (context.Request.ContentLength is > 100_000)
                return Results.Json(new { ok = false, error = "requête trop volumineuse" }, statusCode: 413);
            TerminalRunRequest? request;
            try
            {
                var body = await new StreamReader(context.Request.Body, Encoding.UTF8)
                    .ReadToEndAsync(context.RequestAborted);
                request = JsonSerializer.Deserialize<TerminalRunRequest>(body,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException)
            {
                return Results.Json(new { ok = false, error = "JSON invalide" }, statusCode: 400);
            }
            if (request is null || string.IsNullOrWhiteSpace(request.Command))
                return Results.Json(new { ok = false, error = "commande manquante" }, statusCode: 400);
            if (request.Command.Length > 20_000)
                return Results.Json(new { ok = false, error = "commande trop longue" }, statusCode: 400);
            var cwd = ResolveCwd(request.Project, request.Path, settings, contentRoot);
            if(!spaces.CanUseShell(cwd))return Results.Json(new{ok=false,error="Shell système désactivé."},statusCode:403);
            try
            {
                var (exitCode, output, timedOut) = await manager.RunCommandAsync(cwd, request.Command,
                    30_000, context.RequestAborted);
                if (timedOut)
                    return Results.Json(new { ok = false, error = "délai dépassé (30 s)", output }, statusCode: 408);
                return Results.Ok(new { ok = true, exitCode, output });
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                return Results.Json(new { ok = false, error = error.Message }, statusCode: 400);
            }
        });

        app.MapPost("/api/terminal/close", async (HttpContext context) =>
        {
            if (!IsLocalRequest(context) || !OriginAllowed(context))
                return Results.Json(new { ok = false, error = "terminal local uniquement" }, statusCode: 403);
            var body = await new StreamReader(context.Request.Body, Encoding.UTF8)
                .ReadToEndAsync(context.RequestAborted);
            string? projectId = null;
            string? projectPath = null;
            try
            {
                var request = JsonSerializer.Deserialize<TerminalCloseRequest>(body,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                projectId = request?.Project;
                projectPath = request?.Path;
            }
            catch (JsonException)
            {
                return Results.Json(new { ok = false, error = "JSON invalide" }, statusCode: 400);
            }
            var closeKey = string.IsNullOrWhiteSpace(projectId)
                ? (string.IsNullOrWhiteSpace(projectPath) ? "home" : "path:" + projectPath!.Trim())
                : projectId!.Trim();
            await manager.CloseAsync(closeKey);
            return Results.Ok(new { ok = true });
        });
    }

    private static bool IsLocalRequest(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address is null) return false;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return IPAddress.IsLoopback(address);
    }

    private static bool OriginAllowed(HttpContext context)
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin)) return true;
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
        if (uri.Host is "localhost" or "127.0.0.1" or "::1" or "[::1]") return true;
        return string.Equals(uri.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }

    private static int ParseInt(string? raw, int fallback, int minimum, int maximum)
    {
        return int.TryParse(raw, out var value) ? Math.Clamp(value, minimum, maximum) : fallback;
    }

    private static string ResolveCwd(string? projectId, string? projectPath, SettingsStore settings,
        string contentRoot)
    {
        // 1. Projet ouvert dans le home PAUL : le chemin relatif (ou absolu) a été validé par
        //    HomeBrowser.Folder (descripteur <Projet>.paul présent) ; c'est la racine du projet.
        var relative = projectPath?.Trim() ?? "";
        if (relative.Length > 0)
        {
            try
            {
                var homeRoot = Path.GetFullPath(settings.Home);
                var candidate = Path.IsPathRooted(relative)
                    ? Path.GetFullPath(relative)
                    : Path.GetFullPath(Path.Combine(homeRoot, relative));
                var insideHome = candidate == homeRoot ||
                    candidate.StartsWith(homeRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal);
                if ((insideHome || Path.IsPathRooted(relative)) && Directory.Exists(candidate) &&
                    Directory.EnumerateFiles(candidate, "*" + Projects.DescriptorExtension).Any())
                    return candidate;
            }
            catch (Exception) { /* chemin invalide : repli sur l'identifiant */ }
        }
        // 2. Projet du dépôt (Projects/ ou Old_Models/), retrouvé par identifiant.
        var id = projectId?.Trim() ?? "";
        if (id.Length > 0)
        {
            var project = Projects.Find(contentRoot, id);
            if (project is not null)
            {
                var directory = Projects.ProjectDirectory(contentRoot, project);
                if (directory is not null && Directory.Exists(directory)) return Path.GetFullPath(directory);
            }
        }
        var home = settings.Home;
        if (!string.IsNullOrWhiteSpace(home) && Directory.Exists(home)) return Path.GetFullPath(home);
        return Path.GetFullPath(contentRoot);
    }
}
#endif
