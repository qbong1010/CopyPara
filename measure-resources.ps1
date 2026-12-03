param([switch]$SkipBuild, [string]$OutputPath)
$ErrorActionPreference = 'Stop'
if ($SkipBuild) {
    $exe = Join-Path $PSScriptRoot 'bin/CopyPara.exe'
    if (-not (Test-Path -LiteralPath $exe)) { throw 'Build output is missing.' }
} else { $exe = & (Join-Path $PSScriptRoot 'build.ps1') }
if (-not $OutputPath) {
    $OutputPath = Join-Path $PSScriptRoot ('artifacts/' + (Get-Date -Format yyMMdd_HHmmss) + '_resources.json')
}
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($OutputPath)) -Force | Out-Null
$process = Start-Process -FilePath $exe -ArgumentList @('--isolated', '--resource-probe', '--out', ('"' + $OutputPath + '"')) -WindowStyle Hidden -PassThru
if (-not $process.WaitForExit(190000)) {
    $process.Kill()
    throw 'The exact benchmark process exceeded its private-desktop timeout.'
}
if ($process.ExitCode -ne 0) { throw "Resource benchmark failed: $($process.ExitCode); $OutputPath" }
$data = Get-Content -LiteralPath $OutputPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($data.errors -ne 0 -or -not $data.nativeEntry -or $data.rows.Count -ne 13) { throw 'Incomplete native-entry resource results.' }
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
Write-Output "EXE SHA256: $hash"
$data.rows | Select-Object stage,cycle,theme,tabs,privateMiB,workingSetMiB,cpuOneCorePct,cpuMachinePct,handles,gdi,user | Format-Table -AutoSize
Write-Output "Raw results: $OutputPath"
