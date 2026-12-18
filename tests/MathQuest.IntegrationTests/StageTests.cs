using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using MathQuest.Contracts;
using MathQuest.Domain.Gaming;
using MathQuest.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace MathQuest.IntegrationTests;

/// <summary>Carte des mondes, parties de stages, étoiles, déverrouillage et progression enregistrée.</summary>
public sealed partial class StageTests(AccountsApiFactory factory) : IClassFixture<AccountsApiFactory>
{
    internal const string IncorrectReviewFeedback = "Ce n'est pas la bonne réponse. Regarde la correction juste en dessous.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Map_ShowsOnlyProfileLevel_FirstStageOpen_AndPremiumStagesLocked()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");

        var worlds = await GetWorldsAsync(client, child.Id);

        // Quatre aventures pour la classe, dans l'ordre (île, océan, montagne, désert) ; chacune est fermée tant que
        // la précédente n'est pas finie.
        Assert.Equal(["W-CE2", "W-CE2-2", "W-CE2-3", "W-CE2-4"], worlds.Select(w => w.Code));
        Assert.Equal(["mountain", "desert"], worlds.Skip(2).Select(w => w.Theme));
        Assert.All(worlds.Skip(1), w => Assert.True(w.Locked));
        Assert.All(worlds.Skip(2), w => Assert.Equal("previous-world", w.Stages[0].LockReason));
        Assert.All(worlds, w =>
        {
            Assert.Equal("CE2", w.SchoolLevel);
            Assert.Equal(8, w.Stages.Count);
            Assert.Equal(Enumerable.Range(1, 8), w.Stages.Select(s => s.Order));
            Assert.True(w.Stages[7].IsChallenge);
        });
        var ce2 = worlds[0];
        Assert.False(ce2.Locked);
        // Offre par aventure (ADR-0021) : la première aventure de la classe est entièrement gratuite, défi final compris.
        Assert.All(ce2.Stages, s => Assert.Equal("Free", s.AccessTier));
        Assert.True(ce2.Stages[3].IsChallenge);
        Assert.Equal("CE2-S4", ce2.Stages[7].Code);

        var second = worlds[1];
        Assert.True(second.Locked);
        // Les aventures suivantes sont Premium, sauf leur première étape (avant-goût).
        Assert.Equal("Free", second.Stages[0].AccessTier);
        Assert.All(second.Stages.Skip(1), s => Assert.Equal("Premium", s.AccessTier));
        Assert.Equal("previous-world", second.Stages[0].LockReason);
        Assert.Equal("premium", second.Stages[1].LockReason);
        Assert.True(ce2.IsRecommended);
        Assert.Equal("CE2", ce2.SchoolLevel);
        Assert.Equal(40, ce2.MaxStars); // 8 étapes × 5 étoiles
        Assert.Equal(0, ce2.EarnedPoints);
        Assert.True(ce2.MaxPoints > 40, $"{ce2.MaxPoints} points au total");
        Assert.Equal(0, ce2.EarnedStars);

        Assert.False(ce2.Stages[0].Locked);
        Assert.Equal("Free", ce2.Stages[0].AccessTier);
        Assert.Equal("previous-stage", ce2.Stages[1].LockReason);
        Assert.Equal("Free", ce2.Stages[4].AccessTier);
        Assert.Equal("previous-stage", ce2.Stages[4].LockReason);
        Assert.DoesNotContain(ce2.Stages, s => s.LockReason == "premium");
        Assert.Equal("previous-stage", ce2.Stages[2].LockReason);
    }

    [Fact]
    public async Task ChangingLevel_BlocksOldRunsAndDirectAnswers_AndOpensNewWorld()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CP");
        var run = await StartAsync(client, child.Id, "CP-S1");
        var path = $"/api/v1/children/{child.Id}";
        var edit = await client.PutAsJsonAsync(path, new ChildProfileRequest("Léa", "CE2", "renard"));
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.All(await GetWorldsAsync(client, child.Id), w => Assert.Equal("CE2", w.SchoolLevel));
        var oldStage = await client.PostAsync(new Uri($"{path}/stages/CP-S1/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.NotFound, oldStage.StatusCode);
        var oldAnswer = await client.PostAsJsonAsync($"{path}/stage-runs/{run.RunId}/answers", new StageAnswerRequest(0, "1"));
        Assert.Equal(HttpStatusCode.NotFound, oldAnswer.StatusCode);
        var direct = await client.PostAsJsonAsync($"{path}/answers", new ValidateAnswerRequest("CP-FIX-001", "4"));
        Assert.Equal(HttpStatusCode.NotFound, direct.StatusCode);
        var progress = await client.GetFromJsonAsync<ChildProgressDto>($"{path}/progress", Json);
        Assert.Equal(0, progress!.AttemptCount);
        await StartAsync(client, child.Id, "CE2-S1");
    }

    [Fact]
    public async Task PerfectRun_GivesFiveStars_UnlocksNextStage_AndIsRecorded()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");

        var run = await StartAsync(client, child.Id, "CE2-S1");
        Assert.Equal(5, run.QuestionCount);
        Assert.Equal(5, run.Questions.Count);
        // La seed reste sur le serveur : elle permettrait de faire corriger la question ailleurs avant d'y répondre.
        Assert.All(run.Questions, q => Assert.Null(q.Seed));

        StageAnswerResultDto? last = null;
        for (var i = 0; i < run.QuestionCount; i++)
        {
            last = await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(i, CorrectAnswer(run.Questions[i])));
            Assert.True(last.Result.Answer.IsCorrect, run.Questions[i].Question);
            Assert.True(last.QuestionFinished);
            Assert.Equal(i == run.QuestionCount - 1, last.Completion is not null);
        }

        var completion = last!.Completion!;
        Assert.Equal(5, completion.Stars);
        Assert.Equal(5, completion.MaxStars);
        Assert.Equal(5, completion.CorrectCount);
        Assert.Equal(100, completion.ScorePercent);
        Assert.Equal(5, completion.NewStars);
        Assert.Equal(50, completion.BonusExperience);
        Assert.Equal("CE2-S2", completion.NextStageCode);
        Assert.True(completion.NextStageUnlocked);
        Assert.Equal(completion.ExperienceEarned, completion.TotalExperience);
        Assert.Equal(5, completion.Review!.Count);
        Assert.All(completion.Review, r => Assert.True(r.IsCorrect));

        var ce2 = (await GetWorldsAsync(client, child.Id)).Single(w => w.Code == "W-CE2");
        Assert.Equal(5, ce2.Stages[0].BestStars);
        Assert.Equal(1, ce2.Stages[0].CompletedCount);
        Assert.False(ce2.Stages[1].Locked);
        Assert.Equal("previous-stage", ce2.Stages[2].LockReason);

        // Progression enregistrée : profil (XP) et export RGPD.
        var profile = await client.GetFromJsonAsync<ChildProfileDto>($"/api/v1/children/{child.Id}", Json);
        Assert.Equal(completion.TotalExperience, profile!.TotalExperience);
        var export = await client.GetFromJsonAsync<AccountExportDto>("/api/v1/account/export", Json);
        var stage = Assert.Single(Assert.Single(export!.Family.Children).Stages!);
        Assert.Equal("CE2-S1", stage.StageCode);
        Assert.Equal(5, stage.BestStars);
    }

    [Fact]
    public async Task EvaluationMode_OneAnswerPerQuestion_CorrectionOnlyInTheFinalReview()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");
        var run = await StartAsync(client, child.Id, "CE2-S1");

        // Une réponse fausse est acceptée telle quelle : la question est terminée, sans correction pendant la partie.
        var wrong = await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(0, "999999"));
        Assert.False(wrong.Result.Answer.IsCorrect);
        Assert.True(wrong.QuestionFinished);
        Assert.Equal(1, wrong.AttemptsUsed);
        Assert.Null(wrong.Result.Answer.CorrectAnswer);
        Assert.Null(wrong.Result.Answer.Explanation);
        Assert.Null(wrong.Completion);

        var retry = await client.PostAsJsonAsync($"/api/v1/children/{child.Id}/stage-runs/{run.RunId}/answers", new StageAnswerRequest(0, "1"));
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);

        // 1 bonne réponse sur 5 : 20 % → 1 étoile (le stage suivant s'ouvre), aucune pénalité d'XP.
        StageAnswerResultDto? last = null;
        for (var i = 1; i < run.QuestionCount; i++)
        {
            last = await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(i, i == 1 ? CorrectAnswer(run.Questions[i]) : "999999"));
        }

        var completion = last!.Completion!;
        Assert.Equal(1, completion.CorrectCount);
        Assert.Equal(20, completion.ScorePercent);
        Assert.Equal(1, completion.Stars);
        Assert.True(completion.NextStageUnlocked);
        Assert.True(completion.TotalExperience >= 0);

        // Le bilan révèle tout : résultat, message et bonne réponse de chaque question.
        var review = completion.Review!;
        Assert.Equal(5, review.Count);
        Assert.Equal([false, true, false, false, false], review.Select(r => r.IsCorrect));
        Assert.All(review, r => Assert.False(string.IsNullOrEmpty(r.CorrectAnswer)));
        Assert.All(review, r => Assert.False(string.IsNullOrEmpty(r.Feedback)));
        Assert.Equal(CorrectAnswer(run.Questions[0]), review[0].CorrectAnswer);
        // Dans le bilan la question est terminée : pas de « réessaie », on renvoie à la correction affichée dessous.
        Assert.Equal(IncorrectReviewFeedback, review[0].Feedback);
        Assert.DoesNotContain(review, r => r.Feedback.Contains("réessaie", StringComparison.Ordinal));

        var ce2 = (await GetWorldsAsync(client, child.Id)).Single(w => w.Code == "W-CE2");
        Assert.Equal(1, ce2.Stages[0].BestStars);
        // Score en points : 1 bonne réponse sur les 5 questions de l'étape, rapporté au total des questions de l'aventure.
        Assert.Equal(1, ce2.Stages[0].BestPoints);
        Assert.Equal(1, ce2.EarnedPoints);
        Assert.Equal(ce2.Stages.Sum(s => s.QuestionCount), ce2.MaxPoints);
        Assert.False(ce2.Stages[1].Locked);

        var again = await client.PostAsJsonAsync($"/api/v1/children/{child.Id}/stage-runs/{run.RunId}/answers", new StageAnswerRequest(4, "1"));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task EvaluationMode_AllWrong_GivesNoStar_AndKeepsNextStageLocked()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");
        var run = await StartAsync(client, child.Id, "CE2-S1");

        StageAnswerResultDto? last = null;
        for (var i = 0; i < run.QuestionCount; i++)
        {
            last = await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(i, "999999"));
        }

        var completion = last!.Completion!;
        Assert.Equal(0, completion.Stars);
        Assert.Equal(0, completion.ScorePercent);
        Assert.False(completion.NextStageUnlocked);
        var ce2 = (await GetWorldsAsync(client, child.Id)).Single(w => w.Code == "W-CE2");
        Assert.Equal("previous-stage", ce2.Stages[1].LockReason);
        Assert.Equal(1, ce2.Stages[0].CompletedCount);
    }

    [Fact]
    public async Task LockedStages_AreRefused_UntilUnlocked_OrSubscribed()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");

        var previous = await client.PostAsync(new Uri($"/api/v1/children/{child.Id}/stages/CE2-S2/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Conflict, previous.StatusCode);

        // Étape Premium (2e étape de la 2e aventure) : refusée sans abonnement, avant même le verrou de l'aventure.
        var premium = await client.PostAsync(new Uri($"/api/v1/children/{child.Id}/stages/CE2-A2-S2/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Forbidden, premium.StatusCode);

        var unknown = await client.PostAsync(new Uri($"/api/v1/children/{child.Id}/stages/NOPE/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        var purchase = await client.PostAsJsonAsync("/api/v1/subscription/purchases",
            new SubmitPurchaseRequest("GooglePlay", "mathquest.premium.monthly", $"sim:{Guid.NewGuid():N}:30"));
        Assert.Equal(HttpStatusCode.OK, purchase.StatusCode);

        // Premium ouvre l'accès au contenu, mais l'ordre des stages et des aventures reste à respecter.
        var worlds = await GetWorldsAsync(client, child.Id);
        Assert.Equal("previous-stage", worlds[0].Stages[4].LockReason);
        Assert.All(worlds.SelectMany(w => w.Stages), s => Assert.NotEqual("premium", s.LockReason));
        Assert.Equal("previous-world", worlds[1].Stages[1].LockReason);
    }

    [Fact]
    public async Task FreeAccount_PlaysTheWholeFirstAdventure_EvenPremiumCatalogExercises_OnlyThroughItsStages()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");
        var island = (await GetWorldsAsync(client, child.Id)).Single(w => w.Code == "W-CE2");

        // Toutes les étapes avant le défi final sont réussies (enregistrées directement) : le défi s'ouvre.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MathQuestDbContext>();
            foreach (var stage in island.Stages.Take(7))
            {
                var passed = ChildStageProgress.Start(child.Id, stage.Code);
                passed.RegisterCompletion(3, 60, DateTime.UtcNow);
                db.StageProgress.Add(passed);
            }

            await db.SaveChangesAsync();
        }

        // Le défi final (CE2-S4) contient CE2-MUL-T02, Premium dans le catalogue : l'étape gratuite donne l'accès (ADR-0021).
        var challenge = island.Stages[7];
        Assert.True(challenge.IsChallenge);
        var run = await StartAsync(client, child.Id, challenge.Code);
        Assert.Contains(run.Questions, q => q.Code == "CE2-MUL-T02");
        for (var i = 0; i < run.QuestionCount; i++) await AnswerAsync(client, child.Id, run.RunId, new StageAnswerRequest(i, "999999"));

        // Hors d'une étape, l'exercice garde son offre du catalogue : refusé sans abonnement.
        var direct = await client.PostAsJsonAsync($"/api/v1/children/{child.Id}/answers", new ValidateAnswerRequest("CE2-MUL-T02", "1", 1));
        Assert.Equal(HttpStatusCode.Forbidden, direct.StatusCode);
    }

    [Fact]
    public async Task SecondAdventure_OpensOnlyAfterTheFirstAdventuresLastStage()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(client, "CE2");

        var refused = await client.PostAsync(new Uri($"/api/v1/children/{child.Id}/stages/CE2-A2-S1/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("aventure précédente", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // La réussite du défi final de la 1re aventure (CE2-S4) est enregistrée directement, pour ne tester ici que le
        // verrou entre aventures.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MathQuestDbContext>();
            var passed = ChildStageProgress.Start(child.Id, "CE2-S4");
            passed.RegisterCompletion(1, 50, DateTime.UtcNow);
            db.StageProgress.Add(passed);
            await db.SaveChangesAsync();
        }

        var second = (await GetWorldsAsync(client, child.Id)).Single(w => w.Code == "W-CE2-2");
        Assert.False(second.Locked);
        Assert.False(second.Stages[0].Locked); // première étape gratuite (avant-goût)
        Assert.Equal("premium", second.Stages[1].LockReason); // la suite demande l'abonnement
        await StartAsync(client, child.Id, "CE2-A2-S1");

        // Même chaîne pour la suite : la montagne s'ouvre après le défi de l'océan, le désert reste fermé.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MathQuestDbContext>();
            var passed = ChildStageProgress.Start(child.Id, "CE2-A2-S8");
            passed.RegisterCompletion(2, 40, DateTime.UtcNow);
            db.StageProgress.Add(passed);
            await db.SaveChangesAsync();
        }

        var worlds = await GetWorldsAsync(client, child.Id);
        Assert.False(worlds.Single(w => w.Code == "W-CE2-3").Locked);
        Assert.True(worlds.Single(w => w.Code == "W-CE2-4").Locked);
        await StartAsync(client, child.Id, "CE2-A3-S1");
        var desert = await client.PostAsync(new Uri($"/api/v1/children/{child.Id}/stages/CE2-A4-S1/runs", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Conflict, desert.StatusCode);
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
    internal static string CorrectAnswer(PlayableExerciseDto question)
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
