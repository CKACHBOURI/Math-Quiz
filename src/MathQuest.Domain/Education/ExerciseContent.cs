using MathQuest.Domain.Common;

namespace MathQuest.Domain.Education;

/// <summary>Cycle de vie d'un contenu pédagogique.</summary>
public enum ContentStatus
{
    Draft,
    Generated,
    PendingValidation,
    Validated,
    Published,
    Rejected,
    Archived,
}

/// <summary>Type de contenu d'exercice.</summary>
public enum ExerciseKind
{
    Fixed,
    Template,
}

/// <summary>Offre donnant accès à un contenu.</summary>
public enum AccessTier
{
    /// <summary>Accessible à tous, y compris sans compte.</summary>
    Free,

    /// <summary>Réservé aux comptes disposant d'un abonnement actif.</summary>
    Premium,
}

/// <summary>
/// Exercice (fixe ou modèle dynamique). Les colonnes relationnelles portent ce qui est filtré/indexé ;
/// le contenu pédagogique variable est stocké en JSON (<see cref="DefinitionJson"/>), validé par le moteur.
/// </summary>
public sealed class ExerciseContent : Entity
{
    private static readonly Dictionary<ContentStatus, ContentStatus[]> AllowedTransitions = new()
    {
        [ContentStatus.Draft] = [ContentStatus.PendingValidation, ContentStatus.Archived],
        [ContentStatus.Generated] = [ContentStatus.PendingValidation, ContentStatus.Rejected, ContentStatus.Archived],
        [ContentStatus.PendingValidation] = [ContentStatus.Validated, ContentStatus.Rejected, ContentStatus.Draft],
        [ContentStatus.Validated] = [ContentStatus.Published, ContentStatus.Draft, ContentStatus.Archived],
        [ContentStatus.Published] = [ContentStatus.Archived, ContentStatus.Validated],
        [ContentStatus.Rejected] = [ContentStatus.Draft, ContentStatus.Archived],
        [ContentStatus.Archived] = [ContentStatus.Draft],
    };

    public required string Code { get; set; }

    /// <summary>Libellé court pour les listes (titre du modèle ou début de l'énoncé).</summary>
    public required string Title { get; set; }

    public ExerciseKind Kind { get; set; }

    /// <summary>Type fonctionnel (MultipleChoice, Numeric, Dynamic…).</summary>
    public required string ExerciseType { get; set; }

    public Guid SkillId { get; set; }
    public Skill? Skill { get; set; }
    public int Difficulty { get; set; }
    public int ExperiencePoints { get; set; }
    public required string LanguageCode { get; set; }
    public int Version { get; set; } = 1;
    public ContentStatus Status { get; private set; } = ContentStatus.Draft;
    public required string DefinitionJson { get; set; }
    public Guid? DocumentSourceId { get; set; }
    public DocumentSource? DocumentSource { get; set; }
    public DateTime? PublishedAtUtc { get; private set; }

    /// <summary>Offre requise. Par défaut Premium : un contenu n'est gratuit que s'il est explicitement déclaré comme tel.</summary>
    public AccessTier AccessTier { get; set; } = AccessTier.Premium;

    /// <summary>
    /// Change le statut en respectant le workflow éditorial : un contenu ne peut être publié
    /// qu'après validation humaine (Validated → Published), jamais directement depuis Generated.
    /// </summary>
    public void ChangeStatus(ContentStatus target, DateTime nowUtc)
    {
        if (target == Status) return;
        if (!AllowedTransitions.TryGetValue(Status, out var allowed) || !allowed.Contains(target))
        {
            throw new DomainException($"Transition de statut interdite : {Status} → {target} (exercice {Code}).");
        }

        Status = target;
        if (target == ContentStatus.Published) PublishedAtUtc = nowUtc;
    }

    /// <summary>
    /// Positionne le statut lors d'un import de contenu. Les statuts <see cref="ContentStatus.Validated"/> et
    /// <see cref="ContentStatus.Published"/> ne peuvent pas être importés : ils résultent d'une validation humaine tracée.
    /// </summary>
    public void SetImportedStatus(ContentStatus status)
    {
        if (status is ContentStatus.Validated or ContentStatus.Published)
        {
            throw new DomainException($"Le statut {status} ne peut pas être importé : il exige une validation humaine (exercice {Code}).");
        }

        Status = status;
    }

    public static bool CanTransition(ContentStatus from, ContentStatus to) =>
        from == to || (AllowedTransitions.TryGetValue(from, out var allowed) && allowed.Contains(to));
}
