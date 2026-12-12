using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using MathQuest.Contracts;

namespace MathQuest.IntegrationTests;

/// <summary>Carte des mondes, parties de stages, étoiles, déverrouillage et progression enregistrée.</summary>
public sealed partial class StageTests(AccountsApiFactory factory) : IClassFixture<AccountsApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Map_ShowsNineWorlds_FirstStageOpen_AndPremiumStagesLocked()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");

        var worlds = await GetWorldsAsync(client, child.Id);

        Assert.Equal(9, worlds.Count);
        Assert.All(worlds, w => Assert.Equal(4, w.Stages.Count));
        var ce2 = Assert.Single(worlds, w => w.IsRecommended);
        Assert.Equal("CE2", ce2.SchoolLevel);
        Assert.Equal(12, ce2.MaxStars);
        Assert.Equal(0, ce2.EarnedStars);

        Assert.False(ce2.Stages[0].Locked);
        Assert.Equal("Free", ce2.Stages[0].AccessTier);
        Assert.Equal("previous-stage", ce2.Stages[1].LockReason);
        Assert.Equal("Premium", ce2.Stages[2].AccessTier);
        Assert.Equal("premium", ce2.Stages[2].LockReason);
        Assert.True(ce2.Stages[3].IsChallenge);
    }

    [Fact]
    public async Task PerfectRun_GivesThreeStars_UnlocksNextStage_AndIsRecorded()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");

        var run = await StartAsync(client, child.Id, "CE2-S1");
        Assert.Equal(5, run.QuestionCount);
        Assert.Equal(5, run.Questions.Count);

        StageAnswerResultDto? last = null;
        for (var i = 0; i < run.QuestionCount; i++)
        {
            last = await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(i, CorrectAnswer(run.Questions[i])));
            Assert.True(last.Result.Answer.IsCorrect, run.Questions[i].Question);
            Assert.True(last.QuestionFinished);
            Assert.Equal(i == run.QuestionCount - 1, last.Completion is not null);
        }

        var completion = last!.Completion!;
        Assert.Equal(3, completion.Stars);
        Assert.Equal(100, completion.ScorePercent);
        Assert.Equal(3, completion.NewStars);
        Assert.Equal(30, completion.BonusExperience);
        Assert.Equal("CE2-S2", completion.NextStageCode);
        Assert.True(completion.NextStageUnlocked);
        Assert.Equal(completion.ExperienceEarned, completion.TotalExperience);

        var ce2 = (await GetWorldsAsync(client, child.Id)).Single(w => w.SchoolLevel == "CE2");
        Assert.Equal(3, ce2.Stages[0].BestStars);
        Assert.Equal(1, ce2.Stages[0].CompletedCount);
        Assert.False(ce2.Stages[1].Locked);
        Assert.Equal("premium", ce2.Stages[2].LockReason);

        // Progression enregistrée : profil (XP) et export RGPD.
        var profile = await client.GetFromJsonAsync<ChildProfileDto>($"/api/v1/children/{child.Id}", Json);
        Assert.Equal(completion.TotalExperience, profile!.TotalExperience);
        var export = await client.GetFromJsonAsync<AccountExportDto>("/api/v1/account/export", Json);
        var stage = Assert.Single(Assert.Single(export!.Family.Children).Stages!);
        Assert.Equal("CE2-S1", stage.StageCode);
        Assert.Equal(3, stage.BestStars);
    }

    [Fact]
    public async Task SecondTry_RevealsAnswer_FailedRunKeepsNextStageLocked_AndAFinishedQuestionIsClosed()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");
        var run = await StartAsync(client, child.Id, "CE2-S1");

        var first = await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(0, "999999"));
        Assert.False(first.Result.Answer.IsCorrect);
        Assert.False(first.QuestionFinished);
        Assert.Null(first.Result.Answer.CorrectAnswer);
        Assert.Equal(1, first.AttemptsUsed);

        var second = await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(0, "999999"));
        Assert.True(second.QuestionFinished);
        Assert.Equal(2, second.AttemptsUsed);
        Assert.NotNull(second.Result.Answer.CorrectAnswer);

        var closed = await client.PostAsJsonAsync($"/api/v1/children/{child.Id}/stage-runs/{run.RunId}/answers", new StageAnswerRequest(0, "1"));
        Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);

        // 1 juste au 2e essai, le reste faux : 10 % → 0 étoile, aucune pénalité d'XP.
        StageAnswerResultDto? last = null;
        for (var i = 1; i < run.QuestionCount; i++)
        {
            await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(i, "999999"));
            last = await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(i, i == 1 ? CorrectAnswer(run.Questions[i]) : "999999"));
        }

        var completion = last!.Completion!;
        Assert.Equal(0, completion.Stars);
        Assert.Equal(10, completion.ScorePercent);
        Assert.False(completion.NextStageUnlocked);
        Assert.True(completion.TotalExperience >= 0);

        var ce2 = (await GetWorldsAsync(client, child.Id)).Single(w => w.SchoolLevel == "CE2");
        Assert.Equal("previous-stage", ce2.Stages[1].LockReason);
        Assert.Equal(1, ce2.Stages[0].CompletedCount);

        var again = await client.PostAsJsonAsync($"/api/v1/children/{child.Id}/stage-runs/{run.RunId}/answers", new StageAnswerRequest(4, "1"));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task LockedStages_AreRefused_UntilUnlocked_OrSubscribed()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");

        var previous = await client.PostAsync(new Uri($"/api/v1/children/{child.Id}/stages/CE2-S2/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Conflict, previous.StatusCode);

        var premium = await client.PostAsync(new Uri($"/api/v1/children/{child.Id}/stages/CE2-S3/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Forbidden, premium.StatusCode);

        var unknown = await client.PostAsync(new Uri($"/api/v1/children/{child.Id}/stages/NOPE/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        var purchase = await client.PostAsJsonAsync("/api/v1/subscription/purchases",
            new SubmitPurchaseRequest("GooglePlay", "mathquest.premium.monthly", $"sim:{Guid.NewGuid():N}:30"));
        Assert.Equal(HttpStatusCode.OK, purchase.StatusCode);

        // Premium ouvre l'accès au contenu, mais l'ordre des stages reste à respecter.
        var ce2 = (await GetWorldsAsync(client, child.Id)).Single(w => w.SchoolLevel == "CE2");
        Assert.Equal("previous-stage", ce2.Stages[2].LockReason);
        Assert.All(ce2.Stages, s => Assert.NotEqual("premium", s.LockReason));
    }

    [Fact]
    public async Task AnotherParent_CannotSeeOrPlayTheChildsStages()
    {
        var (owner, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(owner, "CP");
        var run = await StartAsync(owner, child.Id, "CP-S1");
        var (stranger, _) = await factory.CreateParentAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(new Uri($"/api/v1/children/{child.Id}/worlds", UriKind.Relative))).StatusCode);
        var answer = await stranger.PostAsJsonAsync($"/api/v1/children/{child.Id}/stage-runs/{run.RunId}/answers", new StageAnswerRequest(0, "1"));
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);

        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(new Uri($"/api/v1/children/{child.Id}/worlds", UriKind.Relative))).StatusCode);
    }

    private static async Task<ChildProfileDto> CreateChildAsync(HttpClient client, string level)
    {
        var response = await client.PostAsJsonAsync("/api/v1/children", new ChildProfileRequest("Léa", level, "renard"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChildProfileDto>(Json))!;
    }

    private static async Task<List<WorldDto>> GetWorldsAsync(HttpClient client, Guid childId) =>
        (await client.GetFromJsonAsync<List<WorldDto>>($"/api/v1/children/{childId}/worlds", Json))!;

    private static async Task<StageRunDto> StartAsync(HttpClient client, Guid childId, string stageCode)
    {
        var response = await client.PostAsync(new Uri($"/api/v1/children/{childId}/stages/{stageCode}/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StageRunDto>(Json))!;
    }

    private static async Task<StageAnswerResultDto> AnswerAsync(HttpClient client, Guid childId, Guid runId, StageAnswerRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/children/{childId}/stage-runs/{runId}/answers", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StageAnswerResultDto>(Json))!;
    }

    /// <summary>Réponses du stage CE2-S1 : tables de multiplication (calculées) et « 2 heures = 120 minutes ».</summary>
    private static string CorrectAnswer(PlayableExerciseDto question)
    {
        if (question.Code == "CE2-FIX-001") return "120";
        var match = MultiplicationRegex().Match(question.Question);
        Assert.True(match.Success, question.Question);
        return (int.Parse(match.Groups["a"].Value, CultureInfo.InvariantCulture) * int.Parse(match.Groups["b"].Value, CultureInfo.InvariantCulture))
            .ToString(CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"(?<a>\d+) × (?<b>\d+)")]
    private static partial Regex MultiplicationRegex();
}
