using System.Security.Cryptography;
using System.Text.Json;
using MathQuest.Application.Gaming;
using Microsoft.AspNetCore.DataProtection;

namespace MathQuest.WebApi.Infrastructure;

/// <summary>
/// Chiffre et signe la sauvegarde de progression invité (ADR-0019) avec la protection des données d'ASP.NET Core :
/// le navigateur la garde sans pouvoir la lire ni la modifier. Une sauvegarde altérée, trop longue ou produite avec
/// d'autres clés est simplement ignorée (la session repart de zéro).
/// </summary>
internal sealed class GuestSaveProtector(IDataProtectionProvider provider)
{
    public const int MaxLength = 16_384;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly IDataProtector _protector = provider.CreateProtector("MathQuest.GuestSave.v1");

    public string Protect(GuestProgressSnapshot snapshot) => _protector.Protect(JsonSerializer.Serialize(snapshot, Json));

    public GuestProgressSnapshot? TryUnprotect(string? save)
    {
        if (string.IsNullOrWhiteSpace(save) || save.Length > MaxLength) return null;
        try
        {
            return JsonSerializer.Deserialize<GuestProgressSnapshot>(_protector.Unprotect(save), Json);
        }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException or NotSupportedException)
        {
            return null;
        }
    }
}
