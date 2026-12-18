using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NISMA_Core;

// ---------------------------------------------------------------------------
// Éléments de modèle ajoutés à NetBioDyn Forever : exécution par blocs,
// mesures, géométries et exports. Les classes ci-dessous reproduisent le
// schéma JSON de NF (clés, valeurs par défaut omises, discriminants "type")
// pour qu'un fichier lu par NISMA_Core soit réécrit sans perte.
// ---------------------------------------------------------------------------

/// <summary>
/// One execution block: behaviours grouped under a name, a probability and
/// optional predicates. Centyllion keeps the top-level behaviour list as the
/// reference too; each block mirrors the behaviours it owns.
/// </summary>
public class ExecutionBlock
{
    [JsonPropertyName("name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Name { get; set; }

    [JsonPropertyName("description")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Description { get; set; }

    /// <summary>Default true; only false is written.</summary>
    [JsonPropertyName("enabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool? Enabled { get; set; }

    /// <summary>Probability (0..1) that the block runs on a step; default 1.</summary>
    [JsonPropertyName("probability")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? Probability { get; set; }

    [JsonPropertyName("formula")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Formula { get; set; }

    [JsonPropertyName("agePredicates")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<Predicate>? AgePredicates { get; set; }

    [JsonPropertyName("agentCountPredicates")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<AgentCountPredicate>? AgentCountPredicates { get; set; }

    [JsonPropertyName("fieldPredicates")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<FieldPredicate>? FieldPredicates { get; set; }

    [JsonPropertyName("behaviours")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<Behaviour>? Behaviours { get; set; }
}

/// <summary>
/// One shape of a sensor mask or geometry. Shapes are an ordered union:
/// "add" paints their cells, "sub" clears them.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(MeasureShapePoint), "point")]
[JsonDerivedType(typeof(MeasureShapeLine), "line")]
[JsonDerivedType(typeof(MeasureShapeRect), "rect")]
[JsonDerivedType(typeof(MeasureShapeCircle), "circle")]
[JsonDerivedType(typeof(MeasureShapeStencil), "stencil")]
public abstract class MeasureShape
{
    /// <summary>"add" (default, omitted) or "sub".</summary>
    [JsonPropertyName("mode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Mode { get; set; }
}

public sealed class MeasureShapePoint : MeasureShape
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }
}

public sealed class MeasureShapeLine : MeasureShape
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    /// <summary>Signed displacement to the other end.</summary>
    [JsonPropertyName("w")]
    public int W { get; set; }

    [JsonPropertyName("h")]
    public int H { get; set; }
}

public sealed class MeasureShapeRect : MeasureShape
{
    [JsonPropertyName("x1")]
    public int X1 { get; set; }

    [JsonPropertyName("y1")]
    public int Y1 { get; set; }

    [JsonPropertyName("x2")]
    public int X2 { get; set; }

    [JsonPropertyName("y2")]
    public int Y2 { get; set; }

    /// <summary>Default true (filled); only false is written.</summary>
    [JsonPropertyName("fill")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool? Fill { get; set; }
}

public sealed class MeasureShapeCircle : MeasureShape
{
    [JsonPropertyName("cx")]
    public int Cx { get; set; }

    [JsonPropertyName("cy")]
    public int Cy { get; set; }

    [JsonPropertyName("radius")]
    public int Radius { get; set; }

    /// <summary>Default true (filled); only false is written.</summary>
    [JsonPropertyName("fill")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool? Fill { get; set; }
}

public sealed class MeasureShapeStencil : MeasureShape
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// One measured property of a sensor: operation "count", "sum", "mean",
/// "min", "max", "density" or "area"; count/density use <see cref="Grain"/>,
/// the numeric operations use <see cref="Property"/>.
/// </summary>
public class MeasureProperty
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Default "count"; omitted when it is the default.</summary>
    [JsonPropertyName("operation")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Operation { get; set; }

    [JsonPropertyName("grain")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Grain { get; set; }

    [JsonPropertyName("property")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Property { get; set; }
}

/// <summary>A sensor (measure): ordered mask shapes and measured properties.</summary>
public class Measure
{
    [JsonPropertyName("id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("shapes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<MeasureShape>? Shapes { get; set; }

    [JsonPropertyName("properties")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<MeasureProperty>? Properties { get; set; }

    /// <summary>Sampling period in steps; default 1.</summary>
    [JsonPropertyName("cadence")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Cadence { get; set; }

    [JsonPropertyName("enabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool? Enabled { get; set; }

    [JsonPropertyName("description")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Description { get; set; }
}

/// <summary>
/// What a geometry does with an agent type (or all) or with a field (or all)
/// on its border cells. Targets are ordered; the last matching one wins.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(BoundaryTargetAgent), "agent")]
[JsonDerivedType(typeof(BoundaryTargetField), "field")]
public abstract class BoundaryTarget
{
}

public sealed class BoundaryTargetAgent : BoundaryTarget
{
    /// <summary>Grain id, or null for every agent type.</summary>
    [JsonPropertyName("grain")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Grain { get; set; }

    /// <summary>True = the agent may cross; default false (blocked).</summary>
    [JsonPropertyName("open")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool? Open { get; set; }

    /// <summary>Optional predicate formula (empty = always applies).</summary>
    [JsonPropertyName("predicate")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Predicate { get; set; }
}

public sealed class BoundaryTargetField : BoundaryTarget
{
    /// <summary>Field id, or null for every field.</summary>
    [JsonPropertyName("field")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? FieldId { get; set; }

    /// <summary>"n" (Neumann, default), "t" (transparent) or "d" (Dirichlet).</summary>
    [JsonPropertyName("mode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Mode { get; set; }

    [JsonPropertyName("value")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? Value { get; set; }

    [JsonPropertyName("predicate")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Predicate { get; set; }
}

/// <summary>Old geometry form (list of boundaries), read for migration only.</summary>
public class LegacyBoundary
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("shapes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<MeasureShape>? Shapes { get; set; }

    [JsonPropertyName("targets")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<BoundaryTarget>? Targets { get; set; }
}

/// <summary>A geometry: a mask of border cells and one target table for all of them.</summary>
public class Geometry
{
    [JsonPropertyName("id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Description { get; set; }

    [JsonPropertyName("enabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool? Enabled { get; set; }

    [JsonPropertyName("shapes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<MeasureShape>? Shapes { get; set; }

    [JsonPropertyName("targets")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<BoundaryTarget>? Targets { get; set; }

    /// <summary>Legacy form, written only when non-empty.</summary>
    [JsonPropertyName("boundaries")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<LegacyBoundary>? Boundaries { get; set; }
}

/// <summary>One column of a custom data export.</summary>
public class ExportColumn
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>"number" (default), "boolean" or "string".</summary>
    [JsonPropertyName("type")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Type { get; set; }

    /// <summary>"formula" (default), "step", "agent_count", "total_agents",
    /// "agent_position_x", "agent_position_y", "agent_property", "measure" or "field".</summary>
    [JsonPropertyName("source")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Source { get; set; }

    [JsonPropertyName("formula")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Formula { get; set; }

    [JsonPropertyName("measure")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Measure { get; set; }

    [JsonPropertyName("measureProperty")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? MeasureProperty { get; set; }

    [JsonPropertyName("grain")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Grain { get; set; }

    [JsonPropertyName("property")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Property { get; set; }

    /// <summary>sum, mean, min or max (MeasureOperation).</summary>
    [JsonPropertyName("aggregate")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Aggregate { get; set; }

    [JsonPropertyName("field")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Field { get; set; }
}

/// <summary>A custom data export (CSV columns computed at the end of each step).</summary>
public class Export
{
    [JsonPropertyName("id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Description { get; set; }

    [JsonPropertyName("enabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool? Enabled { get; set; }

    /// <summary>"tab" (default), "comma", "semicolon", "pipe" or "slash".</summary>
    [JsonPropertyName("separator")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Separator { get; set; }

    /// <summary>"dot" (default) or "comma".</summary>
    [JsonPropertyName("decimalSeparator")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? DecimalSeparator { get; set; }

    [JsonPropertyName("predicate")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Predicate { get; set; }

    [JsonPropertyName("columns")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<ExportColumn>? Columns { get; set; }
}

/// <summary>Link from a generated behaviour to its agent proxy (movement or half-life).</summary>
public class GrainProxyBehaviour
{
    [JsonPropertyName("grainId")]
    public int GrainId { get; set; }

    /// <summary>"movement" or "half_life".</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;
}

/// <summary>
/// One "Propriétés" line of a product: which property, which operation, which
/// reactive source (1 = main, 2..N+1 = reaction lines) and optional target
/// product. Replaces the old sourceReactive inheritance field.
/// </summary>
public class PropertyTransfer
{
    /// <summary>Property name; default "age".</summary>
    [JsonPropertyName("property")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Property { get; set; }

    /// <summary>"copy" (default), "transfer", "add" or "sub".</summary>
    [JsonPropertyName("operation")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Operation { get; set; }

    /// <summary>Reactive source, 1-based (default 1).</summary>
    [JsonPropertyName("sourceReactive")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? SourceReactive { get; set; }

    /// <summary>Deprecated direction, read for old files only.</summary>
    [JsonPropertyName("source")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Source { get; set; }

    /// <summary>Target product in product(n) numbering; -1 = the product of the line (default).</summary>
    [JsonPropertyName("targetProduct")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? TargetProduct { get; set; }
}

/// <summary>
/// Per-wall state of a field. States use the enum names of NF:
/// TORIC, NEUMANN, DIRICHLET. Values are written only for Dirichlet walls.
/// </summary>
public class FieldWalls
{
    [JsonPropertyName("left")]
    public string Left { get; set; } = "TORIC";

    [JsonPropertyName("right")]
    public string Right { get; set; } = "TORIC";

    [JsonPropertyName("top")]
    public string Top { get; set; } = "TORIC";

    [JsonPropertyName("bottom")]
    public string Bottom { get; set; } = "TORIC";

    [JsonPropertyName("leftValue")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? LeftValue { get; set; }

    [JsonPropertyName("rightValue")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? RightValue { get; set; }

    [JsonPropertyName("topValue")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? TopValue { get; set; }

    [JsonPropertyName("bottomValue")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? BottomValue { get; set; }
}
