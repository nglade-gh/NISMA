using System.Globalization;
using NISMA_Core;

namespace NISMA_Lang;

public sealed class CompilationResult
{
    public required NbdModel Model { get; init; }
    public List<string> Notes { get; } = new();

    /// <summary>Une ligne par déclaration du script, avec ce qu'elle est devenue.</summary>
    public List<string> Audit { get; } = new();
    public int BehaviourCount => Model.Model.Behaviours.Count;
    public int GrainCount => Model.Model.Grains.Count;
    public int MeasureCount => Model.Model.Measures.Count;
    public int GeometryCount => Model.Model.Geometries.Count;
    public int ExportCount => Model.Model.Exports.Count;
    public int VariableCount => Model.Model.Variables.Count;
    public int EquationSystemCount => Model.Model.EquationSystems.Count;
}

/// <summary>
/// Compile un script en modèle NetBioDyn. Trois phases : résolution des noms, expansion
/// des comportements polymorphes, émission du modèle.
/// </summary>
public sealed class Compiler
{
    internal static readonly string[] Directions8 =
        { "Left", "Up", "Right", "Down", "LeftUp", "RightUp", "RightDown", "LeftDown" };

    private static readonly string[] Directions4 = { "Left", "Up", "Right", "Down" };

    /// <summary>Palette vive de Centyllion : les couleurs ternes rendaient la grille sale.</summary>
    private static readonly string[] VividColors =
    {
        "Red", "Orange", "Gold", "Chartreuse", "Lime", "SpringGreen",
        "Cyan", "DeepSkyBlue", "DodgerBlue", "RoyalBlue", "BlueViolet", "DarkViolet",
        "Magenta", "DeepPink", "Crimson", "Chocolate", "Violet",
    };

    private readonly Dictionary<string, string> _colors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _initialState = new(StringComparer.Ordinal);
    private readonly List<FieldDecl> _fieldDecls = new();
    private readonly HashSet<string> _usedColors = new(StringComparer.Ordinal);
    private Random _colorRandom = new(0);

    private readonly HashSet<object> _consumed = new(ReferenceEqualityComparer.Instance);
    private readonly List<(int Line, string Text)> _audit = new();

    private void Consume(Declaration declaration, string target)
    {
        if (_consumed.Add(declaration))
            _audit.Add((declaration.Line, $"{declaration.GetType().Name} → {target}"));
    }

    private sealed class TypeInfo
    {
        public required string Name { get; init; }
        public string? Parent { get; init; }
        public bool IsAbstract { get; init; }
        public List<string> Tags { get; } = new();

        /// <summary>Propriétés déclarées par ce type : nom et valeur.</summary>
        public Dictionary<string, string> Properties { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// Noms dont ce type est déshérité : un tag, une propriété ou un comportement du parent.
        /// </summary>
        public List<string> Without { get; } = new();
        public int Id { get; set; } = -1;
        public Dictionary<string, string> Attributes { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool IsConcrete => !IsAbstract;

        /// <summary>False pour un agent remplacé par ses états de processus.</summary>
        public bool Emitted { get; set; } = true;
    }

    private readonly Script _script;
    private readonly Dictionary<string, TypeInfo> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _fieldIds = new(StringComparer.Ordinal);
    private readonly List<MeasureDecl> _measureDecls = new();
    private readonly List<GeometryDecl> _geometryDecls = new();
    private readonly List<ExportDecl> _exportDecls = new();
    private readonly List<EquationSystemDecl> _systemDecls = new();
    private readonly Dictionary<string, int> _measureIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _geometryIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _exportIds = new(StringComparer.Ordinal);
    private readonly List<string> _notes = new();
    private readonly HashSet<string> _tags = new(StringComparer.Ordinal);

    /// <summary>Type et valeur par défaut des propriétés déclarées : `property masse 20`.</summary>
    private sealed record PropertyDefault(string Type, string Value);

    private readonly Dictionary<string, PropertyDefault> _propertyDefaults = new(StringComparer.Ordinal);
    private readonly HashSet<string> _variableNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _variableTypes = new(StringComparer.Ordinal);

    /// <summary>Identifiants des comportements produits pour chaque bloc nommé `## bloc`.</summary>
    private readonly Dictionary<string, List<int>> _blockBehaviours = new(StringComparer.Ordinal);

    private sealed record LabelMember(string Code, int Id);
    private sealed record PendingBehaviourActions(Behaviour Behaviour, int Line, IReadOnlyList<string> Actions,
        int? SubjectGrainId, bool Neighbour);
    private sealed record PendingModifierActions(SimulationModifier Modifier, int Index, int Line,
        IReadOnlyList<string> Actions);

    /// <summary>Arbre des labels @nom : parent = label englobant.</summary>
    private readonly Dictionary<string, LabelInfo> _labelInfos = new(StringComparer.Ordinal);

    /// <summary>Membres activables de chaque label, dans l'ordre de déclaration.</summary>
    private readonly Dictionary<string, List<LabelMember>> _labelMembers = new(StringComparer.Ordinal);

    private readonly List<PendingBehaviourActions> _pendingBehaviourActions = new();
    private readonly List<PendingModifierActions> _pendingModifierActions = new();

    private int _gridWidth = 50;
    private int _gridHeight = 50;
    private int _seed;
    private bool _sequential;

    private Compiler(Script script)
    {
        _script = script;
    }

    public static CompilationResult Compile(Script script)
    {
        var compiler = new Compiler(script);
        var model = compiler.Build();
        var result = new CompilationResult { Model = model };
        result.Notes.AddRange(compiler._notes);
        result.Audit.AddRange(compiler._audit.OrderBy(entry => entry.Line)
            .Select(entry => $"ligne {entry.Line} : {entry.Text}"));
        return result;
    }

    // -----------------------------------------------------------------------
    // Construction
    // -----------------------------------------------------------------------

    private NbdModel Build()
    {
        var model = new NbdModel();
        var root = model.Model;

        foreach (var label in _script.Labels)
        {
            if (!_labelInfos.TryAdd(label.Name, label))
                throw new ScriptException(label.Line, $"label « @{label.Name} » déclaré deux fois");
            _labelMembers[label.Name] = new List<LabelMember>();
        }

        RegisterDeclarations(model, root);
        AddMeasures(root);
        AddGeometries(root);
        AddExports(root);
        AddEquationSystems(root);
        AddProductions(root);
        AddProcessEffects(root);
        AddBehaviours(root);
        AddProcessBehaviours(root);
        AddStart(model);
        AddModifiers(root);
        CompilePendingActions();

        foreach (var declaration in _script.Declarations)
        {
            if (_consumed.Contains(declaration)) continue;
            throw new ScriptException(declaration.Line,
                $"« {declaration.GetType().Name} » n'a pas été traduit vers .nbd2 : " +
                "accepter une forme sans la traduire est interdit");
        }

        root.Grains.Sort((a, b) => a.Id.CompareTo(b.Id));
        root.Fields.Sort((a, b) => a.Id.CompareTo(b.Id));

        return model;
    }

    private void RegisterDeclarations(NbdModel model, NISMA_Core.Model root)
    {
        string? modelName = null;
        string? modelDescription = null;

        // les tags sont collectés d'abord : l'ordre de déclaration ne doit pas obliger à
        // écrire « tag Active » avant l'agent qui le porte.
        foreach (var tag in _script.Declarations.OfType<TagDecl>()) _tags.Add(tag.Name);

        // la graine est lue avant les couleurs : celles-ci sont tirées au sort de façon
        // reproductible, comme les agents de l'état initial
        foreach (var seed in _script.Declarations.OfType<SeedDecl>()) _seed = seed.Seed;
        _colorRandom = new Random(unchecked(_seed * 7919 + 13));

        foreach (var decl in _script.Declarations)
        {
            switch (decl)
            {
                case NISMA_Lang.ModelInfo modelInfo:
                    modelName = modelInfo.Name;
                    modelDescription = modelInfo.Description;
                    break;
                case GridDecl grid:
                    _gridWidth = grid.Width;
                    _gridHeight = grid.Height;
                    break;
                case UpdateDecl update:
                    _sequential = update.Sequential;
                    break;
                case SeedDecl seed:
                    _seed = seed.Seed;
                    break;
                case TagDecl tag:
                    _tags.Add(tag.Name);
                    break;

                case PropertyDecl property:
                    if (_propertyDefaults.ContainsKey(property.Name))
                        throw new ScriptException(property.Line,
                            $"propriété « {property.Name} » déclarée deux fois");
                    _propertyDefaults[property.Name] = new PropertyDefault(property.Type, property.Value);
                    break;
                case VariableDecl variable:
                    if (!_variableNames.Add(variable.Name))
                        throw new ScriptException(variable.Line,
                            $"variable « {variable.Name} » déclarée deux fois");
                    _variableTypes[variable.Name] = variable.Type;
                    root.Variables.Add(new GlobalVariable
                    {
                        Name = variable.Name,
                        Type = variable.Type == "double" ? null : variable.Type,
                        Value = variable.Value == "0" && variable.Type != "string" ? null : variable.Value,
                    });
                    break;
                case AbstractDecl abs:
                    if (_types.ContainsKey(abs.Name))
                        throw new ScriptException(abs.Line, $"type « {abs.Name} » déclaré deux fois");
                    _types[abs.Name] = new TypeInfo { Name = abs.Name, Parent = abs.Parent, IsAbstract = true };
                    break;
                case ConcreteDecl concrete:
                    if (_types.ContainsKey(concrete.Name))
                        throw new ScriptException(concrete.Line, $"agent « {concrete.Name} » déclaré deux fois");
                    var info = new TypeInfo { Name = concrete.Name, Parent = concrete.Parent, IsAbstract = false };
                    foreach (var tag in concrete.Tags)
                    {
                        if (!_tags.Contains(tag))
                            throw new ScriptException(concrete.Line, $"tag « {tag} » utilisé mais jamais déclaré");
                        info.Tags.Add(tag);
                    }

                    foreach (var (property, value) in concrete.Properties)
                    {
                        if (!_propertyDefaults.TryGetValue(property, out var propertyDefault))
                            throw new ScriptException(concrete.Line,
                                $"propriété « {property} » utilisée mais jamais déclarée (property {property} VALEUR)");
                        if (!PropertyLiteral.TryNormalize(propertyDefault.Type, value, out var normalized, out var error))
                            throw new ScriptException(concrete.Line,
                                $"agent « {concrete.Name} », propriété « {property} » : {error}");
                        info.Properties[property] = normalized;
                    }

                    info.Without.AddRange(concrete.Without);
                    _types[concrete.Name] = info;
                    break;
                case AgentDecl agent:
                    if (_types.ContainsKey(agent.Name))
                        throw new ScriptException(agent.Line, $"agent « {agent.Name} » déclaré deux fois");
                    var plain = new TypeInfo { Name = agent.Name, Parent = null, IsAbstract = false };
                    foreach (var (key, value) in agent.Attributes) plain.Attributes[key] = value;
                    foreach (var tag in agent.Tags)
                    {
                        if (!_tags.Contains(tag))
                            throw new ScriptException(agent.Line, $"tag « {tag} » utilisé mais jamais déclaré");
                        plain.Tags.Add(tag);
                    }

                    foreach (var (property, value) in agent.Properties)
                    {
                        if (!_propertyDefaults.TryGetValue(property, out var propertyDefault))
                            throw new ScriptException(agent.Line,
                                $"propriété « {property} » utilisée mais jamais déclarée (property {property} VALEUR)");
                        if (!PropertyLiteral.TryNormalize(propertyDefault.Type, value, out var normalized, out var error))
                            throw new ScriptException(agent.Line,
                                $"agent « {agent.Name} », propriété « {property} » : {error}");
                        plain.Properties[property] = normalized;
                    }

                    plain.Without.AddRange(agent.Without);
                    _types[agent.Name] = plain;
                    break;
                case ProcessDecl proc:
                    if (!_types.TryGetValue(proc.Agent, out var processType))
                        throw new ScriptException(proc.Line,
                            $"« {proc.Agent} » n'est pas déclaré : # process porte sur un agent existant");
                    processType.Emitted = false;
                    break;

                case StateDecl state:
                {
                    var qualified = ProcessNames.Qualified(state.Process, state.Name);
                    if (_types.ContainsKey(qualified))
                        throw new ScriptException(state.Line, $"état « {qualified} » déclaré deux fois");
                    _types[qualified] = new TypeInfo
                    {
                        Name = qualified,
                        Parent = state.Process,
                        IsAbstract = false,
                    };
                    if (!_initialState.ContainsKey(state.Process)) _initialState[state.Process] = qualified;
                    break;
                }

                case FieldDecl field:
                    if (_fieldIds.ContainsKey(field.Name))
                        throw new ScriptException(field.Line, $"champ « {field.Name} » déclaré deux fois");
                    var fieldId = _fieldIds.Count;
                    _fieldIds[field.Name] = fieldId;
                    _fieldDecls.Add(field);
                    RegisterLabelMember(field.Labels, "F", fieldId);
                    break;

                case MeasureDecl measure:
                    if (_measureDecls.Any(existing => existing.Name == measure.Name))
                        throw new ScriptException(measure.Line, $"mesure « {measure.Name} » déclarée deux fois");
                    _measureDecls.Add(measure);
                    break;

                case GeometryDecl geometry:
                    if (_geometryDecls.Any(existing => existing.Name == geometry.Name))
                        throw new ScriptException(geometry.Line, $"géométrie « {geometry.Name} » déclarée deux fois");
                    _geometryDecls.Add(geometry);
                    break;

                case ExportDecl export:
                    if (_exportDecls.Any(existing => existing.Name == export.Name))
                        throw new ScriptException(export.Line, $"export « {export.Name} » déclaré deux fois");
                    _exportDecls.Add(export);
                    break;

                case EquationSystemDecl system:
                    if (_systemDecls.Any(existing => existing.Name == system.Name))
                        throw new ScriptException(system.Line,
                            $"système « {system.Name} » déclaré deux fois");
                    _systemDecls.Add(system);
                    break;
            }

            // les formes traduites plus loin (transitions, durées, effets, productions)
            // sont consommées à leur point de traduction, pas ici
        }

        // hiérarchie : parents connus, pas de cycle, un seul parent
        foreach (var info in _types.Values)
        {
            if (info.Parent is null) continue;
            if (!_types.ContainsKey(info.Parent))
                throw new ScriptException(0, $"parent inconnu « {info.Parent} » pour « {info.Name} »");
        }

        // `without` doit désigner quelque chose d'héritable : un tag, une propriété, un comportement
        var behaviourNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in _script.Rules)
        {
            if (rule.Group is not null) behaviourNames.Add(rule.Group);
            if (rule.Label is not null) behaviourNames.Add(rule.Label);
        }

        foreach (var info in _types.Values)
        {
            foreach (var name in info.Without)
            {
                if (_tags.Contains(name) || _propertyDefaults.ContainsKey(name) ||
                    behaviourNames.Contains(name)) continue;
                throw new ScriptException(0,
                    $"« {info.Name} » est déshérité de « {name} », qui n'est ni un tag, ni une propriété, " +
                    "ni un comportement déclaré");
            }
        }

        AssignColors();

        foreach (var field in _fieldDecls)
        {
            var fieldId = _fieldIds[field.Name];
            var directions = field.Directions == 4 ? Directions4 : Directions8;
            var built = Field.FromPhysical(fieldId, field.Name, _colors[field.Name],
                (float)field.Diffusion, field.HalfLife, directions.ToList());
            if (field.Opacity != 100) built.Opacity = field.Opacity;
            root.Fields.Add(built);
        }

        // l'audit se fait ici : à ce stade on sait si un agent est remplacé par ses états
        foreach (var declaration in _script.Declarations)
        {
            if (declaration is ProductionDecl or TransitionDecl or StateReactionDecl
                or StateEffectDecl or StayDecl or MeasureDecl or GeometryDecl or ExportDecl
                or EquationSystemDecl) continue;
            Consume(declaration, RegistryTarget(declaration));
        }

        // identifiants : ordre de déclaration des agents concrets
        var nextId = 0;
        foreach (var decl in _script.Declarations)
        {
            var name = decl switch
            {
                AgentDecl a => a.Name,
                ConcreteDecl c => c.Name,
                StateDecl s => ProcessNames.Qualified(s.Process, s.Name),
                _ => null,
            };
            if (name is null) continue;
            var info = _types[name];
            if (!info.Emitted) continue; // agent remplacé par ses états
            info.Id = nextId++;
            var grain = new Grain(info.Id, info.Name, _colors[name]);
            ApplyAttributes(grain, info.Attributes);
            var properties = EffectiveProperties(info);
            if (properties.Count > 0)
                grain.Properties = properties
                    .Select(p =>
                    {
                        var type = _propertyDefaults[p.Name].Type;
                        return new GrainProperty
                        {
                            Name = p.Name,
                            Type = type == "double" ? null : type,
                            Default = p.Value,
                        };
                    })
                    .ToList();
            root.Grains.Add(grain);
            _grains.Add(grain);
        }

        if (modelName is not null) root.Name = modelName;
        if (modelDescription is not null) root.Description = modelDescription;
        if (_sequential) root.UpdatePlan = NISMA_Core.Model.SequentialUpdatePlan;

        model.Simulation.Settings = new SimulationSettings(_gridWidth == _gridHeight ? _gridWidth : 0);
        if (_gridWidth != _gridHeight)
        {
            model.Simulation.Settings.Size = 0;
            model.Simulation.Settings.CustomWidth = _gridWidth;
            model.Simulation.Settings.CustomHeight = _gridHeight;
        }
        // dimensions explicites : Centyllion lit simulation.width/height (défaut size) et
        // ne déduit pas la taille d'une grille non carrée des seuls customWidth/customHeight
        model.Simulation.Width = _gridWidth;
        model.Simulation.Height = _gridHeight;
    }

