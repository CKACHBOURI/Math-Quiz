using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Options;

namespace MathQuest.Infrastructure.Identity;

/// <summary>Configuration de l'envoi des e-mails transactionnels (confirmation d'adresse, mot de passe oublié).</summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>« PickupDirectory » (développement/tests : fichiers dans un dossier local) ou « Smtp ».</summary>
    public string Mode { get; set; } = "Smtp";

    public string? PickupDirectory { get; set; }

    public string From { get; set; } = "MathQuest <no-reply@localhost>";

    /// <summary>URL publique de l'API, utilisée pour construire le lien de confirmation (ex. https://api.exemple.fr).</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5080";

    public string? SmtpHost { get; set; }

    public int SmtpPort { get; set; } = 587;

    public bool SmtpEnableSsl { get; set; } = true;

    /// <summary>Identifiant SMTP : à fournir par variable d'environnement ou coffre de secrets, jamais dans Git.</summary>
    public string? SmtpUserName { get; set; }

    /// <summary>Mot de passe SMTP : à fournir par variable d'environnement ou coffre de secrets, jamais dans Git.</summary>
    public string? SmtpPassword { get; set; }
}

/// <summary>E-mails envoyés au parent. Ne sont jamais journalisés (ils contiennent des liens et codes à usage unique).</summary>
public interface IAccountEmailSender
{
    Task SendEmailConfirmationAsync(string email, string confirmationLink, CancellationToken cancellationToken);

    Task SendPasswordResetCodeAsync(string email, string resetCode, CancellationToken cancellationToken);
}

/// <summary>Rédaction des e-mails ; le transport est fourni par les classes dérivées.</summary>
public abstract class AccountEmailSender : IAccountEmailSender
{
    public Task SendEmailConfirmationAsync(string email, string confirmationLink, CancellationToken cancellationToken) =>
        SendAsync(
            email,
            "MathQuest — confirmez votre adresse e-mail",
            $"""
             Bonjour,

             Pour activer votre compte parent MathQuest, confirmez votre adresse en ouvrant ce lien :
             {confirmationLink}

             Si vous n'avez pas créé de compte, ignorez ce message : aucun compte ne sera activé.

             L'équipe MathQuest
             """,
            cancellationToken);

    public Task SendPasswordResetCodeAsync(string email, string resetCode, CancellationToken cancellationToken) =>
        SendAsync(
            email,
            "MathQuest — réinitialisation du mot de passe",
            $"""
             Bonjour,

             Voici votre code de réinitialisation du mot de passe (valable 2 heures) :
             {resetCode}

             Si vous n'êtes pas à l'origine de cette demande, ignorez ce message : votre mot de passe reste inchangé.

             L'équipe MathQuest
             """,
            cancellationToken);

    protected abstract Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken);
}

/// <summary>Écrit chaque e-mail dans un fichier texte (développement et tests uniquement ; interdit en production).</summary>
public sealed class PickupDirectoryEmailSender(IOptions<EmailOptions> options, TimeProvider timeProvider) : AccountEmailSender
{
    protected override async Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        var directory = options.Value.PickupDirectory
            ?? throw new InvalidOperationException("Email:PickupDirectory n'est pas renseigné.");
        Directory.CreateDirectory(directory);
        var stamp = timeProvider.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
        var path = Path.Combine(directory, $"{stamp}-{Guid.NewGuid():N}.eml");
        var content = $"From: {options.Value.From}\nTo: {to}\nSubject: {subject}\n\n{body}\n";
        await File.WriteAllTextAsync(path, content, Encoding.UTF8, cancellationToken);
    }
}

/// <summary>Envoi par un relais SMTP authentifié (TLS).</summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : AccountEmailSender
{
    protected override async Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.SmtpHost)) throw new InvalidOperationException("Email:SmtpHost n'est pas renseigné.");

        using var message = new MailMessage
        {
            From = new MailAddress(settings.From),
            Subject = subject,
            Body = body,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };
        message.To.Add(new MailAddress(to));

        using var client = new SmtpClient(settings.SmtpHost, settings.SmtpPort) { EnableSsl = settings.SmtpEnableSsl };
        if (!string.IsNullOrEmpty(settings.SmtpUserName))
        {
            client.Credentials = new NetworkCredential(settings.SmtpUserName, settings.SmtpPassword);
        }

        await client.SendMailAsync(message, cancellationToken);
    }
}
