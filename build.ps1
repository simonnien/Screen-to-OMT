param([string]$OutputName='Screen-to-OMT.exe')
$ErrorActionPreference='Stop'
if([IO.Path]::GetFileName($OutputName) -ne $OutputName) { throw 'OutputName must be a file name' }
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /main:ScreenToOmt /win32icon:"$PSScriptRoot\assets\screen-to-omt-gray-green-v1.ico" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll /out:"$PSScriptRoot\$OutputName" "$PSScriptRoot\src\Native.cs" "$PSScriptRoot\src\AudioInput.cs" "$PSScriptRoot\src\AudioMixOutput.cs" "$PSScriptRoot\src\HttpAudioStream.cs" "$PSScriptRoot\src\VideoInput.cs" "$PSScriptRoot\src\WindowSources.cs" "$PSScriptRoot\src\SmartViewSession.cs" "$PSScriptRoot\src\AdbClient.cs" "$PSScriptRoot\src\ScrcpySession.cs" "$PSScriptRoot\src\AndroidNetworkDialog.cs" "$PSScriptRoot\src\MainForm.cs" "$PSScriptRoot\src\AssemblyInfo.cs"
if($LASTEXITCODE -ne 0) { throw 'Screen to OMT build failed' }
