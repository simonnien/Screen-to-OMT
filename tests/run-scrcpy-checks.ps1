param([switch]$WithCapture)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot 'bin') -Force | Out-Null
$sources=@("$root\src\Native.cs","$root\src\AdbClient.cs","$root\src\ScrcpySession.cs","$root\src\WindowSources.cs")
$output=Join-Path $PSScriptRoot 'bin\ScrcpyChecks.exe'
& $compiler /nologo /target:exe /platform:x64 /main:ScrcpyChecks /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /out:"$output" $sources "$PSScriptRoot\ScrcpyChecks.cs"
if($LASTEXITCODE -ne 0) { throw 'scrcpy checks build failed' }
& $output
if($LASTEXITCODE -ne 0) { throw 'scrcpy checks failed' }
if($WithCapture) {
    $fake=Join-Path $PSScriptRoot 'bin\FakeScrcpy.exe'
    & $compiler /nologo /target:winexe /platform:x64 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /out:"$fake" "$PSScriptRoot\FakeScrcpy.cs"
    if($LASTEXITCODE -ne 0) { throw 'Capture fixture build failed' }
    $lifecycle=Join-Path $PSScriptRoot 'bin\ScrcpyLifecycleChecks.exe'
    & $compiler /nologo /target:exe /platform:x64 /main:ScrcpyLifecycleChecks /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /out:"$lifecycle" $sources "$root\src\AudioInput.cs" "$root\src\VideoInput.cs" "$root\src\SmartViewSession.cs" "$PSScriptRoot\ScrcpyLifecycleChecks.cs"
    if($LASTEXITCODE -ne 0) { throw 'Capture lifecycle checks build failed' }
    & $lifecycle $root
    if($LASTEXITCODE -ne 0) { throw 'Capture lifecycle checks failed' }
    & "$root\vendor\capture-python\python.exe" "$PSScriptRoot\test_capture_timing.py"
    if($LASTEXITCODE -ne 0) { throw 'Capture timing checks failed' }
}
