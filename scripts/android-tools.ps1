# Outils Android partagés par run-android.ps1 et package-android.ps1 : SDK et Java.
# Le SDK est cherché dans ANDROID_HOME, puis mobile/android/local.properties (sdk.dir, écrit par Android Studio), puis les
# emplacements habituels. Le premier dossier qui contient adb est retenu.
function Find-AndroidSdk {
    $candidates = @($env:ANDROID_HOME)
    $properties = Join-Path $PSScriptRoot '..\mobile\android\local.properties'
    if (Test-Path $properties) {
        $line = Get-Content $properties | Where-Object { $_ -match '^\s*sdk\.dir\s*=' } | Select-Object -First 1
        if ($line) { $candidates += ($line -replace '^\s*sdk\.dir\s*=\s*', '') -replace '\\(.)', '$1' }
    }
    $candidates += (Join-Path $env:LOCALAPPDATA 'Android\Sdk'), 'D:\Android\Sdk'
    foreach ($path in $candidates) {
        if ($path -and (Test-Path (Join-Path $path 'platform-tools\adb.exe') -ErrorAction SilentlyContinue)) { return (Resolve-Path $path).Path }
    }
    throw "SDK Android introuvable. Installez Android Studio, ou indiquez le dossier du SDK dans mobile\android\local.properties (sdk.dir=D:/Android/Sdk)."
}

$env:ANDROID_HOME = Find-AndroidSdk
if (-not $env:JAVA_HOME) { $env:JAVA_HOME = Join-Path $env:ProgramFiles 'Android\Android Studio\jbr' }
if (-not (Test-Path (Join-Path $env:JAVA_HOME 'bin\java.exe'))) { throw "Java introuvable ($env:JAVA_HOME) : installez Android Studio." }
