using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using MathQuiz.Contracts;

namespace MathQuiz.IntegrationTests;

/// <summary>Profils enfants, offre gratuite / Premium, achats in-app (vérificateur simulé) et progression.</summary>
public sealed partial class FamilyAndPremiumTests(AccountsApiFactory factory) : IClassFixture<AccountsApiFactory>
{
    private const string FreeTemplate = "CE2-MUL-001";
    private const string PremiumTemplate = "CE2-MUL-T02";
    private const string Product = "mathquiz.family.monthly";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _anonymous = factory.CreateClient();

    [Fact]
    public async Task Catalog_ShowsPremiumContentAsLocked_ForAnonymousAndFreeAccounts()
    {
        var anonymous = await CatalogAsync(_anonymous);
        Assert.Equal(18, anonymous.Count(e => e.AccessTier == "Free"));
        Assert.All(anonymous, e => Assert.Equal(e.AccessTier == "Premium", e.Locked));

        var (client, _) = await factory.CreateParentAsync();
        var free = await CatalogAsync(client);
        Assert.Equal(anonymous.Count - 18, free.Count(e => e.Locked));
    }

    /// <summary>Tout le catalogue, page par page (100 exercices au maximum par page).</summary>
    private static async Task<List<ExerciseSummaryDto>> CatalogAsync(HttpClient client)
    {
        var items = new List<ExerciseSummaryDto>();
        PagedResult<ExerciseSummaryDto>? result;
        do
        {
            result = await client.GetFromJsonAsync<PagedResult<ExerciseSummaryDto>>($"/api/v1/exercises?pageSize=100&page={(items.Count / 100) + 1}", Json);
            items.AddRange(result!.Items);
        }
        while (items.Count < result.TotalCount && result.Items.Count > 0);
        return items;
    }

