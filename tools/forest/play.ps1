[CmdletBinding()]
param(
    [string] $CapturePath,
    [ValidateCount(2, 2)] [double[]] $CapturePosition,
    [ValidateRange(-180, 180)] [float] $CaptureHeading = -25,
    [switch] $QuitAfterCapture,
    [switch] $CaptureUi,
    [switch] $Flashlight,
    [string] $SurfaceReport,
    [switch] $QuitAfterSurface,
    [string] $AcousticReport,
    [switch] $QuitAfterAcoustic,
    [string] $OpticReport,
    [switch] $QuitAfterOptic,
    [string] $SurvivalReport,
    [switch] $QuitAfterSurvival,
    [string] $ProgressReport,
    [switch] $QuitAfterProgress,
    [string] $FirstPersonReport,
    [switch] $PoseSurvey,
    [switch] $QuitAfterFirstPerson,
    [string] $ImpactReport,
    [switch] $QuitAfterImpact,
    [string] $SmokeReport,
    [switch] $QuitAfterSmokeTest,
    [string] $BallisticReport,
    [switch] $QuitAfterBallistic,
    [string] $EcologyReport,
    [switch] $QuitAfterEcology,
    [string] $SoakReport,
    [ValidateRange(90, 600)] [int] $SoakSeconds = 120,
    [switch] $QuitAfterSoak,
    [ValidateSet('river', 'shore', 'grove', 'underwater', 'body', 'wildlife', 'rifle', 'deer', 'raven', 'trout', 'rabbit')]
    [string] $View = 'shore',
    [ValidateRange(6, 16)] [float] $Exposure = 8,
    [ValidateRange(30, 400)] [float] $MistDistance = 76,
    [ValidateRange(0, 30)] [float] $WaterWind = 13,
    [ValidateRange(45, 95)] [float] $FieldOfView = 65,
    [switch] $Clouds = $true,
    [ValidateRange(1, 85)] [float] $SunElevation = 5,
    [ValidateRange(-180, 180)] [float] $SunAzimuth = -42,
    [ValidateRange(0, 1)] [float] $Rain = 0.85,
    [ValidateRange(0, 3000)] [float] $SkyFill = 24,
    [ValidateRange(20, 10000)] [float] $SkyLux = 220,
    [ValidateRange(0, 8)] [float] $AmbientLight = 1.4,
    [ValidateRange(0, 500)] [float] $EquipmentFill = 180,
    [ValidateSet('d3d11', 'd3d12')] [string] $GraphicsApi = 'd3d11'
)

$ErrorActionPreference = 'Stop'
if ($PoseSurvey -and -not $FirstPersonReport) { throw 'PoseSurvey requires a FirstPersonReport output path.' }
if ($CapturePosition -and (-not $CapturePath -or $View -in @('underwater', 'deer', 'raven', 'trout', 'rabbit'))) {
    throw 'CapturePosition requires a terrain screenshot and a normal landscape view.'
}
foreach ($coordinate in $CapturePosition) {
    if (-not [double]::IsFinite($coordinate) -or [Math]::Abs($coordinate) -gt 1000000) { throw 'Capture coordinates must be finite and within one million metres.' }
}
if ($View -in @('deer', 'raven', 'trout', 'rabbit') -and -not $CapturePath) {
    throw 'Close wildlife inspection views require -CapturePath; use -View wildlife for ordinary play.'
}
if ((@($CapturePath, $SmokeReport, $BallisticReport, $EcologyReport, $SoakReport, $FirstPersonReport, $ImpactReport, $OpticReport, $SurvivalReport, $ProgressReport, $AcousticReport, $SurfaceReport) | Where-Object { $_ }).Count -gt 1) {
    throw 'Run visual capture, smoke checks and sustained traversal separately.'
}
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$buildDirectory = Join-Path $repositoryRoot 'artifacts\forest\build'
$executable = Join-Path $buildDirectory 'ForestExpedition.exe'
$logDirectory = Join-Path $repositoryRoot 'artifacts\forest\logs'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw 'The native game has not been built yet. Run tools/forest/build.ps1 first.'
}
$runningGame = Get-CimInstance Win32_Process -Filter "Name = 'ForestExpedition.exe'" |
    Where-Object { $_.ExecutablePath -eq $executable }
