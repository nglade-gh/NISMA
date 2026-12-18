using System.Globalization;
using System.Text;
using static NISMA_Lang.Lexer;

namespace NISMA_Lang;

/// <summary>
/// Types de valeurs d'une propriété ou d'une variable globale, et lecture/validation
/// des littéraux correspondants. Les formes acceptées reproduisent celles de
/// NetBioDyn Forever : nombres, booléens, texte entre guillemets, vecteurs
/// <c>[a, b]</c>/<c>(a, b)</c> et matrices <c>[[a, b], [c, d]]</c>/<c>((a, b), (c, d))</c>.
/// </summary>
public static class PropertyTypes
{
    public static readonly string[] All =
    {
        "uint", "int", "bool", "double", "positiveDouble",
        "string", "vector2", "vector3", "matrix2", "matrix3",
    };

    private static readonly Dictionary<string, string> CanonicalNames =
        All.ToDictionary(name => name, name => name, StringComparer.OrdinalIgnoreCase);

    public static bool IsType(string text) => CanonicalNames.ContainsKey(text);

    public static string Canonical(string text) =>
        CanonicalNames.TryGetValue(text, out var name) ? name : text;

    public static string TypeList => string.Join(", ", All);
}

public static class PropertyLiteral
{
    /// <summary>
    /// Valide [raw] pour [type] et rend sa forme canonique. Pour un texte, [raw] est
    /// déjà le contenu de la chaîne (sans guillemets).
    /// </summary>
    public static bool TryNormalize(string type, string raw, out string normalized, out string? error)
    {
        normalized = raw.Trim();
        error = null;
        type = PropertyTypes.Canonical(type);

        switch (type)
        {
            case "uint":
                if (!int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var u) || u < 0)
                {
                    error = $"« {raw} » n'est pas un entier non signé (uint)";
                    return false;
                }
                normalized = u.ToString(CultureInfo.InvariantCulture);
                return true;

            case "int":
                if (!int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
                {
                    error = $"« {raw} » n'est pas un entier (int)";
                    return false;
                }
                normalized = i.ToString(CultureInfo.InvariantCulture);
                return true;

            case "double":
                if (!TryReal(normalized, out var d))
                {
                    error = $"« {raw} » n'est pas un nombre (double)";
                    return false;
                }
                normalized = d.ToString(CultureInfo.InvariantCulture);
                return true;

            case "positiveDouble":
                if (!TryReal(normalized, out var p))
                {
                    error = $"« {raw} » n'est pas un nombre (positiveDouble)";
                    return false;
                }
                if (p < 0)
                {
                    error = $"« {raw} » est négatif : une valeur positiveDouble commence à 0";
                    return false;
                }
                normalized = p.ToString(CultureInfo.InvariantCulture);
                return true;

            case "bool":
                normalized = normalized.ToLowerInvariant();
                if (normalized is not ("true" or "false"))
                {
                    error = $"« {raw} » n'est pas un booléen (true ou false)";
                    return false;
                }
                return true;

            case "string":
                // Le contenu est libre ; les contrôles de forme sont faits par l'appelant.
                normalized = raw;
                return true;

            case "vector2":
                return TryVector(raw, 2, out normalized, out error);

            case "vector3":
                return TryVector(raw, 3, out normalized, out error);

            case "matrix2":
                return TryMatrix(raw, 2, out normalized, out error);

            case "matrix3":
                return TryMatrix(raw, 3, out normalized, out error);

            default:
                error = $"type inconnu « {type} » (attendu : {PropertyTypes.TypeList})";
                return false;
        }
    }

