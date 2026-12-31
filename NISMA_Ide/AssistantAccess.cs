#if NISMA_ASSISTANT
using System.Text;
using System.Text.Json;

namespace NISMA_Ide;

public static partial class Program
{
    private sealed record AssistantAction(string Name, string? Project, string? Path, bool Confirmed = false, string[]? Files = null);
    private static readonly HashSet<string> Writes = new(StringComparer.Ordinal)
        { "edit_editor", "create_file", "edit_file", "delete_file", "create_folder" };

    private static string ToolName(Dictionary<string,object?> tool) =>
        (string)((Dictionary<string,object?>)tool["function"]!)["name"]!;

    // Un chemin absolu n'est accepté que pour identifier le projet ouvert par l'explorateur.
    // Les chemins fournis par le modèle restent toujours relatifs.
    private static string CheckedPath(string home, string? path, bool project = false)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(home));
        if (root == Path.GetPathRoot(root) || root == Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            || !Directory.Exists(root) || new DirectoryInfo(root).LinkTarget != null)
            throw new IOException("Choisissez un Home dédié aux projets.");
        var rel = path ?? "";
        if (project && Path.IsPathRooted(rel)) rel = Path.GetRelativePath(root, rel).Replace('\\','/');
        if (rel == "" || rel == ".") return root;
        if (Path.IsPathRooted(rel) || rel.Contains('\\') || rel.Contains(':'))
            throw new IOException("Chemin relatif attendu dans le Home.");
        foreach (var part in rel.Split('/'))
        {
            if (part.Length == 0 || part.StartsWith('.') || part.Any(char.IsControl))
                throw new IOException("Chemin interdit.");
            root = Path.Combine(root, part);
            if (new FileInfo(root).LinkTarget != null || new DirectoryInfo(root).LinkTarget != null)
                throw new IOException("Liens symboliques interdits.");
        }
        return root;
    }

    private static bool IsText(string name) => Path.GetExtension(name).ToLowerInvariant() is
        ".ni" or ".nbd2" or ".netbiodyn" or ".paul" or ".md" or ".csv" or ".tsv" or ".txt" or
        ".cpp" or ".cs" or ".h" or ".hpp" or ".csproj" or ".bib" or ".ris" or ".xml" or ".py" or ".r" or ".jl" or ".tex" or ".json";

    private static object ReadHome(string home, AssistantAction action)
    {
        var target = CheckedPath(home, action.Path);
        if (action.Name == "list_home")
        {
            var entries = new DirectoryInfo(target).EnumerateFileSystemInfos()
                .Where(e => !e.Name.StartsWith('.') && e.LinkTarget == null &&
                    (e is DirectoryInfo || Visible(e.Name)))
                .Take(201).Select(e => e.Name + (e is DirectoryInfo ? "/" : "")).ToArray();
            return new { entries = entries.Take(200).Order(), truncated = entries.Length > 200 };
        }
        if (!Visible(target) || !File.Exists(target)) throw new IOException("Fichier texte indisponible.");
        using var reader = new StreamReader(target, Encoding.UTF8, true);
        var buffer = new char[16001];
        var n = reader.ReadBlock(buffer, 0, buffer.Length);
        return new { text = new string(buffer, 0, Math.Min(n, 16000)), truncated = n > 16000 };
    }

    private static async Task<bool> PublicWebAddress(string? arguments, CancellationToken token)
    {
        try
        {
            using var doc = JsonDocument.Parse(arguments ?? "{}");
            if (!doc.RootElement.TryGetProperty("url", out var url) ||
                !Uri.TryCreate(url.GetString(), UriKind.Absolute, out var address) ||
                address.Scheme is not ("http" or "https") || !address.IsDefaultPort ||
                address.IsLoopback || address.UserInfo.Length != 0) return false;
            var addresses = await System.Net.Dns.GetHostAddressesAsync(address.DnsSafeHost, token);
            foreach (var ip in addresses)
            {
                var value = ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
                var b = value.GetAddressBytes();
                if (b.Length == 16 && (b[0] & 0xe0) != 0x20) return false;
                if (b.Length == 4 && (b[0] is 0 or 10 or 127 or >= 224 ||
                    b[0] == 169 && b[1] == 254 || b[0] == 192 && b[1] == 168 ||
                    b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 100 && b[1] is >= 64 and <= 127))
                    return false;
            }
            return addresses.Length != 0;
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or JsonException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    private static bool LocalAssistant(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } ip && System.Net.IPAddress.IsLoopback(ip) &&
        context.Request.Headers.Origin.ToString() == context.Request.Scheme + "://" + context.Request.Host.Value &&
        context.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]";

    private static void MapAssistantAccess(WebApplication app, SettingsStore store, McpManager manager,WorkspaceStore spaces)
    {
        app.MapPost("/api/assistant/action", (AssistantAction action, HttpContext context) =>
        {
            IResult Reject(string message) => Results.Json(new { ok = false, error = message }, statusCode: 403);
            if (!LocalAssistant(context) || string.IsNullOrEmpty(action.Name))
                return Reject("Origine ou outil non autorisé.");
            var name = action.Name;
            bool mcp = name.StartsWith("mcp__", StringComparison.Ordinal);
            if (mcp ? !manager.Connected.Any(t => t.FullName == name) :
                name != "context" && !AssistantTools.Any(t => ToolName(t) == name))
                return Reject("Outil indisponible. Vérifiez le branchement des MCP.");
            var policy=spaces.Get(action.Project);
            if(!Permitted(spaces,policy,name) && name!="context") return Reject("Action bloquée par les autorisations du projet.");
            try
            {
                if (name != "context" && !action.Confirmed && Needs(spaces,policy,name))
                    return Results.Ok(new { ok = true, confirm = true });
                if (name=="read_home") {
                    var path=Relative(store.Home,CheckedPath(store.Home,action.Path));
                    if (!Visible(path) || (!InProject(path,action.Project) && (spaces.Level(policy,"references")==0 || !policy.References.Any(p=>InProject(path,p)))))
                        return Reject("Cochez d’abord ce projet dans l’espace de travail.");
                }
                if (name is "list_home" or "read_home")
                    return Results.Ok(new { ok = true, result = ReadHome(store.Home, action) });
                if (action.Project == null && name is "create_file" or "create_folder" or "delete_file" or "edit_file" or "open_file" or "read_file")
                    return Reject("Aucun projet actif.");
                if (!mcp && action.Project != null)
                {
                    var folder = CheckedPath(store.Home, action.Project, true);
                    if (!Directory.Exists(folder)) return Reject("Projet hors du Home.");
                    if (name == "compile_script" && (policy.Write && spaces.Level(policy,"write")>0))
                    {
                        foreach (var item in action.Files ?? Array.Empty<string>())
                            CheckedPath(folder, item);
                    }
                    if (name == "context")
                    {
                        var files = new List<string>();
                        foreach (var item in (action.Files ?? Array.Empty<string>()).Take(200))
                        {
                            if (string.IsNullOrWhiteSpace(item) || !Visible(item)) continue;
                            try
                            {
                                if (File.Exists(CheckedPath(folder, item))) files.Add(item);
                            }
                            catch (IOException) { /* Ne pas joindre de lien, de chemin externe ni de fichier caché. */ }
                        }
                        return Results.Ok(new { ok = true, files });
                    }
                    if (!string.IsNullOrEmpty(action.Path))
                    {
                        var file = CheckedPath(folder, action.Path.Trim());
                        if (name != "create_folder" && !Visible(file)) return Reject("Format interdit à l’assistant.");
                        if (name == "open_file" && !file.EndsWith(".ni", StringComparison.OrdinalIgnoreCase))
                            return Reject("Seuls les scripts NISMA peuvent être ouverts par l’assistant.");
                    }
                }
                return Results.Ok(new { ok = true, write = (policy.Write && spaces.Level(policy,"write")>0) });
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
                return Reject("Accès refusé. Utilisez un chemin du Home, sans lien symbolique.");
            }
        });
    }
}
#endif
