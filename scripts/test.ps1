# Compile puis exécute tous les tests (moteur, unitaires, intégration, architecture).
$root = Split-Path $PSScriptRoot -Parent
dotnet build (Join-Path $root 'MathQuiz.sln') -c Debug
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet test (Join-Path $root 'MathQuiz.sln') --no-build
exit $LASTEXITCODE
