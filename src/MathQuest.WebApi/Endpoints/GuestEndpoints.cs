using MathQuest.Application.Gaming;
using MathQuest.Contracts;
using MathQuest.WebApi.Infrastructure;

namespace MathQuest.WebApi.Endpoints;

/// <summary>
/// Mode invité anonyme (ADR-0018) : stages gratuits d'une classe, sans compte ni donnée personnelle. La session est
/// désignée par un jeton secret envoyé dans l'en-tête <c>X-Guest-Session</c> (jamais dans l'URL, qui finit dans les journaux).
/// </summary>
internal static class GuestEndpoints
{
    public const string SessionHeader = "X-Guest-Session";

    public static RouteGroupBuilder MapGuestEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/guest").WithTags("Mode invité").AllowAnonymous();

        group.MapPost("/sessions", async (GuestSessionRequest request, GuestPlayService guests, GuestSaveProtector saves, CancellationToken ct) =>
            {
                var session = await guests.CreateSessionAsync(request, saves.TryUnprotect(request.Save), ct);
                return Results.Created("/api/v1/guest/session", session);
            })
            .RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("CreateGuestSession").WithSummary("Ouvre une session invité pour une classe, en reprenant éventuellement une sauvegarde (aucune donnée personnelle).");

        group.MapPost("/save/preview", async (GuestSavePreviewRequest request, GuestPlayService guests, GuestSaveProtector saves, CancellationToken ct) =>
                await guests.PreviewAsync(saves.TryUnprotect(request.Save), ct) is { } preview
                    ? Results.Ok(preview)
                    : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Sauvegarde invité illisible, modifiée ou trop ancienne."))
            .RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("PreviewGuestSave").WithSummary("Résumé d'une sauvegarde invité : classe, étapes, étoiles et points qu'un profil reprendrait (ADR-0020).");

        group.MapGet("/save", (HttpRequest http, GuestSessionStore store, GuestPlayService guests, GuestSaveProtector saves, CancellationToken ct) =>
                WithSessionAsync(http, store, async session =>
                {
                    var snapshot = await guests.ExportAsync(session, ct);
                    return Results.Ok(new GuestSaveDto(saves.Protect(snapshot), snapshot.SchoolLevel, snapshot.SavedAtUtc));
                }))
            .WithName("GetGuestSave").WithSummary("Sauvegarde chiffrée de la progression invité, à garder par le navigateur (ADR-0019).");

        group.MapGet("/session", (HttpRequest http, GuestSessionStore store, GuestPlayService guests) =>
                WithSession(http, store, session => Results.Ok(guests.Describe(session))))
            .WithName("GetGuestSession").WithSummary("Classe et points de la session invité.");

        group.MapDelete("/session", (HttpRequest http, GuestSessionStore store) =>
                WithSession(http, store, session =>
                {
                    store.Remove(session.Token);
                    return Results.NoContent();
                }))
            .WithName("EndGuestSession").WithSummary("Termine la session invité et efface sa progression.");

        group.MapGet("/worlds", (HttpRequest http, GuestSessionStore store, GuestPlayService guests, CancellationToken ct) =>
                WithSessionAsync(http, store, async session => Results.Ok(await guests.GetWorldsAsync(session, ct))))
            .WithName("GetGuestWorlds").WithSummary("Carte de la classe de la session invité (stages Premium verrouillés).");

        group.MapPost("/stages/{stageCode}/runs", (string stageCode, HttpRequest http, GuestSessionStore store, GuestPlayService guests, CancellationToken ct) =>
                WithSessionAsync(http, store, async session =>
                {
                    var run = await guests.StartRunAsync(session, stageCode, ct);
                    return Results.Created($"/api/v1/guest/stage-runs/{run.RunId}", run);
                }))
            .RequireRateLimiting(RateLimitPolicies.Exercises)
            .WithName("StartGuestStageRun").WithSummary("Lance une partie invité : le serveur tire les questions du stage.");

        group.MapPost("/stage-runs/{runId:guid}/answers", (Guid runId, StageAnswerRequest request, HttpRequest http, GuestSessionStore store, GuestPlayService guests, CancellationToken ct) =>
                WithSessionAsync(http, store, async session => Results.Ok(await guests.AnswerAsync(session, runId, request, ct))))
            .RequireRateLimiting(RateLimitPolicies.Exercises)
            .WithName("AnswerGuestStageQuestion").WithSummary("Répond à une question de la partie invité ; la dernière réponse donne les étoiles.");

        return api;
    }

    private static IResult WithSession(HttpRequest http, GuestSessionStore store, Func<GuestSession, IResult> action) =>
        store.TryGet(http.Headers[SessionHeader].ToString(), out var session) ? action(session) : Expired();

    private static async Task<IResult> WithSessionAsync(HttpRequest http, GuestSessionStore store, Func<GuestSession, Task<IResult>> action) =>
        store.TryGet(http.Headers[SessionHeader].ToString(), out var session) ? await action(session) : Expired();

    private static IResult Expired() => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        title: "Session invité expirée ou inconnue.",
        detail: "Relance le mode invité pour rejouer.",
        extensions: new Dictionary<string, object?> { ["code"] = "guest-session-expired" });
}
