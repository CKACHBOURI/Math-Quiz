using System.Text.Json;
using MathQuiz.Application.Common;
using MathQuiz.Application.Content;
using MathQuiz.Domain.Common;
using MathQuiz.Domain.Education;
using MathQuiz.ExerciseEngine.Generation;
using MathQuiz.ExerciseEngine.Model;
using MathQuiz.ExerciseEngine.Validation;

namespace MathQuiz.UnitTests;

public class ContentStatusTests
{
    private static ExerciseContent NewExercise(ContentStatus status)
    {
        var e = new ExerciseContent { Code = "X", Title = "X", ExerciseType = "Numeric", LanguageCode = "fr-FR", DefinitionJson = "{}" };
        e.SetImportedStatus(status);
        return e;
    }

    [Fact]
    public void Workflow_GeneratedToPublished_RequiresHumanValidation()
    {
        var exercise = NewExercise(ContentStatus.Generated);
        var now = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);

        // Un contenu généré par IA ne peut jamais être publié directement.
        Assert.Throws<DomainException>(() => exercise.ChangeStatus(ContentStatus.Published, now));
        Assert.Throws<DomainException>(() => exercise.ChangeStatus(ContentStatus.Validated, now));

        exercise.ChangeStatus(ContentStatus.PendingValidation, now);
        exercise.ChangeStatus(ContentStatus.Validated, now);
        exercise.ChangeStatus(ContentStatus.Published, now);
        Assert.Equal(ContentStatus.Published, exercise.Status);
        Assert.Equal(now, exercise.PublishedAtUtc);
    }

    [Theory]
    [InlineData(ContentStatus.Validated)]
    [InlineData(ContentStatus.Published)]
    public void Import_CannotSetHumanValidatedStatuses(ContentStatus status) =>
        Assert.Throws<DomainException>(() => NewExercise(status));

    [Theory]
    [InlineData(ContentStatus.Draft, ContentStatus.Published, false)]
    [InlineData(ContentStatus.PendingValidation, ContentStatus.Published, false)]
    [InlineData(ContentStatus.Rejected, ContentStatus.Published, false)]
    [InlineData(ContentStatus.Validated, ContentStatus.Published, true)]
    [InlineData(ContentStatus.Published, ContentStatus.Archived, true)]
    [InlineData(ContentStatus.Archived, ContentStatus.Published, false)]
    public void CanTransition(ContentStatus from, ContentStatus to, bool expected) =>
        Assert.Equal(expected, ExerciseContent.CanTransition(from, to));
}

public class PagingTests
{
    [Theory]
    [InlineData(null, null, 1, 20)]
    [InlineData(0, 0, 1, 1)]
    [InlineData(-5, 1000, 1, 100)]
    [InlineData(3, 10, 3, 10)]
    public void Normalize(int? page, int? size, int expectedPage, int expectedSize)
    {
        var paging = Paging.Normalize(page, size);
        Assert.Equal(expectedPage, paging.Page);
        Assert.Equal(expectedSize, paging.PageSize);
    }

    [Fact]
    public void ProductionVisibility_OnlyPublished() =>
        Assert.Equal([ContentStatus.Published], new ContentOptions { IncludeUnpublished = false }.VisibleStatuses);
}

/// <summary>
/// Tests pédagogiques automatisés sur la base documentaire réelle (dossier content/) :
/// exactitude mathématique, cohérence des identifiants et des niveaux, validité des QCM.
/// </summary>
public class ContentFilesTests
{
    private static readonly string[] Levels = ["CP", "CE1", "CE2", "CM1", "CM2", "6E", "5E", "4E", "3E"];

