using MathQuest.ExerciseEngine.Answers;
using MathQuest.ExerciseEngine.Generation;
using MathQuest.ExerciseEngine.Model;
using MathQuest.ExerciseEngine.Numerics;
using MathQuest.ExerciseEngine.Randomness;
using MathQuest.ExerciseEngine.Validation;

namespace MathQuest.ExerciseEngine.Tests;

public class ExerciseGeneratorTests
{
    private readonly ExerciseGenerator _generator = new();

    internal static ExerciseTemplateDefinition MultiplicationTemplate() => new()
    {
        Id = "CE2-MUL-001",
        SkillCode = "CE2-CALC-TABLES",
        SchoolLevel = "CE2",
        Question = "{a} × {b} = ?",
        Variables =
        {
            new VariableDefinition { Name = "a", Min = 2, Max = 10 },
            new VariableDefinition { Name = "b", Min = 2, Max = 10 },
        },
        Solution = "a * b",
        AnswerFormat = AnswerFormat.Integer,
        Distractors =
        {
            new DistractorDefinition { Expression = "a + b", ErrorCode = "AddedInsteadOfMultiplied", Feedback = "Attention : il faut multiplier, pas additionner." },
            new DistractorDefinition { Expression = "a * b + a", ErrorCode = "TableOffByOne" },
        },
        Hint = "Récite la table de {a}.",
        Explanation = "{a} × {b} = {answer}",
    };

    [Fact]
    public void Generate_IsDeterministicForSameSeed()
    {
        var template = MultiplicationTemplate();
        var first = _generator.Generate(template, 12345);
        var second = _generator.Generate(template, 12345);
        Assert.Equal(first.Question, second.Question);
        Assert.Equal(first.CorrectAnswerText, second.CorrectAnswerText);
    }

    [Fact]
    public void Generate_KnownSeed_ProducesStableOutput()
    {
        // Garde-fou de non-régression : la séquence SplitMix64 ne doit jamais changer,
        // sinon les exercices déjà joués hors ligne ne seraient plus vérifiables côté serveur.
        // Valeur de référence publiée de SplitMix64 pour l'état initial 0.
        var random = new DeterministicRandom(0);
        Assert.Equal(0xE220A8397B1DCDAFUL, random.NextUInt64());
    }

    [Fact]
    public void Generate_DifferentSeeds_ProduceVariety()
    {
        var template = MultiplicationTemplate();
        var questions = Enumerable.Range(1, 50).Select(s => _generator.Generate(template, s).Question).Distinct().Count();
        Assert.True(questions > 20, $"Seulement {questions} énoncés distincts sur 50 seeds.");
    }

