# Lance l'API + la page de test en développement : SQL Server local (base MathQuestDev sur localhost, schéma publié depuis
# le DACPAC par scripts/publish-localdb.ps1), contenus importés au démarrage. SQLite : profil « http - SQLite (fichier local) ».
# Ouvrir ensuite http://localhost:5080
$root = Split-Path $PSScriptRoot -Parent
dotnet run --project (Join-Path $root 'src/MathQuest.WebApi/MathQuest.WebApi.csproj') --launch-profile http
