#if NISMA_ASSISTANT
using System.Text.Json;
using System.Text.Json.Serialization;
namespace NISMA_Ide;

// Les préférences sont stockées à côté des réglages, jamais dans le dépôt partagé.
public sealed class SpaceOptions
{
    public string Profile { get; set; } = "research";
    public string[] References { get; set; } = [];
    public string[] DisabledMcp { get; set; } = [];
    public string[] Documents { get; set; } = [];
    public string Context { get; set; } = "script";
    public string Terminal { get; set; } = "scientific";
    public bool SystemShell { get; set; }
    public bool Write { get; set; }
    public string Confirmation { get; set; } = "critical";
    public Dictionary<string,string> Overrides { get; set; } = new();
}

internal sealed class WorkspaceStore
{
    internal static readonly string[] Profiles = ["student","teacher","research","expert"];
    // 0 interdit, 1 avec validation, 2 autorisé. Les limites de portée restent prioritaires.
    internal static readonly Dictionary<string,string> Matrix = new() {
        ["chat"]="2222", ["read"]="2222", ["suggest"]="2222", ["write"]="0112",
        ["compile"]="2222", ["simulate"]="1222", ["literature"]="1222",
        ["download"]="0112", ["references"]="0112", ["terminal"]="0012",
        ["mcp"]="0011", ["system"]="0011", ["localModel"]="2222",
        ["git"]="0112", ["remove"]="0111", ["web"]="0112"
    };
    public Dictionary<string,string> Rules { get; set; } = new(Matrix);
    public bool CanUseShell(string folder)
    {
        var policy=Get(Path.GetRelativePath(settings.Home,folder).Replace('\\','/'));
        return policy.Terminal=="expert" && policy.SystemShell && Level(policy,"system")!=0 && Level(policy,"terminal")!=0;
    }
    public Dictionary<string,SpaceOptions> Spaces { get; set; } = new();
    private readonly object gate = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly SettingsStore settings;
    private readonly string file;
    public WorkspaceStore(SettingsStore store)
    {
        settings = store;
        file = store.FilePath + ".workspaces.json";
        if (!File.Exists(file)) return;
        try {
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        Spaces = doc.RootElement.GetProperty("spaces").Deserialize<Dictionary<string,SpaceOptions>>(Json) ?? new();
        foreach (var kv in doc.RootElement.GetProperty("rules").Deserialize<Dictionary<string,string>>(Json) ?? new())
            if (Matrix.ContainsKey(kv.Key) && Valid(kv.Value)) Rules[kv.Key] = kv.Value;
        } catch(Exception e) when(e is IOException or JsonException or KeyNotFoundException or InvalidOperationException) {
            Console.Error.WriteLine("Préférences des espaces illisibles. Retour aux valeurs par défaut.");
            Spaces=new(); Rules=new(Matrix);
        }
    }
    private static bool Valid(string s) => s?.Length == Profiles.Length && s.All(c => "012".Contains(c));
    string Key(string? project) => settings.Home + "|" + (project ?? "");
    public SpaceOptions Get(string? project)
    {
        lock (gate) return Spaces.GetValueOrDefault(Key(project)) ??
            new SpaceOptions();
    }
    public int Level(SpaceOptions space, string permission)
    {
        var index = Array.IndexOf(Profiles, space.Profile);
        if (index < 0 || !Rules.TryGetValue(permission, out var row)) return 0;
        return space.Overrides.TryGetValue(permission, out var value) && value.Length == 1 &&
            "012".Contains(value) ? value[0]-'0' : row[index]-'0';
    }
    public void Save(string? project, SpaceOptions? value, Dictionary<string,string>? rules)
    {
        lock (gate)
        {
            var next = new Dictionary<string,SpaceOptions>(Spaces);
            if (value != null)
            {
                if (!Profiles.Contains(value.Profile) || value.Terminal is not ("teaching" or "scientific" or "expert")
                    || value.Confirmation is not ("all" or "critical" or "none")
                    || value.Context is not ("selection" or "script" or "files")
                    || value.Overrides == null || value.Overrides.Any(o => !Matrix.ContainsKey(o.Key) || o.Value is not ("0" or "1" or "2"))
                    || value.DisabledMcp is not {Length: <= 128} || value.DisabledMcp.Any(string.IsNullOrWhiteSpace)
                    || value.References is not { Length: <= 48 } || value.Documents is not { Length: <= 60 })
                    throw new IOException("Préférences invalides.");
                if (string.IsNullOrEmpty(project) || value.Terminal != "expert" || Level(value,"system")==0 || Level(value,"terminal")==0)
                    value.SystemShell=false;
                next[Key(project)] = value;
            }
            if (rules != null && (rules.Count != Matrix.Count || rules.Any(k => !Matrix.ContainsKey(k.Key) || !Valid(k.Value))))
                throw new IOException("Profil invalide.");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temp = file + "."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new {spaces=next,rules=rules ?? Rules},Json));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp,UnixFileMode.UserRead|UnixFileMode.UserWrite);
            File.Move(temp,file,true);
            Spaces = next;
            if (rules != null) Rules = rules;
        }
    }
}

