param(
    [string]$OutputName='Screen-to-OMT.exe',
    [ValidateSet('Standard','UrlAudio')][string]$Variant='UrlAudio'
)
$ErrorActionPreference='Stop'
if([IO.Path]::GetFileName($OutputName) -ne $OutputName) { throw 'OutputName must be a file name' }
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$names=@('Native.cs','AudioInput.cs','VideoInput.cs','WindowSources.cs','SmartViewSession.cs','AdbClient.cs','ScrcpySession.cs','AndroidNetworkDialog.cs','MainForm.cs','AssemblyInfo.cs')
$options=@('/nologo','/target:winexe','/platform:x64','/optimize+','/main:ScreenToOmt','/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.Xml.dll',"/win32icon:$PSScriptRoot\assets\screen-to-omt-gray-green-v1.ico","/out:$PSScriptRoot\$OutputName")
if($Variant -eq 'Standard') { $options+='/define:NO_HTTP_AUDIO' }
else { $names+=@('AudioMixOutput.cs','HttpAudioStream.cs') }
$sources=@($names | ForEach-Object {Join-Path $PSScriptRoot ('src\'+$_)})
& $compiler $options $sources
if($LASTEXITCODE -ne 0) { throw 'Screen to OMT build failed' }