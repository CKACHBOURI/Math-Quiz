# Construit le package Android de MathQuiz dans mobile/packages/. Voir docs/Deployment/Android.md.
#   ./scripts/package-android.ps1                                        essai sur ce poste (API locale, téléphone branché)
#   ./scripts/package-android.ps1 -ServerUrl https://test.exemple.fr     APK à envoyer aux testeurs
#   ./scripts/package-android.ps1 -ServerUrl https://... -Release        APK et AAB signés (Google Play)
param(
    [string]$ServerUrl,
    [ValidateRange(1, 2100000000)][int]$VersionCode = 1,
    [ValidatePattern('^[0-9A-Za-z.\-]+$')][string]$VersionName = '1.0',
    [switch]$Release
)

$ErrorActionPreference = 'Stop'
$mobile = (Resolve-Path (Join-Path $PSScriptRoot '..\mobile')).Path
if ($Release -and -not $ServerUrl) { throw 'Une version signée a besoin de -ServerUrl https://...' }
if ($ServerUrl -and $ServerUrl -notlike 'https://*') { throw '-ServerUrl doit commencer par https://' }
if ($Release -and -not (Test-Path (Join-Path $mobile 'android\keystore.properties'))) {
    throw 'mobile\android\keystore.properties manquant : voir docs/Deployment/Android.md, « Clé de signature ».'
}
. (Join-Path $PSScriptRoot 'android-tools.ps1')

function Invoke-Step([string]$Name, [scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "Échec : $Name (code $LASTEXITCODE)." }
}

$previousUrl = $env:MATHQUIZ_SERVER_URL
Push-Location $mobile
try {
    if (-not (Test-Path 'node_modules')) { Invoke-Step 'installation de Capacitor' { npm ci } }
    if ($ServerUrl) { $env:MATHQUIZ_SERVER_URL = $ServerUrl } else { Remove-Item Env:MATHQUIZ_SERVER_URL -ErrorAction SilentlyContinue }
    Invoke-Step 'copie de la page du jeu' { npm run sync }
    [string[]]$tasks = if ($Release) { 'assembleRelease', 'bundleRelease' } else { 'assembleDebug' }
    Push-Location android
    try { Invoke-Step 'compilation' { .\gradlew.bat @tasks "-PmathquizVersionCode=$VersionCode" "-PmathquizVersionName=$VersionName" --console=plain -q } }
    finally { Pop-Location }

    New-Item -ItemType Directory -Force packages | Out-Null
    $kind = if ($Release) { 'release' } elseif ($ServerUrl) { 'test' } else { 'local' }
    $name = "MathQuiz-$VersionName-$VersionCode-$kind"
    $outputs = 'android\app\build\outputs'
    if ($Release) {
        Copy-Item "$outputs\apk\release\app-release.apk" "packages\$name.apk"
        Copy-Item "$outputs\bundle\release\app-release.aab" "packages\$name.aab"
    }
    else { Copy-Item "$outputs\apk\debug\app-debug.apk" "packages\$name.apk" }
    Get-Item "packages\$name.*" | ForEach-Object { '{0}  ({1:N1} Mo)' -f $_.FullName, ($_.Length / 1MB) }
}
finally {
    Pop-Location
    $env:MATHQUIZ_SERVER_URL = $previousUrl
}
