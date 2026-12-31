using System.Text;
using static NISMA_Lang.Lexer;

namespace NISMA_Lang;

/// <summary>Analyse syntaxique : objets logiques → <see cref="Script"/>.</summary>
public sealed class Parser
{
    private readonly List<LogicalItem> _items;
    private int _pos;

    private Parser(List<LogicalItem> items)
    {
        _items = items;
    }

    public static Script Parse(string text) => new Parser(Lexer.Read(text)).ParseAll();

    // -----------------------------------------------------------------------

    private LogicalItem Current => _items[_pos];

    private bool AtEnd => _pos >= _items.Count;

    private Script ParseAll()
    {
        var script = new Script();
        while (!AtEnd)
        {
            var item = Current;
            if (item.Text.StartsWith("@", StringComparison.Ordinal))
            {
                var name = item.Text[1..];
                var parent = item.Labels is { Count: > 0 } ? item.Labels[^1] : null;
                script.Labels.Add(new LabelInfo(item.Line, name, parent));
                _pos++;
                continue;
            }

            if (item.Section == Section.Model && item.Text == "##")
            {
                script.ReactionBlocks.Add(ParseReactionBlock(item));
                continue;
            }

            if (item.Section == Section.Systems)
            {
                ParseSystemItem(item, script);
                _pos++;
                continue;
            }

            var tokens = Tokenize(item.Line, item.Text);
            switch (item.Section)
            {
                case Section.Declare:
                    script.Declarations.Add(ParseDeclaration(item, tokens));
                    break;
                case Section.Variables:
                    script.Declarations.Add(ParseVariable(item, tokens));
                    break;
                case Section.Measures:
                    ParseMeasureItem(item, tokens);
                    break;
                case Section.Geometries:
                    ParseGeometryItem(item, tokens);
                    break;
                case Section.Exports:
                    ParseExportItem(item, tokens);
                    break;
                case Section.Modifiers:
                    script.Modifiers.Add(ParseModifier(item, tokens));
                    break;
                case Section.Model:
                    ParseModelItem(item, tokens, script);
                    break;
                case Section.Process:
                    ParseProcessItem(item, script);
                    break;
                case Section.Systems:
                    ParseSystemItem(item, script);
                    break;
                case Section.Start:
                    script.Start.Add(ParseStart(item, tokens));
                    break;
                default:
                    throw new ScriptException(item.Line, "objet hors de toute section");
            }

            _pos++;
        }

        foreach (var measure in _measureBuilders) script.Declarations.Add(measure.Build());
        foreach (var geometry in _geometryBuilders) script.Declarations.Add(geometry.Build());
        foreach (var export in _exportBuilders) script.Declarations.Add(export.Build());
        foreach (var system in _systemBuilders) script.Declarations.Add(system.Build());
        return script;
    }

    // -----------------------------------------------------------------------
    // declare
    // -----------------------------------------------------------------------

    private static Declaration ParseDeclaration(LogicalItem item, List<Tok> tokens)
    {
        var line = item.Line;
        var head = tokens[0];

        if (head.Is("model"))
        {
            var name = ExpectString(tokens, 1, line);
            string? description = null;
            for (var i = 2; i < tokens.Count - 1; i++)
                if (tokens[i].Is("description"))
                    description = ExpectString(tokens, i + 1, line);
            return new ModelInfo(line, name, description);
        }

        if (head.Is("grid"))
        {
            var w = ExpectInt(tokens, 1, line);
            var h = tokens.Count > 2 ? ExpectInt(tokens, 2, line) : w;
            if (w <= 0 || h <= 0) throw new ScriptException(line, "taille de grille invalide");
            EnsureEnd(tokens, tokens.Count > 2 ? 3 : 2, line, "grille");
            return new GridDecl(line, w, h);
        }

        if (head.Is("update"))
        {
            var mode = ExpectWord(tokens, 1, line).ToLowerInvariant();
            return mode switch
            {
                "parallel" => new UpdateDecl(line, false),
                "sequential" => new UpdateDecl(line, true),
                _ => throw new ScriptException(line, $"plan de mise à jour inconnu « {mode} »"),
            };
        }

        if (head.Is("seed"))
        {
            var seed = ExpectInt(tokens, 1, line);
            EnsureEnd(tokens, 2, line, "graine");
            return new SeedDecl(line, seed);
        }

        if (head.Is("tag")) return new TagDecl(line, ExpectWord(tokens, 1, line));

        // caractéristique d'un grain : property masse 20 ou property m matrix2 [[1, 0], [0, 1]]
        if (head.Is("property"))
        {
            var propertyName = ExpectWord(tokens, 1, line);
            var index = 2;
            var type = "double";
            if (index < tokens.Count && tokens[index].Kind == TokKind.Word &&
                PropertyTypes.IsType(tokens[index].Text))
            {
                type = PropertyTypes.Canonical(tokens[index].Text);
                index++;
            }

            if (index >= tokens.Count)
                throw new ScriptException(line, $"propriété « {propertyName} » sans valeur");
            var raw = ReadValueLiteral(tokens, index, line, type);
            if (!PropertyLiteral.TryNormalize(type, raw, out var normalized, out var error))
                throw new ScriptException(line, $"propriété « {propertyName} » : {error}");
            return new PropertyDecl(line, propertyName, type, normalized);
        }

        if (head.Is("abstract"))
        {
            var name = ExpectWord(tokens, 1, line);
            if (tokens.Count == 2) return new AbstractDecl(line, name, null);
            if (tokens[2].Is("<"))
                throw new ScriptException(line,
                    $"le symbole « < » n'est plus accepté pour l'héritage : écrivez « abstract {name} is PARENT »");
            if (!tokens[2].Is("is"))
                throw new ScriptException(line, "attendu « is PARENT » après le nom du type abstrait");
            return new AbstractDecl(line, name, ExpectWord(tokens, 3, line));
        }

        if (head.Is("field"))
        {
            var name = ExpectWord(tokens, 1, line);
            var start = 2;
            var fieldColor = start < tokens.Count && tokens[start].Is("[")
                ? ReadColor(tokens, ref start, line)
                : null;
            var diffusion = 0.0;
            var halfLife = 0;
            var directions = 8;
            var opacity = 100;
            for (var i = start; i < tokens.Count; i++)
            {
                switch (tokens[i].Text)
                {
                    case "diff":
                        diffusion = ExpectNumber(tokens, ++i, line);
                        break;
                    case "life":
                        i++;
                        if (i >= tokens.Count)
                            throw new ScriptException(line, "attendu un entier ou Inf après « life »");
                        var lifeToken = tokens[i];
                        halfLife = lifeToken.Kind == TokKind.Word && lifeToken.Text.Equals("Inf", StringComparison.OrdinalIgnoreCase)
                            ? 0
                            : ExpectInt(tokens, i, line);
                        break;
                    case "dirs":
                        directions = ExpectInt(tokens, ++i, line);
                        break;
                    case "opacity":
                        opacity = ExpectInt(tokens, ++i, line);
                        break;
                    default:
                        throw new ScriptException(line, $"attribut de champ inconnu « {tokens[i].Text} »");
                }
            }

            return new FieldDecl(line, name, fieldColor, diffusion, halfLife, directions, opacity, item.Labels);
        }

        if (head.Is("agent"))
        {
            var name = ExpectName(tokens, 1, line);
            if (string.IsNullOrWhiteSpace(name)) throw new ScriptException(line, "nom d'agent vide");

            if (tokens.Count > 2 && tokens[2].Is("<"))
                throw new ScriptException(line,
                    $"le symbole « < » n'est plus accepté pour l'héritage : écrivez « {name} is PARENT »");
            if (tokens.Count > 2 && tokens[2].Is("is"))
            {
                var parent = ExpectWord(tokens, 3, line);
                var tags = new List<string>();
                var properties = new Dictionary<string, string>(StringComparer.Ordinal);
                var without = new List<string>();
                var cursor = 4;
                if (cursor < tokens.Count && tokens[cursor].Is("with"))
                {
                    cursor++;
                    ReadCharacteristics(tokens, ref cursor, line, tags, properties);
                }

                if (cursor < tokens.Count && tokens[cursor].Is("without"))
                {
                    cursor++;
                    ReadWithout(tokens, ref cursor, line, without);
                }

                var subtypeColor = cursor < tokens.Count && tokens[cursor].Is("[")
                    ? ReadColor(tokens, ref cursor, line)
                    : null;
                if (cursor < tokens.Count)
                    throw new ScriptException(line, $"texte inattendu après la déclaration : « {tokens[cursor].Text} »");
                return new ConcreteDecl(line, name, parent, tags, properties, without, subtypeColor);
            }

            var index = 2;
            string? color = null;
            if (index < tokens.Count && tokens[index].Is("["))
                color = ReadColor(tokens, ref index, line);
            else if (index < tokens.Count && tokens[index].Kind == TokKind.Word)
                throw new ScriptException(line,
                    $"la couleur s'écrit entre crochets : agent {name} [{tokens[index].Text}]");

            var plainTags = new List<string>();
            var plainProperties = new Dictionary<string, string>(StringComparer.Ordinal);
            var plainWithout = new List<string>();
            if (index < tokens.Count && tokens[index].Is("with"))
            {
                index++;
                ReadCharacteristics(tokens, ref index, line, plainTags, plainProperties);
                if (index < tokens.Count && tokens[index].Is("without"))
                {
                    index++;
                    ReadWithout(tokens, ref index, line, plainWithout);
                }
            }

            var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = index; i < tokens.Count; i++)
            {
                var key = tokens[i].Text.ToLowerInvariant();
                if (key == "directions")
                {
                    if (attributes.ContainsKey(key)) throw new ScriptException(line, "directions répétées");
                    attributes[key] = string.Join(" ", ReadDirections(tokens, i + 1, line));
                    break;
                }
                if (key == "walls")
                {
                    attributes["walls"] = "yes";
                    continue;
                }

                if (i + 1 >= tokens.Count)
                    throw new ScriptException(line, $"attribut « {key} » sans valeur");
                attributes[key] = tokens[++i].Text;
            }

            return new AgentDecl(line, name, color, attributes, plainTags, plainProperties, plainWithout);
        }

        // Agent produces|absorbs|lets FIELD VALUE
        if (tokens.Count >= 4 && (tokens[1].Is("produces") || tokens[1].Is("absorbs") || tokens[1].Is("lets")))
            return new ProductionDecl(line, tokens[0].Text, tokens[1].Text.ToLowerInvariant(),
                tokens[2].Text, ExpectNumber(tokens, 3, line));

