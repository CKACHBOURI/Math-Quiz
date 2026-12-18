# syntax=docker/dockerfile:1
# Image de l'API MathQuiz. Contexte de build : racine du dépôt.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/MathQuiz.Domain/MathQuiz.Domain.csproj src/MathQuiz.Domain/
COPY src/MathQuiz.Contracts/MathQuiz.Contracts.csproj src/MathQuiz.Contracts/
COPY src/MathQuiz.ExerciseEngine/MathQuiz.ExerciseEngine.csproj src/MathQuiz.ExerciseEngine/
COPY src/MathQuiz.Application/MathQuiz.Application.csproj src/MathQuiz.Application/
COPY src/MathQuiz.Infrastructure/MathQuiz.Infrastructure.csproj src/MathQuiz.Infrastructure/
COPY src/MathQuiz.WebApi/MathQuiz.WebApi.csproj src/MathQuiz.WebApi/
RUN dotnet restore src/MathQuiz.WebApi/MathQuiz.WebApi.csproj
COPY src/ src/
RUN dotnet publish src/MathQuiz.WebApi/MathQuiz.WebApi.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# curl uniquement pour le health check Docker.
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
# Dossier des clés Data Protection (volume « dpkeys ») accessible à l'utilisateur non root.
RUN mkdir -p /keys && chown $APP_UID /keys
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true
EXPOSE 8080
# Utilisateur non root fourni par les images .NET.
USER $APP_UID
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 CMD curl -fsS http://localhost:8080/health/live || exit 1
ENTRYPOINT ["dotnet", "MathQuiz.WebApi.dll"]
