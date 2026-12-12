# Build concis : affiche uniquement erreurs et avertissements (chemins relatifs).
param([string]$Target = "MathQuest.sln")
$root = Split-Path $PSScriptRoot -Parent
$out = dotnet build (Join-Path $root $Target) -v:q -clp:NoSummary 2>&1 | Out-String -Width 600
$lines = $out -split "`n" | Where-Object { $_ -match ': (error|warning) ' } | ForEach-Object { ($_ -replace [regex]::Escape($root + '\'), '') -replace '\s+\[.*\]\s*$', '' } | Sort-Object -Unique
$lines
if ($LASTEXITCODE -ne 0 -or ($lines | Where-Object { $_ -match ': error ' })) { Write-Host "BUILD FAILED"; exit 1 } else { Write-Host "BUILD OK" }
