using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace NISMA_Core;

/// <summary>
/// Root model for NetBioDyn serialization/deserialization.
/// </summary>
public class NbdModel
{
    [JsonPropertyName("model")]
    public Model Model { get; set; } = new Model();

    [JsonPropertyName("simulation")]
    public Simulation Simulation { get; set; } = new Simulation();

    [JsonPropertyName("thumbnail")]
    public JsonNode? Thumbnail { get; set; }

    public NbdModel()
    {
    }
}

/// <summary>
/// Contains the model definition (grains, behaviours, fields).
/// </summary>
public class Model
{
    /// <summary>Update plan values for <see cref="UpdatePlan"/>.</summary>
    public const string ParallelUpdatePlan = "Parallel";
    public const string SequentialUpdatePlan = "Sequential";

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>
    /// Update plan: "Parallel" (default) or "Sequential".
    /// Serialized only when it is "Sequential".
    /// </summary>
    [JsonPropertyName("updatePlan")]
    public string? UpdatePlan { get; set; }

    /// <summary>True when the update plan is "Sequential".</summary>
    [JsonIgnore]
    public bool IsSequential => UpdatePlan == SequentialUpdatePlan;

    [JsonPropertyName("grains")]
    public List<Grain> Grains { get; set; } = new List<Grain>();

    [JsonPropertyName("behaviours")]
    public List<Behaviour> Behaviours { get; set; } = new List<Behaviour>();

    /// <summary>Blocs d'exécution, dans l'ordre d'exécution. Optionnel : omis si vide.</summary>
    [JsonPropertyName("executionBlocks")]
    public List<ExecutionBlock> ExecutionBlocks { get; set; } = new List<ExecutionBlock>();

    [JsonPropertyName("fields")]
    public List<Field> Fields { get; set; } = new List<Field>();

    /// <summary>
    /// Simulation modifiers: a condition evaluated once per step, outside any
    /// cell, plus meta-actions executed when it holds. Optional — the key is
    /// removed when the list is empty.
    /// </summary>
    [JsonPropertyName("modifiers")]
    public List<SimulationModifier> Modifiers { get; set; } = new List<SimulationModifier>();

    /// <summary>Mesures (capteurs et propriétés de mesure). Omis si vide.</summary>
    [JsonPropertyName("measures")]
    public List<Measure> Measures { get; set; } = new List<Measure>();

    /// <summary>Géométries (frontières et conditions aux limites intérieures). Omis si vide.</summary>
    [JsonPropertyName("geometries")]
    public List<Geometry> Geometries { get; set; } = new List<Geometry>();

    /// <summary>Exports de données personnalisés. Omis si vide.</summary>
    [JsonPropertyName("exports")]
    public List<Export> Exports { get; set; } = new List<Export>();

    /// <summary>Variables globales typées. Omis si vide.</summary>
    [JsonPropertyName("variables")]
    public List<GlobalVariable> Variables { get; set; } = new List<GlobalVariable>();

