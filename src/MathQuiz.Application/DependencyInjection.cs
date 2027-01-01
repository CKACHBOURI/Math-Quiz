using MathQuiz.Application.Accounts;
using MathQuiz.Application.Common;
using MathQuiz.Application.Content;
using MathQuiz.Application.Curriculum;
using MathQuiz.Application.Exercises;
using MathQuiz.Application.Gaming;
using Microsoft.Extensions.DependencyInjection;

namespace MathQuiz.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddOptions<ContentOptions>();
        services.AddOptions<PlanOptions>();
        services.AddOptions<LegalOptions>();
        services.AddOptions<BillingOptions>();
        services.AddScoped<CurriculumQueries>();
        services.AddScoped<ExerciseService>();
        services.AddScoped<ContentImporter>();
        services.AddScoped<EntitlementService>();
        services.AddScoped<FamilyService>();
        services.AddScoped<ProgressService>();
        services.AddScoped<SubscriptionService>();
        services.AddOptions<AdOptions>()
            .Validate(o => o.IsValid(), "Publicité (Ads) : fréquence, délai ou annonce invalide ; les images doivent être hébergées par MathQuiz (img/…).")
            .ValidateOnStart();
        services.AddSingleton<AdService>();
        services.AddScoped<StageService>();
        services.AddOptions<GuestSessionOptions>();
        services.AddSingleton<GuestSessionStore>();
        services.AddScoped<GuestPlayService>();
        services.AddScoped<GuestTransferService>();
        services.AddScoped<WebBillingService>();
        return services;
    }
}
