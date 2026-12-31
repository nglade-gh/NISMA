namespace NISMA_Lang;

/// <summary>Erreur de compilation, toujours rattachée à une ligne du script.</summary>
public sealed class ScriptException : Exception
{
    public int Line { get; }

    /// <summary>Message seul, sans le préfixe de ligne : c'est ce qu'affiche un IDE.</summary>
    public string Reason { get; }

    public ScriptException(int line, string message) : base($"ligne {line}: {message}")
    {
        Line = line;
        Reason = message;
    }
}

// ---------------------------------------------------------------------------
// Déclarations
// ---------------------------------------------------------------------------

public abstract record Declaration(int Line);

public sealed record ModelInfo(int Line, string Name, string? Description) : Declaration(Line);

public sealed record GridDecl(int Line, int Width, int Height) : Declaration(Line);

public sealed record UpdateDecl(int Line, bool Sequential) : Declaration(Line);

public sealed record SeedDecl(int Line, int Seed) : Declaration(Line);

/// <summary>Grain concret déclaré sans parent, avec ses tags et propriétés propres.</summary>
public sealed record AgentDecl(
    int Line,
    string Name,
    string? Color,
    IReadOnlyDictionary<string, string> Attributes,
    IReadOnlyList<string> Tags,
    IReadOnlyDictionary<string, string> Properties,
    IReadOnlyList<string> Without)
    : Declaration(Line);

/// <summary>Type abstrait : jamais écrit dans le fichier produit.</summary>
public sealed record AbstractDecl(int Line, string Name, string? Parent) : Declaration(Line);

/// <summary>
/// Grain concret sous-type d'un type abstrait : tags et propriétés propres, et noms dont il est
/// **déshérité** (`without`) — un tag, une propriété ou un comportement du parent.
/// </summary>
public sealed record ConcreteDecl(
    int Line,
    string Name,
    string Parent,
    IReadOnlyList<string> Tags,
    IReadOnlyDictionary<string, string> Properties,
    IReadOnlyList<string> Without,
    string? Color)
    : Declaration(Line);

public sealed record TagDecl(int Line, string Name) : Declaration(Line);

/// <summary>Caractéristique d'un grain : un nom, un type et sa valeur par défaut.</summary>
public sealed record PropertyDecl(int Line, string Name, string Type, string Value) : Declaration(Line);

/// <summary>Variable globale typée : <c>variable NOM TYPE VALEUR</c>.</summary>
public sealed record VariableDecl(int Line, string Name, string Type, string Value) : Declaration(Line);

public sealed record FieldDecl(int Line, string Name, string? Color, double Diffusion, int HalfLife, int Directions, int Opacity,
    IReadOnlyList<string>? Labels = null)
    : Declaration(Line);

/// <summary>Production, influence ou perméabilité d'un champ par un grain.</summary>
public sealed record ProductionDecl(int Line, string Agent, string Verb, string Field, double Value)
    : Declaration(Line);

// ---------------------------------------------------------------------------
// Conditions
// ---------------------------------------------------------------------------

public abstract record Cond;

public sealed record AndCond(IReadOnlyList<Cond> Items) : Cond;

public sealed record OrCond(IReadOnlyList<Cond> Items) : Cond;

public sealed record NotCond(Cond Inner) : Cond;

/// <summary>Comptage de voisins : <c>finds 3 Cell</c>, <c>finds Cell &lt; 2</c>, <c>finds any</c>.</summary>
public sealed record CountCond(bool Any, string? Type, string Op, int Value) : Cond;

/// <summary><c>finds nothing</c> : aucun voisin occupé.</summary>
public sealed record NothingCond : Cond;

/// <summary><c>finds only Cell, Virus</c> : aucun type de voisin hors de la liste.</summary>
public sealed record OnlyCond(IReadOnlyList<string> Types) : Cond;

/// <summary>Rythme régulier : <c>every 3 steps</c> → <c>step % 3 == 0</c>.</summary>
public sealed record PeriodCond(int Period) : Cond;

/// <summary>Grandeur comparée : champ, âge, pas, coordonnée. <paramref name="Near"/> = chez un voisin.</summary>
public sealed record MeasureCond(string Name, string Op, double Value, bool Near) : Cond;

/// <summary>
/// Comparaison de deux champs : <c>C at (1, 0) &gt; C</c> ou <c>C &gt;= D</c>. Le champ de
/// gauche peut porter un décalage (-1 à 1) ; le champ de droite est lu sur la case courante.
/// </summary>
public sealed record FieldCompareCond(string Name, string Op, int? Dx, int? Dy, string OtherName, int? OtherDx = null, int? OtherDy = null) : Cond;

