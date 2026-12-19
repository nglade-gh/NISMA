using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using NISMA_Core;
using NISMA_Lang;

namespace NISMA_Wasm;

/// <summary>
/// Compilateur NISMA pour le mode statique : un seul [JSExport] qui rend le même contrat JSON
/// que <c>POST /api/compile</c> du service, en appelant le même NISMA_Lang et le même
/// NISMA_Core. Le mode service n'utilise pas ce projet ; il n'existe que dans l'export statique.
/// </summary>
[SupportedOSPlatform("browser")]
public partial class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void Main()
    {
    }

    [JSExport]
    public static string Compile(string script)
    {
        if (string.IsNullOrWhiteSpace(script))
            return JsonSerializer.Serialize(
                new { ok = false, error = new { line = 0, message = "script vide" } }, JsonOptions);

        try
        {
            var parsed = Parser.Parse(script);
            var result = Compiler.Compile(parsed);
            var nbd2 = JsonUtils.SaveNbd(result.Model);
            var model = result.Model;
            return JsonSerializer.Serialize(new
            {
                ok = true,
                nbd2,
                notes = result.Notes,
                summary = new
                {
                    agents = model.Model.Grains.Count,
                    fields = model.Model.Fields.Count,
                    behaviours = model.Model.Behaviours.Count,
                    modifiers = model.Model.Modifiers.Count,
                    measures = model.Model.Measures.Count,
                    geometries = model.Model.Geometries.Count,
                    exports = model.Model.Exports.Count,
                    variables = model.Model.Variables.Count,
                    cells = model.Simulation.Agents?.Count ?? 0,
                    bytes = System.Text.Encoding.UTF8.GetByteCount(nbd2),
                },
            }, JsonOptions);
        }
        catch (ScriptException error)
        {
            return JsonSerializer.Serialize(
                new { ok = false, error = new { line = error.Line, message = error.Reason } }, JsonOptions);
        }
        catch (Exception error)
        {
            return JsonSerializer.Serialize(
                new { ok = false, error = new { line = 0, message = error.Message } }, JsonOptions);
        }
    }
}
