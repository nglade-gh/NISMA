using System.Xml.Linq;

namespace NISMA_Ide;

/// <summary>Lecture du home PAUL : dossiers, descripteur .paul et fichiers d'un dossier.</summary>
public static class HomeBrowser
{
    /// <summary>Résout un chemin relatif sous le home ; refuse parent, absolu et sortie du home.</summary>
    private static string? Resolve(string home, string? relative)
    {
        if (string.IsNullOrWhiteSpace(home)) return null;
        string root;
        try { root = Path.GetFullPath(home); } catch { return null; }
        if (!Directory.Exists(root)) return null;
        var rel = (relative ?? "").Replace('\\', '/').Trim('/');
        string target;
        try
        {
            target = rel.Length == 0 ? root : Path.GetFullPath(Path.Combine(root, rel));
        }
        catch
        {
            return null;
        }
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!string.Equals(target, root, StringComparison.Ordinal) && !target.StartsWith(prefix, StringComparison.Ordinal))
            return null;
        return Directory.Exists(target) ? target : null;
    }

    private static string Relative(string home, string target)
    {
        var root = Path.GetFullPath(home);
        var rel = Path.GetRelativePath(root, target);
        return rel == "." ? "" : rel.Replace('\\', '/');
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
            error = "dossier introuvable ou hors du home";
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
                entries.Add(new { name = dir.Name, project = Descriptor(dir.FullName, dir.Name) is not null });
            }
        }
        catch (Exception exception)
        {
            error = "lecture impossible : " + exception.Message;
            return null;
        }
        var rel = Relative(home, target);
        string? parent = null;
        if (rel.Length > 0)
        {
            var index = rel.LastIndexOf('/');
            parent = index < 0 ? "" : rel[..index];
        }
        var hasProject = Descriptor(target, Path.GetFileName(target)) is not null;
        return new { path = rel, parent, home = root, hasProject, truncated = total > entries.Count, entries };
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
            foreach (var element in root.Element("files")?.Elements("file") ?? Enumerable.Empty<XElement>())
            {
                var itemName = (string?)element.Attribute("name");
                if (!string.IsNullOrWhiteSpace(itemName))
                    declared[itemName!] = (string?)element.Attribute("kind") ?? "resource";
            }
            var files = new List<ProjectFileInfo>();
            var present = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in declared)
            {
                var path = Path.Combine(target, entry.Key);
                if (File.Exists(path))
                {
                    files.Add(new ProjectFileInfo(entry.Key, entry.Value, new FileInfo(path).Length));
                    present.Add(entry.Key);
                }
            }
            foreach (var file in new DirectoryInfo(target).GetFiles()
                         .Where(f => !f.Name.StartsWith('.')).OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                if (present.Contains(file.Name)) continue;
                if (file.Name.EndsWith(Projects.DescriptorExtension, StringComparison.OrdinalIgnoreCase) ||
                    file.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                var kind = file.Name.EndsWith(".ni", StringComparison.OrdinalIgnoreCase)
                    ? "script"
                    : Projects.KindFor(file.Name);
                files.Add(new ProjectFileInfo(file.Name, kind, file.Length));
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
                files);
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
        if (target is null || string.IsNullOrWhiteSpace(name)) return null;
        var file = name!.Trim();
        if (file != Path.GetFileName(file) || file.IndexOfAny(new[] { '/', '\\' }) >= 0 || file.StartsWith('.'))
            return null;
        var path = Path.GetFullPath(Path.Combine(target, file));
        if (!string.Equals(Path.GetDirectoryName(path), target, StringComparison.Ordinal)) return null;
        return File.Exists(path) ? path : null;
    }
}

public sealed record HomeFolderInfo(
    string Path, string Id, string Title, string Description, string Script, string Descriptor,
    IReadOnlyList<ProjectFileInfo> Files);