    /// <summary>Systèmes d'équations différentielles et noyaux. Omis si vide.</summary>
    [JsonPropertyName("equationSystems")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<EquationSystem> EquationSystems { get; set; } = new List<EquationSystem>();

    public Model()
    {
    }
}

/// <summary>
/// JSON utilities for NetBioDyn serialization with post-cleanup.
/// </summary>
public static class JsonUtils
{
    private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// Serialize a model to a NetBioDyn-compatible JSON string, with cleanup of empty/optional fields.
    /// </summary>
    public static string SaveNbd(NbdModel model, string referencePath = "")
    {
        var json = JsonSerializer.SerializeToNode(model, SerializerOptions);
        if (json is not JsonObject root) return json!.ToJsonString();

        // Remove thumbnail if present
        root.Remove("thumbnail");

        // model.name and model.description are kept when they carry something and
        // removed when empty, exactly as Centyllion writes them: dropping them
        // unconditionally lost the title and the description of any model produced
        // by the web interface as soon as it went through NISMA.
        if (root["model"] is JsonObject modelObj)
        {
            foreach (var key in new[] { "name", "description" })
            {
                if (modelObj[key] is not JsonValue value
                    || !value.TryGetValue<string>(out var text)
                    || string.IsNullOrWhiteSpace(text))
                {
                    modelObj.Remove(key);
                }
            }

            // empty collections are omitted by Centyllion
            CleanEmptyArray(modelObj, "grains");
            CleanEmptyArray(modelObj, "behaviours");
            CleanEmptyArray(modelObj, "executionBlocks");
            CleanEmptyArray(modelObj, "fields");
            CleanEmptyArray(modelObj, "modifiers");
            CleanEmptyArray(modelObj, "measures");
            CleanEmptyArray(modelObj, "geometries");
            CleanEmptyArray(modelObj, "exports");
            CleanEmptyArray(modelObj, "variables");
            CleanEmptyArray(modelObj, "equationSystems");

            // updatePlan is kept only when it is "Sequential" (the default is "Parallel")
            var planNode = modelObj["updatePlan"];
            var keepPlan = planNode is JsonValue pv && pv.TryGetValue<string>(out var plan) && plan == Model.SequentialUpdatePlan;
            if (!keepPlan) modelObj.Remove("updatePlan");
        }

        // Clean variables: name is required; type double and value "0" are defaults
        if (root["model"]?["variables"] is JsonArray variables)
        {
            foreach (var v in variables.OfType<JsonObject>())
            {
                CleanOptionalString(v, "name");
                CleanDefaultString(v, "type", "double");
                CleanDefaultString(v, "value", "0");
            }
        }

        // Clean grains
        if (root["model"]?["grains"] is JsonArray grains)
        {
            foreach (var g in grains.OfType<JsonObject>())
            {
                CleanOptionalString(g, "description");
                CleanOptionalString(g, "color");
                CleanOptionalString(g, "name");
                CleanEmptyArray(g, "allowedDirection");
                CleanEmptyObject(g, "fieldPermeable");
                CleanEmptyObject(g, "fieldProductions");
                CleanEmptyObject(g, "fieldInfluences");
                CleanDefaultBool(g, "invisible", false);
                CleanDefaultInt(g, "initialAge", 0);

                // grain properties: type "double" and empty names/defaults are omitted
                if (g["properties"] is JsonArray properties)
                {
                    foreach (var property in properties.OfType<JsonObject>())
                    {
                        CleanOptionalString(property, "name");
                        CleanOptionalString(property, "default");
                        CleanDefaultString(property, "type", "double");
                    }
                }

                // boundaryConditions: keep only when the grain is not toric everywhere
                CleanBoundaryConditions(g);
            }
        }

        // Clean simulation modifiers: the empty strings go away, and so do the
        // values that Centyllion does not write (probability 1, enabled true, id 0)
        if (root["model"]?["modifiers"] is JsonArray modifiers)
        {
            foreach (var m in modifiers.OfType<JsonObject>())
            {
                CleanOptionalString(m, "description");
                CleanOptionalString(m, "formula");
                CleanOptionalString(m, "actions");
                CleanDefaultBool(m, "enabled", true);
                CleanDefaultInt(m, "id", 0);
                if (m["probability"] is JsonValue pv && pv.TryGetValue<double>(out var probability) && probability == 1.0)
                {
                    m.Remove("probability");
                }
            }
        }

        // Clean behaviours
        if (root["model"]?["behaviours"] is JsonArray behaviours)
        {
            foreach (var b in behaviours.OfType<JsonObject>()) CleanBehaviour(b);
        }

        // Clean execution blocks (nested behaviours follow the same rules)
        if (root["model"]?["executionBlocks"] is JsonArray blocks)
        {
            foreach (var block in blocks.OfType<JsonObject>())
            {
                CleanOptionalString(block, "name");
                CleanOptionalString(block, "description");
                CleanOptionalString(block, "formula");
                CleanDefaultBool(block, "enabled", true);
                CleanDefaultDouble(block, "probability", 1.0);
                CleanEmptyArray(block, "agePredicates");
                CleanEmptyArray(block, "agentCountPredicates");
                CleanEmptyArray(block, "fieldPredicates");
                CleanEmptyArray(block, "behaviours");
                if (block["behaviours"] is JsonArray nested)
                {
                    foreach (var b in nested.OfType<JsonObject>()) CleanBehaviour(b);
                }
            }
        }

        // Clean measures
        if (root["model"]?["measures"] is JsonArray measures)
        {
            foreach (var measure in measures.OfType<JsonObject>())
            {
                CleanDefaultInt(measure, "id", 0);
                CleanOptionalString(measure, "name");
                CleanOptionalString(measure, "description");
                CleanDefaultBool(measure, "enabled", true);
                CleanDefaultInt(measure, "cadence", 1);
                CleanEmptyArray(measure, "shapes");
                CleanEmptyArray(measure, "properties");
                CleanShapes(measure);
                if (measure["properties"] is JsonArray measureProperties)
                {
                    foreach (var p in measureProperties.OfType<JsonObject>())
                    {
                        CleanOptionalString(p, "name");
                        CleanDefaultString(p, "operation", "count");
                        CleanOptionalString(p, "property");
                    }
                }
            }
        }

        // Clean geometries
        if (root["model"]?["geometries"] is JsonArray geometries)
        {
            foreach (var geometry in geometries.OfType<JsonObject>())
            {
                CleanDefaultInt(geometry, "id", 0);
                CleanOptionalString(geometry, "name");
                CleanOptionalString(geometry, "description");
                CleanDefaultBool(geometry, "enabled", true);
                CleanEmptyArray(geometry, "shapes");
                CleanEmptyArray(geometry, "targets");
                CleanEmptyArray(geometry, "boundaries");
                CleanShapes(geometry);
                CleanTargets(geometry);
                if (geometry["boundaries"] is JsonArray legacyBoundaries)
                {
                    foreach (var boundary in legacyBoundaries.OfType<JsonObject>())
                    {
                        CleanOptionalString(boundary, "name");
                        CleanEmptyArray(boundary, "shapes");
                        CleanEmptyArray(boundary, "targets");
                        CleanShapes(boundary);
                        CleanTargets(boundary);
                    }
                }
            }
        }

        // Clean exports
        if (root["model"]?["exports"] is JsonArray exports)
        {
            foreach (var export in exports.OfType<JsonObject>())
            {
                CleanDefaultInt(export, "id", 0);
                CleanOptionalString(export, "name");
                CleanOptionalString(export, "fileName");
                CleanOptionalString(export, "description");
                CleanDefaultBool(export, "enabled", true);
                CleanDefaultString(export, "separator", "tab");
                CleanDefaultString(export, "decimalSeparator", "dot");
                CleanOptionalString(export, "predicate");
                CleanEmptyArray(export, "columns");
                if (export["columns"] is JsonArray columns)
                {
                    foreach (var column in columns.OfType<JsonObject>())
                    {
                        CleanOptionalString(column, "name");
                        CleanDefaultString(column, "type", "number");
                        CleanDefaultString(column, "source", "formula");
                        CleanOptionalString(column, "formula");
                        CleanOptionalString(column, "measureProperty");
                        CleanOptionalString(column, "property");
                    }
                }
            }
        }

        // Clean equation systems: description vide, id 0, enabled true et substeps 1
        // sont les valeurs par défaut côté NF et disparaissent.
        if (root["model"]?["equationSystems"] is JsonArray systems)
        {
            foreach (var system in systems.OfType<JsonObject>())
            {
                CleanOptionalString(system, "description");
                CleanDefaultInt(system, "id", 0);
                CleanDefaultBool(system, "enabled", true);
                CleanDefaultInt(system, "substeps", 1);
                CleanEmptyObject(system, "initial");
            }
        }

        // Clean fields
        if (root["model"]?["fields"] is JsonArray fields)
        {
            foreach (var f in fields.OfType<JsonObject>())
            {
                CleanDefaultInt(f, "id", -1);
                CleanDefaultBool(f, "invisible", false);
                CleanDefaultBool(f, "toric", true);
                CleanDefaultInt(f, "opacity", 100);
                CleanEmptyArray(f, "allowedDirection");
                CleanNull(f, "speed");
                CleanNull(f, "halfLife");
                CleanOptionalString(f, "formula");
                CleanOptionalString(f, "description");
                CleanOptionalString(f, "color");
                CleanOptionalString(f, "name");
                if (f["walls"] is JsonObject walls)
                {
                    CleanDefaultDouble(walls, "leftValue", 0.0);
                    CleanDefaultDouble(walls, "rightValue", 0.0);
                    CleanDefaultDouble(walls, "topValue", 0.0);
                    CleanDefaultDouble(walls, "bottomValue", 0.0);
                }
            }
        }

        // Clean simulation
        if (root["simulation"] is JsonObject sim)
        {
            // simulation.name and simulation.description are kept even if empty (reference contains "")
            CleanNull(sim, "name");
            CleanNull(sim, "description");
            CleanDefaultObject(sim, "settings");
            CleanEmptyArray(sim, "assets");

            if (sim["settings"] is JsonObject settings)
            {
                CleanDefaultBool(settings, "showGrid", true);
                CleanDefaultInt(settings, "size", 0);
                CleanOptionalString(settings, "gridTextureUrl");
                CleanOptionalString(settings, "backgroundColor");
                CleanDefaultDouble(settings, "saturationMin", 0.3);
            }

            if (sim["assets"] is JsonArray assets)
            {
                foreach (var a in assets.OfType<JsonObject>())
                {
                    // Centyllion does not write an asset name: do not add one
                    CleanOptionalString(a, "name");
                    CleanOptionalString(a, "url");
                }
            }

            if (sim["width"] is JsonValue wv && wv.TryGetValue<int>(out var wv2) && wv2 == 0) sim.Remove("width");
            if (sim["height"] is JsonValue hv && hv.TryGetValue<int>(out var hv2) && hv2 == 0) sim.Remove("height");
            if (sim["depth"] is JsonValue dv && dv.TryGetValue<int>(out var dv2) && dv2 == 0) sim.Remove("depth");
            if (sim["seed"] is JsonValue sdv && sdv.TryGetValue<long>(out var sdv2) && sdv2 == 42) sim.Remove("seed");
        }

        return root.ToJsonString(SerializerOptions.WriteIndented ? new JsonSerializerOptions { WriteIndented = true } : null);
    }

