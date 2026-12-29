using System.Xml.Linq;

namespace NISMA_Ide;

/// <summary>Lecture du home PAUL : dossiers, descripteur .paul et fichiers d'un dossier.</summary>
public static class HomeBrowser
{
    /// <summary>Résout un chemin du home (relatif) ou n'importe quel dossier du système (absolu).</summary>
    private static string? Resolve(string home, string? relative)
    {
        if (string.IsNullOrWhiteSpace(home)) return null;
        string root;
        try { root = Path.GetFullPath(home); } catch { return null; }
        if (!Directory.Exists(root)) return null;
        var raw = (relative ?? "").Trim();
        string target;
        try
        {
            target = raw.Length == 0
                ? root
                : Path.IsPathRooted(raw) ? Path.GetFullPath(raw) : Path.GetFullPath(Path.Combine(root, raw));
        }
        catch
        {
            return null;
        }
        return Directory.Exists(target) ? target : null;
    }

    private static string Relative(string home, string target)
    {
        var root = Path.GetFullPath(home);
        var rel = Path.GetRelativePath(root, target).Replace('\\', '/');
        if (rel == ".") return "";
        // Hors du home : le chemin absolu est conservé pour que le serveur puisse y opérer.
        if (rel == ".." || rel.StartsWith("../", StringComparison.Ordinal))
            return target.Replace('\\', '/');
        return rel;
    }

    /// <summary>Descripteur d'un dossier : &lt;Nom&gt;.paul, sinon &lt;Nom&gt;.xml, sinon un .paul/.xml du dossier.</summary>
    private static string? Descriptor(string directory, string name)
    {
        var paul = Path.Combine(directory, name + Projects.DescriptorExtension);
        if (File.Exists(paul)) return paul;
        var legacy = Path.Combine(directory, name + ".xml");
        if (File.Exists(legacy)) return legacy;
        try
        {
            foreach (var candidate in Directory.EnumerateFiles(directory, "*" + Projects.DescriptorExtension)
                         .OrderBy(path => path, StringComparer.Ordinal))
                return candidate;
            foreach (var candidate in Directory.EnumerateFiles(directory, "*.xml")
                         .OrderBy(path => path, StringComparer.Ordinal))
                return candidate;
        }
        catch
        {
            return null;
        }
        return null;
    }

    /// <summary>Liste les sous-dossiers d'un dossier du home (les noms en point sont ignorés).</summary>
    public static object? Browse(string home, string? relative, out string? error, int limit = 500)
    {
        error = null;
        var root = Path.GetFullPath(home);
        if (!Directory.Exists(root))
        {
            error = "home introuvable : " + root;
            return null;
        }
        var target = Resolve(home, relative);
        if (target is null)
        {
            error = "dossier introuvable ou accès refusé";
            return null;
        }
        var entries = new List<object>();
        int total = 0;
        try
        {
            foreach (var dir in new DirectoryInfo(target).GetDirectories()
                         .Where(d => !d.Name.StartsWith('.')).OrderBy(d => d.Name, StringComparer.Ordinal))
            {
                total++;
                if (entries.Count >= limit) continue;
                var dirDescriptor = Descriptor(dir.FullName, dir.Name);
                entries.Add(new
                {
                    name = dir.Name,
                    project = dirDescriptor is not null,
                    descriptor = dirDescriptor is null ? null : Path.GetFileName(dirDescriptor),
                });
            }
        }
        catch (Exception exception)
        {
            error = "lecture impossible : " + exception.Message;
            return null;
        }
        var rel = Relative(home, target);
        var parent = Directory.GetParent(target)?.FullName;
        var files = new List<object>();
        try
        {
            foreach (var file in new DirectoryInfo(target).GetFiles()
                         .Where(f => !f.Name.StartsWith('.')).OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                if (files.Count >= limit) break;
                files.Add(new
                {
                    name = file.Name,
                    size = file.Length,
                    descriptor = file.Name.EndsWith(Projects.DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
                                 file.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase),
                });
            }
        }
        catch (Exception) { /* liste de fichiers facultative */ }
        var hasProject = Descriptor(target, Path.GetFileName(target)) is not null;
        return new { path = rel, location = target.Replace('\\', '/'), parent = parent?.Replace('\\', '/'), home = root, hasProject, truncated = total > entries.Count, entries, files };
    }

