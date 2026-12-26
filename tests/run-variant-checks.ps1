$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force -Path "$PSScriptRoot\bin" | Out-Null
$check="$PSScriptRoot\bin\VariantChecks.exe"
& $compiler /nologo /target:exe /platform:x64 /reference:System.Windows.Forms.dll /out:"$check" "$PSScriptRoot\VariantChecks.cs"
if($LASTEXITCODE -ne 0) {throw 'Variant check compilation failed'}
foreach($variant in @('Standard','UrlAudio')) {
    $name="Screen-to-OMT-Check-$variant.exe"
    & "$root\build.ps1" -Variant $variant -OutputName $name
    & $check (Join-Path $root $name) $variant
    if($LASTEXITCODE -ne 0) {throw "$variant checks failed"}
}