    private static void CleanOptionalString(JsonObject obj, string property)
    {
        // SerializeToNode stores null properties as explicit null entries, which the
        // indexer returns as C# null (not a JsonValue), so ContainsKey + null check
        if (!obj.ContainsKey(property)) return;
        var node = obj[property];
        if (node is null || (node is JsonValue v && (v.GetValueKind() == JsonValueKind.Null || v.GetValueKind() == JsonValueKind.String && v.GetValue<string>() == string.Empty)))
        {
            obj.Remove(property);
        }
    }

    private static void CleanNull(JsonObject obj, string property)
    {
        if (obj[property] is JsonValue v && v.GetValueKind() == JsonValueKind.Null)
        {
            obj.Remove(property);
        }
    }

    private static void CleanNullSafe(JsonObject obj, string property)
    {
        var node = obj[property];
        if (node is null) return;
        if (node.GetValueKind() == JsonValueKind.Null)
        {
            obj.Remove(property);
        }
    }

    private static void CleanEmptyArray(JsonObject obj, string property)
    {
        if (obj[property] is JsonArray arr && arr.Count == 0)
        {
            obj.Remove(property);
        }
    }

    private static void CleanEmptyObject(JsonObject obj, string property)
    {
        if (obj[property] is JsonObject jobj && jobj.Count == 0)
        {
            obj.Remove(property);
        }
    }