    /// <summary>Lit le descripteur et liste les fichiers présents d'un dossier du home.</summary>
    public static (HomeFolderInfo? Info, string? Error) Folder(string home, string? relative)
    {
        var target = Resolve(home, relative);
        if (target is null) return (null, "dossier introuvable ou hors du home");
        var name = Path.GetFileName(target.TrimEnd(Path.DirectorySeparatorChar));
        var descriptorPath = Descriptor(target, name);
        if (descriptorPath is null) return (null, "aucun descripteur <Projet>.paul dans ce dossier");
        try
        {
            var document = XDocument.Load(descriptorPath);
            var root = document.Root ?? throw new InvalidOperationException("descripteur vide");
            var declared = new Dictionary<string, string>(StringComparer.Ordinal);
            var declaredElements = new Dictionary<string, XElement>(StringComparer.Ordinal);
            foreach (var element in root.Element("files")?.Elements("file") ?? Enumerable.Empty<XElement>())
            {
                var itemName = (string?)element.Attribute("name");
                if (!string.IsNullOrWhiteSpace(itemName))
                {
                    declared[itemName!] = (string?)element.Attribute("kind") ?? "resource";
                    declaredElements[itemName!] = element;
                }
            }
            var files = new List<ProjectFileInfo>();
            var present = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in declared)
            {
                var descriptorElement = declaredElements[entry.Key];
                var normalized = Projects.NormalizeRelativePath(entry.Key);
                if (normalized is null) continue;
                var path = Projects.SafePath(target, normalized);
                if (path is not null && File.Exists(path))
                {
                    var (linked, linkTarget) = Projects.LinkInfoFor(path);
                    if (!linked)
                    {
                        var declaredTarget = (string?)descriptorElement.Attribute("linkTarget");
                        if (!string.IsNullOrWhiteSpace(declaredTarget)) { linked = true; linkTarget = declaredTarget; }
                    }
                    files.Add(new ProjectFileInfo(normalized, entry.Value, new FileInfo(path).Length, linked, linkTarget));
                    present.Add(normalized);
                }
            }
            var removedNames = Projects.RemovedNames(document);
            var descriptorFileName = Path.GetFileName(descriptorPath);
            foreach (var file in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories)
                         .OrderBy(path => path, StringComparer.Ordinal))
            {
                var rel = Path.GetRelativePath(target, file).Replace('\\', '/');
                if (rel.Split('/').Any(part => part.StartsWith(".", StringComparison.Ordinal))) continue;
                if (present.Contains(rel) || removedNames.Contains(rel)) continue;
                var baseName = Path.GetFileName(rel);
                if (baseName == descriptorFileName ||
                    baseName.EndsWith(Projects.DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
                    baseName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                var kind = baseName.EndsWith(".ni", StringComparison.OrdinalIgnoreCase)
                    ? "script"
                    : Projects.KindFor(baseName);
                files.Add(new ProjectFileInfo(rel, kind, new FileInfo(file).Length));
            }
            var directories = new List<string>();
            foreach (var sub in Directory.EnumerateDirectories(target, "*", SearchOption.AllDirectories)
                         .OrderBy(path => path, StringComparer.Ordinal))
            {
                var rel = Path.GetRelativePath(target, sub).Replace('\\', '/');
                if (rel.Split('/').Any(part => part.StartsWith(".", StringComparison.Ordinal))) continue;
                directories.Add(rel);
            }
            var links = new List<ProjectLinkInfo>();
            foreach (var element in root.Element("links")?.Elements("link") ?? Enumerable.Empty<XElement>())
            {
                var linkName = (string?)element.Attribute("name");
                var linkUrl = (string?)element.Attribute("url");
                if (!string.IsNullOrWhiteSpace(linkName) && Projects.ValidateUrl(linkUrl) is null)
                    links.Add(new ProjectLinkInfo(linkName!.Trim(), linkUrl!.Trim()));
            }
            var id = (string?)root.Attribute("id");
            if (string.IsNullOrWhiteSpace(id)) id = name;
            var info = new HomeFolderInfo(
                Relative(home, target),
                id!,
                (string?)root.Attribute("title") ?? id!,
                (root.Element("description")?.Value ?? "").Trim(),
                (string?)root.Attribute("script") ?? "",
                Path.GetFileName(descriptorPath),
                files,
                directories,
                links);
            return (info, null);
        }
        catch (Exception error)
        {
            return (null, "descripteur illisible : " + error.Message);
        }
    }

