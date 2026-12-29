using System.Globalization;
using System.Xml.Linq;

namespace NISMA_Ide;

/// <summary>Fichier joint d'un projet de recherche (nom, nature, taille, lien symbolique éventuel).</summary>
public sealed record ProjectFileInfo(string Name, string Kind, long Size, bool Linked = false, string? LinkTarget = null);

/// <summary>Lien URL déclaré dans un projet PAUL.</summary>
public sealed record ProjectLinkInfo(string Name, string Url);

/// <summary>
/// Projet PAUL : un dossier de `NetBioDyn_Models/` décrit par `&lt;Id&gt;.paul`
/// (titre, description, script .ni, fichiers associés ; le descripteur reste du XML). Un ancien
/// `&lt;Id&gt;.xml` est encore lu en repli. Les modèles non portables sont rangés sous
/// `NetBioDyn_Models/Old_Models/` et marqués <c>Archived</c>.
/// </summary>
public sealed record ProjectInfo(
    string Id, string Title, string Description, string Script, bool Archived,
    IReadOnlyList<ProjectFileInfo> Files, IReadOnlyList<string> Directories,
    IReadOnlyList<ProjectLinkInfo> Links);

/// <summary>
/// Accès en lecture au dossier des projets (NetBioDyn_Models) et à leurs fichiers.
/// Un fichier n'est servi que s'il est déclaré dans le XML du projet : aucun chemin libre.
/// </summary>
public static class Projects
{
    /// <summary>Extension du descripteur PAUL (contenu XML).</summary>
    public const string DescriptorExtension = ".paul";