    /// <summary>
    /// Lit un littéral à partir de [start] jusqu'à [end] (exclu) et rend le texte
    /// replacé : sans espace avant <c>, ) ]</c>, sans espace après <c>( [ ,</c>.
    /// </summary>
    public static string RenderTokens(IReadOnlyList<Tok> tokens, int start, int end)
    {
        var sb = new StringBuilder();
        for (var i = start; i < end; i++)
        {
            var token = tokens[i];
            var noSpaceBefore = token.Is(",") || token.Is(")") || token.Is("]") || token.Is("(");
            var previousNoSpaceAfter = i > start &&
                (tokens[i - 1].Is("(") || tokens[i - 1].Is("[") || tokens[i - 1].Is(","));
            if (sb.Length > 0 && !noSpaceBefore && !previousNoSpaceAfter) sb.Append(' ');
            if (token.Kind == TokKind.String)
            {
                sb.Append('"');
                sb.Append(token.Text.Replace("\\", "\\\\").Replace("\"", "\\\""));
                sb.Append('"');
            }
            else
            {
                sb.Append(token.Text);
            }
        }

        return sb.ToString();
    }

    private static bool TryReal(string text, out double value)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            double.IsNaN(value) || double.IsInfinity(value))
        {
            value = 0;
            return false;
        }
        return true;
    }

    private static bool TryVector(string raw, int arity, out string normalized, out string? error)
    {
        normalized = string.Empty;
        error = null;
        var trimmed = raw.Trim();
        string body;
        var prefix = $"vec{arity}(";
        if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && trimmed.EndsWith(')'))
            body = trimmed[prefix.Length..^1].Trim();
        else if ((trimmed.StartsWith('[') && trimmed.EndsWith(']')) ||
                 (trimmed.StartsWith('(') && trimmed.EndsWith(')')))
            body = trimmed[1..^1].Trim();
        else
            body = trimmed;

        if (!TryComponents(body, arity, out var parts))
        {
            error = $"« {raw} » n'est pas un vecteur de {arity} nombres : écrivez [a, b] ou (a, b)";
            return false;
        }

        normalized = "[" + string.Join(", ", parts) + "]";
        return true;
    }

    private static bool TryMatrix(string raw, int size, out string normalized, out string? error)
    {
        normalized = string.Empty;
        error = null;
        var trimmed = raw.Trim();
        if (trimmed.Length < 2)
        {
            error = $"« {raw} » n'est pas une matrice {size} x {size}";
            return false;
        }

        var open = trimmed[0];
        var close = trimmed[^1];
        if ((open != '[' && open != '(') || (close != ']' && close != ')') ||
            (open == '[') != (close == ']'))
        {
            error = $"« {raw} » n'est pas une matrice {size} x {size} : écrivez [[a, b], [c, d]] ou ((a, b), (c, d))";
            return false;
        }

        var inner = trimmed[1..^1].Trim();
        var rows = SplitTopLevel(inner);
        if (rows is null || rows.Count != size)
        {
            error = $"« {raw} » n'est pas une matrice {size} x {size} : {size} lignes de {size} nombres attendues";
            return false;
        }

        var rendered = new List<string>();
        foreach (var row in rows)
        {
            var rowText = row.Trim();
            if (rowText.Length >= 2 && ((rowText[0] == '[' && rowText[^1] == ']') ||
                                        (rowText[0] == '(' && rowText[^1] == ')')))
                rowText = rowText[1..^1];
            if (!TryComponents(rowText, size, out var parts))
            {
                error = $"« {raw} » n'est pas une matrice {size} x {size} : {size} lignes de {size} nombres attendues";
                return false;
            }
            rendered.Add("[" + string.Join(", ", parts) + "]");
        }

        normalized = "[" + string.Join(", ", rendered) + "]";
        return true;
    }

    private static bool TryComponents(string body, int arity, out List<string> parts)
    {
        parts = new List<string>();
        var rawParts = body.Split(',');
        if (rawParts.Length != arity)
        {
            return false;
        }

        foreach (var part in rawParts)
        {
            var text = part.Trim();
            if (text.Length == 0 || !TryReal(text, out _)) return false;
            parts.Add(text);
        }

        return true;
    }

    private static List<string>? SplitTopLevel(string text)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '[' or '(') depth++;
            else if (c is ']' or ')')
            {
                depth--;
                if (depth < 0) return null;
            }
            else if (c == ',' && depth == 0)
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }
        }

        if (depth != 0) return null;
        parts.Add(text[start..]);
        return parts;
    }
}
