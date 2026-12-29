using System.Globalization;
using System.Xml.Linq;

namespace NISMA_Ide;

/// <summary>Fichier joint d'un projet de recherche (nom, nature, taille).</summary>
public sealed record ProjectFileInfo(string Name, string Kind, long Size);

/// <summary>
/// Projet de recherche NISMA : un dossier de `NetBioDyn_Models/` décrit par `&lt;Id&gt;.xml`
/// (titre, description, script .ni, fichiers associés). Les modèles non portables sont rangés
/// sous `NetBioDyn_Models/Old_Models/` et marqués <c>Archived</c>.
/// </summary>
public sealed record ProjectInfo(
    string Id, string Title, string Description, string Script, bool Archived,
    IReadOnlyList<ProjectFileInfo> Files);

/// <summary>
/// Accès en lecture au dossier des projets (NetBioDyn_Models) et à leurs fichiers.
/// Un fichier n'est servi que s'il est déclaré dans le XML du projet : aucun chemin libre.
/// </summary>
public static class Projects
{
    /// <summary>Dossier `NetBioDyn_Models` : deux niveaux au-dessus de NISMA_Ide.</summary>
    public static string? Folder(string contentRoot)
    {
        var directory = Path.GetFullPath(Path.Combine(contentRoot, "..", "..", "NetBioDyn_Models"));
        return Directory.Exists(directory) ? directory : null;
    }

    /// <summary>Dossier `NetBioDyn_Models/Projects` où vivent les projets actifs.</summary>
    public static string? ProjectsFolder(string contentRoot)
    {
        var root = Folder(contentRoot);
        if (root is null) return null;
        var directory = Path.Combine(root, "Projects");
        return Directory.Exists(directory) ? directory : null;
    }

    /// <summary>Dossier du projet : `Projects/&lt;Id&gt;` ou `Old_Models/&lt;Id&gt;` s'il est archivé.</summary>
    public static string? ProjectDirectory(string contentRoot, ProjectInfo project)
    {
        var root = Folder(contentRoot);
        if (root is null) return null;
        return project.Archived
            ? Path.Combine(root, "Old_Models", project.Id)
            : Path.Combine(root, "Projects", project.Id);
    }

    public static List<ProjectInfo> All(string contentRoot)
    {
        var root = Folder(contentRoot);
        var projects = new List<ProjectInfo>();
        if (root is null) return projects;
        var active = ProjectsFolder(contentRoot);
        if (active is not null)
            foreach (var directory in System.IO.Directory.EnumerateDirectories(active).OrderBy(path => path, StringComparer.Ordinal))
                Add(projects, directory, archived: false);
        var old = Path.Combine(root, "Old_Models");
        if (System.IO.Directory.Exists(old))
            foreach (var archived in System.IO.Directory.EnumerateDirectories(old).OrderBy(path => path, StringComparer.Ordinal))
                Add(projects, archived, archived: true);
        return projects;
    }

    public static ProjectInfo? Find(string contentRoot, string id)
    {
        if (string.IsNullOrEmpty(id) || id.IndexOfAny(new[] { '/', '\\', '.' }) >= 0) return null;
        return All(contentRoot).FirstOrDefault(project => project.Id == id);
    }

    private static void Add(List<ProjectInfo> projects, string directory, bool archived)
    {
        var id = Path.GetFileName(directory);
        var project = Parse(directory, id, archived);
        if (project is not null) projects.Add(project);
    }

    private static ProjectInfo? Parse(string directory, string id, bool archived)
    {
        var descriptor = Path.Combine(directory, id + ".xml");
        if (!File.Exists(descriptor)) return null;
        try
        {
            var document = XDocument.Load(descriptor);
            var root = document.Root;
            if (root is null) return null;
            var files = new List<ProjectFileInfo>();
            foreach (var element in root.Element("files")?.Elements("file") ?? Enumerable.Empty<XElement>())
            {
                var name = (string?)element.Attribute("name");
                if (string.IsNullOrWhiteSpace(name)) continue;
                var path = Path.Combine(directory, name!);
                if (!File.Exists(path)) continue;
                var kind = (string?)element.Attribute("kind") ?? "resource";
                files.Add(new ProjectFileInfo(name!, kind, new FileInfo(path).Length));
            }
            return new ProjectInfo(
                id,
                (string?)root.Attribute("title") ?? id,
                (root.Element("description")?.Value ?? "").Trim(),
                (string?)root.Attribute("script") ?? "",
                archived,
                files);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Crée un projet : dossier, descripteur XML et, si fourni, le script .ni.</summary>
    public static (ProjectInfo? Project, string? Error) Create(
        string contentRoot, string? id, string? title, string? description, string? script, string? source)
    {
        var active = ProjectsFolder(contentRoot);
        if (active is null) return (null, "dossier NetBioDyn_Models/Projects introuvable");
        id = (id ?? "").Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z0-9][A-Za-z0-9_-]*$"))
            return (null, "identifiant de projet invalide");
        var directory = Path.Combine(active, id);
        if (System.IO.Directory.Exists(directory)) return (null, "projet déjà existant : " + id);
        var scriptName = string.IsNullOrWhiteSpace(script) ? id + ".ni" : Path.GetFileName(script);
        if (!scriptName.EndsWith(".ni", StringComparison.OrdinalIgnoreCase)) scriptName = id + ".ni";
        System.IO.Directory.CreateDirectory(directory);
        var files = new List<XElement>();
        if (source is not null)
        {
            File.WriteAllText(Path.Combine(directory, scriptName), source);
            files.Add(new XElement("file", new XAttribute("name", scriptName), new XAttribute("kind", "script")));
        }
        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("project",
                new XAttribute("id", id),
                new XAttribute("title", string.IsNullOrWhiteSpace(title) ? id : title),
                new XAttribute("script", source is null ? "" : scriptName),
                new XElement("description", description ?? ""),
                new XElement("files", files)));
        document.Save(Path.Combine(directory, id + ".xml"));
        return (Parse(directory, id, false), null);
    }

    /// <summary>Chemin d'un fichier déclaré du projet, ou null (projet ou fichier inconnu).</summary>
    public static string? ResolveFile(string contentRoot, string id, string name)
    {
        var project = Find(contentRoot, id);
        if (project is null) return null;
        if (project.Files.All(file => file.Name != name)) return null;
        var directory = ProjectDirectory(contentRoot, project);
        if (directory is null) return null;
        var path = Path.GetFullPath(Path.Combine(directory, name));
        return File.Exists(path) ? path : null;
    }

    /// <summary>Type MIME servi pour un fichier du projet (texte par défaut, binaire pour les images/PDF).</summary>
    public static string ContentType(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".svg" => "image/svg+xml",
        ".webp" => "image/webp",
        ".pdf" => "application/pdf",
        ".json" => "application/json; charset=utf-8",
        ".xml" => "application/xml; charset=utf-8",
        ".csv" => "text/csv; charset=utf-8",
        ".md" => "text/markdown; charset=utf-8",
        _ => "text/plain; charset=utf-8",
    };

    /// <summary>La nature d'un fichier est-elle affichable comme texte dans l'EDI ?</summary>
    public static bool IsText(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".ni" or ".md" or ".txt" or ".bib" or ".bibtex" or ".puml" or ".plantuml" or ".url"
            or ".json" or ".xml" or ".csv" or ".py" or ".txt" => true,
        _ => false,
    };
}
