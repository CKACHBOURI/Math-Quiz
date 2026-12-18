using System.Text.Json;
using MathQuest.Application.Common;
using MathQuest.Contracts;
using MathQuest.Domain.Education;
using MathQuest.Domain.Gaming;
using MathQuest.ExerciseEngine.Model;
using MathQuest.ExerciseEngine.Validation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MathQuest.Application.Content;

/// <summary>
/// Importe le référentiel et les exercices depuis les fichiers JSON du dossier content/ (idempotent, par code).
/// Chaque exercice passe par la validation mathématique automatique du moteur avant import.
/// Les contenus déjà validés ou publiés ne sont jamais écrasés : toute modification passe par le workflow éditorial.
/// </summary>
public sealed partial class ContentImporter(IApplicationDbContext db, ILogger<ContentImporter> logger)
{
    public async Task<ContentImportReportDto> ImportAsync(string rootPath, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(rootPath)) throw new DirectoryNotFoundException($"Dossier de contenu introuvable : {rootPath}");
        var errors = new List<string>();

        var curriculumPath = Path.Combine(rootPath, "Curriculum", "curriculum.json");
        var curriculum = await ReadAsync<CurriculumFile>(curriculumPath, cancellationToken)
            ?? throw new InvalidDataException($"Fichier de référentiel vide : {curriculumPath}");

        var (curriculumVersion, levels) = await ImportCurriculumAsync(curriculum, cancellationToken);
        var domains = await ImportDomainsAsync(curriculum, curriculumVersion, cancellationToken);
        var sources = await ImportSourcesAsync(curriculum, cancellationToken);

        var skillFiles = new List<SkillsFile>();
        foreach (var file in EnumerateJson(rootPath, "Skills"))
        {
            var skills = await ReadAsync<SkillsFile>(file, cancellationToken);
            if (skills != null) skillFiles.Add(skills);
        }

