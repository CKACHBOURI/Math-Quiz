using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using MathQuiz.Application.Content;
using MathQuiz.Contracts;
using MathQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MathQuiz.IntegrationTests;

public sealed partial class ApiTests(MathQuizApiFactory factory) : IClassFixture<MathQuizApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthChecks_AreHealthy(string url)
    {
        var response = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task SchoolLevels_AreTheNineFrenchLevelsInOrder()
    {
        var levels = await _client.GetFromJsonAsync<List<SchoolLevelDto>>("/api/v1/school-levels", Json);
        Assert.Equal(["CP", "CE1", "CE2", "CM1", "CM2", "6E", "5E", "4E", "3E"], levels!.Select(l => l.Code));
        Assert.Equal("C2", levels![0].CycleCode);
        Assert.Equal("C4", levels[^1].CycleCode);
    }

    [Fact]
    public async Task Skills_ArePagedAndFiltered()
    {
        var page = await _client.GetFromJsonAsync<PagedResult<SkillDto>>("/api/v1/skills?schoolLevel=CE2&pageSize=2", Json);
        Assert.Equal(2, page!.Items.Count);
        Assert.Equal(4, page.TotalCount);
        Assert.All(page.Items, s => Assert.Equal("CE2", s.SchoolLevel));

        var tables = await _client.GetFromJsonAsync<PagedResult<SkillDto>>("/api/v1/skills?search=CE2-NC-MUL21", Json);
        var skill = Assert.Single(tables!.Items);
        Assert.Contains("CE2-NC-TABLES", skill.Prerequisites);
        Assert.False(skill.ReferenceVerified);
    }

    [Fact]
    public async Task Chapters_UnknownLevel_Returns404ProblemDetails()
    {
        var response = await _client.GetAsync("/api/v1/chapters?schoolLevel=TERMINALE");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ContentImport_IsCompleteIdempotentAndErrorFree()
    {
        using var scope = factory.Services.CreateScope();
        var importer = scope.ServiceProvider.GetRequiredService<ContentImporter>();
        var report = await importer.ImportAsync(TestPaths.ContentRoot, CancellationToken.None);
        Assert.Empty(report.Errors);
        Assert.Equal(9, report.SchoolLevels);
        Assert.Equal(27, report.Templates);
        Assert.Equal(27, report.FixedExercises);
        // 4 aventures × 9 classes, 8 étapes chacune.
        Assert.Equal(36, report.Worlds);
        Assert.Equal(288, report.Stages);

        var list = await _client.GetFromJsonAsync<PagedResult<ExerciseSummaryDto>>("/api/v1/exercises?pageSize=100", Json);
        Assert.Equal(54, list!.TotalCount);

        // Offre par aventure (ADR-0021) : 1re aventure de chaque classe gratuite (9 × 8 étapes), première étape gratuite
        // dans les 27 autres aventures, le reste Premium.
        var db = scope.ServiceProvider.GetRequiredService<MathQuizDbContext>();
        Assert.Equal(72 + 27, await db.Stages.CountAsync(s => s.AccessTier == MathQuiz.Domain.Education.AccessTier.Free));
        Assert.Equal(288 - 99, await db.Stages.CountAsync(s => s.AccessTier == MathQuiz.Domain.Education.AccessTier.Premium));
    }

    [Fact]
    public async Task ContentImport_RejectsAnUnknownAdventureOffer()
    {
        var root = Path.Combine(Path.GetTempPath(), $"mq-content-{Guid.NewGuid():N}");
        try
        {
            foreach (var file in Directory.GetFiles(TestPaths.ContentRoot, "*.json", SearchOption.AllDirectories))
            {
                var target = Path.Combine(root, Path.GetRelativePath(TestPaths.ContentRoot, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }

            var world = Path.Combine(root, "Worlds", "01-CP.json");
            File.WriteAllText(world, File.ReadAllText(world).Replace("\"access\": \"Free\"", "\"access\": \"Gratuit\"", StringComparison.Ordinal));

            using var scope = factory.Services.CreateScope();
            var report = await scope.ServiceProvider.GetRequiredService<ContentImporter>().ImportAsync(root, CancellationToken.None);
            Assert.Contains(report.Errors, e => e.Contains("01-CP.json", StringComparison.Ordinal) && e.Contains("Gratuit", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Generate_WithSeed_IsDeterministicAndNeverLeaksAnswer()
    {
        var request = new GenerateExercisesRequest("CE2-MUL-001", Seed: 4242, Count: 3);
        var first = await _client.PostAsJsonAsync("/api/v1/exercises/generate", request);
        var second = await _client.PostAsJsonAsync("/api/v1/exercises/generate", request);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var raw = await first.Content.ReadAsStringAsync();
        Assert.Equal(raw, await second.Content.ReadAsStringAsync());
        Assert.DoesNotContain("correctAnswer", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("explanation", raw, StringComparison.OrdinalIgnoreCase);

        var exercises = JsonSerializer.Deserialize<List<PlayableExerciseDto>>(raw, Json)!;
        Assert.Equal([4242L, 4243L, 4244L], exercises.Select(e => e.Seed!.Value));
    }

    [Fact]
    public async Task Validate_Template_CorrectAndIncorrectAnswers()
    {
        var generated = await GenerateAsync("CE2-MUL-001", 777);
        var match = MultiplicationRegex().Match(generated.Question);
        var product = int.Parse(match.Groups[1].Value) * int.Parse(match.Groups[2].Value);

        var correct = await ValidateAsync(new ValidateAnswerRequest("CE2-MUL-001", product.ToString(), 777));
        Assert.True(correct.IsCorrect);
        Assert.Equal(10, correct.ExperienceEarned);
        Assert.Equal(product.ToString(), correct.CorrectAnswer);

        // Réponse fausse : ni réponse ni explication révélées, aucun XP, retour bienveillant.
        var wrongFirst = await ValidateAsync(new ValidateAnswerRequest("CE2-MUL-001", (product + 1).ToString(), 777));
        Assert.False(wrongFirst.IsCorrect);
        Assert.Null(wrongFirst.CorrectAnswer);
        Assert.Null(wrongFirst.Explanation);
        Assert.Equal(0, wrongFirst.ExperienceEarned);

        // Réussite avec indice : XP réduits mais jamais nuls.
        var withHint = await ValidateAsync(new ValidateAnswerRequest("CE2-MUL-001", product.ToString(), 777, HintUsed: true));
        Assert.Equal(7, withHint.ExperienceEarned);
    }

    [Fact]
    public async Task Validate_Anonymous_NeverRevealsAnswerBeforeSuccess_EvenIfClientClaimsLaterAttempt()
    {
        // Sans compte, le serveur n'a pas d'historique : un numéro d'essai envoyé par le client est ignoré,
        // sinon cet appel donnerait la réponse de n'importe quelle question (y compris celle d'une partie).
        for (var i = 0; i < 3; i++)
        {
            var response = await _client.PostAsJsonAsync(
                "/api/v1/exercises/validate", new { exerciseCode = "CE2-MUL-001", answer = "-1", seed = 777, attemptNumber = 2 });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = (await response.Content.ReadFromJsonAsync<AnswerResultDto>(Json))!;
            Assert.False(result.IsCorrect);
            Assert.Null(result.CorrectAnswer);
            Assert.Null(result.Explanation);
        }
    }

    [Fact]
    public async Task Validate_Template_WithoutSeed_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/exercises/validate", new ValidateAnswerRequest("CE2-MUL-001", "12"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty("seed", out _));
    }

    [Fact]
    public async Task FixedExercise_PlayAndValidateWithCommonError()
    {
        var exercise = await _client.GetFromJsonAsync<PlayableExerciseDto>("/api/v1/exercises/CM2-FRA-001", Json);
        Assert.Equal("MultipleChoice", exercise!.Presentation);
        Assert.Equal(4, exercise.Choices.Count);

        var ok = await ValidateAsync(new ValidateAnswerRequest("CM2-FRA-001", "5/7"));
        Assert.True(ok.IsCorrect);
        Assert.Equal(20, ok.ExperienceEarned);

        var error = await ValidateAsync(new ValidateAnswerRequest("CM2-FRA-001", "5/14"));
        Assert.Equal("AddedDenominators", error.ErrorCode);
    }

    [Theory]
    [InlineData("/api/v1/exercises/NOPE-000")]
    public async Task UnknownExercise_Returns404(string url) =>
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(url)).StatusCode);

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public async Task Generate_InvalidCount_Returns400(int count)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/exercises/generate", new GenerateExercisesRequest("CE2-MUL-001", 1, count));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Generate_MalformedJson_Returns400()
    {
        using var content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json");
        var response = await _client.PostAsync("/api/v1/exercises/generate", content);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Responses_CarrySecurityHeaders()
    {
        var response = await _client.GetAsync("/api/v1/school-levels");
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HomePage_IsTheGame_AndDevToolsAreOffByDefault()
    {
        var html = await _client.GetStringAsync("/");
        Assert.Contains("<title>MathQuiz – ma carte</title>", html, StringComparison.Ordinal);

        // Sans DevTools:Enabled (cas de la production) : banc d'essai introuvable, outils de la page désactivés (ADR-0024).
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(new Uri("/index.html", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(new Uri("/APP.JS", UriKind.Relative))).StatusCode);
        var config = await _client.GetFromJsonAsync<ClientConfigDto>("/api/v1/client-config", Json);
        Assert.False(config!.DevTools);
    }

    private async Task<PlayableExerciseDto> GenerateAsync(string code, long seed)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/exercises/generate", new GenerateExercisesRequest(code, seed));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<PlayableExerciseDto>>(Json))!.Single();
    }

    private async Task<AnswerResultDto> ValidateAsync(ValidateAnswerRequest request)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/exercises/validate", request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AnswerResultDto>(Json))!;
    }

    [GeneratedRegex(@"^(\d+) × (\d+) = \?$")]
    private static partial Regex MultiplicationRegex();
}

public sealed class PublishedOnlyTests(PublishedOnlyApiFactory factory) : IClassFixture<PublishedOnlyApiFactory>
{
    [Fact]
    public async Task UnpublishedContent_IsNotServed()
    {
        var client = factory.CreateClient();
        var list = await client.GetFromJsonAsync<PagedResult<ExerciseSummaryDto>>("/api/v1/exercises", new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(0, list!.TotalCount);

        var response = await client.PostAsJsonAsync("/api/v1/exercises/generate", new GenerateExercisesRequest("CE2-MUL-001", 1));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

public sealed class RateLimitingTests(RateLimitedApiFactory factory) : IClassFixture<RateLimitedApiFactory>
{
    [Fact]
    public async Task Generate_IsRateLimited()
    {
        var client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
        {
            var response = await client.PostAsJsonAsync("/api/v1/exercises/generate", new GenerateExercisesRequest("CE2-MUL-001", i));
            statuses.Add(response.StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }
}