/// <summary>
/// Propriété d'agent comparée : <c>masse &gt;= 30</c>, <c>etat is "a"</c>,
/// <c>valeur at (0, 1) is true</c>. <paramref name="Dx"/> et <paramref name="Dy"/> sont nuls
/// pour la propriété de l'agent de la case courante, sinon le décalage lu par
/// <c>get("nom", dx, dy)</c> (-1 à 1). <paramref name="Value"/> est le littéral déjà rendu
/// pour la formule : nombre, <c>true</c>/<c>false</c> ou texte entre guillemets.
/// </summary>
public sealed record PropertyCond(string Name, string Op, string Value, int? Dx, int? Dy) : Cond;

/// <summary>
/// Lecture d'une variable globale : <c>get(P, nom)</c> seul (booléen) ou comparé à une
/// valeur. <paramref name="Op"/> vaut null pour la lecture booléenne seule.
/// </summary>
public sealed record GlobalCond(string Name, string? Op, string? Value) : Cond;

public enum LabelState
{
    Active,
    Inactive,
    Partial,
}

/// <summary>État d'un label @nom : <c>@simu is active|inactive|partially active</c>.</summary>
public sealed record LabelStateCond(string Label, LabelState State) : Cond;

/// <summary>
/// Lecture d'une propriété de mesure : <c>measure("Agregation", "densite") &gt; get(P, seuil)</c>.
/// <paramref name="Right"/> porte le membre de droite déjà rendu (nombre ou variable globale).
/// </summary>
public sealed record MeasureRefCond(string Measure, string Property, string Op, string Right) : Cond;

// ---------------------------------------------------------------------------
// Règles et modificateurs
// ---------------------------------------------------------------------------

public enum RuleKind
{
    Spawn,
    Die,
    Transform,
}

public sealed record Rule(
    int Line,
    string? Label,
    string? Group,
    string? Subject,
    bool Neighbour,
    string? Product,
    RuleKind Kind,
    Cond? Condition,
    double Probability,
    IReadOnlyList<string> Actions,
    IReadOnlyList<string>? Labels = null);

/// <summary>Une case d'un comportement simultané. -1 désigne une case vide.</summary>
public readonly record struct AgentRef(int? Id, string? Name);

public sealed record ReactionSite(int Line, AgentRef Reactant, AgentRef Product,
    int? Source, IReadOnlyList<string>? Directions);

/// <summary>Condition « count » d'un bloc behaviour (clé agentCountPredicates).</summary>
public sealed record ReactionCount(int Line, AgentRef Agent, string Op, int Value);

/// <summary>Ligne « transfers » d'un produit (clé transfers, remplace sourceReactive).</summary>
public sealed record ReactionTransfer(int Line, string Property, string Operation,
    int SourceReactive, int? TargetProduct);

public sealed record ReactionBlock(int Line, int? Id, string Name, double Probability,
    bool Enabled, string? Description, string? Formula, IReadOnlyList<string> Actions,
    IReadOnlyList<ReactionCount> Counts, IReadOnlyList<ReactionTransfer> Transfers,
    ReactionSite Main, IReadOnlyList<ReactionSite> Neighbours, IReadOnlyList<string>? Labels);

public sealed record ModifierDecl(int Line, string Trigger, int Period, Cond? Condition,
    IReadOnlyList<string> Actions, IReadOnlyList<string>? Labels = null);

// ---------------------------------------------------------------------------
// Mesures, géométries, exports
// ---------------------------------------------------------------------------

/// <summary>
/// Une forme de masque (capteur ou géométrie) : point, line, rect, circle ou stencil.
/// <paramref name="Args"/> contient les coordonnées dans l'ordre de la forme ; <paramref name="Text"/>
/// porte le motif d'un stencil ; <paramref name="Mode"/> vaut "sub" ou null (add par défaut) ;
/// <paramref name="Fill"/> vaut false pour un contour (rect/circle).
/// </summary>
public sealed record ShapeSpec(
    int Line,
    string Kind,
    IReadOnlyList<int> Args,
    string? Text,
    string? Mode,
    bool Fill);

public sealed record MeasurePropertySpec(
    int Line,
    string Name,
    string Operation,
    string? Grain,
    string? Property);

/// <summary>Une mesure (capteur) : bloc ## nom dans # measures.</summary>
public sealed record MeasureDecl(
    int Line,
    string Name,
    IReadOnlyList<ShapeSpec> Shapes,
    IReadOnlyList<MeasurePropertySpec> Properties,
    int Cadence,
    bool Enabled,
    string? Description,
    int? Id,
    IReadOnlyList<string>? Labels = null)
    : Declaration(Line);

