# Name-conflict paste replay (private desktop, synthetic folders only; the system clipboard is never touched).
# Build the app first (.\build.ps1), then: .\tests\verify-paste-conflict.ps1 [-App bin\CopyPara.exe] [-Cap <folder>] [-Before]
param([string]$App='bin/CopyPara.exe',[string]$Cap,[switch]$Before,[string]$Out,[string[]]$Extra=@(),[string[]]$Themes=@('dark','light'))
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$appPath=Join-Path $root $App
if(-not (Test-Path -LiteralPath $appPath)){throw "App EXE is missing: $appPath"}
if(-not $Out){$Out=Join-Path $root 'artifacts/paste_conflict'}
New-Item -ItemType Directory -Path $Out -Force | Out-Null
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$helper=Join-Path $Out 'PasteConflictReplay.exe'
& $csc /nologo /target:winexe /platform:x64 /out:$helper /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll (Join-Path $root 'tests/PasteConflictReplay.cs') (Join-Path $root 'src/IsolatedRunner.cs') (Join-Path $root 'src/ShellInterop.cs')
if($LASTEXITCODE -ne 0){throw 'Helper compile failed.'}
$themes=$Themes; $codes=@()
foreach($theme in $themes){
    $arguments=@('--isolated','--app',('"'+$appPath+'"'),'--out',('"'+$Out+'"'))
    if($Cap){$arguments+=@('--cap',('"'+$Cap+'"'))}
    if($Before){$arguments+='--before'}
    if($Extra.Count -gt 0){$arguments+=$Extra}
    if($theme -eq 'light'){$arguments+='--light'}
    $p=Start-Process -FilePath $helper -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if(-not $p.WaitForExit(240000)){$p.Kill();throw "Replay timeout: $theme"}
    Write-Output "$theme exit=$($p.ExitCode)"; $codes+=$p.ExitCode
}
if(($codes | Where-Object {$_ -ne 0}).Count -gt 0){exit 1}
