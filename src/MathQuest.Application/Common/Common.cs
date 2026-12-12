using System.Text.Json;
using System.Text.Json.Serialization;
using MathQuest.Domain.Accounts;
using MathQuest.Domain.Billing;
using MathQuest.Domain.Education;
using MathQuest.Domain.Gaming;
using MathQuest.Domain.Progress;
using Microsoft.EntityFrameworkCore;

namespace MathQuest.Application.Common;

/// <summary>Accès aux données exposé aux cas d'utilisation (implémenté par Infrastructure).</summary>
public interface IApplicationDbContext
{
    DbSet<EducationSystem> EducationSystems { get; }
    DbSet<Subject> Subjects { get; }
    DbSet<CurriculumVersion> CurriculumVersions { get; }
    DbSet<SchoolCycle> SchoolCycles { get; }
    DbSet<SchoolLevel> SchoolLevels { get; }
    DbSet<LearningDomain> LearningDomains { get; }
    DbSet<Chapter> Chapters { get; }
    DbSet<Skill> Skills { get; }
    DbSet<SkillPrerequisite> SkillPrerequisites { get; }
    DbSet<ExerciseContent> Exercises { get; }
    DbSet<DocumentSource> DocumentSources { get; }
    DbSet<ChildProfile> ChildProfiles { get; }
    DbSet<ConsentRecord> Consents { get; }
    DbSet<ExerciseAttempt> ExerciseAttempts { get; }
    DbSet<SkillProgress> SkillProgress { get; }
    DbSet<Subscription> Subscriptions { get; }
    DbSet<GameWorld> Worlds { get; }
    DbSet<GameStage> Stages { get; }
    DbSet<ChildStageProgress> StageProgress { get; }
    DbSet<StageRun> StageRuns { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Ressource introuvable (traduite en HTTP 404).</summary>
public sealed class NotFoundException(string message) : Exception(message);

/// <summary>Contenu réservé aux abonnés (traduit en HTTP 403 avec le code « premium-required »).</summary>
public sealed class PremiumRequiredException(string message) : Exception(message);

/// <summary>Action refusée par une règle métier ou un conflit d'état (traduite en HTTP 409).</summary>
public sealed class ConflictException(string code, string message) : Exception(message)
{
    /// <summary>Code stable exploitable par le client (ex. « child-profile-limit »).</summary>
    public string Code { get; } = code;
}

/// <summary>Requête invalide (traduite en HTTP 400 avec le détail des erreurs).</summary>
public sealed class RequestValidationException(IDictionary<string, string[]> errors)
    : Exception("La requête contient des données invalides.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;

    public static RequestValidationException For(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>Options de sérialisation des documents pédagogiques JSON (camelCase, énumérations en texte).</summary>
public static class ContentJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = false,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}

/// <summary>Paramètres de pagination normalisés.</summary>
public readonly record struct Paging(int Page, int PageSize)
{
    public const int MaxPageSize = 100;

    public static Paging Normalize(int? page, int? pageSize) =>
        new(Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? 20, 1, MaxPageSize));

    public int Skip => (Page - 1) * PageSize;
}

/// <summary>Options de visibilité des contenus.</summary>
public sealed class ContentOptions
{
    public const string SectionName = "Content";

    /// <summary>
    /// Expose aussi les contenus non publiés (brouillons, en attente de validation).
    /// À n'activer qu'en développement / recette : en production seuls les contenus publiés sont servis.
    /// </summary>
    public bool IncludeUnpublished { get; set; }

    /// <summary>Dossier racine des contenus JSON à importer (dossier content/ du dépôt).</summary>
    public string? RootPath { get; set; }

    /// <summary>Importer les contenus au démarrage (développement uniquement).</summary>
    public bool ImportOnStartup { get; set; }

    public IReadOnlyCollection<ContentStatus> VisibleStatuses =>
        IncludeUnpublished
            ? [ContentStatus.Published, ContentStatus.Validated, ContentStatus.PendingValidation, ContentStatus.Generated, ContentStatus.Draft]
            : [ContentStatus.Published];
}