    /// <summary>
    /// Une couleur explicite est retenue ; une couleur absente est tirée dans la palette
    /// vive, en évitant celles déjà prises — la règle de Centyllion pour un agent neuf.
    /// </summary>
    private void AssignColors()
    {
        foreach (var declaration in _script.Declarations)
        {
            var (name, explicitColor) = declaration switch
            {
                AgentDecl agent => (agent.Name, agent.Color),
                ConcreteDecl concrete => (concrete.Name, concrete.Color),
                FieldDecl field => (field.Name, field.Color),
                StateDecl colour => (ProcessNames.Qualified(colour.Process, colour.Name), colour.Color),
                _ => (null, null),
            };
            if (name is null) continue;

            if (explicitColor is not null)
            {
                var color = CanonicalColor(explicitColor);
                _colors[name] = color;
                _usedColors.Add(color);
            }
        }

        foreach (var declaration in _script.Declarations)
        {
            var name = declaration switch
            {
                AgentDecl agent => agent.Name,
                ConcreteDecl concrete => concrete.Name,
                FieldDecl field => field.Name,
                StateDecl naming => ProcessNames.Qualified(naming.Process, naming.Name),
                _ => null,
            };
            if (name is null || _colors.ContainsKey(name)) continue;

            // le premier état d'un processus reprend la couleur de l'agent, les suivants
            // en reçoivent une : sans cela, tous les états seraient indiscernables.
            if (declaration is StateDecl stateDecl && _initialState.TryGetValue(stateDecl.Process, out var initial)
                && initial == name && _colors.TryGetValue(stateDecl.Process, out var baseColor))
            {
                _colors[name] = baseColor;
                _usedColors.Add(baseColor);
                continue;
            }

            var color = AvailableColor();
            _colors[name] = color;
            _usedColors.Add(color);
        }
    }

    private string AvailableColor()
    {
        var free = VividColors.Where(c => !_usedColors.Contains(c)).ToList();
        if (free.Count > 0) return free[_colorRandom.Next(free.Count)];
        return VividColors[_colorRandom.Next(VividColors.Length)];
    }

    private string RegistryTarget(Declaration declaration) => declaration switch
    {
        ModelInfo => "nom et description du modèle",
        GridDecl grid => $"grille {grid.Width}x{grid.Height}",
        UpdateDecl update => update.Sequential ? "updatePlan Sequential" : "updatePlan Parallel",
        SeedDecl seed => $"graine {seed.Seed} (tirages et couleurs)",
        TagDecl tag => $"tag « {tag.Name} » résolu à la compilation",
        AbstractDecl abs => $"type abstrait « {abs.Name} » résolu à la compilation",
        ConcreteDecl concrete => $"agent « {concrete.Name} »",
        AgentDecl agent => _types[agent.Name].Emitted
            ? $"agent « {agent.Name} »"
            : $"agent « {agent.Name} » remplacé par ses états",
        ProcessDecl proc => $"processus sur « {proc.Agent} »",
        StateDecl state => $"agent « {ProcessNames.Qualified(state.Process, state.Name)} »",
        FieldDecl field => $"champ « {field.Name} »",
        VariableDecl variable => $"variable « {variable.Name} »",
        EquationSystemDecl system => $"système d'équations « {system.Name} »",
        _ => "traduit",
    };

    private void ApplyAttributes(Grain grain, Dictionary<string, string> attributes)
    {
        foreach (var (key, value) in attributes)
        {
            switch (key)
            {
                case "mob":
                    grain.MovementProbability = (float)Parse(value);
                    break;
                case "directions":
                    grain.AllowedDirection = value.Split(' ').ToList();
                    break;
                case "life":
                    grain.HalfLife = (int)Parse(value);
                    break;
                case "icon":
                    grain.Icon = value;
                    break;
                case "size":
                    grain.Size = (float)Parse(value);
                    break;
                case "desc":
                    grain.Description = value;
                    break;
                case "walls":
                    grain.BoundaryConditions = new BoundaryConditions(false, false, false, false);
                    break;
                default:
                    throw new ScriptException(0, $"attribut d'agent inconnu « {key} »");
            }
        }
    }

    private void AddProductions(NISMA_Core.Model root)
    {
        foreach (var decl in _script.Declarations.OfType<ProductionDecl>())
        {
            if (!_fieldIds.TryGetValue(decl.Field, out var fieldId))
                throw new ScriptException(decl.Line, $"champ « {decl.Field} » inconnu");
            var grain = ConcreteGrain(decl.Agent, decl.Line);
            var value = (float)decl.Value;
            switch (decl.Verb)
            {
                case "produces":
                    grain.FieldProductions[fieldId] = value;
                    break;
                case "absorbs":
                    grain.FieldInfluences[fieldId] = value;
                    break;
                case "lets":
                    grain.FieldPermeable ??= new Dictionary<int, float>();
                    grain.FieldPermeable[fieldId] = value;
                    break;
            }

            Consume(decl, $"{decl.Verb} {decl.Field} sur « {decl.Agent} »");
        }
    }

    // -----------------------------------------------------------------------
    // Mesures, géométries, exports
    // -----------------------------------------------------------------------

    private static Dictionary<string, int> AssignIds(IEnumerable<(string Name, int? Id, int Line)> items)
    {
        var materialized = items.ToList();
        var used = new HashSet<int>();
        foreach (var item in materialized.Where(entry => entry.Id is not null))
        {
            if (!used.Add(item.Id!.Value))
                throw new ScriptException(item.Line, $"identifiant {item.Id} déjà utilisé");
        }

        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var next = 0;
        foreach (var item in materialized)
        {
            if (item.Id is not null)
            {
                result[item.Name] = item.Id.Value;
                continue;
            }

            while (used.Contains(next)) next++;
            used.Add(next);
            result[item.Name] = next;
        }

        return result;
    }

    private static MeasureShape BuildShape(ShapeSpec spec)
    {
        MeasureShape shape;
        var fillable = false;
        switch (spec.Kind)
        {
            case "point":
                shape = new MeasureShapePoint { X = spec.Args[0], Y = spec.Args[1] };
                break;
            case "line":
                shape = new MeasureShapeLine { X = spec.Args[0], Y = spec.Args[1], W = spec.Args[2], H = spec.Args[3] };
                break;
            case "rect":
                shape = new MeasureShapeRect { X1 = spec.Args[0], Y1 = spec.Args[1], X2 = spec.Args[2], Y2 = spec.Args[3] };
                fillable = true;
                break;
            case "circle":
                shape = new MeasureShapeCircle { Cx = spec.Args[0], Cy = spec.Args[1], Radius = spec.Args[2] };
                fillable = true;
                break;
            case "stencil":
                shape = new MeasureShapeStencil { X = spec.Args[0], Y = spec.Args[1], Text = spec.Text ?? "" };
                break;
            default:
                throw new ScriptException(spec.Line, $"forme inconnue « {spec.Kind} »");
        }

        shape.Mode = spec.Mode;
        if (fillable && !spec.Fill)
        {
            if (shape is MeasureShapeRect rect) rect.Fill = false;
            else if (shape is MeasureShapeCircle circle) circle.Fill = false;
        }

        return shape;
    }

    private string RequireProperty(string? name, int line, string context)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ScriptException(line, $"{context} : nom de propriété manquant");
        var property = name!;
        if (property != "age" && !_propertyDefaults.ContainsKey(property))
            throw new ScriptException(line,
                $"{context} : propriété « {property} » utilisée mais jamais déclarée (property {property} VALEUR)");
        return property;
    }

    private MeasureProperty BuildMeasureProperty(MeasurePropertySpec spec, string measureName)
    {
        var operation = spec.Operation switch
        {
            "count" => "count",
            "density" => "density",
            "sum" => "sum",
            "mean" => "mean",
            "min" => "min",
            "max" => "max",
            "area" => "area",
            _ => throw new ScriptException(spec.Line, $"opération de mesure inconnue « {spec.Operation} »"),
        };
        var property = new MeasureProperty
        {
            Name = spec.Name,
            Operation = operation == "count" ? null : operation,
        };
        if (operation is "count" or "density")
        {
            if (spec.Grain is null)
                throw new ScriptException(spec.Line, $"mesure « {measureName} » : type d'agent manquant pour {operation}");
            property.Grain = ConcreteGrain(spec.Grain, spec.Line).Id;
        }
        else if (operation != "area")
        {
            property.Property = RequireProperty(spec.Property, spec.Line,
                $"mesure « {measureName} » propriété « {spec.Name} »");
        }

        return property;
    }

    private void AddMeasures(NISMA_Core.Model root)
    {
        foreach (var entry in AssignIds(_measureDecls.Select(m => (m.Name, m.Id, m.Line))))
            _measureIds[entry.Key] = entry.Value;

        foreach (var decl in _measureDecls)
        {
            var measure = new Measure
            {
                Id = _measureIds[decl.Name],
                Name = decl.Name,
            };
            if (decl.Shapes.Count > 0) measure.Shapes = decl.Shapes.Select(BuildShape).ToList();
            if (decl.Properties.Count > 0)
                measure.Properties = decl.Properties.Select(p => BuildMeasureProperty(p, decl.Name)).ToList();
            if (decl.Cadence != 1) measure.Cadence = decl.Cadence;
            if (!decl.Enabled) measure.Enabled = false;
            if (!string.IsNullOrWhiteSpace(decl.Description)) measure.Description = decl.Description;
            root.Measures.Add(measure);
            RegisterLabelMember(decl.Labels, "S", measure.Id!.Value);
            Consume(decl, $"mesure « {decl.Name} »");
        }
    }

