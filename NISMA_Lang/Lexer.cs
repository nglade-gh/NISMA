using System.Text;

namespace NISMA_Lang;

public enum Section
{
    None = 0,
    Declare = 1,
    Variables = 2,
    Measures = 3,
    Geometries = 4,
    Exports = 5,
    Modifiers = 6,
    Model = 7,
    Process = 8,
    Systems = 9,
    Start = 10,
}

/// <summary>
/// Un objet logique : une ligne d'instruction, ses continuations recollées, et son contexte.
/// <paramref name="Labels"/> contient la pile des labels @actifs (du plus externe au plus interne) ;
/// pour un marqueur d'ouverture @nom, il contient les labels parents avant ouverture.
/// </summary>
public sealed record LogicalItem(int Line, string Text, Section Section, string? Group, string? Subject = null,
    IReadOnlyList<string>? Labels = null);

/// <summary>
/// Découpe le texte en objets logiques. L'indentation n'a aucune valeur : il n'y a pas de
/// tiret obligatoire, une ligne est un objet et se poursuit uniquement si la ligne suivante
/// commence par un opérateur de liaison, si une parenthèse reste ouverte, ou si la ligne
/// courante se termine par un antislash. Un tiret ou une étoile en tête reste accepté pour
/// relire les anciens scripts.
/// </summary>
public static class Lexer
{
    private static readonly string[] SectionNames = { "declare", "variables", "measures", "geometries", "exports", "modifiers", "model", "process", "systems", "start" };

    private sealed class OpenLabel
    {
        public required string Name { get; init; }
        public required int Line { get; init; }
        public required int Indent { get; init; }
        public bool Decided { get; set; }
        public bool IndentationScoped { get; set; }
    }

