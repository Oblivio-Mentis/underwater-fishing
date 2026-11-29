param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][string]$Output,
    [ValidateSet('Cruise','School','Needlefish','Lanternfish','Bristlefish','Sailray','Bottom','Coop','Rescue','Break','Reservoir','Blast','Defense','LateJoin','Soak')][string]$Scenario,
    [ValidateSet('capture','profile')][string]$Mode='capture',
    [ValidateSet('d3d11','d3d12')][string]$Graphics='d3d11',
    [int]$Port=25131,[int]$Width=1920,[int]$Height=1080,[int]$TargetFps=-1,
    [switch]$Film,[switch]$PeerFilm,[switch]$Clean
)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Player).Path
if (Test-Path -LiteralPath $Output){throw "Select a fresh output directory: $Output"}
if ($Mode -eq 'profile' -and ($Film -or $PeerFilm -or $Clean)){throw 'Frame measurements require an ordinary game window with effects enabled and recording disabled.'}
foreach($leaf in 'host','peer','results'){[void][IO.Directory]::CreateDirectory((Join-Path $Output $leaf))}
$run=(Resolve-Path -LiteralPath $Output).Path
$common=@('-noaudio',"-force-$Graphics",'-screen-fullscreen','0','-screen-width',"$Width",'-screen-height',"$Height",'-raid-local-port',"$Port",'-job-worker-count','3')
if($Clean){$common+=@('-raid-vfx-effects','off')}
function Launch([string[]]$options){
    # Focus unlocks the ordinary owner input gate and presentation drives hardware frame timings.
    $viewStyle=if($options -contains "-batchmode"){"Hidden"}else{"Normal"}
    $quoted=foreach($a in ($common+$options)){'"'+$a+'"'}
    Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -ArgumentList ($quoted -join ' ') -WindowStyle $viewStyle -PassThru
}
function Snapshot([string]$path){try{Get-Content -LiteralPath $path -Raw -Encoding utf8 -ErrorAction Stop|ConvertFrom-Json}catch{$null}}
$hostGame=$null
$guest=$null
$late=$null
try{
    $flags=@('-raid-host','-raid-ui-probe',"$run/host",'-raid-save',"$run/host/team.json",'-logFile',"$run/host/player.log",'-raid-profile','137923b3-3adf-4f24-8c1c-43dc48ee1198',
        '-raid-fishing-peer',"$run/peer",'-raid-fishing-report',"$run/results/fishing.json",'-raid-vfx-case',$Scenario,'-raid-vfx-mode',$Mode,'-raid-vfx-fps',"$TargetFps")
    if($Mode -eq 'capture'){$flags+=@('-raid-vfx-trace',"$run/host/events.tsv")}
    if($Scenario -eq 'LateJoin'){
        [void][IO.Directory]::CreateDirectory("$run/late")
        $flags+=@('-raid-vfx-late-dir',"$run/late")
    }
    if($Film){$flags+=@('-raid-vfx-film','on')}
    $hostGame=Launch $flags
    $limit=(Get-Date).AddSeconds(90)
    do{
        Start-Sleep -Milliseconds 300
        $state=Snapshot "$run/host/state.json"
        if($hostGame.HasExited -or (Get-Date) -gt $limit){throw "Host did not start. See $run/host/player.log"}
    }until($state -and $state.connected -and $state.players -eq 1)
    $flags=@('-batchmode','-raid-client','-raid-ui-probe',"$run/peer",'-raid-save',"$run/peer/team.json",'-logFile',"$run/peer/player.log",'-raid-profile','86a1d665-8b18-4a02-a076-a92bb5018316')
    if($Mode -eq 'profile'){$flags+='-nographics'}else{$flags+=@('-raid-vfx-trace',"$run/peer/events.tsv")}
    if($PeerFilm){$flags+=@('-raid-record',"$run/peer/movie",'220','-raid-record-clock')}
    $guest=Launch $flags
    $limit=(Get-Date).AddMinutes(5)
    do{
        Start-Sleep -Milliseconds 300
        $state=Snapshot "$run/results/fishing.json"
        if($Scenario -eq 'LateJoin' -and !$late -and $state.phase -eq 'LateJoinHolding'){
            $late=Launch @('-batchmode','-raid-client','-raid-ui-probe',"$run/late",'-raid-vfx-trace',"$run/late/events.tsv",
                '-raid-save',"$run/late/team.json",'-logFile',"$run/late/player.log",'-raid-profile','7eb60ae6-244f-41b9-884b-d83fe29a3f99')
        }
        if($state -and $state.status -eq 'passed'){Write-Output "$Scenario $Mode passed: $run";return}
        if($state -and $state.status -eq 'failed'){throw "$($state.phase) / $($state.error)"}
        if($guest.HasExited -or $hostGame.HasExited -or (Get-Date) -gt $limit){throw "Trial stopped at $($state.phase). $run"}
    }while($true)
}finally{
    foreach($g in $late,$guest,$hostGame){if($g -and !$g.HasExited){$g.Kill();$g.WaitForExit()}}
}
