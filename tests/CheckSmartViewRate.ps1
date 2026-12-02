param(
    [Parameter(Mandatory=$true)][datetime]$Since,
    [string]$LogPath=(Join-Path $PSScriptRoot '..\state\smartview-performance-0.log'),
    [double]$MinimumFps=20
)
$ErrorActionPreference='Stop'
# Run while the phone continuously scrolls or plays moving test content.
$samples=@(Get-Content -LiteralPath $LogPath | ForEach-Object {
    if($_ -match '^(\S+) STATS:events_fps=([0-9.]+) output_fps=([0-9.]+)') {
        if([datetime]::Parse($matches[1]).ToUniversalTime() -ge $Since.ToUniversalTime()) {
            [pscustomobject]@{Events=[double]::Parse($matches[2],[cultureinfo]::InvariantCulture);Output=[double]::Parse($matches[3],[cultureinfo]::InvariantCulture)}
        }
    }
})
if($samples.Count -lt 3) { throw 'Need at least three samples during continuous phone motion.' }
$peak=($samples.Output | Measure-Object -Maximum).Maximum
$average=($samples.Output | Measure-Object -Average).Average
Write-Output ('Samples={0}, peak_fps={1:F1}, average_fps={2:F1}' -f $samples.Count,$peak,$average)
if($peak -lt $MinimumFps) { throw "Low frame rate reproduced: peak remains below $MinimumFps fps." }