    private static void CleanDefaultObject(JsonObject obj, string property)
    {
        if (obj[property] is JsonObject jobj && jobj.Count == 0)
        {
            obj.Remove(property);
        }
    }

    private static void CleanDefaultInt(JsonObject obj, string property, int defaultValue)
    {
        if (obj[property] is JsonValue v && v.TryGetValue<int>(out var val) && val == defaultValue)
        {
            obj.Remove(property);
        }
    }

    private static void CleanDefaultBool(JsonObject obj, string property, bool defaultValue)
    {
        if (obj[property] is JsonValue v && v.TryGetValue<bool>(out var val) && val == defaultValue)
        {
            obj.Remove(property);
        }
    }

    private static void CleanDefaultString(JsonObject obj, string property, string defaultValue)
    {
        if (obj[property] is JsonValue v && v.TryGetValue<string>(out var val) && val == defaultValue)
        {
            obj.Remove(property);
        }
    }

    private static void CleanDefaultDouble(JsonObject obj, string property, double defaultValue)
    {
        if (obj[property] is JsonValue v && v.TryGetValue<double>(out var val) && val == defaultValue)
        {
            obj.Remove(property);
        }
    }

    private static void CleanBoundaryConditions(JsonObject owner)
    {
        if (owner["boundaryConditions"] is JsonObject bcObj)
        {
            bool allToric = true;
            foreach (var wall in new[] { "left", "right", "top", "bottom" })
            {
                if (bcObj[wall] is not JsonValue wv || !wv.TryGetValue<bool>(out var open) || !open)
                {
                    allToric = false;
                    break;
                }
            }
            if (allToric) owner.Remove("boundaryConditions");
        }
    }