public static partial class Program
{
    private sealed record SpaceRequest(string? Project, SpaceOptions? Options = null,
        Dictionary<string,string>? Rules = null, bool Browse=false);
    private static readonly HashSet<string> SecretNames = new(StringComparer.OrdinalIgnoreCase)
        { "credentials.json","settings.json","paul.config.json","secrets.json","auth.json","tokens.json","appsettings.json" };

    private static bool Visible(string name) =>
        !SecretNames.Contains(Path.GetFileName(name)) && IsText(name);
    private static string Relative(string root, string target) =>
        Path.GetRelativePath(root,target).Replace('\\','/');
    private static bool InProject(string path,string? project) =>
        !string.IsNullOrEmpty(project) && (path==project || path.StartsWith(project+"/",StringComparison.Ordinal));

    private static IEnumerable<string> Folders(string home)
    {
        var queue = new Queue<(string dir,int level)>();
        queue.Enqueue((CheckedPath(home,""),0));
        int seen=0;
        while(queue.TryDequeue(out var item) && ++seen<=2500)
        {
            var files = new DirectoryInfo(item.dir).EnumerateFileSystemInfos("*",new EnumerationOptions {
                IgnoreInaccessible=true, AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden
            }).Where(f=> !f.Name.StartsWith('.') && f.LinkTarget==null).Take(2048).ToList();
            if(files.Any(f=> f is FileInfo && (f.Extension==".paul" || f.Extension==".ni" || f.Extension==".nbd2" || f.Extension==".netbiodyn" ||
                f.Name==Path.GetFileName(item.dir)+".xml")))
                yield return Relative(home,item.dir);
            if(item.level < 6)
                foreach(var f in files.OfType<DirectoryInfo>().Where(x=>x.Name is not ("bin" or "obj" or "node_modules")))
                    queue.Enqueue((f.FullName,item.level+1));
        }
    }

    private static IEnumerable<string> VisibleFiles(string home,string folder)
    {
        var dir = CheckedPath(home,folder);
        if(!Directory.Exists(dir)) return [];
        return Directory.EnumerateFiles(dir,"*",new EnumerationOptions {
            RecurseSubdirectories=true, MaxRecursionDepth=6, IgnoreInaccessible=true,
            AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden
        }).Select(f=>Relative(home,f)).Where(f=>Visible(f) && !f.Split('/').Any(p=>p.StartsWith('.')))
          .Take(400).Order();
    }