        var (chapterCount, skillsByCode) = await ImportSkillsAsync(skillFiles, levels, domains, errors, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        var fixedCount = 0;
        foreach (var file in EnumerateJson(rootPath, "Exercises"))
        {
            fixedCount += await ImportExercisesAsync(file, "exercises", ExerciseKind.Fixed, skillsByCode, sources, errors, cancellationToken);
        }

        var templateCount = 0;
        foreach (var file in EnumerateJson(rootPath, "Templates"))
        {
            templateCount += await ImportExercisesAsync(file, "templates", ExerciseKind.Template, skillsByCode, sources, errors, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);

        var worldCount = 0;
        var stageCount = 0;
        foreach (var file in EnumerateJson(rootPath, "Worlds"))
        {
            var (worlds, stages) = await ImportWorldAsync(file, levels, errors, cancellationToken);
            worldCount += worlds;
            stageCount += stages;
        }

        await db.SaveChangesAsync(cancellationToken);
        LogImported(logger, levels.Count, skillsByCode.Count, fixedCount, templateCount, errors.Count);
        return new ContentImportReportDto(levels.Count, chapterCount, skillsByCode.Count, fixedCount, templateCount, errors, worldCount, stageCount);
    }

    /// <summary>
    /// Importe un monde et ses stages. Chaque manche doit désigner un exercice importé ; un exercice fixe ne se joue
    /// qu'une fois par stage, un modèle de 1 à 10 fois ; un stage compte de 1 à 15 questions.
    /// </summary>
    private async Task<(int Worlds, int Stages)> ImportWorldAsync(
        string path, Dictionary<string, SchoolLevel> levels, List<string> errors, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(path);
        var file = await ReadAsync<WorldFile>(path, cancellationToken);
        if (file is null)
        {
            errors.Add($"{name} : fichier vide.");
            return (0, 0);
        }

        var item = file.World;
        if (!levels.ContainsKey(item.SchoolLevel))
        {
            errors.Add($"{name} : niveau '{item.SchoolLevel}' inconnu.");
            return (0, 0);
        }

        if (item.Code.Length is 0 or > 64 || item.Title.Length is 0 or > 200 || !IsThemeKey(item.Theme))
        {
            errors.Add($"{name} : code, titre ou thème du monde invalide.");
            return (0, 0);
        }

        var world = await db.Worlds.FirstOrDefaultAsync(w => w.Code == item.Code, cancellationToken);
        if (world is null)
        {
            world = new GameWorld { Code = item.Code, Title = item.Title, SchoolLevelCode = item.SchoolLevel, Theme = item.Theme };
            db.Worlds.Add(world);
        }

        world.Title = item.Title;
        world.Description = item.Description;
        world.SchoolLevelCode = item.SchoolLevel;
        world.Order = item.Order;
        world.Theme = item.Theme;

        // Offre de l'aventure (ADR-0021) : elle décide de l'accès aux étapes, pas les exercices qu'elles contiennent.
        if (!TryParseAccess(item.Access, AccessTier.Premium, out var worldTier))
        {
            errors.Add($"{name} : offre '{item.Access}' inconnue (Free ou Premium).");
            return (0, 0);
        }

        var exercises = await db.Exercises.AsNoTracking()
            .Select(e => new { e.Code, e.Kind })
            .ToDictionaryAsync(e => e.Code, StringComparer.Ordinal, cancellationToken);
        var orders = new HashSet<int>();
        var imported = 0;
        foreach (var stageItem in file.Stages)
        {
            var prefix = $"{name} / {stageItem.Code}";
            var stageErrors = new List<string>();
            if (stageItem.Code.Length is 0 or > 64 || stageItem.Title.Length is 0 or > 200) stageErrors.Add("code ou titre invalide");
            if (stageItem.Order < 1 || !orders.Add(stageItem.Order)) stageErrors.Add($"ordre {stageItem.Order} invalide ou en double");
            if (stageItem.Rounds.Count == 0) stageErrors.Add("aucune manche");

            var questionCount = 0;
            if (!TryParseAccess(stageItem.Access, worldTier, out var tier)) stageErrors.Add($"offre '{stageItem.Access}' inconnue (Free ou Premium)");
            foreach (var round in stageItem.Rounds)
            {
                if (!exercises.TryGetValue(round.Exercise, out var exercise))
                {
                    stageErrors.Add($"exercice '{round.Exercise}' inconnu");
                    continue;
                }

                var maxCount = exercise.Kind == ExerciseKind.Fixed ? 1 : 10;
                if (round.Count < 1 || round.Count > maxCount) stageErrors.Add($"'{round.Exercise}' : nombre {round.Count} hors de 1–{maxCount}");
                questionCount += round.Count;
            }

            if (questionCount > 15) stageErrors.Add($"{questionCount} questions (15 maximum)");
            if (stageErrors.Count > 0)
            {
                errors.AddRange(stageErrors.Select(e => $"{prefix} : {e}."));
                continue;
            }

            var roundsJson = JsonSerializer.Serialize(stageItem.Rounds, ContentJson.Options);
            var stage = await db.Stages.FirstOrDefaultAsync(s => s.Code == stageItem.Code, cancellationToken);
            if (stage is null)
            {
                stage = new GameStage { Code = stageItem.Code, Title = stageItem.Title, RoundsJson = roundsJson };
                db.Stages.Add(stage);
            }

            stage.WorldId = world.Id;
            stage.Order = stageItem.Order;
            stage.Title = stageItem.Title;
            stage.Description = stageItem.Description;
            stage.IsChallenge = stageItem.Challenge;
            stage.RoundsJson = roundsJson;
            stage.QuestionCount = questionCount;
            stage.AccessTier = tier;
            imported++;
        }

        return (1, imported);
    }

    /// <summary>Offre lue dans un fichier de contenu ; absente, elle vaut <paramref name="fallback"/>.</summary>
    private static bool TryParseAccess(string? value, AccessTier fallback, out AccessTier tier)
    {
        tier = fallback;
        return value is null || (Enum.TryParse(value, ignoreCase: false, out tier) && Enum.IsDefined(tier));
    }

    private static bool IsThemeKey(string theme) =>
        theme.Length is > 0 and <= 32 && theme.All(c => c is (>= 'a' and <= 'z') or '-');

    private async Task<(CurriculumVersion Version, Dictionary<string, SchoolLevel> Levels)> ImportCurriculumAsync(
        CurriculumFile file, CancellationToken cancellationToken)
    {
        var system = await db.EducationSystems.FirstOrDefaultAsync(s => s.Code == file.EducationSystem.Code, cancellationToken);
        if (system == null)
        {
            system = new EducationSystem
            {
                Code = file.EducationSystem.Code,
                Name = file.EducationSystem.Name,
                CountryCode = file.EducationSystem.CountryCode,
                LanguageCode = file.EducationSystem.LanguageCode,
            };
            db.EducationSystems.Add(system);
        }
        else
        {
            system.Name = file.EducationSystem.Name;
            system.CountryCode = file.EducationSystem.CountryCode;
            system.LanguageCode = file.EducationSystem.LanguageCode;
        }

        var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Code == file.Subject.Code, cancellationToken);
        if (subject == null)
        {
            subject = new Subject { Code = file.Subject.Code, Name = file.Subject.Name };
            db.Subjects.Add(subject);
        }
        else
        {
            subject.Name = file.Subject.Name;
        }

        var version = await db.CurriculumVersions.FirstOrDefaultAsync(v => v.Code == file.CurriculumVersion.Code, cancellationToken);
        if (version == null)
        {
            version = new CurriculumVersion
            {
                Code = file.CurriculumVersion.Code,
                Name = file.CurriculumVersion.Name,
                EducationSystemId = system.Id,
                SubjectId = subject.Id,
                IsCurrent = true,
            };
            db.CurriculumVersions.Add(version);
        }

        version.Name = file.CurriculumVersion.Name;
        version.OfficialReference = file.CurriculumVersion.OfficialReference;

        var existingCycles = await db.SchoolCycles.Where(c => c.CurriculumVersionId == version.Id).ToListAsync(cancellationToken);
        var existingLevels = await db.SchoolLevels.ToListAsync(cancellationToken);
        var levels = new Dictionary<string, SchoolLevel>(StringComparer.Ordinal);
        foreach (var cycleItem in file.Cycles)
        {
            var cycle = existingCycles.FirstOrDefault(c => c.Code == cycleItem.Code);
            if (cycle == null)
            {
                cycle = new SchoolCycle { Code = cycleItem.Code, Name = cycleItem.Name, CurriculumVersionId = version.Id };
                db.SchoolCycles.Add(cycle);
            }

            cycle.Name = cycleItem.Name;
            foreach (var levelItem in cycleItem.Levels)
            {
                var level = existingLevels.FirstOrDefault(l => l.Code == levelItem.Code);
                if (level == null)
                {
                    level = new SchoolLevel { Code = levelItem.Code, Name = levelItem.Name };
                    db.SchoolLevels.Add(level);
                }

                level.Name = levelItem.Name;
                level.Order = levelItem.Order;
                level.SchoolCycleId = cycle.Id;
                levels[level.Code] = level;
            }
        }

        return (version, levels);
    }

