using System.Text.Json;
using System.Text.Json.Serialization;
using NISMA_Core;
using NISMA_Lang;

namespace NISMA_Ide;

/// <summary>
/// Hôte de l'IDE NISMA : sert l'interface web et expose NISMA Core derrière trois
/// routes. Aucune dépendance externe : le compilateur est appelé en processus.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        });

        var app = builder.Build();
        // Aucun cache sur les fichiers de l'interface : sans cela, le navigateur garde un
        // app.js d'une version précédente après une mise à jour du serveur, l'ancien code
        // s'exécute et les nouveaux boutons restent muets.
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = context =>
            {
                context.Context.Response.Headers["Cache-Control"] = "no-store, must-revalidate";
                context.Context.Response.Headers["Pragma"] = "no-cache";
            },
        });

        // Page d'accueil servie par le code, pas par le fichier statique : les deux feuilles
        // sont référencées avec l'empreinte de leur date de modification. Un app.js modifié
        // change d'URL, donc le navigateur ne peut pas réutiliser l'ancien — un F5 qui
        // revalide seulement le document ne suffit pas à renouveler les sous-ressources.
        app.MapGet("/", () =>
        {
            var root = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
            var index = Path.Combine(root, "index.html");
            if (!File.Exists(index)) return Results.NotFound();

            var html = File.ReadAllText(index);
            foreach (var asset in new[] { "app.css", "app.js" })
            {
                var file = Path.Combine(root, asset);
                var stamp = File.Exists(file) ? File.GetLastWriteTimeUtc(file).Ticks : 0;
                html = html.Replace($"\"{asset}\"", $"\"{asset}?v={stamp}\"");
            }
            return Results.Content(html, "text/html; charset=utf-8");
        });

        app.MapGet("/api/health", () => Results.Ok(new { ok = true, name = "nisma-ide", version = 1 }));

        // Identité du build, pour la fenêtre « À propos » : le dépôt est la seule source,
        // la date vient du binaire et le commit du dépôt git qui le contient.
        app.MapGet("/api/about", () =>
        {
            var about = About.Get();
            return Results.Ok(new
            {
                name = about.Name,
                author = about.Author,
                version = about.Version,
                commit = about.Commit,
                repository = about.Repository,
            });
        });

        // Exemples pris dans NISMA/scripts : une seule source de vérité, pas de copie
        // dans wwwroot qui dériverait au premier changement de syntaxe.
        app.MapGet("/api/examples", () =>
        {
            var folder = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "scripts"));
            if (!Directory.Exists(folder)) return Results.Ok(Array.Empty<object>());
            var examples = Directory.EnumerateFiles(folder, "*.ni")
                .OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => new
                {
                    name = Path.GetFileNameWithoutExtension(path),
                    source = File.ReadAllText(path),
                })
                .ToList();
            return Results.Ok(examples);
        });

        // Aide du langage : les deux textes de référence du dépôt, rendus à la demande.
        // Rien n'est recopié dans wwwroot : la documentation affichée est celle du disque.
        app.MapGet("/api/help", () => Results.Ok(new
        {
            topics = Documentation.Help(app.Environment.ContentRootPath)
                .Select(topic => new { id = topic.Id, title = topic.Title, html = topic.Html }),
        }));

        app.MapGet("/api/tutorials", () => Results.Ok(new
        {
            tutorials = Documentation.Tutorials(app.Environment.ContentRootPath)
                .Select(tutoriel => new
                {
                    id = tutoriel.Id,
                    title = tutoriel.Title,
                    summary = tutoriel.Summary,
                    models = tutoriel.Steps,
                }),
        }));

        app.MapGet("/api/tutorials/{id}", (string id) =>
        {
            var html = Documentation.Tutorial(app.Environment.ContentRootPath, id);
            return html is null
                ? Results.NotFound(new { ok = false, error = "tutoriel inconnu" })
                : Results.Ok(new { id, html });
        });

        app.MapPost("/api/compile", (CompileRequest request) =>
        {
            if (string.IsNullOrWhiteSpace(request.Script))
                return Results.BadRequest(new { ok = false, error = new { line = 0, message = "script vide" } });

            try
            {
                var script = Parser.Parse(request.Script);
                var result = Compiler.Compile(script);
                var nbd2 = JsonUtils.SaveNbd(result.Model);
                var model = result.Model;
                return Results.Ok(new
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
                });
            }
            catch (ScriptException error)
            {
                return Results.Ok(new { ok = false, error = new { line = error.Line, message = error.Reason } });
            }
            catch (Exception error)
            {
                return Results.Ok(new { ok = false, error = new { line = 0, message = error.Message } });
            }
        });

        app.Run();
        return 0;
    }

    public sealed record CompileRequest(string Script);
}