    public static List<LogicalItem> Read(string text)
    {
        var lines = SignificantLines(text);

        var items = new List<LogicalItem>();
        var section = Section.None;
        var order = 0;
        string? group = null;
        string? process = null;
        var labels = new List<OpenLabel>();
        var labelNames = new HashSet<string>(StringComparer.Ordinal);

        IReadOnlyList<string>? ActiveLabels() =>
            labels.Count == 0 ? null : labels.Select(entry => entry.Name).ToArray();

        // Décide le mode d'un label (portée par indentation si son premier contenu est
        // indenté plus que lui, sinon portée explicite jusqu'à @end_nom), puis ferme les
        // labels à portée d'indentation dont l'indentation n'est plus dépassée.
        void Settle(int indent)
        {
            if (labels.Count == 0) return;
            var top = labels[^1];
            if (!top.Decided)
            {
                top.IndentationScoped = indent > top.Indent;
                top.Decided = true;
            }

            while (labels.Count > 0)
            {
                var current = labels[^1];
                if (current.Decided && current.IndentationScoped && indent <= current.Indent)
                    labels.RemoveAt(labels.Count - 1);
                else
                    break;
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var (lineNo, line, indent) = lines[i];

            // @nom ouvre un label, @end_nom ferme le label (même nom obligatoire).
            if (line.StartsWith("@", StringComparison.Ordinal))
            {
                if (line.StartsWith("@end_", StringComparison.Ordinal))
                {
                    var closing = line[5..];
                    if (!IsLabelName(closing))
                        throw new ScriptException(lineNo,
                            $"fermeture de label invalide « {line} » (attendu @end_nom)");

                    var match = -1;
                    for (var k = labels.Count - 1; k >= 0; k--)
                        if (labels[k].Name == closing)
                        {
                            match = k;
                            break;
                        }

                    if (match < 0)
                    {
                        if (labels.Count == 0)
                            throw new ScriptException(lineNo, $"fermeture @end_{closing} sans label ouvert");
                        throw new ScriptException(lineNo,
                            $"fermeture @end_{closing} ne correspond à aucun label ouvert (pile : " +
                            string.Join(", ", labels.Select(entry => "@" + entry.Name)) + ")");
                    }

                    for (var k = labels.Count - 1; k > match; k--)
                    {
                        var inner = labels[k];
                        if (inner.Decided && inner.IndentationScoped && indent <= inner.Indent) continue;
                        var top = labels[^1];
                        throw new ScriptException(lineNo,
                            $"fermeture @end_{closing} ne correspond pas au label ouvert @{top.Name} " +
                            $"(attendu @end_{top.Name})");
                    }

                    labels.RemoveRange(match, labels.Count - match);
                    continue;
                }

                var opened = line[1..];
                if (!IsLabelName(opened))
                    throw new ScriptException(lineNo,
                        $"label invalide « {line} » (attendu @nom, sans espace ni texte après)");
                if (opened.StartsWith("end_", StringComparison.Ordinal))
                    throw new ScriptException(lineNo,
                        $"nom de label réservé « @{opened} » (préfixe end_ utilisé pour les fermetures)");
                if (!labelNames.Add(opened))
                    throw new ScriptException(lineNo, $"label « @{opened} » déclaré deux fois");

                Settle(indent);
                var parentLabels = ActiveLabels();
                // marqueur d'ouverture : Labels = parents avant ouverture
                items.Add(new LogicalItem(lineNo, "@" + opened, section, group, process, parentLabels));
                labels.Add(new OpenLabel { Name = opened, Line = lineNo, Indent = indent });
                continue;
            }

            Settle(indent);
            var activeLabels = ActiveLabels();

            if (line.StartsWith("##", StringComparison.Ordinal))
            {
                var name = line[2..].Trim();
                if (name.Length == 0) throw new ScriptException(lineNo, "bloc sans nom après ##");
                if (section != Section.Model && section != Section.Process &&
                    section != Section.Measures && section != Section.Geometries &&
                    section != Section.Exports)
                    throw new ScriptException(lineNo,
                        "un bloc ## n'a de sens que dans # model, # process, # measures, # geometries ou # exports");
                group = name;
                // Seul un titre avec nom entre guillemets réserve un bloc mécanique.
                // « ## behaviour of A » reste un groupe de règles naturelles.
                const string keyword = "behaviour";
                if (section == Section.Model && name.StartsWith(keyword, StringComparison.Ordinal) &&
                    name.Contains('"') && char.IsWhiteSpace(name[keyword.Length]))
                    items.Add(new LogicalItem(lineNo, "##", section, name, null, activeLabels));
                else if (section == Section.Process)
                    items.Add(new LogicalItem(lineNo, "state", section, name, process, activeLabels));
                else if (section is Section.Measures or Section.Geometries or Section.Exports)
                    items.Add(new LogicalItem(lineNo, "block", section, name, null, activeLabels));
                continue;
            }

            if (line.StartsWith('#'))
            {
                var words = line[1..].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var name = words.Length == 0 ? string.Empty : words[0].ToLowerInvariant();
                // Alias documenté de la section canonique # systems.
                if (name == "solvers") name = "systems";
                var index = Array.IndexOf(SectionNames, name);
                if (index < 0)
                    throw new ScriptException(lineNo,
                        $"section inconnue « {name} » (attendu : declare, variables, measures, geometries, exports, modifiers, model, process, systems, start)");
                if (index < order)
                    throw new ScriptException(lineNo, $"la section « {name} » est en désordre");
                order = index;
                section = (Section)(index + 1);
                group = null;
                if (section == Section.Process)
                {
                    if (words.Length < 2)
                        throw new ScriptException(lineNo, "attendu : # process NomDeLAagent");
                    process = words[1];
                    items.Add(new LogicalItem(lineNo, "process", section, null, process, activeLabels));
                }

                continue;
            }

            if (section == Section.None)
                throw new ScriptException(lineNo, "objet hors de toute section");

            // Le tiret n'est plus requis : une ligne d'instruction est un objet. Un tiret ou
            // une étoile en tête reste accepté pour relire les scripts existants.
            var body = line[0] is '-' or '*' ? line[1..].TrimStart() : line;
            if (body.Length == 0) throw new ScriptException(lineNo, "objet vide");

            var sb = new StringBuilder(body);
            while (true)
            {
                var current = sb.ToString();
                if (current.EndsWith('\\'))
                {
                    sb.Length -= 1;
                    if (i + 1 >= lines.Count)
                        throw new ScriptException(lineNo, "antislash de continuation en fin de fichier");
                    sb.Append(' ').Append(lines[++i].Text);
                    continue;
                }

                if (UnclosedParentheses(current) > 0)
                {
                    if (i + 1 >= lines.Count)
                        throw new ScriptException(lineNo, "parenthèse non fermée en fin d'objet");
                    sb.Append(' ').Append(lines[++i].Text);
                    continue;
                }

                if (EndsWithLink(current) && i + 1 < lines.Count)
                {
                    sb.Append(' ').Append(lines[++i].Text);
                    continue;
                }

                if (i + 1 < lines.Count && StartsWithLink(lines[i + 1].Text))
                {
                    sb.Append(' ').Append(lines[++i].Text);
                    continue;
                }

                break;
            }

            items.Add(new LogicalItem(lineNo, sb.ToString().Trim(), section, group, process, activeLabels));
        }

        Settle(-1);
        if (labels.Count > 0)
        {
            var open = labels[^1];
            throw new ScriptException(open.Line,
                $"label « @{open.Name} » non fermé (attendu @end_{open.Name})");
        }

        return items;
    }

    private static bool IsLabelName(string name)
    {
        if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_')) return false;
        return name.All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    /// <summary>
    /// Lignes significatives : commentaires retirés, lignes vides écartées ; l'indentation
    /// (espaces, tabulation = 2) est conservée pour la portée des labels @nom.
    /// </summary>
    private static List<(int No, string Text, int Indent)> SignificantLines(string text)
    {
        var result = new List<(int No, string Text, int Indent)>();
        var raw = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < raw.Length; i++)
        {
            var uncommented = StripComment(raw[i]);
            var leading = uncommented.Length - uncommented.TrimStart().Length;
            var line = uncommented.Trim();
            if (line.Length == 0) continue;
            var indent = 0;
            foreach (var c in uncommented[..leading]) indent += c == '\t' ? 2 : 1;
            result.Add((i + 1, line, indent));
        }

        return result;
    }

    private static string StripComment(string line)
    {
        var inString = false;
        for (var i = 0; i < line.Length - 1; i++)
        {
            if (line[i] == '"' && (i == 0 || line[i - 1] != '\\')) inString = !inString;
            if (!inString && line[i] == '/' && line[i + 1] == '/') return line[..i];
        }

        return line;
    }

    private static bool StartsWithLink(string text)
    {
        if (text.StartsWith(';') || text.StartsWith(',') || text.StartsWith(')')) return true;
        if (text.StartsWith("&&") || text.StartsWith("||")) return true;
        return StartsWithWord(text, "and") || StartsWithWord(text, "or");
    }

    /// <summary>Une ligne qui se termine par un connecteur appelle une suite.</summary>
    private static bool EndsWithLink(string text)
    {
        var trimmed = text.TrimEnd();
        return trimmed.EndsWith("&&") || trimmed.EndsWith("||") ||
               trimmed.EndsWith(',') || trimmed.EndsWith(';') ||
               EndsWithWord(trimmed, "and") || EndsWithWord(trimmed, "or");
    }

    private static bool EndsWithWord(string text, string word)
    {
        if (!text.EndsWith(word, StringComparison.Ordinal)) return false;
        var before = text.Length - word.Length - 1;
        return before < 0 || !char.IsLetterOrDigit(text[before]);
    }

    private static bool StartsWithWord(string text, string word)
    {
        if (!text.StartsWith(word, StringComparison.Ordinal)) return false;
        return text.Length == word.Length || !char.IsLetterOrDigit(text[word.Length]);
    }

    private static int UnclosedParentheses(string text)
    {
        var depth = 0;
        var inString = false;
        foreach (var c in text)
        {
            if (c == '"') inString = !inString;
            if (inString) continue;
            if (c == '(') depth++;
            else if (c == ')') depth--;
        }

        return depth;
    }

    // -----------------------------------------------------------------------
    // Tokens
    // -----------------------------------------------------------------------

    public enum TokKind
    {
        Word,
        Number,
        String,
        Op,
        Punct,
        Label,
    }

    public readonly record struct Tok(TokKind Kind, string Text, double Number = 0)
    {
        public bool Is(string text) => Text == text;

        public override string ToString() => Text;
    }

    private static readonly string[] TwoCharOps = { "->", ">=", "<=", "==", "!=", "&&", "||" };
    private static readonly char[] OneCharOps = { '>', '<', '=', '∈', '!', '+', '*', '/', '%', '?' };

    public static List<Tok> Tokenize(int line, string text)
    {
        var tokens = new List<Tok>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '"')
            {
                var sb = new StringBuilder();
                i++;
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length)
                    {
                        i++;
                        sb.Append(text[i]);
                    }
                    else
                    {
                        sb.Append(text[i]);
                    }

                    i++;
                }

