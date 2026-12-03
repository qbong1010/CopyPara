param([string]$OutputName)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw '.NET Framework x64 C# compiler is required.' }
& (Join-Path $PSScriptRoot 'design/gen-tokens.ps1') | Out-Host
$output = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Path $output -Force | Out-Null
if([string]::IsNullOrWhiteSpace($OutputName)){$OutputName='CopyPara.exe'}
if([IO.Path]::GetFileName($OutputName) -ne $OutputName){throw 'OutputName must be a file name.'}
$exe = Join-Path $output $OutputName
$sources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
$manifest = Join-Path $PSScriptRoot 'src/app.manifest'
$iconFont = Join-Path $PSScriptRoot 'assets/MaterialIcons-Regular.ttf'
$iconLicense = Join-Path $PSScriptRoot 'assets/MaterialIcons-LICENSE.txt'
$appIcon = Join-Path $PSScriptRoot 'assets/ProjectExplorer.ico'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /warn:4 /win32manifest:$manifest /win32icon:$appIcon /out:$exe /resource:$iconFont,ProjectExplorer.MaterialIcons.ttf /resource:$iconLicense,ProjectExplorer.MaterialIcons-LICENSE.txt /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.Xml.dll /r:Accessibility.dll /r:Microsoft.CSharp.dll $sources
if ($LASTEXITCODE -ne 0) { throw "Build failed: $LASTEXITCODE" }
Write-Output $exe

