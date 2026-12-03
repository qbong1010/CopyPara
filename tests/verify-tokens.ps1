# Fails when src/Tokens.g.cs is not exactly what design/tokens.json generates,
# or when a palette colour literal slips back into AppTheme.cs.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $project 'design/gen-tokens.ps1') -Check
if ($LASTEXITCODE -ne 0) { throw 'Token drift: design/tokens.json and src/Tokens.g.cs differ.' }
$theme = Get-Content -LiteralPath (Join-Path $project 'src/AppTheme.cs') -Raw -Encoding UTF8
$literals = [regex]::Matches($theme, 'Hex\(0x[0-9A-Fa-f]{6}\)|Color\.FromArgb\(\d+,\d+,\d+\)')
if ($literals.Count -gt 0) { throw ('AppTheme.cs has colour literals that belong in tokens.json: ' + (($literals | ForEach-Object Value) -join ', ')) }
Write-Output 'tokens: OK (tokens.json = Tokens.g.cs, no colour literals in AppTheme.cs)'