    private static IEnumerable<(string File, JsonElement Item)> Items(string folder, string property)
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(TestPaths.ContentRoot, folder), "*.json"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var item in doc.RootElement.GetProperty(property).EnumerateArray())
            {
                yield return (Path.GetFileName(file), item.Clone());
            }
        }
    }

    public static TheoryData<string> TemplateIds() => new(Items("Templates", "templates").Select(i => i.Item.GetProperty("id").GetString()!));

    /// <summary>Lus une seule fois : 280 modèles relus à chaque tirage prendraient plusieurs minutes.</summary>
    private static readonly Lazy<Dictionary<string, ExerciseTemplateDefinition>> Templates = new(() =>
        Items("Templates", "templates").Select(i => i.Item.Deserialize<ExerciseTemplateDefinition>(ContentJson.Options)!).ToDictionary(t => t.Id));

    private static ExerciseTemplateDefinition Template(string id) => Templates.Value[id];

    [Theory]
    [MemberData(nameof(TemplateIds))]
    public void Template_IsMathematicallyValid_On500Seeds(string id) =>
        Assert.Empty(ContentValidator.ValidateTemplate(Template(id), sampleSize: 500));

    [Theory]
    [MemberData(nameof(TemplateIds))]
    public void Template_RenderedTextsHaveNoLeftoverPlaceholders(string id)
    {
        var generator = new ExerciseGenerator();
        for (var seed = 0; seed < 50; seed++)
        {
            var exercise = generator.Generate(Template(id), seed);
            foreach (var text in new[] { exercise.Question, exercise.Hint, exercise.Explanation })
            {
                Assert.DoesNotContain("{", text, StringComparison.Ordinal);
                Assert.DoesNotContain("}", text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void FixedExercises_AreValid()
    {
        var errors = Items("Exercises", "exercises")
            .SelectMany(i =>
            {
                var definition = i.Item.Deserialize<FixedExerciseDefinition>(ContentJson.Options)!;
                return ContentValidator.ValidateFixedExercise(definition).Select(e => $"{i.File}/{definition.Id}: {e}");
            })
            .ToList();
        Assert.Empty(errors);
    }

    [Theory]
    [MemberData(nameof(TemplateIds))]
    public void Template_IsMultipleChoice_WithFourDistinctReadableChoices(string id)
    {
        // Base entièrement en QCM (ADR-0027) : aucune saisie libre, quatre choix écrits dans la même famille de nombres.
        var template = Template(id);
        Assert.Equal(PresentationMode.MultipleChoice, template.Presentation);
        var beforeNegatives = template.SchoolLevel is "CP" or "CE1" or "CE2" or "CM1" or "CM2" or "6E";
        var generator = new ExerciseGenerator();
        for (var seed = 0; seed < 200; seed++)
        {
            var exercise = generator.Generate(template, seed);
            Assert.Equal(4, exercise.Choices.Count);
            Assert.Equal(4, exercise.Choices.Distinct().Count());
            Assert.Contains(exercise.CorrectAnswerText, exercise.Choices);
            if (beforeNegatives) Assert.DoesNotContain(exercise.Choices, c => c.StartsWith('-'));
            if (template.AnswerFormat != AnswerFormat.Fraction) Assert.DoesNotContain(exercise.Choices, c => c.Contains('/'));
            if (template.SchoolLevel is "CP" or "CE1" or "CE2") Assert.DoesNotContain(exercise.Choices, c => c.Contains(','));
        }
    }

    [Fact]
    public void FixedExercises_AreMultipleChoice_WithFourChoices()
    {
        var wrong = Items("Exercises", "exercises")
            .Select(i => i.Item.Deserialize<FixedExerciseDefinition>(ContentJson.Options)!)
            .Where(e => e.Type != FixedExerciseType.MultipleChoice || e.Choices.Distinct().Count() != 4 || !e.Choices.Contains(e.CorrectAnswer))
            .Select(e => e.Id);
        Assert.Empty(wrong);
    }

    [Fact]
    public void EveryExercise_IsPlayedInAStage()
    {
        var played = Directory.EnumerateFiles(Path.Combine(TestPaths.ContentRoot, "Worlds"), "*.json")
            .SelectMany(f => JsonSerializer.Deserialize<WorldFile>(File.ReadAllText(f), ContentJson.Options)!.Stages)
            .SelectMany(s => s.Rounds).Select(r => r.Exercise).ToHashSet();
        var all = Items("Exercises", "exercises").Concat(Items("Templates", "templates")).Select(i => i.Item.GetProperty("id").GetString()!);
        var neverPlayed = all.Except(played).ToList();
        Assert.Empty(neverPlayed);
    }

    [Fact]
    public void Identifiers_AreUniqueAndPrefixedByLevel()
    {
        var all = Items("Exercises", "exercises").Concat(Items("Templates", "templates")).Select(i => i.Item).ToList();
        var ids = all.Select(i => i.GetProperty("id").GetString()!).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        foreach (var item in all)
        {
            var id = item.GetProperty("id").GetString()!;
            var level = item.GetProperty("schoolLevel").GetString()!;
            Assert.StartsWith(level + "-", id, StringComparison.Ordinal);
            Assert.StartsWith(level + "-", item.GetProperty("skillCode").GetString()!, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryLevel_HasSkillsTemplatesAndFixedExercises()
    {
        var skillLevels = Directory.EnumerateFiles(Path.Combine(TestPaths.ContentRoot, "Skills"), "*.json")
            .Select(f => JsonSerializer.Deserialize<SkillsFile>(File.ReadAllText(f), ContentJson.Options)!.SchoolLevel)
            .ToHashSet();
        var templateLevels = Items("Templates", "templates").Select(i => i.Item.GetProperty("schoolLevel").GetString()).ToHashSet();
        var fixedLevels = Items("Exercises", "exercises").Select(i => i.Item.GetProperty("schoolLevel").GetString()).ToHashSet();
        foreach (var level in Levels)
        {
            Assert.Contains(level, skillLevels);
            Assert.Contains(level, templateLevels);
            Assert.Contains(level, fixedLevels);
        }
    }

    [Fact]
    public void InitialContent_IsNeverMarkedAsHumanValidated()
    {
        // La conformité au programme et la validation pédagogique doivent être faites par des relecteurs humains.
        var statuses = Items("Exercises", "exercises").Concat(Items("Templates", "templates"))
            .Select(i => i.Item.GetProperty("status").GetString());
        Assert.All(statuses, s => Assert.Equal("PendingValidation", s));

        var verified = Directory.EnumerateFiles(Path.Combine(TestPaths.ContentRoot, "Skills"), "*.json")
            .SelectMany(f => JsonSerializer.Deserialize<SkillsFile>(File.ReadAllText(f), ContentJson.Options)!.Chapters)
            .SelectMany(c => c.Skills)
            .Where(s => s.ReferenceVerified);
        Assert.Empty(verified);
    }
}
