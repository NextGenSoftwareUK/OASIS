$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$link=Join-Path $PSScriptRoot 'link_our_world_story.ps1'
$plan=& $link -PlanOnly|ConvertFrom-Json
$author=[Guid]::NewGuid()
$store=@{}
$missionStore=@{}
$writes=[Collections.Generic.List[string]]::new()
foreach($title in $plan.missions.quests){
    $key=[Guid]::NewGuid().ToString()
    $store[$key]=[pscustomobject]@{name=$title;id=$key;createdByAvatarId=$author;parentMissionId=[Guid]::Empty
        prerequisiteQuestIds=@();status='NotStarted';objectives=@([pscustomobject]@{id=[Guid]::NewGuid()})}
}
if($store.Count -ne 10){throw 'Expected ten story quests.'}
$active=$store.Values|Where-Object name -eq 'Custodians of Scarcity'
$active.status='InProgress'
$api={
    param($path,$method='Get',$body=$null)
    if($method -ne 'Get'){$writes.Add($path)}
    if($path -eq 'quests/all-for-avatar/game'){return $store.Values}
    if($path -eq 'missions'){
        if($method -eq 'Get'){return $missionStore.Values}
        $body.id=[Guid]::NewGuid().ToString()
        $missionStore[$body.id]=$body
        return $body
    }
    $kind,$key=$path.Split('/')
    if($kind -eq 'missions'){return $missionStore[$key]}
    if($kind -ne 'quests' -or !$store.ContainsKey($key)){throw "Unexpected request $path"}
    if($method -eq 'Put'){$store[$key]=$body}
    return $store[$key]|ConvertTo-Json -Depth 8|ConvertFrom-Json
}
& $link -Owner $author -Request $api
if($writes.Count -ne 13 -or $missionStore.Count -ne 3){throw 'Incorrect mission or quest write count.'}
if(($store.Values|Where-Object {$_.prerequisiteQuestIds.Count -eq 1}).Count -ne 2){throw 'Missing dependencies.'}
if($store[$active.id].prerequisiteQuestIds.Count -ne 0){throw 'An active quest was relocked.'}
$writes.Clear()
& $link -Owner $author -Request $api
if($writes.Count){throw 'Repeated setup made additional writes.'}
$rejected=$false
try{& $link -Owner ([Guid]::NewGuid()) -Request $api}catch{$rejected=$_.Exception.Message -like 'Unexpected quest identity*'}
if(!$rejected -or $writes.Count){throw 'Foreign quest was not rejected.'}
Write-Output 'Story links passed: ownership, three missions, ten quests, prerequisites, active progress, replay.'
