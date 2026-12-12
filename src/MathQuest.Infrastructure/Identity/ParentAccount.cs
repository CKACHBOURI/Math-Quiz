using Microsoft.AspNetCore.Identity;

namespace MathQuest.Infrastructure.Identity;

/// <summary>
/// Compte parent (ASP.NET Core Identity). Seul l'adulte possède des identifiants ; les enfants n'ont qu'un profil
/// de jeu rattaché (voir <see cref="Domain.Accounts.ChildProfile"/>). Le numéro de téléphone et la double
/// authentification d'Identity ne sont pas utilisés : seule l'adresse e-mail est collectée.
/// </summary>
public sealed class ParentAccount : IdentityUser<Guid>
{
    public ParentAccount()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public DateTime CreatedAtUtc { get; set; }
}
