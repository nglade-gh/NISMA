using System.Text.Json.Serialization;

namespace NISMA_Core;

/// <summary>
/// Variable globale typée du modèle : nom, type et valeur initiale.
/// Reproduit le schéma de <c>GlobalVariable</c> de NetBioDyn Forever. Les valeurs
/// par défaut (<c>type = "double"</c>, <c>value = "0"</c>) sont omises à l'écriture,
/// comme dans les fichiers produits par Centyllion.
/// </summary>
public class GlobalVariable
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Type de la variable : <c>double</c> (défaut), <c>uint</c>, <c>int</c>, <c>bool</c>,
    /// <c>positiveDouble</c>, <c>string</c>, <c>vector2</c>, <c>vector3</c>, <c>matrix2</c>
    /// ou <c>matrix3</c>. Omis quand il vaut <c>double</c>.
    /// </summary>
    [JsonPropertyName("type")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Type { get; set; }

    /// <summary>Valeur initiale, écrite sous la forme relue par Centyllion. Défaut "0".</summary>
    [JsonPropertyName("value")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Value { get; set; }
}
