using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MathQuiz.Contracts;

namespace MathQuiz.IntegrationTests;

/// <summary>Outils de développement activés : banc d'essai servi et signalé à la page (ADR-0024).</summary>
public sealed class DevToolsTests(DevToolsApiFactory factory) : IClassFixture<DevToolsApiFactory>
{
    [Fact]
    public async Task DevTools_ServeTheExerciseBench_AndTellThePage()
    {
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/index.html", UriKind.Relative))).StatusCode);
        var config = await client.GetFromJsonAsync<ClientConfigDto>("/api/v1/client-config", new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.True(config!.DevTools);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/jeu.html")]
    public async Task HtmlPages_AreRecheckedByTheBrowser_SoAnUpdateIsSeenAtOnce(string path)
    {
        var response = await factory.CreateClient().GetAsync(new Uri(path, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoCache);
    }
}
