using System.Security.Cryptography;
using MathQuiz.Domain.Gaming;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace MathQuiz.Application.Gaming;

/// <summary>Réglages du mode invité (ADR-0018).</summary>
public sealed class GuestSessionOptions
{
    public const string SectionName = "GuestSessions";

    /// <summary>Le mode invité peut être coupé (ex. charge trop forte) : la création de session est alors refusée.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Nombre maximal de sessions invité gardées en mémoire ; au-delà, les moins récemment utilisées sont oubliées.</summary>
    public int MaxSessions { get; set; } = 5_000;

    /// <summary>Une session non utilisée pendant ce délai est effacée.</summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromHours(2);

    /// <summary>Durée de vie maximale d'une session, même utilisée sans arrêt.</summary>
    public TimeSpan MaxLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Parties non terminées gardées par session (les plus anciennes sont abandonnées).</summary>
    public int MaxOpenRuns { get; set; } = 3;

    /// <summary>Une sauvegarde de progression plus ancienne n'est plus reprise (ADR-0019).</summary>
    public TimeSpan SaveLifetime { get; set; } = TimeSpan.FromDays(90);
}

/// <summary>
/// Progression d'une session invité, gardée par le navigateur entre deux visites (ADR-0019). Le client ne la reçoit
/// que chiffrée et signée par le serveur : il ne peut ni la lire ni la modifier. Aucune donnée personnelle.
/// </summary>
public sealed record GuestProgressSnapshot(int Version, string SchoolLevel, int TotalExperience, DateTime SavedAtUtc, IReadOnlyList<GuestStageSnapshot> Stages)
{
    public const int CurrentVersion = 1;
}

public sealed record GuestStageSnapshot(string Code, int BestStars, int BestScorePercent, int CompletedCount);

/// <summary>
/// Session de jeu anonyme : aucune donnée personnelle (ni pseudonyme, ni e-mail, ni appareil), seulement une classe
/// et la progression de la session. Elle n'existe qu'en mémoire du serveur et disparaît à son expiration.
/// </summary>
public sealed class GuestSession
{
    internal GuestSession(string token, string schoolLevelCode)
    {
        Token = token;
        SchoolLevelCode = schoolLevelCode;
    }

    /// <summary>Identifiant interne, utilisé comme « profil » par les règles de progression des stages.</summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>Jeton secret (256 bits aléatoires) présenté par le client dans l'en-tête de chaque requête.</summary>
    public string Token { get; }

    public string SchoolLevelCode { get; }

    public int TotalExperience { get; private set; }

    /// <summary>Une seule requête à la fois par session : les réponses envoyées en parallèle sont traitées l'une après l'autre.</summary>
    internal SemaphoreSlim Gate { get; } = new(1, 1);

    internal Dictionary<string, ChildStageProgress> Stages { get; } = new(StringComparer.Ordinal);

    internal List<GuestRun> Runs { get; } = [];

    /// <summary>Étapes réussies pendant la session, pour la fréquence de la publicité (ADR-0025).</summary>
    internal int PassedRuns { get; set; }

    /// <summary>Instances d'exercice (code + seed) ayant déjà rapporté des points dans cette session.</summary>
    internal HashSet<string> RewardedInstances { get; } = new(StringComparer.Ordinal);

    internal void AddExperience(int points)
    {
        if (points < 0) throw new ArgumentOutOfRangeException(nameof(points), "Les points d'expérience ne peuvent pas être retirés.");
        TotalExperience = checked(TotalExperience + points);
    }
}

/// <summary>Partie d'un invité, tenue par le serveur comme celle d'un enfant (questions, seeds, essais).</summary>
internal sealed class GuestRun(string stageCode, List<StageService.RunQuestion> questions)
{
    public Guid Id { get; } = Guid.NewGuid();

    public string StageCode { get; } = stageCode;

    public List<StageService.RunQuestion> Questions { get; } = questions;

    public int ExperienceEarned { get; set; }

    public bool IsCompleted { get; set; }
}

/// <summary>
/// Sessions invité en mémoire (cache dédié, de taille bornée). Rien n'est écrit en base : un redémarrage du serveur
/// efface toutes les sessions, ce qui est acceptable pour un mode d'essai.
/// </summary>
public sealed class GuestSessionStore : IDisposable
{
    public const int MaxTokenLength = 128;

    private readonly GuestSessionOptions _options;
    private readonly MemoryCache _cache;

    public GuestSessionStore(IOptions<GuestSessionOptions> options)
    {
        _options = options.Value;
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = Math.Max(1, _options.MaxSessions) });
    }

    public bool Enabled => _options.Enabled;

    public int MaxOpenRuns => Math.Max(1, _options.MaxOpenRuns);

    /// <summary>Crée une session, ou renvoie null si le cache est plein (compactage en cours).</summary>
    public GuestSession? Create(string schoolLevelCode)
    {
        var session = new GuestSession(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(), schoolLevelCode);
        _cache.Set(session.Token, session, new MemoryCacheEntryOptions
        {
            Size = 1,
            SlidingExpiration = _options.IdleTimeout,
            AbsoluteExpirationRelativeToNow = _options.MaxLifetime,
        });
        return _cache.TryGetValue(session.Token, out _) ? session : null;
    }

    public bool TryGet(string? token, out GuestSession session)
    {
        session = null!;
        return !string.IsNullOrEmpty(token) && token.Length <= MaxTokenLength && _cache.TryGetValue(token, out session!);
    }

    public void Remove(string token) => _cache.Remove(token);

    public void Dispose() => _cache.Dispose();
}
