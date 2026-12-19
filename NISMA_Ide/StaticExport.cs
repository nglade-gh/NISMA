using System.Text.Json;

namespace NISMA_Ide;

/// <summary>
/// Fabrique l'export statique de NISMA : une copie de <c>wwwroot</c>, les données des exemples,
/// de l'aide, des tutoriels et de la « À propos » en JSON, la configuration de session
/// (<c>nisma-config.json</c>) et le bundle du compilateur WASM (<c>_framework/</c>).
/// Le service n'utilise rien de tout cela : c'est le même <c>wwwroot</c> + une couche
/// d'adaptation dans <c>app.js</c>.
/// </summary>
public static class StaticExport
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private sealed record Example(string Name, string Source);

    public static void Export(string targetDirectory, IEnumerable<string> allowedOrigins,
        string contentRoot, string? wasmFrameworkDirectory)
    {
        var target = Path.GetFullPath(targetDirectory);
        var root = Path.GetFullPath(contentRoot);
        var wwwroot = Path.Combine(root, "wwwroot");
        if (!File.Exists(Path.Combine(wwwroot, "index.html")) || !File.Exists(Path.Combine(wwwroot, "app.js")))
            throw new DirectoryNotFoundException($"wwwroot NISMA introuvable sous {root}");

        var repo = Path.GetFullPath(Path.Combine(root, ".."));
        string? framework;
        if (wasmFrameworkDirectory is { Length: > 0 })
        {
            framework = Path.GetFullPath(wasmFrameworkDirectory);
        }
        else
        {
            // Sans --wasm : prendre le bundle publié dans la TFM du SDK courant (ou la plus
            // récente qui possède un dotnet.js), pas un chemin net8.0 codé en dur.
            var release = Path.Combine(repo, "NISMA_Wasm", "bin", "Release");
            framework = Directory.Exists(release)
                ? Directory.EnumerateDirectories(release, "net*")
                    .OrderByDescending(directory => directory, StringComparer.Ordinal)
                    .Select(directory => Path.Combine(directory, "browser-wasm", "AppBundle", "_framework"))
                    .FirstOrDefault(candidate => File.Exists(Path.Combine(candidate, "dotnet.js")))
                : null;
        }
        if (framework is null || !File.Exists(Path.Combine(framework, "dotnet.js")))
            throw new DirectoryNotFoundException(
                $"bundle WASM introuvable sous {Path.Combine(repo, "NISMA_Wasm", "bin", "Release")} " +
                "— lancer d'abord dotnet publish NISMA_Wasm/NISMA_Wasm.csproj -c Release");

        Directory.CreateDirectory(target);
        // Seuls les deux dossiers que l'export régénère sont nettoyés ; le reste du dossier
        // cible est écrit par-dessus (ne jamais pointer vers un dossier qui ne lui appartient pas).
        foreach (var generated in new[] { "data", "_framework" })
        {
            var stale = Path.Combine(target, generated);
            if (Directory.Exists(stale)) Directory.Delete(stale, true);
        }
        CopyDirectory(wwwroot, target);
        CopyDirectory(framework, Path.Combine(target, "_framework"));

        var dataDir = Path.Combine(target, "data");
        Directory.CreateDirectory(dataDir);

        var scripts = Path.Combine(repo, "scripts");
        var examples = Directory.Exists(scripts)
            ? Directory.EnumerateFiles(scripts, "*.ni")
                .OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => new Example(Path.GetFileNameWithoutExtension(path), File.ReadAllText(path)))
                .ToList()
            : new List<Example>();
        WriteJson(Path.Combine(dataDir, "examples.json"), examples);

        WriteJson(Path.Combine(dataDir, "help.json"), new
        {
            topics = Documentation.Help(root).Select(topic => new { id = topic.Id, title = topic.Title, html = topic.Html }),
        });

        var tutorialSummaries = Documentation.Tutorials(root);
        WriteJson(Path.Combine(dataDir, "tutorials.json"), new
        {
            tutorials = tutorialSummaries.Select(item => new
            {
                id = item.Id, title = item.Title, summary = item.Summary, models = item.Steps,
            }),
        });
        var tutorialsDir = Path.Combine(dataDir, "tutorials");
        Directory.CreateDirectory(tutorialsDir);
        foreach (var item in tutorialSummaries)
        {
            var html = Documentation.Tutorial(root, item.Id);
            if (html is not null) WriteJson(Path.Combine(tutorialsDir, item.Id + ".json"), new { id = item.Id, html });
        }

        var info = About.Get();
        var about = new
        {
            name = info.Name, author = info.Author, version = info.Version,
            commit = info.Commit, repository = info.Repository,
        };
        WriteJson(Path.Combine(dataDir, "about.json"), about);

        var origins = allowedOrigins
            .Select(NormalizeOrigin)
            .Where(origin => origin.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(origin => origin, StringComparer.Ordinal)
            .ToList();
        WriteJson(Path.Combine(target, "nisma-config.json"), new
        {
            mode = "static",
            allowedReturnOrigins = origins,
            about,
        });
    }

    private static string NormalizeOrigin(string value) => (value ?? "").Trim().TrimEnd('/');

    private static void WriteJson(string path, object value) =>
        File.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions));

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        foreach (var directory in Directory.EnumerateDirectories(source))
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
    }
}