    /// <summary>Chemin d'un fichier directement dans un dossier du home (nom simple uniquement).</summary>
    public static string? FilePath(string home, string? relative, string? name)
    {
        var target = Resolve(home, relative);
        if (target is null) return null;
        var file = Projects.NormalizeRelativePath(name);
        if (file is null) return null;
        var path = Projects.SafePath(target, file);
        return path is not null && File.Exists(path) ? path : null;
    }

    private static string? ValidateName(string? rawName, string folderName, out string name)
    {
        var normalized = Projects.NormalizeRelativePath(rawName);
        name = normalized ?? "";
        if (normalized is null) return "nom de fichier invalide ou réservé";
        if (normalized.Equals(folderName + Projects.DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals(folderName + ".xml", StringComparison.OrdinalIgnoreCase))
            return "nom de fichier réservé";
        return null;
    }

    private static (HomeFolderInfo? Info, string? Error, int Status) SaveDescriptor(
        string descriptorPath, string name, string kind, string home, string? relative, string writtenPath)
    {
        try
        {
            var document = XDocument.Load(descriptorPath);
            Projects.DeclareInDescriptor(document, name, kind);
            document.Save(descriptorPath);
        }
        catch (Exception error)
        {
            try { if (File.Exists(writtenPath)) File.Delete(writtenPath); } catch { /* ignore */ }
            return (null, "descripteur non mis à jour : " + error.Message, 500);
        }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 201);
    }

