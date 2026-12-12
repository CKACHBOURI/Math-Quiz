# syntax=docker/dockerfile:1
# Construit le DACPAC et le publie sur SQL Server avec SqlPackage (déploiement de schéma, ADR-0003).
FROM mcr.microsoft.com/dotnet/sdk:10.0
RUN dotnet tool install --global microsoft.sqlpackage
ENV PATH="${PATH}:/root/.dotnet/tools"
WORKDIR /src
COPY nuget.config global.json ./
COPY src/MathQuest.Database/ src/MathQuest.Database/
RUN dotnet build src/MathQuest.Database/MathQuest.Database.sqlproj -c Release -o /dacpac
COPY deployment/db-deploy/publish.sh /publish.sh
RUN chmod +x /publish.sh
ENTRYPOINT ["/publish.sh"]
