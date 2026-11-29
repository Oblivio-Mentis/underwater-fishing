param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][string]$Output,
    [int]$Port=21844,
    [switch]$Encounter,
    [ValidateSet("observe","fish","portraits","wild-open","wild-cover","wild-kelp","wild-fish","wild-crew","wild-retreat","wild-attack","wild-quiet")][string]$Behaviour="observe",
    [switch]$BatchStills,
    [string]$Tour,
    [string]$Marks="$PSScriptRoot/full-marks.json"
)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Player).Path
if(Test-Path -LiteralPath $Output){throw "Choose a fresh run directory: $Output"}
foreach($name in 'host','peer'){[void][IO.Directory]::CreateDirectory((Join-Path $Output $name))}
$run=(Resolve-Path -LiteralPath $Output).Path
function Launch([string[]]$options){
    $options=@('-noaudio','-force-d3d11','-screen-fullscreen','0','-screen-width','1920','-screen-height','1080','-raid-local-port',"$Port",'-job-worker-count','3')+$options
    Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -ArgumentList (($options|ForEach-Object{'"'+$_+'"'}) -join ' ') -WindowStyle Hidden -PassThru
}
$game=$null
$client=$null
try {
    $opts=@('-raid-host','-raid-ui-probe',"$run/host",'-raid-save',"$run/host.json",'-raid-foundation',$run,'-raid-foundation-marks',(Resolve-Path -LiteralPath $Marks).Path,'-logFile',"$run/host.log",'-raid-profile','76119edf-50e7-4444-aef0-720c2761a479')
    if($Tour){$opts+=@('-raid-foundation-tour',(Resolve-Path -LiteralPath $Tour).Path)}
    elseif($Encounter){$opts+=@('-raid-foundation-encounter','-raid-foundation-behaviour',$Behaviour)}
    elseif($BatchStills){$opts+='-batchmode'}
    $game=Launch $opts
    $until=(Get-Date).AddSeconds(120)
    while(!(Test-Path -LiteralPath "$run/host/state.json")){
        if($game.HasExited -or (Get-Date) -gt $until){throw 'Host failed to start'}
        Start-Sleep -Milliseconds 400
    }
    $client=Launch @('-batchmode','-raid-client','-raid-ui-probe',"$run/peer",'-raid-save',"$run/peer.json",'-logFile',"$run/peer.log",'-raid-profile','5a26c9d1-44d6-4bd6-9d77-4367d1850321')
    $until=(Get-Date).AddMinutes(7)
    do{
        Start-Sleep -Milliseconds 500
        $result=$null
        if(Test-Path -LiteralPath "$run/foundation.json"){try{$result=Get-Content -Raw -LiteralPath "$run/foundation.json" -Encoding utf8|ConvertFrom-Json}catch{}}
        if($result -and $result.status -ne 'running'){Write-Output "$($result.status) $run/foundation.json"; if($result.status -eq 'failed'){throw $result.error};return}
        if($game.HasExited -or $client.HasExited -or (Get-Date) -gt $until){throw "Capture stopped at $($result.phase). See $run/host.log"}
    }while($true)
}finally{
    foreach($p in $client,$game){if($p -and !$p.HasExited){$p.Kill();$p.WaitForExit()}}
}
