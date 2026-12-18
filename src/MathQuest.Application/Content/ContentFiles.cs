namespace MathQuest.Application.Content;

// Modèles des fichiers JSON du dossier content/ (voir docs/Specifications/ExerciseDocumentSchema.md).

public sealed class CurriculumFile
{
    public required EducationSystemItem EducationSystem { get; init; }
    public required CodeNameItem Subject { get; init; }
    public required CurriculumVersionItem CurriculumVersion { get; init; }
    public List<CycleItem> Cycles { get; init; } = [];
    public List<CodeNameItem> Domains { get; init; } = [];
    public List<SourceItem> Sources { get; init; } = [];
}

public sealed class EducationSystemItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string CountryCode { get; init; }
    public required string LanguageCode { get; init; }
}

public sealed class CodeNameItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
}

public sealed class CurriculumVersionItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? OfficialReference { get; init; }
}

public sealed class CycleItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public List<LevelItem> Levels { get; init; } = [];
}

public sealed class LevelItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public int Order { get; init; }
}

public sealed class SourceItem
{
    public required string Code { get; init; }
    public required string Title { get; init; }
    public string? Url { get; init; }
    public required string License { get; init; }
    public bool CommercialUseAllowed { get; init; }
    public DateTime? RetrievedAtUtc { get; init; }
    public string? Notes { get; init; }
}

public sealed class SkillsFile
{
    public required string SchoolLevel { get; init; }
    public List<ChapterItem> Chapters { get; init; } = [];
}

public sealed class ChapterItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Domain { get; init; }
    public int Order { get; init; }
    public List<SkillItem> Skills { get; init; } = [];
}

public sealed class SkillItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public string? OfficialReference { get; init; }
    public bool ReferenceVerified { get; init; }
    public List<string> Prerequisites { get; init; } = [];
}

/// <summary>Métadonnées éditoriales communes aux exercices fixes et aux modèles (lues à côté de la définition).</summary>
public sealed class ContentMetadata
{
    public string Status { get; init; } = "Draft";
    public int Version { get; init; } = 1;
    public string LanguageCode { get; init; } = "fr-FR";
    public string? Source { get; init; }

    /// <summary>« Free » ou « Premium » (défaut) : un contenu n'est gratuit que s'il est explicitement déclaré comme tel.</summary>
    public string AccessTier { get; init; } = "Premium";
}

/// <summary>Fichier content/Worlds/*.json : un monde et ses stages.</summary>
public sealed class WorldFile
{
    public required WorldItem World { get; init; }
    public List<StageItem> Stages { get; init; } = [];
}

public sealed class WorldItem
{
    public required string Code { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public required string SchoolLevel { get; init; }
    public int Order { get; init; }
    public required string Theme { get; init; }

    /// <summary>
    /// Offre de l'aventure (ADR-0021) : « Free » ou « Premium » (par défaut). Elle s'applique à toutes ses étapes, sauf
    /// celles qui déclarent leur propre <see cref="StageItem.Access"/>.
    /// </summary>
    public string? Access { get; init; }
}

public sealed class StageItem
{
    public required string Code { get; init; }
    public int Order { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public bool Challenge { get; init; }

    /// <summary>Exception à l'offre de l'aventure pour cette étape (ex. première étape gratuite comme avant-goût).</summary>
    public string? Access { get; init; }

    public List<RoundItem> Rounds { get; init; } = [];
}

/// <summary>Manche d'un stage : un exercice du catalogue, joué <see cref="Count"/> fois (1 pour un exercice fixe).</summary>
public sealed class RoundItem
{
    public required string Exercise { get; init; }
    public int Count { get; init; } = 1;
}