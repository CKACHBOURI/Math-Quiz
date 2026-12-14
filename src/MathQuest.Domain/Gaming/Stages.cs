using MathQuest.Domain.Common;
using MathQuest.Domain.Education;

namespace MathQuest.Domain.Gaming;

/// <summary>Monde du jeu : un par niveau scolaire, composé de stages à franchir dans l'ordre.</summary>
public sealed class GameWorld : Entity
{
    public required string Code { get; set; }

    public required string Title { get; set; }

    public string? Description { get; set; }

    /// <summary>Niveau scolaire couvert (CP … 3E).</summary>
    public required string SchoolLevelCode { get; set; }

    public int Order { get; set; }

    /// <summary>Clé d'ambiance graphique (prairie, forêt…) interprétée par le client.</summary>
    public required string Theme { get; set; }
}

/// <summary>
/// Stage : une suite courte de questions tirées d'exercices du catalogue (<see cref="RoundsJson"/>).
/// Il est Premium dès qu'un de ses exercices l'est.
/// </summary>
public sealed class GameStage : Entity
{
    public required string Code { get; set; }

    public Guid WorldId { get; set; }

    public GameWorld? World { get; set; }

    /// <summary>Position dans le monde (1 = premier stage, toujours ouvert).</summary>
    public int Order { get; set; }

    public required string Title { get; set; }

    public string? Description { get; set; }

    /// <summary>Stage « défi » de fin de monde.</summary>
    public bool IsChallenge { get; set; }

    /// <summary>Manches : [{ "exercise": code, "count": n }] (JSON validé à l'import).</summary>
    public required string RoundsJson { get; set; }

    public int QuestionCount { get; set; }

    public AccessTier AccessTier { get; set; } = AccessTier.Premium;
}

/// <summary>
/// Barème d'un stage en mode évaluation (ADR-0017) : une seule réponse par question, juste ou fausse, sans pénalité.
/// La note va de 0 à 5 étoiles, proportionnelle aux bonnes réponses (arrondie) : 5 questions → 1 étoile par bonne réponse.
/// Une étoile suffit à réussir le stage et à ouvrir le suivant.
/// </summary>
public static class StageScoring
{
    public const int MaxStars = 5;
    public const int ExperiencePerNewStar = 10;

    public static int ScorePercent(int correct, int questionCount)
    {
        Validate(correct, questionCount);
        return correct * 100 / questionCount;
    }

