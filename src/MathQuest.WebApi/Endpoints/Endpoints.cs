using System.Security.Claims;
using MathQuest.Application.Accounts;
using MathQuest.Application.Curriculum;
using MathQuest.Application.Exercises;
using MathQuest.Contracts;
using MathQuest.WebApi.Infrastructure;

namespace MathQuest.WebApi.Endpoints;

internal static class CurriculumEndpoints
{
    public static RouteGroupBuilder MapCurriculumEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("").WithTags("Référentiel pédagogique");

        group.MapGet("/school-levels", (CurriculumQueries queries, CancellationToken ct) => queries.GetSchoolLevelsAsync(ct))
            .WithName("GetSchoolLevels")
            .WithSummary("Liste des niveaux scolaires (CP à 3ème).");

        group.MapGet("/domains", (CurriculumQueries queries, CancellationToken ct) => queries.GetDomainsAsync(ct))
            .WithName("GetDomains")
            .WithSummary("Domaines mathématiques du programme.");

        group.MapGet("/chapters", (string? schoolLevel, CurriculumQueries queries, CancellationToken ct) =>
                queries.GetChaptersAsync(schoolLevel, ct))
            .WithName("GetChapters")
            .WithSummary("Chapitres, filtrables par niveau scolaire.");

        group.MapGet("/skills", (string? schoolLevel, string? domain, string? chapter, string? search, int? page, int? pageSize,
                CurriculumQueries queries, CancellationToken ct) =>
                queries.GetSkillsAsync(schoolLevel, domain, chapter, search, page, pageSize, ct))
            .WithName("GetSkills")
            .WithSummary("Compétences paginées, filtrables par niveau, domaine, chapitre et texte.");

        return api;
    }
}

internal static class ExerciseEndpoints
{
    public static RouteGroupBuilder MapExerciseEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/exercises").WithTags("Exercices");

        group.MapGet("/", async (string? schoolLevel, string? skill, string? kind, int? difficulty, int? page, int? pageSize,
                ClaimsPrincipal user, EntitlementService entitlements, ExerciseService service, CancellationToken ct) =>
                await service.ListAsync(schoolLevel, skill, kind, difficulty, page, pageSize, await entitlements.ResolveAsync(user.OptionalParentId(), ct), ct))
            .WithName("ListExercises")
            .WithSummary("Catalogue paginé des exercices fixes et modèles dynamiques (sans les réponses).");

        group.MapGet("/{code}", async (string code, ClaimsPrincipal user, EntitlementService entitlements, ExerciseService service, CancellationToken ct) =>
                await service.GetFixedAsync(code, await entitlements.ResolveAsync(user.OptionalParentId(), ct), ct))
            .WithName("GetExercise")
            .WithSummary("Exercice fixe prêt à jouer (sans la réponse).");

        group.MapPost("/generate", async (GenerateExercisesRequest request, ClaimsPrincipal user, EntitlementService entitlements, ExerciseService service, CancellationToken ct) =>
                await service.GenerateAsync(request, await entitlements.ResolveAsync(user.OptionalParentId(), ct), ct))
            .RequireRateLimiting(RateLimitPolicies.Exercises)
            .WithName("GenerateExercises")
            .WithSummary("Génère une ou plusieurs instances d'un modèle dynamique (déterministe si une seed est fournie).");

        group.MapPost("/validate", async (ValidateAnswerRequest request, ClaimsPrincipal user, EntitlementService entitlements, ExerciseService service, CancellationToken ct) =>
                await service.ValidateAsync(request, await entitlements.ResolveAsync(user.OptionalParentId(), ct), ct))
            .RequireRateLimiting(RateLimitPolicies.Exercises)
            .WithName("ValidateAnswer")
            .WithSummary("Corrige une réponse côté serveur (le modèle est régénéré à partir de la seed).");

        return api;
    }
}
