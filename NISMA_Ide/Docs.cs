using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NISMA_Ide;

/// <summary>
/// Documentation consultable par l'assistant IA : les textes NISMA du dépôt courant
/// (GUIDE, LANGAGE, GLOSSAIRE, tutoriels, docs/) et la documentation NetBioDyn Forever
/// (README, PROJECT_DOCUMENTATION, GEOMETRY, MESURES, aide HTML…). Aucun fichier hors de
/// cette liste blanche n'est lisible.
/// </summary>
public sealed record DocsReadRequest(string? Id, int? Offset, int? Limit);
public sealed record DocsSearchRequest(string? Query, string? Source, int? Limit);

public static class Docs
{
    public sealed record DocEntry(string Id, string Title, string Source, string FullPath, string Kind, long Chars);

    public sealed record DocReadResult(
        string Id, string Title, string Source, string Content,
        int Offset, int TotalChars, int? NextOffset);

    public sealed record DocSearchMatch(
        string Id, string Title, string Source, int Line, string Snippet);

    private static readonly Regex StyleScript = new(
        @"<(style|script)\b[^>]*>.*?</\1\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BlockTag = new(
        @"</?(?:p|div|li|ul|ol|h[1-6]|tr|td|th|table|section|article|header|footer|br|hr|pre|blockquote)\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AnyTag = new(@"<[^>]+>", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"[ \t]+", RegexOptions.Compiled);
    private static readonly Regex BlankLines = new(@"\n{3,}", RegexOptions.Compiled);

    /// <summary>Catalogue des documents disponibles (seuls ceux présents sur le disque).</summary>
    public static List<DocEntry> Catalog(string contentRoot)
    {
        var entries = new List<DocEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var nismaRoot = FindNismaRoot(contentRoot);
        var nfRoot = FindNetBioDynRoot(contentRoot, nismaRoot);

        void Add(string source, string id, string title, string? path, string kind = "md")
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || !seen.Add(id)) return;
            long chars;
            try { chars = new FileInfo(path).Length; } catch (Exception) { chars = 0; }
            entries.Add(new DocEntry(id, title, source, path!, kind, chars));
        }

