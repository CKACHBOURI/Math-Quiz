# Lance l'API + la page de test en développement (SQLite local, contenus importés au démarrage).
# Ouvrir ensuite http://localhost:5080
$root = Split-Path $PSScriptRoot -Parent
dotnet run --project (Join-Path $root 'src/MathQuest.WebApi/MathQuest.WebApi.csproj') --launch-profile http
