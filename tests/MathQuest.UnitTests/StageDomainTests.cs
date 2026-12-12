using MathQuest.Domain.Common;
using MathQuest.Domain.Gaming;

namespace MathQuest.UnitTests;

public sealed class StageDomainTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(5, 0, 5, 100, 3)]
    [InlineData(4, 1, 5, 90, 3)]
    [InlineData(4, 0, 5, 80, 2)]
    [InlineData(3, 1, 5, 70, 2)]
    [InlineData(2, 1, 5, 50, 1)]
    [InlineData(0, 5, 5, 50, 1)]
    [InlineData(2, 0, 5, 40, 0)]
    [InlineData(0, 0, 5, 0, 0)]
    [InlineData(2, 0, 7, 28, 0)]
    public void Scoring_GivesHalfAPointOnSecondTry(int firstTry, int secondTry, int count, int expectedScore, int expectedStars)
    {
        var score = StageScoring.ScorePercent(firstTry, secondTry, count);
        Assert.Equal(expectedScore, score);
        Assert.Equal(expectedStars, StageScoring.Stars(score));
    }

    [Theory]
    [InlineData(-1, 0, 5)]
    [InlineData(3, 3, 5)]
    [InlineData(0, 0, 0)]
    public void Scoring_RejectsInconsistentResults(int firstTry, int secondTry, int count) =>
        Assert.Throws<DomainException>(() => StageScoring.ScorePercent(firstTry, secondTry, count));

    [Fact]
    public void Progress_KeepsTheBestResult_AndOnlyRewardsNewStars()
    {
        var progress = ChildStageProgress.Start(Guid.NewGuid(), "CE2-S1");
        Assert.False(progress.IsPassed);

        Assert.Equal(0, progress.RegisterCompletion(0, 40, Now));
        Assert.False(progress.IsPassed);
        Assert.Null(progress.FirstPassedAtUtc);

        Assert.Equal(2, progress.RegisterCompletion(2, 80, Now.AddMinutes(5)));
        Assert.True(progress.IsPassed);
        Assert.Equal(Now.AddMinutes(5), progress.FirstPassedAtUtc);

        // Une moins bonne partie ne fait rien perdre.
        Assert.Equal(0, progress.RegisterCompletion(1, 50, Now.AddMinutes(10)));
        Assert.Equal(2, progress.BestStars);
        Assert.Equal(80, progress.BestScorePercent);

        Assert.Equal(1, progress.RegisterCompletion(3, 100, Now.AddMinutes(15)));
        Assert.Equal(3, progress.BestStars);
        Assert.Equal(4, progress.CompletedCount);
        Assert.Equal(Now.AddMinutes(5), progress.FirstPassedAtUtc);
    }

    [Fact]
    public void Run_NeverLosesExperience_AndCompletesOnce()
    {
        var run = StageRun.Start(Guid.NewGuid(), "CE2-S1", "[]", 5, Now);
        run.AddExperience(20);
        Assert.Throws<DomainException>(() => run.AddExperience(-5));
        Assert.Equal(20, run.ExperienceEarned);

        run.Complete(2, 80, Now.AddMinutes(3));
        Assert.True(run.IsCompleted);
        Assert.Throws<DomainException>(() => run.Complete(3, 100, Now.AddMinutes(4)));
    }

    [Fact]
    public void Run_RequiresAChildAndQuestions()
    {
        Assert.Throws<DomainException>(() => StageRun.Start(Guid.Empty, "CE2-S1", "[]", 5, Now));
        Assert.Throws<DomainException>(() => StageRun.Start(Guid.NewGuid(), "CE2-S1", "[]", 0, Now));
    }
}
