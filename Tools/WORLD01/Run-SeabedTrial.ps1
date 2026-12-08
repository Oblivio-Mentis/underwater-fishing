param(
    [Parameter(Mandatory)][string] $Player,
    [Parameter(Mandatory)][string] $OutputDirectory,
    [int] $Port = 18277
)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Player).Path
if (Test-Path -LiteralPath $OutputDirectory) { throw "Choose a new output directory: $OutputDirectory" }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$run = (Resolve-Path -LiteralPath $OutputDirectory).Path
foreach ($leaf in 'host', 'peer-1', 'peer-2', 'peer-3', 'late') {
    New-Item -ItemType Directory -Path (Join-Path $run $leaf) -Force | Out-Null
}
function Start-Player([string[]] $Options) {
    $quoted = foreach ($option in $Options) { '"' + $option + '"' }
    Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -ArgumentList ($quoted -join ' ') -WindowStyle Hidden -PassThru
}
function Wait-File([string] $Path, [int] $Seconds, [string] $Description) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while (!(Test-Path -LiteralPath $Path)) {
        $failure = Get-ChildItem -LiteralPath $run -Filter '*-error.txt' | Select-Object -First 1
        if ($failure) { throw (Get-Content -Raw -LiteralPath $failure.FullName) }
        if ((Get-Date) -ge $deadline) { throw "Timed out: $Description" }
        Start-Sleep -Milliseconds 500
    }
}
$common = @('-noaudio', '-batchmode', '-force-d3d11', '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720',
    '-job-worker-count', '2', '-raid-local-port', "$Port", '-raid-world-seed', '424242', '-raid-seabed-trial', $run, '-raid-seabed-peers', '4')
$processes = @()
try {
    $processes += Start-Player ($common + @('-raid-host', '-raid-seabed-peer', '0', '-raid-save', "$run/host/team.json",
        '-raid-profile', '137923b3-3adf-4f24-8c1c-43dc48ee1198', '-logFile', "$run/host/player.log"))
    Start-Sleep -Seconds 8
    foreach ($index in 1..3) {
        $processes += Start-Player ($common + @('-raid-client', '-raid-seabed-peer', "$index", '-raid-save', "$run/peer-$index/team.json",
            '-raid-profile', "86a1d665-8b18-4a02-a076-a92bb501831$index", '-logFile', "$run/peer-$index/player.log"))
        Start-Sleep -Seconds 2
    }
    Wait-File "$run/result.json" 240 'simultaneous collection by host and three clients'
    $processes += Start-Player ($common + @('-raid-client', '-raid-seabed-peer', '4', '-raid-seabed-late',
        '-raid-save', "$run/late/team.json", '-raid-profile', '86a1d665-8b18-4a02-a076-a92bb5018314', '-logFile', "$run/late/player.log"))
    Wait-File "$run/complete.txt" 120 'late join verification'
    Get-Content -Raw -LiteralPath "$run/result.json"
    Get-Content -Raw -LiteralPath "$run/late.json"
} finally {
    foreach ($process in $processes) {
        if ($process -and !$process.HasExited) { $process.Kill(); $process.WaitForExit() }
    }
}