    private void AddGeometries(NISMA_Core.Model root)
    {
        foreach (var entry in AssignIds(_geometryDecls.Select(g => (g.Name, g.Id, g.Line))))
            _geometryIds[entry.Key] = entry.Value;

        foreach (var decl in _geometryDecls)
        {
            var geometry = new Geometry
            {
                Id = _geometryIds[decl.Name],
                Name = decl.Name,
            };
            if (decl.Shapes.Count > 0) geometry.Shapes = decl.Shapes.Select(BuildShape).ToList();
            if (decl.Targets.Count > 0)
            {
                geometry.Targets = new List<BoundaryTarget>();
                foreach (var spec in decl.Targets)
                {
                    if (spec.IsAgent)
                    {
                        var target = new BoundaryTargetAgent
                        {
                            Predicate = string.IsNullOrWhiteSpace(spec.Predicate) ? null : spec.Predicate,
                            Open = spec.Open ? true : null,
                        };
                        if (spec.Grain is not null) target.Grain = ConcreteGrain(spec.Grain, spec.Line).Id;
                        geometry.Targets.Add(target);
                    }
                    else
                    {
                        var target = new BoundaryTargetField
                        {
                            Predicate = string.IsNullOrWhiteSpace(spec.Predicate) ? null : spec.Predicate,
                            Mode = spec.Mode,
                            Value = spec.Value,
                        };
                        if (spec.Field is not null)
                        {
                            if (!_fieldIds.TryGetValue(spec.Field, out var fieldId))
                                throw new ScriptException(spec.Line, $"champ « {spec.Field} » inconnu");
                            target.FieldId = fieldId;
                        }

                        geometry.Targets.Add(target);
                    }
                }
            }

            if (!decl.Enabled) geometry.Enabled = false;
            if (!string.IsNullOrWhiteSpace(decl.Description)) geometry.Description = decl.Description;
            root.Geometries.Add(geometry);
            RegisterLabelMember(decl.Labels, "G", geometry.Id!.Value);
            Consume(decl, $"géométrie « {decl.Name} »");
        }
    }

    private void AddExports(NISMA_Core.Model root)
    {
        foreach (var entry in AssignIds(_exportDecls.Select(e => (e.Name, e.Id, e.Line))))
            _exportIds[entry.Key] = entry.Value;

        foreach (var decl in _exportDecls)
        {
            if (string.IsNullOrWhiteSpace(decl.FileName))
                throw new ScriptException(decl.Line, $"export « {decl.Name} » : file \"nom.csv\" attendu");

            var export = new Export
            {
                Id = _exportIds[decl.Name],
                Name = decl.Name,
                FileName = decl.FileName,
            };
            if (decl.Separator != "tab") export.Separator = decl.Separator;
            if (decl.DecimalSeparator != "dot") export.DecimalSeparator = decl.DecimalSeparator;
            if (!string.IsNullOrWhiteSpace(decl.Predicate)) export.Predicate = decl.Predicate;
            if (!decl.Enabled) export.Enabled = false;
            if (!string.IsNullOrWhiteSpace(decl.Description)) export.Description = decl.Description;

            if (decl.Columns.Count > 0)
            {
                export.Columns = new List<ExportColumn>();
                foreach (var spec in decl.Columns)
                {
                    var column = new ExportColumn
                    {
                        Name = spec.Name,
                        Type = spec.Type == "number" ? null : spec.Type,
                        Source = spec.Source == "formula" ? null : spec.Source,
                        Formula = string.IsNullOrEmpty(spec.Formula) ? null : spec.Formula,
                        Property = string.IsNullOrEmpty(spec.Property) ? null : spec.Property,
                        Aggregate = string.IsNullOrEmpty(spec.Aggregate) ? null : spec.Aggregate,
                    };
                    if (spec.Grain is not null) column.Grain = ConcreteGrain(spec.Grain, spec.Line).Id;
                    if (spec.Field is not null)
                    {
                        if (!_fieldIds.TryGetValue(spec.Field, out var fieldId))
                            throw new ScriptException(spec.Line, $"champ « {spec.Field} » inconnu");
                        column.Field = fieldId;
                    }

                    if (spec.Measure is not null)
                    {
                        if (!_measureIds.TryGetValue(spec.Measure, out var measureId))
                            throw new ScriptException(spec.Line, $"mesure « {spec.Measure} » inconnue");
                        column.Measure = measureId;
                        var measureDecl = _measureDecls.First(m => m.Name == spec.Measure);
                        if (string.IsNullOrWhiteSpace(spec.MeasureProperty) ||
                            measureDecl.Properties.All(p => p.Name != spec.MeasureProperty))
                            throw new ScriptException(spec.Line,
                                $"la mesure « {spec.Measure} » n'a pas de propriété « {spec.MeasureProperty} »");
                        column.MeasureProperty = spec.MeasureProperty;
                    }

                    if (spec.Source == "agent_property")
                        RequireProperty(spec.Property, spec.Line, $"export « {decl.Name} » colonne « {spec.Name} »");

                    export.Columns.Add(column);
                }
            }

            root.Exports.Add(export);
            RegisterLabelMember(decl.Labels, "X", export.Id!.Value);
            Consume(decl, $"export « {decl.Name} »");
        }
    }

    // -----------------------------------------------------------------------
    // Systèmes d'équations
    // -----------------------------------------------------------------------

    private static bool IsNumericPropertyType(string type) =>
        type is "uint" or "int" or "double" or "positiveDouble"
            or "vector2" or "vector3" or "matrix2" or "matrix3";

    private static KernelSettings BuildKernel(KernelSpec spec, string systemName)
    {
        switch (spec.Preset)
        {
            case "lenia":
                return new KernelSettings
                {
                    Preset = "lenia",
                    Radius = spec.Radius ?? 13,
                    Core = spec.Core ?? "polynomial",
                    Rank = spec.Rank ?? 1,
                    Beta = (spec.Beta ?? new List<double> { 1.0 }).ToList(),
                    Growth = spec.Growth ?? "gaussian",
                    Mu = spec.Mu ?? 0.15,
                    Sigma = spec.Sigma ?? 0.015,
                };
            case "smoothlife":
                return new KernelSettings
                {
                    Preset = "smoothlife",
                    Radius = spec.Radius ?? 9,
                    InnerRadius = spec.InnerRadius ?? 3,
                    Birth1 = spec.Birth1 ?? 0.278,
                    Birth2 = spec.Birth2 ?? 0.365,
                    Survival1 = spec.Survival1 ?? 0.267,
                    Survival2 = spec.Survival2 ?? 0.445,
                    AlphaN = spec.AlphaN ?? 0.028,
                    AlphaM = spec.AlphaM ?? 0.147,
                };
            default:
                throw new ScriptException(spec.Line,
                    $"système « {systemName} » : preset de noyau inconnu « {spec.Preset} »");
        }
    }

    private void AddEquationSystems(NISMA_Core.Model root)
    {
        var ids = AssignIds(_systemDecls.Select(system => (system.Name, system.Id, system.Line)));

        foreach (var decl in _systemDecls)
        {
            var systemId = ids[decl.Name];
            var built = new EquationSystem
            {
                Id = systemId == 0 ? null : systemId,
                Name = decl.Name,
                Kind = decl.Kind,
                Method = decl.Method,
                Dt = decl.Dt,
            };
            if (!string.IsNullOrWhiteSpace(decl.Description)) built.Description = decl.Description;
            if (!decl.Enabled) built.Enabled = false;
            if (decl.Substeps != 1) built.Substeps = decl.Substeps;

            var states = new HashSet<string>(StringComparer.Ordinal);
            foreach (var equation in decl.Equations)
            {
                if (!states.Add(equation.State))
                    throw new ScriptException(equation.Line,
                        $"système « {decl.Name} » : deux équations pour l'état « {equation.State} »");
            }

            if (decl.Kind == "ode" && decl.Initial.Count > 0)
                throw new ScriptException(decl.Initial[0].Line,
                    $"système « {decl.Name} » : « initial » est interdit pour un système ode");

            if (decl.Kind == "kernel")
            {
                if (decl.Equations.Count > 0)
                    throw new ScriptException(decl.Line,
                        $"système kernel « {decl.Name} » : aucune équation « d(…)/dt » n'est attendue");
                if (decl.Kernel is null)
                    throw new ScriptException(decl.Line,
                        $"système kernel « {decl.Name} » : réglages du noyau manquants");
                if (decl.Target.Kind != "field" || decl.Target.Fields is null ||
                    decl.Target.Fields.Count != 1)
                    throw new ScriptException(decl.Line,
                        $"système kernel « {decl.Name} » : un seul champ cible est attendu");
                var fieldName = decl.Target.Fields[0];
                if (!_fieldIds.TryGetValue(fieldName, out var fieldId))
                    throw new ScriptException(decl.Line, $"champ « {fieldName} » inconnu");
                built.Target = new EquationTarget
                {
                    Kind = "field",
                    Fields = new List<int> { fieldId },
                };
                built.Kernel = BuildKernel(decl.Kernel, decl.Name);
                if (decl.Initial.Count > 0)
                {
                    var initial = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var condition in decl.Initial)
                    {
                        if (condition.Field != fieldName)
                            throw new ScriptException(condition.Line,
                                $"système kernel « {decl.Name} » : la condition initiale doit porter sur le champ cible « {fieldName} »");
                        if (!initial.TryAdd(condition.Field, condition.Expression))
                            throw new ScriptException(condition.Line,
                                $"système « {decl.Name} » : condition initiale répétée pour « {condition.Field} »");
                    }

                    built.Initial = initial;
                }
            }
            else if (decl.Kind == "field" || decl.Kind == "formula")
            {
                if (decl.Equations.Count == 0)
                    throw new ScriptException(decl.Line,
                        $"système « {decl.Name} » : au moins une équation est attendue");
                if (decl.Target.Fields is null || decl.Target.Fields.Count == 0)
                    throw new ScriptException(decl.Line,
                        $"système « {decl.Name} » : aucun champ cible");
                var targetFields = new HashSet<string>(StringComparer.Ordinal);
                var fieldIds = new List<int>();
                foreach (var fieldName in decl.Target.Fields)
                {
                    if (!targetFields.Add(fieldName))
                        throw new ScriptException(decl.Line,
                            $"système « {decl.Name} » : champ « {fieldName} » ciblé deux fois");
                    if (!_fieldIds.TryGetValue(fieldName, out var fieldId))
                        throw new ScriptException(decl.Line, $"champ « {fieldName} » inconnu");
                    fieldIds.Add(fieldId);
                }

                foreach (var equation in decl.Equations)
                {
                    if (!targetFields.Contains(equation.State))
                        throw new ScriptException(equation.Line,
                            $"système « {decl.Name} » : l'état « {equation.State} » ne correspond à aucun champ ciblé");
                }

                foreach (var fieldName in decl.Target.Fields)
                {
                    if (!states.Contains(fieldName))
                        throw new ScriptException(decl.Line,
                            $"système « {decl.Name} » : le champ ciblé « {fieldName} » n'a pas d'équation");
                }

                built.Target = new EquationTarget
                {
                    Kind = "field",
                    Fields = fieldIds,
                };
                if (decl.Initial.Count > 0)
                {
                    var initial = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var condition in decl.Initial)
                    {
                        if (!targetFields.Contains(condition.Field))
                            throw new ScriptException(condition.Line,
                                $"système « {decl.Name} » : la condition initiale porte sur « {condition.Field} », qui n'est pas un champ ciblé");
                        if (!initial.TryAdd(condition.Field, condition.Expression))
                            throw new ScriptException(condition.Line,
                                $"système « {decl.Name} » : condition initiale répétée pour « {condition.Field} »");
                    }

                    built.Initial = initial;
                }
            }
            else if (decl.Kind == "ode")
            {
                if (decl.Equations.Count == 0)
                    throw new ScriptException(decl.Line,
                        $"système « {decl.Name} » : au moins une équation est attendue");

                if (decl.Target.Kind == "agent")
                {
                    var grainName = decl.Target.Grain
                                    ?? throw new ScriptException(decl.Line,
                                        $"système « {decl.Name} » : agent cible manquant");
                    if (!_types.TryGetValue(grainName, out var typeInfo) || typeInfo.IsAbstract)
                        throw new ScriptException(decl.Line,
                            $"« {grainName} » n'est pas un agent concret");
                    var grain = ConcreteGrain(grainName, decl.Line);
                    var grainProperties = grain.Properties?
                        .Select(property => property.Name)
                        .ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
                    var properties = new List<string>();
                    foreach (var equation in decl.Equations)
                    {
                        if (!grainProperties.Contains(equation.State))
                            throw new ScriptException(equation.Line,
                                $"système « {decl.Name} » : la propriété « {equation.State} » n'existe pas sur l'agent « {grainName} »");
                        var type = _propertyDefaults.TryGetValue(equation.State, out var propertyDefault)
                            ? propertyDefault.Type
                            : string.Empty;
                        if (!IsNumericPropertyType(type))
                            throw new ScriptException(equation.Line,
                                $"système « {decl.Name} » : la propriété « {equation.State} » de l'agent « {grainName} » " +
                                $"a le type « {type} », non numérique");
                        properties.Add(equation.State);
                    }

                    built.Target = new EquationTarget
                    {
                        Kind = "agent",
                        Grain = grain.Id,
                        Properties = properties,
                    };
                }
                else if (decl.Target.Kind == "variables")
                {
                    var variables = new List<string>();
                    foreach (var equation in decl.Equations)
                    {
                        if (!_variableNames.Contains(equation.State))
                            throw new ScriptException(equation.Line,
                                $"système « {decl.Name} » : variable globale « {equation.State} » inconnue");
                        var type = _variableTypes[equation.State];
                        if (!IsNumericPropertyType(type))
                            throw new ScriptException(equation.Line,
                                $"système « {decl.Name} » : la variable « {equation.State} » a le type « {type} », non numérique");
                        variables.Add(equation.State);
                    }

                    built.Target = new EquationTarget
                    {
                        Kind = "variables",
                        Variables = variables,
                    };
                }
                else
                {
                    throw new ScriptException(decl.Line,
                        $"système « {decl.Name} » : cible inconnue « {decl.Target.Kind} »");
                }
            }
            else
            {
                throw new ScriptException(decl.Line,
                    $"système « {decl.Name} » : type inconnu « {decl.Kind} »");
            }

            built.Equations = decl.Kind == "kernel"
                ? new List<Equation>()
                : decl.Equations.Select(equation => new Equation
                {
                    State = equation.State,
                    Rate = equation.Rate,
                }).ToList();