    private static void CleanBehaviour(JsonObject b)
    {
        CleanOptionalString(b, "description");
        CleanOptionalString(b, "name");
        CleanOptionalString(b, "formula");
        CleanOptionalString(b, "actions");
        CleanNullSafe(b, "probability");
        CleanNullSafe(b, "agePredicate");
        CleanEmptyArray(b, "agePredicates");
        CleanEmptyArray(b, "fieldPredicates");
        CleanEmptyObject(b, "fieldInfluences");
        CleanEmptyArray(b, "reaction");
        CleanEmptyArray(b, "agentCountPredicates");
        CleanEmptyArray(b, "transfers");
        CleanBoundaryConditions(b);

        if (b["grainProxy"] is JsonObject proxy)
        {
            CleanOptionalString(proxy, "kind");
        }

        if (b["transfers"] is JsonArray transfers)
        {
            foreach (var t in transfers.OfType<JsonObject>()) CleanTransfer(t);
        }

        // Clean reaction items
        if (b["reaction"] is JsonArray reactions)
        {
            foreach (var r in reactions.OfType<JsonObject>())
            {
                CleanNullSafe(r, "reactiveId");
                CleanNullSafe(r, "productId");
                CleanEmptyArray(r, "allowedDirection");
                CleanEmptyArray(r, "transfers");

                if (r["transfers"] is JsonArray reactionTransfers)
                {
                    foreach (var t in reactionTransfers.OfType<JsonObject>()) CleanTransfer(t);
                }

                // per-reaction age inheritance: only remove if < 0 (keep 0)
                if (r["sourceReactive"] is JsonValue rsv && rsv.TryGetValue<int>(out var rsrcVal) && rsrcVal < 0)
                {
                    r.Remove("sourceReactive");
                }
            }
        }

        // sourceReactive: only remove if < 0 (keep 0)
        if (b["sourceReactive"] is JsonValue sv && sv.TryGetValue<int>(out var srcVal) && srcVal < 0)
        {
            b.Remove("sourceReactive");
        }

        // mainProductId: remove if null
        CleanNullSafe(b, "mainProductId");

        // mainReactiveId: remove if null (but 0 is valid)
        CleanNullSafe(b, "mainReactiveId");
    }

    private static void CleanTransfer(JsonObject transfer)
    {
        CleanDefaultString(transfer, "property", "age");
        CleanDefaultString(transfer, "operation", "copy");
        CleanDefaultInt(transfer, "sourceReactive", 1);
        CleanDefaultString(transfer, "source", "reactive");
        CleanDefaultInt(transfer, "targetProduct", -1);
    }

    private static void CleanShapes(JsonObject owner)
    {
        if (owner["shapes"] is not JsonArray shapes) return;
        foreach (var shape in shapes.OfType<JsonObject>())
        {
            CleanDefaultString(shape, "mode", "add");
            CleanDefaultBool(shape, "fill", true);
            CleanOptionalString(shape, "text");
        }
    }

    private static void CleanTargets(JsonObject owner)
    {
        if (owner["targets"] is not JsonArray targets) return;
        foreach (var target in targets.OfType<JsonObject>())
        {
            var type = target["type"] is JsonValue tv && tv.TryGetValue<string>(out var t) ? t : null;
            if (type == "agent")
            {
                CleanDefaultBool(target, "open", false);
                CleanOptionalString(target, "predicate");
            }
            else if (type == "field")
            {
                CleanDefaultString(target, "mode", "n");
                CleanOptionalString(target, "predicate");
            }
        }
    }
}
