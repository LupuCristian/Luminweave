[CmdletBinding()]
param(
    [string] $EditorPath = 'C:\Program Files\Unity\Hub\Editor\6000.3.23f1\Editor\Unity.exe'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$projectRoot = Join-Path $repositoryRoot 'src\ForestExpedition'
$editorData = Join-Path (Split-Path -Parent $EditorPath) 'Data'
$scriptAssemblies = Join-Path $projectRoot 'Library\ScriptAssemblies'
if (-not (Test-Path -LiteralPath $scriptAssemblies -PathType Container)) {
    throw 'Unity must import the project once before its installed package assemblies can be used for this check.'
}

$sdk = (& dotnet --list-sdks | Select-Object -Last 1)
if ($LASTEXITCODE -ne 0 -or $sdk -notmatch '^([^ ]+) \[(.+)\]$') { throw 'An installed .NET SDK is required for the C# check.' }
$compilerPath = Join-Path $Matches[2] ($Matches[1] + '\Roslyn\bincore\csc.dll')
$validationDirectory = Join-Path $repositoryRoot 'artifacts\forest\validation'
New-Item -ItemType Directory -Path $validationDirectory -Force | Out-Null
$responsePath = Join-Path $validationDirectory 'forest-scripts.rsp'
$assemblyPath = Join-Path $validationDirectory 'ForestScriptsValidation.dll'
$compilerArguments = @('-nologo', '-target:library', '-nostdlib+', '-langversion:latest', '-unsafe+',
    '-define:UNITY_EDITOR,UNITY_STANDALONE_WIN,ENABLE_INPUT_SYSTEM')
$compilerArguments += '-out:"' + $assemblyPath + '"'
$references = @()
$references += Get-ChildItem -LiteralPath (Join-Path $editorData 'NetStandard\ref\2.1.0') -Filter '*.dll'
$references += Get-ChildItem -LiteralPath (Join-Path $editorData 'Managed') -Filter '*.dll'
$references += Get-ChildItem -LiteralPath (Join-Path $editorData 'Managed\UnityEngine') -Filter '*.dll'
$references += Get-ChildItem -LiteralPath $scriptAssemblies -Filter '*.dll' |
    Where-Object { $_.Name -notlike 'Assembly-CSharp*' }
foreach ($reference in ($references | Sort-Object FullName -Unique)) {
    $compilerArguments += '-r:"' + $reference.FullName + '"'
}
$sources = @(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'Assets\Scripts') -Filter '*.cs' -Recurse)
$sources += Get-ChildItem -LiteralPath (Join-Path $projectRoot 'Assets\Editor') -Filter '*.cs' -Recurse
foreach ($source in $sources) { $compilerArguments += '"' + $source.FullName + '"' }
Set-Content -LiteralPath $responsePath -Value $compilerArguments
& dotnet $compilerPath ('@' + $responsePath)
if ($LASTEXITCODE -ne 0) { throw "Forest C# validation failed. Compiler arguments: $responsePath" }
Write-Output "Forest C# validation passed ($($sources.Count) sources against the installed Unity/HDRP assemblies)."
