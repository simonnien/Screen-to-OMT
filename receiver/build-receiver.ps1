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
New-Item -ItemType Directory -Path $output -Force | Out-Null
& cl.exe /nologo /std:c++17 /EHsc /O2 /MT "/Fo$projectRoot\dist\PixelConversionChecks.obj" "/Fe$projectRoot\dist\PixelConversionChecks.exe" "$projectRoot\tests\PixelConversionChecks.cpp"
if($LASTEXITCODE -ne 0) { throw 'Pixel conversion check build failed.' }
& "$projectRoot\dist\PixelConversionChecks.exe"
if($LASTEXITCODE -ne 0) { throw 'Pixel conversion checks failed.' }
& cl.exe /nologo /std:c++20 /EHsc /O2 /MT "/I$cppwinrt" "/Fo$output\FrameProcessingBenchmark.obj" "/Fe$output\FrameProcessingBenchmark.exe" "$projectRoot\tests\FrameProcessingBenchmark.cpp" /link WindowsApp.lib
if($LASTEXITCODE -ne 0) { throw 'Frame processing benchmark compilation failed.' }
[IO.File]::Delete((Join-Path $output 'FrameProcessingBenchmark.obj'))
& cl.exe /nologo /std:c++20 /EHsc /O2 /MT /DUNICODE /D_UNICODE "/I$cppwinrt" "/Fo$output\SmartViewReceiver.obj" "/Fe$output\SmartViewReceiver.exe" "$PSScriptRoot\SmartViewReceiver.cpp" /link /SUBSYSTEM:WINDOWS WindowsApp.lib Shell32.lib
if($LASTEXITCODE -ne 0) { throw 'Smart View receiver compilation failed.' }
[IO.File]::Delete((Join-Path $output 'SmartViewReceiver.obj'))
Write-Output "Built receiver in $output"
