# Pass the existing authenticated seed API so this step uses the same avatar and WEB5 host.
[CmdletBinding()]
param([Guid]$Owner,[scriptblock]$Request,[switch]$PlanOnly)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$missions=@(
    @{
        name='The First Footprint'
        description='Anorak and the two park trees trace a lost hatchling across time.'
        quests=@('Restoration of Harmony: Find the Endangered Trees','Oak Guardian: Gather the Fallen Seeds','Park Steward: Clear the Litter')
    },
    @{
        name='The Lost Lullaby'
        description='Recover the song that guides Fern home without draining the forest.'
        quests=@('Chromatic Canopy: Any Path','Celestial Garden: Follow the Sequence','Renewal Cycle: Living Echoes','Custodians of Scarcity')
    },
    @{
        name='Signals Through the Rift'
        description='Decode the city portals and learn where the silver key came from.'
        quests=@('GeoHotSpot Signals: Four Ways In','GeoHotSpot Rewards: Purple Protocol','GeoHotSpot Limits: Shared Ground')
    }
)
$requires=@{
    'Celestial Garden: Follow the Sequence'='Chromatic Canopy: Any Path'
    'Custodians of Scarcity'='Renewal Cycle: Living Echoes'
    'GeoHotSpot Rewards: Purple Protocol'='GeoHotSpot Signals: Four Ways In'
}
if($PlanOnly){@{missions=$missions;requires=$requires}|ConvertTo-Json -Depth 6;return}
if(!$Request -or $Owner -eq [Guid]::Empty){throw 'A signed-in story author is required.'}
$rows=@(& $Request 'quests/all-for-avatar/game')
$prior=@(& $Request 'missions')
$quests=@{}
foreach($name in $missions.quests){
    $match=@($rows|Where-Object name -eq $name)
    if($match.Count -ne 1){throw "Expected exactly one quest named $name"}
    $record=& $Request "quests/$([Guid]$match[0].id)"
    if([Guid]$record.createdByAvatarId -ne $Owner -or [Guid]$record.id -ne [Guid]$match[0].id -or
        $record.name -ne $name -or [Guid]$record.id -eq [Guid]::Empty){throw "Unexpected quest identity for $name"}
    $quests[$name]=$record
}
foreach($mission in $missions){
    $matchesByName=@($prior|Where-Object { $_.name -eq $mission.name -and [Guid]$_.createdByAvatarId -eq $Owner })
    if($matchesByName.Count -gt 1){throw "Duplicate mission: $($mission.name)"}
    $id=[Guid]::Empty
    if($matchesByName.Count -eq 1){$id=[Guid]$matchesByName[0].id}
    foreach($name in $mission.quests){
        $current=[Guid]$quests[$name].parentMissionId
        if($current -ne [Guid]::Empty -and $current -ne $id){throw "$name already belongs to another mission"}
    }
    if($id -eq [Guid]::Empty){
        $created=& $Request 'missions' 'Post' @{name=$mission.name;description=$mission.description;missionType=0;createdByAvatarId=$Owner}
        $id=[Guid]$created.id
    }
    $check=& $Request "missions/$id"
    if($id -eq [Guid]::Empty -or [Guid]$check.id -ne $id -or $check.name -ne $mission.name -or
        [Guid]$check.createdByAvatarId -ne $Owner){throw "Cannot verify $($mission.name)"}
    foreach($name in $mission.quests){
        $q=$quests[$name]
        $changed=[Guid]$q.parentMissionId -ne $id
        $q.parentMissionId=$id
        $need=$null
        # Do not relock a player's active or finished story during migration.
        if($requires.ContainsKey($name) -and "$($q.status)" -in '0','NotStarted'){
            $need=[string]$quests[$requires[$name]].id
            if($need -notin $q.prerequisiteQuestIds){
                $q.prerequisiteQuestIds=@($q.prerequisiteQuestIds|Where-Object {$_})+@($need)
                $changed=$true
            }
        }
        if(!$changed){continue}
        $null=& $Request "quests/$($q.id)" 'Put' $q
        $saved=& $Request "quests/$($q.id)"
        if([Guid]$saved.parentMissionId -ne $id -or ($need -and $need -notin $saved.prerequisiteQuestIds) -or
            "$($saved.status)" -ne "$($q.status)" -or ($saved.objectives.id -join ',') -ne ($q.objectives.id -join ',')){
            throw "Mission link or progress verification failed for $name"
        }
    }
}
