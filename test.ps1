param(
    [ValidateSet('All', 'Full', 'Memory', 'Demo', 'Design', 'Panels', 'Polish', 'Theme', 'Workspaces', 'Actions', 'Management', 'Subscriptions', 'Feedback', 'Tokens', 'Borderless', 'Tabs', 'Address', 'Vanish')][string]$Mode = 'All',
    [switch]$IncludeNetwork,
    [string]$ComparisonPath,
    [switch]$SkipBuild,
    [string]$ExePath
)
$ErrorActionPreference = 'Stop'
# Token source/generated drift is checked before build.ps1 regenerates the file.
if ($Mode -eq 'All' -or $Mode -eq 'Tokens') { & (Join-Path $PSScriptRoot 'tests/verify-tokens.ps1'); if ($Mode -eq 'Tokens') { return } }
if ($ExePath) {
    $exe = [IO.Path]::GetFullPath($ExePath)
    if (-not (Test-Path -LiteralPath $exe)) { throw 'Specified EXE is missing.' }
} elseif ($SkipBuild) {
    $exe = Join-Path $PSScriptRoot 'bin/CopyPara.exe'
    if (-not (Test-Path -LiteralPath $exe)) { throw 'Build output is missing.' }
} else { $exe = & (Join-Path $PSScriptRoot 'build.ps1') }
$stamp = Get-Date -Format yyMMdd_HHmmss
$artifactRoot = Join-Path $PSScriptRoot 'artifacts'
function Invoke-ExplorerProbe([string]$Name, [string[]]$Extra) {
    $folder = Join-Path $artifactRoot ($stamp + '_' + $Name)
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $probeArguments = @('--isolated', '--probe', '--out', ('"' + $folder + '"')) + $Extra
    $process = Start-Process -FilePath $exe -ArgumentList $probeArguments -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(190000)) {
        # Only terminate the exact test process created above; never touch Explorer or user apps.
        $process.Kill()
        throw "Probe exceeded 190 seconds: $Name (PID $($process.Id))."
    }
    if ($process.ExitCode -ne 0) { throw "Probe failed: $Name; inspect $folder" }
    $jsonFile = Get-ChildItem -LiteralPath $folder -Filter '*_probe.json' | Select-Object -First 1
    if ($null -eq $jsonFile) { throw "Probe did not produce results: $folder" }
    $data = Get-Content -LiteralPath $jsonFile.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    $failures = @($data.Checks | Where-Object { $_.status -eq 'FAIL' })
    Write-Output "$Name : exited PID $($process.Id), failures=$($failures.Count), $($jsonFile.FullName)"
    if ($failures.Count -gt 0) { throw "Probe checks failed: $Name; inspect $folder" }
}
if ($Mode -eq 'All' -or $Mode -eq 'Full') {
    $networkArguments = @()
    if ($IncludeNetwork) {
        $mappings = @(Get-SmbMapping | Where-Object { $_.Status -eq 'OK' })
        if ($mappings.Count -eq 0) { throw 'No accessible SMB connection. Use --share with an existing path explicitly.' }
        $mapping = $mappings | Where-Object { $_.LocalPath -ne '' } | Select-Object -First 1
        if ($null -ne $mapping) {
            $networkArguments = @('--share', ($mapping.LocalPath + '\'), '--share', ('"' + $mapping.RemotePath + '"'))
        } else {
            $networkArguments = @('--share', ('"' + $mappings[0].RemotePath + '"'))
            Write-Output 'No mapped drive currently exists; testing the existing UNC connection only.'
        }
    }
    Invoke-ExplorerProbe 'full' $networkArguments
}
if ($Mode -eq 'All' -or $Mode -eq 'Memory') {
    foreach ($count in @(1, 4, 10)) { Invoke-ExplorerProbe ('memory' + $count) @('--memory-only', [string]$count) }
}
if ($Mode -eq 'All' -or $Mode -eq 'Demo') { Invoke-ExplorerProbe 'demo' @('--demo-smoke') }
if ($Mode -eq 'All' -or $Mode -eq 'Design') { Invoke-ExplorerProbe 'design' @('--design-smoke'); Invoke-ExplorerProbe 'design_clip' @('--clip-smoke') }
if ($Mode -eq 'All' -or $Mode -eq 'Panels') { Invoke-ExplorerProbe 'panels' @('--panels-smoke') }
if ($Mode -eq 'All' -or $Mode -eq 'Polish') {
    $polishArguments = @('--polish-smoke')
    if ($ComparisonPath) { $polishArguments += @('--compare-path', ('"' + $ComparisonPath + '"')) }
    Invoke-ExplorerProbe 'polish' $polishArguments
}

if ($Mode -eq 'All' -or $Mode -eq 'Theme') { Invoke-ExplorerProbe 'theme' @('--theme-smoke') }
if ($Mode -eq 'All' -or $Mode -eq 'Tabs') { Invoke-ExplorerProbe 'tabs' @('--project-tabs-smoke') }
if ($Mode -eq 'All' -or $Mode -eq 'Address') { Invoke-ExplorerProbe 'address' @('--address-smoke') }
if ($Mode -eq 'All' -or $Mode -eq 'Vanish') { Invoke-ExplorerProbe 'vanish' @('--vanish-smoke') }
if ($Mode -eq 'All' -or $Mode -eq 'Borderless') { Invoke-ExplorerProbe 'borderless' @('--borderless-smoke') }
if ($Mode -eq 'All' -or $Mode -eq 'Workspaces') { Invoke-ExplorerProbe 'workspaces' @('--workspace-smoke'); Invoke-ExplorerProbe 'taborder' @('--taborder-smoke') }
if ($Mode -eq 'All' -or $Mode -eq 'Actions') { Invoke-ExplorerProbe 'actions' @('--actions-smoke') }

if ($Mode -eq 'All' -or $Mode -eq 'Management') { Invoke-ExplorerProbe 'management' @('--management-smoke') }

if ($Mode -eq 'All' -or $Mode -eq 'Subscriptions') { Invoke-ExplorerProbe 'subscription' @('--subscription-smoke') }
if ($Mode -eq 'Feedback') { Invoke-ExplorerProbe 'feedback' @('--feedback-smoke') }