        if (nismaRoot is not null)
        {
            Add("NISMA", "nisma/guide", "Guide du modélisateur NISMA", Path.Combine(nismaRoot, "GUIDE.md"));
            Add("NISMA", "nisma/langage", "Référence du langage NISMA", Path.Combine(nismaRoot, "LANGAGE.md"));
            Add("NISMA", "nisma/glossaire", "Glossaire des commandes NISMA", Path.Combine(nismaRoot, "GLOSSAIRE.md"));
            Add("NISMA", "nisma/readme", "README NISMA", Path.Combine(nismaRoot, "README.md"));
            Add("NISMA", "nisma/project-documentation", "Documentation du projet NISMA",
                Path.Combine(nismaRoot, "PROJECT_DOCUMENTATION.md"));

            var docs = Path.Combine(nismaRoot, "docs");
            if (Directory.Exists(docs))
            {
                foreach (var file in Directory.EnumerateFiles(docs, "*.md").OrderBy(Path.GetFileName, StringComparer.Ordinal))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    Add("NISMA", "nisma/docs/" + name, TitleOf(file, "NISMA — " + name), file);
                }
            }
            var tutorials = Path.Combine(nismaRoot, "tutorials");
            if (Directory.Exists(tutorials))
            {
                foreach (var file in Directory.EnumerateFiles(tutorials, "*.md").OrderBy(Path.GetFileName, StringComparer.Ordinal))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    Add("NISMA", "nisma/tutoriels/" + name, TitleOf(file, "Tutoriel " + name), file);
                }
            }
        }

        if (nfRoot is not null)
        {
            Add("NetBioDyn", "nf/readme", "README NetBioDyn Forever", Path.Combine(nfRoot, "README.md"));
            Add("NetBioDyn", "nf/project-documentation", "Documentation du projet NetBioDyn Forever",
                Path.Combine(nfRoot, "PROJECT_DOCUMENTATION.md"));
            Add("NetBioDyn", "nf/geometry", "Géométrie et champs", Path.Combine(nfRoot, "GEOMETRY.md"));
            Add("NetBioDyn", "nf/mesures", "Mesures et analyses", Path.Combine(nfRoot, "MESURES.md"));
            Add("NetBioDyn", "nf/trace-donnees", "Traçage des données", Path.Combine(nfRoot, "TRACE_DONNEES.md"));
            Add("NetBioDyn", "nf/affichage-grille", "Affichage de la grille",
                Path.Combine(nfRoot, "AFFICHAGE_GRILLE.md"));
            Add("NetBioDyn", "nf/integration-nisma", "Intégration NISMA",
                Path.Combine(nfRoot, "INTEGRATION_NISMA.md"));
            Add("NetBioDyn", "nf/optimisations", "Optimisations", Path.Combine(nfRoot, "OPTIMISATIONS.md"));
            Add("NetBioDyn", "nf/portage", "Portage", Path.Combine(nfRoot, "PORTAGE.md"));
            Add("NetBioDyn", "nf/structure", "Structure Centyllion",
                Path.Combine(nfRoot, "README_Centyllion_Structure.md"));
            Add("NetBioDyn", "nf/install", "Installation et déploiement", Path.Combine(nfRoot, "INSTALL.md"));
            Add("NetBioDyn", "nf/diagrams", "Diagrammes d'architecture",
                Path.Combine(nfRoot, "diagrams", "README.md"));
            Add("NetBioDyn", "nf/aide", "Aide NetBioDyn (interface)",
                Path.Combine(nfRoot, "web", "webroot", "help.html"), "html");
        }

        return entries;
    }

    public static DocReadResult? Read(string contentRoot, string? id, int? offset, int? limit,
        out string? error)
    {
        error = null;
        var wanted = (id ?? "").Trim();
        if (wanted.Length == 0)
        {
            error = "identifiant de document manquant";
            return null;
        }
        var entry = Catalog(contentRoot).FirstOrDefault(item => item.Id == wanted);
        if (entry is null)
        {
            error = "documentation inconnue : " + wanted +
                " (utiliser list_docs pour obtenir les identifiants)";
            return null;
        }
        string text;
        try
        {
            var raw = File.ReadAllText(entry.FullPath);
            text = entry.Kind == "html" ? HtmlToText(raw) : raw;
        }
        catch (Exception ex)
        {
            error = "lecture impossible de " + entry.Id + " : " + ex.Message;
            return null;
        }
        var max = Math.Clamp(limit ?? 12000, 500, 20000);
        var start = Math.Max(0, offset ?? 0);
        if (start > text.Length) start = text.Length;
        var length = Math.Min(max, text.Length - start);
        var next = start + length < text.Length ? start + length : (int?)null;
        return new DocReadResult(entry.Id, entry.Title, entry.Source,
            text.Substring(start, length), start, text.Length, next);
    }

    public static List<DocSearchMatch> Search(string contentRoot, string? query, string? source, int? limit,
        out string? error)
    {
        error = null;
        var needle = (query ?? "").Trim();
        if (needle.Length < 2)
        {
            error = "requête trop courte (2 caractères minimum)";
            return new List<DocSearchMatch>();
        }
        var filter = (source ?? "").Trim().ToLowerInvariant();
        string? wantedSource = null;
        if (filter.Length > 0 && filter != "all" && filter != "tous" && filter != "*")
        {
            if (filter.StartsWith("nisma")) wantedSource = "NISMA";
            else if (filter.StartsWith("netbiodyn") || filter.StartsWith("nf")) wantedSource = "NetBioDyn";
            else
            {
                error = "source inconnue (nisma, netbiodyn ou all)";
                return new List<DocSearchMatch>();
            }
        }
        var max = Math.Clamp(limit ?? 12, 1, 30);
        var matches = new List<DocSearchMatch>();
        foreach (var entry in Catalog(contentRoot))
        {
            if (wantedSource is not null && entry.Source != wantedSource) continue;
            string text;
            try
            {
                var raw = File.ReadAllText(entry.FullPath);
                text = entry.Kind == "html" ? HtmlToText(raw) : raw;
            }
            catch (Exception) { continue; }
            var lines = text.Split('\n');
            var perDoc = 0;
            for (var i = 0; i < lines.Length && matches.Count < max; i++)
            {
                var line = lines[i];
                var index = line.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
                if (index < 0) continue;
                var trimmed = line.Trim();
                if (trimmed.Length > 320)
                {
                    var start = Math.Max(0, index - 140);
                    var length = Math.Min(320, line.Length - start);
                    trimmed = (start > 0 ? "…" : "") + line.Substring(start, length).Trim() +
                        (start + length < line.Length ? "…" : "");
                }
                matches.Add(new DocSearchMatch(entry.Id, entry.Title, entry.Source, i + 1, trimmed));
                perDoc++;
                if (perDoc >= 4) break;
            }
            if (matches.Count >= max) break;
        }
        return matches;
    }

    private static string? FindNismaRoot(string contentRoot)
    {
        var current = Path.GetFullPath(contentRoot);
        for (var i = 0; i < 4 && !string.IsNullOrEmpty(current); i++)
        {
            if (File.Exists(Path.Combine(current, "GUIDE.md")) &&
                File.Exists(Path.Combine(current, "LANGAGE.md")))
                return current;
            current = Path.GetDirectoryName(current);
        }
        return null;
    }

    private static string? FindNetBioDynRoot(string contentRoot, string? nismaRoot)
    {
        var overridePath = Environment.GetEnvironmentVariable("PAUL_NF_ROOT");
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(overridePath)) candidates.Add(Path.GetFullPath(overridePath!));
        if (nismaRoot is not null)
        {
            candidates.Add(Path.GetFullPath(Path.Combine(nismaRoot, "..", "Centyllion", "NetBioDyn_Forever")));
            candidates.Add(Path.GetFullPath(Path.Combine(nismaRoot, "..", "NetBioDyn_Forever")));
            candidates.Add(Path.GetFullPath(Path.Combine(nismaRoot, "..", "..", "Centyllion", "NetBioDyn_Forever")));
        }
        candidates.Add(Path.GetFullPath(Path.Combine(contentRoot, "..", "Centyllion", "NetBioDyn_Forever")));
        foreach (var candidate in candidates)
        {
            if (File.Exists(Path.Combine(candidate, "README.md")) &&
                (File.Exists(Path.Combine(candidate, "PROJECT_DOCUMENTATION.md")) ||
                 File.Exists(Path.Combine(candidate, "GEOMETRY.md"))))
                return candidate;
        }
        return null;
    }

    private static string TitleOf(string path, string fallback)
    {
        try
        {
            foreach (var line in File.ReadLines(path).Take(40))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("# ")) return trimmed[2..].Trim();
            }
        }
        catch (Exception) { /* repli sur le nom */ }
        return fallback;
    }

    private static string HtmlToText(string html)
    {
        var text = StyleScript.Replace(html, "\n");
        text = BlockTag.Replace(text, "\n");
        text = AnyTag.Replace(text, "");
        text = WebUtility.HtmlDecode(text);
        var builder = new StringBuilder();
        foreach (var rawLine in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = Spaces.Replace(rawLine, " ").Trim();
            if (line.Length == 0 && builder.Length > 0 && builder[^1] == '\n') continue;
            builder.Append(line).Append('\n');
        }
        return BlankLines.Replace(builder.ToString(), "\n\n").Trim();
    }
}