    /// <summary>Normalise un chemin relatif (séparateur '/', sans '..', ni segment caché) ; null si invalide.</summary>
    public static string? NormalizeRelativePath(string? raw, bool allowEmpty = false)
    {
        var text = (raw ?? "").Trim().Replace('\\', '/');
        if (text.Length == 0) return allowEmpty ? "" : null;
        if (text.StartsWith('/') || text.EndsWith('/')) return null;
        if (text.Length > 400) return null;
        var parts = text.Split('/');
        foreach (var part in parts)
        {
            if (part.Length == 0 || part == "." || part == "..") return null;
            if (part.StartsWith(".", StringComparison.Ordinal)) return null;
            if (part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            if (part.IndexOfAny(new[] { '<', '>', ':', '"', '|', '?', '*' }) >= 0) return null;
        }
        return string.Join('/', parts);
    }

    /// <summary>Chemin absolu d'un chemin relatif dans un dossier projet, ou null s'il en sort.</summary>
    public static string? SafePath(string root, string relative)
    {
        var rootFull = Path.GetFullPath(root);
        var candidate = Path.GetFullPath(Path.Combine(rootFull, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (string.Equals(candidate, rootFull, StringComparison.Ordinal)) return candidate;
        if (!candidate.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return null;
        return candidate;
    }

    private static string? DescriptorPath(string directory, string id)
    {
        var paul = Path.Combine(directory, id + DescriptorExtension);
        if (File.Exists(paul)) return paul;
        var legacy = Path.Combine(directory, id + ".xml");
        return File.Exists(legacy) ? legacy : null;
    }

    /// <summary>
    /// Dossier des modèles : désormais versionné dans `Centyllion/NetBioDyn_Forever/NetBioDyn_Models`
    /// (repli sur l'ancien `NetBioDyn_Models` à la racine du workspace s'il existe encore).
    /// </summary>
    public static string? Folder(string contentRoot)
    {
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(contentRoot, "..", "..", "Centyllion", "NetBioDyn_Forever", "NetBioDyn_Models")),
            Path.GetFullPath(Path.Combine(contentRoot, "..", "Centyllion", "NetBioDyn_Forever", "NetBioDyn_Models")),
            Path.GetFullPath(Path.Combine(contentRoot, "..", "..", "NetBioDyn_Models")),
        };
        foreach (var directory in candidates)
            if (Directory.Exists(directory)) return directory;
        return null;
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
                var path = SafePath(directory, name!);
                if (path is null || !File.Exists(path)) continue;
                var kind = (string?)element.Attribute("kind") ?? "resource";
                var (linked, linkTarget) = LinkInfoFor(path);
                if (!linked)
                {
                    var declaredTarget = (string?)element.Attribute("linkTarget");
                    if (!string.IsNullOrWhiteSpace(declaredTarget))
                    {
                        linked = true;
                        linkTarget = declaredTarget;
                    }
                }
                files.Add(new ProjectFileInfo(name!, kind, new FileInfo(path).Length, linked, linkTarget));
            }
            var links = new List<ProjectLinkInfo>();
            foreach (var element in root.Element("links")?.Elements("link") ?? Enumerable.Empty<XElement>())
            {
                var linkName = (string?)element.Attribute("name");
                var linkUrl = (string?)element.Attribute("url");
                if (!string.IsNullOrWhiteSpace(linkName) && ValidateUrl(linkUrl) is null)
                    links.Add(new ProjectLinkInfo(linkName!.Trim(), linkUrl!.Trim()));
            }
            var directories = new List<string>();
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories)
                             .OrderBy(path => path, StringComparer.Ordinal))
                {
                    var rel = Path.GetRelativePath(directory, sub).Replace('\\', '/');
                    if (rel.Split('/').Any(part => part.StartsWith(".", StringComparison.Ordinal))) continue;
                    directories.Add(rel);
                }
            }
            catch (Exception) { /* liste de dossiers facultative */ }
            return new ProjectInfo(
                id,
                (string?)root.Attribute("title") ?? id,
                (root.Element("description")?.Value ?? "").Trim(),
                (string?)root.Attribute("script") ?? "",
                archived,
                files,
                directories,
                links);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Indique si un fichier est un lien symbolique et sa cible (chemin tel que stocké).</summary>
    public static (bool Linked, string? Target) LinkInfoFor(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.LinkTarget is not null) return (true, info.LinkTarget);
        }
        catch (Exception) { /* pas un lien lisible */ }
        return (false, null);
    }

    /// <summary>Valide une URL de lien de projet (http/https uniquement). Retourne un message ou null.</summary>
    public static string? ValidateUrl(string? rawUrl)
    {
        var text = (rawUrl ?? "").Trim();
        if (text.Length == 0) return "URL manquante";
        if (text.Length > 2000) return "URL trop longue (2000 caractères au plus)";
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return "URL invalide";
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return "seules les URL http:// et https:// sont acceptées";
        return null;
    }

    private static string? ValidateLinkName(string? rawName)
    {
        var name = (rawName ?? "").Trim();
        if (name.Length == 0 || name.Length > 200) return "nom de lien invalide (1 à 200 caractères)";
        if (name.IndexOfAny(new[] { '<', '>', '&', '"', '\n', '\r', '\t' }) >= 0)
            return "nom de lien invalide";
        return null;
    }

    /// <summary>Déclare un lien URL dans le descripteur .paul (section links).</summary>
    public static void DeclareLinkInDescriptor(XDocument document, string name, string url)
    {
        var root = document.Root ?? throw new InvalidOperationException("descripteur vide");
        var links = root.Element("links");
        if (links is null)
        {
            links = new XElement("links");
            root.Add(links);
        }
        links.Add(new XElement("link", new XAttribute("name", name), new XAttribute("url", url)));
    }

    /// <summary>Déclare un fichier lié symboliquement en conservant la cible pour l'affichage.</summary>
    public static void DeclareSymlinkInDescriptor(XDocument document, string name, string kind, string target)
    {
        DeclareInDescriptor(document, name, kind);
        var files = document.Root?.Element("files");
        var existing = files?.Elements("file").FirstOrDefault(f =>
            string.Equals((string?)f.Attribute("name"), name, StringComparison.Ordinal));
        if (existing is not null)
        {
            existing.SetAttributeValue("linked", "true");
            existing.SetAttributeValue("linkTarget", target);
        }
    }

    /// <summary>Supprime un lien URL du descripteur par son nom.</summary>
    public static void RemoveLinkFromDescriptor(XDocument document, string name)
    {
        var links = document.Root?.Element("links");
        if (links is null) return;
        foreach (var element in links.Elements("link").ToList())
            if (string.Equals((string?)element.Attribute("name"), name, StringComparison.Ordinal))
                element.Remove();
        if (!links.Elements("link").Any()) links.Remove();
    }

    /// <summary>Ajoute un fichier du disque (copie ou lien symbolique) à un projet actif.</summary>
    public static (ProjectInfo? Project, string? Error, int Status) AttachFile(
        string contentRoot, string id, string? rawSource, string? rawName, bool symlink)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var sourceRaw = (rawSource ?? "").Trim();
        if (sourceRaw.Length == 0) return (null, "fichier source manquant", 400);
        if (sourceRaw == "~" || sourceRaw.StartsWith("~/", StringComparison.Ordinal))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            sourceRaw = sourceRaw == "~" ? home : Path.Combine(home, sourceRaw[2..]);
        }
        string fullSource;
        try { fullSource = Path.GetFullPath(sourceRaw); }
        catch (Exception exception) { return (null, "chemin source invalide : " + exception.Message, 400); }
        if (!File.Exists(fullSource)) return (null, "fichier source introuvable : " + fullSource, 404);
        var name = string.IsNullOrWhiteSpace(rawName) ? Path.GetFileName(fullSource) : rawName.Trim();
        var normalized = NormalizeRelativePath(name);
        if (normalized is null) return (null, "nom de fichier invalide", 400);
        if (normalized.Equals(id + DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals(id + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier réservé", 400);
        var destination = SafePath(directory!, normalized);
        if (destination is null) return (null, "nom de fichier invalide", 400);
        if (File.Exists(destination) || Directory.Exists(destination))
            return (null, "un fichier porte déjà ce nom : " + normalized, 409);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (symlink) File.CreateSymbolicLink(destination, fullSource);
            else File.Copy(fullSource, destination);
        }
        catch (Exception exception)
        {
            try { if (File.Exists(destination)) File.Delete(destination); } catch { /* ignore */ }
            return (null, (symlink ? "création du lien symbolique impossible : " : "copie impossible : ") + exception.Message, 500);
        }
        try
        {
            var document = XDocument.Load(descriptor!);
            if (symlink) DeclareSymlinkInDescriptor(document, normalized, KindFor(normalized), fullSource);
            else DeclareInDescriptor(document, normalized, KindFor(normalized));
            document.Save(descriptor!);
        }
        catch (Exception exception)
        {
            try { if (File.Exists(destination)) File.Delete(destination); } catch { /* ignore */ }
            return (null, "descripteur non mis à jour : " + exception.Message, 500);
        }
        return (Parse(directory!, id, false), null, 201);
    }

    /// <summary>Ajoute un lien URL à un projet actif (201, 400, 404, 409).</summary>
    public static (ProjectInfo? Project, string? Error, int Status) AddLink(
        string contentRoot, string id, string? rawName, string? rawUrl)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var nameError = ValidateLinkName(rawName);
        if (nameError is not null) return (null, nameError, 400);
        var urlError = ValidateUrl(rawUrl);
        if (urlError is not null) return (null, urlError, 400);
        var name = rawName!.Trim();
        if (project!.Links.Any(link => string.Equals(link.Name, name, StringComparison.Ordinal)) ||
            project.Files.Any(file => string.Equals(file.Name, name, StringComparison.Ordinal)))
            return (null, "un élément porte déjà ce nom : " + name, 409);
        try
        {
            var document = XDocument.Load(descriptor!);
            DeclareLinkInDescriptor(document, name, rawUrl!.Trim());
            document.Save(descriptor!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        return (Parse(directory!, id, false), null, 201);
    }

    /// <summary>Supprime un lien URL d'un projet actif.</summary>
    public static (ProjectInfo? Project, string? Error, int Status) DeleteLink(
        string contentRoot, string id, string? rawName)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var name = (rawName ?? "").Trim();
        if (!project!.Links.Any(link => string.Equals(link.Name, name, StringComparison.Ordinal)))
            return (null, "lien inconnu : " + name, 404);
        try
        {
            var document = XDocument.Load(descriptor!);
            RemoveLinkFromDescriptor(document, name);
            document.Save(descriptor!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        return (Parse(directory!, id, false), null, 200);
    }

    /// <summary>Crée un lien symbolique dans un projet actif et le déclare dans le descripteur.</summary>
    public static (ProjectInfo? Project, string? Error, int Status) AddSymlink(
        string contentRoot, string id, string? rawTarget, string? rawName)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var targetRaw = (rawTarget ?? "").Trim();
        if (targetRaw.Length == 0) return (null, "chemin cible manquant", 400);
        if (targetRaw == "~" || targetRaw.StartsWith("~/", StringComparison.Ordinal))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            targetRaw = targetRaw == "~" ? home : Path.Combine(home, targetRaw[2..]);
        }
        string fullTarget;
        try { fullTarget = Path.GetFullPath(targetRaw); }
        catch (Exception exception) { return (null, "chemin cible invalide : " + exception.Message, 400); }
        if (!File.Exists(fullTarget)) return (null, "fichier cible introuvable : " + fullTarget, 404);
        var name = string.IsNullOrWhiteSpace(rawName) ? Path.GetFileName(fullTarget) : rawName.Trim();
        var normalized = NormalizeRelativePath(name);
        if (normalized is null) return (null, "nom de lien invalide", 400);
        if (normalized.Equals(id + DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals(id + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier réservé", 400);
        var destination = SafePath(directory!, normalized);
        if (destination is null) return (null, "nom de lien invalide", 400);
        if (File.Exists(destination) || Directory.Exists(destination) || new FileInfo(destination).LinkTarget is not null)
            return (null, "un fichier porte déjà ce nom : " + normalized, 409);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.CreateSymbolicLink(destination, fullTarget);
        }
        catch (Exception exception) { return (null, "création du lien symbolique impossible : " + exception.Message, 500); }
        try
        {
            var document = XDocument.Load(descriptor!);
            DeclareSymlinkInDescriptor(document, normalized, KindFor(normalized), fullTarget);
            document.Save(descriptor!);
        }
        catch (Exception exception)
        {
            try { if (File.Exists(destination)) File.Delete(destination); } catch { /* ignore */ }
            return (null, "descripteur non mis à jour : " + exception.Message, 500);
        }
        return (Parse(directory!, id, false), null, 201);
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
        // Sous-dossiers de travail du projet : captures et exports y restent par défaut.
        System.IO.Directory.CreateDirectory(Path.Combine(directory, "captures"));
        System.IO.Directory.CreateDirectory(Path.Combine(directory, "exports"));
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
        var normalized = NormalizeRelativePath(name);
        if (normalized is null) return null;
        if (project.Files.All(file => file.Name != normalized)) return null;
        var directory = ProjectDirectory(contentRoot, project);
        if (directory is null) return null;
        var path = SafePath(directory, normalized);
        return path is not null && File.Exists(path) ? path : null;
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
        ".puml" or ".plantuml" or ".uml" or ".mmd" or ".mermaid" => "diagram",
        ".csv" or ".json" => "data",
        ".txt" or ".xml" or ".yml" or ".yaml" or ".toml" or ".ini" => "text",
        ".url" or ".webloc" => "link",
        ".py" or ".jl" or ".c" or ".h" or ".cpp" or ".hpp" or ".cs" or ".java" or ".kt" or ".js" or ".ts" or ".sh" or ".r" or ".sql" or ".tex" or ".html" or ".css" => "code",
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
        var name = NormalizeRelativePath(rawName);
        if (name is null)
            return (null, "nom de fichier invalide ou réservé", 400);
        if (name.Equals(id + DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(id + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier réservé", 400);
        if (content is null) return (null, "contenu manquant", 400);
        if (content.Length > 5_000_000) return (null, "contenu trop volumineux (5 Mo au plus)", 413);
        var directory = ProjectDirectory(contentRoot, project);
        if (directory is null) return (null, "dossier du projet introuvable", 404);
        var target = SafePath(directory, name);
        if (target is null)
            return (null, "nom de fichier invalide", 400);
        if (!File.Exists(target)) return (null, "fichier inconnu : " + name, 404);
        if (LinkInfoFor(target).Linked)
            return (null, "fichier lié symboliquement : enregistrement refusé", 400);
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

    /// <summary>Retire des entrées file du descripteur (chemins relatifs avec '/').</summary>
    public static void RemoveFromDescriptor(XDocument document, Func<string, bool> match)
    {
        var files = document.Root?.Element("files");
        if (files is null) return;
        foreach (var element in files.Elements("file").ToList())
        {
            var name = (string?)element.Attribute("name");
            if (name is not null && match(name)) element.Remove();
        }
    }

    /// <summary>Valide un nouvel identifiant de projet (nom de dossier simple).</summary>
    public static string? ValidateProjectName(string? raw)
    {
        var name = (raw ?? "").Trim();
        if (name.Length == 0 || name.Length > 80) return "nom de projet invalide (1 à 80 caractères)";
        if (name == "." || name == ".." || name.StartsWith(".", StringComparison.Ordinal))
            return "nom de projet invalide (ne peut pas commencer par un point)";
        foreach (var c in name)
        {
            if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.'))
                return "nom de projet invalide (lettres, chiffres, _, - et . seulement)";
        }
        return null;
    }

    /// <summary>
    /// Renomme un projet sur le disque : dossier, descripteur &lt;Nom&gt;.paul, attribut id (et
    /// title s'il reprenait l'ancien nom), fichiers &lt;Nom&gt;.ni et &lt;Nom&gt;.nbd2 associés et
    /// leurs entrées dans le descripteur. Retourne le nouveau dossier.
    /// </summary>
    public static (string? NewDirectory, string? Error, int Status) RenameProjectDirectory(
        string directory, string descriptorPath, string? rawNewName)
    {
        var error = ValidateProjectName(rawNewName);
        if (error is not null) return (null, error, 400);
        var newName = rawNewName!.Trim();
        var oldFolder = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar));
        var parent = Directory.GetParent(directory.TrimEnd(Path.DirectorySeparatorChar))?.FullName;
        if (parent is null) return (null, "dossier parent introuvable", 400);
        if (newName.Equals(oldFolder, StringComparison.Ordinal))
            return (null, "le nouveau nom est identique à l'ancien", 400);
        var newDirectory = Path.Combine(parent, newName);
        if (Directory.Exists(newDirectory) || File.Exists(newDirectory))
            return (null, "un dossier porte déjà ce nom : " + newName, 409);
        string oldId = oldFolder;
        string oldTitle = oldFolder;
        var oldDescriptorName = Path.GetFileName(descriptorPath);
        try
        {
            var before = XDocument.Load(descriptorPath);
            oldId = (string?)before.Root?.Attribute("id") ?? oldFolder;
            oldTitle = (string?)before.Root?.Attribute("title") ?? oldId;
        }
        catch (Exception exception) { return (null, "descripteur illisible : " + exception.Message, 500); }
        try
        {
            Directory.Move(directory, newDirectory);
        }
        catch (Exception exception)
        {
            return (null, "renommage du dossier impossible : " + exception.Message, 500);
        }
        try
        {
            var movedDescriptor = Path.Combine(newDirectory, oldDescriptorName);
            var newDescriptor = Path.Combine(newDirectory, newName + DescriptorExtension);
            if (!string.Equals(movedDescriptor, newDescriptor, StringComparison.Ordinal))
                File.Move(movedDescriptor, newDescriptor);
            var document = XDocument.Load(newDescriptor);
            var root = document.Root ?? throw new InvalidOperationException("descripteur vide");
            root.SetAttributeValue("id", newName);
            if (string.IsNullOrWhiteSpace(oldTitle) ||
                string.Equals(oldTitle, oldId, StringComparison.Ordinal) ||
                string.Equals(oldTitle, oldFolder, StringComparison.Ordinal))
                root.SetAttributeValue("title", newName);
            var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { oldFolder, oldId };
            var renamed = new List<(string Old, string New)>();
            foreach (var file in Directory.EnumerateFiles(newDirectory, "*", SearchOption.AllDirectories)
                         .OrderBy(path => path, StringComparer.Ordinal).ToList())
            {
                var rel = Path.GetRelativePath(newDirectory, file).Replace('\\', '/');
                if (rel.Split('/').Any(part => part.StartsWith(".", StringComparison.Ordinal))) continue;
                var baseName = Path.GetFileName(rel);
                var extension = Path.GetExtension(baseName);
                if (!extension.Equals(".ni", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".nbd2", StringComparison.OrdinalIgnoreCase)) continue;
                var stem = Path.GetFileNameWithoutExtension(baseName);
                if (!candidates.Contains(stem)) continue;
                var folder = rel.Contains('/') ? rel[..(rel.LastIndexOf('/') + 1)] : "";
                var newRel = folder + newName + extension.ToLowerInvariant();
                if (File.Exists(Path.Combine(newDirectory, newRel.Replace('/', Path.DirectorySeparatorChar)))) continue;
                File.Move(file, Path.Combine(newDirectory, newRel.Replace('/', Path.DirectorySeparatorChar)));
                renamed.Add((rel, newRel));
            }
            foreach (var (oldRel, newRel) in renamed) RenameInDescriptor(document, oldRel, newRel);
            document.Save(newDescriptor);
        }
        catch (Exception exception)
        {
            return (null, "projet renommé sur le disque mais descripteur non mis à jour : " + exception.Message, 500);
        }
        return (newDirectory, null, 200);
    }

    /// <summary>Renomme le projet actif (identifiant = nom de dossier).</summary>
    public static (ProjectInfo? Project, string? Error, int Status) RenameProject(
        string contentRoot, string id, string? rawNewName)
    {
        var project = Find(contentRoot, id);
        if (project is null) return (null, "projet inconnu : " + id, 404);
        if (project.Archived) return (null, "projet archivé : écriture refusée", 400);
        var directory = ProjectDirectory(contentRoot, project);
        if (directory is null) return (null, "dossier du projet introuvable", 404);
        var descriptor = DescriptorPath(directory, id) ?? Path.Combine(directory, id + DescriptorExtension);
        var (newDirectory, error, status) = RenameProjectDirectory(directory, descriptor, rawNewName);
        if (error is not null) return (null, error, status);
        var newId = Path.GetFileName(newDirectory!.TrimEnd(Path.DirectorySeparatorChar));
        return (Parse(newDirectory, newId, false), null, 200);
    }

    /// <summary>Renomme un fichier du projet (sauf .ni, .nbd2 et descripteur).</summary>
    public static (ProjectInfo? Project, string? Error, int Status) RenameFile(
        string contentRoot, string id, string? rawName, string? rawNewName)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var name = NormalizeRelativePath(rawName);
        if (name is null) return (null, "nom de fichier invalide", 400);
        if (name.EndsWith(".ni", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".nbd2", StringComparison.OrdinalIgnoreCase))
            return (null, "les fichiers .ni et .nbd2 ne peuvent pas être renommés seuls", 400);
        if (name.Equals(id + DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(id + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "le descripteur ne peut pas être renommé ici", 400);
        var source = SafePath(directory!, name);
        if (source is null) return (null, "nom de fichier invalide", 400);
        if (!File.Exists(source)) return (null, "fichier inconnu : " + name, 404);
        var newName = NormalizeRelativePath(rawNewName);
        if (newName is null) return (null, "nouveau nom invalide", 400);
        if (!newName.Contains('/'))
        {
            var slash = name.LastIndexOf('/');
            if (slash >= 0) newName = name[..(slash + 1)] + newName;
        }
        if (newName.EndsWith(".ni", StringComparison.OrdinalIgnoreCase) ||
            newName.EndsWith(".nbd2", StringComparison.OrdinalIgnoreCase))
            return (null, "les fichiers .ni et .nbd2 ne peuvent pas être créés par renommage", 400);
        if (newName.Equals(id + DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            newName.Equals(id + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier réservé", 400);
        if (newName == name) return (Parse(directory!, id, false), null, 200);
        var destination = SafePath(directory!, newName);
        if (destination is null) return (null, "nouveau nom invalide", 400);
        if (File.Exists(destination) || Directory.Exists(destination))
            return (null, "la destination existe déjà : " + newName, 409);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Move(source, destination);
        }
        catch (Exception exception) { return (null, "renommage impossible : " + exception.Message, 500); }
        try
        {
            var document = XDocument.Load(descriptor!);
            RenameInDescriptor(document, name, newName);
            document.Save(descriptor!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        return (Parse(directory!, id, false), null, 200);
    }

    /// <summary>Mémorise un fichier retiré du projet (conservé sur le disque, invisible dans PAUL).</summary>
    public static void MarkRemoved(XDocument document, string name)
    {
        var root = document.Root;
        if (root is null) return;
        var removed = root.Element("removed");
        if (removed is null)
        {
            removed = new XElement("removed");
            root.Add(removed);
        }
        if (removed.Elements("entry").Any(e => (string?)e.Attribute("name") == name)) return;
        removed.Add(new XElement("entry", new XAttribute("name", name)));
    }

    /// <summary>Noms des fichiers retirés du projet (élément &lt;removed&gt; du descripteur).</summary>
    public static HashSet<string> RemovedNames(XDocument document)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in document.Root?.Element("removed")?.Elements("entry") ?? Enumerable.Empty<XElement>())
        {
            var name = (string?)entry.Attribute("name");
            if (!string.IsNullOrWhiteSpace(name)) names.Add(name!);
        }
        return names;
    }

    /// <summary>Renomme une entrée file (ou un préfixe de dossier) dans le descripteur.</summary>
    public static void RenameInDescriptor(XDocument document, string oldName, string newName)
    {
        var root = document.Root;
        var files = root?.Element("files");
        if (root is null || files is null) return;
        foreach (var element in files.Elements("file"))
        {
            var name = (string?)element.Attribute("name");
            if (name is null) continue;
            if (name == oldName) element.SetAttributeValue("name", newName);
            else if (name.StartsWith(oldName + "/", StringComparison.Ordinal))
                element.SetAttributeValue("name", newName + name.Substring(oldName.Length));
        }
        var script = (string?)root.Attribute("script");
        if (!string.IsNullOrEmpty(script) && script == oldName) root.SetAttributeValue("script", newName);
        else if (!string.IsNullOrEmpty(script) && script!.StartsWith(oldName + "/", StringComparison.Ordinal))
            root.SetAttributeValue("script", newName + script.Substring(oldName.Length));
    }

    private static (ProjectInfo? Project, string? Error, int Status, string? Directory, string? Descriptor) OpenForWrite(
        string contentRoot, string id)
    {
        var project = Find(contentRoot, id);
        if (project is null) return (null, "projet inconnu : " + id, 404, null, null);
        if (project.Archived) return (null, "projet archivé : écriture refusée", 400, null, null);
        var directory = ProjectDirectory(contentRoot, project);
        if (directory is null) return (null, "dossier du projet introuvable", 404, null, null);
        var descriptor = DescriptorPath(directory, id) ?? Path.Combine(directory, id + DescriptorExtension);
        return (project, null, 200, directory, descriptor);
    }

    /// <summary>Crée un fichier texte dans un projet actif (chemin relatif, dossiers parents créés).</summary>
    public static (ProjectInfo? Project, string? Error, int Status) CreateFile(
        string contentRoot, string id, string? rawName, string? content)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var name = NormalizeRelativePath(rawName);
        if (name is null) return (null, "nom de fichier invalide", 400);
        if (name.Equals(id + DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(id + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier réservé", 400);
        content ??= "";
        if (content.Length > 5_000_000) return (null, "contenu trop volumineux (5 Mo au plus)", 413);
        var target = SafePath(directory!, name);
        if (target is null) return (null, "nom de fichier invalide", 400);
        if (File.Exists(target) || Directory.Exists(target)) return (null, "fichier déjà présent : " + name, 409);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, content, new System.Text.UTF8Encoding(false));
        }
        catch (Exception exception) { return (null, "écriture impossible : " + exception.Message, 500); }
        try
        {
            var document = XDocument.Load(descriptor!);
            DeclareInDescriptor(document, name, KindFor(name));
            document.Save(descriptor!);
        }
        catch (Exception exception)
        {
            try { if (File.Exists(target)) File.Delete(target); } catch { /* ignore */ }
            return (null, "descripteur non mis à jour : " + exception.Message, 500);
        }
        return (Parse(directory!, id, false), null, 201);
    }

    /// <summary>Supprime un fichier du projet et son entrée dans le descripteur.</summary>
    public static (ProjectInfo? Project, string? Error, int Status) DeleteFile(
        string contentRoot, string id, string? rawName)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var name = NormalizeRelativePath(rawName);
        if (name is null) return (null, "nom de fichier invalide", 400);
        var target = SafePath(directory!, name);
        if (target is null) return (null, "nom de fichier invalide", 400);
        if (!File.Exists(target)) return (null, "fichier inconnu : " + name, 404);
        // Enlever du projet : retirer la déclaration, le fichier reste sur le disque.
        try
        {
            var document = XDocument.Load(descriptor!);
            RemoveFromDescriptor(document, n => n == name);
            MarkRemoved(document, name);
            document.Save(descriptor!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        return (Parse(directory!, id, false), null, 200);
    }

    /// <summary>Crée un sous-dossier dans un projet actif.</summary>
    public static (ProjectInfo? Project, string? Error, int Status) CreateFolder(
        string contentRoot, string id, string? rawPath)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var path = NormalizeRelativePath(rawPath);
        if (path is null) return (null, "nom de dossier invalide", 400);
        var target = SafePath(directory!, path);
        if (target is null) return (null, "nom de dossier invalide", 400);
        if (Directory.Exists(target)) return (null, "dossier déjà présent : " + path, 409);
        if (File.Exists(target)) return (null, "un fichier porte déjà ce nom : " + path, 409);
        try { Directory.CreateDirectory(target); }
        catch (Exception exception) { return (null, "création impossible : " + exception.Message, 500); }
        return (Parse(directory!, id, false), null, 201);
    }

    /// <summary>Supprime un sous-dossier (récursivement) et ses entrées dans le descripteur.</summary>
    public static (ProjectInfo? Project, string? Error, int Status) DeleteFolder(
        string contentRoot, string id, string? rawPath)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var path = NormalizeRelativePath(rawPath);
        if (path is null) return (null, "nom de dossier invalide", 400);
        var target = SafePath(directory!, path);
        if (target is null) return (null, "nom de dossier invalide", 400);
        if (!Directory.Exists(target)) return (null, "dossier inconnu : " + path, 404);
        if (path == ".removed" || path.StartsWith(".removed/", StringComparison.Ordinal))
            return (null, "dossier technique non modifiable", 400);
        try
        {
            var removedRoot = Path.Combine(directory!, ".removed");
            Directory.CreateDirectory(removedRoot);
            var baseName = Path.GetFileName(target);
            var archiveName = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + baseName;
            var archivePath = Path.Combine(removedRoot, archiveName);
            for (var index = 1; Directory.Exists(archivePath) && index < 1000; index++)
                archivePath = Path.Combine(removedRoot, archiveName + "-" + index);
            Directory.Move(target, archivePath);
        }
        catch (Exception exception) { return (null, "retrait du dossier impossible : " + exception.Message, 500); }
        try
        {
            var document = XDocument.Load(descriptor!);
            RemoveFromDescriptor(document, n => n == path || n.StartsWith(path + "/", StringComparison.Ordinal));
            document.Save(descriptor!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        return (Parse(directory!, id, false), null, 200);
    }

    /// <summary>Duplique un fichier dans le même dossier (suffixe -copie, -copie-2…).</summary>
    public static (ProjectInfo? Project, string? Error, int Status) DuplicateFile(
        string contentRoot, string id, string? rawName)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var name = NormalizeRelativePath(rawName);
        if (name is null) return (null, "nom de fichier invalide", 400);
        var source = SafePath(directory!, name);
        if (source is null) return (null, "nom de fichier invalide", 400);
        if (!File.Exists(source)) return (null, "fichier inconnu : " + name, 404);
        var slash = name.LastIndexOf('/');
        var folder = slash >= 0 ? name.Substring(0, slash + 1) : "";
        var baseName = slash >= 0 ? name.Substring(slash + 1) : name;
        var dot = baseName.LastIndexOf('.');
        var stem = dot > 0 ? baseName.Substring(0, dot) : baseName;
        var extension = dot > 0 ? baseName.Substring(dot) : "";
        string copyName = "";
        string? target = null;
        for (var index = 1; index <= 999; index++)
        {
            copyName = folder + stem + (index == 1 ? "-copie" : "-copie-" + index) + extension;
            target = SafePath(directory!, copyName);
            if (target is null) return (null, "nom de fichier invalide", 400);
            if (!File.Exists(target) && !Directory.Exists(target)) break;
            target = null;
        }
        if (target is null) return (null, "trop de copies existantes", 409);
        var (isLink, linkTarget) = LinkInfoFor(source);
        try
        {
            if (isLink && !string.IsNullOrEmpty(linkTarget))
            {
                var resolved = Path.IsPathRooted(linkTarget!) ? linkTarget! : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, linkTarget!));
                File.CreateSymbolicLink(target, resolved);
            }
            else File.Copy(source, target);
        }
        catch (Exception exception) { return (null, "copie impossible : " + exception.Message, 500); }
        try
        {
            var document = XDocument.Load(descriptor!);
            if (isLink && !string.IsNullOrEmpty(linkTarget)) DeclareSymlinkInDescriptor(document, copyName, KindFor(copyName), linkTarget!);
            else DeclareInDescriptor(document, copyName, KindFor(copyName));
            document.Save(descriptor!);
        }
        catch (Exception exception)
        {
            try { if (File.Exists(target)) File.Delete(target); } catch { /* ignore */ }
            return (null, "descripteur non mis à jour : " + exception.Message, 500);
        }
        return (Parse(directory!, id, false), null, 201);
    }

    /// <summary>Déplace un fichier ou un dossier vers un sous-dossier (target vide = racine).</summary>
    public static (ProjectInfo? Project, string? Error, int Status) MoveEntry(
        string contentRoot, string id, string? rawSource, string? rawTarget)
    {
        var (project, error, status, directory, descriptor) = OpenForWrite(contentRoot, id);
        if (error is not null) return (null, error, status);
        var sourceName = NormalizeRelativePath(rawSource);
        if (sourceName is null) return (null, "chemin source invalide", 400);
        var targetDir = NormalizeRelativePath(rawTarget, allowEmpty: true);
        if (targetDir is null) return (null, "dossier de destination invalide", 400);
        var sourcePath = SafePath(directory!, sourceName);
        if (sourcePath is null) return (null, "chemin source invalide", 400);
        var targetDirPath = targetDir.Length == 0 ? directory! : SafePath(directory!, targetDir);
        if (targetDirPath is null || !Directory.Exists(targetDirPath))
            return (null, "dossier de destination inconnu : " + targetDir, 404);
        var baseName = sourceName.Contains('/') ? sourceName.Substring(sourceName.LastIndexOf('/') + 1) : sourceName;
        var newName = targetDir.Length == 0 ? baseName : targetDir + "/" + baseName;
        if (newName == sourceName) return (Parse(directory!, id, false), null, 200);
        if (sourceName == id + DescriptorExtension || sourceName == id + ".xml")
            return (null, "le descripteur ne peut pas être déplacé", 400);
        if (Directory.Exists(sourcePath))
        {
            if (targetDir == sourceName || targetDir.StartsWith(sourceName + "/", StringComparison.Ordinal))
                return (null, "impossible de déplacer un dossier dans lui-même", 400);
        }
        if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
            return (null, "fichier ou dossier inconnu : " + sourceName, 404);
        var destination = SafePath(directory!, newName);
        if (destination is null) return (null, "destination invalide", 400);
        if (File.Exists(destination) || Directory.Exists(destination))
            return (null, "la destination existe déjà : " + newName, 409);
        try
        {
            if (Directory.Exists(sourcePath)) Directory.Move(sourcePath, destination);
            else File.Move(sourcePath, destination);
        }
        catch (Exception exception) { return (null, "déplacement impossible : " + exception.Message, 500); }
        try
        {
            var document = XDocument.Load(descriptor!);
            RenameInDescriptor(document, sourceName, newName);
            document.Save(descriptor!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        return (Parse(directory!, id, false), null, 200);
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
        ".ni" or ".md" or ".txt" or ".bib" or ".bibtex" or ".puml" or ".plantuml" or ".uml"
            or ".mmd" or ".mermaid" or ".url" or ".json" or ".nbd2" or ".xml" or ".paul"
            or ".csv" or ".py" or ".jl" or ".yml" or ".yaml" or ".toml" or ".ini"
            or ".c" or ".h" or ".cpp" or ".hpp" or ".cs" or ".java" or ".kt" or ".js"
            or ".ts" or ".sh" or ".r" or ".sql" or ".tex" or ".html" or ".css"
            or ".ipynb" => true,
        _ => false,
    };
}