    private async Task<Dictionary<string, LearningDomain>> ImportDomainsAsync(
        CurriculumFile file, CurriculumVersion version, CancellationToken cancellationToken)
    {
        var existing = await db.LearningDomains.Where(d => d.CurriculumVersionId == version.Id).ToListAsync(cancellationToken);
        var result = new Dictionary<string, LearningDomain>(StringComparer.Ordinal);
        foreach (var item in file.Domains)
        {
            var domain = existing.FirstOrDefault(d => d.Code == item.Code);
            if (domain == null)
            {
                domain = new LearningDomain { Code = item.Code, Name = item.Name, CurriculumVersionId = version.Id };
                db.LearningDomains.Add(domain);
            }

            domain.Name = item.Name;
            result[item.Code] = domain;
        }

        return result;
    }

    private async Task<Dictionary<string, DocumentSource>> ImportSourcesAsync(CurriculumFile file, CancellationToken cancellationToken)
    {
        var existing = await db.DocumentSources.ToListAsync(cancellationToken);
        var result = new Dictionary<string, DocumentSource>(StringComparer.Ordinal);
        foreach (var item in file.Sources)
        {
            var source = existing.FirstOrDefault(s => s.Code == item.Code);
            if (source == null)
            {
                source = new DocumentSource { Code = item.Code, Title = item.Title, License = item.License };
                db.DocumentSources.Add(source);
            }

            source.Title = item.Title;
            source.Url = item.Url;
            source.License = item.License;
            source.CommercialUseAllowed = item.CommercialUseAllowed;
            source.RetrievedAtUtc = item.RetrievedAtUtc;
            source.Notes = item.Notes;
            result[item.Code] = source;
        }

        return result;
    }