    [Fact]
    public void Generate_FillsVariablesInCommonErrorFeedback()
    {
        // Régression : « Recompte en partant de {a}. » était affiché tel quel à l'enfant.
        var template = MultiplicationTemplate();
        template.Distractors.Add(new DistractorDefinition { Expression = "a * b - 1", ErrorCode = "CountingOffByOne", Feedback = "Recompte : {a} fois {b}." });
        for (var seed = 0; seed < 50; seed++)
        {
            var ex = _generator.Generate(template, seed);
            // Absent quand sa valeur coïncide avec une autre erreur connue (doublons écartés) : on vérifie s'il est là.
            var offByOne = ex.KnownWrongAnswers.SingleOrDefault(w => w.ErrorCode == "CountingOffByOne");
            if (offByOne is not null) Assert.Equal($"Recompte : {ex.Variables["a"]} fois {ex.Variables["b"]}.", offByOne.Feedback);
            Assert.All(ex.KnownWrongAnswers, w => Assert.DoesNotContain("{", w.Feedback ?? string.Empty, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Generate_RespectsRangesAndComputesSolution()
    {
        var template = MultiplicationTemplate();
        for (var seed = 0; seed < 200; seed++)
        {
            var ex = _generator.Generate(template, seed);
            var a = ex.Variables["a"];
            var b = ex.Variables["b"];
            Assert.True(a >= 2 && a <= 10);
            Assert.True(b >= 2 && b <= 10);
            Assert.Equal(a * b, ex.ExpectedAnswer);
            Assert.Equal($"{a} × {b} = ?", ex.Question);
            Assert.Equal($"{a} × {b} = {a * b}", ex.Explanation);
        }
    }

    [Fact]
    public void Generate_AppliesConstraintsAndExclusions()
    {
        var template = new ExerciseTemplateDefinition
        {
            Id = "T",
            SkillCode = "S",
            Question = "{a} - {b}",
            Variables =
            {
                new VariableDefinition { Name = "a", Min = 1, Max = 20, Exclude = new List<decimal> { 10 } },
                new VariableDefinition { Name = "b", Min = 1, Max = 20 },
            },
            Constraints = { "a > b", "a - b != 5" },
            Solution = "a - b",
        };

        for (var seed = 0; seed < 300; seed++)
        {
            var ex = _generator.Generate(template, seed);
            Assert.NotEqual((Rational)10, ex.Variables["a"]);
            Assert.True(ex.Variables["a"] > ex.Variables["b"]);
            Assert.NotEqual((Rational)5, ex.ExpectedAnswer);
        }
    }

    [Fact]
    public void Generate_DecimalStepsAndDerivedVariables()
    {
        var template = new ExerciseTemplateDefinition
        {
            Id = "T",
            SkillCode = "S",
            Question = "{a} + {b}",
            Variables =
            {
                new VariableDefinition { Name = "a", Min = 0.1m, Max = 0.9m, Step = 0.1m },
                new VariableDefinition { Name = "b", Expression = "a * 2" },
            },
            Solution = "a + b",
            AnswerFormat = AnswerFormat.Decimal,
        };

        var ex = _generator.Generate(template, 7);
        Assert.Equal(ex.Variables["a"] * 3, ex.ExpectedAnswer);
        Assert.Contains(",", ex.Question);
    }

    [Fact]
    public void Generate_ValuesList()
    {
        var template = new ExerciseTemplateDefinition
        {
            Id = "T",
            SkillCode = "S",
            Question = "{d}",
            Variables = { new VariableDefinition { Name = "d", Values = new List<decimal> { 2, 4, 8 } } },
            Solution = "d",
        };

        var values = Enumerable.Range(0, 100).Select(s => _generator.Generate(template, s).ExpectedAnswer).Distinct().ToList();
        Assert.All(values, v => Assert.Contains(v, new Rational[] { 2, 4, 8 }));
        Assert.Equal(3, values.Count);
    }

    [Fact]
    public void Generate_UnsatisfiableConstraints_Throws()
    {
        var template = MultiplicationTemplate();
        template.Constraints.Add("a > 100");
        Assert.Throws<TemplateGenerationException>(() => _generator.Generate(template, 1));
    }

    [Fact]
    public void Generate_InvalidExpression_Throws()
    {
        var template = MultiplicationTemplate();
        template.Solution = "a *";
        Assert.Throws<TemplateGenerationException>(() => _generator.Generate(template, 1));
    }

    [Fact]
    public void Generate_MultipleChoice_ContainsCorrectAnswerOnce()
    {
        var template = MultiplicationTemplate();
        template.Presentation = PresentationMode.MultipleChoice;
        template.ChoiceCount = 4;
        for (var seed = 0; seed < 100; seed++)
        {
            var ex = _generator.Generate(template, seed);
            Assert.Equal(4, ex.Choices.Count);
            Assert.Single(ex.Choices, c => c == ex.CorrectAnswerText);
            Assert.Equal(ex.Choices.Count, ex.Choices.Distinct().Count());
        }
    }

    [Fact]
    public void Generate_FractionAnswer_IsIrreducible()
    {
        var template = new ExerciseTemplateDefinition
        {
            Id = "T",
            SkillCode = "S",
            Question = "{a}/{d} + {b}/{d}",
            Variables =
            {
                new VariableDefinition { Name = "d", Values = new List<decimal> { 4, 6, 8 } },
                new VariableDefinition { Name = "a", Min = 1, Max = 3 },
                new VariableDefinition { Name = "b", Min = 1, Max = 3 },
            },
            Solution = "(a + b) / d",
            AnswerFormat = AnswerFormat.Fraction,
            RequireSimplifiedFraction = true,
        };

        var ex = _generator.Generate(template, 3);
        Assert.Equal(ex.ExpectedAnswer.ToFractionString(), ex.CorrectAnswerText);
    }

    [Fact]
    public void Generate_RoundedDecimalAnswer()
    {
        var template = new ExerciseTemplateDefinition
        {
            Id = "T",
            SkillCode = "S",
            Question = "{a} ÷ 3 arrondi au centième",
            Variables = { new VariableDefinition { Name = "a", Values = new List<decimal> { 10 } } },
            Solution = "a / 3",
            AnswerFormat = AnswerFormat.Decimal,
            DecimalPlaces = 2,
        };

        var ex = _generator.Generate(template, 1);
        Assert.Equal("3,33", ex.CorrectAnswerText);
        Assert.True(AnswerValidator.Validate(ex, "3,33").IsCorrect);
        Assert.True(AnswerValidator.Validate(ex, "3.33").IsCorrect);
        Assert.False(AnswerValidator.Validate(ex, "3,3").IsCorrect);
    }

    [Fact]
    public void ContentValidator_AcceptsValidTemplate() =>
        Assert.Empty(ContentValidator.ValidateTemplate(MultiplicationTemplate()));

    [Fact]
    public void ContentValidator_DetectsUndeclaredVariable()
    {
        var template = MultiplicationTemplate();
        template.Solution = "a * c";
        Assert.Contains(ContentValidator.ValidateTemplate(template), e => e.Contains("'c'"));
    }

    [Fact]
    public void ContentValidator_DetectsForwardReference()
    {
        var template = MultiplicationTemplate();
        template.Variables.Insert(0, new VariableDefinition { Name = "p", Expression = "a * 2" });
        Assert.NotEmpty(ContentValidator.ValidateTemplate(template));
    }

    [Fact]
    public void ContentValidator_DetectsDuplicateVariable()
    {
        var template = MultiplicationTemplate();
        template.Variables.Add(new VariableDefinition { Name = "a", Min = 1, Max = 2 });
        Assert.Contains(ContentValidator.ValidateTemplate(template), e => e.Contains("deux fois"));
    }

    [Fact]
    public void ContentValidator_DetectsUnknownPlaceholder()
    {
        var template = MultiplicationTemplate();
        template.Question = "{a} × {z}";
        Assert.NotEmpty(ContentValidator.ValidateTemplate(template, sampleSize: 3));
    }
}
