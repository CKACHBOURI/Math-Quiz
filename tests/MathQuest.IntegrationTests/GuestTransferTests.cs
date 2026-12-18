using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MathQuest.Contracts;

namespace MathQuest.IntegrationTests;

/// <summary>Reprise d'une partie invité dans un profil enfant neuf (ADR-0020).</summary>
public sealed class GuestTransferTests(AccountsApiFactory factory) : IClassFixture<AccountsApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task GuestSave_BecomesTheStartingPointOfANewChildProfile()
    {
        var (save, experience) = await PlayGuestStageAsync();
        var (parent, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(parent, "CE2");

        var response = await parent.PostAsJsonAsync($"/api/v1/children/{child.Id}/guest-progress", new GuestProgressImportRequest(save));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var imported = (await response.Content.ReadFromJsonAsync<GuestProgressImportDto>(Json))!;
        Assert.Equal(1, imported.StagesImported);
        Assert.Equal(5, imported.StarsImported);
        Assert.Equal(experience, imported.TotalExperience);

        // Le profil reprend là où l'invité s'était arrêté : étape 1 gagnée, étape 2 ouverte, points repris.
        var worlds = (await parent.GetFromJsonAsync<List<WorldDto>>($"/api/v1/children/{child.Id}/worlds", Json))!;
        Assert.Equal(5, worlds[0].Stages[0].BestStars);
        Assert.False(worlds[0].Stages[1].Locked);
        Assert.Equal("premium", worlds[1].Stages[1].LockReason); // offre gratuite : le Premium reste fermé
        Assert.Equal(experience, (await parent.GetFromJsonAsync<ChildProfileDto>($"/api/v1/children/{child.Id}", Json))!.TotalExperience);

        // Une seule reprise, dans un profil qui n'a pas encore joué : pas de double comptage.
        var again = await parent.PostAsJsonAsync($"/api/v1/children/{child.Id}/guest-progress", new GuestProgressImportRequest(save));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("child-has-progress", await CodeAsync(again));
    }

    [Fact]
    public async Task GuestSave_Preview_SummarizesWhatAProfileWouldResume()
    {
        var (save, experience) = await PlayGuestStageAsync();
        var anonymous = factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync("/api/v1/guest/save/preview", new GuestSavePreviewRequest(save));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var preview = (await response.Content.ReadFromJsonAsync<GuestSavePreviewDto>(Json))!;
        Assert.Equal("CE2", preview.SchoolLevel);
        Assert.Equal(1, preview.Stages);
        Assert.Equal(5, preview.Stars);
        Assert.Equal(experience, preview.TotalExperience);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await anonymous.PostAsJsonAsync("/api/v1/guest/save/preview", new GuestSavePreviewRequest("pas-une-sauvegarde"))).StatusCode);
    }

    [Fact]
    public async Task GuestSave_TamperedOtherLevelOrOtherFamily_IsRefused()
    {
        var (save, _) = await PlayGuestStageAsync();

        var (parent, _) = await factory.CreateParentAsync();
        var child = await CreateChildAsync(parent, "CE2");
        var tampered = save[..^2] + (save[^2] == 'A' ? 'B' : 'A') + save[^1];
        Assert.Equal(HttpStatusCode.BadRequest,
            (await parent.PostAsJsonAsync($"/api/v1/children/{child.Id}/guest-progress", new GuestProgressImportRequest(tampered))).StatusCode);

        var (other, _) = await factory.CreateParentAsync();
        var cpChild = await CreateChildAsync(other, "CP");
        var mismatch = await other.PostAsJsonAsync($"/api/v1/children/{cpChild.Id}/guest-progress", new GuestProgressImportRequest(save));
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal("guest-save-level-mismatch", await CodeAsync(mismatch));

        // Le profil d'une autre famille reste introuvable, et rien n'y est importé.
        Assert.Equal(HttpStatusCode.NotFound,
            (await other.PostAsJsonAsync($"/api/v1/children/{child.Id}/guest-progress", new GuestProgressImportRequest(save))).StatusCode);
        Assert.Equal(0, (await parent.GetFromJsonAsync<ChildProfileDto>($"/api/v1/children/{child.Id}", Json))!.TotalExperience);

        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync($"/api/v1/children/{child.Id}/guest-progress", new GuestProgressImportRequest(save))).StatusCode);
    }

    /// <summary>Partie invité en CE2 : étape 1 gagnée sans faute ; renvoie la sauvegarde et les points gagnés.</summary>
    private async Task<(string Save, int Experience)> PlayGuestStageAsync()
    {
        var guest = factory.CreateClient();
        var created = await guest.PostAsJsonAsync("/api/v1/guest/sessions", new GuestSessionRequest("CE2"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var session = (await created.Content.ReadFromJsonAsync<GuestSessionDto>(Json))!;
        guest.DefaultRequestHeaders.Add("X-Guest-Session", session.Token);

        var started = await guest.PostAsync(new Uri("/api/v1/guest/stages/CE2-S1/runs", UriKind.Relative), null);
        var run = (await started.Content.ReadFromJsonAsync<StageRunDto>(Json))!;
        StageCompletionDto? completion = null;
        for (var i = 0; i < run.QuestionCount; i++)
        {
            var answer = await guest.PostAsJsonAsync($"/api/v1/guest/stage-runs/{run.RunId}/answers",
                new StageAnswerRequest(i, StageTests.CorrectAnswer(run.Questions[i])));
            completion = (await answer.Content.ReadFromJsonAsync<StageAnswerResultDto>(Json))!.Completion ?? completion;
        }

        Assert.Equal(5, completion!.Stars);
        var save = (await guest.GetFromJsonAsync<GuestSaveDto>("/api/v1/guest/save", Json))!;
        return (save.Save, completion.TotalExperience);
    }

    private static async Task<ChildProfileDto> CreateChildAsync(HttpClient client, string level)
    {
        var response = await client.PostAsJsonAsync("/api/v1/children", new ChildProfileRequest("Léa", level, "renard"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChildProfileDto>(Json))!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
