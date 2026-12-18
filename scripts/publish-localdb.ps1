# Publie le schéma (DACPAC) sur le SQL Server local, base « MathQuestDev » (authentification Windows).
# Par défaut : instance « localhost » (profil « http », développement courant). LocalDB : -Instance '(localdb)\MSSQLLocalDB'
# (profil « http - SQL Server LocalDB »). À exécuter à nouveau après chaque modification du schéma.
# Les contenus pédagogiques sont importés par l'API au démarrage (Content:ImportOnStartup en développement).
param(
    [string]$Instance = 'localhost',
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

if ($Instance -like '(localdb)\*') { sqllocaldb start ($Instance -replace '^\(localdb\)\\', '') | Out-Null }

Write-Host "Compilation du DACPAC..."
dotnet build $project -c Debug --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "La compilation du DACPAC a échoué." }
$dacpac = Join-Path $root 'src/MathQuest.Database/bin/Debug/MathQuest.Database.dacpac'

Write-Host "Publication sur $Instance / $Database ..."
& $sqlPackage /Action:Publish /SourceFile:$dacpac `
    "/TargetConnectionString:Server=$Instance;Database=$Database;Trusted_Connection=True;TrustServerCertificate=True" `
    /p:BlockOnPossibleDataLoss=True /p:DropObjectsNotInSource=False /p:AllowIncompatiblePlatform=True /Quiet:True
# AllowIncompatiblePlatform : le projet cible SQL Server 2025 (Sql170) ; la publication reste possible sur SQL Server 2022.
if ($LASTEXITCODE -ne 0) { throw "La publication a échoué (voir ci-dessus)." }
Write-Host "Base $Database à jour sur $Instance."
