$ErrorActionPreference='Stop'
$mode=Get-ItemPropertyValue -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' -Name AllowDevelopmentWithoutDevLicense -ErrorAction SilentlyContinue
if($mode -ne 1) { throw 'This unsigned test package needs Windows Developer Mode. Enable it manually in Windows Settings, then run this script again. This script does not change Developer Mode or certificate trust.' }
Add-AppxPackage -Register (Join-Path $PSScriptRoot 'AppxManifest.xml')
Write-Output 'Smart View receiver registered for the current Windows user. Start the Android input from Wireless Screen to OMT.'
