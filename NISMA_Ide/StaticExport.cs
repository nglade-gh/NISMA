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

        // Exemples = projets de recherche de NetBioDyn_Models qui portent un script .ni.
        var projectRoot = Projects.Folder(root);
        var projectsRoot = Projects.ProjectsFolder(root);
        var projectList = Projects.All(root);
        var examples = new List<object>();
        foreach (var project in projectList.Where(p => p.Script.Length > 0 && !p.Archived)
                     .OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            var scriptPath = Projects.SafePath(Path.Combine(projectsRoot!, project.Id), project.Script);
            if (scriptPath is null || !File.Exists(scriptPath)) continue;
            examples.Add(new { name = project.Id, title = project.Title, project = project.Id, source = File.ReadAllText(scriptPath) });
        }
        WriteJson(Path.Combine(dataDir, "examples.json"), examples);
        var fileTypesPath = Path.Combine(root, "default-filetypes.json");
        if (File.Exists(fileTypesPath)) File.Copy(fileTypesPath, Path.Combine(dataDir, "filetypes.json"), true);
        // En export statique les liens symboliques sont copiés comme fichiers ordinaires :
        // ne pas exposer leur chemin cible (potentiellement privé sur la machine de build).
        var exportedProjects = projectList.Select(project => new
        {
            project.Id,
            project.Title,
            project.Description,
            project.Script,
            project.Archived,
            Files = project.Files.Select(file => new { file.Name, file.Kind, file.Size }).ToList(),
            project.Directories,
            project.Links,
        }).ToList();
        WriteJson(Path.Combine(dataDir, "projects.json"), new { projects = exportedProjects });
        // Fichiers des projets copiés tels quels (l'onglet Projet les lit en relatif).
        if (projectRoot is not null)
        {
            var projectsTarget = Path.Combine(target, "projects");
            if (Directory.Exists(projectsTarget)) Directory.Delete(projectsTarget, true);
            Directory.CreateDirectory(projectsTarget);
            foreach (var project in projectList)
            {
                var source = Projects.ProjectDirectory(root, project);
                if (source is null) continue;
                var destination = Path.Combine(projectsTarget, project.Id);
                Directory.CreateDirectory(destination);
                foreach (var file in project.Files)
                {
                    var from = Projects.SafePath(source, file.Name);
                    var to = Projects.SafePath(destination, file.Name);
                    if (from is null || to is null || !File.Exists(from)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    File.Copy(from, to, true);
                }
            }
        }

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
            backend = false,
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
