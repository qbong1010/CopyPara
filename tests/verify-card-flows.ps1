# GUI replay: real mouse/keyboard menu clicks and window placement on an isolated private desktop.
# Build the app first (.\build.ps1), then run: .\tests\verify-card-flows.ps1 [-App bin\CopyPara.exe]
param([string]$App='bin/CopyPara.exe',[string]$RunTag='local')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$appPath=Join-Path $root $App
if(-not (Test-Path -LiteralPath $appPath)){throw "App EXE is missing: $appPath (run build.ps1 first)"}
$artifacts=Join-Path $root 'artifacts'
New-Item -ItemType Directory -Path $artifacts -Force | Out-Null
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
function Build-Helper([string]$Name,[string[]]$Files){
    $exe=Join-Path $artifacts ($Name+'.exe')
    $sources=$Files | ForEach-Object {Join-Path $root $_}
    & $csc /nologo /target:winexe /platform:x64 /out:$exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll $sources
    if($LASTEXITCODE -ne 0){throw "Helper compile failed: $Name"}
    return $exe
}
function Run-Owned([string]$Exe,[string[]]$Arguments){
    $p=Start-Process -FilePath $Exe -ArgumentList $Arguments -WindowStyle Hidden -PassThru
    if(-not $p.WaitForExit(190000)){$p.Kill();throw "Owned replay timeout: $($p.Id)"}
    if($p.ExitCode -ne 0){throw "Owned replay failed: $($p.ExitCode) $($Arguments -join ' ')"}
    Write-Output "PASS PID $($p.Id): $($Arguments -join ' ')"
}
$menu=Build-Helper 'MenuReplay' @('tests/MenuReplay.cs','src/IsolatedRunner.cs','src/ShellInterop.cs')
$placement=Build-Helper 'PlacementReplay' @('tests/PlacementReplay.cs','tests/WindowSnapshot.cs','src/IsolatedRunner.cs','src/ShellInterop.cs')
foreach($theme in @('dark','light')){
    $arguments=@('--isolated','--app',('"'+$appPath+'"'),'--out',('"'+(Join-Path $artifacts ($RunTag+'_menu_'+$theme+'.txt'))+'"'))
    if($theme -eq 'light'){$arguments+='--light'}
    Run-Owned $menu $arguments
}
foreach($mode in @('release-hwnd','restored-key')){
    Run-Owned $menu @('--isolated','--app',('"'+$appPath+'"'),('--'+$mode+'-smoke'),'--out',('"'+(Join-Path $artifacts ($RunTag+'_'+$mode+'.txt'))+'"'))
}
Run-Owned $placement @('--isolated','--app',('"'+$appPath+'"'),'--out',('"'+(Join-Path $artifacts ($RunTag+'_placement.json'))+'"'))