/// <summary>Une cible de géométrie : agent (grain ou tous, ouvert/bloqué) ou champ (mode).</summary>
public sealed record GeometryTargetSpec(
    int Line,
    bool IsAgent,
    string? Grain,
    bool Open,
    string? Field,
    string? Mode,
    double? Value,
    string? Predicate);

/// <summary>Une géométrie : bloc ## nom dans # geometries.</summary>
public sealed record GeometryDecl(
    int Line,
    string Name,
    IReadOnlyList<ShapeSpec> Shapes,
    IReadOnlyList<GeometryTargetSpec> Targets,
    bool Enabled,
    string? Description,
    int? Id,
    IReadOnlyList<string>? Labels = null)
    : Declaration(Line);

/// <summary>Une colonne d'export ; les noms de mesure, grain et champ sont résolus à la compilation.</summary>
public sealed record ExportColumnSpec(
    int Line,
    string Name,
    string Type,
    string Source,
    string? Formula,
    string? Measure,
    string? MeasureProperty,
    string? Grain,
    string? Property,
    string? Aggregate,
    string? Field);

/// <summary>Un export : bloc ## nom dans # exports.</summary>
public sealed record ExportDecl(
    int Line,
    string Name,
    string FileName,
    string Separator,
    string DecimalSeparator,
    string? Predicate,
    IReadOnlyList<ExportColumnSpec> Columns,
    bool Enabled,
    string? Description,
    int? Id,
    IReadOnlyList<string>? Labels = null)
    : Declaration(Line);

// ---------------------------------------------------------------------------
// Systèmes d'équations
// ---------------------------------------------------------------------------

/// <summary>Une équation <c>d(état)/dt = taux</c> ; le taux est conservé tel quel.</summary>
public sealed record EquationSpec(int Line, string State, string Rate);

/// <summary>Une condition initiale <c>initial Champ = expression</c>, expression conservée telle quelle.</summary>
public sealed record InitialConditionSpec(int Line, string Field, string Expression);

/// <summary>
/// Cible d'un système : grain concret (nom), variables globales (déduites des équations)
/// ou champ(s) ciblé(s) (noms, résolus en identifiants à la compilation).
/// </summary>
public sealed record EquationTargetSpec(int Line, string Kind, string? Grain, IReadOnlyList<string>? Fields);

/// <summary>Réglages d'un noyau ; les champs non précisés prennent le défaut du preset.</summary>
public sealed record KernelSpec(
    int Line,
    string Preset,
    int? Radius,
    int? InnerRadius,
    string? Core,
    int? Rank,
    IReadOnlyList<double>? Beta,
    string? Growth,
    double? Mu,
    double? Sigma,
    double? Birth1,
    double? Birth2,
    double? Survival1,
    double? Survival2,
    double? AlphaN,
    double? AlphaM);

/// <summary>Un système d'équations déclaré dans <c># systems</c>.</summary>
public sealed record EquationSystemDecl(
    int Line,
    string Name,
    string? Description,
    int? Id,
    bool Enabled,
    string Kind,
    string Method,
    double Dt,
    int Substeps,
    EquationTargetSpec Target,
    IReadOnlyList<EquationSpec> Equations,
    KernelSpec? Kernel,
    IReadOnlyList<InitialConditionSpec> Initial,
    IReadOnlyList<string>? Labels = null)
    : Declaration(Line);

public abstract record StartItem(int Line);

public sealed record StartRandom(int Line, int Count, string Agent) : StartItem(Line);

public sealed record StartAt(int Line, string Agent, int X, int Y) : StartItem(Line);

/// <summary>« Agent in rect (x1,y1)-(x2,y2) » : remplit toutes les cases du rectangle, coins inclus.</summary>
public sealed record StartRect(int Line, string Agent, int X1, int Y1, int X2, int Y2) : StartItem(Line);

/// <summary>Déclaration d'un label @nom : parent = label englobant, ou null.</summary>
public sealed record LabelInfo(int Line, string Name, string? Parent);

/// <summary>Un script analysé, prêt à être compilé.</summary>
public sealed class Script
{
    public List<Declaration> Declarations { get; } = new();
    public List<Rule> Rules { get; } = new();
    public List<ReactionBlock> ReactionBlocks { get; } = new();
    public List<ModifierDecl> Modifiers { get; } = new();
    public List<StartItem> Start { get; } = new();
    public List<LabelInfo> Labels { get; } = new();
}
