using MathQuest.Domain.Common;

namespace MathQuest.Domain.Education;

/// <summary>
/// Système éducatif (ex. « Éducation nationale – France »). Pays et langue sont des codes ISO
/// (ISO 3166-1 alpha-2, BCP 47) plutôt que des tables, tant qu'aucun attribut supplémentaire n'est nécessaire.
/// </summary>
public sealed class EducationSystem : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string CountryCode { get; set; }
    public required string LanguageCode { get; set; }
}

/// <summary>Matière (mathématiques pour le MVP).</summary>
public sealed class Subject : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
}

/// <summary>Version d'un programme officiel pour une matière dans un système éducatif.</summary>
public sealed class CurriculumVersion : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public Guid EducationSystemId { get; set; }
    public EducationSystem? EducationSystem { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }

    /// <summary>Référence documentaire (ex. bulletin officiel) ; à vérifier avant usage commercial.</summary>
    public string? OfficialReference { get; set; }

    public bool IsCurrent { get; set; }
}

/// <summary>Cycle scolaire (cycle 2, 3, 4).</summary>
public sealed class SchoolCycle : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public Guid CurriculumVersionId { get; set; }
    public CurriculumVersion? CurriculumVersion { get; set; }
    public List<SchoolLevel> Levels { get; } = [];
}

/// <summary>Niveau scolaire (CP … 3ème).</summary>
public sealed class SchoolLevel : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public int Order { get; set; }
    public Guid SchoolCycleId { get; set; }
    public SchoolCycle? SchoolCycle { get; set; }
}

/// <summary>Domaine mathématique (ex. « Nombres et calculs »).</summary>
public sealed class LearningDomain : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public Guid CurriculumVersionId { get; set; }
    public CurriculumVersion? CurriculumVersion { get; set; }
}

/// <summary>Chapitre d'un domaine pour un niveau scolaire.</summary>
public sealed class Chapter : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public int Order { get; set; }
    public Guid LearningDomainId { get; set; }
    public LearningDomain? LearningDomain { get; set; }
    public Guid SchoolLevelId { get; set; }
    public SchoolLevel? SchoolLevel { get; set; }
    public List<Skill> Skills { get; } = [];
}

/// <summary>Compétence évaluable.</summary>
public sealed class Skill : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public int Order { get; set; }
    public Guid ChapterId { get; set; }
    public Chapter? Chapter { get; set; }

    /// <summary>Référence au programme officiel (repère de progressivité, attendu de fin d'année…).</summary>
    public string? OfficialReference { get; set; }

    /// <summary>
    /// Vrai uniquement lorsqu'un relecteur a vérifié la présence de la compétence dans le programme officiel du niveau.
    /// Les contenus initiaux sont livrés à « false » : la conformité ne doit pas être revendiquée avant vérification.
    /// </summary>
    public bool ReferenceVerified { get; set; }

    public List<SkillPrerequisite> Prerequisites { get; } = [];
}

/// <summary>Relation « compétence → compétence prérequise ».</summary>
public sealed class SkillPrerequisite
{
    public Guid SkillId { get; set; }
    public Skill? Skill { get; set; }
    public Guid PrerequisiteSkillId { get; set; }
    public Skill? PrerequisiteSkill { get; set; }
}

/// <summary>Provenance d'un contenu (source, licence, date de consultation).</summary>
public sealed class DocumentSource : Entity
{
    public required string Code { get; set; }
    public required string Title { get; set; }
    public string? Url { get; set; }
    public required string License { get; set; }
    public bool CommercialUseAllowed { get; set; }
    public DateTime? RetrievedAtUtc { get; set; }
    public string? Notes { get; set; }
}