    private async Task<(int Chapters, Dictionary<string, (Skill Skill, string Level)> Skills)> ImportSkillsAsync(
        List<SkillsFile> files,
        Dictionary<string, SchoolLevel> levels,
        Dictionary<string, LearningDomain> domains,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existingChapters = await db.Chapters.ToListAsync(cancellationToken);
        var existingSkills = await db.Skills.Include(s => s.Prerequisites).ToListAsync(cancellationToken);
        var skills = new Dictionary<string, (Skill, string)>(StringComparer.Ordinal);
        var prerequisites = new List<(Skill Skill, List<string> Codes)>();
        var chapterCount = 0;

        foreach (var file in files)
        {
            if (!levels.TryGetValue(file.SchoolLevel, out var level))
            {
                errors.Add($"Compétences : niveau '{file.SchoolLevel}' inconnu.");
                continue;
            }

            foreach (var chapterItem in file.Chapters)
            {
                if (!domains.TryGetValue(chapterItem.Domain, out var domain))
                {
                    errors.Add($"Chapitre {chapterItem.Code} : domaine '{chapterItem.Domain}' inconnu.");
                    continue;
                }

                var chapter = existingChapters.FirstOrDefault(c => c.Code == chapterItem.Code);
                if (chapter == null)
                {
                    chapter = new Chapter { Code = chapterItem.Code, Name = chapterItem.Name };
                    db.Chapters.Add(chapter);
                }

                chapter.Name = chapterItem.Name;
                chapter.Order = chapterItem.Order;
                chapter.LearningDomainId = domain.Id;
                chapter.SchoolLevelId = level.Id;
                chapterCount++;

                var order = 0;
                foreach (var skillItem in chapterItem.Skills)
                {
                    if (skills.ContainsKey(skillItem.Code))
                    {
                        errors.Add($"Compétence {skillItem.Code} déclarée plusieurs fois.");
                        continue;
                    }

                    var skill = existingSkills.FirstOrDefault(s => s.Code == skillItem.Code);
                    if (skill == null)
                    {
                        skill = new Skill { Code = skillItem.Code, Name = skillItem.Name };
                        db.Skills.Add(skill);
                    }

                    skill.Name = skillItem.Name;
                    skill.Description = skillItem.Description;
                    skill.OfficialReference = skillItem.OfficialReference;
                    skill.ReferenceVerified = skillItem.ReferenceVerified;
                    skill.Order = ++order;
                    skill.ChapterId = chapter.Id;
                    skills[skill.Code] = (skill, level.Code);
                    prerequisites.Add((skill, skillItem.Prerequisites));
                }
            }
        }

        foreach (var (skill, codes) in prerequisites)
        {
            var wanted = new HashSet<Guid>();
            foreach (var code in codes)
            {
                if (!skills.TryGetValue(code, out var prerequisite))
                {
                    errors.Add($"Compétence {skill.Code} : prérequis '{code}' inconnu.");
                    continue;
                }

                if (prerequisite.Item1.Id == skill.Id)
                {
                    errors.Add($"Compétence {skill.Code} : une compétence ne peut pas être son propre prérequis.");
                    continue;
                }

                wanted.Add(prerequisite.Item1.Id);
            }

            skill.Prerequisites.RemoveAll(p => !wanted.Contains(p.PrerequisiteSkillId));
            foreach (var id in wanted.Where(id => skill.Prerequisites.All(p => p.PrerequisiteSkillId != id)))
            {
                var link = new SkillPrerequisite { SkillId = skill.Id, PrerequisiteSkillId = id };
                skill.Prerequisites.Add(link);
                db.SkillPrerequisites.Add(link);
            }
        }

        DetectPrerequisiteCycles(skills.Values.Select(v => v.Item1).ToList(), errors);
        return (chapterCount, skills);
    }

