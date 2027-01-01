# Compile l'application Android (version de développement), l'installe sur l'émulateur ou le téléphone branché, et la lance.
# L'API doit tourner sur cet ordinateur (Visual Studio ou ./scripts/run.ps1) : le téléphone l'atteint par le câble (adb).
# Voir docs/Deployment/Android.md.
param([int]$ApiPort = 5080)

$ErrorActionPreference = 'Stop'
$mobile = Join-Path $PSScriptRoot '..\mobile'
. (Join-Path $PSScriptRoot 'android-tools.ps1')
$adb = Join-Path $env:ANDROID_HOME 'platform-tools\adb.exe'

function Invoke-Step([string]$Name, [scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "Échec : $Name (code $LASTEXITCODE)." }
}

$listed = @(& $adb devices)
$devices = @($listed | Select-String -Pattern "`tdevice$")
if ($listed -match "`tunauthorized$") { throw 'Téléphone branché mais pas autorisé : déverrouillez-le et acceptez « Autoriser le débogage USB », puis relancez.' }
if ($devices.Count -eq 0) { throw "Aucun téléphone : lancez l'émulateur depuis Android Studio (Device Manager) ou branchez un téléphone." }
if ($devices.Count -gt 1) { throw 'Plusieurs téléphones branchés : gardez-en un seul.' }

Push-Location $mobile
try {
    if (-not (Test-Path 'node_modules')) { Invoke-Step 'installation de Capacitor' { npm ci } }
    Remove-Item Env:MATHQUIZ_SERVER_URL -ErrorAction SilentlyContinue # version de développement : API de cet ordinateur
    Invoke-Step 'copie de la page du jeu' { npm run sync }
    Push-Location android
    try { Invoke-Step 'compilation' { .\gradlew.bat assembleDebug --console=plain -q } } finally { Pop-Location }
    Invoke-Step 'installation' { & $adb install -r 'android\app\build\outputs\apk\debug\app-debug.apk' }
    Invoke-Step 'liaison avec l''API' { & $adb reverse tcp:5080 "tcp:$ApiPort" }
    Invoke-Step 'lancement' { & $adb shell am start -n fr.mathquiz.app/.MainActivity }
}
finally { Pop-Location }
