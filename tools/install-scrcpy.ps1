$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$version='5.0.1'
$name="scrcpy-win64-v$version"
$download=Join-Path $root 'dist\scrcpy-download'
New-Item -ItemType Directory -Path $download -Force | Out-Null
$archive=Join-Path $download "$name.zip"
Invoke-WebRequest -Uri "https://github.com/Genymobile/scrcpy/releases/download/v$version/$name.zip" -OutFile $archive
if((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne 'B12A2C4EE8BE317422451FC7DCF8EE20A71B5EA7EF9AD73DDD825A25316227A5') { throw 'scrcpy checksum mismatch; installation stopped.' }
Expand-Archive -LiteralPath $archive -DestinationPath $download -Force
$target=Join-Path $root 'vendor\scrcpy'
New-Item -ItemType Directory -Path $target -Force | Out-Null
Copy-Item -Path (Join-Path $download "$name\*") -Destination $target -Recurse -Force
Write-Output 'scrcpy and ADB installed with upstream license. Windows Developer Mode is not required.'
