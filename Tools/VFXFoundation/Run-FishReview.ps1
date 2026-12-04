param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][string]$Output,
    [ValidateSet('Return','Recovery','Dorsal','Grazing','Caudal','Cruise','Fauna','School','Needlefish','Lanternfish','Bristlefish','Sailray','Bottom','Coop','Rescue','Break','Reservoir','Blast','Defense','LateJoin','Soak','Budget','LastEscape')][string]$Scenario,
    [ValidateSet('capture','profile')][string]$Mode='capture',
    [ValidateSet('d3d11','d3d12')][string]$Graphics='d3d11',
    [int]$Port=25131,[int]$Width=1920,[int]$Height=1080,[int]$TargetFps=-1,
    [switch]$Film,[switch]$PeerFilm,[switch]$Clean,[switch]$CrossingCrew,
    [int]$WorldSeed,[switch]$FourthObserver,
    [string]$ContinuousEncoder,[ValidateRange(1.25,6.0)][float]$ViewDistance,[ValidateSet("off","on")][string]$Refraction,[ValidateSet("contact","surge","stroke")][string]$StudyWake,[ValidateSet("A","B","C")][string]$Art
)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Player).Path
if (Test-Path -LiteralPath $Output){throw "Select a fresh output directory: $Output"}
if ($Mode -eq 'profile' -and ($Film -or $PeerFilm -or $Clean)){throw 'Frame measurements require an ordinary game window with effects enabled and recording disabled.'}
if($FourthObserver -and $Scenario -ne 'LateJoin'){throw 'The fourth observer belongs to the LateJoin scenario.'}
foreach($leaf in 'host','peer','results'){[void][IO.Directory]::CreateDirectory((Join-Path $Output $leaf))}
$run=(Resolve-Path -LiteralPath $Output).Path
$common=@('-noaudio',"-force-$Graphics",'-screen-fullscreen','0','-screen-width',"$Width",'-screen-height',"$Height",'-raid-local-port',"$Port",'-job-worker-count','3')
if($WorldSeed){$common+=@('-raid-world-seed',"$WorldSeed")}
if($ContinuousEncoder){$ContinuousEncoder=(Resolve-Path -LiteralPath $ContinuousEncoder).Path;$common+=@('-raid-review-encoder',$ContinuousEncoder)}
if($Refraction){$common+=@('-raid-fishing-refraction',$Refraction)}
if($Art){$common+=@('-raid-fishing-art',$Art)}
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
$fourth=$null
$fourthConfirmed=$false
$fourthDeadline=$null
try{
    $flags=@('-raid-host','-raid-ui-probe',"$run/host",'-raid-save',"$run/host/team.json",'-logFile',"$run/host/player.log",'-raid-profile','137923b3-3adf-4f24-8c1c-43dc48ee1198',
        '-raid-fishing-peer',"$run/peer",'-raid-fishing-report',"$run/results/fishing.json",'-raid-vfx-case',$Scenario,'-raid-vfx-mode',$Mode,'-raid-vfx-fps',"$TargetFps")
    if($CrossingCrew){$flags+=@('-raid-crew-view','crossing')}
    if($ViewDistance){$flags+=@('-raid-review-distance',$ViewDistance.ToString([cultureinfo]::InvariantCulture))}
    if($StudyWake){$flags+=@('-raid-study-wake',$StudyWake)}
    if($Mode -eq 'capture'){$flags+=@('-raid-vfx-trace',"$run/host/events.tsv")}
    if($Scenario -eq 'LateJoin'){
        [void][IO.Directory]::CreateDirectory("$run/late")
        $flags+=@('-raid-vfx-late-dir',"$run/late")
    }
    if($ContinuousEncoder){$flags+=@('-raid-review-record',"$run/host/continuous")}elseif($Film){$flags+=@('-raid-vfx-film','on')}
    $hostGame=Launch $flags
    $limit=(Get-Date).AddSeconds(90)
    do{
        Start-Sleep -Milliseconds 300
        $state=Snapshot "$run/host/state.json"
        if($hostGame.HasExited -or (Get-Date) -gt $limit){throw "Host did not start. See $run/host/player.log"}
    }until($state -and $state.connected -and $state.players -eq 1)
    $flags=@('-batchmode','-raid-client','-raid-ui-probe',"$run/peer",'-raid-save',"$run/peer/team.json",'-logFile',"$run/peer/player.log",'-raid-profile','86a1d665-8b18-4a02-a076-a92bb5018316')
    if($Mode -eq 'profile'){$flags+='-nographics'}else{$flags+=@('-raid-vfx-trace',"$run/peer/events.tsv")}
    if($PeerFilm -and $ContinuousEncoder){$flags+=@('-raid-review-record',"$run/peer/continuous")}elseif($ContinuousEncoder){$flags+='-nographics'}elseif($PeerFilm){$flags+=@('-raid-record',"$run/peer/movie",'220','-raid-record-clock')}
    $guest=Launch $flags
    if($hostGame.MainWindowHandle -ne 0){[void](New-Object -ComObject WScript.Shell).AppActivate($hostGame.Id)}
    $limit=(Get-Date).AddMinutes(5)
    do{
        Start-Sleep -Milliseconds 300
        $state=Snapshot "$run/results/fishing.json"
        if($Scenario -eq 'LateJoin' -and !$late -and $state.phase -eq 'LateJoinHolding'){
            $late=Launch @('-batchmode','-raid-client','-raid-ui-probe',"$run/late",'-raid-vfx-trace',"$run/late/events.tsv",
                '-raid-save',"$run/late/team.json",'-logFile',"$run/late/player.log",'-raid-profile','7eb60ae6-244f-41b9-884b-d83fe29a3f99')
        }
        if($FourthObserver -and $late -and !$fourth){
            [void][IO.Directory]::CreateDirectory("$run/fourth")
            $fourth=Launch @('-batchmode','-raid-client','-raid-ui-probe',"$run/fourth",'-logFile',"$run/fourth/player.log",
                '-raid-save',"$run/fourth/team.json",'-raid-profile','3c94e8c8-3703-43c6-a744-c624cff986a7')
        }
        if($fourth -and !$fourthConfirmed){
            $snapshot=Snapshot "$run/fourth/state.json"
            if($snapshot -and $snapshot.players -eq 4 -and $snapshot.activeBoltOwners -contains $state.host -and $snapshot.activeBoltOwners -contains $state.client){
                $fourthConfirmed=$true
                $snapshot | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8 -LiteralPath "$run/fourth-confirmed.json"
            }elseif($state.status -eq 'passed'){
                if(!$fourthDeadline){$fourthDeadline=(Get-Date).AddSeconds(8)}
                if($fourth.HasExited -or (Get-Date) -gt $fourthDeadline){throw "Fourth owner never observed both hooks: $run"}
                continue
            }
        }
        if($ContinuousEncoder -and $state -and $state.status -in 'passed','failed'){
            $recorders=@("$run/host/continuous")
            if($PeerFilm){$recorders+="$run/peer/continuous"}
            foreach($dir in $recorders){[IO.File]::WriteAllText("$dir/finish.request",'stop')}
            $drain=(Get-Date).AddSeconds(24)
            do{
                $unfinished=@($recorders|Where-Object{!(Test-Path -LiteralPath "$_/capture-end.tsv")})
                if(!$unfinished.Count){break}
                Start-Sleep -Milliseconds 100
            }while((Get-Date) -lt $drain)
            if($unfinished.Count){throw "Both native recorders must finish writing, check $run."}
            foreach($dir in $recorders){if((Get-Content "$dir/capture-end.tsv" -Raw) -notmatch 'workerError\s*$'){throw "Encoder error in $dir"}}
        }
        if($state -and $state.status -eq 'passed'){Write-Output "$Scenario $Mode passed: $run";return}
        if($state -and $state.status -eq 'failed'){throw "$($state.phase) / $($state.error)"}
        if($guest.HasExited -or $hostGame.HasExited -or (Get-Date) -gt $limit){throw "Trial stopped at $($state.phase). $run"}
    }while($true)
}finally{
    foreach($g in $fourth,$late,$guest,$hostGame){if($g -and !$g.HasExited){$g.Kill();$g.WaitForExit()}}
}