if ($runningGame) {
    throw 'Forest Expedition is already running from this build directory. Close that session before launching another.'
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
$arguments += ' --sky-lux ' + $SkyLux.ToString($culture)
$arguments += ' --equipment-fill ' + $EquipmentFill.ToString($culture)
if (-not $Clouds) { $arguments += ' --clear-sky' }
if ($Flashlight) { $arguments += ' --flashlight' }
if ($SurfaceReport) {
    $arguments += ' --surface-report "' + [System.IO.Path]::GetFullPath($SurfaceReport) + '"'
    if ($QuitAfterSurface) { $arguments += ' --quit-after-surface' }
}
if ($AcousticReport) {
    $arguments += ' --acoustic-report "' + [System.IO.Path]::GetFullPath($AcousticReport) + '"'
    if ($QuitAfterAcoustic) { $arguments += ' --quit-after-acoustic' }
}
if ($OpticReport) {
    $arguments += ' --optic-report "' + [System.IO.Path]::GetFullPath($OpticReport) + '"'
    if ($QuitAfterOptic) { $arguments += ' --quit-after-optic' }
}
if ($SurvivalReport) {
    $arguments += ' --survival-report "' + [System.IO.Path]::GetFullPath($SurvivalReport) + '"'
    if ($QuitAfterSurvival) { $arguments += ' --quit-after-survival' }
}
if ($ProgressReport) {
    $arguments += ' --progress-report "' + [System.IO.Path]::GetFullPath($ProgressReport) + '"'
    if ($QuitAfterProgress) { $arguments += ' --quit-after-progress' }
}
if ($FirstPersonReport) {
    $arguments += ' --first-person-report "' + [System.IO.Path]::GetFullPath($FirstPersonReport) + '"'
    if ($PoseSurvey) { $arguments += ' --pose-survey' }
    if ($QuitAfterFirstPerson) { $arguments += ' --quit-after-first-person' }
}
if ($ImpactReport) {
    $arguments += ' --impact-report "' + [System.IO.Path]::GetFullPath($ImpactReport) + '"'
    if ($QuitAfterImpact) { $arguments += ' --quit-after-impact' }
}
$arguments += ' --sun-elevation ' + $SunElevation.ToString($culture) + ' --sun-azimuth ' + $SunAzimuth.ToString($culture)
if ($CapturePath) {
    $resolvedCapture = [System.IO.Path]::GetFullPath($CapturePath)
    $arguments += ' --capture "' + $resolvedCapture + '"'
    if ($QuitAfterCapture) { $arguments += ' --quit-after-capture' }
    if ($CaptureUi) { $arguments += ' --capture-ui' }
    if ($CapturePosition) {
        $arguments += ' --capture-position ' + $CapturePosition[0].ToString($culture) + ' ' + $CapturePosition[1].ToString($culture)
        $arguments += ' --capture-heading ' + $CaptureHeading.ToString($culture)
    }
}
if ($SmokeReport) {
    $arguments += ' --smoke-test "' + [System.IO.Path]::GetFullPath($SmokeReport) + '"'
    if ($QuitAfterSmokeTest) { $arguments += ' --smoke-test-quit' }
}
if ($EcologyReport) {
    $arguments += ' --ecology-report "' + [System.IO.Path]::GetFullPath($EcologyReport) + '"'
    if ($QuitAfterEcology) { $arguments += ' --quit-after-ecology' }
}
if ($BallisticReport) {
    $arguments += ' --ballistic-test "' + [System.IO.Path]::GetFullPath($BallisticReport) + '"'
    if ($QuitAfterBallistic) { $arguments += ' --ballistic-test-quit' }
}
if ($SoakReport) {
    $arguments += ' --soak-report "' + [System.IO.Path]::GetFullPath($SoakReport) + '" --soak-seconds ' + $SoakSeconds
    if ($QuitAfterSoak) { $arguments += ' --quit-after-soak' }
}
$playerProcess = Start-Process -FilePath $executable -WorkingDirectory $buildDirectory -ArgumentList $arguments -PassThru
Write-Output "Forest Expedition launched (process $($playerProcess.Id))."