    /// <summary>Ajoute un fichier du disque (copie ou lien symbolique) dans un dossier du home.</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) AttachFile(
        string home, string? relative, string? rawSource, string? rawName, bool symlink)
    {
        var (target, descriptorPath, folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var sourceRaw = (rawSource ?? "").Trim();
        if (sourceRaw.Length == 0) return (null, "fichier source manquant", 400);
        if (sourceRaw == "~" || sourceRaw.StartsWith("~/", StringComparison.Ordinal))
        {
            var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            sourceRaw = sourceRaw == "~" ? userHome : Path.Combine(userHome, sourceRaw[2..]);
        }
        string fullSource;
        try { fullSource = Path.GetFullPath(sourceRaw); }
        catch (Exception exception) { return (null, "chemin source invalide : " + exception.Message, 400); }
        if (!File.Exists(fullSource)) return (null, "fichier source introuvable : " + fullSource, 404);
        var name = string.IsNullOrWhiteSpace(rawName) ? Path.GetFileName(fullSource) : rawName.Trim();
        var normalized = Projects.NormalizeRelativePath(name);
        if (normalized is null) return (null, "nom de fichier invalide", 400);
        if (normalized.Equals(folderName + Projects.DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals(folderName + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier réservé", 400);
        var destination = Projects.SafePath(target!, normalized);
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
            var document = XDocument.Load(descriptorPath!);
            if (symlink) Projects.DeclareSymlinkInDescriptor(document, normalized, Projects.KindFor(normalized), fullSource);
            else Projects.DeclareInDescriptor(document, normalized, Projects.KindFor(normalized));
            document.Save(descriptorPath!);
        }
        catch (Exception exception)
        {
            try { if (File.Exists(destination)) File.Delete(destination); } catch { /* ignore */ }
            return (null, "descripteur non mis à jour : " + exception.Message, 500);
        }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 201);
    }

    /// <summary>Ajoute un lien URL dans un dossier du home (descripteur .paul).</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) AddLink(
        string home, string? relative, string? rawName, string? rawUrl)
    {
        var (target, descriptorPath, _folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var name = (rawName ?? "").Trim();
        if (name.Length == 0 || name.Length > 200 || name.IndexOfAny(new[] { '<', '>', '&', '"', '\n', '\r', '\t' }) >= 0)
            return (null, "nom de lien invalide", 400);
        var urlError = Projects.ValidateUrl(rawUrl);
        if (urlError is not null) return (null, urlError, 400);
        var (existing, _) = Folder(home, relative);
        if (existing is not null && (existing.Links.Any(l => string.Equals(l.Name, name, StringComparison.Ordinal)) ||
                                     existing.Files.Any(f => string.Equals(f.Name, name, StringComparison.Ordinal))))
            return (null, "un élément porte déjà ce nom : " + name, 409);
        try
        {
            var document = XDocument.Load(descriptorPath!);
            Projects.DeclareLinkInDescriptor(document, name, rawUrl!.Trim());
            document.Save(descriptorPath!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 201);
    }

    /// <summary>Supprime un lien URL d'un dossier du home.</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) DeleteLink(
        string home, string? relative, string? rawName)
    {
        var (target, descriptorPath, _folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var name = (rawName ?? "").Trim();
        var (existing, _) = Folder(home, relative);
        if (existing is null || !existing.Links.Any(l => string.Equals(l.Name, name, StringComparison.Ordinal)))
            return (null, "lien inconnu : " + name, 404);
        try
        {
            var document = XDocument.Load(descriptorPath!);
            Projects.RemoveLinkFromDescriptor(document, name);
            document.Save(descriptorPath!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 200);
    }

    /// <summary>Crée un lien symbolique dans un dossier du home et le déclare dans le .paul.</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) AddSymlink(
        string home, string? relative, string? rawTarget, string? rawName)
    {
        var (target, descriptorPath, folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var targetRaw = (rawTarget ?? "").Trim();
        if (targetRaw.Length == 0) return (null, "chemin cible manquant", 400);
        if (targetRaw == "~" || targetRaw.StartsWith("~/", StringComparison.Ordinal))
        {
            var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            targetRaw = targetRaw == "~" ? userHome : Path.Combine(userHome, targetRaw[2..]);
        }
        string fullTarget;
        try { fullTarget = Path.GetFullPath(targetRaw); }
        catch (Exception exception) { return (null, "chemin cible invalide : " + exception.Message, 400); }
        if (!File.Exists(fullTarget)) return (null, "fichier cible introuvable : " + fullTarget, 404);
        var name = string.IsNullOrWhiteSpace(rawName) ? Path.GetFileName(fullTarget) : rawName.Trim();
        var normalized = Projects.NormalizeRelativePath(name);
        if (normalized is null) return (null, "nom de lien invalide", 400);
        if (normalized.Equals(folderName + Projects.DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals(folderName + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier réservé", 400);
        var destination = Projects.SafePath(target!, normalized);
        if (destination is null) return (null, "nom de lien invalide", 400);
        if (File.Exists(destination) || Directory.Exists(destination))
            return (null, "un fichier porte déjà ce nom : " + normalized, 409);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.CreateSymbolicLink(destination, fullTarget);
        }
        catch (Exception exception) { return (null, "création du lien symbolique impossible : " + exception.Message, 500); }
        try
        {
            var document = XDocument.Load(descriptorPath!);
            Projects.DeclareSymlinkInDescriptor(document, normalized, Projects.KindFor(normalized), fullTarget);
            document.Save(descriptorPath!);
        }
        catch (Exception exception)
        {
            try { if (File.Exists(destination)) File.Delete(destination); } catch { /* ignore */ }
            return (null, "descripteur non mis à jour : " + exception.Message, 500);
        }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 201);
    }

    /// <summary>Ajoute une ressource dans un dossier du home (refuse un fichier déjà présent).</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) AddFile(
        string home, string? relative, string? rawName, Stream content)
    {
        var target = Resolve(home, relative);
        if (target is null) return (null, "dossier introuvable ou hors du home", 400);
        var folderName = Path.GetFileName(target.TrimEnd(Path.DirectorySeparatorChar));
        var error = ValidateName(rawName, folderName, out var name);
        if (error is not null) return (null, error, 400);
        var descriptorPath = Descriptor(target, folderName);
        if (descriptorPath is null) return (null, "aucun descripteur <Projet>.paul dans ce dossier", 400);
        var path = Path.GetFullPath(Path.Combine(target, name));
        if (!string.Equals(Path.GetDirectoryName(path), target, StringComparison.Ordinal))
            return (null, "nom de fichier invalide", 400);
        if (File.Exists(path)) return (null, "fichier déjà présent : " + name, 409);
        try
        {
            using var output = File.Create(path);
            content.CopyTo(output);
        }
        catch (Exception exception)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
            return (null, "écriture impossible : " + exception.Message, 500);
        }
        return SaveDescriptor(descriptorPath, name, Projects.KindFor(name), home, relative, path);
    }

    /// <summary>Écrit le modèle compilé .nbd2 dans un dossier du home et le déclare dans le .paul.</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) SaveModel(
        string home, string? relative, string? rawName, string content)
    {
        var target = Resolve(home, relative);
        if (target is null) return (null, "dossier introuvable ou hors du home", 400);
        var folderName = Path.GetFileName(target.TrimEnd(Path.DirectorySeparatorChar));
        var error = ValidateName(rawName, folderName, out var name);
        if (error is not null) return (null, error, 400);
        if (!name.EndsWith(".nbd2", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de modèle invalide (attendu : <Nom>.nbd2)", 400);
        var descriptorPath = Descriptor(target, folderName);
        if (descriptorPath is null) return (null, "aucun descripteur <Projet>.paul dans ce dossier", 400);
        var path = Path.GetFullPath(Path.Combine(target, name));
        if (!string.Equals(Path.GetDirectoryName(path), target, StringComparison.Ordinal))
            return (null, "nom de fichier invalide", 400);
        try
        {
            File.WriteAllText(path, content);
        }
        catch (Exception exception)
        {
            return (null, "écriture impossible : " + exception.Message, 500);
        }
        return SaveDescriptor(descriptorPath, name, "model", home, relative, path);
    }

    /// <summary>Enregistre le texte d'un fichier texte existant d'un dossier du home (UTF-8 sans BOM).</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) SaveFile(
        string home, string? relative, string? rawName, string? content)
    {
        var target = Resolve(home, relative);
        if (target is null) return (null, "dossier introuvable ou hors du home", 400);
        var folderName = Path.GetFileName(target.TrimEnd(Path.DirectorySeparatorChar));
        var error = ValidateName(rawName, folderName, out var name);
        if (error is not null) return (null, error, 400);
        if (content is null) return (null, "contenu manquant", 400);
        if (content.Length > 5_000_000) return (null, "contenu trop volumineux (5 Mo au plus)", 413);
        if (Descriptor(target, folderName) is null)
            return (null, "aucun descripteur <Projet>.paul dans ce dossier", 400);
        var path = Projects.SafePath(target, name);
        if (path is null)
            return (null, "nom de fichier invalide", 400);
        if (!File.Exists(path)) return (null, "fichier inconnu : " + name, 404);
        if (Projects.LinkInfoFor(path).Linked)
            return (null, "fichier lié symboliquement : enregistrement refusé", 400);
        try
        {
            File.WriteAllText(path, content, new System.Text.UTF8Encoding(false));
        }
        catch (Exception exception)
        {
            return (null, "écriture impossible : " + exception.Message, 500);
        }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 200);
    }
    private static (string? Directory, string? Descriptor, string? FolderName, string? Error, int Status) OpenProject(
        string home, string? relative)
    {
        var target = Resolve(home, relative);
        if (target is null) return (null, null, null, "dossier introuvable ou hors du home", 400);
        var folderName = Path.GetFileName(target.TrimEnd(Path.DirectorySeparatorChar));
        var descriptor = Descriptor(target, folderName);
        if (descriptor is null) return (null, null, null, "aucun descripteur <Projet>.paul dans ce dossier", 400);
        return (target, descriptor, folderName, null, 200);
    }

    /// <summary>Crée un fichier texte dans un dossier du home (chemin relatif, parents créés).</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) CreateFile(
        string home, string? relative, string? rawName, string? content)
    {
        var (target, descriptorPath, folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var name = Projects.NormalizeRelativePath(rawName);
        if (name is null) return (null, "nom de fichier invalide ou réservé", 400);
        if (name.Equals(folderName + Projects.DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(folderName + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier réservé", 400);
        content ??= "";
        if (content.Length > 5_000_000) return (null, "contenu trop volumineux (5 Mo au plus)", 413);
        var path = Projects.SafePath(target!, name);
        if (path is null) return (null, "nom de fichier invalide", 400);
        if (File.Exists(path) || Directory.Exists(path)) return (null, "fichier déjà présent : " + name, 409);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, new System.Text.UTF8Encoding(false));
        }
        catch (Exception exception) { return (null, "écriture impossible : " + exception.Message, 500); }
        return SaveDescriptor(descriptorPath!, name, Projects.KindFor(name), home, relative, path);
    }

    /// <summary>Supprime un fichier du dossier du home et son entrée dans le descripteur.</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) DeleteFile(
        string home, string? relative, string? rawName)
    {
        var (target, descriptorPath, folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var name = Projects.NormalizeRelativePath(rawName);
        if (name is null) return (null, "nom de fichier invalide", 400);
        var path = Projects.SafePath(target!, name);
        if (path is null) return (null, "nom de fichier invalide", 400);
        if (!File.Exists(path)) return (null, "fichier inconnu : " + name, 404);
        // Enlever du projet = retirer la déclaration du descripteur ; le fichier reste sur le disque.
        try
        {
            var document = XDocument.Load(descriptorPath!);
            Projects.RemoveFromDescriptor(document, n => n == name);
            Projects.MarkRemoved(document, name);
            document.Save(descriptorPath!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 200);
    }

    /// <summary>Renomme un fichier d'un dossier du home (ni .ni, ni .nbd2).</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) RenameFile(
        string home, string? relative, string? rawName, string? rawNewName)
    {
        var (target, descriptorPath, folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var name = Projects.NormalizeRelativePath(rawName);
        if (name is null) return (null, "nom de fichier invalide", 400);
        if (name.EndsWith(".ni", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".nbd2", StringComparison.OrdinalIgnoreCase))
            return (null, "les fichiers .ni et .nbd2 ne peuvent pas être renommés seuls", 400);
        if (name.Equals(folderName + Projects.DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(folderName + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "le descripteur ne peut pas être renommé ici", 400);
        var source = Projects.SafePath(target!, name);
        if (source is null) return (null, "nom de fichier invalide", 400);
        if (!File.Exists(source)) return (null, "fichier inconnu : " + name, 404);
        var newName = Projects.NormalizeRelativePath(rawNewName);
        if (newName is null) return (null, "nouveau nom invalide", 400);
        if (!newName.Contains('/'))
        {
            var slash = name.LastIndexOf('/');
            if (slash >= 0) newName = name[..(slash + 1)] + newName;
        }
        if (newName.EndsWith(".ni", StringComparison.OrdinalIgnoreCase) ||
            newName.EndsWith(".nbd2", StringComparison.OrdinalIgnoreCase))
            return (null, "les fichiers .ni et .nbd2 ne peuvent pas être créés par renommage", 400);
        if (newName.Equals(folderName + Projects.DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
            newName.Equals(folderName + ".xml", StringComparison.OrdinalIgnoreCase))
            return (null, "nom de fichier réservé", 400);
        if (newName == name) { var (i0, e0) = Folder(home, relative); return i0 is null ? (null, e0, 500) : (i0, null, 200); }
        var destination = Projects.SafePath(target!, newName);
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
            var document = XDocument.Load(descriptorPath!);
            Projects.RenameInDescriptor(document, name, newName);
            document.Save(descriptorPath!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 200);
    }

    /// <summary>Renomme le projet d'un dossier du home : dossier, descripteur, .ni, .nbd2 associés.</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) RenameProject(
        string home, string? relative, string? rawNewName)
    {
        var (target, descriptorPath, _folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var (newDirectory, renameError, renameStatus) =
            Projects.RenameProjectDirectory(target!, descriptorPath!, rawNewName);
        if (renameError is not null) return (null, renameError, renameStatus);
        var (info, folderError) = Folder(home, newDirectory!);
        return info is null ? (null, folderError, 500) : (info, null, 200);
    }

    /// <summary>Crée un sous-dossier dans un dossier du home.</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) CreateFolder(
        string home, string? relative, string? rawPath)
    {
        var (target, descriptorPath, folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var path = Projects.NormalizeRelativePath(rawPath);
        if (path is null) return (null, "nom de dossier invalide", 400);
        var directory = Projects.SafePath(target!, path);
        if (directory is null) return (null, "nom de dossier invalide", 400);
        if (Directory.Exists(directory)) return (null, "dossier déjà présent : " + path, 409);
        if (File.Exists(directory)) return (null, "un fichier porte déjà ce nom : " + path, 409);
        try { Directory.CreateDirectory(directory); }
        catch (Exception exception) { return (null, "création impossible : " + exception.Message, 500); }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 201);
    }

    /// <summary>Supprime un sous-dossier (récursivement) et ses entrées dans le descripteur.</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) DeleteFolder(
        string home, string? relative, string? rawPath)
    {
        var (target, descriptorPath, folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var path = Projects.NormalizeRelativePath(rawPath);
        if (path is null) return (null, "nom de dossier invalide", 400);
        var directory = Projects.SafePath(target!, path);
        if (directory is null) return (null, "nom de dossier invalide", 400);
        if (!Directory.Exists(directory)) return (null, "dossier inconnu : " + path, 404);
        if (path == ".removed" || path.StartsWith(".removed/", StringComparison.Ordinal))
            return (null, "dossier technique non modifiable", 400);
        // Enlever du projet = sortir le dossier du projet sans détruire son contenu :
        // il est déplacé dans le sous-dossier caché .removed du projet.
        try
        {
            var removedRoot = Path.Combine(target!, ".removed");
            Directory.CreateDirectory(removedRoot);
            var baseName = Path.GetFileName(directory);
            var archiveName = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + baseName;
            var archivePath = Path.Combine(removedRoot, archiveName);
            for (var index = 1; Directory.Exists(archivePath) && index < 1000; index++)
                archivePath = Path.Combine(removedRoot, archiveName + "-" + index);
            Directory.Move(directory, archivePath);
        }
        catch (Exception exception) { return (null, "retrait du dossier impossible : " + exception.Message, 500); }
        try
        {
            var document = XDocument.Load(descriptorPath!);
            Projects.RemoveFromDescriptor(document, n => n == path || n.StartsWith(path + "/", StringComparison.Ordinal));
            document.Save(descriptorPath!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 200);
    }

    /// <summary>Duplique un fichier dans le même dossier (suffixe -copie, -copie-2…).</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) DuplicateFile(
        string home, string? relative, string? rawName)
    {
        var (target, descriptorPath, folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var name = Projects.NormalizeRelativePath(rawName);
        if (name is null) return (null, "nom de fichier invalide", 400);
        var source = Projects.SafePath(target!, name);
        if (source is null) return (null, "nom de fichier invalide", 400);
        if (!File.Exists(source)) return (null, "fichier inconnu : " + name, 404);
        var slash = name.LastIndexOf('/');
        var folder = slash >= 0 ? name.Substring(0, slash + 1) : "";
        var baseName = slash >= 0 ? name.Substring(slash + 1) : name;
        var dot = baseName.LastIndexOf('.');
        var stem = dot > 0 ? baseName.Substring(0, dot) : baseName;
        var extension = dot > 0 ? baseName.Substring(dot) : "";
        string? copyName = null;
        string? destination = null;
        for (var index = 1; index <= 999; index++)
        {
            copyName = folder + stem + (index == 1 ? "-copie" : "-copie-" + index) + extension;
            destination = Projects.SafePath(target!, copyName);
            if (destination is null) return (null, "nom de fichier invalide", 400);
            if (!File.Exists(destination) && !Directory.Exists(destination)) break;
            destination = null;
        }
        if (destination is null || copyName is null) return (null, "trop de copies existantes", 409);
        var (isLink, linkTarget) = Projects.LinkInfoFor(source);
        try
        {
            if (isLink && !string.IsNullOrEmpty(linkTarget))
            {
                var resolved = Path.IsPathRooted(linkTarget!) ? linkTarget! : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, linkTarget!));
                File.CreateSymbolicLink(destination, resolved);
            }
            else File.Copy(source, destination);
        }
        catch (Exception exception) { return (null, "copie impossible : " + exception.Message, 500); }
        try
        {
            var document = XDocument.Load(descriptorPath!);
            if (isLink && !string.IsNullOrEmpty(linkTarget))
                Projects.DeclareSymlinkInDescriptor(document, copyName, Projects.KindFor(copyName), linkTarget!);
            else
                Projects.DeclareInDescriptor(document, copyName, Projects.KindFor(copyName));
            document.Save(descriptorPath!);
        }
        catch (Exception exception)
        {
            try { if (File.Exists(destination)) File.Delete(destination); } catch { /* ignore */ }
            return (null, "descripteur non mis à jour : " + exception.Message, 500);
        }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 201);
    }

    /// <summary>Déplace un fichier ou un dossier vers un sous-dossier (target vide = racine du projet).</summary>
    public static (HomeFolderInfo? Info, string? Error, int Status) MoveEntry(
        string home, string? relative, string? rawSource, string? rawTarget)
    {
        var (target, descriptorPath, folderName, error, status) = OpenProject(home, relative);
        if (error is not null) return (null, error, status);
        var sourceName = Projects.NormalizeRelativePath(rawSource);
        if (sourceName is null) return (null, "chemin source invalide", 400);
        var targetDir = Projects.NormalizeRelativePath(rawTarget, allowEmpty: true);
        if (targetDir is null) return (null, "dossier de destination invalide", 400);
        var sourcePath = Projects.SafePath(target!, sourceName);
        if (sourcePath is null) return (null, "chemin source invalide", 400);
        var targetDirPath = targetDir.Length == 0 ? target! : Projects.SafePath(target!, targetDir);
        if (targetDirPath is null || !Directory.Exists(targetDirPath))
            return (null, "dossier de destination inconnu : " + targetDir, 404);
        var baseName = sourceName.Contains('/') ? sourceName.Substring(sourceName.LastIndexOf('/') + 1) : sourceName;
        var newName = targetDir.Length == 0 ? baseName : targetDir + "/" + baseName;
        if (newName == sourceName)
        {
            var (info0, error0) = Folder(home, relative);
            return info0 is null ? (null, error0, 500) : (info0, null, 200);
        }
        if (sourceName == folderName + Projects.DescriptorExtension || sourceName == folderName + ".xml")
            return (null, "le descripteur ne peut pas être déplacé", 400);
        if (Directory.Exists(sourcePath) &&
            (targetDir == sourceName || targetDir.StartsWith(sourceName + "/", StringComparison.Ordinal)))
            return (null, "impossible de déplacer un dossier dans lui-même", 400);
        if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
            return (null, "fichier ou dossier inconnu : " + sourceName, 404);
        var destination = Projects.SafePath(target!, newName);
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
            var document = XDocument.Load(descriptorPath!);
            Projects.RenameInDescriptor(document, sourceName, newName);
            document.Save(descriptorPath!);
        }
        catch (Exception exception) { return (null, "descripteur non mis à jour : " + exception.Message, 500); }
        var (info, folderError) = Folder(home, relative);
        return info is null ? (null, folderError, 500) : (info, null, 200);
    }

}

public sealed record HomeFolderInfo(
    string Path, string Id, string Title, string Description, string Script, string Descriptor,
    IReadOnlyList<ProjectFileInfo> Files, IReadOnlyList<string> Directories,
    IReadOnlyList<ProjectLinkInfo> Links);
