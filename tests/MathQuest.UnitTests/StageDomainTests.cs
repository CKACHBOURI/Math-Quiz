using MathQuest.Domain.Common;
using MathQuest.Domain.Gaming;

namespace MathQuest.UnitTests;

public sealed class StageDomainTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(5, 5, 100, 5)]
    [InlineData(4, 5, 80, 4)]
    [InlineData(1, 5, 20, 1)]
    [InlineData(0, 5, 0, 0)]
    [InlineData(3, 3, 100, 5)]
    [InlineData(2, 3, 66, 3)]
    [InlineData(1, 3, 33, 2)]
    [InlineData(1, 6, 16, 1)]
    [InlineData(3, 6, 50, 3)]
    [InlineData(5, 6, 83, 4)]
    [InlineData(1, 8, 12, 1)]
    public void Scoring_GivesUpToFiveStars_InProportionToCorrectAnswers(int correct, int count, int expectedScore, int expectedStars)
    {
        Assert.Equal(expectedScore, StageScoring.ScorePercent(correct, count));
        Assert.Equal(expectedStars, StageScoring.Stars(correct, count));
    }

    [Fact]
    public void Points_AreRecoveredExactlyFromTheStoredPercentage()
    {
        for (var count = 1; count <= 15; count++)
        {
            for (var correct = 0; correct <= count; correct++)
            {
                Assert.Equal(correct, StageScoring.Points(StageScoring.ScorePercent(correct, count), count));
            }
        }
    }

    [Theory]
    [InlineData(-1, 5)]
    [InlineData(6, 5)]
    [InlineData(0, 0)]
    public void Scoring_RejectsInconsistentResults(int correct, int count)
    {
        Assert.Throws<DomainException>(() => StageScoring.ScorePercent(correct, count));
        Assert.Throws<DomainException>(() => StageScoring.Stars(correct, count));
    }

    [Fact]
    public void Progress_AndRun_AcceptFiveStars_ButNotMore()
    {
        var progress = ChildStageProgress.Start(Guid.NewGuid(), "CE2-S1");
        Assert.Equal(5, progress.RegisterCompletion(5, 100, Now));
        Assert.Throws<DomainException>(() => progress.RegisterCompletion(6, 100, Now));
        var run = StageRun.Start(Guid.NewGuid(), "CE2-S1", "[]", 5, Now);
        Assert.Throws<DomainException>(() => run.Complete(6, 100, Now));
        run.Complete(5, 100, Now);
        Assert.Equal(5, run.Stars);
    }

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
    public void Progress_Restore_KeepsSavedResult_AndRejectsInvalidValues()
    {
        var progress = ChildStageProgress.Restore(Guid.NewGuid(), "CE2-S1", 4, 80, 3, Now);
        Assert.True(progress.IsPassed);
        Assert.Equal(4, progress.BestStars);
        Assert.Equal(3, progress.CompletedCount);
        Assert.Equal(Now, progress.FirstPassedAtUtc);
        Assert.Equal(1, progress.RegisterCompletion(5, 100, Now.AddMinutes(1))); // seule l'étoile en plus compte

        Assert.Null(ChildStageProgress.Restore(Guid.NewGuid(), "CE2-S2", 0, 20, 1, Now).FirstPassedAtUtc);
        Assert.Throws<DomainException>(() => ChildStageProgress.Restore(Guid.NewGuid(), "CE2-S1", 6, 80, 1, Now));
        Assert.Throws<DomainException>(() => ChildStageProgress.Restore(Guid.NewGuid(), "CE2-S1", 3, 101, 1, Now));
        Assert.Throws<DomainException>(() => ChildStageProgress.Restore(Guid.NewGuid(), "CE2-S1", 3, 80, -1, Now));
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
