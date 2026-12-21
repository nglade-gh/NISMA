using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NISMA_Core;

// ---------------------------------------------------------------------------
// Systèmes d'équations (EquationSystem) ajoutés à NetBioDyn Forever : équations
// différentielles d'agents, de variables globales ou de champs, et noyaux de
// réaction-diffusion (Lenia, SmoothLife). Les classes ci-dessous reproduisent le
// schéma JSON de NF : clés camelCase exactes, valeurs par défaut omises et
// noyau présent uniquement pour kind="kernel".
// ---------------------------------------------------------------------------

/// <summary>Un système d'équations dans le modèle.</summary>
public class EquationSystem
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Description optionnelle, omise si vide.</summary>
    [JsonPropertyName("description")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Description { get; set; }

    /// <summary>Identifiant optionnel (0 par défaut, omis alors).</summary>
    [JsonPropertyName("id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Id { get; set; }

    /// <summary>Actif par défaut ; seule la valeur false est écrite.</summary>
    [JsonPropertyName("enabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool? Enabled { get; set; }

    /// <summary>"ode", "field" (EDP), "formula" (Champ) ou "kernel".</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "ode";

    [JsonPropertyName("target")]
    public EquationTarget Target { get; set; } = new EquationTarget();

    /// <summary>Équations (state, rate) ; vide pour un système kernel.</summary>
    [JsonPropertyName("equations")]
    public List<Equation> Equations { get; set; } = new List<Equation>();

    /// <summary>
    /// Conditions initiales par nom de champ (champ → expression), évaluées au pas 1.
    /// Optionnel et interdit pour les systèmes ODE ; omis quand vide.
    /// </summary>
    [JsonPropertyName("initial")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Dictionary<string, string>? Initial { get; set; }

    /// <summary>Méthode d'intégration : toujours "euler".</summary>
    [JsonPropertyName("method")]
    public string Method { get; set; } = "euler";

    /// <summary>Pas de temps (défaut 1.0).</summary>
    [JsonPropertyName("dt")]
    public double Dt { get; set; } = 1.0;

    /// <summary>Nombre de sous-pas par pas ; omis s'il vaut 1.</summary>
    [JsonPropertyName("substeps")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Substeps { get; set; }

    /// <summary>Réglages du noyau, présent uniquement pour kind="kernel".</summary>
    [JsonPropertyName("kernel")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public KernelSettings? Kernel { get; set; }
}

/// <summary>Cible d'un système d'équations : agent, variables ou champ(s).</summary>
public class EquationTarget
{
    /// <summary>"agent", "variables" ou "field".</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "agent";

    /// <summary>Identifiant du grain concret lorsque kind="agent".</summary>
    [JsonPropertyName("grain")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Grain { get; set; }

    /// <summary>Propriétés ciblées lorsque kind="agent".</summary>
    [JsonPropertyName("properties")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<string>? Properties { get; set; }

    /// <summary>Variables globales ciblées lorsque kind="variables".</summary>
    [JsonPropertyName("variables")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<string>? Variables { get; set; }

    /// <summary>Identifiants des champs ciblés lorsque kind="field".</summary>
    [JsonPropertyName("fields")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<int>? Fields { get; set; }
}

/// <summary>Une équation : l'état dérivé et son taux, conservé tel quel.</summary>
public class Equation
{
    [JsonPropertyName("state")]
    public string State { get; set; } = string.Empty;

    [JsonPropertyName("rate")]
    public string Rate { get; set; } = string.Empty;
}

/// <summary>
/// Réglages d'un noyau de réaction-diffusion : les clés Lenia et SmoothLife
/// cohabitent, seules celles du preset sont émises.
/// </summary>
public class KernelSettings
{
    /// <summary>"lenia" ou "smoothlife".</summary>
    [JsonPropertyName("preset")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Preset { get; set; }

    [JsonPropertyName("radius")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Radius { get; set; }

    /// <summary>Rayon intérieur (SmoothLife).</summary>
    [JsonPropertyName("innerRadius")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? InnerRadius { get; set; }

    [JsonPropertyName("core")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Core { get; set; }

    [JsonPropertyName("rank")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? Rank { get; set; }

    [JsonPropertyName("beta")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<double>? Beta { get; set; }

    [JsonPropertyName("growth")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Growth { get; set; }

    [JsonPropertyName("mu")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? Mu { get; set; }

    [JsonPropertyName("sigma")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? Sigma { get; set; }

    [JsonPropertyName("birth1")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? Birth1 { get; set; }

    [JsonPropertyName("birth2")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? Birth2 { get; set; }

    [JsonPropertyName("survival1")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? Survival1 { get; set; }

    [JsonPropertyName("survival2")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? Survival2 { get; set; }

    [JsonPropertyName("alphaN")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? AlphaN { get; set; }

    [JsonPropertyName("alphaM")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double? AlphaM { get; set; }
}