    [Fact]
    public async Task PremiumContent_IsNeitherServedNorCorrected_WithoutSubscription()
    {
        Assert.Equal(HttpStatusCode.OK, (await _anonymous.PostAsJsonAsync("/api/v1/exercises/generate", new GenerateExercisesRequest(FreeTemplate, 1))).StatusCode);

        foreach (var client in new[] { _anonymous, (await factory.CreateParentAsync()).Client })
        {
            var generate = await client.PostAsJsonAsync("/api/v1/exercises/generate", new GenerateExercisesRequest(PremiumTemplate, 1));
            Assert.Equal(HttpStatusCode.Forbidden, generate.StatusCode);
            Assert.Contains("premium-required", await generate.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            var validate = await client.PostAsJsonAsync("/api/v1/exercises/validate", new ValidateAnswerRequest(PremiumTemplate, "100", 1));
            Assert.Equal(HttpStatusCode.Forbidden, validate.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/exercises/CE2-FIX-002")).StatusCode);
        }
    }

    [Fact]
    public async Task FreeAndSoloPlans_AllowOneChild_FamilyAllowsMore()
    {
        var (client, _) = await factory.CreateParentAsync();
        await AccountTests.CreateChildAsync(client, "Léa", "CE2");

        var second = await client.PostAsJsonAsync("/api/v1/children", new ChildProfileRequest("Tom", "CP", "owl-2"));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("child-profile-limit-free", await second.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var solo = await client.PostAsJsonAsync("/api/v1/subscription/purchases",
            new SubmitPurchaseRequest("AppStore", "mathquiz.solo.monthly", $"sim:{Guid.NewGuid():N}:30"));
        Assert.Equal(HttpStatusCode.OK, solo.StatusCode);
        var account = await client.GetFromJsonAsync<AccountDto>("/api/v1/account", Json);
        Assert.Equal("Solo", account!.Plan);
        Assert.Equal(1, account.MaxChildProfiles);
        var refused = await client.PostAsJsonAsync("/api/v1/children", new ChildProfileRequest("Tom", "CP", "owl-2"));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("Famille", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        await PurchaseAsync(client, $"sim:{Guid.NewGuid():N}:30");
        account = await client.GetFromJsonAsync<AccountDto>("/api/v1/account", Json);
        Assert.Equal("Family", account!.Plan);
        Assert.Equal(10, account.MaxChildProfiles);
        Assert.True(account.Subscription!.IsSandbox);

        await AccountTests.CreateChildAsync(client, "Tom", "CP");
        Assert.Equal(2, (await client.GetFromJsonAsync<List<ChildProfileDto>>("/api/v1/children", Json))!.Count);
    }

    [Fact]
    public async Task Purchase_UnlocksPremium_AndCannotBeReusedByAnotherAccount()
    {
        var (client, _) = await factory.CreateParentAsync();
        var token = $"sim:{Guid.NewGuid():N}:30";
        var subscription = await PurchaseAsync(client, token);
        Assert.True(subscription.GrantsAccess);
        Assert.Equal("Active", subscription.Status);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/exercises/generate", new GenerateExercisesRequest(PremiumTemplate, 1))).StatusCode);
        var catalog = await CatalogAsync(client);
        Assert.DoesNotContain(catalog, e => e.Locked);

        // Soumettre à nouveau le même achat (restauration) est idempotent.
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/subscription/purchases", new SubmitPurchaseRequest("AppStore", Product, token))).StatusCode);

        var (other, _) = await factory.CreateParentAsync();
        var stolen = await other.PostAsJsonAsync("/api/v1/subscription/purchases", new SubmitPurchaseRequest("AppStore", Product, token));
        Assert.Equal(HttpStatusCode.Conflict, stolen.StatusCode);
        Assert.Contains("purchase-already-linked", await stolen.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AppStore", "autre.produit", "sim:x:30", "productId")]
    [InlineData("Steam", Product, "sim:x:30", "store")]
    [InlineData("GooglePlay", Product, "jeton-invente", "purchaseToken")]
    [InlineData("GooglePlay", Product, "sim:x:9999", "purchaseToken")]
    public async Task Purchase_Invalid_IsRejected(string store, string product, string token, string field)
    {
        var (client, _) = await factory.CreateParentAsync();
        var response = await client.PostAsJsonAsync("/api/v1/subscription/purchases", new SubmitPurchaseRequest(store, product, token));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExpiredPurchase_DoesNotUnlockPremium()
    {
        var (client, _) = await factory.CreateParentAsync();
        var subscription = await PurchaseAsync(client, $"sim:{Guid.NewGuid():N}:expired");
        Assert.False(subscription.GrantsAccess);
        Assert.Equal("Free", (await client.GetFromJsonAsync<AccountDto>("/api/v1/account", Json))!.Plan);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/exercises/generate", new GenerateExercisesRequest(PremiumTemplate, 1))).StatusCode);
    }

    [Theory]
    [InlineData("lea@exemple.fr", "CE2")]
    [InlineData("Léa", "TERMINALE")]
    public async Task ChildProfile_InvalidData_IsRejected(string name, string level)
    {
        var (client, _) = await factory.CreateParentAsync();
        var response = await client.PostAsJsonAsync("/api/v1/children", new ChildProfileRequest(name, level, "fox-1"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ChildProfile_CanBeRenamedAndDeleted()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await AccountTests.CreateChildAsync(client, "Léa", "CE2");

        var updated = await client.PutAsJsonAsync($"/api/v1/children/{child.Id}", new ChildProfileRequest("Léa la grande", "CM1", "owl-2"));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var dto = (await updated.Content.ReadFromJsonAsync<ChildProfileDto>(Json))!;
        Assert.Equal("CM1", dto.SchoolLevel);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/children/{child.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/children/{child.Id}")).StatusCode);
    }

    [Fact]
    public async Task Children_OfAnotherFamily_AreInvisible()
    {
        var (parentA, _) = await factory.CreateParentAsync();
        var child = await AccountTests.CreateChildAsync(parentA, "Léa", "CE2");
        var (parentB, _) = await factory.CreateParentAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await parentB.GetAsync($"/api/v1/children/{child.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await parentB.GetAsync($"/api/v1/children/{child.Id}/progress")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await parentB.DeleteAsync($"/api/v1/children/{child.Id}")).StatusCode);
        var answer = await parentB.PostAsJsonAsync($"/api/v1/children/{child.Id}/answers", new ValidateAnswerRequest("CE2-FIX-001", "1"));
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        Assert.Empty((await parentB.GetFromJsonAsync<List<ChildProfileDto>>("/api/v1/children", Json))!);
    }

    [Fact]
    public async Task Answers_AreRecorded_AndAnInstanceRewardsOnlyOnce()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await AccountTests.CreateChildAsync(client, "Léa", "CE2");
        const long seed = 5;
        var answer = await CorrectAnswerAsync(seed);

        var first = await SubmitAsync(client, child.Id, new ValidateAnswerRequest(FreeTemplate, answer, seed));
        Assert.True(first.Answer.IsCorrect);
        Assert.False(first.AlreadyRewarded);
        Assert.True(first.Answer.ExperienceEarned > 0);
        Assert.Equal(first.Answer.ExperienceEarned, first.TotalExperience);

        var replay = await SubmitAsync(client, child.Id, new ValidateAnswerRequest(FreeTemplate, answer, seed));
        Assert.True(replay.Answer.IsCorrect);
        Assert.True(replay.AlreadyRewarded);
        Assert.Equal(0, replay.Answer.ExperienceEarned);
        Assert.Equal(first.TotalExperience, replay.TotalExperience);

        var wrong = await SubmitAsync(client, child.Id, new ValidateAnswerRequest(FreeTemplate, "1", seed + 1));
        Assert.False(wrong.Answer.IsCorrect);
        Assert.Equal(0, wrong.Answer.ExperienceEarned);
        Assert.Null(wrong.Answer.CorrectAnswer);

        var progress = await client.GetFromJsonAsync<ChildProgressDto>($"/api/v1/children/{child.Id}/progress", Json);
        Assert.Equal(3, progress!.AttemptCount);
        Assert.Equal(first.TotalExperience, progress.TotalExperience);
        var skill = Assert.Single(progress.Skills);
        Assert.Equal("CE2-NC-TABLES", skill.SkillCode);
        Assert.Equal(3, skill.AttemptCount);
        Assert.Equal(2, skill.CorrectCount);
        Assert.Equal(67, skill.SuccessRatePercent);
    }

    [Fact]
    public async Task ChildAnswers_AttemptNumberIsCountedByServer_NotTakenFromClient()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await AccountTests.CreateChildAsync(client, "Léa", "CE2");
        var path = $"/api/v1/children/{child.Id}/answers";

        // Premier envoi faux en se déclarant au 2e essai : la réponse n'est pas révélée.
        const long seed = 42;
        var answer = await CorrectAnswerAsync(seed);
        var claimed = await SubmitRawAsync(client, path, new { exerciseCode = FreeTemplate, answer = "-1", seed, attemptNumber = 2 });
        Assert.False(claimed.Answer.IsCorrect);
        Assert.Null(claimed.Answer.CorrectAnswer);
        Assert.Null(claimed.Answer.Explanation);

        // Réussite en se déclarant au 1er essai : le serveur compte un 2e essai (60 % des XP, pas 100 %).
        var success = await SubmitRawAsync(client, path, new { exerciseCode = FreeTemplate, answer, seed, attemptNumber = 1 });
        Assert.True(success.Answer.IsCorrect);
        Assert.Equal(6, success.Answer.ExperienceEarned);

        // Sur une autre instance, la réponse n'est révélée qu'au 2e essai réellement joué.
        var first = await SubmitAsync(client, child.Id, new ValidateAnswerRequest(FreeTemplate, "-1", seed + 1));
        Assert.Null(first.Answer.CorrectAnswer);
        var second = await SubmitAsync(client, child.Id, new ValidateAnswerRequest(FreeTemplate, "-1", seed + 1));
        Assert.Equal(await CorrectAnswerAsync(seed + 1), second.Answer.CorrectAnswer);
        Assert.NotNull(second.Answer.Explanation);

        // Exercice fixe : une seed envoyée par le client ne remet pas le compteur à zéro.
        await SubmitAsync(client, child.Id, new ValidateAnswerRequest("CE2-FIX-001", "0"));
        var otherSeed = await SubmitAsync(client, child.Id, new ValidateAnswerRequest("CE2-FIX-001", "0", 999));
        Assert.Equal("120", otherSeed.Answer.CorrectAnswer);
    }

    [Fact]
    public async Task ChildAnswers_OnPremiumContent_RequireSubscription()
    {
        var (client, _) = await factory.CreateParentAsync();
        var child = await AccountTests.CreateChildAsync(client, "Léa", "CE2");
        var request = new ValidateAnswerRequest(PremiumTemplate, "100", 3);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/v1/children/{child.Id}/answers", request)).StatusCode);
        await PurchaseAsync(client, $"sim:{Guid.NewGuid():N}:30");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/children/{child.Id}/answers", request)).StatusCode);
    }

    private async Task<string> CorrectAnswerAsync(long seed)
    {
        var response = await _anonymous.PostAsJsonAsync("/api/v1/exercises/generate", new GenerateExercisesRequest(FreeTemplate, seed));
        var exercise = (await response.Content.ReadFromJsonAsync<List<PlayableExerciseDto>>(Json))!.Single();
        var match = MultiplicationRegex().Match(exercise.Question);
        Assert.True(match.Success, exercise.Question);
        return (int.Parse(match.Groups["a"].Value, System.Globalization.CultureInfo.InvariantCulture)
            * int.Parse(match.Groups["b"].Value, System.Globalization.CultureInfo.InvariantCulture)).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<ChildAnswerResultDto> SubmitAsync(HttpClient client, Guid childId, ValidateAnswerRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/children/{childId}/answers", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChildAnswerResultDto>(Json))!;
    }

    /// <summary>Envoie un corps JSON libre, pour simuler un client qui ajoute des champs non prévus (ex. attemptNumber).</summary>
    private static async Task<ChildAnswerResultDto> SubmitRawAsync(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChildAnswerResultDto>(Json))!;
    }

    private static async Task<SubscriptionDto> PurchaseAsync(HttpClient client, string token)
    {
        var response = await client.PostAsJsonAsync("/api/v1/subscription/purchases", new SubmitPurchaseRequest("AppStore", Product, token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SubscriptionDto>(Json))!;
    }

    [GeneratedRegex(@"(?<a>\d+) × (?<b>\d+)")]
    private static partial Regex MultiplicationRegex();
}