    private static void DetectPrerequisiteCycles(List<Skill> skills, List<string> errors)
    {
        var graph = skills.ToDictionary(s => s.Id, s => s.Prerequisites.Select(p => p.PrerequisiteSkillId).ToList());
        var codes = skills.ToDictionary(s => s.Id, s => s.Code);
        var state = new Dictionary<Guid, int>();

        bool Visit(Guid id)
        {
            if (state.TryGetValue(id, out var s)) return s == 1;
            state[id] = 1;
            foreach (var next in graph.GetValueOrDefault(id) ?? [])
            {
                if (Visit(next))
                {
                    return true;
                }
            }

            state[id] = 2;
            return false;
        }

        foreach (var skill in skills)
        {
            if (!state.ContainsKey(skill.Id) && Visit(skill.Id))
            {
                errors.Add($"Cycle détecté dans les prérequis à partir de la compétence {codes[skill.Id]}.");
                return;
            }
        }
    }

    private async Task<int> ImportExercisesAsync(
        string path,
        string arrayProperty,
        ExerciseKind kind,
        Dictionary<string, (Skill Skill, string Level)> skills,
        Dictionary<string, DocumentSource> sources,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        using var document = await JsonDocument.ParseAsync(stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }, cancellationToken);
        if (!document.RootElement.TryGetProperty(arrayProperty, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{Path.GetFileName(path)} : propriété '{arrayProperty}' absente.");
            return 0;
        }

        var codes = await db.Exercises.Select(e => e.Code).ToListAsync(cancellationToken);
        var imported = 0;
        foreach (var element in array.EnumerateArray())
        {
            var metadata = element.Deserialize<ContentMetadata>(ContentJson.Options) ?? new ContentMetadata();
            string code, skillCode, level, title, exerciseType, definitionJson;
            int difficulty, xp;
            IReadOnlyList<string> validationErrors;

            if (kind == ExerciseKind.Fixed)
            {
                var definition = element.Deserialize<FixedExerciseDefinition>(ContentJson.Options)!;
                validationErrors = ContentValidator.ValidateFixedExercise(definition);
                (code, skillCode, level, difficulty, xp) = (definition.Id, definition.SkillCode, definition.SchoolLevel, definition.Difficulty, definition.ExperiencePoints);
                title = Truncate(definition.Question, 200);
                exerciseType = definition.Type.ToString();
                definitionJson = JsonSerializer.Serialize(definition, ContentJson.Options);
            }
            else
            {
                var definition = element.Deserialize<ExerciseTemplateDefinition>(ContentJson.Options)!;
                validationErrors = ContentValidator.ValidateTemplate(definition);
                (code, skillCode, level, difficulty, xp) = (definition.Id, definition.SkillCode, definition.SchoolLevel, definition.Difficulty, definition.ExperiencePoints);
                title = Truncate(string.IsNullOrWhiteSpace(definition.Title) ? definition.Question : definition.Title, 200);
                exerciseType = "Dynamic";
                definitionJson = JsonSerializer.Serialize(definition, ContentJson.Options);
            }

            var prefix = $"{Path.GetFileName(path)} / {code}";
            if (validationErrors.Count > 0)
            {
                errors.AddRange(validationErrors.Select(e => $"{prefix} : {e}"));
                continue;
            }

            if (!skills.TryGetValue(skillCode, out var skill))
            {
                errors.Add($"{prefix} : compétence '{skillCode}' inconnue.");
                continue;
            }

            if (!string.Equals(skill.Level, level, StringComparison.Ordinal))
            {
                errors.Add($"{prefix} : niveau '{level}' incohérent avec la compétence {skillCode} ({skill.Level}).");
                continue;
            }

            if (!Enum.TryParse<ContentStatus>(metadata.Status, ignoreCase: false, out var status))
            {
                errors.Add($"{prefix} : statut '{metadata.Status}' inconnu.");
                continue;
            }

            if (!Enum.TryParse<AccessTier>(metadata.AccessTier, ignoreCase: false, out var accessTier))
            {
                errors.Add($"{prefix} : offre '{metadata.AccessTier}' inconnue (Free ou Premium).");
                continue;
            }

            DocumentSource? source = null;
            if (metadata.Source != null && !sources.TryGetValue(metadata.Source, out source))
            {
                errors.Add($"{prefix} : source '{metadata.Source}' inconnue.");
                continue;
            }

            var entity = codes.Contains(code)
                ? await db.Exercises.FirstAsync(e => e.Code == code, cancellationToken)
                : null;

            if (entity == null)
            {
                entity = new ExerciseContent
                {
                    Code = code,
                    Title = title,
                    ExerciseType = exerciseType,
                    LanguageCode = metadata.LanguageCode,
                    DefinitionJson = definitionJson,
                };
                db.Exercises.Add(entity);
                codes.Add(code);
            }
            else if (entity.Status is ContentStatus.Validated or ContentStatus.Published)
            {
                if (entity.DefinitionJson != definitionJson)
                {
                    errors.Add($"{prefix} : contenu déjà {entity.Status}, non écrasé par l'import (créer une nouvelle version via l'administration).");
                }

                continue;
            }

            try
            {
                entity.SetImportedStatus(status);
            }
            catch (Domain.Common.DomainException ex)
            {
                errors.Add($"{prefix} : {ex.Message}");
                if (entity.CreatedAtUtc == default) db.Exercises.Remove(entity);
                continue;
            }

            entity.Kind = kind;
            entity.Title = title;
            entity.ExerciseType = exerciseType;
            entity.SkillId = skill.Skill.Id;
            entity.Difficulty = difficulty;
            entity.ExperiencePoints = xp;
            entity.LanguageCode = metadata.LanguageCode;
            entity.Version = metadata.Version;
            entity.DefinitionJson = definitionJson;
            entity.DocumentSourceId = source?.Id;
            entity.AccessTier = accessTier;
            imported++;
        }

        return imported;
    }

    private static IEnumerable<string> EnumerateJson(string root, string folder)
    {
        var path = Path.Combine(root, folder);
        return Directory.Exists(path)
            ? Directory.EnumerateFiles(path, "*.json", SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal)
            : [];
    }

    private static async Task<T?> ReadAsync<T>(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, ContentJson.Options, cancellationToken);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";

    [LoggerMessage(Level = LogLevel.Information, Message = "Import de contenu : {Levels} niveaux, {Skills} compétences, {Fixed} exercices fixes, {Templates} modèles, {Errors} erreurs.")]
    private static partial void LogImported(ILogger logger, int levels, int skills, int @fixed, int templates, int errors);
}
