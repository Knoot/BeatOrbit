param(
    [Parameter(Mandatory = $true)][string]$UnityEditor,
    [Parameter(Mandatory = $true)][ValidateSet('1.40.8', '1.44.1')][string]$GameVersion
)

$ErrorActionPreference = 'Stop'
$editor = (Resolve-Path -LiteralPath $UnityEditor).Path
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root ".local/shader-$GameVersion"
$output = Join-Path $project 'output'
New-Item -ItemType Directory -Force -Path "$project/Assets/Editor", "$project/ProjectSettings", $output | Out-Null
Copy-Item -LiteralPath "$root/Assets/AudioReactive.shader" -Destination "$project/Assets"
Copy-Item -LiteralPath "$PSScriptRoot/BuildAudioShader.cs" -Destination "$project/Assets/Editor"

$log = Join-Path $project 'build.log'
$env:BEATORBIT_SHADER_OUTPUT = $output
$process = Start-Process -FilePath $editor -ArgumentList @(
    '-batchmode', '-nographics', '-quit', '-projectPath', ('"{0}"' -f $project),
    '-executeMethod', 'BuildAudioShader.Build', '-logFile', ('"{0}"' -f $log)
) -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$output/audio-reactive.bundle")) {
    throw "Audio shader build failed. See $log"
}

Copy-Item -LiteralPath "$output/audio-reactive.bundle" -Destination "$root/Assets/AudioReactive.$GameVersion.bundle"
