using MathQuest.Application.Accounts;
using MathQuest.Application.Common;
using MathQuest.Contracts;
using MathQuest.Domain.Gaming;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MathQuest.Application.Gaming;

/// <summary>
/// Reprise d'une partie invité dans un profil enfant (ADR-0020) : quand un parent crée le compte, la sauvegarde invité
/// gardée par le navigateur (chiffrée et signée par le serveur, ADR-0019) devient le point de départ du nouveau profil.
/// </summary>
public sealed class GuestTransferService(
    IApplicationDbContext db,
    FamilyService family,
    StageService stages,
    TimeProvider timeProvider,
    IOptions<GuestSessionOptions> options)
{
    /// <summary>
    /// Importe la sauvegarde (déjà vérifiée par l'API) dans un profil enfant du parent. Le profil doit être neuf (aucun
    /// point, aucune étape, aucune réponse) : la reprise est un point de départ, pas une fusion, ce qui empêche
    /// d'importer deux fois la même partie ou d'additionner plusieurs sauvegardes.
    /// </summary>
    public async Task<GuestProgressImportDto> ImportAsync(
        Guid parentAccountId, Guid childId, GuestProgressSnapshot? saved, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        if (saved is null) throw RequestValidationException.For("save", "Sauvegarde invité illisible ou modifiée.");
        if (!string.Equals(saved.SchoolLevel, child.SchoolLevelCode, StringComparison.Ordinal))
        {
            throw new ConflictException("guest-save-level-mismatch",
                $"La partie invité est en {saved.SchoolLevel} : elle ne peut être reprise que dans un profil de la même classe.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (!GuestPlayService.IsUsable(saved, child.SchoolLevelCode, now, options.Value.SaveLifetime))
        {
            throw new ConflictException("guest-save-expired", "Cette partie invité est trop ancienne pour être reprise.");
        }

        var hasProgress = child.TotalExperience > 0
            || await db.StageProgress.AnyAsync(p => p.ChildProfileId == child.Id, cancellationToken)
            || await db.ExerciseAttempts.AnyAsync(a => a.ChildProfileId == child.Id, cancellationToken);
        if (hasProgress)
        {
            throw new ConflictException("child-has-progress", "Une partie invité ne peut être reprise que dans un profil qui n'a pas encore joué.");
        }

        var usable = await GuestPlayService.UsableStagesAsync(stages, saved, cancellationToken);
        foreach (var stage in usable)
        {
            db.StageProgress.Add(ChildStageProgress.Restore(
                child.Id, stage.Code, stage.BestStars, stage.BestScorePercent, stage.CompletedCount, saved.SavedAtUtc));
        }

        child.AddExperience(GuestPlayService.RestorableExperience(saved));
        await db.SaveChangesAsync(cancellationToken);
        return new GuestProgressImportDto(usable.Count, usable.Sum(s => s.BestStars), child.TotalExperience);
    }
}
