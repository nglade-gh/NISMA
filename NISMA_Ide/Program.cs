using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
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
        // Export statique : même wwwroot + données JSON + compilateur WASM, sans serveur.
        if (args.Length >= 2 && args[0] == "--export-static")
        {
            var target = args[1];
            string? wasm = null;
            var wasmFlag = Array.IndexOf(args, "--wasm");
            if (wasmFlag >= 0 && wasmFlag + 1 < args.Length) wasm = args[wasmFlag + 1];
            var contentRoot = FindContentRoot()
                ?? throw new DirectoryNotFoundException("wwwroot NISMA introuvable (lancer depuis le dépôt NISMA)");
            var exportConfig = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true)
                .AddEnvironmentVariables()
                .Build();
            var origins = ResolveAllowedOrigins(exportConfig);
            StaticExport.Export(target, origins, contentRoot, wasm);
            Console.WriteLine($"Export statique NISMA : {Path.GetFullPath(target)} ({origins.Count} origine(s) de retour)");
            return 0;
        }

        var builder = WebApplication.CreateBuilder(args);
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        });

        var app = builder.Build();
        var allowedOrigins = ResolveAllowedOrigins(app.Configuration);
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

        // Configuration de la session liée à NetBioDyn : mode service et origines NF
        // autorisées à recevoir un modèle (le mode statique n'a pas cette route).
        app.MapGet("/api/session-config", () =>
        {
            var about = About.Get();
            return Results.Ok(new
            {
                mode = "service",
                allowedReturnOrigins = allowedOrigins,
                about = new
                {
                    name = about.Name,
                    author = about.Author,
                    version = about.Version,
                    commit = about.Commit,
                    repository = about.Repository,
                },
            });
        });

        // Jeton de transfert court, en mémoire : POST par l'IDE (même origine), GET par
        // NetBioDyn (CORS limité à l'origine cible allowlistée), usage unique, TTL 10 min.
        app.MapPost("/api/handoff", (HandoffRequest request) =>
        {
            var target = NormalizeOrigin(request.TargetOrigin);
            if (string.IsNullOrEmpty(target) || !allowedOrigins.Contains(target))
                return Results.BadRequest(new { ok = false, error = "origine de retour non autorisée" });
            if (string.IsNullOrWhiteSpace(request.Nbd2))
                return Results.BadRequest(new { ok = false, error = "nbd2 manquant" });
            if (request.Nbd2.Length > HandoffMaxNbd2)
                return Results.BadRequest(new { ok = false, error = "modèle trop volumineux" });
            if (request.Source is { Length: > HandoffMaxSource })
                return Results.BadRequest(new { ok = false, error = "source trop volumineuse" });
            CleanupHandoffs();
            if (Handoffs.Count >= HandoffMaxRecords)
                return Results.StatusCode(429);
            var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            var record = new HandoffRecord(
                id,
                request.Nbd2,
                request.Source ?? "",
                request.Session ?? "",
                target,
                request.Summary?.Clone(),
                request.Notes?.Clone(),
                DateTime.UtcNow + HandoffTtl
            );
            Handoffs[id] = record;
            return Results.Ok(new { ok = true, id });
        });

        app.MapGet("/api/handoff/{id}", (HttpContext context, string id) =>
        {
            var origin = NormalizeOrigin(context.Request.Headers.Origin.ToString());
            if (origin.Length > 0 && allowedOrigins.Contains(origin))
            {
                context.Response.Headers.AccessControlAllowOrigin = origin;
                context.Response.Headers.Vary = "Origin";
            }
            context.Response.Headers.CacheControl = "no-store";
            if (!Handoffs.TryGetValue(id, out var record))
                return Results.Json(new { ok = false, error = "jeton inconnu ou déjà utilisé" }, statusCode: 404);
            if (origin != record.TargetOrigin)
                return Results.Json(new { ok = false, error = "origine non autorisée pour ce jeton" }, statusCode: 403);
            if (!Handoffs.TryRemove(id, out _))
                return Results.Json(new { ok = false, error = "jeton déjà utilisé" }, statusCode: 404);
            if (DateTime.UtcNow > record.Expires)
                return Results.Json(new { ok = false, error = "jeton expiré" }, statusCode: 410);
            return Results.Ok(new
            {
                ok = true,
                nbd2 = record.Nbd2,
                source = record.Source,
                session = record.Session,
                summary = record.Summary,
                notes = record.Notes,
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

    public sealed record HandoffRequest(
        [property: JsonPropertyName("nbd2")] string? Nbd2,
        [property: JsonPropertyName("source")] string? Source,
        [property: JsonPropertyName("session")] string? Session,
        [property: JsonPropertyName("target_origin")] string? TargetOrigin,
        [property: JsonPropertyName("summary")] JsonElement? Summary = null,
        [property: JsonPropertyName("notes")] JsonElement? Notes = null);

    private sealed record HandoffRecord(
        string Id, string Nbd2, string Source, string Session, string TargetOrigin,
        JsonElement? Summary, JsonElement? Notes, DateTime Expires);

    private static readonly ConcurrentDictionary<string, HandoffRecord> Handoffs = new();
    private static readonly TimeSpan HandoffTtl = TimeSpan.FromMinutes(10);
    private const int HandoffMaxNbd2 = 5_000_000;
    private const int HandoffMaxSource = 1_000_000;
    private const int HandoffMaxRecords = 200;

    private static string NormalizeOrigin(string? value) =>
        (value ?? "").Trim().TrimEnd('/');

    /// <summary>Dossier NISMA_Ide (celui qui contient wwwroot), quel que soit le répertoire courant.</summary>
    private static string? FindContentRoot()
    {
        var candidates = new List<string>
        {
            Directory.GetCurrentDirectory(),
            Path.Combine(Directory.GetCurrentDirectory(), "NISMA_Ide"),
        };
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            candidates.Add(directory.FullName);
            directory = directory.Parent;
        }
        foreach (var candidate in candidates)
        {
            if (File.Exists(Path.Combine(candidate, "wwwroot", "app.js")) &&
                File.Exists(Path.Combine(candidate, "wwwroot", "index.html")))
                return candidate;
        }
        return null;
    }

    /// <summary>Origines NetBioDyn autorisées : section Nisma:AllowedReturnOrigins (tableau
    /// appsettings/env), ou variable NISMA_ALLOWED_RETURN_ORIGINS (liste séparée par des virgules).</summary>
    private static HashSet<string> ResolveAllowedOrigins(IConfiguration configuration)
    {
        var origins = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in configuration.GetSection("Nisma:AllowedReturnOrigins").GetChildren())
        {
            var normalized = NormalizeOrigin(child.Value);
            if (normalized.Length > 0) origins.Add(normalized);
        }
        if (origins.Count == 0)
        {
            var raw = configuration["Nisma:AllowedReturnOrigins"]
                ?? Environment.GetEnvironmentVariable("NISMA_ALLOWED_RETURN_ORIGINS")
                ?? "";
            foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var normalized = NormalizeOrigin(part);
                if (normalized.Length > 0) origins.Add(normalized);
            }
        }
        return origins;
    }

    private static void CleanupHandoffs()
    {
        var now = DateTime.UtcNow;
        foreach (var pair in Handoffs)
            if (now > pair.Value.Expires) Handoffs.TryRemove(pair.Key, out _);
    }
}
