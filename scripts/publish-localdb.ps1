# Publie le schéma (DACPAC) sur SQL Server LocalDB, base « MathQuestDev ».
# À exécuter avant le profil de lancement « http - SQL Server LocalDB », puis après chaque modification du schéma.
# Les contenus pédagogiques sont importés par l'API au démarrage (Content:ImportOnStartup en développement).
param(
    [string]$Instance = '(localdb)\MSSQLLocalDB',
    [string]$Database = 'MathQuestDev'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src/MathQuest.Database/MathQuest.Database.sqlproj'

# SqlPackage : celui du PATH, sinon celui installé avec Visual Studio (outils SQL Server Data Tools).
$sqlPackage = (Get-Command sqlpackage -ErrorAction SilentlyContinue).Source
if (-not $sqlPackage) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        foreach ($vs in & $vswhere -products * -property installationPath) {
            $candidate = Join-Path $vs 'Common7\IDE\Extensions\Microsoft\SQLDB\DAC\SqlPackage.exe'
            if (Test-Path $candidate) { $sqlPackage = $candidate; break }
        }
    }
}
if (-not $sqlPackage) { throw "SqlPackage introuvable : installez « SQL Server Data Tools » (Visual Studio) ou l'outil 'dotnet tool install -g microsoft.sqlpackage'." }

sqllocaldb start ($Instance -replace '^\(localdb\)\\', '') | Out-Null

Write-Host "Compilation du DACPAC..."
dotnet build $project -c Debug --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "La compilation du DACPAC a échoué." }
$dacpac = Join-Path $root 'src/MathQuest.Database/bin/Debug/MathQuest.Database.dacpac'

Write-Host "Publication sur $Instance / $Database ..."
& $sqlPackage /Action:Publish /SourceFile:$dacpac `
    "/TargetConnectionString:Server=$Instance;Database=$Database;Trusted_Connection=True;TrustServerCertificate=True" `
    /p:BlockOnPossibleDataLoss=True /Quiet:True
if ($LASTEXITCODE -ne 0) { throw "La publication a échoué (voir ci-dessus)." }
Write-Host "Base $Database à jour. Lancez le profil « http - SQL Server LocalDB »."
