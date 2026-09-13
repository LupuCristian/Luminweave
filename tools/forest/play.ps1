[CmdletBinding()]
param(
    [string] $CapturePath,
    [switch] $QuitAfterCapture,
    [switch] $CaptureUi,
    [string] $SmokeReport,
    [switch] $QuitAfterSmokeTest,
    [string] $EcologyReport,
    [switch] $QuitAfterEcology,
    [string] $SoakReport,
    [ValidateRange(90, 600)] [int] $SoakSeconds = 120,
    [switch] $QuitAfterSoak,
    [ValidateSet('river', 'shore', 'grove', 'underwater', 'body', 'wildlife', 'rifle')]
    [string] $View = 'shore',
    [ValidateRange(7, 16)] [float] $Exposure = 8.2,
    [ValidateRange(30, 400)] [float] $MistDistance = 105,
    [ValidateRange(0, 30)] [float] $WaterWind = 8,
    [ValidateRange(45, 95)] [float] $FieldOfView = 65,
    [switch] $Clouds = $true,
    [ValidateRange(3, 85)] [float] $SunElevation = 15,
    [ValidateRange(-180, 180)] [float] $SunAzimuth = -42,
    [ValidateRange(0, 1)] [float] $Rain = 0.55,
    [ValidateRange(0, 3000)] [float] $SkyFill = 800,
    [ValidateRange(0, 8)] [float] $AmbientLight = 2,
    [ValidateSet('d3d11', 'd3d12')] [string] $GraphicsApi = 'd3d11'
)

$ErrorActionPreference = 'Stop'
if ((@($CapturePath, $SmokeReport, $EcologyReport, $SoakReport) | Where-Object { $_ }).Count -gt 1) {
    throw 'Run visual capture, smoke checks and sustained traversal separately.'
}
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$buildDirectory = Join-Path $repositoryRoot 'artifacts\forest\build'
$executable = Join-Path $buildDirectory 'ForestExpedition.exe'
$logDirectory = Join-Path $repositoryRoot 'artifacts\forest\logs'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw 'The native game has not been built yet. Run tools/forest/build.ps1 first.'
}
New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
$playerLog = Join-Path $logDirectory 'player.log'
if (Test-Path -LiteralPath $playerLog -PathType Leaf) {
    # Keep diagnostics from the previous session, especially native GPU crashes.
    $previousLog = Join-Path $logDirectory ('player-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.log')
    Copy-Item -LiteralPath $playerLog -Destination $previousLog
}
$arguments = '-screen-fullscreen 0 -screen-width 1600 -screen-height 900 -logFile "' +
    $playerLog + '" -force-' + $GraphicsApi
$arguments += ' --view ' + $View
$culture = [System.Globalization.CultureInfo]::InvariantCulture
$arguments += ' --exposure ' + $Exposure.ToString($culture) + ' --mist-distance ' + $MistDistance.ToString($culture)
$arguments += ' --water-wind ' + $WaterWind.ToString($culture)
$arguments += ' --fov ' + $FieldOfView.ToString($culture)
$arguments += ' --rain ' + $Rain.ToString($culture)
$arguments += ' --sky-fill ' + $SkyFill.ToString($culture) + ' --ambient-light ' + $AmbientLight.ToString($culture)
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
if ($EcologyReport) {
    $arguments += ' --ecology-report "' + [System.IO.Path]::GetFullPath($EcologyReport) + '"'
    if ($QuitAfterEcology) { $arguments += ' --quit-after-ecology' }
}
if ($SoakReport) {
    $arguments += ' --soak-report "' + [System.IO.Path]::GetFullPath($SoakReport) + '" --soak-seconds ' + $SoakSeconds
    if ($QuitAfterSoak) { $arguments += ' --quit-after-soak' }
}
$playerProcess = Start-Process -FilePath $executable -WorkingDirectory $buildDirectory -ArgumentList $arguments -PassThru
Write-Output "Forest Expedition launched (process $($playerProcess.Id))."
