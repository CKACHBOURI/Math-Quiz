# syntax=docker/dockerfile:1
# Image de l'API MathQuest. Contexte de build : racine du dépôt.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/MathQuest.Domain/MathQuest.Domain.csproj src/MathQuest.Domain/
COPY src/MathQuest.Contracts/MathQuest.Contracts.csproj src/MathQuest.Contracts/
COPY src/MathQuest.ExerciseEngine/MathQuest.ExerciseEngine.csproj src/MathQuest.ExerciseEngine/
COPY src/MathQuest.Application/MathQuest.Application.csproj src/MathQuest.Application/
COPY src/MathQuest.Infrastructure/MathQuest.Infrastructure.csproj src/MathQuest.Infrastructure/
COPY src/MathQuest.WebApi/MathQuest.WebApi.csproj src/MathQuest.WebApi/
RUN dotnet restore src/MathQuest.WebApi/MathQuest.WebApi.csproj
COPY src/ src/
RUN dotnet publish src/MathQuest.WebApi/MathQuest.WebApi.csproj -c Release -o /app --no-restore /p:UseAppHost=false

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
ENTRYPOINT ["dotnet", "MathQuest.WebApi.dll"]
