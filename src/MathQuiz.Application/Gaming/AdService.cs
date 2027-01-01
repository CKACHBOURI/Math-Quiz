using MathQuiz.Application.Accounts;
using MathQuiz.Contracts;
using Microsoft.Extensions.Options;

namespace MathQuiz.Application.Gaming;

/// <summary>Publicité entre deux étapes pour les joueurs sans abonnement (ADR-0025).</summary>
public sealed class AdOptions
{
    public const string SectionName = "Ads";

    public bool Enabled { get; set; }

    /// <summary>Une publicité toutes les N étapes réussies.</summary>
    public int EveryStages { get; set; } = 2;

    /// <summary>Délai avant de pouvoir fermer la publicité (5 secondes au plus).</summary>
    public int CloseAfterSeconds { get; set; } = 5;

    public List<AdItemOptions> Items { get; set; } = [];

    /// <summary>
    /// Réglages acceptables : les images sont hébergées par MathQuiz. Une image prise ailleurs transmettrait l'adresse IP
    /// de l'enfant à un tiers.
    /// </summary>
    public bool IsValid() =>
        EveryStages >= 1 && CloseAfterSeconds is >= 0 and <= 5
        && Items.TrueForAll(i => i.Advertiser.Length > 0 && i.Title.Length > 0
            && i.ImageUrl.StartsWith("img/", StringComparison.Ordinal) && !i.ImageUrl.Contains("..", StringComparison.Ordinal));
}

public sealed class AdItemOptions
{
    /// <summary>Annonceur, toujours affiché.</summary>
    public string Advertiser { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    /// <summary>Image hébergée par MathQuiz (« img/… »).</summary>
    public string ImageUrl { get; set; } = string.Empty;
}

/// <summary>
/// Choisit la publicité à montrer après une étape. Aucun ciblage ni suivi : les annonces tournent dans l'ordre, sans tenir
/// compte du joueur, et rien n'est enregistré sur ce qu'il a vu.
/// </summary>
public sealed class AdService(IOptions<AdOptions> options)
{
    /// <param name="access">Droits du joueur : un abonné ne voit jamais de publicité.</param>
    /// <param name="passedRuns">Nombre d'étapes réussies par le joueur, celle qui vient de finir comprise.</param>
    public AdDto? Next(AccessContext access, int passedRuns)
    {
        var ads = options.Value;
        if (!ads.Enabled || access.HasPremium || ads.Items.Count == 0 || passedRuns <= 0 || passedRuns % ads.EveryStages != 0) return null;
        var item = ads.Items[((passedRuns / ads.EveryStages) - 1) % ads.Items.Count];
        return new AdDto(item.Advertiser, item.Title, item.Text, item.ImageUrl, ads.CloseAfterSeconds);
    }
}
