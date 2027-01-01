using MathQuiz.Application.Gaming;

namespace MathQuiz.UnitTests;

/// <summary>Réglages de la publicité (ADR-0025) : jamais d'image chargée chez un tiers.</summary>
public class AdOptionsTests
{
    [Theory]
    [InlineData("img/school.jpg", 2, 5, true)]
    [InlineData("https://regie.example/pub.jpg", 2, 5, false)]
    [InlineData("//regie.example/pub.jpg", 2, 5, false)]
    [InlineData("img/../secret.jpg", 2, 5, false)]
    [InlineData("img/school.jpg", 0, 5, false)]
    [InlineData("img/school.jpg", 2, 30, false)]
    public void IsValid_RequiresLocalImages_AndACloseableAd(string image, int every, int closeAfter, bool expected)
    {
        var options = new AdOptions
        {
            EveryStages = every,
            CloseAfterSeconds = closeAfter,
            Items = [new AdItemOptions { Advertiser = "Annonceur", Title = "Titre", ImageUrl = image }],
        };
        Assert.Equal(expected, options.IsValid());
    }
}
