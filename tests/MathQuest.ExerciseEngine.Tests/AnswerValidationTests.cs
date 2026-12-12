using MathQuest.ExerciseEngine.Answers;
using MathQuest.ExerciseEngine.Generation;
using MathQuest.ExerciseEngine.Model;
using MathQuest.ExerciseEngine.Numerics;
using MathQuest.ExerciseEngine.Scoring;
using MathQuest.ExerciseEngine.Validation;

namespace MathQuest.ExerciseEngine.Tests;

public class AnswerValidationTests
{
    [Theory]
    [InlineData("12", "12", false)]
    [InlineData(" 3,5 ", "7/2", false)]
    [InlineData("3.5", "7/2", false)]
    [InlineData("1 000", "1000", false)]
    [InlineData("1 000 000,25", "4000001/4", false)]
    [InlineData("−4", "-4", false)]
    [InlineData("+4", "4", false)]
    [InlineData("3/4", "3/4", true)]
    [InlineData("6/8", "3/4", true)]
    [InlineData(",5", "1/2", false)]
    public void Parse_AcceptsChildFriendlyFormats(string input, string expected, bool isFraction)
    {
        Assert.True(AnswerParser.TryParse(input, out var parsed));
        Assert.Equal(Rational.Parse(expected), parsed!.Value);
        Assert.Equal(isFraction, parsed.IsFraction);
    }

