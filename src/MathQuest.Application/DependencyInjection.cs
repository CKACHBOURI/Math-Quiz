using MathQuest.Application.Common;
using MathQuest.Application.Content;
using MathQuest.Application.Curriculum;
using MathQuest.Application.Exercises;
using Microsoft.Extensions.DependencyInjection;

namespace MathQuest.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddOptions<ContentOptions>();
        services.AddScoped<CurriculumQueries>();
        services.AddScoped<ExerciseService>();
        services.AddScoped<ContentImporter>();
        return services;
    }
}
