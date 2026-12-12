using System.Text.Json;
using MathQuest.Domain.Accounts;
using MathQuest.Domain.Billing;
using MathQuest.Domain.Common;
using MathQuest.Domain.Education;
using MathQuest.Domain.Progress;

namespace MathQuest.UnitTests;

public class ChildProfileTests
{
    private static readonly Guid Parent = Guid.CreateVersion7();

    [Theory]
    [InlineData("Léa")]
    [InlineData("Super-Tom 2")]
    [InlineData("N'Golo")]
    public void Create_AcceptsPseudonyms(string name)
    {
        var child = ChildProfile.Create(Parent, $"  {name}  ", "CE2", "fox-3");
        Assert.Equal(name, child.DisplayName);
        Assert.Equal(0, child.TotalExperience);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("Un pseudonyme bien trop long")]
    [InlineData("lea@exemple.fr")]
    [InlineData("Tom 0612345678")]
    [InlineData("<script>")]
    [InlineData("-Tom")]
    public void Create_RejectsInvalidOrContactLikeNames(string name) =>
        Assert.Throws<DomainException>(() => ChildProfile.Create(Parent, name, "CE2", "fox-3"));

    [Theory]
    [InlineData("")]
    [InlineData("Fox 3")]
    [InlineData("https://x")]
    public void Create_RejectsInvalidAvatarCodes(string avatar) =>
        Assert.Throws<DomainException>(() => ChildProfile.Create(Parent, "Léa", "CE2", avatar));

    [Fact]
    public void Create_RequiresParent() =>
        Assert.Throws<DomainException>(() => ChildProfile.Create(Guid.Empty, "Léa", "CE2", "fox-3"));

    [Fact]
    public void Experience_IsNeverRemoved()
    {
        var child = ChildProfile.Create(Parent, "Léa", "CE2", "fox-3");
        child.AddExperience(10);
        child.AddExperience(0);
        Assert.Equal(10, child.TotalExperience);
        Assert.Throws<DomainException>(() => child.AddExperience(-1));
    }
}

public class ConsentAndProgressTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Consent_Withdrawal_IsDatedAndKept()
    {
        var consent = ConsentRecord.Give(Guid.CreateVersion7(), ConsentType.ChildDataProcessing, "2026-12", Now);
        Assert.True(consent.IsActive);
        consent.Withdraw(Now.AddDays(3));
        consent.Withdraw(Now.AddDays(5));
        Assert.False(consent.IsActive);
        Assert.Equal(Now.AddDays(3), consent.WithdrawnAtUtc);
    }

    [Fact]
    public void SkillProgress_ComputesSuccessRate()
    {
        var progress = SkillProgress.Start(Guid.CreateVersion7(), "CE2-NC-TABLES");
        Assert.Equal(0, progress.SuccessRatePercent);
        progress.Register(true, 10, Now);
        progress.Register(false, 0, Now);
        progress.Register(true, 6, Now.AddMinutes(1));
        Assert.Equal(3, progress.AttemptCount);
        Assert.Equal(2, progress.CorrectCount);
        Assert.Equal(67, progress.SuccessRatePercent);
        Assert.Equal(16, progress.ExperienceEarned);
        Assert.Equal(Now.AddMinutes(1), progress.LastPracticedAtUtc);
        Assert.Throws<DomainException>(() => progress.Register(true, -5, Now));
    }

    [Fact]
    public void Attempt_RefusesNegativeExperience() =>
        Assert.Throws<DomainException>(() => ExerciseAttempt.Record(Guid.CreateVersion7(), "X", "S", 1, 1, "Correct", true, false, -1, Now));
}

public class SubscriptionTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(SubscriptionStatus.Active, 1, true)]
    [InlineData(SubscriptionStatus.GracePeriod, 1, true)]
    [InlineData(SubscriptionStatus.Active, -1, false)]
    [InlineData(SubscriptionStatus.Expired, 1, false)]
    [InlineData(SubscriptionStatus.Revoked, 30, false)]
    public void GrantsAccess_DependsOnStatusAndExpiry(SubscriptionStatus status, int daysLeft, bool expected)
    {
        var subscription = Subscription.Create(Guid.CreateVersion7(), StoreKind.AppStore, "mathquest.premium.monthly", "tx-1", isSandbox: true);
        subscription.ApplyVerification("mathquest.premium.monthly", status, Now.AddDays(daysLeft), Now);
        Assert.Equal(expected, subscription.GrantsAccessAt(Now));
    }

    [Fact]
    public void Create_ValidatesIdentifiers()
    {
        Assert.Throws<DomainException>(() => Subscription.Create(Guid.Empty, StoreKind.GooglePlay, "p", "t", false));
        Assert.Throws<DomainException>(() => Subscription.Create(Guid.CreateVersion7(), StoreKind.GooglePlay, "", "t", false));
        Assert.Throws<DomainException>(() => Subscription.Create(Guid.CreateVersion7(), StoreKind.GooglePlay, "p", " ", false));
    }
}

public class AccessTierContentTests
{
    [Fact]
    public void Exercise_IsPremiumUnlessDeclaredFree()
    {
        var exercise = new ExerciseContent { Code = "X", Title = "X", ExerciseType = "Numeric", LanguageCode = "fr-FR", DefinitionJson = "{}" };
        Assert.Equal(AccessTier.Premium, exercise.AccessTier);
    }

    /// <summary>Chaque niveau propose au moins un modèle et un exercice fixe gratuits.</summary>
    [Theory]
    [InlineData("Templates", "templates")]
    [InlineData("Exercises", "exercises")]
    public void EveryLevel_HasFreeContent(string folder, string arrayProperty)
    {
        var files = Directory.GetFiles(Path.Combine(TestPaths.ContentRoot, folder), "*.json");
        Assert.Equal(9, files.Length);
        foreach (var file in files)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var tiers = document.RootElement.GetProperty(arrayProperty).EnumerateArray()
                .Select(e => e.TryGetProperty("accessTier", out var tier) ? tier.GetString() : "Premium")
                .ToList();
            Assert.All(tiers, t => Assert.Contains(t, new[] { "Free", "Premium" }));
            Assert.True(tiers.Contains("Free"), $"{Path.GetFileName(file)} : aucun contenu gratuit.");
            Assert.True(tiers.Contains("Premium"), $"{Path.GetFileName(file)} : aucun contenu Premium.");
        }
    }
}
