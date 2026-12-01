$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
$output=Join-Path $projectRoot 'dist\SmartViewReceiver'
if(!(Get-Command cl.exe -ErrorAction SilentlyContinue)) {
    $vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if(!(Test-Path -LiteralPath $vswhere)) { throw 'Install Visual Studio C++ Build Tools and a Windows 10/11 SDK, or download the CI build artifact.' }
    $installation=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if(!$installation) { throw 'Visual Studio x64 C++ tools are missing.' }
    $devcmd=Join-Path $installation 'Common7\Tools\VsDevCmd.bat'
    $variables=& cmd.exe /d /c ('call "'+$devcmd+'" -arch=x64 -host_arch=x64 >nul && set')
    if($LASTEXITCODE -ne 0) { throw 'Cannot load Visual Studio build environment.' }
    foreach($line in $variables) { $index=$line.IndexOf('='); if($index -gt 0) { [Environment]::SetEnvironmentVariable($line.Substring(0,$index),$line.Substring($index+1),'Process') } }
}
$sdkVersion=$env:WindowsSDKVersion.TrimEnd('\')
$cppwinrt=Join-Path $env:WindowsSdkDir ('Include\'+$sdkVersion+'\cppwinrt')
if(!(Test-Path -LiteralPath $cppwinrt)) { throw 'C++/WinRT headers are missing from the Windows SDK.' }
New-Item -ItemType Directory -Path (Join-Path $output 'Assets') -Force | Out-Null
& cl.exe /nologo /std:c++17 /EHsc /O2 /MT "/Fo$projectRoot\dist\PixelConversionChecks.obj" "/Fe$projectRoot\dist\PixelConversionChecks.exe" "$projectRoot\tests\PixelConversionChecks.cpp"
if($LASTEXITCODE -ne 0) { throw 'Pixel conversion check build failed.' }
& "$projectRoot\dist\PixelConversionChecks.exe"
if($LASTEXITCODE -ne 0) { throw 'Pixel conversion checks failed.' }
& cl.exe /nologo /std:c++20 /EHsc /O2 /MT /DUNICODE /D_UNICODE /DWINAPI_FAMILY=WINAPI_FAMILY_APP "/I$cppwinrt" "/Fo$output\SmartViewReceiver.obj" "/Fe$output\SmartViewReceiver.exe" "$PSScriptRoot\SmartViewReceiver.cpp" /link /SUBSYSTEM:WINDOWS /APPCONTAINER WindowsApp.lib
if($LASTEXITCODE -ne 0) { throw 'Smart View receiver compilation failed.' }
[IO.File]::Delete((Join-Path $output 'SmartViewReceiver.obj'))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AppxManifest.xml') -Destination $output -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Register-Receiver.ps1') -Destination $output -Force
Add-Type -AssemblyName System.Drawing
foreach($size in @(44,50,150)) {
    $bitmap=New-Object Drawing.Bitmap $size,$size
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([Drawing.Color]::FromArgb(21,42,56))
        $pen=New-Object Drawing.Pen ([Drawing.Color]::White),([single]($size/14))
        try { $graphics.DrawRectangle($pen,[single]($size*.22),[single]($size*.22),[single]($size*.56),[single]($size*.44)); $graphics.DrawLine($pen,[single]($size*.5),[single]($size*.66),[single]($size*.5),[single]($size*.8)) } finally { $pen.Dispose() }
        $name=if($size -eq 50){'StoreLogo.png'}else{'Logo'+$size+'.png'}
        $bitmap.Save((Join-Path $output ('Assets\'+$name)),[Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose(); $bitmap.Dispose() }
}
$makeappx=Join-Path $env:WindowsSdkDir ('bin\'+$sdkVersion+'\x64\makeappx.exe')
if(!(Test-Path -LiteralPath $makeappx)) { throw 'Windows SDK MakeAppx validation tool is missing.' }
& $makeappx pack /d $output /p "$projectRoot\dist\SmartViewReceiver-test.appx" /o
if($LASTEXITCODE -ne 0) { throw 'Receiver manifest/package validation failed.' }
Write-Output "Built receiver in $output"
