param([ValidateSet('Standard','UrlAudio')][string]$Variant='UrlAudio')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources=@(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object {$_.FullName})
$output=Join-Path $PSScriptRoot 'bin\PreviewChecks.exe'
New-Item -ItemType Directory -Path (Split-Path -Parent $output) -Force | Out-Null
$variantOptions=@()
if($Variant -eq 'Standard') { $variantOptions+='/define:NO_HTTP_AUDIO' }
& $compiler /nologo /target:exe /platform:x64 /optimize+ /main:PreviewChecks /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll /out:"$output" $variantOptions $sources "$PSScriptRoot\PreviewChecks.cs"
if($LASTEXITCODE -ne 0) { throw 'Preview checks compilation failed' }
& $output
if($LASTEXITCODE -ne 0) { throw 'Preview refresh check failed' }
