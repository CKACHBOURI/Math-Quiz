using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MathQuiz.Contracts;
using MathQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MathQuiz.IntegrationTests;

/// <summary>Mode invité anonyme (ADR-0018) : stages gratuits sans compte, progression en mémoire, rien en base.</summary>
public sealed class GuestTests(MathQuizApiFactory factory) : IClassFixture<MathQuizApiFactory>
{
    private const string Header = "X-Guest-Session";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Guest_PlaysFreeStage_WithoutAccount_AndProgressStaysInItsSession()
    {
        var (client, session) = await StartGuestAsync("CE2");
        Assert.Equal("CE2", session.SchoolLevel);
        Assert.Equal(64, session.Token.Length);
        Assert.Equal(0, session.TotalExperience);

        var worlds = await GetWorldsAsync(client);
        Assert.All(worlds, w => Assert.Equal("CE2", w.SchoolLevel));
        var island = worlds[0];
        Assert.False(island.Stages[0].Locked);
        Assert.Equal("previous-stage", island.Stages[1].LockReason);
        Assert.Equal("previous-stage", island.Stages[4].LockReason); // tout le jeu est ouvert à l'invité (ADR-0025)
        Assert.DoesNotContain(worlds.SelectMany(w => w.Stages), s => s.LockReason == "premium");

        var run = await StartAsync(client, "CE2-S1");
        Assert.All(run.Questions, q => Assert.Null(q.Seed)); // les seeds restent sur le serveur, comme pour un enfant
        StageAnswerResultDto? last = null;
        for (var i = 0; i < run.QuestionCount; i++)
        {
            last = await AnswerAsync(client, run.RunId, new StageAnswerRequest(i, StageTests.CorrectAnswer(run.Questions[i])));
            Assert.True(last.Result.Answer.IsCorrect);
        }

        var completion = last!.Completion!;
        Assert.Equal(5, completion.Stars);
        Assert.Equal(5, completion.NewStars);
        Assert.Equal("CE2-S2", completion.NextStageCode);
        Assert.True(completion.NextStageUnlocked);
        Assert.True(completion.TotalExperience >= completion.BonusExperience);

        island = (await GetWorldsAsync(client)).Single(w => w.Code == "W-CE2");
        Assert.Equal(5, island.Stages[0].BestStars);
        Assert.False(island.Stages[1].Locked);
        var described = await client.GetFromJsonAsync<GuestSessionDto>("/api/v1/guest/session", Json);
        Assert.Equal(completion.TotalExperience, described!.TotalExperience);

        // Une autre session invité repart de zéro.
        var (other, _) = await StartGuestAsync("CE2");
        Assert.Equal(0, (await GetWorldsAsync(other))[0].Stages[0].BestStars);
    }

    [Fact]
    public async Task Guest_SameEvaluationRules_OneAnswerPerQuestion_NoCorrectionBeforeTheEnd()
    {
        var (client, _) = await StartGuestAsync("CE2");
        var run = await StartAsync(client, "CE2-S1");

        var wrong = await AnswerAsync(client, run.RunId, new StageAnswerRequest(0, "999999"));
        Assert.False(wrong.Result.Answer.IsCorrect);
        Assert.True(wrong.QuestionFinished);
        Assert.Null(wrong.Result.Answer.CorrectAnswer);
        Assert.Null(wrong.Result.Answer.Explanation);
        var retry = await client.PostAsJsonAsync($"/api/v1/guest/stage-runs/{run.RunId}/answers", new StageAnswerRequest(0, "1"));
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);

        StageAnswerResultDto? last = null;
        for (var i = 1; i < run.QuestionCount; i++) last = await AnswerAsync(client, run.RunId, new StageAnswerRequest(i, "999999"));
        var completion = last!.Completion!;
        Assert.Equal(0, completion.Stars);
        Assert.False(completion.NextStageUnlocked);
        Assert.Equal(5, completion.Review!.Count);
        Assert.All(completion.Review, r => Assert.False(string.IsNullOrEmpty(r.CorrectAnswer)));
        Assert.All(completion.Review, r => Assert.Equal(StageTests.IncorrectReviewFeedback, r.Feedback));

