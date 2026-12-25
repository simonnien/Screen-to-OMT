param([switch]$WithPlayback)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources=@(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object {$_.FullName})
$output=Join-Path $PSScriptRoot 'bin\AudioChecks.exe'
New-Item -ItemType Directory -Path (Split-Path -Parent $output) -Force | Out-Null
& $compiler /nologo /target:exe /platform:x64 /out:"$PSScriptRoot\bin\FakeAdbAudio.exe" "$PSScriptRoot\FakeAdbAudio.cs"
if($LASTEXITCODE -ne 0) { throw 'Audio fixture build failed' }
& $compiler /nologo /target:exe /platform:x64 /main:AudioChecks /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll /out:"$output" $sources "$PSScriptRoot\AudioChecks.cs"
if($LASTEXITCODE -ne 0) { throw 'Audio checks build failed' }
if($WithPlayback) { & $output $root playback } else { & $output $root }
if($LASTEXITCODE -ne 0) { throw 'Audio checks failed' }
