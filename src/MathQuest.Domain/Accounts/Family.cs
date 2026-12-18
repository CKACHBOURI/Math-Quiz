using System.Text.RegularExpressions;
using MathQuest.Domain.Common;

namespace MathQuest.Domain.Accounts;

/// <summary>
/// Profil de jeu d'un enfant, rattaché au compte d'un parent. Minimisation des données (RGPD) : ni nom réel,
/// ni date de naissance, ni e-mail ; seulement un pseudonyme, un niveau scolaire et un avatar.
/// </summary>
public sealed partial class ChildProfile : Entity
{
    public const int DisplayNameMinLength = 2;
    public const int DisplayNameMaxLength = 20;

    private ChildProfile()
    {
    }

    public Guid ParentAccountId { get; private set; }

    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>Code du niveau scolaire (CP … 3E).</summary>
    public string SchoolLevelCode { get; private set; } = string.Empty;

    /// <summary>Code d'avatar choisi dans le catalogue du jeu (jamais une photo).</summary>
    public string AvatarCode { get; private set; } = string.Empty;

    /// <summary>Total des points d'expérience gagnés (jamais négatif).</summary>
    public int TotalExperience { get; private set; }

    public static ChildProfile Create(Guid parentAccountId, string displayName, string schoolLevelCode, string avatarCode)
    {
        if (parentAccountId == Guid.Empty) throw new DomainException("Le profil enfant doit être rattaché à un compte parent.");
        var profile = new ChildProfile { ParentAccountId = parentAccountId };
        profile.Update(displayName, schoolLevelCode, avatarCode);
        return profile;
    }

    public void Update(string displayName, string schoolLevelCode, string avatarCode)
    {
        DisplayName = ValidateDisplayName(displayName);
        if (string.IsNullOrWhiteSpace(schoolLevelCode) || schoolLevelCode.Length > 16)
        {
            throw new DomainException("Niveau scolaire invalide.");
        }

        if (string.IsNullOrWhiteSpace(avatarCode) || !AvatarCodeRegex().IsMatch(avatarCode))
        {
            throw new DomainException("Code d'avatar invalide.");
        }

        SchoolLevelCode = schoolLevelCode;
        AvatarCode = avatarCode;
    }

    public void AddExperience(int points)
    {
        if (points < 0) throw new DomainException("Les points d'expérience ne peuvent pas être retirés.");
        TotalExperience = checked(TotalExperience + points);
    }

    /// <summary>
    /// Pseudonyme : lettres, chiffres, espace, tiret et apostrophe. Refuse ce qui ressemble à une donnée de contact
    /// (arobase, suite de 6 chiffres ou plus) pour éviter qu'un enfant y saisisse un e-mail ou un téléphone.
    /// </summary>
    public static string ValidateDisplayName(string displayName)
    {
        var name = (displayName ?? string.Empty).Trim();
        if (name.Length is < DisplayNameMinLength or > DisplayNameMaxLength)
        {
            throw new DomainException($"Le pseudonyme doit contenir entre {DisplayNameMinLength} et {DisplayNameMaxLength} caractères.");
        }

        if (!DisplayNameRegex().IsMatch(name))
        {
            throw new DomainException("Le pseudonyme ne peut contenir que des lettres, des chiffres, des espaces, des tirets et des apostrophes.");
        }

        if (ContactLikeRegex().IsMatch(name))
        {
            throw new DomainException("Le pseudonyme ne doit pas contenir de numéro de téléphone.");
        }

        return name;
    }

    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} '\-]*$")]
    private static partial Regex DisplayNameRegex();

    [GeneratedRegex(@"\d{6,}")]
    private static partial Regex ContactLikeRegex();

    [GeneratedRegex(@"^[a-z0-9\-]{1,32}$")]
    private static partial Regex AvatarCodeRegex();
}

/// <summary>Objet d'un consentement recueilli auprès du parent.</summary>
public enum ConsentType
{
    /// <summary>Acceptation des conditions générales d'utilisation.</summary>
    TermsOfService,

    /// <summary>Prise de connaissance de la politique de confidentialité.</summary>
    PrivacyPolicy,

    /// <summary>Consentement au traitement des données de jeu des enfants rattachés au compte.</summary>
    ChildDataProcessing,

    /// <summary>Attestation d'être majeur et titulaire de l'autorité parentale (ou représentant légal).</summary>
    ParentalAuthority,

    /// <summary>
    /// Demande d'accès immédiat au contenu Premium acheté sur le site, avec renonciation au délai de rétractation de
    /// 14 jours (contenu numérique fourni immédiatement) ; recueillie à chaque paiement web (ADR-0023).
    /// </summary>
    ImmediateAccessWaiver,
}

/// <summary>
/// Trace d'un consentement : objet, version du document accepté, date. Jamais d'adresse IP ni d'empreinte d'appareil
/// (minimisation). Un retrait est daté et ne supprime pas la trace.
/// </summary>
public sealed class ConsentRecord : Entity
{
    private ConsentRecord()
    {
    }

    public Guid ParentAccountId { get; private set; }

    public ConsentType Type { get; private set; }

    /// <summary>Version des documents juridiques acceptés (ex. « 2026-12 »).</summary>
    public string DocumentVersion { get; private set; } = string.Empty;

    public DateTime GivenAtUtc { get; private set; }

    public DateTime? WithdrawnAtUtc { get; private set; }

    public bool IsActive => WithdrawnAtUtc is null;

    public static ConsentRecord Give(Guid parentAccountId, ConsentType type, string documentVersion, DateTime nowUtc)
    {
        if (parentAccountId == Guid.Empty) throw new DomainException("Consentement sans compte parent.");
        if (string.IsNullOrWhiteSpace(documentVersion) || documentVersion.Length > 32)
        {
            throw new DomainException("Version de document invalide.");
        }

        return new ConsentRecord { ParentAccountId = parentAccountId, Type = type, DocumentVersion = documentVersion, GivenAtUtc = nowUtc };
    }

    public void Withdraw(DateTime nowUtc)
    {
        if (WithdrawnAtUtc is not null) return;
        WithdrawnAtUtc = nowUtc;
    }
}