        throw new ScriptException(line, $"déclaration inconnue « {head.Text} »");
    }

    // -----------------------------------------------------------------------
    // variables — variables globales typées
    // -----------------------------------------------------------------------

    private static Declaration ParseVariable(LogicalItem item, List<Tok> tokens)
    {
        var line = item.Line;
        if (tokens.Count == 0 || !tokens[0].Is("variable"))
            throw new ScriptException(line, "attendu : variable NOM TYPE VALEUR");
        var name = ExpectWord(tokens, 1, line);
        if (!IsVariableName(name))
            throw new ScriptException(line,
                $"nom de variable invalide « {name} » (lettre ou _, puis lettres, chiffres ou _)");
        if (name == "P")
            throw new ScriptException(line, "le nom « P » est réservé à l'espace de noms des variables globales");
        if (tokens.Count < 3) throw new ScriptException(line, "type et valeur de la variable attendus");
        var typeToken = ExpectWord(tokens, 2, line);
        if (!PropertyTypes.IsType(typeToken))
            throw new ScriptException(line,
                $"type de variable inconnu « {typeToken} » (attendu : {PropertyTypes.TypeList})");
        var type = PropertyTypes.Canonical(typeToken);
        var raw = ReadValueLiteral(tokens, 3, line, type);
        if (!PropertyLiteral.TryNormalize(type, raw, out var normalized, out var error))
            throw new ScriptException(line, $"variable « {name} » : {error}");
        return new VariableDecl(line, name, type, normalized);
    }

    private static bool IsVariableName(string name)
    {
        if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_')) return false;
        for (var i = 1; i < name.Length; i++)
            if (!(char.IsLetterOrDigit(name[i]) || name[i] == '_')) return false;
        return true;
    }

    /// <summary>
    /// Lit le littéral qui suit le nom (et le type éventuel) jusqu'à la fin de la ligne.
    /// Pour un texte, une seule chaîne entre guillemets est acceptée et rendue sans ses
    /// guillemets (la valeur stockée dans .nbd2 est le contenu).
    /// </summary>
    private static string ReadValueLiteral(List<Tok> tokens, int start, int line, string type)
    {
        if (start >= tokens.Count) throw new ScriptException(line, "valeur attendue");
        if (type == "string")
        {
            if (tokens.Count != start + 1 || tokens[start].Kind != TokKind.String)
                throw new ScriptException(line, "une chaîne entre guillemets est attendue pour une valeur string");
            return tokens[start].Text;
        }

        return PropertyLiteral.RenderTokens(tokens, start, tokens.Count);
    }

    // -----------------------------------------------------------------------
    // modifiers
    // -----------------------------------------------------------------------

    private static ModifierDecl ParseModifier(LogicalItem item, List<Tok> tokens)
    {
        var line = item.Line;
        if (tokens.Count == 0) throw new ScriptException(line, "modificateur vide");

        if (tokens[0].Is("every"))
        {
            var period = ExpectInt(tokens, 1, line);
            if (!tokens[2].Is("steps")) throw new ScriptException(line, "attendu « steps »");
            return new ModifierDecl(line, "every", period, null, ActionsText(tokens, 3, line), item.Labels);
        }

        if (tokens[0].Is("at") && tokens.Count > 1 && tokens[1].Is("step"))
            return new ModifierDecl(line, "at", ExpectInt(tokens, 2, line), null, ActionsText(tokens, 3, line), item.Labels);

        if (tokens[0].Is("when"))
        {
            var (cond, next) = new ConditionReader(tokens, 1, line).ReadOr();
            if (next >= tokens.Count || !tokens[next].Is("everywhere"))
                throw new ScriptException(line, "attendu « everywhere » après la condition du modificateur");
            return new ModifierDecl(line, "when", 0, cond, ActionsText(tokens, next + 1, line), item.Labels);
        }

        throw new ScriptException(line, $"déclencheur inconnu « {tokens[0].Text} »");
    }

    /// <summary>
    /// Actions qui suivent les deux-points, recollées depuis les tokens ; « ; » sépare
    /// plusieurs actions sur une même ligne de modificateur, comme dans un comportement.
    /// </summary>
    private static IReadOnlyList<string> ActionsText(List<Tok> tokens, int start, int line)
    {
        if (start >= tokens.Count || !tokens[start].Is(":"))
            throw new ScriptException(line, "attendu « : » avant l'action");
        var actions = new List<string>();
        var index = start + 1;
        if (index >= tokens.Count) throw new ScriptException(line, "action vide");
        while (index < tokens.Count)
        {
            var sb = new StringBuilder();
            while (index < tokens.Count && !tokens[index].Is(";")) AppendToken(sb, tokens[index++]);
            var text = sb.ToString().Trim();
            if (text.Length == 0) throw new ScriptException(line, "action vide");
            actions.Add(text);
            if (index < tokens.Count && tokens[index].Is(";")) index++;
        }
        return actions;
    }

    private static void AppendToken(StringBuilder sb, Tok token)
    {
        var noSpaceBefore = token.Is(",") || token.Is(")") || token.Is("]");
        if (sb.Length > 0 && !noSpaceBefore) sb.Append(' ');
        if (token.Kind == TokKind.String)
        {
            // le texte d'une chaîne se recopie entre guillemets : sans cela « set etat "c" »
            // perdrait ses guillemets et le compilateur lirait « c » comme un nom
            sb.Append('"');
            sb.Append(token.Text.Replace("\\", "\\\\").Replace("\"", "\\\""));
            sb.Append('"');
        }
        else
        {
            sb.Append(token.Text);
        }
    }

    // -----------------------------------------------------------------------
    // measures, geometries, exports
    // -----------------------------------------------------------------------

    private readonly List<MeasureBuilder> _measureBuilders = new();
    private readonly Dictionary<string, MeasureBuilder> _measureByName = new(StringComparer.Ordinal);
    private readonly List<GeometryBuilder> _geometryBuilders = new();
    private readonly Dictionary<string, GeometryBuilder> _geometryByName = new(StringComparer.Ordinal);
    private readonly List<ExportBuilder> _exportBuilders = new();
    private readonly Dictionary<string, ExportBuilder> _exportByName = new(StringComparer.Ordinal);

    private sealed class MeasureBuilder
    {
        public required int Line { get; init; }
        public required string Name { get; init; }
        public List<ShapeSpec> Shapes { get; } = new();
        public List<MeasurePropertySpec> Properties { get; } = new();
        public int Cadence { get; set; } = 1;
        public bool Enabled { get; set; } = true;
        public string? Description { get; set; }
        public int? Id { get; set; }
        public IReadOnlyList<string>? Labels { get; set; }

        public MeasureDecl Build() => new(Line, Name, Shapes, Properties, Cadence, Enabled, Description, Id, Labels);
    }

    private sealed class GeometryBuilder
    {
        public required int Line { get; init; }
        public required string Name { get; init; }
        public List<ShapeSpec> Shapes { get; } = new();
        public List<GeometryTargetSpec> Targets { get; } = new();
        public bool Enabled { get; set; } = true;
        public string? Description { get; set; }
        public int? Id { get; set; }
        public IReadOnlyList<string>? Labels { get; set; }

        public GeometryDecl Build() => new(Line, Name, Shapes, Targets, Enabled, Description, Id, Labels);
    }

    private sealed class ExportBuilder
    {
        public required int Line { get; init; }
        public required string Name { get; init; }
        public string FileName { get; set; } = "";
        public string Separator { get; set; } = "tab";
        public string DecimalSeparator { get; set; } = "dot";
        public string? Predicate { get; set; }
        public List<ExportColumnSpec> Columns { get; } = new();
        public bool Enabled { get; set; } = true;
        public string? Description { get; set; }
        public int? Id { get; set; }
        public IReadOnlyList<string>? Labels { get; set; }

        public ExportDecl Build() => new(Line, Name, FileName, Separator, DecimalSeparator, Predicate,
            Columns, Enabled, Description, Id, Labels);
    }

    private void ParseMeasureItem(LogicalItem item, List<Tok> tokens)
    {
        var line = item.Line;
        if (item.Text == "block")
        {
            var name = item.Group!;
            if (!_measureByName.TryAdd(name, new MeasureBuilder { Line = line, Name = name, Labels = item.Labels }))
                throw new ScriptException(line, $"mesure « {name} » déclarée deux fois");
            _measureBuilders.Add(_measureByName[name]);
            return;
        }

        if (item.Group is null || !_measureByName.TryGetValue(item.Group, out var builder))
            throw new ScriptException(line, "une instruction de mesure doit être dans un bloc ## nom");
        if (tokens.Count == 0) throw new ScriptException(line, "instruction de mesure vide");

        switch (tokens[0].Text)
        {
            case "shape":
                builder.Shapes.Add(ParseShape(tokens, line));
                return;
            case "property":
                builder.Properties.Add(ParseMeasureProperty(tokens, line));
                return;
            case "cadence":
                builder.Cadence = ExpectInt(tokens, 1, line);
                if (builder.Cadence <= 0) throw new ScriptException(line, "la cadence doit être strictement positive");
                EnsureEnd(tokens, 2, line, "cadence");
                return;
            case "disabled":
                EnsureEnd(tokens, 1, line, "disabled");
                builder.Enabled = false;
                return;
            case "description":
                builder.Description = ExpectString(tokens, 1, line);
                EnsureEnd(tokens, 2, line, "description");
                return;
            case "id":
                builder.Id = ExpectNonNegativeInt(tokens, 1, line);
                EnsureEnd(tokens, 2, line, "id");
                return;
            default:
                throw new ScriptException(line, $"instruction de mesure inconnue « {tokens[0].Text} »");
        }
    }

    private void ParseGeometryItem(LogicalItem item, List<Tok> tokens)
    {
        var line = item.Line;
        if (item.Text == "block")
        {
            var name = item.Group!;
            if (!_geometryByName.TryAdd(name, new GeometryBuilder { Line = line, Name = name, Labels = item.Labels }))
                throw new ScriptException(line, $"géométrie « {name} » déclarée deux fois");
            _geometryBuilders.Add(_geometryByName[name]);
            return;
        }

        if (item.Group is null || !_geometryByName.TryGetValue(item.Group, out var builder))
            throw new ScriptException(line, "une instruction de géométrie doit être dans un bloc ## nom");
        if (tokens.Count == 0) throw new ScriptException(line, "instruction de géométrie vide");

        switch (tokens[0].Text)
        {
            case "shape":
                builder.Shapes.Add(ParseShape(tokens, line));
                return;
            case "target":
                builder.Targets.Add(ParseGeometryTarget(tokens, line));
                return;
            case "disabled":
                EnsureEnd(tokens, 1, line, "disabled");
                builder.Enabled = false;
                return;
            case "description":
                builder.Description = ExpectString(tokens, 1, line);
                EnsureEnd(tokens, 2, line, "description");
                return;
            case "id":
                builder.Id = ExpectNonNegativeInt(tokens, 1, line);
                EnsureEnd(tokens, 2, line, "id");
                return;
            default:
                throw new ScriptException(line, $"instruction de géométrie inconnue « {tokens[0].Text} »");
        }
    }

    private void ParseExportItem(LogicalItem item, List<Tok> tokens)
    {
        var line = item.Line;
        if (item.Text == "block")
        {
            var name = item.Group!;
            if (!_exportByName.TryAdd(name, new ExportBuilder { Line = line, Name = name, Labels = item.Labels }))
                throw new ScriptException(line, $"export « {name} » déclaré deux fois");
            _exportBuilders.Add(_exportByName[name]);
            return;
        }

        if (item.Group is null || !_exportByName.TryGetValue(item.Group, out var builder))
            throw new ScriptException(line, "une instruction d'export doit être dans un bloc ## nom");
        if (tokens.Count == 0) throw new ScriptException(line, "instruction d'export vide");

        switch (tokens[0].Text)
        {
            case "file":
                builder.FileName = ExpectString(tokens, 1, line).Trim();
                EnsureEnd(tokens, 2, line, "file");
                return;
            case "separator":
            {
                var separator = ExpectWord(tokens, 1, line).ToLowerInvariant();
                if (separator is not ("tab" or "comma" or "semicolon" or "pipe" or "slash"))
                    throw new ScriptException(line,
                        $"séparateur inconnu « {separator} » (attendu : tab, comma, semicolon, pipe, slash)");
                builder.Separator = separator;
                EnsureEnd(tokens, 2, line, "separator");
                return;
            }
            case "decimal":
            {
                var decimalSeparator = ExpectWord(tokens, 1, line).ToLowerInvariant();
                if (decimalSeparator is not ("dot" or "comma"))
                    throw new ScriptException(line,
                        $"marque décimale inconnue « {decimalSeparator} » (attendu : dot, comma)");
                builder.DecimalSeparator = decimalSeparator;
                EnsureEnd(tokens, 2, line, "decimal");
                return;
            }
            case "predicate":
                builder.Predicate = ExpectString(tokens, 1, line);
                EnsureEnd(tokens, 2, line, "predicate");
                return;
            case "column":
                builder.Columns.Add(ParseExportColumn(tokens, line));
                return;
            case "disabled":
                EnsureEnd(tokens, 1, line, "disabled");
                builder.Enabled = false;
                return;
            case "description":
                builder.Description = ExpectString(tokens, 1, line);
                EnsureEnd(tokens, 2, line, "description");
                return;
            case "id":
                builder.Id = ExpectNonNegativeInt(tokens, 1, line);
                EnsureEnd(tokens, 2, line, "id");
                return;
            default:
                throw new ScriptException(line, $"instruction d'export inconnue « {tokens[0].Text} »");
        }
    }

    private static ShapeSpec ParseShape(List<Tok> tokens, int line)
    {
        if (tokens.Count < 2 || tokens[1].Kind != TokKind.Word)
            throw new ScriptException(line, "attendu : shape point|line|rect|circle|stencil …");
        var kind = tokens[1].Text.ToLowerInvariant();
        var args = new List<int>();
        string? text = null;
        var index = 2;
        switch (kind)
        {
            case "point":
                args.Add(ExpectInt(tokens, index++, line));
                args.Add(ExpectInt(tokens, index++, line));
                break;
            case "line":
                for (var i = 0; i < 4; i++) args.Add(ExpectInt(tokens, index++, line));
                break;
            case "rect":
                for (var i = 0; i < 4; i++) args.Add(ExpectInt(tokens, index++, line));
                break;
            case "circle":
                args.Add(ExpectInt(tokens, index++, line));
                args.Add(ExpectInt(tokens, index++, line));
                var radius = ExpectInt(tokens, index++, line);
                if (radius < 1) throw new ScriptException(line, "le rayon d'un cercle doit être au moins 1");
                args.Add(radius);
                break;
            case "stencil":
                args.Add(ExpectInt(tokens, index++, line));
                args.Add(ExpectInt(tokens, index++, line));
                text = ExpectString(tokens, index++, line);
                break;
            default:
                throw new ScriptException(line,
                    $"forme inconnue « {kind} » (attendu : point, line, rect, circle, stencil)");
        }

        string? mode = null;
        var fill = true;
        while (index < tokens.Count)
        {
            var token = tokens[index];
            if (token.Is("mode"))
            {
                var value = ExpectWord(tokens, ++index, line).ToLowerInvariant();
                if (value is not ("add" or "sub"))
                    throw new ScriptException(line, "mode attendu : add ou sub");
                mode = value == "sub" ? "sub" : null;
                index++;
                continue;
            }

            if (token.Is("outline"))
            {
                if (kind is not ("rect" or "circle"))
                    throw new ScriptException(line, "outline n'a de sens que pour rect ou circle");
                fill = false;
                index++;
                continue;
            }

            throw new ScriptException(line, $"texte inattendu après la forme : « {token.Text} »");
        }

        return new ShapeSpec(line, kind, args, text, mode, fill);
    }

    private static MeasurePropertySpec ParseMeasureProperty(List<Tok> tokens, int line)
    {
        if (tokens.Count < 3) throw new ScriptException(line, "attendu : property NOM OPERATION …");
        var name = ExpectName(tokens, 1, line);
        var operation = ExpectWord(tokens, 2, line).ToLowerInvariant();
        switch (operation)
        {
            case "count":
            case "density":
                if (tokens.Count != 4) throw new ScriptException(line,
                    $"property {name} {operation} attend un type d'agent");
                return new MeasurePropertySpec(line, name, operation, ExpectWord(tokens, 3, line), null);
            case "sum":
            case "mean":
            case "min":
            case "max":
                if (tokens.Count != 4) throw new ScriptException(line,
                    $"property {name} {operation} attend un nom de propriété");
                return new MeasurePropertySpec(line, name, operation, null, ExpectWord(tokens, 3, line));
            case "area":
                EnsureEnd(tokens, 3, line, "property area");
                return new MeasurePropertySpec(line, name, "area", null, null);
            default:
                throw new ScriptException(line,
                    $"opération de mesure inconnue « {operation} » (attendu : count, density, sum, mean, min, max, area)");
        }
    }

    private static GeometryTargetSpec ParseGeometryTarget(List<Tok> tokens, int line)
    {
        if (tokens.Count < 3 || tokens[1].Kind != TokKind.Word)
            throw new ScriptException(line, "attendu : target agent|field CIBLE …");
        var kind = tokens[1].Text.ToLowerInvariant();
        var target = ExpectWord(tokens, 2, line);
        var isAll = target.Equals("all", StringComparison.OrdinalIgnoreCase);
        var index = 3;

        if (kind == "agent")
        {
            var open = false;
            string? predicate = null;
            while (index < tokens.Count)
            {
                var token = tokens[index];
                if (token.Is("open"))
                {
                    open = true;
                    index++;
                }
                else if (token.Is("blocked") || token.Is("closed"))
                {
                    open = false;
                    index++;
                }
                else if (token.Is("predicate"))
                {
                    predicate = ExpectString(tokens, index + 1, line);
                    index += 2;
                }
                else
                {
                    throw new ScriptException(line,
                        $"texte inattendu dans la cible d'agent : « {token.Text} »");
                }
            }

            return new GeometryTargetSpec(line, true, isAll ? null : target, open, null, null, null, predicate);
        }

        if (kind == "field")
        {
            var mode = "n";
            double? value = null;
            string? predicate = null;
            while (index < tokens.Count)
            {
                var token = tokens[index];
                if (token.Is("neumann"))
                {
                    mode = "n";
                    index++;
                }
                else if (token.Is("transparent"))
                {
                    mode = "t";
                    index++;
                }
                else if (token.Is("dirichlet"))
                {
                    mode = "d";
                    index++;
                    if (index < tokens.Count && tokens[index].Kind == TokKind.Number)
                        value = tokens[index++].Number;
                }
                else if (token.Is("predicate"))
                {
                    predicate = ExpectString(tokens, index + 1, line);
                    index += 2;
                }
                else
                {
                    throw new ScriptException(line,
                        $"texte inattendu dans la cible de champ : « {token.Text} »");
                }
            }

            if (value is not null && mode != "d")
                throw new ScriptException(line, "une valeur n'est admise que pour dirichlet");
            return new GeometryTargetSpec(line, false, null, false, isAll ? null : target,
                mode == "n" ? null : mode, value, predicate);
        }

        throw new ScriptException(line, $"type de cible inconnu « {kind} » (attendu : agent ou field)");
    }

    private static ExportColumnSpec ParseExportColumn(List<Tok> tokens, int line)
    {
        if (tokens.Count < 3) throw new ScriptException(line, "attendu : column NOM SOURCE …");
        var name = ExpectName(tokens, 1, line);
        var source = ExpectWord(tokens, 2, line).ToLowerInvariant();
        var rest = tokens.Skip(3).ToList();

        static string AggregateName(string raw, int line)
        {
            var normalized = raw.ToLowerInvariant();
            if (normalized is not ("sum" or "mean" or "min" or "max"))
                throw new ScriptException(line, $"agrégat inconnu « {raw} » (attendu : sum, mean, min, max)");
            return normalized;
        }

        switch (source)
        {
            case "step":
                EnsureEnd(tokens, 3, line, "column step");
                return new ExportColumnSpec(line, name, "number", "step", null, null, null, null, null, null, null);
            case "total":
            case "total_agents":
                EnsureEnd(tokens, 3, line, "column total_agents");
                return new ExportColumnSpec(line, name, "number", "total_agents", null, null, null, null, null, null, null);
            case "count":
            case "agent_count":
                if (rest.Count != 1 || rest[0].Kind != TokKind.Word)
                    throw new ScriptException(line, $"column {name} agent_count attend un type d'agent");
                return new ExportColumnSpec(line, name, "number", "agent_count", null, null, null,
                    rest[0].Text, null, null, null);
            case "position_x":
            case "agent_position_x":
            case "position_y":
            case "agent_position_y":
            {
                if (rest.Count > 1) throw new ScriptException(line,
                    $"column {name} {source} accepte au plus un type d'agent");
                string? grain = null;
                if (rest.Count == 1)
                {
                    if (rest[0].Kind != TokKind.Word) throw new ScriptException(line, "type d'agent attendu");
                    grain = rest[0].Is("all") ? null : rest[0].Text;
                }
                var canonical = source.EndsWith("x", StringComparison.Ordinal) ? "agent_position_x" : "agent_position_y";
                return new ExportColumnSpec(line, name, "number", canonical, null, null, null, grain, null, null, null);
            }
            case "property":
            case "agent_property":
            {
                if (rest.Count < 1 || rest[0].Kind != TokKind.Word)
                    throw new ScriptException(line, $"column {name} agent_property attend une propriété");
                if (rest.Count > 3) throw new ScriptException(line,
                    $"column {name} agent_property attend : PROPRIÉTÉ AGRÉGAT [AGENT]");
                // ordre souple : une propriété, un agrégat et au plus un type d'agent
                var property = rest[0].Text;
                string? aggregate = null;
                string? grain = null;
                for (var i = 1; i < rest.Count; i++)
                {
                    var token = rest[i];
                    if (token.Kind != TokKind.Word) throw new ScriptException(line, "mot attendu dans une colonne");
                    var lower = token.Text.ToLowerInvariant();
                    if (lower is "sum" or "mean" or "min" or "max")
                    {
                        if (aggregate is not null) throw new ScriptException(line, "deux agrégats dans une colonne");
                        aggregate = AggregateName(token.Text, line);
                    }
                    else
                    {
                        if (grain is not null) throw new ScriptException(line, "deux types d'agent dans une colonne");
                        grain = token.Is("all") ? null : token.Text;
                    }
                }
                if (aggregate is null)
                    throw new ScriptException(line, $"column {name} agent_property attend un agrégat (sum, mean, min, max)");
                return new ExportColumnSpec(line, name, "number", "agent_property", null, null, null,
                    grain, property, aggregate, null);
            }
            case "measure":
                if (rest.Count != 2 || rest[0].Kind != TokKind.Word || rest[1].Kind != TokKind.Word)
                    throw new ScriptException(line, $"column {name} measure attend : MESURE PROPRIÉTÉ");
                return new ExportColumnSpec(line, name, "number", "measure", null, rest[0].Text, rest[1].Text,
                    null, null, null, null);
            case "field":
                if (rest.Count != 2 || rest[0].Kind != TokKind.Word || rest[1].Kind != TokKind.Word)
                    throw new ScriptException(line, $"column {name} field attend : CHAMP AGRÉGAT");
                return new ExportColumnSpec(line, name, "number", "field", null, null, null,
                    null, null, AggregateName(rest[1].Text, line), rest[0].Text);
            case "formula":
            {
                var type = "number";
                var cursor = 0;
                if (rest.Count > 0 && rest[0].Kind == TokKind.Word)
                {
                    var candidate = rest[0].Text.ToLowerInvariant();
                    if (candidate is not ("number" or "boolean" or "string"))
                        throw new ScriptException(line,
                            $"type de colonne inconnu « {rest[0].Text} » (attendu : number, boolean, string)");
                    type = candidate;
                    cursor = 1;
                }
                if (rest.Count != cursor + 1 || rest[cursor].Kind != TokKind.String)
                    throw new ScriptException(line,
                        $"column {name} formula attend une formule entre guillemets");
                return new ExportColumnSpec(line, name, type, "formula", rest[cursor].Text,
                    null, null, null, null, null, null);
            }
            default:
                throw new ScriptException(line,
                    $"source de colonne inconnue « {source} » (attendu : step, total_agents, agent_count, " +
                    "agent_position_x, agent_position_y, agent_property, measure, field, formula)");
        }
    }

    // -----------------------------------------------------------------------
    // model
    // -----------------------------------------------------------------------

    private static List<string> ReadDirections(List<Tok> tokens, int start, int line)
    {
        if (start >= tokens.Count) throw new ScriptException(line, "direction attendue");
        var result = new List<string>();
        for (var i = start; i < tokens.Count; i++)
        {
            var word = ExpectWord(tokens, i, line);
            var direction = Compiler.Directions8.FirstOrDefault(d => d.Equals(word, StringComparison.OrdinalIgnoreCase));
            if (direction is null) throw new ScriptException(line, $"direction inconnue « {word} »");
            if (result.Contains(direction)) throw new ScriptException(line, $"direction répétée « {word} »");
            result.Add(direction);
        }
        return result;
    }

    private static ReactionSite ParseSite(List<Tok> tokens, int line, bool main)
    {
        AgentRef Agent(int i)
        {
            var token = Expect(tokens, i, line, "un agent ou -1");
            if (token.Kind != TokKind.Number) return new AgentRef(null, ExpectName(tokens, i, line));
            if (token.Number < -1 || token.Number > int.MaxValue || token.Number != Math.Truncate(token.Number))
                throw new ScriptException(line, "identifiant d'agent invalide");
            return new AgentRef((int)token.Number, null);
        }

        var reactant = Agent(1);
        if (tokens.Count < 4 || !tokens[2].Is("->"))
            throw new ScriptException(line, "attendu : réactif -> produit");
        var product = Agent(3);
        var cursor = 4;
        int? source = main && reactant.Id != -1 ? 0 : null;
        if (cursor < tokens.Count && tokens[cursor].Is("source"))
        {
            var index = ExpectInt(tokens, ++cursor, line);
            if (index < -1) throw new ScriptException(line, "source invalide");
            source = index == -1 ? null : index;
            cursor++;
        }
        List<string>? directions = null;
        if (!main && cursor < tokens.Count && tokens[cursor].Is("directions"))
            directions = ReadDirections(tokens, cursor + 1, line);
        else
            EnsureEnd(tokens, cursor, line, tokens[0].Text);
        return new ReactionSite(line, reactant, product, source, directions);
    }

    private static string NormalizeCountOperator(List<Tok> tokens, ref int cursor, int line)
    {
        if (cursor >= tokens.Count) throw new ScriptException(line, "opérateur de count attendu");
        var token = tokens[cursor++];
        if (token.Is("is") || token.Is("=") || token.Is("=="))
        {
            if (cursor < tokens.Count && tokens[cursor].Is("not"))
            {
                cursor++;
                return "!=";
            }
            return "=";
        }
        if (token.Is("!=") || token.Is("<>") || token.Is("<") || token.Is("<=") ||
            token.Is(">") || token.Is(">="))
            return token.Text;
        throw new ScriptException(line, $"opérateur de count inconnu « {token.Text} »");
    }

    private static ReactionCount ParseCountLine(List<Tok> tokens, int line)
    {
        var token = Expect(tokens, 1, line, "un agent, -1 ou -2");
        AgentRef agent;
        if (token.Kind == TokKind.Number)
        {
            if (token.Number < -2 || token.Number > int.MaxValue || token.Number != Math.Truncate(token.Number))
                throw new ScriptException(line, "identifiant de comptage invalide");
            agent = new AgentRef((int)token.Number, null);
        }
        else
        {
            if (token.Is("any") || token.Is("all"))
                agent = new AgentRef(-1, null);
            else if (token.Is("empty") || token.Is("nothing"))
                agent = new AgentRef(-2, null);
            else
                agent = new AgentRef(null, ExpectName(tokens, 1, line));
        }
        var cursor = 2;
        var op = NormalizeCountOperator(tokens, ref cursor, line);
        var value = ExpectInt(tokens, cursor++, line);
        EnsureEnd(tokens, cursor, line, "count");
        return new ReactionCount(line, agent, op, value);
    }

    private static ReactionTransfer ParseTransferLine(List<Tok> tokens, int line)
    {
        if (tokens.Count < 4)
            throw new ScriptException(line, "attendu : transfer PROPRIÉTÉ copy|transfer|add|sub SOURCE [to PRODUIT]");
        var property = ExpectName(tokens, 1, line);
        var operation = ExpectWord(tokens, 2, line).ToLowerInvariant();
        if (operation is not ("copy" or "transfer" or "add" or "sub"))
            throw new ScriptException(line, "opération de transfert inconnue (copy, transfer, add ou sub)");
        var source = ExpectInt(tokens, 3, line);
        if (source < 1) throw new ScriptException(line, "source de transfert invalide (1 = centre, 2.. = voisins)");
        var cursor = 4;
        int? target = null;
        if (cursor < tokens.Count && (tokens[cursor].Is("to") || tokens[cursor].Is("vers")))
        {
            target = ExpectInt(tokens, cursor + 1, line);
            if (target < 1) throw new ScriptException(line, "produit cible invalide (1 = centre, 2.. = réactions)");
            cursor += 2;
        }
        EnsureEnd(tokens, cursor, line, "transfer");
        return new ReactionTransfer(line, property, operation, source, target);
    }

    private ReactionBlock ParseReactionBlock(LogicalItem header)
    {
        var words = Tokenize(header.Line, header.Group!);
        var pos = 1;
        int? id = words.Count > 1 && words[1].Kind == TokKind.Number
            ? ExpectNonNegativeInt(words, pos++, header.Line) : null;
        var name = ExpectString(words, pos++, header.Line);
        if (string.IsNullOrWhiteSpace(name)) throw new ScriptException(header.Line, "nom de comportement vide");
        EnsureEnd(words, pos, header.Line, "behaviour");
        ReactionSite? main = null;
        var neighbours = new List<ReactionSite>();
        double? probability = null;
        var enabled = true;
        var enabledSet = false;
        string? description = null;
        string? formula = null;
        var actions = new List<string>();
        var counts = new List<ReactionCount>();
        var transfers = new List<ReactionTransfer>();
        _pos++;
        while (!AtEnd && Current.Section == Section.Model && Current.Group == header.Group && Current.Text != "##")
        {
            var line = Current.Line;
            var tokens = Tokenize(line, Current.Text);
            switch (tokens[0].Text)
            {
                case "enabled":
                    if (enabledSet) throw new ScriptException(line, "enabled répété");
                    if (tokens.Count != 2 || !(tokens[1].Is("yes") || tokens[1].Is("no") ||
                                              tokens[1].Is("true") || tokens[1].Is("false")))
                        throw new ScriptException(line, "attendu : enabled yes|no");
                    enabled = tokens[1].Is("yes") || tokens[1].Is("true");
                    enabledSet = true;
                    break;
                case "description":
                    if (description is not null) throw new ScriptException(line, "description répétée");
                    description = ExpectString(tokens, 1, line);
                    EnsureEnd(tokens, 2, line, "description");
                    break;
                case "formula":
                    if (formula is not null) throw new ScriptException(line, "formula répétée");
                    formula = ExpectString(tokens, 1, line);
                    EnsureEnd(tokens, 2, line, "formula");
                    break;
                case "actions":
                    actions.Add(ExpectString(tokens, 1, line));
                    EnsureEnd(tokens, 2, line, "actions");
                    break;
                case "count":
                    counts.Add(ParseCountLine(tokens, line));
                    break;
                case "transfer":
                case "transfers":
                    transfers.Add(ParseTransferLine(tokens, line));
                    break;
                case "main":
                    if (main is not null) throw new ScriptException(line, "main répété");
                    main = ParseSite(tokens, line, true);
                    break;
                case "neighbour":
                    if (neighbours.Count == 8) throw new ScriptException(line, "huit voisins au maximum");
                    neighbours.Add(ParseSite(tokens, line, false));
                    break;
                case "probability":
                    if (probability.HasValue) throw new ScriptException(line, "probabilité répétée");
                    probability = ExpectNumber(tokens, 1, line);
                    if (probability is < 0 or > 1) throw new ScriptException(line, "probabilité hors de [0,1]");
                    EnsureEnd(tokens, 2, line, "probability");
                    break;
                default:
                    throw new ScriptException(line,
                        "attendu dans behaviour : enabled, probability, description, formula, actions, count, main, neighbour ou transfer");
            }
            _pos++;
        }
        if (main is null) throw new ScriptException(header.Line, "ligne main manquante");
        var reactiveCount = neighbours.Count + 1;
        foreach (var site in neighbours.Prepend(main))
        {
            if (site.Source is not int source) continue;
            if (source > neighbours.Count)
                throw new ScriptException(site.Line, "source hors du comportement");
            if ((source == 0 ? main : neighbours[source - 1]).Reactant.Id == -1)
                throw new ScriptException(site.Line, "une case vide ne peut pas transmettre un âge");
        }
        foreach (var transfer in transfers)
        {
            if (transfer.SourceReactive > reactiveCount)
                throw new ScriptException(transfer.Line, "source de transfert hors du comportement");
            if (transfer.TargetProduct is int target && target > reactiveCount)
                throw new ScriptException(transfer.Line, "produit cible hors du comportement");
        }
        return new ReactionBlock(header.Line, id, name, probability ?? 1, enabled, description, formula,
            actions, counts, transfers, main, neighbours, header.Labels);
    }

    private void ParseModelItem(LogicalItem item, List<Tok> tokens, Script script)
    {
        var line = item.Line;

        // p 0.2 — probabilité par défaut du bloc
        if (tokens[0].Is("p") && tokens.Count == 2)
        {
            _blockProbabilities[item.Group ?? ""] = tokens[1].Number;
            return;
        }

        // étiquette éventuelle : « Birth: »
        string? label = null;
        var start = 0;
        if (tokens.Count > 1 && tokens[0].Kind == TokKind.Word && tokens[1].Is(":"))
        {
            label = tokens[0].Text;
            start = 2;
        }

        var neighbour = false;
        if (tokens[start].Is("neighbour"))
        {
            neighbour = true;
            start++;
        }

        var subject = tokens[start].Text;
        start++;

        RuleKind kind;
        string? product = null;

        if (tokens[start].Is("->"))
        {
            kind = RuleKind.Transform;
            product = tokens[start + 1].Text;
            start += 2;
        }
        else if (tokens[start].Is("spawns"))
        {
            kind = RuleKind.Spawn;
            start++;
        }
        else if (tokens[start].Is("dies"))
        {
            kind = RuleKind.Die;
            start++;
        }
        else if (tokens[start].Is("reacts") && tokens[start + 1].Is("into"))
        {
            kind = RuleKind.Transform;
            product = tokens[start + 2].Text;
            start += 3;
        }
        else
        {
            throw new ScriptException(line, $"verbe inconnu « {tokens[start].Text} »");
        }

        Cond? condition = null;
        double probability = 1.0;
        var actions = new List<string>();

        if (start < tokens.Count && tokens[start].Is("when"))
        {
            var reader = new ConditionReader(tokens, start + 1, line);
            (condition, start) = reader.ReadOr();
        }

        if (start < tokens.Count && tokens[start].Is("p"))
        {
            probability = ExpectNumber(tokens, start + 1, line);
            start += 2;
        }
        else if (_blockProbabilities.TryGetValue(item.Group ?? "", out var blockProb))
        {
            probability = blockProb;
        }

        // actions : chaque groupe commence par « ; »
        while (start < tokens.Count)
        {
            if (!tokens[start].Is(";")) throw new ScriptException(line, $"texte inattendu « {tokens[start].Text} »");
            var sb = new StringBuilder();
            start++;
            while (start < tokens.Count && !tokens[start].Is(";")) AppendToken(sb, tokens[start++]);
            var text = sb.ToString().Trim();
            if (text.Length == 0) throw new ScriptException(line, "action vide");
            actions.Add(text);
        }

        script.Rules.Add(new Rule(line, label, item.Group, subject, neighbour, product, kind, condition,
            probability, actions, item.Labels));
    }

    private readonly Dictionary<string, double> _blockProbabilities = new(StringComparer.Ordinal);


    // -----------------------------------------------------------------------
    // process — états, durées, effets
    // -----------------------------------------------------------------------

    private void ParseProcessItem(LogicalItem item, Script script)
    {
        var line = item.Line;

        if (item.Text == "process")
        {
            script.Declarations.Add(new ProcessDecl(line, item.Subject!));
            return;
        }

        if (item.Text == "state")
        {
            var tokens = Tokenize(line, item.Group!);
            var name = tokens[0].Text;
            var index = 1;
            var color = index < tokens.Count && tokens[index].Is("[")
                ? ReadColor(tokens, ref index, line)
                : null;
            if (index < tokens.Count)
                throw new ScriptException(line, $"texte inattendu après l'état : « {tokens[index].Text} »");
            script.Declarations.Add(new StateDecl(line, item.Subject!, name, color));
            return;
        }

        var process = item.Subject
                      ?? throw new ScriptException(line, "règle de processus hors de tout # process");
        var state = item.Group
                    ?? throw new ScriptException(line, "une règle de processus doit être dans un ## état");

        var rule = Tokenize(line, item.Text);
        var head = rule[0];

        if (head.Is("stays"))
        {
            var steps = ExpectInt(rule, 1, line);
            if (rule.Count < 3 || !rule[2].Is("steps"))
                throw new ScriptException(line, "attendu « steps » après la durée");
            EnsureEnd(rule, 3, line, "durée de séjour");
            script.Declarations.Add(new StayDecl(line, process, state, steps));
            return;
        }

        if (head.Is("moves"))
        {
            var value = ExpectNumber(rule, 1, line);
            EnsureEnd(rule, 2, line, "mobilité");
            script.Declarations.Add(new StateEffectDecl(line, process, state, "moves", "", value));
            return;
        }

        if (head.Is("produces") || head.Is("absorbs") || head.Is("lets"))
        {
            var field = ExpectWord(rule, 1, line);
            var value = ExpectNumber(rule, 2, line);
            EnsureEnd(rule, 3, line, $"effet « {head.Text.ToLowerInvariant()} »");
            script.Declarations.Add(new StateEffectDecl(line, process, state, head.Text.ToLowerInvariant(), field, value));
            return;
        }

        if (head.Is("becomes"))
        {
            var target = ExpectWord(rule, 1, line);
            var (period, nextToken) = ReadPeriod(rule, 2, line);
            var (condition, end) = ReadTrailingCondition(rule, nextToken, line);
            EnsureEnd(rule, end, line, "sortie d'état");
            script.Declarations.Add(new TransitionDecl(line, process, state, target, condition, null,
                TransitionKind.Becomes, period, item.Labels));
            return;
        }

        if (head.Is("dies"))
        {
            var index = 1;
            int? after = null;
            if (index < rule.Count && rule[index].Is("after"))
            {
                after = ExpectInt(rule, index + 1, line);
                index += 2;
                if (index < rule.Count && rule[index].Is("steps")) index++;
            }

            var (condition, end) = ReadTrailingCondition(rule, index, line);
            EnsureEnd(rule, end, line, "sortie d'état");
            script.Declarations.Add(new TransitionDecl(line, process, state, null, condition, after,
                TransitionKind.Dies, Labels: item.Labels));
            return;
        }

        // a neighbour Cell becomes Infected ...
        var cursor = 0;
        if (head.Is("a") && rule.Count > 1 && rule[1].Is("neighbour")) cursor = 2;
        else if (head.Is("neighbour")) cursor = 1;

        if (cursor > 0)
        {
            var neighbour = ExpectWord(rule, cursor, line);
            if (rule.Count <= cursor + 1 || !rule[cursor + 1].Is("becomes"))
                throw new ScriptException(line, "attendu « becomes » après le type du voisin");
            var to = ExpectWord(rule, cursor + 2, line);
            var (period, next) = ReadPeriod(rule, cursor + 3, line);
            var (condition, end) = ReadTrailingCondition(rule, next, line);
            EnsureEnd(rule, end, line, "action de voisinage");
            script.Declarations.Add(new StateReactionDecl(line, process, state, neighbour, to, condition, period, item.Labels));
            return;
        }

        if (head.Is("remembers") || head.Is("remembersValue"))
            throw new ScriptException(line,
                "la mémoire par agent n'existe pas dans .nbd2 : une cellule ne connaît que son agent et son âge");
        if (head.Is("waits") || head.Is("await"))
            throw new ScriptException(line,
                "une attente d'événement n'existe pas dans .nbd2 : le moteur avance par pas, sans file d'échéances");
        if (head.Is("parallel") || head.Is("simultaneously"))
            throw new ScriptException(line,
                "deux rythmes dans un même état ne sont pas exprimables : découpez l'état, ou passez par un modificateur");

        throw new ScriptException(line, $"règle de processus inconnue « {head.Text} »");
    }

    /// <summary>Lit « every N steps », ou rien.</summary>
    private static (int? Period, int Next) ReadPeriod(List<Tok> tokens, int index, int line)
    {
        if (index >= tokens.Count || !tokens[index].Is("every")) return (null, index);
        var period = ExpectInt(tokens, index + 1, line);
        if (period <= 0) throw new ScriptException(line, "la période doit être strictement positive");
        var cursor = index + 2;
        if (cursor < tokens.Count && tokens[cursor].Is("steps")) cursor++;
        return (period, cursor);
    }

    /// <summary>Lit « when CONDITION » à partir de l'index, ou rien du tout.</summary>
    private static (Cond? Condition, int Next) ReadTrailingCondition(List<Tok> tokens, int index, int line)
    {
        if (index >= tokens.Count) return (null, index);
        if (!tokens[index].Is("when"))
            throw new ScriptException(line, $"texte inattendu « {tokens[index].Text} »");
        var (condition, next) = new ConditionReader(tokens, index + 1, line).ReadOr();
        return (condition, next);
    }

    /// <summary>Refuse tout ce qui reste : une forme acceptée doit être entièrement lue.</summary>
    private static void EnsureEnd(List<Tok> tokens, int index, int line, string context)
    {
        if (index >= tokens.Count) return;
        var rest = tokens[index].Text;
        if (rest == "every")
            throw new ScriptException(line,
                $"{context} : un effet est permanent, il ne peut pas avoir de rythme. " +
                "Utilisez un modificateur (« every N steps: ... » dans # modifiers)");
        throw new ScriptException(line, $"{context} : texte inattendu « {rest} »");
    }

    // -----------------------------------------------------------------------
    // systems — systèmes d'équations et noyaux
    // -----------------------------------------------------------------------

    private readonly List<SystemBuilder> _systemBuilders = new();
    private readonly Dictionary<string, SystemBuilder> _systemByName = new(StringComparer.Ordinal);
    private SystemBuilder? _openSystem;

    private sealed class SystemBuilder
    {
        public required int Line { get; init; }
        public required string Name { get; init; }
        public string? Description { get; set; }
        public int? Id { get; set; }
        public bool Enabled { get; set; } = true;
        public string Kind { get; set; } = "ode";
        public string Method { get; set; } = "euler";
        public double Dt { get; set; } = 1.0;
        public int Substeps { get; set; } = 1;
        public EquationTargetSpec? Target { get; set; }
        public List<EquationSpec> Equations { get; } = new();
        public KernelSpec? Kernel { get; set; }
        public List<InitialConditionSpec> Initial { get; } = new();
        public IReadOnlyList<string>? Labels { get; set; }

        public EquationSystemDecl Build() => new(Line, Name, Description, Id, Enabled, Kind, Method, Dt,
            Substeps, Target!, Equations, Kernel, Initial, Labels);
    }

    private void ParseSystemItem(LogicalItem item, Script script)
    {
        var line = item.Line;
        var text = item.Text.Trim();
        if (text.StartsWith("system", StringComparison.Ordinal) &&
            (text.Length == 6 || char.IsWhiteSpace(text[6])))
        {
            ParseSystemHeader(item);
            return;
        }

        if (_openSystem is null)
            throw new ScriptException(line,
                "un système commence par : system \"Nom\" ode|field|kernel|formula …");

        if (text.StartsWith("initial", StringComparison.Ordinal) &&
            (text.Length == 7 || char.IsWhiteSpace(text[7])))
        {
            if (_openSystem.Kind == "ode")
                throw new ScriptException(line,
                    $"système « {_openSystem.Name} » : « initial » est interdit pour un système ode");
            var (field, expression) = ParseInitialLine(line, text);
            _openSystem.Initial.Add(new InitialConditionSpec(line, field, expression));
            return;
        }

        var (state, rate) = ParseEquationLine(line, text);
        if (_openSystem.Kind == "kernel")
            throw new ScriptException(line,
                $"le système kernel « {_openSystem.Name} » n'a pas d'équation « d({state})/dt »");
        _openSystem.Equations.Add(new EquationSpec(line, state, rate));
    }

    private void ParseSystemHeader(LogicalItem item)
    {
        var line = item.Line;
        var tokens = Tokenize(line, item.Text);
        if (tokens.Count < 2 || tokens[1].Kind != TokKind.String)
            throw new ScriptException(line,
                "attendu le nom du système entre guillemets : system \"Nom\" ode|field|kernel …");
        var name = tokens[1].Text;
        if (string.IsNullOrWhiteSpace(name))
            throw new ScriptException(line, "le nom du système ne peut pas être vide");
        if (_systemByName.ContainsKey(name))
            throw new ScriptException(line, $"système « {name} » déclaré deux fois");

        string? kind = null;
        string? preset = null;
        var method = "euler";
        var dt = 1.0;
        var substeps = 1;
        bool enabled = true;
        int? id = null;
        string? description = null;
        EquationTargetSpec? target = null;
        KernelSpec? kernel = null;

        var i = 2;
        while (i < tokens.Count && !tokens[i].Is("on"))
        {
            var token = tokens[i];
            if (token.Kind == TokKind.Word)
            {
                var word = token.Text.ToLowerInvariant();
                if (word is "ode" or "field" or "edp" or "kernel" or "formula" or "champ")
                {
                    if (kind is not null)
                        throw new ScriptException(line, $"type de système répété « {word} » (déjà {kind})");
                    kind = word switch
                    {
                        "edp" => "field",
                        "champ" => "formula",
                        _ => word,
                    };
                    i++;
                    if (kind == "kernel")
                    {
                        if (i < tokens.Count && tokens[i].Is("preset")) i++;
                        if (i >= tokens.Count || tokens[i].Kind != TokKind.Word)
                            throw new ScriptException(line,
                                "attendu le preset du noyau après « kernel » : lenia ou smoothlife");
                        preset = tokens[i].Text.ToLowerInvariant();
                        i++;
                        if (preset is not ("lenia" or "smoothlife"))
                            throw new ScriptException(line,
                                $"preset de noyau inconnu « {preset} » (attendu : lenia, smoothlife)");
                    }

                    continue;
                }

                if (word == "method")
                {
                    var methodName = ExpectWord(tokens, i + 1, line).ToLowerInvariant();
                    if (methodName != "euler")
                        throw new ScriptException(line,
                            $"méthode d'intégration inconnue « {methodName} » (attendu : euler)");
                    method = methodName;
                    i += 2;
                    continue;
                }

                if (word == "euler")
                {
                    method = "euler";
                    i++;
                    continue;
                }

                if (word == "dt")
                {
                    dt = ExpectNumber(tokens, i + 1, line);
                    if (dt <= 0) throw new ScriptException(line, "dt doit être strictement positif");
                    i += 2;
                    continue;
                }

                if (word == "substeps")
                {
                    substeps = ExpectInt(tokens, i + 1, line);
                    if (substeps < 1) throw new ScriptException(line, "substeps doit être au moins 1");
                    i += 2;
                    continue;
                }

                if (word == "description")
                {
                    description = ExpectString(tokens, i + 1, line);
                    i += 2;
                    continue;
                }

                if (word == "id")
                {
                    id = ExpectNonNegativeInt(tokens, i + 1, line);
                    i += 2;
                    continue;
                }

                if (word == "disabled")
                {
                    enabled = false;
                    i++;
                    continue;
                }
            }

            throw new ScriptException(line,
                $"texte inattendu « {token.Text} » dans l'en-tête du système " +
                "(attendu : ode|field|edp|kernel|formula|champ, method, dt, substeps, description, id, on …)");
        }

        if (kind is null)
            throw new ScriptException(line,
                "type du système attendu après le nom : ode, field (edp), kernel ou formula (champ)");
        if (i >= tokens.Count || !tokens[i].Is("on"))
            throw new ScriptException(line,
                "attendu « on agent …, on variables, on field … ou on fields … » après l'en-tête");
        i++;

        if (kind == "ode")
        {
            if (i >= tokens.Count || tokens[i].Kind != TokKind.Word)
                throw new ScriptException(line, "attendu « on agent Agent » ou « on variables »");
            var targetKind = tokens[i].Text.ToLowerInvariant();
            i++;
            if (targetKind == "agent")
            {
                var grain = ExpectWord(tokens, i, line);
                i++;
                EnsureEnd(tokens, i, line, "cible du système ode");
                target = new EquationTargetSpec(line, "agent", grain, null);
            }
            else if (targetKind == "variables")
            {
                EnsureEnd(tokens, i, line, "cible du système ode");
                target = new EquationTargetSpec(line, "variables", null, null);
            }
            else
            {
                throw new ScriptException(line,
                    $"un système ode cible « on agent Agent » ou « on variables », pas « {targetKind} »");
            }
        }
        else if (kind == "field" || kind == "formula")
        {
            if (i >= tokens.Count || tokens[i].Kind != TokKind.Word)
                throw new ScriptException(line, "attendu « on field Champ » ou « on fields A, B »");
            var targetKind = tokens[i].Text.ToLowerInvariant();
            i++;
            if (targetKind == "field")
            {
                var field = ExpectWord(tokens, i, line);
                i++;
                EnsureEnd(tokens, i, line, "cible du système field");
                target = new EquationTargetSpec(line, "field", null, new[] { field });
            }
            else if (targetKind == "fields")
            {
                var fields = new List<string>();
                while (i < tokens.Count)
                {
                    var token = tokens[i];
                    if (token.Is(","))
                    {
                        i++;
                        continue;
                    }

                    if (token.Kind != TokKind.Word)
                        throw new ScriptException(line,
                            $"nom de champ attendu dans « on fields », trouvé « {token.Text} »");
                    fields.Add(token.Text);
                    i++;
                }

                if (fields.Count == 0)
                    throw new ScriptException(line, "« on fields » attend au moins un nom de champ");
                target = new EquationTargetSpec(line, "field", null, fields);
            }
            else
            {
                throw new ScriptException(line,
                    $"un système {kind} cible « on field Champ » ou « on fields A, B », pas « {targetKind} »");
            }
        }
        else
        {
            if (i >= tokens.Count || !tokens[i].Is("field"))
                throw new ScriptException(line,
                    "un système kernel cible un seul champ : « on field Champ »");
            i++;
            var field = ExpectWord(tokens, i, line);
            i++;
            target = new EquationTargetSpec(line, "field", null, new[] { field });
            kernel = ParseKernelOptions(tokens, i, preset!, line);
        }

        var builder = new SystemBuilder
        {
            Line = line,
            Name = name,
            Description = description,
            Id = id,
            Enabled = enabled,
            Kind = kind,
            Method = method,
            Dt = dt,
            Substeps = substeps,
            Target = target,
            Kernel = kernel,
            Labels = item.Labels,
        };
        _systemByName[name] = builder;
        _systemBuilders.Add(builder);
        _openSystem = builder;
    }

    private static KernelSpec ParseKernelOptions(List<Tok> tokens, int start, string preset, int line)
    {
        int? radius = null;
        int? innerRadius = null;
        string? core = null;
        int? rank = null;
        List<double>? beta = null;
        string? growth = null;
        double? mu = null;
        double? sigma = null;
        double? birth1 = null;
        double? birth2 = null;
        double? survival1 = null;
        double? survival2 = null;
        double? alphaN = null;
        double? alphaM = null;

        var i = start;
        while (i < tokens.Count)
        {
            var keyToken = tokens[i];
            if (keyToken.Kind != TokKind.Word)
                throw new ScriptException(line,
                    $"option de noyau attendue, trouvé « {keyToken.Text} »");
            var key = keyToken.Text.ToLowerInvariant();
            i++;

            if (preset == "lenia")
            {
                switch (key)
                {
                    case "radius":
                        radius = ExpectInt(tokens, i++, line);
                        if (radius <= 0) throw new ScriptException(line, "radius doit être au moins 1");
                        break;
                    case "core":
                        core = ExpectWord(tokens, i++, line).ToLowerInvariant();
                        if (core is not ("polynomial" or "exponential" or "rectangular"))
                            throw new ScriptException(line,
                                $"core de noyau inconnu « {core} » (attendu : polynomial, exponential, rectangular)");
                        break;
                    case "rank":
                        rank = ExpectInt(tokens, i++, line);
                        if (rank < 1) throw new ScriptException(line, "rank doit être au moins 1");
                        break;
                    case "beta":
                    {
                        var values = new List<double>();
                        while (i < tokens.Count && (tokens[i].Kind == TokKind.Number || tokens[i].Is(",")))
                        {
                            if (tokens[i].Kind == TokKind.Number) values.Add(ExpectNumber(tokens, i, line));
                            i++;
                        }

                        if (values.Count == 0)
                            throw new ScriptException(line, "beta attend au moins un nombre");
                        beta = values;
                        break;
                    }
                    case "growth":
                        growth = ExpectWord(tokens, i++, line).ToLowerInvariant();
                        if (growth is not ("gaussian" or "polynomial" or "rectangular"))
                            throw new ScriptException(line,
                                $"growth de noyau inconnu « {growth} » (attendu : gaussian, polynomial, rectangular)");
                        break;
                    case "mu":
                        mu = ExpectNumber(tokens, i++, line);
                        break;
                    case "sigma":
                        sigma = ExpectNumber(tokens, i++, line);
                        break;
                    default:
                        throw new ScriptException(line,
                            $"option de noyau lenia inconnue « {keyToken.Text} » " +
                            "(attendu : radius, core, rank, beta, growth, mu, sigma)");
                }
            }
            else
            {
                switch (key)
                {
                    case "inner":
                        innerRadius = ExpectInt(tokens, i++, line);
                        if (innerRadius <= 0) throw new ScriptException(line, "inner doit être au moins 1");
                        break;
                    case "outer":
                        radius = ExpectInt(tokens, i++, line);
                        if (radius <= 0) throw new ScriptException(line, "outer doit être au moins 1");
                        break;
                    case "birth":
                        birth1 = ExpectNumber(tokens, i++, line);
                        birth2 = ExpectNumber(tokens, i++, line);
                        break;
                    case "survival":
                        survival1 = ExpectNumber(tokens, i++, line);
                        survival2 = ExpectNumber(tokens, i++, line);
                        break;
                    case "alpha":
                        alphaN = ExpectNumber(tokens, i++, line);
                        alphaM = ExpectNumber(tokens, i++, line);
                        break;
                    default:
                        throw new ScriptException(line,
                            $"option de noyau smoothlife inconnue « {keyToken.Text} » " +
                            "(attendu : inner, outer, birth, survival, alpha)");
                }
            }
        }

        return new KernelSpec(line, preset, radius, innerRadius, core, rank, beta, growth, mu, sigma,
            birth1, birth2, survival1, survival2, alphaN, alphaM);
    }

    private static (string Field, string Expression) ParseInitialLine(int line, string text)
    {
        var trimmed = text.Trim();
        var rest = trimmed.Length > 7 ? trimmed[7..].TrimStart() : string.Empty;
        var equal = rest.IndexOf('=');
        if (equal < 0)
            throw new ScriptException(line,
                "attendu « initial NomChamp = expression »");
        var field = rest[..equal].Trim();
        var expression = rest[(equal + 1)..].Trim();
        if (!IsEquationStateName(field))
            throw new ScriptException(line,
                $"nom de champ invalide « {field} » dans « initial {field} = … »");
        if (expression.Length == 0)
            throw new ScriptException(line,
                $"condition initiale du champ « {field} » sans expression");
        return (field, expression);
    }

    private static (string State, string Rate) ParseEquationLine(int line, string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0 || trimmed[0] != 'd')
            throw new ScriptException(line,
                "attendu « d(nom)/dt = expression » ou un en-tête « system \"Nom\" … »");

        var i = 1;
        while (i < trimmed.Length && char.IsWhiteSpace(trimmed[i])) i++;
        if (i >= trimmed.Length || trimmed[i] != '(')
            throw new ScriptException(line,
                "attendu « d(nom)/dt = expression » (parenthèse ouvrante après d)");
        var close = trimmed.IndexOf(')', i + 1);
        if (close < 0)
            throw new ScriptException(line, "parenthèse fermante attendue après le nom d'état");
        var state = trimmed[(i + 1)..close].Trim();
        if (!IsEquationStateName(state))
            throw new ScriptException(line,
                $"nom d'état invalide « {state} » dans « d({state})/dt »");

        var rest = trimmed[(close + 1)..].TrimStart();
        if (!rest.StartsWith("/dt", StringComparison.Ordinal))
            throw new ScriptException(line, $"attendu « /dt = » après d({state})");
        rest = rest[3..].TrimStart();
        if (!rest.StartsWith('='))
            throw new ScriptException(line, $"attendu « = » après d({state})/dt");
        var rate = rest[1..].Trim();
        if (rate.Length == 0)
            throw new ScriptException(line, $"équation « d({state})/dt » sans taux");
        return (state, rate);
    }

    private static bool IsEquationStateName(string name)
    {
        if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_')) return false;
        for (var i = 1; i < name.Length; i++)
            if (!(char.IsLetterOrDigit(name[i]) || name[i] == '_')) return false;
        return true;
    }

    // -----------------------------------------------------------------------
    // start
    // -----------------------------------------------------------------------

    private static StartItem ParseStart(LogicalItem item, List<Tok> tokens)
    {
        var line = item.Line;
        if (tokens[0].Kind == TokKind.Number)
        {
            var count = ExpectInt(tokens, 0, line);
            var agent = ExpectName(tokens, 1, line);
            if (tokens.Count < 3 || !tokens[2].Is("random"))
                throw new ScriptException(line, "attendu « random » après le nom de l'agent");
            EnsureEnd(tokens, 3, line, "état initial");
            return new StartRandom(line, count, agent);
        }

        var name = tokens[0].Text;
        if (tokens.Count >= 2 && tokens[1].Is("random")) return new StartRandom(line, 1, name);
        if (tokens.Count >= 3 && tokens[1].Is("in") && tokens[2].Is("rect"))
        {
            if (tokens.Count < 14 || !tokens[3].Is("(") || !tokens[5].Is(",") || !tokens[7].Is(")") ||
                !tokens[8].Is("-") || !tokens[9].Is("(") || !tokens[11].Is(",") || !tokens[13].Is(")"))
                throw new ScriptException(line, "attendu « Agent in rect (x1, y1)-(x2, y2) »");
            var x1 = ExpectInt(tokens, 4, line);
            var y1 = ExpectInt(tokens, 6, line);
            var x2 = ExpectInt(tokens, 10, line);
            var y2 = ExpectInt(tokens, 12, line);
            EnsureEnd(tokens, 14, line, "état initial");
            return new StartRect(line, name, x1, y1, x2, y2);
        }

        if (tokens.Count >= 6 && tokens[1].Is("in") && tokens[2].Is("("))
        {
            var x = ExpectInt(tokens, 3, line);
            var y = ExpectInt(tokens, 5, line);
            return new StartAt(line, name, x, y);
        }

        throw new ScriptException(line,
            "forme d'état initial inconnue (attendu : « 200 Cell random », « Cell in (x,y) » ou « Cell in rect (x1,y1)-(x2,y2) »)");
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    /// <summary>Lit « [Couleur] » et avance l'index au-delà du crochet fermant.</summary>
    private static string ReadColor(List<Tok> tokens, ref int index, int line)
    {
        if (!tokens[index].Is("[")) throw new ScriptException(line, "couleur attendue entre crochets");
        if (index + 1 >= tokens.Count) throw new ScriptException(line, "couleur absente entre les crochets");
        var color = tokens[index + 1];
        if (color.Kind != TokKind.Word)
            throw new ScriptException(line, $"couleur invalide « {color.Text} »");
        if (index + 2 >= tokens.Count || !tokens[index + 2].Is("]"))
            throw new ScriptException(line, "crochet fermant attendu après la couleur");
        index += 3;
        return color.Text;
    }

    private static Tok Expect(List<Tok> tokens, int index, int line, string what)
    {
        if (index >= tokens.Count) throw new ScriptException(line, $"attendu {what} en fin d'objet");
        return tokens[index];
    }

    private static int ExpectInt(List<Tok> tokens, int index, int line)
    {
        var token = Expect(tokens, index, line, "un nombre entier");
        if (token.Kind != TokKind.Number || token.Number != Math.Floor(token.Number))
            throw new ScriptException(line, $"attendu un entier, trouvé « {token.Text} »");
        return (int)token.Number;
    }

    private static double ExpectNumber(List<Tok> tokens, int index, int line)
    {
        var token = Expect(tokens, index, line, "un nombre");
        if (token.Kind != TokKind.Number) throw new ScriptException(line, $"attendu un nombre, trouvé « {token.Text} »");
        return token.Number;
    }

    private static string ExpectWord(List<Tok> tokens, int index, int line)
    {
        var token = Expect(tokens, index, line, "un nom");
        if (token.Kind != TokKind.Word) throw new ScriptException(line, $"attendu un nom, trouvé « {token.Text} »");
        return token.Text;
    }

    private static string ExpectName(List<Tok> tokens, int index, int line)
    {
        var token = Expect(tokens, index, line, "un nom");
        if (token.Kind is not (TokKind.Word or TokKind.String))
            throw new ScriptException(line, $"attendu un nom, trouvé « {token.Text} »");
        return token.Text;
    }

    private static int ExpectNonNegativeInt(List<Tok> tokens, int index, int line)
    {
        var value = ExpectInt(tokens, index, line);
        if (value < 0) throw new ScriptException(line, "identifiant négatif");
        return value;
    }

    private static string ExpectString(List<Tok> tokens, int index, int line)
    {
        var token = Expect(tokens, index, line, "une chaîne entre guillemets");
        if (token.Kind != TokKind.String) throw new ScriptException(line, $"attendu une chaîne, trouvé « {token.Text} »");
        return token.Text;
    }

    // -----------------------------------------------------------------------
    // Conditions
    // -----------------------------------------------------------------------

    /// <summary>Attributs de présentation acceptés après « with » : ils terminent la clause.</summary>
    private static readonly HashSet<string> AgentAttributeNames = new(StringComparer.Ordinal)
        { "mob", "life", "icon", "size", "desc", "walls", "directions" };

    /// <summary>
    /// Lit la liste de `with` : un mot seul est un tag, un mot suivi d'un nombre est une
    /// propriété (`with Active, masse 20`). Les virgules sont facultatives.
    /// </summary>
    private static void ReadCharacteristics(
        List<Tok> tokens, ref int cursor, int line,
        List<string> tags, Dictionary<string, string> properties)
    {
        while (cursor < tokens.Count && !tokens[cursor].Is("[") && !tokens[cursor].Is("without"))
        {
            var token = tokens[cursor];
            if (token.Is(","))
            {
                cursor++;
                continue;
            }

            // « agent X [Lime] with masse 10 mob 0.8 » : mob, life, icon, size, desc, walls
            // sont des attributs de l'agent, pas des propriétés
            if (token.Kind == TokKind.Word && AgentAttributeNames.Contains(token.Text))
                break;

            if (token.Kind != TokKind.Word)
                throw new ScriptException(line, $"caractéristique inattendue « {token.Text} »");

            var name = token.Text;
            cursor++;
            if (cursor < tokens.Count && IsValueStart(tokens[cursor]))
            {
                properties[name] = ReadGroupedValue(tokens, ref cursor, line);
            }
            else
            {
                tags.Add(name);
            }
        }
    }

    /// <summary>Vrai si le token peut commencer la valeur d'une propriété dans <c>with</c>.</summary>
    private static bool IsValueStart(Tok token) =>
        token.Kind is TokKind.Number or TokKind.String ||
        token.Is("[") || token.Is("(") ||
        (token.Kind == TokKind.Word && (token.Is("true") || token.Is("false")));

    /// <summary>
    /// Lit une valeur simple ou un littéral entre crochets/parenthèses (vecteur, matrice)
    /// dans une clause <c>with</c> et rend son texte.
    /// </summary>
    private static string ReadGroupedValue(List<Tok> tokens, ref int cursor, int line)
    {
        var start = cursor;
        var first = tokens[cursor];
        if (first.Kind == TokKind.String)
        {
            cursor++;
            return first.Text;
        }

        if (first.Kind == TokKind.Number || first.Kind == TokKind.Word)
        {
            cursor++;
            return first.Text;
        }

        var depth = 0;
        for (; cursor < tokens.Count; cursor++)
        {
            var token = tokens[cursor];
            if (token.Is("[") || token.Is("(")) depth++;
            else if (token.Is("]") || token.Is(")"))
            {
                depth--;
                if (depth == 0)
                {
                    cursor++;
                    return PropertyLiteral.RenderTokens(tokens, start, cursor);
                }
            }
        }

        throw new ScriptException(line, "littéral entre crochets ou parenthèses non fermé");
    }

    /// <summary>Lit `without` : des noms de tags, de propriétés ou de comportements.</summary>
    private static void ReadWithout(List<Tok> tokens, ref int cursor, int line, List<string> without)
    {
        while (cursor < tokens.Count && !tokens[cursor].Is("["))
        {
            var token = tokens[cursor];
            if (token.Is(","))
            {
                cursor++;
                continue;
            }

            if (token.Kind != TokKind.Word)
                throw new ScriptException(line, $"nom inattendu après « without » : « {token.Text} »");
            without.Add(token.Text);
            cursor++;
        }
    }

    private sealed class ConditionReader
    {
        private readonly List<Tok> _tokens;
        private readonly int _line;
        private int _pos;

        public ConditionReader(List<Tok> tokens, int pos, int line)
        {
            _tokens = tokens;
            _pos = pos;
            _line = line;
        }

        private bool AtEnd => _pos >= _tokens.Count;

        private Tok Peek => _tokens[_pos];

        public (Cond Cond, int Next) ReadOr()
        {
            var items = new List<Cond> { ReadAnd() };
            while (!AtEnd && (Peek.Is("or") || Peek.Is("||")))
            {
                _pos++;
                items.Add(ReadAnd());
            }

            return (items.Count == 1 ? items[0] : new OrCond(items), _pos);
        }

        private Cond ReadAnd()
        {
            var items = new List<Cond> { ReadNot() };
            while (!AtEnd && (Peek.Is("and") || Peek.Is("&&")))
            {
                _pos++;
                items.Add(ReadNot());
            }

            return items.Count == 1 ? items[0] : new AndCond(items);
        }

        private Cond ReadNot()
        {
            if (!AtEnd && (Peek.Is("not") || Peek.Is("!")))
            {
                _pos++;
                return new NotCond(ReadNot());
            }

            return ReadPrimary();
        }

        private Cond ReadPrimary()
        {
            if (AtEnd) throw new ScriptException(_line, "condition incomplète");
            if (Peek.Is("("))
            {
                _pos++;
                var (inner, _) = ReadOr();
                if (AtEnd || !Peek.Is(")")) throw new ScriptException(_line, "parenthèse non fermée dans la condition");
                _pos++;
                return inner;
            }

            return ReadAtom();
        }

        private Cond ReadAtom()
        {
            var token = Peek;

            if (token.Is("finds")) return ReadFinds();

            if (token.Is("get") && _pos + 1 < _tokens.Count && _tokens[_pos + 1].Is("("))
                return ReadGlobal();

            if (token.Kind == TokKind.Label)
            {
                _pos++;
                var label = token.Text[1..];
                if (AtEnd || !Peek.Is("is"))
                    throw new ScriptException(_line,
                        $"attendu « is » après « {token.Text} » (exemple : {token.Text} is active)");
                _pos++;
                if (AtEnd || Peek.Kind != TokKind.Word)
                    throw new ScriptException(_line,
                        $"attendu active, inactive ou partially active après « {token.Text} is »");
                var state = Peek.Text.ToLowerInvariant();
                _pos++;
                switch (state)
                {
                    case "active":
                        return new LabelStateCond(label, LabelState.Active);
                    case "inactive":
                        return new LabelStateCond(label, LabelState.Inactive);
                    case "partially":
                    case "partly":
                        if (AtEnd || Peek.Text.ToLowerInvariant() != "active")
                            throw new ScriptException(_line, $"attendu « active » après « {state} »");
                        _pos++;
                        return new LabelStateCond(label, LabelState.Partial);
                    default:
                        throw new ScriptException(_line,
                            $"état de label inconnu « {state} » (attendu : active, inactive, partially active)");
                }
            }

            if (token.Is("at") && _pos + 1 < _tokens.Count && _tokens[_pos + 1].Is("step"))
            {
                _pos += 2;
                var value = ExpectInt(_tokens, _pos, _line);
                _pos++;
                return new MeasureCond("step", "==", value, false);
            }

            if (token.Is("step"))
            {
                _pos++;
                var op = ReadOp();
                var value = ExpectInt(_tokens, _pos, _line);
                _pos++;
                return new MeasureCond("step", op, value, false);
            }

            if (token.Kind != TokKind.Word) throw new ScriptException(_line, $"condition inattendue « {token.Text} »");

            if (token.Is("measure") && _pos + 1 < _tokens.Count && _tokens[_pos + 1].Is("("))
                return ReadMeasureRef();

            _pos++;
            var name = token.Text;
            var near = false;
            if (!AtEnd && Peek.Is("in"))
            {
                _pos++;
                if (AtEnd || !Peek.Is("near")) throw new ScriptException(_line, "attendu « near » après « in »");
                _pos++;
                near = true;
            }

            // valeur at (dx, dy) : propriété lue à un décalage de la case courante
            int? dx = null;
            int? dy = null;
            if (!AtEnd && Peek.Is("at"))
            {
                if (near) throw new ScriptException(_line, "« in near » et « at (dx, dy) » ne vont pas ensemble");
                _pos++;
                if (AtEnd || !Peek.Is("(")) throw new ScriptException(_line, "attendu « ( » après « at »");
                _pos++;
                dx = ReadOffset("at (dx, dy)");
                if (AtEnd || !Peek.Is(",")) throw new ScriptException(_line, "attendu « , » dans « at (dx, dy) »");
                _pos++;
                dy = ReadOffset("at (dx, dy)");
                if (AtEnd || !Peek.Is(")")) throw new ScriptException(_line, "attendu « ) » dans « at (dx, dy) »");
                _pos++;
            }

            var comparison = ReadOp();
            if (AtEnd) throw new ScriptException(_line, "valeur attendue après la comparaison");

            // texte ou booléen : comparaison de propriété, le littéral est déjà en forme
            if (Peek.Kind == TokKind.String)
            {
                var literal = "\"" + Peek.Text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
                _pos++;
                return new PropertyCond(name, comparison, literal, dx, dy);
            }

            if (Peek.Kind == TokKind.Word && (Peek.Is("true") || Peek.Is("false")))
            {
                var literal = Peek.Text.ToLowerInvariant();
                _pos++;
                return new PropertyCond(name, comparison, literal, dx, dy);
            }

            // champ comparé à un autre champ : C at (1, 0) > C, ou C >= D (le membre de
            // droite est lu sur la case courante) ; le compilateur vérifie qu'il s'agit de champs.
            if (Peek.Kind == TokKind.Word)
            {
                if (near)
                    throw new ScriptException(_line, "« in near » n'est pas encore implémenté pour comparer deux champs");
                var other = Peek.Text;
                _pos++;
                int? odx = null;
                int? ody = null;
                if (!AtEnd && Peek.Is("at"))
                {
                    _pos++;
                    if (AtEnd || !Peek.Is("(")) throw new ScriptException(_line, "attendu « ( » après « at »");
                    _pos++;
                    odx = ReadOffset("at (dx, dy)");
                    if (AtEnd || !Peek.Is(",")) throw new ScriptException(_line, "attendu « , » dans « at (dx, dy) »");
                    _pos++;
                    ody = ReadOffset("at (dx, dy)");
                    if (AtEnd || !Peek.Is(")")) throw new ScriptException(_line, "attendu « ) » dans « at (dx, dy) »");
                    _pos++;
                }
                return new FieldCompareCond(name, comparison, dx, dy, other, odx, ody);
            }

            var constant = ExpectNumber(_tokens, _pos, _line);
            _pos++;
            if (dx is not null)
                return new PropertyCond(name, comparison, NumberText(constant), dx, dy);
            return new MeasureCond(name, comparison, constant, near);
        }

        /// <summary>
        /// <c>measure("Nom", "propriete") op VALEUR</c> : lit une propriété de mesure et la compare
        /// à un nombre ou à une variable globale <c>get(P, nom)</c>.
        /// </summary>
        private Cond ReadMeasureRef()
        {
            _pos += 2; // measure (
            if (AtEnd || Peek.Kind != TokKind.String)
                throw new ScriptException(_line, "attendu le nom de la mesure entre guillemets");
            var measure = Peek.Text;
            _pos++;
            if (AtEnd || !Peek.Is(","))
                throw new ScriptException(_line, "attendu « , » dans measure(\"Nom\", \"propriete\")");
            _pos++;
            if (AtEnd || Peek.Kind != TokKind.String)
                throw new ScriptException(_line, "attendu le nom de la propriété de mesure entre guillemets");
            var property = Peek.Text;
            _pos++;
            if (AtEnd || !Peek.Is(")"))
                throw new ScriptException(_line, "attendu « ) » après la propriété de la mesure");
            _pos++;
            var op = ReadOp();
            if (AtEnd) throw new ScriptException(_line, "valeur attendue après la comparaison de mesure");
            string right;
            if (Peek.Is("get") && _pos + 1 < _tokens.Count && _tokens[_pos + 1].Is("("))
            {
                _pos += 2; // get (
                if (AtEnd || !Peek.Is("P"))
                    throw new ScriptException(_line, "get attend l'espace de noms P : get(P, nom)");
                _pos++;
                if (AtEnd || !Peek.Is(","))
                    throw new ScriptException(_line, "attendu « , » après P");
                _pos++;
                var globalName = ExpectName(_tokens, _pos, _line);
                _pos++;
                if (AtEnd || !Peek.Is(")"))
                    throw new ScriptException(_line, "attendu « ) » après le nom de la variable");
                _pos++;
                right = $"get(P, \"{globalName}\")";
            }
            else
            {
                if (Peek.Kind != TokKind.Number)
                    throw new ScriptException(_line, "attendu un nombre ou get(P, nom) comme valeur de comparaison");
                right = NumberText(Peek.Number);
                _pos++;
            }

            return new MeasureRefCond(measure, property, op, right);
        }

        /// <summary>Un décalage -1, 0 ou 1 dans « at (dx, dy) ».</summary>
        private int ReadOffset(string where)
        {
            var value = ExpectInt(_tokens, _pos, _line);
            if (value < -1 || value > 1)
                throw new ScriptException(_line,
                    $"« {where} » : un décalage vaut -1, 0 ou 1, pas {value}");
            _pos++;
            return value;
        }

        private static string NumberText(double value) =>
            value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        private Cond ReadGlobal()
        {
            _pos++; // get
            if (AtEnd || !Peek.Is("(")) throw new ScriptException(_line, "attendu « ( » après get");
            _pos++;
            if (AtEnd || !Peek.Is("P"))
                throw new ScriptException(_line, "get attend l'espace de noms P : get(P, nom)");
            _pos++;
            if (AtEnd || !Peek.Is(","))
                throw new ScriptException(_line, "attendu « , » après P");
            _pos++;
            var name = ExpectName(_tokens, _pos, _line);
            _pos++;
            if (AtEnd || !Peek.Is(")")) throw new ScriptException(_line, "attendu « ) » après le nom de la variable");
            _pos++;

            var hasComparison = !AtEnd &&
                (Peek.Is("is") || Peek.Kind == TokKind.Op) &&
                !(Peek.Is("!")); // « ! » n'est pas une comparaison ici
            if (!hasComparison) return new GlobalCond(name, null, null);

            var op = ReadOp();
            if (AtEnd) throw new ScriptException(_line, "valeur attendue après la comparaison");
            string value;
            if (Peek.Kind == TokKind.String)
            {
                value = "\"" + Peek.Text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
                _pos++;
            }
            else if (Peek.Kind == TokKind.Word && (Peek.Is("true") || Peek.Is("false")))
            {
                value = Peek.Text.ToLowerInvariant();
                _pos++;
            }
            else
            {
                var number = ExpectNumber(_tokens, _pos, _line);
                value = Peek.Text;
                _pos++;
                _ = number;
            }

            return new GlobalCond(name, op, value);
        }

        private Cond ReadFinds()
        {
            _pos++; // finds
            if (AtEnd) throw new ScriptException(_line, "attendu un type après « finds »");

            if (Peek.Is("nothing"))
            {
                _pos++;
                return new NothingCond();
            }

            if (Peek.Is("only"))
            {
                _pos++;
                var types = new List<string>();
                while (!AtEnd && Peek.Kind == TokKind.Word)
                {
                    types.Add(Peek.Text);
                    _pos++;
                    if (!AtEnd && Peek.Is(",")) _pos++;
                    else break;
                }

                if (types.Count == 0) throw new ScriptException(_line, "attendu au moins un type après « finds only »");
                return new OnlyCond(types);
            }

            var count = (int?)null;
            if (Peek.Kind == TokKind.Number)
            {
                count = (int)Peek.Number;
                _pos++;
            }

            if (AtEnd || Peek.Kind != TokKind.Word) throw new ScriptException(_line, "attendu un type après « finds »");
            var type = Peek.Text;
            _pos++;
            var any = type is "any";

            if (count.HasValue) return new CountCond(any, any ? null : type, "==", count.Value);

            string op;
            if (!AtEnd && Peek.Kind == TokKind.Op)
            {
                op = ReadOp();
                var value = ExpectInt(_tokens, _pos, _line);
                _pos++;
                return new CountCond(any, any ? null : type, op, value);
            }

            if (!AtEnd && Peek.Is("is"))
            {
                _pos++;
                var value = ExpectInt(_tokens, _pos, _line);
                _pos++;
                return new CountCond(any, any ? null : type, "==", value);
            }

            return new CountCond(any, any ? null : type, ">=", 1);
        }

        private string ReadOp()
        {
            if (AtEnd) throw new ScriptException(_line, "attendu un opérateur de comparaison");
            if (Peek.Is("is"))
            {
                _pos++;
                if (!AtEnd && Peek.Is("not"))
                {
                    _pos++;
                    return "!=";
                }

                return "==";
            }

            if (Peek.Kind != TokKind.Op)
                throw new ScriptException(_line, $"attendu un opérateur de comparaison, trouvé « {Peek.Text} »");
            var op = Peek.Text;
            _pos++;
            return op;
        }

    }
}