    [Theory]
    [InlineData("12 cm", "cm")]
    [InlineData("25 %", "%")]
    [InlineData("4m²", "m²")]
    [InlineData("3,50 €", "€")]
    public void Parse_ExtractsUnit(string input, string unit)
    {
        Assert.True(AnswerParser.TryParse(input, out var parsed));
        Assert.Equal(unit, parsed!.Unit);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1 2")]
    [InlineData("12 34")]
    [InlineData("3/0")]
    [InlineData("1,2,3")]
    [InlineData("1/2/3")]
    public void Parse_RejectsInvalid(string input) =>
        Assert.False(AnswerParser.TryParse(input, out _));

    [Fact]
    public void Parse_RejectsOverlongInput() =>
        Assert.False(AnswerParser.TryParse(new string('1', 500), out _));

    [Fact]
    public void Parse_DetectsNonReducedFraction()
    {
        Assert.True(AnswerParser.TryParse("6/8", out var parsed));
        Assert.False(parsed!.IsReducedFraction);
        Assert.True(AnswerParser.TryParse("3/4", out parsed));
        Assert.True(parsed!.IsReducedFraction);
    }

    [Fact]
    public void Generated_CorrectAnswer_IsAccepted()
    {
        var ex = new ExerciseGenerator().Generate(ExerciseGeneratorTests.MultiplicationTemplate(), 99);
        var result = AnswerValidator.Validate(ex, ex.CorrectAnswerText);
        Assert.Equal(AnswerOutcome.Correct, result.Outcome);
    }

    [Fact]
    public void Generated_CommonError_IsDetectedWithFeedback()
    {
        var template = ExerciseGeneratorTests.MultiplicationTemplate();
        var ex = new ExerciseGenerator().Generate(template, 5);
        var wrong = (ex.Variables["a"] + ex.Variables["b"]).ToFractionString();
        if (ex.Variables["a"] + ex.Variables["b"] == ex.ExpectedAnswer) return; // 2 + 2 = 2 × 2 : cas dégénéré.

        var result = AnswerValidator.Validate(ex, wrong);
        Assert.Equal(AnswerOutcome.Incorrect, result.Outcome);
        Assert.Equal("AddedInsteadOfMultiplied", result.ErrorCode);
        Assert.Contains("multiplier", result.Feedback);
    }

    [Fact]
    public void Generated_InvalidFormat()
    {
        var ex = new ExerciseGenerator().Generate(ExerciseGeneratorTests.MultiplicationTemplate(), 5);
        Assert.Equal(AnswerOutcome.InvalidFormat, AnswerValidator.Validate(ex, "douze").Outcome);
    }

    private static FixedExerciseDefinition FractionMcq() => new()
    {
        Id = "CM2-FRA-001",
        SkillCode = "CM2-FRA-ADD",
        Type = FixedExerciseType.MultipleChoice,
        Question = "Combien font 2/7 + 3/7 ?",
        Choices = { "5/7", "5/14", "6/7", "1/7" },
        CorrectAnswer = "5/7",
        CommonErrors = { new CommonErrorDefinition { Answer = "5/14", ErrorCode = "AddedDenominators", Feedback = "On n'additionne pas les dénominateurs." } },
    };

    [Fact]
    public void Fixed_Mcq_CorrectAndEquivalent()
    {
        var ex = FractionMcq();
        Assert.True(AnswerValidator.Validate(ex, "5/7").IsCorrect);
        Assert.True(AnswerValidator.Validate(ex, "10/14").IsCorrect); // équivalente, simplification non exigée
    }

    [Fact]
    public void Fixed_RequireSimplified_ReturnsNotSimplified()
    {
        var ex = FractionMcq();
        ex.RequireSimplifiedFraction = true;
        Assert.Equal(AnswerOutcome.NotSimplified, AnswerValidator.Validate(ex, "10/14").Outcome);
    }

    [Fact]
    public void Fixed_CommonError_Detected()
    {
        var result = AnswerValidator.Validate(FractionMcq(), "5/14");
        Assert.Equal("AddedDenominators", result.ErrorCode);
    }

    [Fact]
    public void Fixed_Unit_WrongUnitIsReported()
    {
        var ex = new FixedExerciseDefinition { Id = "X", SkillCode = "S", Question = "Périmètre ?", CorrectAnswer = "12", Unit = "cm" };
        Assert.True(AnswerValidator.Validate(ex, "12").IsCorrect);
        Assert.True(AnswerValidator.Validate(ex, "12 cm").IsCorrect);
        Assert.Equal(AnswerOutcome.WrongUnit, AnswerValidator.Validate(ex, "12 m").Outcome);
    }

    [Theory]
    [InlineData("Vrai", true)]
    [InlineData("vrai", true)]
    [InlineData("FAUX", false)]
    [InlineData("oui", true)]
    public void Fixed_TrueFalse(string answer, bool correct)
    {
        var ex = new FixedExerciseDefinition { Id = "X", SkillCode = "S", Question = "7 est pair.", Type = FixedExerciseType.TrueFalse, CorrectAnswer = "Vrai" };
        Assert.Equal(correct, AnswerValidator.Validate(ex, answer).IsCorrect);
    }

    [Fact]
    public void Fixed_Text_IgnoresCaseAccentsAndSpaces()
    {
        var ex = new FixedExerciseDefinition
        {
            Id = "X",
            SkillCode = "S",
            Type = FixedExerciseType.Text,
            Question = "Comment s'appelle un polygone à 4 côtés égaux et 4 angles droits ?",
            CorrectAnswer = "Carré",
            AcceptedAnswers = { "un carré" },
        };
        Assert.True(AnswerValidator.Validate(ex, "  CARRE ").IsCorrect);
        Assert.True(AnswerValidator.Validate(ex, "un   carré").IsCorrect);
        Assert.False(AnswerValidator.Validate(ex, "rectangle").IsCorrect);
    }

    [Fact]
    public void ContentValidator_FixedMcq_Valid() =>
        Assert.Empty(ContentValidator.ValidateFixedExercise(FractionMcq()));

    [Fact]
    public void ContentValidator_FixedMcq_TwoCorrectChoices_Detected()
    {
        var ex = FractionMcq();
        ex.Choices[1] = "10/14";
        Assert.NotEmpty(ContentValidator.ValidateFixedExercise(ex));
    }

    [Theory]
    [InlineData(20, true, 1, false, 20)]
    [InlineData(20, true, 2, false, 12)]
    [InlineData(20, true, 3, false, 6)]
    [InlineData(20, true, 1, true, 15)]
    [InlineData(20, false, 1, false, 0)]
    [InlineData(1, true, 5, true, 1)]
    public void Experience_IsNonPunitive(int baseXp, bool correct, int attempt, bool hint, int expected) =>
        Assert.Equal(expected, ExperienceCalculator.Calculate(baseXp, correct, attempt, hint));

    [Fact]
    public void Experience_InvalidAttempt_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ExperienceCalculator.Calculate(10, true, 0, false));
}