    private static void MapSpaces(WebApplication app, SettingsStore store, WorkspaceStore spaces)
    {
        app.MapPost("/api/workspace", (SpaceRequest req,HttpContext http) =>
        {
            if (!LocalAssistant(http)) return Results.StatusCode(403);
            try
            {
                if (!string.IsNullOrEmpty(req.Project)) CheckedPath(store.Home,req.Project,true);
                if (req.Options != null)
                {
                    foreach(var path in req.Options.References.Concat(req.Options.Documents))
                        if(path is "" or ".") throw new IOException(); else CheckedPath(store.Home,path);
                    foreach(var file in req.Options.Documents)
                        if (!Visible(file) || (!InProject(file,req.Project) &&
                            !req.Options.References.Any(p=>InProject(file,p)))) throw new IOException();
                }
                if(req.Options!=null || req.Rules!=null) spaces.Save(req.Project,req.Options,req.Rules);
                var options=spaces.Get(req.Project);
                var projects=req.Browse ? Folders(store.Home).Order().ToArray() : [];
                var files=req.Browse ? projects.Concat(new[]{req.Project}).Where(p=>!string.IsNullOrEmpty(p))
                    .Select(p=>p!).Distinct().Where(p=>p==req.Project || options.References.Contains(p))
                    .ToDictionary(p=>p,p=>VisibleFiles(store.Home,p).ToArray()) : null;
                return Results.Ok(new {ok=true, options, rules=spaces.Rules, defaults=WorkspaceStore.Matrix,
                    projects, files, servers=store.SavedMcpServers.Select(m=>m.Name).ToArray(),
                    home=Path.GetFileName(store.Home), homeId=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(store.Home)))[..16]});
            }
            catch(Exception e) when(e is IOException or ArgumentException or UnauthorizedAccessException)
            { return Results.BadRequest(new { ok=false,error="Espace invalide ou inaccessible dans le Home." }); }
        });
        MapProjectOperations(app,store,spaces);
    }

    private static string McpPermission(string name)
    {
        if(name.EndsWith("__run",StringComparison.Ordinal)) return "terminal";
        if(name.EndsWith("__read_text") || name.EndsWith("__list_folder")) return "system";
        if(name.EndsWith("__fetch") || name.EndsWith("__fetch_content") || name.Contains("__fetch__") || name.Contains("__ddg") || name.Contains("__brave") ||
           name.Contains("__github") || name.Contains("__gitlab")) return "web";
        return "literature";
    }

    private static string Permission(string name) => name switch {
        "suggest_editor" => "suggest", "list_home" => "read", "read_home" => "read",
        "compile_script" => "compile", "delete_file" => "remove",
        "edit_file" or "create_file" or "edit_editor" or "create_folder" => "write",
        "git_commit" or "git_status" => "git", "terminal_run" => "terminal",
        _ when name.StartsWith("mcp__") => McpPermission(name),
        _ => "read"
    };

    private static bool Permitted(WorkspaceStore store,SpaceOptions policy,string name)
    {
        if (store.Level(policy,Permission(name))==0) return false;
        if (store.Level(policy,"read")==0 && (name.StartsWith("git_") || Writes.Contains(name) || name=="terminal_run")) return false;
        if ((Writes.Contains(name) || name=="git_commit") && (!policy.Write || store.Level(policy,"write")==0))
            return false;
        if(name.StartsWith("mcp__") && (store.Level(policy,"mcp")==0 ||
                policy.DisabledMcp.Any(id=>name.StartsWith("mcp__"+id+"__",StringComparison.Ordinal))))return false;
        if(name.EndsWith("__run") && store.Level(policy,"simulate")==0)return false;
        if((name.EndsWith("__fetch")||name.EndsWith("__fetch_content")) && store.Level(policy,"download")==0)return false;
        if(name is "edit_editor" or "edit_file" && store.Level(policy,"suggest")==0)return false;
        if(name is "compile_script" or "read_home" or "open_file" or "read_file" && store.Level(policy,"read")==0)return false;
        if(Permission(name)=="terminal" && (policy.Terminal=="teaching" || !policy.Write || store.Level(policy,"write")==0)) return false;
        if(name=="terminal_run" && policy.SystemShell && store.Level(policy,"system")==0)return false;
        return true;
    }
    private static bool Needs(WorkspaceStore store, SpaceOptions p, string name)
    {
        if(p.Confirmation=="all") return true;
        if(p.Confirmation=="none") return false;
        if(name.StartsWith("mcp__"))return store.Level(p,Permission(name))==1 ||
            Permission(name) is "terminal" or "system" or "web" || store.Level(p,"mcp")==1;
        return store.Level(p,Permission(name))==1 ||
            name is "read_home" or "edit_file" or "delete_file" or "git_commit" or "terminal_run" ||
            (name=="compile_script" && p.Write);
    }
}
#endif