    public static int Stars(int correct, int questionCount)
    {
        Validate(correct, questionCount);
        return (int)Math.Round(correct * (double)MaxStars / questionCount, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Points (bonnes réponses) retrouvés à partir du meilleur pourcentage enregistré : le pourcentage est arrondi à
    /// l'entier inférieur, l'erreur reste sous 0,15 point pour 15 questions au plus, donc l'arrondi redonne le compte exact.
    /// </summary>
    public static int Points(int scorePercent, int questionCount) =>
        Math.Clamp((int)Math.Round(scorePercent * questionCount / 100.0, MidpointRounding.AwayFromZero), 0, Math.Max(0, questionCount));

    private static void Validate(int correct, int questionCount)
    {
        if (questionCount <= 0) throw new DomainException("Un stage contient au moins une question.");
        if (correct < 0 || correct > questionCount) throw new DomainException("Résultats de stage incohérents.");
    }
}

/// <summary>Meilleur résultat d'un enfant sur un stage (sert au déverrouillage du stage suivant).</summary>
public sealed class ChildStageProgress : Entity
{
    private ChildStageProgress()
    {
    }

    public Guid ChildProfileId { get; private set; }

    public string StageCode { get; private set; } = string.Empty;

    public int BestStars { get; private set; }

    public int BestScorePercent { get; private set; }

    /// <summary>Nombre de parties terminées (réussies ou non).</summary>
    public int CompletedCount { get; private set; }

    public DateTime? FirstPassedAtUtc { get; private set; }

    public DateTime LastPlayedAtUtc { get; private set; }

    public bool IsPassed => BestStars >= 1;

    public static ChildStageProgress Start(Guid childProfileId, string stageCode)
    {
        if (childProfileId == Guid.Empty) throw new DomainException("Progression de stage sans profil enfant.");
        return new ChildStageProgress { ChildProfileId = childProfileId, StageCode = stageCode };
    }

    /// <summary>
    /// Progression reprise d'une sauvegarde (mode invité, ADR-0019) : meilleur résultat et nombre de parties, datés de
    /// la sauvegarde. Les valeurs sont contrôlées comme celles d'une partie.
    /// </summary>
    public static ChildStageProgress Restore(Guid childProfileId, string stageCode, int bestStars, int bestScorePercent, int completedCount, DateTime savedAtUtc)
    {
        if (bestStars < 0 || bestStars > StageScoring.MaxStars || bestScorePercent is < 0 or > 100 || completedCount < 0)
        {
            throw new DomainException("Progression de stage invalide.");
        }

        var progress = Start(childProfileId, stageCode);
        progress.BestStars = bestStars;
        progress.BestScorePercent = bestScorePercent;
        progress.CompletedCount = completedCount;
        progress.LastPlayedAtUtc = savedAtUtc;
        if (bestStars >= 1) progress.FirstPassedAtUtc = savedAtUtc;
        return progress;
    }

    /// <summary>Enregistre une partie terminée et renvoie le nombre de nouvelles étoiles (jamais négatif).</summary>
    public int RegisterCompletion(int stars, int scorePercent, DateTime nowUtc)
    {
        if (stars < 0 || stars > StageScoring.MaxStars || scorePercent is < 0 or > 100) throw new DomainException("Résultat de stage invalide.");
        var gained = Math.Max(0, stars - BestStars);
        BestStars = Math.Max(BestStars, stars);
        BestScorePercent = Math.Max(BestScorePercent, scorePercent);
        CompletedCount++;
        LastPlayedAtUtc = nowUtc;
        if (stars >= 1 && FirstPassedAtUtc is null) FirstPassedAtUtc = nowUtc;
        return gained;
    }
}

/// <summary>
/// Partie d'un stage. Les questions (exercice + seed) sont tirées par le serveur au lancement et conservées dans
/// <see cref="QuestionsJson"/> avec le nombre d'essais : le client ne choisit ni les questions ni le numéro d'essai.
/// </summary>
public sealed class StageRun : Entity
{
    private StageRun()
    {
    }

    public Guid ChildProfileId { get; private set; }

    public string StageCode { get; private set; } = string.Empty;

    public DateTime StartedAtUtc { get; private set; }

    public DateTime? CompletedAtUtc { get; private set; }

    public string QuestionsJson { get; set; } = "[]";

    public int QuestionCount { get; private set; }

    public int Stars { get; private set; }

    public int ScorePercent { get; private set; }

    /// <summary>Points gagnés pendant la partie (réponses + bonus d'étoiles).</summary>
    public int ExperienceEarned { get; private set; }

    public bool IsCompleted => CompletedAtUtc is not null;

    public static StageRun Start(Guid childProfileId, string stageCode, string questionsJson, int questionCount, DateTime nowUtc)
    {
        if (childProfileId == Guid.Empty) throw new DomainException("Partie sans profil enfant.");
        if (questionCount < 1) throw new DomainException("Un stage contient au moins une question.");
        return new StageRun
        {
            ChildProfileId = childProfileId,
            StageCode = stageCode,
            QuestionsJson = questionsJson,
            QuestionCount = questionCount,
            StartedAtUtc = nowUtc,
        };
    }

    public void AddExperience(int points)
    {
        if (points < 0) throw new DomainException("Les points d'expérience ne peuvent pas être retirés.");
        ExperienceEarned = checked(ExperienceEarned + points);
    }

    public void Complete(int stars, int scorePercent, DateTime nowUtc)
    {
        if (IsCompleted) throw new DomainException("Cette partie est déjà terminée.");
        if (stars < 0 || stars > StageScoring.MaxStars || scorePercent is < 0 or > 100) throw new DomainException("Résultat de stage invalide.");
        Stars = stars;
        ScorePercent = scorePercent;
        CompletedAtUtc = nowUtc;
    }
}
