using MathQuest.Application.Accounts;
using MathQuest.Application.Common;
using MathQuest.Application.Content;
using MathQuest.Application.Curriculum;
using MathQuest.Application.Exercises;
using MathQuest.Application.Gaming;
using Microsoft.Extensions.DependencyInjection;

namespace MathQuest.Application;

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
        services.AddScoped<StageService>();
        services.AddOptions<GuestSessionOptions>();
        services.AddSingleton<GuestSessionStore>();
        services.AddScoped<GuestPlayService>();
        services.AddScoped<GuestTransferService>();
        services.AddScoped<WebBillingService>();
        return services;
    }
}
