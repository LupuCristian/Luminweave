[CmdletBinding()]
param(
    [string] $CapturePath,
    [switch] $QuitAfterCapture,
    [switch] $CaptureUi,
    [string] $SmokeReport,
    [switch] $QuitAfterSmokeTest,
    [ValidateSet('river', 'shore', 'grove')]
    [string] $View = 'shore',
    [ValidateRange(8, 16)] [float] $Exposure = 11.6,
    [ValidateRange(30, 400)] [float] $MistDistance = 130,
    [ValidateRange(0, 30)] [float] $WaterWind = 8,
    [ValidateRange(45, 95)] [float] $FieldOfView = 65,
    [switch] $Clouds = $true,
    [ValidateRange(10, 85)] [float] $SunElevation = 48,
    [ValidateRange(-180, 180)] [float] $SunAzimuth = -42
)

$ErrorActionPreference = 'Stop'
if ($CapturePath -and $SmokeReport) { throw 'Run visual capture and movement diagnostics separately.' }
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$buildDirectory = Join-Path $repositoryRoot 'artifacts\forest\build'
$executable = Join-Path $buildDirectory 'ForestExpedition.exe'
$logDirectory = Join-Path $repositoryRoot 'artifacts\forest\logs'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw 'The native game has not been built yet. Run tools/forest/build.ps1 first.'
}
New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
$arguments = '-screen-fullscreen 0 -screen-width 1600 -screen-height 900 -logFile "' +
    (Join-Path $logDirectory 'player.log') + '"'
$arguments += ' --view ' + $View
$culture = [System.Globalization.CultureInfo]::InvariantCulture
$arguments += ' --exposure ' + $Exposure.ToString($culture) + ' --mist-distance ' + $MistDistance.ToString($culture)
$arguments += ' --water-wind ' + $WaterWind.ToString($culture)
$arguments += ' --fov ' + $FieldOfView.ToString($culture)
if (-not $Clouds) { $arguments += ' --clear-sky' }
$arguments += ' --sun-elevation ' + $SunElevation.ToString($culture) + ' --sun-azimuth ' + $SunAzimuth.ToString($culture)
if ($CapturePath) {
    $resolvedCapture = [System.IO.Path]::GetFullPath($CapturePath)
    $arguments += ' --capture "' + $resolvedCapture + '"'
    if ($QuitAfterCapture) { $arguments += ' --quit-after-capture' }
    if ($CaptureUi) { $arguments += ' --capture-ui' }
}
if ($SmokeReport) {
    $arguments += ' --smoke-test "' + [System.IO.Path]::GetFullPath($SmokeReport) + '"'
    if ($QuitAfterSmokeTest) { $arguments += ' --smoke-test-quit' }
}
$playerProcess = Start-Process -FilePath $executable -WorkingDirectory $buildDirectory -ArgumentList $arguments -PassThru
Write-Output "Forest Expedition launched (process $($playerProcess.Id))."
