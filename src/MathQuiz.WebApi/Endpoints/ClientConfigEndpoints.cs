using MathQuiz.Contracts;

namespace MathQuiz.WebApi.Endpoints;

/// <summary>
/// Réglages publics de la page web (ADR-0024) : la page masque les outils de développement (achat simulé, liens vers le
/// banc d'essai et OpenAPI, mention « prototype ») quand le serveur ne les active pas. Le serveur refuse aussi de servir
/// le banc d'essai des exercices : masquer côté page ne suffit pas.
/// </summary>
internal static class ClientConfigEndpoints
{
    public const string DevToolsSetting = "DevTools:Enabled";

    /// <summary>Fichiers du banc d'essai des exercices, servis seulement avec les outils de développement.</summary>
    private static readonly string[] DevOnlyFiles = ["/index.html", "/app.js", "/app.css"];

    public static RouteGroupBuilder MapClientConfigEndpoints(this RouteGroupBuilder api, bool devTools)
    {
        api.MapGet("/client-config", () => Results.Ok(new ClientConfigDto(devTools)))
            .AllowAnonymous()
            .WithTags("Page web")
            .WithName("GetClientConfig").WithSummary("Réglages publics de la page web (outils de développement activés ou non).");
        return api;
    }

    /// <summary>Répond 404 pour les fichiers réservés au développement.</summary>
    public static Task HideDevOnlyFiles(HttpContext context, Func<Task> next)
    {
        if (Array.Exists(DevOnlyFiles, f => context.Request.Path.Equals(f, StringComparison.OrdinalIgnoreCase)))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return next();
    }
}
