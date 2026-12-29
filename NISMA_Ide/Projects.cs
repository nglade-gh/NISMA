using System.Globalization;
using System.Xml.Linq;

namespace NISMA_Ide;

/// <summary>Fichier joint d'un projet de recherche (nom, nature, taille).</summary>
public sealed record ProjectFileInfo(string Name, string Kind, long Size);

/// <summary>
/// Projet PAUL : un dossier de `NetBioDyn_Models/` décrit par `&lt;Id&gt;.paul`
/// (titre, description, script .ni, fichiers associés ; le descripteur reste du XML). Un ancien
/// `&lt;Id&gt;.xml` est encore lu en repli. Les modèles non portables sont rangés sous
/// `NetBioDyn_Models/Old_Models/` et marqués <c>Archived</c>.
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
    /// <summary>Extension du descripteur PAUL (contenu XML).</summary>
    public const string DescriptorExtension = ".paul";

    private static string? DescriptorPath(string directory, string id)
    {
        var paul = Path.Combine(directory, id + DescriptorExtension);
        if (File.Exists(paul)) return paul;
        var legacy = Path.Combine(directory, id + ".xml");
        return File.Exists(legacy) ? legacy : null;
    }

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
        var descriptor = DescriptorPath(directory, id);
        if (descriptor is null) return null;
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
        document.Save(Path.Combine(directory, id + DescriptorExtension));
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

    /// <summary>Nature d'un fichier d'après son extension (mêmes familles que l'atelier).</summary>
    public static string KindFor(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".ni" => "script",
        ".nbd2" or ".netbiodyn" => "model",
        ".md" => "documentation",
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".svg" or ".webp" => "image",
        ".pdf" => "pdf",
        ".bib" or ".bibtex" => "bibliography",
        ".puml" or ".plantuml" => "diagram",
        ".csv" or ".json" => "data",
        ".txt" => "text",
        ".url" or ".webloc" => "link",
        ".py" => "code",
        ".ipynb" => "notebook",
        _ => "resource",
    };

    /// <summary>
    /// Ajoute une ressource à un projet actif : écrit le fichier dans le dossier du projet et le
    /// déclare dans son descripteur. Refuse un chemin, un descripteur, un fichier déjà présent et
    /// un projet archivé ; le fichier est supprimé si le descripteur n'a pas pu être mis à jour.
    /// </summary>
    public static (ProjectInfo? Project, string? Error, int Status) AddFile(
        string contentRoot, string id, string? rawName, Stream content)
    {
        var project = Find(contentRoot, id);
        if (project is null) return (null, "projet inconnu : " + id, 404);
        if (project.Archived) return (null, "projet archivé : ajout de ressource refusé", 400);
        var name = (rawName ?? "").Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 ||
            name != Path.GetFileName(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name is "." or ".." || name.IndexOfAny(new[] { '/', '\\' }) >= 0 ||
            name.StartsWith(".", StringComparison.Ordinal) ||
            name.Equals(id + DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(id + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier invalide ou réservé", 400);
        var directory = ProjectDirectory(contentRoot, project);
        if (directory is null) return (null, "dossier du projet introuvable", 404);
        var target = Path.GetFullPath(Path.Combine(directory, name));
        if (!string.Equals(Path.GetDirectoryName(target), Path.GetFullPath(directory), StringComparison.Ordinal))
            return (null, "nom de fichier invalide", 400);
        if (File.Exists(target)) return (null, "fichier déjà présent : " + name, 409);
        var descriptorPath = DescriptorPath(directory, id)
                             ?? Path.Combine(directory, id + DescriptorExtension);

        try
        {
            using (var output = File.Create(target)) content.CopyTo(output);
        }
        catch (Exception error)
        {
            if (File.Exists(target)) File.Delete(target);
            return (null, "écriture impossible : " + error.Message, 500);
        }

        try
        {
            var document = XDocument.Load(descriptorPath);
            DeclareInDescriptor(document, name, KindFor(name));
            document.Save(descriptorPath);
        }
        catch (Exception error)
        {
            if (File.Exists(target)) File.Delete(target);
            return (null, "descripteur non mis à jour : " + error.Message, 500);
        }

        return (Parse(directory, id, false), null, 201);
    }

    /// <summary>Déclare (ou met à jour la nature d') un fichier dans un document descripteur .paul.</summary>
    public static void DeclareInDescriptor(XDocument document, string name, string kind)
    {
        var root = document.Root ?? throw new InvalidOperationException("descripteur vide");
        var files = root.Element("files");
        if (files is null)
        {
            files = new XElement("files");
            root.Add(files);
        }
        var existing = files.Elements("file").FirstOrDefault(f =>
            string.Equals((string?)f.Attribute("name"), name, StringComparison.Ordinal));
        if (existing is not null) existing.SetAttributeValue("kind", kind);
        else files.Add(new XElement("file", new XAttribute("name", name), new XAttribute("kind", kind)));
    }

    /// <summary>
    /// Écrit le modèle compilé (.nbd2) dans le dossier d'un projet actif et le déclare dans son
    /// descripteur .paul ; un modèle existant de même nom est remplacé.
    /// </summary>
    public static (ProjectInfo? Project, string? Error, int Status) SaveModel(
        string contentRoot, string id, string? rawName, string content)
    {
        var project = Find(contentRoot, id);
        if (project is null) return (null, "projet inconnu : " + id, 404);
        if (project.Archived) return (null, "projet archivé : écriture refusée", 400);
        var name = (rawName ?? "").Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 ||
            name != Path.GetFileName(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.IndexOfAny(new[] { '/', '\\' }) >= 0 || name.StartsWith(".", StringComparison.Ordinal) ||
            !name.EndsWith(".nbd2", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de modèle invalide (attendu : <Nom>.nbd2 sans chemin)", 400);
        var directory = ProjectDirectory(contentRoot, project);
        if (directory is null) return (null, "dossier du projet introuvable", 404);
        var target = Path.GetFullPath(Path.Combine(directory, name));
        if (!string.Equals(Path.GetDirectoryName(target), Path.GetFullPath(directory), StringComparison.Ordinal))
            return (null, "nom de modèle invalide", 400);
        var descriptorPath = DescriptorPath(directory, id)
                             ?? Path.Combine(directory, id + DescriptorExtension);
        try
        {
            File.WriteAllText(target, content);
            var document = XDocument.Load(descriptorPath);
            DeclareInDescriptor(document, name, "model");
            document.Save(descriptorPath);
        }
        catch (Exception error)
        {
            return (null, "écriture du modèle impossible : " + error.Message, 500);
        }
        return (Parse(directory, id, false), null, 201);
    }

    /// <summary>Enregistre le texte d'un fichier texte existant d'un projet actif (UTF-8 sans BOM).</summary>
    public static (ProjectInfo? Project, string? Error, int Status) SaveFile(
        string contentRoot, string id, string? rawName, string? content)
    {
        var project = Find(contentRoot, id);
        if (project is null) return (null, "projet inconnu : " + id, 404);
        if (project.Archived) return (null, "projet archivé : écriture refusée", 400);
        var name = (rawName ?? "").Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 300 || name != Path.GetFileName(name) ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(new[] { '/', '\\' }) >= 0 ||
            name.StartsWith(".", StringComparison.Ordinal) ||
            name.Equals(id + DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(id + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier invalide ou réservé", 400);
        if (content is null) return (null, "contenu manquant", 400);
        if (content.Length > 5_000_000) return (null, "contenu trop volumineux (5 Mo au plus)", 413);
        var directory = ProjectDirectory(contentRoot, project);
        if (directory is null) return (null, "dossier du projet introuvable", 404);
        var target = Path.GetFullPath(Path.Combine(directory, name));
        if (!string.Equals(Path.GetDirectoryName(target), Path.GetFullPath(directory), StringComparison.Ordinal))
            return (null, "nom de fichier invalide", 400);
        if (!File.Exists(target)) return (null, "fichier inconnu : " + name, 404);
        try
        {
            File.WriteAllText(target, content, new System.Text.UTF8Encoding(false));
        }
        catch (Exception error)
        {
            return (null, "écriture impossible : " + error.Message, 500);
        }
        return (Parse(directory, id, false), null, 200);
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
        ".xml" or ".paul" => "application/xml; charset=utf-8",
        ".csv" => "text/csv; charset=utf-8",
        ".md" => "text/markdown; charset=utf-8",
        _ => "text/plain; charset=utf-8",
    };

    /// <summary>La nature d'un fichier est-elle affichable comme texte dans l'EDI ?</summary>
    public static bool IsText(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".ni" or ".md" or ".txt" or ".bib" or ".bibtex" or ".puml" or ".plantuml" or ".url"
            or ".json" or ".xml" or ".paul" or ".csv" or ".py" or ".txt" => true,
        _ => false,
    };
}
