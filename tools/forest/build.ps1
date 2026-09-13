[CmdletBinding()]
param(
    [ValidateSet('BuildWindows', 'PrepareProject')]
    [string] $Action = 'BuildWindows',
    [string] $EditorPath = 'C:\Program Files\Unity\Hub\Editor\6000.3.23f1\Editor\Unity.exe'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$projectRoot = Join-Path $repositoryRoot 'src\ForestExpedition'
$logDirectory = Join-Path $repositoryRoot 'artifacts\forest\logs'
$logPath = Join-Path $logDirectory ('unity-' + $Action.ToLowerInvariant() + '.log')

if (-not (Test-Path -LiteralPath $EditorPath -PathType Leaf)) {
    throw "Unity editor was not found at '$EditorPath'. Pass -EditorPath with the installed editor path."
}
if (-not (Test-Path -LiteralPath (Join-Path $projectRoot 'ProjectSettings\ProjectVersion.txt'))) {
    throw "The Unity project is missing at '$projectRoot'."
}

$projectPattern = [regex]::Escape($projectRoot)
$runningEditor = Get-CimInstance Win32_Process -Filter "Name = 'Unity.exe'" |
    Where-Object { $_.CommandLine -match $projectPattern }
if ($runningEditor) {
    throw 'A Unity editor is already using ForestExpedition. Finish that operation before starting another build.'
}

$nativeExecutable = Join-Path $repositoryRoot 'artifacts\forest\build\ForestExpedition.exe'
$runningGame = Get-CimInstance Win32_Process -Filter "Name = 'ForestExpedition.exe'" |
    Where-Object { $_.ExecutablePath -eq $nativeExecutable }
if ($runningGame) {
    throw 'Forest Expedition is still running from this build directory. Close the game before replacing its build.'
}

New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
$method = 'ForestExpedition.Editor.ForestBuild.' + $Action
$unityArguments = '-batchmode -nographics -quit -projectPath "' + $projectRoot +
    '" -executeMethod ' + $method + ' -logFile "' + $logPath + '"'

Write-Output "Running $Action with Unity 6000.3. Logs: $logPath"
$process = Start-Process -FilePath $EditorPath -ArgumentList $unityArguments -WindowStyle Hidden -PassThru
# Wait for the editor itself; -Wait also tracks background descendants that can outlive a completed build.
$process.WaitForExit()
$process.Refresh()

if (-not (Test-Path -LiteralPath $logPath)) {
    throw "Unity produced no log. Process exit code: $($process.ExitCode)."
}

$log = Get-Content -LiteralPath $logPath -Raw
$marker = if ($Action -eq 'BuildWindows') { 'FOREST_BUILD_OK' } else { 'Forest project prepared with HDRP' }
if ($process.ExitCode -ne 0 -or $log -notmatch [regex]::Escape($marker)) {
    Get-Content -LiteralPath $logPath -Tail 80 | Write-Output
    throw "Unity $Action failed (exit $($process.ExitCode)). Full log: $logPath"
}

Select-String -LiteralPath $logPath -Pattern $marker | ForEach-Object { $_.Line }
Write-Output "Log: $logPath"
