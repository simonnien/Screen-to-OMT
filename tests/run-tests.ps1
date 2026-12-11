$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output=Join-Path $PSScriptRoot 'bin\BlackFrameChecks.exe'
New-Item -ItemType Directory -Path (Split-Path -Parent $output) -Force | Out-Null
& $compiler /nologo /target:exe /platform:x64 /main:BlackFrameChecks /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /out:"$output" "$projectRoot\src\Native.cs" "$projectRoot\src\AudioInput.cs" "$projectRoot\src\VideoInput.cs" "$projectRoot\src\SmartViewSession.cs" "$projectRoot\src\AdbClient.cs" "$projectRoot\src\ScrcpySession.cs" "$projectRoot\src\WindowSources.cs" "$PSScriptRoot\BlackFrameChecks.cs"
if($LASTEXITCODE -ne 0) { throw 'Test build failed' }
& $output $projectRoot
if($LASTEXITCODE -ne 0) { throw 'Black frame / maximum FPS checks failed' }
& (Join-Path $PSScriptRoot 'run-scrcpy-checks.ps1')