                if (i >= text.Length) throw new ScriptException(line, "chaîne non fermée");
                i++;
                tokens.Add(new Tok(TokKind.String, sb.ToString()));
                continue;
            }

            if (char.IsDigit(c) || (c == '-' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
            {
                var start = i;
                if (c == '-') i++;
                while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.')) i++;
                var raw = text[start..i];
                tokens.Add(new Tok(TokKind.Number, raw, double.Parse(raw, System.Globalization.CultureInfo.InvariantCulture)));
                continue;
            }

            if (c == '@')
            {
                var start = i;
                i++;
                if (i >= text.Length || !(char.IsLetter(text[i]) || text[i] == '_'))
                    throw new ScriptException(line, "nom de label attendu après « @ »");
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                tokens.Add(new Tok(TokKind.Label, text[start..i]));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                tokens.Add(new Tok(TokKind.Word, text[start..i]));
                continue;
            }

            var two = i + 1 < text.Length ? text.Substring(i, 2) : string.Empty;
            if (TwoCharOps.Contains(two))
            {
                tokens.Add(new Tok(TokKind.Op, two));
                i += 2;
                continue;
            }

            if (OneCharOps.Contains(c))
            {
                tokens.Add(new Tok(TokKind.Op, c.ToString()));
                i++;
                continue;
            }

            if (c is '(' or ')' or ',' or ';' or ':' or '.' or '-' or '[' or ']' or '{' or '}')
            {
                tokens.Add(new Tok(TokKind.Punct, c.ToString()));
                i++;
                continue;
            }

            throw new ScriptException(line, $"caractère inattendu « {c} »");
        }

        return tokens;
    }
}
