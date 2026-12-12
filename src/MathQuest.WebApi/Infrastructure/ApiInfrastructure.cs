using MathQuest.Application.Common;
using MathQuest.ExerciseEngine.Expressions;
using MathQuest.ExerciseEngine.Generation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MathQuest.WebApi.Infrastructure;

internal static class RateLimitPolicies
{
    public const string Exercises = "exercises";
}

/// <summary>
/// Traduit les exceptions applicatives en ProblemDetails (RFC 9457). Les erreurs inattendues renvoient
/// un message générique : aucun détail interne (pile, SQL, contenu) n'est exposé au client.
/// </summary>
internal sealed partial class ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails problem;
        switch (exception)
        {
            case RequestValidationException validation:
                problem = new HttpValidationProblemDetails(validation.Errors)
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Requête invalide.",
                };
                break;
            case NotFoundException notFound:
                problem = new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Ressource introuvable.", Detail = notFound.Message };
                break;
            case TemplateGenerationException or ExpressionException:
                LogContentError(logger, exception);
                problem = new ProblemDetails
                {
                    Status = StatusCodes.Status422UnprocessableEntity,
                    Title = "Contenu pédagogique invalide.",
                    Detail = "Cet exercice ne peut pas être généré. L'équipe pédagogique a été notifiée.",
                };
                break;
            case BadHttpRequestException badRequest:
                problem = new ProblemDetails { Status = badRequest.StatusCode, Title = "Requête invalide." };
                break;
            case OperationCanceledException when httpContext.RequestAborted.IsCancellationRequested:
                return true;
            default:
                LogUnhandled(logger, exception);
                problem = new ProblemDetails { Status = StatusCodes.Status500InternalServerError, Title = "Une erreur inattendue est survenue." };
                break;
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Contenu pédagogique non générable.")]
    private static partial void LogContentError(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Erreur non gérée.")]
    private static partial void LogUnhandled(ILogger logger, Exception exception);
}

/// <summary>En-têtes de sécurité HTTP appliqués à toutes les réponses.</summary>
internal sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";
        headers.ContentSecurityPolicy =
            "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        return next(context);
    }
}
