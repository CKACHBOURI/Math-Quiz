namespace MathQuest.Domain.Common;

/// <summary>Entité de base : identifiant technique, horodatage UTC et jeton de concurrence optimiste.</summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Incrémenté à chaque modification ; sert de jeton de concurrence optimiste.</summary>
    public long RowVersion { get; set; }
}

/// <summary>Violation d'une règle métier.</summary>
public sealed class DomainException(string message) : Exception(message);
