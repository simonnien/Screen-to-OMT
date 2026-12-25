$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources=@(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object {$_.FullName})
$output=Join-Path $PSScriptRoot 'bin\AspectChecks.exe'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $output) | Out-Null
& $compiler /nologo /target:exe /platform:x64 /optimize+ /main:AspectChecks /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll /out:"$output" $sources "$PSScriptRoot\AspectChecks.cs"
if($LASTEXITCODE -ne 0) { throw 'Aspect checks compilation failed' }
& $output $root
if($LASTEXITCODE -ne 0) { throw 'Aspect checks failed' }
