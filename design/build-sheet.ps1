# Renders the design system sheet from design/tokens.json into design/out/ (not committed).
# Needs Python 3 and Playwright (Chromium) on this machine; the app build does not.
param([string]$Tokens, [string]$Out, [string]$Name)
$ErrorActionPreference = 'Stop'
$arguments = @('-I', (Join-Path $PSScriptRoot 'gen_design_system.py'), '--png')
if ($Tokens) { $arguments += @('--tokens', $Tokens) }
if ($Out) { $arguments += @('--out', $Out) }
if ($Name) { $arguments += @('--name', $Name) }
& python @arguments
if ($LASTEXITCODE -ne 0) { throw "Sheet generation failed: $LASTEXITCODE" }