        var after = await client.PostAsJsonAsync($"/api/v1/guest/stage-runs/{run.RunId}/answers", new StageAnswerRequest(4, "1"));
        Assert.Equal(HttpStatusCode.Conflict, after.StatusCode);
    }

    [Fact]
    public async Task Guest_CannotOpenLockedStages()
    {
        var (client, _) = await StartGuestAsync("CE2");
        var worlds = await GetWorldsAsync(client);
        var stages = worlds[0].Stages;
        var nextWorld = await client.PostAsync(new Uri($"/api/v1/guest/stages/{worlds[1].Stages[0].Code}/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Conflict, nextWorld.StatusCode);
        var locked = await client.PostAsync(new Uri($"/api/v1/guest/stages/{stages[1].Code}/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
        var otherLevel = await client.PostAsync(new Uri("/api/v1/guest/stages/CP-S1/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.NotFound, otherLevel.StatusCode);
    }

    [Fact]
    public async Task Guest_SeesAnAd_EveryTwoPassedStages()
    {
        var (client, _) = await StartGuestAsync("CE2");
        var ads = new List<AdDto?>();
        foreach (var code in new[] { "CE2-S1", "CE2-S2", "CE2-S1", "CE2-S2" })
        {
            var run = await StartAsync(client, code);
            StageAnswerResultDto? last = null;
            for (var i = 0; i < run.QuestionCount; i++) last = await AnswerAsync(client, run.RunId, new StageAnswerRequest(i, StageTests.CorrectAnswer(run.Questions[i])));
            ads.Add(last!.Completion!.Ad);
        }

        Assert.Equal([null, "Annonceur A", null, "Annonceur B"], ads.Select(a => a?.Advertiser));
    }

    [Fact]
    public async Task Guest_SessionIsRequired_Secret_AndCanBeEnded()
    {
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(new Uri("/api/v1/guest/worlds", UriKind.Relative))).StatusCode);
        var forged = factory.CreateClient();
        forged.DefaultRequestHeaders.Add(Header, new string('a', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, (await forged.GetAsync(new Uri("/api/v1/guest/worlds", UriKind.Relative))).StatusCode);

        // La partie d'une session n'est pas accessible depuis une autre.
        var (owner, _) = await StartGuestAsync("CP");
        var run = await StartAsync(owner, "CP-S1");
        var (stranger, _) = await StartGuestAsync("CP");
        var answer = await stranger.PostAsJsonAsync($"/api/v1/guest/stage-runs/{run.RunId}/answers", new StageAnswerRequest(0, "1"));
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(new Uri("/api/v1/guest/session", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.GetAsync(new Uri("/api/v1/guest/worlds", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task Guest_UnknownLevel_IsRejected()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/v1/guest/sessions", new GuestSessionRequest("XYZ"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Guest_WritesNothingToTheDatabase()
    {
        static int Count(MathQuizDbContext db) => db.StageRuns.Count() + db.StageProgress.Count() + db.ExerciseAttempts.Count() + db.ChildProfiles.Count();
        int before;
        using (var scope = factory.Services.CreateScope()) before = Count(scope.ServiceProvider.GetRequiredService<MathQuizDbContext>());

        var (client, _) = await StartGuestAsync("CE2");
        var run = await StartAsync(client, "CE2-S1");
        for (var i = 0; i < run.QuestionCount; i++) await AnswerAsync(client, run.RunId, new StageAnswerRequest(i, StageTests.CorrectAnswer(run.Questions[i])));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MathQuizDbContext>();
            Assert.Equal(before, Count(db));
            Assert.Equal(0, await db.StageRuns.CountAsync());
        }
    }

    [Fact]
    public async Task Guest_Save_IsOpaque_AndRestoresProgressInANewSession()
    {
        var (client, _) = await StartGuestAsync("CE2");
        var run = await StartAsync(client, "CE2-S1");
        for (var i = 0; i < run.QuestionCount; i++) await AnswerAsync(client, run.RunId, new StageAnswerRequest(i, StageTests.CorrectAnswer(run.Questions[i])));
        var experience = (await client.GetFromJsonAsync<GuestSessionDto>("/api/v1/guest/session", Json))!.TotalExperience;

        var save = (await client.GetFromJsonAsync<GuestSaveDto>("/api/v1/guest/save", Json))!;
        Assert.Equal("CE2", save.SchoolLevel);
        Assert.DoesNotContain("CE2-S1", save.Save, StringComparison.Ordinal); // chiffrée : illisible par le navigateur

        // Nouvelle session (onglet rouvert, serveur redémarré…) : l'invité retrouve son étape.
        var (restored, session) = await StartGuestAsync("CE2", save.Save);
        Assert.True(session.Restored);
        Assert.Equal(experience, session.TotalExperience);
        var island = (await GetWorldsAsync(restored))[0];
        Assert.Equal(5, island.Stages[0].BestStars);
        Assert.False(island.Stages[1].Locked);
        Assert.Equal("previous-stage", island.Stages[2].LockReason); // les verrous restent décidés par le serveur
        var next = await StartAsync(restored, "CE2-S2");
        StageAnswerResultDto? last = null;
        for (var i = 0; i < next.QuestionCount; i++) last = await AnswerAsync(restored, next.RunId, new StageAnswerRequest(i, StageTests.CorrectAnswer(next.Questions[i])));
        Assert.NotNull(last!.Completion!.Ad); // 2e étape réussie, la première venant de la sauvegarde (ADR-0025)
    }

    [Fact]
    public async Task Guest_ForgedOrOtherLevelSave_IsIgnored()
    {
        var (client, _) = await StartGuestAsync("CE2");
        var run = await StartAsync(client, "CE2-S1");
        for (var i = 0; i < run.QuestionCount; i++) await AnswerAsync(client, run.RunId, new StageAnswerRequest(i, StageTests.CorrectAnswer(run.Questions[i])));
        var save = (await client.GetFromJsonAsync<GuestSaveDto>("/api/v1/guest/save", Json))!.Save;

        // Sauvegarde modifiée d'un seul caractère : refusée par la signature, la session repart de zéro.
        var tampered = save[..^2] + (save[^2] == 'A' ? 'B' : 'A') + save[^1];
        var (forgedClient, forged) = await StartGuestAsync("CE2", tampered);
        Assert.False(forged.Restored);
        Assert.Equal(0, (await GetWorldsAsync(forgedClient))[0].Stages[0].BestStars);

        var (_, garbage) = await StartGuestAsync("CE2", "pas-une-sauvegarde");
        Assert.False(garbage.Restored);

        // Une sauvegarde de CE2 ne s'applique pas à une session CP.
        var (_, otherLevel) = await StartGuestAsync("CP", save);
        Assert.False(otherLevel.Restored);
        Assert.Equal(0, otherLevel.TotalExperience);
    }

    private async Task<(HttpClient Client, GuestSessionDto Session)> StartGuestAsync(string level, string? save = null)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/guest/sessions", new GuestSessionRequest(level, save));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = (await response.Content.ReadFromJsonAsync<GuestSessionDto>(Json))!;
        client.DefaultRequestHeaders.Add(Header, session.Token);
        return (client, session);
    }

    private static async Task<List<WorldDto>> GetWorldsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<WorldDto>>("/api/v1/guest/worlds", Json))!;

    private static async Task<StageRunDto> StartAsync(HttpClient client, string stageCode)
    {
        var response = await client.PostAsync(new Uri($"/api/v1/guest/stages/{stageCode}/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StageRunDto>(Json))!;
    }

    private static async Task<StageAnswerResultDto> AnswerAsync(HttpClient client, Guid runId, StageAnswerRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/guest/stage-runs/{runId}/answers", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StageAnswerResultDto>(Json))!;
    }
}