            root.EquationSystems.Add(built);
            Consume(decl, $"système d'équations « {decl.Name} »");
        }
    }

    // -----------------------------------------------------------------------
    // Comportements
    // -----------------------------------------------------------------------

    private void AddReactionBlock(NISMA_Core.Model root, ReactionBlock block)
    {
        var index = root.Behaviours.Count;
        if (block.Id is int expected && expected != index)
            throw new ScriptException(block.Line, $"identifiant de comportement attendu : {index}");

        int? Resolve(AgentRef agent, int line)
        {
            if (agent.Id is not int id) return ConcreteGrain(agent.Name!, line).Id;
            if (id == -1) return null;
            if (id < 0 || id >= root.Grains.Count)
                throw new ScriptException(line, $"agent inconnu : {id}");
            return id;
        }

        // Une seule décision de probabilité pour le centre et tous ses voisins.
        // L'ordre des lignes est significatif : source 1 désigne le premier voisin.
        var main = block.Main;
        var reactions = block.Neighbours.Select(site =>
            new Reaction(Resolve(site.Reactant, site.Line), Resolve(site.Product, site.Line))
            {
                SourceReactive = site.Source,
                AllowedDirection = site.Directions?.ToList(),
            }).ToList();
        var behaviour = new Behaviour(block.Name, Resolve(main.Reactant, main.Line),
            Resolve(main.Product, main.Line), main.Source)
        {
            Id = index == 0 ? null : index,
            Probability = block.Probability == 1 ? null : (float)block.Probability,
            Enabled = block.Enabled ? null : false,
            Description = string.IsNullOrWhiteSpace(block.Description) ? null : block.Description,
            Formula = string.IsNullOrWhiteSpace(block.Formula) ? null : block.Formula,
            Actions = block.Actions.Count == 0 ? null : string.Join("; ", block.Actions),
            Reaction = reactions.Count == 0 ? null : reactions,
        };

        if (block.Counts.Count > 0)
        {
            var predicates = new List<AgentCountPredicate>();
            foreach (var count in block.Counts)
            {
                int grainId;
                if (count.Agent.Id is int id)
                {
                    if (id < 0)
                    {
                        if (id is not (-1 or -2))
                            throw new ScriptException(count.Line, "identifiant de comptage invalide");
                        grainId = id;
                    }
                    else
                    {
                        if (id >= root.Grains.Count)
                            throw new ScriptException(count.Line, $"agent inconnu : {id}");
                        grainId = id;
                    }
                }
                else
                {
                    grainId = ConcreteGrain(count.Agent.Name!, count.Line).Id;
                }
                predicates.Add(new AgentCountPredicate(grainId, OperatorName(count.Op), count.Value));
            }
            behaviour.AgentCountPredicates = predicates;
        }

        foreach (var transfer in block.Transfers)
        {
            var compiled = new PropertyTransfer
            {
                Property = transfer.Property.Equals("age", StringComparison.OrdinalIgnoreCase)
                    ? null : transfer.Property,
                Operation = transfer.Operation == "copy" ? null : transfer.Operation,
                SourceReactive = transfer.SourceReactive == 1 ? null : transfer.SourceReactive,
            };
            if (transfer.TargetProduct is null or 1)
            {
                behaviour.Transfers ??= new List<PropertyTransfer>();
                behaviour.Transfers.Add(compiled);
            }
            else
            {
                var reactionIndex = transfer.TargetProduct.Value - 2;
                if (reactionIndex < 0 || reactionIndex >= reactions.Count)
                    throw new ScriptException(transfer.Line, "produit cible hors du comportement");
                reactions[reactionIndex].Transfers ??= new List<PropertyTransfer>();
                reactions[reactionIndex].Transfers!.Add(compiled);
            }
        }

        root.Behaviours.Add(behaviour);
        RegisterLabelMember(block.Labels, "B", index);
        _audit.Add((block.Line, $"behaviour « {block.Name} » → B{index}, {block.Neighbours.Count} voisin(s)"));
    }

    private void AddBehaviours(NISMA_Core.Model root)
    {
        // Les règles naturelles peuvent se développer en plusieurs comportements.
        // Conserver l'ordre du script et calculer les identifiants après expansion.
        var blocks = new Queue<ReactionBlock>(_script.ReactionBlocks);
        foreach (var rule in _script.Rules)
        {
            while (blocks.TryPeek(out var block) && block.Line < rule.Line)
                AddReactionBlock(root, blocks.Dequeue());
            var index = root.Behaviours.Count;
            var subjects = ConcreteSet(rule.Subject!, rule.Line);
            if (subjects.Count == 0)
                throw new ScriptException(rule.Line, $"aucun agent concret pour « {rule.Subject} »");

            int? productId = null;
            if (rule.Kind == RuleKind.Spawn)
                productId = subjects[0].Id;
            else if (rule.Product is not null)
            {
                var candidates = ConcreteSet(rule.Product, rule.Line);
                productId = CandidatesToId(rule.Product, candidates, rule.Line);
            }

            if (subjects.Count > 1 && rule.Neighbour is false && rule.Kind == RuleKind.Transform)
                _notes.Add($"ligne {rule.Line} : « {rule.Subject} » s'étend en {subjects.Count} comportements");

            foreach (var subject in subjects)
            {
                // un descendant peut refuser un comportement de son parent : `without <bloc>`
                var inherited = rule.Label ?? rule.Group;
                if (RejectsBehaviour(subject, inherited))
                {
                    _notes.Add($"ligne {rule.Line} : « {subject.Name} » est déshérité de « {inherited} »");
                    continue;
                }

                var name = rule.Label ?? (rule.Group is null ? DefaultName(rule, subject) : $"{rule.Group}/{index + 1}");
                int? mainReactive = rule.Neighbour || rule.Kind == RuleKind.Spawn ? null : subject.Id;
                int? mainProduct = rule.Neighbour || rule.Kind == RuleKind.Die ? null : productId;
                int? sourceReactive = rule.Neighbour || rule.Kind == RuleKind.Spawn ? null : 0;

                var behaviour = new Behaviour(name, mainReactive, mainProduct, sourceReactive)
                {
                    Id = index == 0 ? null : index,
                };
                if (Math.Abs(rule.Probability - 1.0) > 1e-9) behaviour.Probability = (float)rule.Probability;

                if (rule.Condition is not null) ApplyCondition(behaviour, rule.Condition, rule.Line);

                if (rule.Neighbour)
                {
                    behaviour.Reaction ??= new List<Reaction>();
                    behaviour.Reaction.Add(new Reaction(subject.Id, productId) { SourceReactive = 0 });
                }

                // Les actions sont compilées après que tous les objets et labels existent :
                // un label peut contenir des comportements ou modificateurs déclarés plus bas.
                if (rule.Actions.Count > 0)
                    _pendingBehaviourActions.Add(new PendingBehaviourActions(behaviour, rule.Line,
                        rule.Actions, subject.Id, rule.Neighbour));

                root.Behaviours.Add(behaviour);
                RegisterLabelMember(rule.Labels, "B", index);
                if (rule.Group is not null)
                {
                    if (!_blockBehaviours.TryGetValue(rule.Group, out var blockIds))
                        _blockBehaviours[rule.Group] = blockIds = new List<int>();
                    blockIds.Add(index);
                }
                index++;
            }
        }
        foreach (var block in blocks) AddReactionBlock(root, block);
    }

    private static string DefaultName(Rule rule, TypeInfo subject) => rule.Kind switch
    {
        RuleKind.Spawn => $"{subject.Name} spawns",
        RuleKind.Die => $"{subject.Name} dies",
        _ => $"{subject.Name} -> {rule.Product}",
    };

    private void ApplyCondition(Behaviour behaviour, Cond condition, int line)
    {
        if (TryStructured(condition, out var counts, out var fields, out var age, out var error))
        {
            if (counts.Count > 0) behaviour.AgentCountPredicates = counts;
            if (fields.Count > 0) behaviour.FieldPredicates = fields;
            if (age is not null) behaviour.AgePredicate = age;
            return;
        }

        if (error is not null) throw new ScriptException(line, error);
        behaviour.Formula = ToFormula(condition, line);
    }

    private bool TryStructured(Cond condition, out List<AgentCountPredicate> counts,
        out List<FieldPredicate> fields, out Predicate? age, out string? error)
    {
        counts = new List<AgentCountPredicate>();
        fields = new List<FieldPredicate>();
        age = null;
        error = null;

        var flat = condition is AndCond and ? and.Items : new List<Cond> { condition };
        foreach (var item in flat)
        {
            switch (item)
            {
                case CountCond count:
                    if (!TryCountId(count, out var grainId, out _))
                    {
                        // type à plusieurs agents concrets : la somme des comptages passe
                        // par une formule, plus bas
                        return false;
                    }

                    counts.Add(new AgentCountPredicate(grainId, OperatorName(count.Op), count.Value));
                    break;
                case MeasureCond measure when _fieldIds.ContainsKey(measure.Name):
                    if (measure.Near)
                    {
                        error = "« in near » n'est pas encore implémenté : écrivez la formule au niveau mécanique";
                        return false;
                    }

                    fields.Add(new FieldPredicate
                    {
                        First = _fieldIds[measure.Name],
                        Second = new Predicate { Op = OperatorName(measure.Op), Constant = (float)measure.Value },
                    });
                    break;
                case MeasureCond { Name: "age" } measure:
                    if (age is not null)
                    {
                        error = "deux conditions d'âge dans le même comportement : non représentable, passez par une formule";
                        return false;
                    }

                    age = new Predicate { Op = OperatorName(measure.Op), Constant = (int)measure.Value };
                    break;
                default:
                    // or / not / step / nothing / only : pas de forme structurée
                    return false;
            }
        }

        return error is null;
    }

    private bool TryCountId(CountCond count, out int grainId, out string? error)
    {
        error = null;
        if (count.Any)
        {
            grainId = -1;
            return true;
        }

        var set = ConcreteSet(count.Type!, 0);
        if (set.Count == 1)
        {
            grainId = set[0].Id;
            return true;
        }

        grainId = 0;
        error = $"comptage sur « {count.Type} », qui désigne {set.Count} agents concrets : " +
                "écrivez la somme des comptages au niveau mécanique";
        return false;
    }

    private string ToFormula(Cond condition, int line, bool cellContext = true) => condition switch
    {
        AndCond and => string.Join(" && ", and.Items.Select(c => "(" + ToFormula(c, line, cellContext) + ")")),
        OrCond or => string.Join(" || ", or.Items.Select(c => "(" + ToFormula(c, line, cellContext) + ")")),
        NotCond not => "!(" + ToFormula(not.Inner, line, cellContext) + ")",
        CountCond count => $"{CountExpression(count, line)}{count.Op}{count.Value}",
        NothingCond => "count(-1)==0",
        OnlyCond only => $"hasOnly({{{string.Join(",", only.Types.Select(t => ConcreteGrain(t, line).Id))}}})",
        PeriodCond period => $"step % {period.Period} == 0",
        MeasureCond measure => MeasureFormula(measure, line, cellContext),
        PropertyCond property => PropertyFormula(property, line, cellContext),
        FieldCompareCond compare => FieldCompareFormula(compare, line, cellContext),
        MeasureRefCond measureRef => MeasureRefFormula(measureRef, line),
        GlobalCond global => GlobalFormula(global, line),
        LabelStateCond labelState => LabelStateFormula(labelState, line, cellContext),
        _ => throw new ScriptException(line, "condition non compilable"),
    };

    /// <summary>Traduit get(P, nom) en la lecture de la variable globale correspondante.</summary>
    private string LabelStateFormula(LabelStateCond cond, int line, bool cellContext)
    {
        if (cellContext)
            throw new ScriptException(line,
                $"l'état du label « @{cond.Label} » ne s'écrit que dans la condition d'un modificateur " +
                "(IsActive est un test d'état)");
        if (!_labelInfos.ContainsKey(cond.Label))
            throw new ScriptException(line, $"label « @{cond.Label} » inconnu");
        var members = _labelMembers[cond.Label]
            .OrderBy(member => LabelTargetOrder(member.Code))
            .ThenBy(member => member.Id)
            .ToList();
        if (members.Count == 0)
            throw new ScriptException(line,
                $"le label « @{cond.Label} » ne contient aucun élément activable");
        var tests = members.Select(member => $"IsActive({member.Code}, {member.Id})").ToList();
        return cond.State switch
        {
            LabelState.Active => string.Join(" && ", tests),
            LabelState.Inactive => string.Join(" && ", tests.Select(test => "!" + test)),
            LabelState.Partial =>
                $"({string.Join(" || ", tests)}) && !({string.Join(" && ", tests)})",
            _ => throw new ScriptException(line, "état de label inconnu"),
        };
    }

    private string GlobalFormula(GlobalCond global, int line)
    {
        if (!_variableNames.Contains(global.Name))
            throw new ScriptException(line,
                $"variable globale « {global.Name} » inconnue (déclarez-la dans # variables)");
        var read = $"get(P, \"{global.Name}\")";
        return global.Op is null ? read : $"{read}{global.Op}{global.Value}";
    }

    /// <summary>count(id) pour un agent, count(-1) pour « any », somme pour un type.</summary>
    private string CountExpression(CountCond count, int line)
    {
        if (count.Any) return "count(-1)";
        var set = ConcreteSet(count.Type!, line);
        if (set.Count == 1) return $"count({set[0].Id})";
        return "(" + string.Join("+", set.Select(t => $"count({t.Id})")) + ")";
    }

    private string MeasureFormula(MeasureCond measure, int line, bool cellContext = true)
    {
        if (_fieldIds.TryGetValue(measure.Name, out var fieldId))
        {
            if (measure.Near) throw new ScriptException(line, "« in near » n'est pas encore implémenté");
            return $"field({fieldId}){measure.Op}{Number(measure.Value)}";
        }

        if (_propertyDefaults.ContainsKey(measure.Name))
        {
            if (!cellContext) throw new ScriptException(line,
                $"propriété d'agent « {measure.Name} » : lue dans la condition d'un comportement, pas dans celle d'un modificateur");
            return $"get(\"{measure.Name}\"){measure.Op}{Number(measure.Value)}";
        }

        return measure.Name switch
        {
            "age" => $"age{measure.Op}{Number(measure.Value)}",
            "step" => $"step{measure.Op}{Number(measure.Value)}",
            "x" or "y" or "z" => cellContext
                ? $"{measure.Name}{measure.Op}{Number(measure.Value)}"
                : throw new ScriptException(line,
                    $"« {measure.Name} » est la position de la case du comportement : pas dans la condition d'un modificateur"),
            _ => throw new ScriptException(line, $"« {measure.Name} » n'est ni un champ, ni une propriété, ni age, ni step"),
        };
    }

    /// <summary>
    /// Propriété d'agent comparée : `get("masse")>=30`, `get("etat")=="a"` ou, avec un
    /// décalage, `get("valeur", 0, 1)==true`. Réservée aux conditions de comportement :
    /// la condition d'un modificateur n'a pas de case.
    /// </summary>
    private string PropertyFormula(PropertyCond property, int line, bool cellContext)
    {
        if (!cellContext) throw new ScriptException(line,
            $"« {property.Name} » : lu dans la condition d'un comportement, pas dans celle d'un modificateur");
        // champ lu à la case courante ou à un décalage : C at (1, 0) > 0.1
        if (_fieldIds.TryGetValue(property.Name, out var fieldId))
        {
            if (property.Dx is int fdx && property.Dy is int fdy)
                return $"field({fieldId}, {fdx}, {fdy}){property.Op}{property.Value}";
            return $"field({fieldId}){property.Op}{property.Value}";
        }
        if (!_propertyDefaults.ContainsKey(property.Name))
            throw new ScriptException(line,
                $"« {property.Name} » n'est ni un champ, ni une propriété d'agent, ni age, ni step");
        if (property.Dx is int dx && property.Dy is int dy)
            return $"get(\"{property.Name}\", {dx}, {dy}){property.Op}{property.Value}";
        return $"get(\"{property.Name}\"){property.Op}{property.Value}";
    }

    /// <summary>Lecture d'une propriété de mesure : measure("Nom", "propriete") op valeur.</summary>
    private string MeasureRefFormula(MeasureRefCond cond, int line)
    {
        if (!_measureIds.ContainsKey(cond.Measure))
            throw new ScriptException(line, $"mesure « {cond.Measure} » inconnue");
        var declaration = _measureDecls.FirstOrDefault(m => m.Name == cond.Measure);
        if (declaration is null || declaration.Properties.All(p => p.Name != cond.Property))
            throw new ScriptException(line,
                $"la mesure « {cond.Measure} » n'a pas la propriété « {cond.Property} »");
        return $"measure(\"{cond.Measure}\", \"{cond.Property}\"){cond.Op}{cond.Right}";
    }

    /// <summary>Comparaison de deux champs : field(id[, dx, dy]) op field(otherId).</summary>
    private string FieldCompareFormula(FieldCompareCond compare, int line, bool cellContext)
    {
        if (!cellContext) throw new ScriptException(line,
            $"« {compare.Name} » : lu dans la condition d'un comportement, pas dans celle d'un modificateur");
        if (!_fieldIds.TryGetValue(compare.Name, out var left))
            throw new ScriptException(line, $"« {compare.Name} » n'est pas un champ");
        if (!_fieldIds.TryGetValue(compare.OtherName, out var right))
            throw new ScriptException(line, $"« {compare.OtherName} » n'est pas un champ");
        var leftText = compare.Dx is int dx && compare.Dy is int dy
            ? $"field({left}, {dx}, {dy})"
            : $"field({left})";
        var rightText = compare.OtherDx is int odx && compare.OtherDy is int ody
            ? $"field({right}, {odx}, {ody})"
            : $"field({right})";
        return $"{leftText}{compare.Op}{rightText}";
    }


    // -----------------------------------------------------------------------
    // Processus : effets et transitions
    // -----------------------------------------------------------------------

    private void AddProcessEffects(NISMA_Core.Model root)
    {
        foreach (var effect in _script.Declarations.OfType<StateEffectDecl>())
        {
            var state = ProcessNames.Qualified(effect.Process, effect.State);
            var grain = _grains.FirstOrDefault(g => g.Name == state)
                        ?? throw new ScriptException(effect.Line, $"état « {state} » introuvable");

            if (effect.Kind == "moves")
            {
                grain.MovementProbability = (float)effect.Value;
                Consume(effect, $"mobilité {effect.Value} sur « {state} »");
                continue;
            }

            if (!_fieldIds.TryGetValue(effect.Target, out var fieldId))
                throw new ScriptException(effect.Line, $"champ « {effect.Target} » inconnu");

            switch (effect.Kind)
            {
                case "produces":
                    grain.FieldProductions[fieldId] = (float)effect.Value;
                    break;
                case "absorbs":
                    grain.FieldInfluences[fieldId] = (float)effect.Value;
                    break;
                case "lets":
                    grain.FieldPermeable ??= new Dictionary<int, float>();
                    grain.FieldPermeable[fieldId] = (float)effect.Value;
                    break;
            }

            Consume(effect, $"{effect.Kind} {effect.Target} sur « {state} »");
        }
    }

    /// <summary>Complète une condition par la durée de séjour de l'état, puis par « after ».</summary>
    private static Cond? Guard(Cond? condition, int? stay, int? after, int? period = null)
    {
        var parts = new List<Cond>();
        if (condition is not null) parts.Add(condition);
        if (period.HasValue) parts.Add(new PeriodCond(period.Value));
        if (stay.HasValue) parts.Add(new MeasureCond("age", ">=", stay.Value, false));
        if (after.HasValue) parts.Add(new MeasureCond("age", ">=", after.Value, false));
        return parts.Count switch
        {
            0 => null,
            1 => parts[0],
            _ => new AndCond(parts),
        };
    }

    private void AddProcessBehaviours(NISMA_Core.Model root)
    {
        var stays = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var stay in _script.Declarations.OfType<StayDecl>())
        {
            var state = ProcessNames.Qualified(stay.Process, stay.State);
            stays[state] = stay.Steps;
            Consume(stay, $"garde age >= {stay.Steps} sur les sorties de « {state} »");
        }

        var index = root.Behaviours.Count;

        foreach (var transition in _script.Declarations.OfType<TransitionDecl>())
        {
            var from = ProcessNames.Qualified(transition.Process, transition.From);
            if (!_types.TryGetValue(from, out var fromInfo))
                throw new ScriptException(transition.Line, $"état « {from} » inconnu");

            stays.TryGetValue(from, out var stay);
            var condition = Guard(transition.Condition, stay == 0 ? null : stay, transition.AfterSteps, transition.Period);

            int? productId = null;
            string? to = null;
            if (transition.To is not null)
            {
                to = ResolveStateName(transition.Process, transition.To, transition.Line);

                // un produit qui n'est pas un état du processus est autorisé s'il est un
                // agent concret ; sinon on le signale
                productId = _types[to].Id;
            }

            var name = to is null ? $"{Short(from)} dies" : $"{Short(from)} -> {Short(to)}";
            var behaviour = new Behaviour(name, fromInfo.Id, productId, productId is null ? null : -1)
            {
                Id = index == 0 ? null : index,
            };
            if (condition is not null) ApplyCondition(behaviour, condition, transition.Line);
            root.Behaviours.Add(behaviour);
            RegisterLabelMember(transition.Labels, "B", index);
            Consume(transition, $"comportement « {name} »");
            index++;
        }

        foreach (var reaction in _script.Declarations.OfType<StateReactionDecl>())
        {
            var from = ProcessNames.Qualified(reaction.Process, reaction.State);
            if (!_types.TryGetValue(from, out var fromInfo))
                throw new ScriptException(reaction.Line, $"état « {from} » inconnu");

            stays.TryGetValue(from, out var stay);
            var condition = Guard(reaction.Condition, stay == 0 ? null : stay, null, reaction.Period);
            var product = ResolveStateName(reaction.Process, reaction.To, reaction.Line);
            var productId = _types[product].Id;

            var neighbours = ConcreteSet(reaction.Neighbour, reaction.Line);
            if (neighbours.Count == 0)
                throw new ScriptException(reaction.Line, $"« {reaction.Neighbour} » ne désigne aucun agent");

            // le réactif principal reste lui-même : sans produit principal, NetBioDyn
            // supprimerait la cellule. sourceReactive = 0 conserve son âge.
            var behaviour = new Behaviour($"neighbour {reaction.Neighbour} -> {Short(product)}",
                fromInfo.Id, fromInfo.Id, 0)
            {
                Id = index == 0 ? null : index,
            };
            behaviour.Reaction = neighbours
                .Select(n => new Reaction(n.Id, productId) { SourceReactive = -1 })
                .ToList();
            if (condition is not null) ApplyCondition(behaviour, condition, reaction.Line);
            root.Behaviours.Add(behaviour);
            RegisterLabelMember(reaction.Labels, "B", index);
            Consume(reaction, $"comportement de voisinage vers « {product} »");
            index++;
        }

        foreach (var stay in _script.Declarations.OfType<StayDecl>())
        {
            var state = ProcessNames.Qualified(stay.Process, stay.State);
            var hasExit = _script.Declarations.OfType<TransitionDecl>()
                .Any(t => t.Process == stay.Process && t.From == stay.State)
                || _script.Declarations.OfType<StateReactionDecl>()
                    .Any(r => r.Process == stay.Process && r.State == stay.State);
            if (!hasExit)
                throw new ScriptException(stay.Line,
                    $"« {state} » déclare une durée de séjour mais aucune sortie : la durée ne serait pas traduite");
        }
    }

    /// <summary>« Sick » dans le processus Cell devient « Cell.Sick » ; un agent concret reste tel quel.</summary>
    private string ResolveStateName(string process, string name, int line)
    {
        var qualified = ProcessNames.Qualified(process, name);
        if (_types.ContainsKey(qualified)) return qualified;
        if (_types.TryGetValue(name, out var info) && info.IsConcrete && info.Emitted) return name;
        throw new ScriptException(line, $"« {name} » n'est ni un état de « {process} », ni un agent déclaré");
    }

    private static string Short(string qualified)
    {
        var dot = qualified.IndexOf('.');
        return dot < 0 ? qualified : qualified[(dot + 1)..];
    }

    // -----------------------------------------------------------------------
    // État initial et modificateurs
    // -----------------------------------------------------------------------

    private void AddStart(NbdModel model)
    {
        var cells = new List<int>(_gridWidth * _gridHeight);
        for (var i = 0; i < _gridWidth * _gridHeight; i++) cells.Add(-1);

        var random = new Random(_seed);
        foreach (var item in _script.Start)
        {
            switch (item)
            {
                case StartRandom start:
                {
                    if (_initialState.TryGetValue(start.Agent, out var initialState))
                        _notes.Add($"ligne {start.Line} : « {start.Agent} » désigne son état initial « {initialState} »");
                    var grain = ConcreteGrain(start.Agent, start.Line);
                    var free = cells.Select((value, index) => (value, index))
                        .Where(pair => pair.value < 0).Select(pair => pair.index).ToList();
                    if (start.Count > free.Count)
                        throw new ScriptException(start.Line,
                            $"{start.Count} agents demandés dans une grille de {free.Count} cellules libres");
                    for (var i = 0; i < start.Count; i++)
                    {
                        var pick = random.Next(free.Count);
                        cells[free[pick]] = grain.Id;
                        free.RemoveAt(pick);
                    }

                    break;
                }
                case StartAt start:
                {
                    var grain = ConcreteGrain(start.Agent, start.Line);
                    if (start.X < 0 || start.Y < 0 || start.X >= _gridWidth || start.Y >= _gridHeight)
                        throw new ScriptException(start.Line, $"position ({start.X},{start.Y}) hors de la grille");
                    cells[start.Y * _gridWidth + start.X] = grain.Id;
                    break;
                }
                case StartRect start:
                {
                    var grain = ConcreteGrain(start.Agent, start.Line);
                    var left = Math.Min(start.X1, start.X2);
                    var right = Math.Max(start.X1, start.X2);
                    var top = Math.Min(start.Y1, start.Y2);
                    var bottom = Math.Max(start.Y1, start.Y2);
                    if (left < 0 || top < 0 || right >= _gridWidth || bottom >= _gridHeight)
                        throw new ScriptException(start.Line,
                            $"rectangle ({start.X1},{start.Y1})-({start.X2},{start.Y2}) hors de la grille {_gridWidth}x{_gridHeight}");
                    for (var y = top; y <= bottom; y++)
                        for (var x = left; x <= right; x++)
                            cells[y * _gridWidth + x] = grain.Id;
                    break;
                }
            }
        }

        model.Simulation.Agents = cells;
    }

    private void AddModifiers(NISMA_Core.Model root)
    {
        // les modificateurs appartiennent à leurs labels avant toute compilation d'action,
        // car une action de modificateur peut viser un label qui contient des modificateurs
        for (var i = 0; i < _script.Modifiers.Count; i++)
            RegisterLabelMember(_script.Modifiers[i].Labels, "M", i);

        var index = 0;
        foreach (var modifier in _script.Modifiers)
        {
            var formula = modifier.Trigger switch
            {
                "every" => $"step % {modifier.Period} == 0",
                "at" => $"step == {modifier.Period}",
                "when" => ToFormula(modifier.Condition!, modifier.Line, cellContext: false),
                _ => throw new ScriptException(modifier.Line, "déclencheur inconnu"),
            };

            var compiled = new SimulationModifier($"modifier/{index + 1}", formula) { Id = index };
            root.Modifiers.Add(compiled);
            if (modifier.Actions.Count > 0)
                _pendingModifierActions.Add(new PendingModifierActions(compiled, index, modifier.Line,
                    modifier.Actions));
            index++;
        }
    }

    private void RegisterLabelMember(IReadOnlyList<string>? labels, string code, int id)
    {
        if (labels is null) return;
        foreach (var label in labels)
        {
            if (!_labelMembers.TryGetValue(label, out var members))
            {
                members = new List<LabelMember>();
                _labelMembers[label] = members;
            }

            var member = new LabelMember(code, id);
            if (!members.Contains(member)) members.Add(member);
        }
    }

    private void CompilePendingActions()
    {
        foreach (var pending in _pendingBehaviourActions)
            // NetBioDyn ne sépare plus les commandes par une virgule : « ; » entre deux
            // commandes d'une même ligne (le « , » y reste le séparateur d'arguments)
            pending.Behaviour.Actions = string.Join("; ", pending.Actions.Select(action =>
                CompileAction(action, pending.Line, pending.SubjectGrainId, pending.Neighbour)));

        foreach (var pending in _pendingModifierActions)
            pending.Modifier.Actions = string.Join("; ", pending.Actions.Select(action =>
                CompileAction(action, pending.Line, modifierId: pending.Index)));
    }

    private static int LabelTargetOrder(string code) => code switch
    {
        "B" => 0,
        "M" => 1,
        "F" => 2,
        "S" => 3,
        "G" => 4,
        "X" => 5,
        _ => 6,
    };

    private static string LabelName(Lexer.Tok token) => token.Text[1..];

    private bool IsDescendantLabel(string child, string ancestor)
    {
        var current = child;
        while (_labelInfos.TryGetValue(current, out var info) && info.Parent is not null)
        {
            if (info.Parent == ancestor) return true;
            current = info.Parent;
        }

        return false;
    }

    private string CompileLabelAction(List<Lexer.Tok> tokens, int line, string toggle)
    {
        var target = LabelName(tokens[1]);
        if (!_labelInfos.ContainsKey(target))
            throw new ScriptException(line, $"label « @{target} » inconnu");

        var excluded = new HashSet<string>(StringComparer.Ordinal);
        var index = 2;
        while (index < tokens.Count)
        {
            if (!tokens[index].Is("without"))
                throw new ScriptException(line,
                    $"texte inattendu « {tokens[index].Text} » (attendu : without @sous_label)");
            index++;
            if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Label)
                throw new ScriptException(line, "attendu @sous_label après without");
            while (true)
            {
                if (tokens[index].Kind != Lexer.TokKind.Label)
                    throw new ScriptException(line, "attendu @sous_label après without");
                var excludedName = LabelName(tokens[index]);
                if (!_labelInfos.ContainsKey(excludedName))
                    throw new ScriptException(line, $"label « @{excludedName} » inconnu");
                if (!IsDescendantLabel(excludedName, target))
                    throw new ScriptException(line,
                        $"« @{excludedName} » n'est pas un sous-label de « @{target} »");
                excluded.Add(excludedName);
                index++;
                if (index < tokens.Count && tokens[index].Is(","))
                {
                    index++;
                    continue;
                }

                break;
            }
        }

        var excludedMembers = new HashSet<LabelMember>();
        foreach (var name in excluded)
            foreach (var member in _labelMembers[name])
                excludedMembers.Add(member);

        var members = _labelMembers[target].Where(member => !excludedMembers.Contains(member))
            .OrderBy(member => LabelTargetOrder(member.Code))
            .ThenBy(member => member.Id)
            .ToList();
        if (members.Count == 0)
            throw new ScriptException(line,
                excluded.Count == 0
                    ? $"le label « @{target} » ne contient aucun élément activable"
                    : $"le label « @{target} » ne contient plus d'élément activable après les exclusions");

        return string.Join("; ", members.Select(member => $"Set({member.Code}, {member.Id}, {toggle})"));
    }

    /// <summary>
    /// Actions de dessin au niveau naturel : formes d'agents (`add/erase N Agent in rect|circle...`) et
    /// méta-actions de champ (`set/add/erase/fill field ...`) avec leurs options (force, hardness, size,
    /// fill/outline, effect, exclude). Renvoie false quand la ligne n'est pas une action de dessin, pour
    /// laisser les actions de cellule et les autres méta-actions suivre leur chemin.
    /// </summary>
    private bool TryCompileDrawingAction(List<Lexer.Tok> tokens, int line, int? modifierId, out string result)
    {
        result = "";
        if (tokens.Count < 2) return false;
        if (tokens[0].Is("clear") && tokens[1].Is("fields"))
        {
            if (modifierId is null) throw new ScriptException(line,
                "clear fields est une méta-action : elle n'a de sens que dans un modificateur");
            if (tokens.Count != 2) throw new ScriptException(line, "attendu : clear fields");
            result = "EraseField(world, All)";
            return true;
        }
        if ((tokens[0].Is("set") || tokens[0].Is("add") || tokens[0].Is("erase") ||
             tokens[0].Is("fill") || tokens[0].Is("clear")) && tokens[1].Is("field"))
        {
            result = CompileFieldDrawingAction(tokens, line, modifierId);
            return true;
        }
        if (tokens[0].Is("add") || tokens[0].Is("erase"))
            return TryCompileAgentDrawingAction(tokens, line, modifierId, out result);
        return false;
    }

    private string CompileFieldDrawingAction(List<Lexer.Tok> tokens, int line, int? modifierId)
    {
        if (modifierId is null) throw new ScriptException(line,
            "le dessin de champ est une méta-action : elle n'a de sens que dans un modificateur");
        var verb = tokens[0].Text;
        var index = 2;

        int ReadInt(string what)
        {
            if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Number ||
                tokens[index].Number != Math.Floor(tokens[index].Number))
                throw new ScriptException(line,
                    $"entier attendu pour {what}, trouvé « {(index < tokens.Count ? tokens[index].Text : "fin de ligne")} »");
            var value = (int)tokens[index].Number;
            index++;
            return value;
        }

        void Expect(string text)
        {
            if (index >= tokens.Count || tokens[index].Text != text)
                throw new ScriptException(line,
                    $"attendu « {text} », trouvé « {(index < tokens.Count ? tokens[index].Text : "fin de ligne")} »");
            index++;
        }

        (int x, int y) ReadPair()
        {
            Expect("(");
            var x = ReadInt("x");
            Expect(",");
            var y = ReadInt("y");
            Expect(")");
            return (x, y);
        }

        string ReadFieldTarget()
        {
            if (index >= tokens.Count)
                throw new ScriptException(line, "nom de champ attendu (ou all)");
            var token = tokens[index++];
            if (token.Kind == Lexer.TokKind.Word && token.Text.Equals("all", StringComparison.OrdinalIgnoreCase))
                return "All";
            if (token.Kind == Lexer.TokKind.Word && _fieldIds.TryGetValue(token.Text, out var id))
                return id.ToString();
            throw new ScriptException(line, $"champ inconnu « {token.Text} » (déclarez-le dans # model)");
        }

        double ReadUnit(string option)
        {
            if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Number)
                throw new ScriptException(line, $"nombre attendu pour {option}");
            var value = tokens[index++].Number;
            if (value < 0 || value > 1)
                throw new ScriptException(line, $"{option} doit être entre 0 et 1 : reçu {Number(value)}");
            return value;
        }

        string ReadExclude()
        {
            if (index >= tokens.Count)
                throw new ScriptException(line, "exclude attend all, none ou un nom d'agent");
            var token = tokens[index++];
            if (token.Kind == Lexer.TokKind.Word && token.Text.Equals("all", StringComparison.OrdinalIgnoreCase))
                return "All";
            if (token.Kind == Lexer.TokKind.Word && token.Text.Equals("none", StringComparison.OrdinalIgnoreCase))
                return "None";
            if (token.Kind == Lexer.TokKind.Number && token.Number == Math.Floor(token.Number))
                return ((int)token.Number).ToString();
            if (token.Kind == Lexer.TokKind.Word)
                return ConcreteGrain(token.Text, line).Id.ToString();
            throw new ScriptException(line, $"exclude invalide « {token.Text} » (all, none ou un nom d'agent)");
        }

        string ReadShape(ref int x1, ref int y1, ref int x2, ref int y2)
        {
            if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Word)
                throw new ScriptException(line, "forme attendue : rect, circle, line, point ou world");
            var word = tokens[index++].Text.ToLowerInvariant();
            switch (word)
            {
                case "world":
                    return "world";
                case "rect":
                case "rectangle":
                case "square":
                {
                    var a = ReadPair();
                    Expect("-");
                    var b = ReadPair();
                    x1 = a.x; y1 = a.y; x2 = b.x; y2 = b.y;
                    return "rect";
                }
                case "line":
                {
                    var a = ReadPair();
                    Expect("-");
                    var b = ReadPair();
                    x1 = a.x; y1 = a.y; x2 = b.x; y2 = b.y;
                    return "line";
                }
                case "circle":
                case "disc":
                {
                    var center = ReadPair();
                    x1 = center.x; y1 = center.y;
                    x2 = ReadInt("rayon");
                    return "circle";
                }
                case "point":
                {
                    var p = ReadPair();
                    x1 = p.x; y1 = p.y;
                    return "point";
                }
                default:
                    throw new ScriptException(line,
                        $"forme inconnue « {word} » (rect, circle, line, point ou world)");
            }
        }

        List<string> ReadOptions(string? shape, bool erase)
        {
            var options = new List<string>();
            // NF refuses any option given twice (fill and outline are the same option): catch it
            // here so the natural language cannot produce a .nbd2 the engine rejects.
            var seen = new HashSet<string>();
            void Once(string key)
            {
                if (!seen.Add(key))
                    throw new ScriptException(line, $"option « {key} » donnée deux fois");
            }
            while (index < tokens.Count)
            {
                if (tokens[index].Kind != Lexer.TokKind.Word)
                    throw new ScriptException(line, $"option de dessin attendue, trouvé « {tokens[index].Text} »");
                var key = tokens[index++].Text.ToLowerInvariant();
                switch (key)
                {
                    case "outline":
                        if (shape is not ("rect" or "circle" or "world"))
                            throw new ScriptException(line, "outline n'est valable que pour rect, circle ou world");
                        Once("fill");
                        options.Add("fill=false");
                        break;
                    case "fill":
                    {
                        if (shape is not ("rect" or "circle" or "world"))
                            throw new ScriptException(line, "fill n'est valable que pour rect, circle ou world");
                        if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Word ||
                            (tokens[index].Text != "true" && tokens[index].Text != "false"))
                            throw new ScriptException(line, "fill attend true ou false");
                        Once("fill");
                        options.Add("fill=" + tokens[index++].Text);
                        break;
                    }
                    case "force":
                        if (erase) throw new ScriptException(line, "force n'a pas de sens avec erase field");
                        Once("force");
                        options.Add("force=" + Number(ReadUnit("force")));
                        break;
                    case "hardness":
                        if (shape is null) throw new ScriptException(line, "hardness n'est pas valable pour fill field");
                        Once("hardness");
                        options.Add("hardness=" + Number(ReadUnit("hardness")));
                        break;
                    case "size":
                    {
                        if (shape is not ("point" or "line"))
                            throw new ScriptException(line, "size n'est valable que pour point ou line");
                        Once("size");
                        var size = ReadInt("size");
                        if (size < 1) throw new ScriptException(line, "size doit être au moins 1");
                        options.Add("size=" + size);
                        break;
                    }
                    case "effect":
                    {
                        if (shape is not null)
                            throw new ScriptException(line, "effect n'est valable que pour fill field (set/add field choisit l'effet par le verbe)");
                        if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Word)
                            throw new ScriptException(line, "effect attend replace ou add");
                        var effect = tokens[index++].Text.ToLowerInvariant();
                        if (effect is not ("replace" or "add"))
                            throw new ScriptException(line, "effect attend replace ou add");
                        Once("effect");
                        options.Add("effect=" + (effect == "add" ? "Add" : "Replace"));
                        break;
                    }
                    case "exclude":
                        Once("exclude");
                        options.Add("exclude=" + ReadExclude());
                        break;
                    default:
                        throw new ScriptException(line,
                            $"option inconnue « {key} » (force, hardness, size, fill, outline, effect, exclude)");
                }
            }
            return options;
        }

        if (verb == "clear")
        {
            var target = ReadFieldTarget();
            if (index != tokens.Count) throw new ScriptException(line, "attendu : clear field CHAMP (ou all)");
            return $"EraseField(world, {target})";
        }

        var field = ReadFieldTarget();

        if (verb == "fill")
        {
            if (index >= tokens.Count || !tokens[index].Is("at"))
                throw new ScriptException(line, "attendu « fill field CHAMP at (x, y) »");
            index++;
            var point = ReadPair();
            var opts = ReadOptions(null, false);
            var args = new List<string> { field, point.x.ToString(), point.y.ToString() };
            args.AddRange(opts);
            return $"FillField({string.Join(", ", args)})";
        }

        var actionName = verb switch
        {
            "set" => "SetField",
            "add" => "AddField",
            "erase" => "EraseField",
            _ => throw new ScriptException(line, $"verbe de dessin inconnu « {verb} »"),
        };
        var erase = verb == "erase";
        int x1 = 0, y1 = 0, x2 = 0, y2 = 0;
        string paintShape;
        if (erase && (index >= tokens.Count ||
                      !(tokens[index].Kind == Lexer.TokKind.Word &&
                        (tokens[index].Text is "rect" or "rectangle" or "square" or "circle" or "disc" or
                            "line" or "point" or "world"))))
        {
            paintShape = "world";
        }
        else
        {
            paintShape = ReadShape(ref x1, ref y1, ref x2, ref y2);
        }
        var paintOptions = ReadOptions(paintShape, erase);
        var paintArgs = new List<string> { paintShape, field };
        switch (paintShape)
        {
            case "rect":
            case "line":
                paintArgs.Add(x1.ToString());
                paintArgs.Add(y1.ToString());
                paintArgs.Add(x2.ToString());
                paintArgs.Add(y2.ToString());
                break;
            case "circle":
                paintArgs.Add(x1.ToString());
                paintArgs.Add(y1.ToString());
                paintArgs.Add(x2.ToString());
                break;
            case "point":
                paintArgs.Add(x1.ToString());
                paintArgs.Add(y1.ToString());
                break;
        }
        paintArgs.AddRange(paintOptions);
        return $"{actionName}({string.Join(", ", paintArgs)})";
    }

    /// <summary>
    /// Formes d'agents au niveau naturel : `add N Agent in square|rect|circle ... [outline]`,
    /// `add N Agent on line ...`, `add Agent at (x, y)`, et les effacements correspondants.
    /// </summary>
    private bool TryCompileAgentDrawingAction(List<Lexer.Tok> tokens, int line, int? modifierId, out string result)
    {
        result = "";
        var adding = tokens[0].Is("add");
        var index = 1;
        if (index >= tokens.Count) return false;

        int ReadInt(string what)
        {
            if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Number ||
                tokens[index].Number != Math.Floor(tokens[index].Number))
                throw new ScriptException(line,
                    $"entier attendu pour {what}, trouvé « {(index < tokens.Count ? tokens[index].Text : "fin de ligne")} »");
            var value = (int)tokens[index].Number;
            index++;
            return value;
        }

        void Expect(string text)
        {
            if (index >= tokens.Count || tokens[index].Text != text)
                throw new ScriptException(line,
                    $"attendu « {text} », trouvé « {(index < tokens.Count ? tokens[index].Text : "fin de ligne")} »");
            index++;
        }

        (int x, int y) ReadPair()
        {
            Expect("(");
            var x = ReadInt("x");
            Expect(",");
            var y = ReadInt("y");
            Expect(")");
            return (x, y);
        }

        if (adding)
        {
            var count = 1;
            if (index < tokens.Count && tokens[index].Kind == Lexer.TokKind.Number)
                count = ReadInt("nombre d'agents");
            if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Word) return false;
            var grainName = tokens[index].Text;
            // le verbe add est aussi celui des actions de cellule (`add CHAMP delta`) : sans
            // préposition de forme, on laisse la main aux autres actions
            if (index + 1 >= tokens.Count) return false;
            var prep = tokens[index + 1].Text;
            if (prep is not ("in" or "on" or "at")) return false;
            if (modifierId is null) throw new ScriptException(line,
                "add Agent ... est une méta-action : elle n'a de sens que dans un modificateur");
            var grain = ConcreteGrain(grainName, line);
            index += 2;
            if (prep == "at")
            {
                if (count != 1) throw new ScriptException(line, "add Agent at (x, y) n'accepte qu'un agent");
                var p = ReadPair();
                if (index != tokens.Count) throw new ScriptException(line, "argument en trop dans add Agent at (x, y)");
                result = $"AddAgent(point, 0, {grain.Id}, {p.x}, {p.y})";
                return true;
            }
            if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Word)
                throw new ScriptException(line, "forme attendue après add N Agent in/on");
            var shapeWord = tokens[index++].Text.ToLowerInvariant();
            if (prep == "on")
            {
                if (shapeWord != "line")
                    throw new ScriptException(line, "attendu : add N Agent on line (x1,y1)-(x2,y2)");
                var a = ReadPair(); Expect("-"); var b = ReadPair();
                if (index != tokens.Count) throw new ScriptException(line, "argument en trop après la ligne");
                result = $"AddAgent(line, 0, {grain.Id}, {count}, {a.x}, {a.y}, {b.x}, {b.y})";
                return true;
            }
            var fill = true;
            int x1 = 0, y1 = 0, x2 = 0, y2 = 0;
            if (shapeWord is "rect" or "rectangle" or "square")
            {
                var a = ReadPair(); Expect("-"); var b = ReadPair();
                x1 = a.x; y1 = a.y; x2 = b.x; y2 = b.y;
            }
            else if (shapeWord is "circle" or "disc")
            {
                var c = ReadPair();
                x1 = c.x; y1 = c.y; x2 = ReadInt("rayon");
            }
            else
            {
                throw new ScriptException(line,
                    $"forme inconnue « {shapeWord} » (square, rect, circle, line, point)");
            }
            if (index < tokens.Count && tokens[index].Is("outline"))
            {
                fill = false;
                index++;
            }
            if (index != tokens.Count) throw new ScriptException(line, "argument en trop après la forme");
            result = shapeWord is "circle" or "disc"
                ? $"AddAgent(circle, 0, {grain.Id}, {count}, {x1}, {y1}, {x2}{(fill ? "" : ", false")})"
                : $"AddAgent(rect, 0, {grain.Id}, {count}, {x1}, {y1}, {x2}, {y2}{(fill ? "" : ", false")})";
            return true;
        }

        // erase ...
        if (tokens.Count < 2) return false;
        if (modifierId is null) throw new ScriptException(line,
            "erase Agent ... est une méta-action : elle n'a de sens que dans un modificateur");
        if (tokens[index].Is("all"))
        {
            index++;
            if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Word)
                throw new ScriptException(line, "attendu : erase all Agent");
            var grain = ConcreteGrain(tokens[index++].Text, line);
            if (index != tokens.Count) throw new ScriptException(line, "argument en trop dans erase all Agent");
            result = $"EraseAgent(world, 0, {grain.Id})";
            return true;
        }
        var allTypes = false;
        if (tokens[index].Is("agents"))
        {
            allTypes = true;
            index++;
        }
        if (index >= tokens.Count) throw new ScriptException(line,
            "attendu : erase Agent [in forme] ou erase all Agent");
        if (allTypes)
        {
            // erase agents in rect ... : tous les types
            if (!tokens[index].Is("in") && !tokens[index].Is("on") && !tokens[index].Is("at"))
                throw new ScriptException(line, "attendu : erase agents in rect|circle|line|at (x,y)");
            var prep = tokens[index++].Text;
            if (prep == "at")
            {
                var p = ReadPair();
                if (index != tokens.Count) throw new ScriptException(line, "argument en trop");
                result = $"EraseAgent(point, 0, {p.x}, {p.y})";
                return true;
            }
            if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Word)
                throw new ScriptException(line, "forme attendue");
            var shapeWord = tokens[index++].Text.ToLowerInvariant();
            if (prep == "on")
            {
                if (shapeWord != "line") throw new ScriptException(line, "attendu : erase agents on line ...");
                var a = ReadPair(); Expect("-"); var b = ReadPair();
                if (index != tokens.Count) throw new ScriptException(line, "argument en trop");
                result = $"EraseAgent(line, 0, {a.x}, {a.y}, {b.x}, {b.y})";
                return true;
            }
            var fill = true;
            int x1 = 0, y1 = 0, x2 = 0, y2 = 0;
            if (shapeWord is "rect" or "rectangle" or "square")
            {
                var a = ReadPair(); Expect("-"); var b = ReadPair();
                x1 = a.x; y1 = a.y; x2 = b.x; y2 = b.y;
            }
            else if (shapeWord is "circle" or "disc")
            {
                var c = ReadPair(); x1 = c.x; y1 = c.y; x2 = ReadInt("rayon");
            }
            else throw new ScriptException(line, "forme inconnue (rect, circle, line, point)");
            if (index < tokens.Count && tokens[index].Is("outline")) { fill = false; index++; }
            if (index != tokens.Count) throw new ScriptException(line, "argument en trop");
            result = shapeWord is "circle" or "disc"
                ? $"EraseAgent(circle, 0, {x1}, {y1}, {x2}{(fill ? "" : ", false")})"
                : $"EraseAgent(rect, 0, {x1}, {y1}, {x2}, {y2}{(fill ? "" : ", false")})";
            return true;
        }
        if (tokens[index].Kind != Lexer.TokKind.Word) return false;
        var targetName = tokens[index].Text;
        if (index + 1 >= tokens.Count)
        {
            var grain = ConcreteGrain(targetName, line);
            result = $"EraseAgent(world, 0, {grain.Id})";
            return true;
        }
        var next = tokens[index + 1].Text;
        if (next == "everywhere")
        {
            var grain = ConcreteGrain(targetName, line);
            if (index + 2 != tokens.Count) throw new ScriptException(line, "argument en trop");
            result = $"EraseAgent(world, 0, {grain.Id})";
            return true;
        }
        if (next is not ("in" or "on" or "at")) return false;
        var target = ConcreteGrain(targetName, line);
        index += 2;
        if (next == "at")
        {
            var p = ReadPair();
            if (index != tokens.Count) throw new ScriptException(line, "argument en trop");
            result = $"EraseAgent(point, 0, {target.Id}, {p.x}, {p.y})";
            return true;
        }
        if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Word)
            throw new ScriptException(line, "forme attendue");
        var eraseShape = tokens[index++].Text.ToLowerInvariant();
        if (next == "on")
        {
            if (eraseShape != "line") throw new ScriptException(line, "attendu : erase Agent on line ...");
            var a = ReadPair(); Expect("-"); var b = ReadPair();
            if (index != tokens.Count) throw new ScriptException(line, "argument en trop");
            result = $"EraseAgent(line, 0, {target.Id}, {a.x}, {a.y}, {b.x}, {b.y})";
            return true;
        }
        var eraseFill = true;
        int ex1 = 0, ey1 = 0, ex2 = 0, ey2 = 0;
        if (eraseShape is "rect" or "rectangle" or "square")
        {
            var a = ReadPair(); Expect("-"); var b = ReadPair();
            ex1 = a.x; ey1 = a.y; ex2 = b.x; ey2 = b.y;
        }
        else if (eraseShape is "circle" or "disc")
        {
            var c = ReadPair(); ex1 = c.x; ey1 = c.y; ex2 = ReadInt("rayon");
        }
        else throw new ScriptException(line, "forme inconnue (rect, circle, line, point)");
        if (index < tokens.Count && tokens[index].Is("outline")) { eraseFill = false; index++; }
        if (index != tokens.Count) throw new ScriptException(line, "argument en trop");
        result = eraseShape is "circle" or "disc"
            ? $"EraseAgent(circle, 0, {target.Id}, {ex1}, {ey1}, {ex2}{(eraseFill ? "" : ", false")})"
            : $"EraseAgent(rect, 0, {target.Id}, {ex1}, {ey1}, {ex2}, {ey2}{(eraseFill ? "" : ", false")})";
        return true;
    }

    private string CompileAction(string text, int line, int? subjectGrainId = null, bool neighbourRule = false,
        int? modifierId = null)
    {
        var tokens = Lexer.Tokenize(line, text);
        if (tokens.Count == 1)
        {
            return tokens[0].Text switch
            {
                "pause" => "Pause()",
                "capture" => "Capture()",
                _ => throw new ScriptException(line, $"action inconnue « {tokens[0].Text} »"),
            };
        }

        // dessin naturel des agents et des champs (méta-actions de formes, remplissage, exclusion)
        if (TryCompileDrawingAction(tokens, line, modifierId, out var drawingAction))
            return drawingAction;

        // move right|left|up|down : déplace l'agent du comportement d'une case (parois toriques)
        if (tokens[0].Is("move"))
        {
            if (tokens.Count != 2 || tokens[1].Kind != Lexer.TokKind.Word)
                throw new ScriptException(line, "attendu : move right|left|up|down");
            if (neighbourRule)
                throw new ScriptException(line,
                    "move déplace l'agent du comportement : une règle « neighbour » n'a pas d'agent principal à déplacer");
            if (subjectGrainId is not int movedId)
                throw new ScriptException(line, "move n'a de sens que dans l'action d'un comportement");
            var (dx, dy) = tokens[1].Text switch
            {
                "right" => (1, 0),
                "left" => (-1, 0),
                "up" => (0, -1),
                "down" => (0, 1),
                _ => throw new ScriptException(line,
                    $"direction inconnue « {tokens[1].Text} » (right, left, up, down)"),
            };
            return $"Move({movedId}, 0, 0, {dx}, {dy})";
        }

        // deactivate BLOC / activate BLOC : bascule tous les comportements du bloc nommé ;
        // deactivate self / activate self (modificateur seulement) : bascule le modificateur
        // qui porte l'action, via son id (Set(M, id, OFF|ON)).
        if (tokens[0].Is("deactivate") || tokens[0].Is("activate"))
        {
            var toggle = tokens[0].Is("activate") ? "ON" : "OFF";
            if (tokens.Count >= 2 && tokens[1].Kind == Lexer.TokKind.Label)
            {
                if (modifierId is null)
                    throw new ScriptException(line,
                        "activate/deactivate @label est une action de modificateur, pas une action de comportement");
                return CompileLabelAction(tokens, line, toggle);
            }
            if (tokens.Count != 2 || tokens[1].Kind != Lexer.TokKind.Word)
                throw new ScriptException(line,
                    "attendu : deactivate NOM (bloc ## de # model), deactivate self (modificateur), " +
                    "deactivate @label [without @sous_label], ou activate");
            if (tokens[1].Text == "self")
            {
                if (modifierId is not int selfId)
                    throw new ScriptException(line,
                        "deactivate self n'a de sens que dans l'action d'un modificateur");
                return $"Set(M, {selfId}, {toggle})";
            }
            if (modifierId is null)
                throw new ScriptException(line,
                    "activate/deactivate est une action de modificateur, pas une action de comportement");
            var blockName = tokens[1].Text;
            if (!_blockBehaviours.TryGetValue(blockName, out var blockIds) || blockIds.Count == 0)
                throw new ScriptException(line,
                    $"bloc « {blockName} » inconnu : aucun comportement de ce nom dans # model");
            return string.Join("; ", blockIds.Select(id => $"Set(B, {id}, {toggle})"));
        }

        // set(P, nom, valeur) : variable globale
        if (tokens[0].Is("set") && tokens.Count >= 7 && tokens[1].Is("(") &&
            tokens[2].Is("P") && tokens[3].Is(","))
        {
            if (tokens.Count <= 4 || tokens[4].Kind is not (Lexer.TokKind.Word or Lexer.TokKind.String))
                throw new ScriptException(line, "nom de variable attendu dans set(P, nom, valeur)");
            var name = tokens[4].Text;
            if (!_variableNames.Contains(name))
                throw new ScriptException(line,
                    $"variable globale « {name} » inconnue (déclarez-la dans # variables)");
            if (!tokens[5].Is(",") || !tokens[^1].Is(")"))
                throw new ScriptException(line, "attendu : set(P, nom, valeur)");
            if (tokens.Count <= 7)
                throw new ScriptException(line, "valeur attendue dans set(P, nom, valeur)");
            var valueText = PropertyLiteral.RenderTokens(tokens, 6, tokens.Count - 1);
            return $"set(P, \"{name}\", {valueText})";
        }

        // set PROPRIETE [at (dx, dy)] VALEUR : propriété d'agent (sa propre case par défaut)
        if (tokens[0].Is("set") && tokens.Count >= 2 && tokens[1].Kind == Lexer.TokKind.Word &&
            _propertyDefaults.ContainsKey(tokens[1].Text))
        {
            var property = tokens[1].Text;
            if (_fieldIds.ContainsKey(property))
                throw new ScriptException(line,
                    $"« {property} » est à la fois un champ et une propriété d'agent : renommez l'un des deux");
            var valueStart = 2;
            var dx = 0;
            var dy = 0;
            if (tokens.Count > 2 && tokens[2].Is("at"))
            {
                if (tokens.Count < 4 || !tokens[3].Is("("))
                    throw new ScriptException(line, "attendu « at (dx, dy) » après la propriété : set masse at (0, 1) 5");
                var index = 4;
                dx = OffsetToken(tokens, index, line, out index);
                if (index >= tokens.Count || !tokens[index].Is(","))
                    throw new ScriptException(line, "attendu « , » dans « at (dx, dy) »");
                index++;
                dy = OffsetToken(tokens, index, line, out index);
                if (index >= tokens.Count || !tokens[index].Is(")"))
                    throw new ScriptException(line, "attendu « ) » dans « at (dx, dy) »");
                index++;
                valueStart = index;
            }

            if (valueStart >= tokens.Count)
                throw new ScriptException(line, $"valeur attendue après « set {property} »");
            var value = PropertySetValue(property, tokens, valueStart, tokens.Count, line);
            return $"set(\"{property}\", {dx}, {dy}, {value})";
        }

        // set FIELD VALUE  (sur la cellule courante)
        if (tokens[0].Is("set") && tokens.Count == 3)
        {
            if (!_fieldIds.TryGetValue(tokens[1].Text, out var fieldId))
                throw new ScriptException(line,
                    $"« {tokens[1].Text} » n'est ni un champ, ni une propriété d'agent");
            return $"SetField({fieldId}, 0, 0, {Number(Parse(tokens[2].Text, line))})";
        }

        // add FIELD DELTA : ajoute delta au champ sur la cellule courante
        if (tokens[0].Is("add") && tokens.Count == 3 && _fieldIds.ContainsKey(tokens[1].Text))
        {
            var fieldId = _fieldIds[tokens[1].Text];
            return $"AddField({fieldId}, 0, 0, {Number(Parse(tokens[2].Text, line))})";
        }

        // add N Agent in square (x1,y1)-(x2,y2)
        if (tokens[0].Is("add") && tokens.Count >= 9)
        {
            var count = (int)Parse(tokens[1].Text, line);
            var grain = ConcreteGrain(tokens[2].Text, line);
            // le premier nombre est le compte, les quatre suivants le rectangle
            var numbers = tokens.Where(t => t.Kind == Lexer.TokKind.Number).Select(t => (int)t.Number).Skip(1).ToList();
            if (numbers.Count != 4)
                throw new ScriptException(line, "attendu un rectangle (x1,y1)-(x2,y2)");
            // Langage harmonisé de NF : AddAgent(rect, id du monde, grain, N, x1, y1, x2, y2)
            return $"AddAgent(rect, 0, {grain.Id}, {count}, {numbers[0]}, {numbers[1]}, {numbers[2]}, {numbers[3]})";
        }

        throw new ScriptException(line, $"action non implémentée dans le prototype : « {text} »");
    }

    /// <summary>Un décalage -1, 0 ou 1 dans « at (dx, dy) » d'une action.</summary>
    private static int OffsetToken(List<Lexer.Tok> tokens, int index, int line, out int next)
    {
        if (index >= tokens.Count || tokens[index].Kind != Lexer.TokKind.Number ||
            tokens[index].Number != Math.Floor(tokens[index].Number))
            throw new ScriptException(line, "attendu un décalage entier (-1, 0 ou 1) dans « at (dx, dy) »");
        var value = (int)tokens[index].Number;
        if (value < -1 || value > 1)
            throw new ScriptException(line, "un décalage vaut -1, 0 ou 1 : reçu " + value);
        next = index + 1;
        return value;
    }

    /// <summary>
    /// Valeur écrite par <c>set PROPRIETE …</c> : un littéral du type déclaré (nombre, booléen,
    /// texte, vecteur, matrice) ou, pour une propriété numérique, une expression de nombres et
    /// de propriétés d'agent : <c>set masse masse / 2</c> devient <c>get("masse") / 2</c>.
    /// </summary>
    private string PropertySetValue(string property, List<Lexer.Tok> tokens, int start, int end, int line)
    {
        var type = _propertyDefaults[property].Type;
        // tirage aléatoire : rand("bool", "bernoulli", 0.4), rand("int", "uniform", 1, 6)…
        if (tokens[start].Is("rand") && start + 1 < end && tokens[start + 1].Is("("))
        {
            if (start + 3 >= end || tokens[start + 2].Kind != Lexer.TokKind.String)
                throw new ScriptException(line,
                    "rand attend son type en premier argument : rand(\"bool\", \"bernoulli\", 0.4)");
            var produced = tokens[start + 2].Text;
            var compatible = (type, produced) switch
            {
                ("bool", "bool") => true,
                ("string", "string") => true,
                ("uint" or "int", "int") => true,
                ("double" or "positiveDouble", "double") => true,
                _ => false,
            };
            if (!compatible)
                throw new ScriptException(line,
                    $"rand produit « {produced} » : incompatible avec la propriété « {property} » ({type})");
            return PropertyLiteral.RenderTokens(tokens, start, end);
        }

        if (end - start == 1)
        {
            var token = tokens[start];
            if (type == "string")
            {
                if (token.Kind != Lexer.TokKind.String)
                    throw new ScriptException(line,
                        $"la propriété « {property} » est un texte : écrivez la valeur entre guillemets");
                return "\"" + PropertyLiteral.RenderTokens(tokens, start, end).Trim('"') + "\"";
            }

            if (token.Kind == Lexer.TokKind.String)
                throw new ScriptException(line,
                    $"la propriété « {property} » est de type {type} : la valeur ne s'écrit pas entre guillemets");
            var raw = token.Text;
            if (type is "vector2" or "vector3" or "matrix2" or "matrix3")
                raw = PropertyLiteral.RenderTokens(tokens, start, end);
            if (!PropertyLiteral.TryNormalize(type, raw, out var normalized, out var error))
                throw new ScriptException(line, error ?? $"valeur invalide pour la propriété « {property} »");
            return normalized;
        }

        if (type is "string" or "bool" or "vector2" or "vector3" or "matrix2" or "matrix3")
            throw new ScriptException(line,
                $"la propriété « {property} » ({type}) attend un littéral unique");
        return NumericPropertyExpression(property, tokens, start, end, line);
    }

    /// <summary>
    /// Expression arithmétique sur une propriété numérique : nombres, + - * / %, parenthèses et
    /// noms de propriétés d'agent, chaque nom devenant <c>get("nom")</c> (la case de l'agent).
    /// </summary>
    private string NumericPropertyExpression(string property, List<Lexer.Tok> tokens, int start, int end, int line)
    {
        var parts = new List<string>();
        for (var i = start; i < end; i++)
        {
            var token = tokens[i];
            if (token.Kind == Lexer.TokKind.Number)
            {
                parts.Add(token.Text);
                continue;
            }

            if (token.Is("(") || token.Is(")"))
            {
                parts.Add(token.Text);
                continue;
            }

            if (token.Text is "+" or "-" or "*" or "/" or "%")
            {
                parts.Add(token.Text);
                continue;
            }

            if (token.Kind == Lexer.TokKind.Word && _propertyDefaults.ContainsKey(token.Text))
            {
                parts.Add($"get(\"{token.Text}\")");
                continue;
            }

            throw new ScriptException(line,
                $"terme inattendu « {token.Text} » dans la valeur de la propriété « {property} » " +
                "(nombres, opérateurs + - * / % et noms de propriétés seulement)");
        }

        if (parts.Count == 0)
            throw new ScriptException(line, $"valeur attendue pour la propriété « {property} »");
        return string.Join("", parts);
    }

    // -----------------------------------------------------------------------
    // Résolution des noms
    // -----------------------------------------------------------------------

    private List<TypeInfo> ConcreteSet(string name, int line)
    {
        if (_types.TryGetValue(name, out var info))
        {
            var members = _types.Values
                .Where(t => t.IsConcrete && t.Emitted && DescendsFrom(t, name))
                .ToList();
            if (info.IsConcrete && info.Emitted) members.Insert(0, info);
            return members;
        }

        if (_tags.Contains(name))
            return _types.Values
                .Where(t => t.IsConcrete && t.Emitted && EffectiveTags(t).Contains(name))
                .ToList();

        if (line == 0) return new List<TypeInfo>();
        throw new ScriptException(line, $"« {name} » n'est ni un agent, ni un type, ni un tag déclaré");
    }

    /// <summary>
    /// Tags effectifs : ceux du type et de ses ancêtres, moins ceux dont il est déshérité par
    /// `without`. Un type hérite donc des caractéristiques de son parent, et peut en refuser.
    /// </summary>
    private List<string> EffectiveTags(TypeInfo info)
    {
        var chain = new List<TypeInfo>();
        var guard = 0;
        for (var current = info; current is not null && guard++ < 32;)
        {
            chain.Insert(0, current);
            current = current.Parent is not null && _types.TryGetValue(current.Parent, out var parent)
                ? parent
                : null;
        }

        var tags = new List<string>();
        foreach (var type in chain)
        {
            foreach (var tag in type.Tags)
                if (!tags.Contains(tag)) tags.Add(tag);
            foreach (var name in type.Without) tags.Remove(name);
        }

        return tags;
    }

    /// <summary>
    /// Propriétés effectives : celles des ancêtres d'abord, puis du type (une redéfinition
    /// remplace la valeur), moins celles dont il est déshérité. Une propriété déclarée par un
    /// ancêtre puis retirée par `without` ne figure pas dans le grain produit.
    /// </summary>
    private List<(string Name, string Value)> EffectiveProperties(TypeInfo info)
    {
        var chain = new List<TypeInfo>();
        var guard = 0;
        for (var current = info; current is not null && guard++ < 32;)
        {
            chain.Insert(0, current);
            current = current.Parent is not null && _types.TryGetValue(current.Parent, out var parent)
                ? parent
                : null;
        }

        var values = new List<(string Name, string Value)>();
        foreach (var type in chain)
        {
            foreach (var (name, value) in type.Properties)
            {
                var index = values.FindIndex(v => v.Name == name);
                if (index >= 0) values[index] = (name, value);
                else values.Add((name, value));
            }

            foreach (var name in type.Without)
            {
                var index = values.FindIndex(v => v.Name == name);
                if (index >= 0) values.RemoveAt(index);
            }
        }

        return values;
    }

    /// <summary>Vrai si [info] refuse le comportement nommé [name] par `without`.</summary>
    private bool RejectsBehaviour(TypeInfo info, string? name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        return info.Without.Contains(name, StringComparer.Ordinal);
    }

    private bool DescendsFrom(TypeInfo candidate, string ancestor)
    {
        var current = candidate.Parent;
        var guard = 0;
        while (current is not null && guard++ < 32)
        {
            if (current == ancestor) return true;
            current = _types.TryGetValue(current, out var parent) ? parent.Parent : null;
        }

        return false;
    }

    private int CandidatesToId(string name, List<TypeInfo> candidates, int line)
    {
        if (candidates.Count == 0)
            throw new ScriptException(line, $"le produit « {name} » ne désigne aucun agent concret");
        if (candidates.Count > 1)
            throw new ScriptException(line,
                $"« {name} » est ambigu : {string.Join(", ", candidates.Select(c => c.Name))} " +
                "répondent tous à ce nom. Nommez l'agent voulu.");
        return candidates[0].Id;
    }

    private Grain ConcreteGrain(string name, int line)
    {
        if (_types.TryGetValue(name, out var exact) && exact.IsConcrete)
        {
            // un agent remplacé par ses états désigne son état initial
            if (!exact.Emitted && _initialState.TryGetValue(name, out var initial)) name = initial;
            else return _grains.First(g => g.Id == exact.Id);
            exact = _types[name];
            return _grains.First(g => g.Id == exact.Id);
        }

        var set = ConcreteSet(name, line);
        if (set.Count == 0) throw new ScriptException(line, $"« {name} » ne désigne aucun agent concret");
        if (set.Count > 1)
            throw new ScriptException(line,
                $"« {name} » désigne {set.Count} agents concrets ({string.Join(", ", set.Select(c => c.Name))}) : " +
                "précisez le nom");
        var info = set[0];
        var grain = _grains.FirstOrDefault(g => g.Id == info.Id);
        return grain ?? throw new ScriptException(line, $"agent « {name} » introuvable");
    }

    private readonly List<Grain> _grains = new();

    // -----------------------------------------------------------------------

    private static string OperatorName(string op) => op switch
    {
        "==" or "=" => "Equals",
        "!=" => "NotEquals",
        "<" => "LessThan",
        "<=" => "LessThanOrEquals",
        ">" => "GreaterThan",
        ">=" => "GreaterThanOrEquals",
        _ => throw new ScriptException(0, $"opérateur inconnu « {op} »"),
    };

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static double Parse(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    private static double Parse(string text, int line)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            throw new ScriptException(line, $"nombre attendu, trouvé « {text} »");
        return value;
    }

    private static string CanonicalColor(string color)
    {
        if (color.Length == 0) return "Grey";
        return char.ToUpperInvariant(color[0]) + color[1..];
    }
}
