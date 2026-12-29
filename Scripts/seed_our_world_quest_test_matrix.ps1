<#
.SYNOPSIS
Seeds four repeatable Our World quest fixtures and fourteen distinct GeoNFTs on the development APIs.

.DESCRIPTION
The suite creates two AnyOrder quests and two InOrder quests. Every objective owns a
different source NFT and GeoNFT placement, with varied names, descriptions, images,
rarities and collection rules. Two non-quest fixtures deliberately have zero allowance
to verify portal suppression without making a quest impossible. A manifest makes
interrupted runs resumable and keeps fixture identities stable. This script never
edits or resets the Anorak quest.
#>
[CmdletBinding()]
param(
    [string]$Web4BaseUrl = 'https://dev.api.web4.oasisomniverse.one',
    [string]$Web5BaseUrl = 'https://dev.api.starnet.oasisomniverse.one',
    [string]$CredentialPath = (Join-Path $env:LOCALAPPDATA 'OASIS/our-world-geonft-seed.credential.clixml'),
    [PSCredential]$Credential,
    [double]$Latitude = 31.54998,
    [double]$Longitude = 74.27728,
    [string]$ManifestPath = (Join-Path $env:LOCALAPPDATA 'OASIS/our-world-quest-test-matrix.json'),
    [switch]$Story,
    [switch]$PlanOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$imageRoot = 'https://raw.githubusercontent.com/NextGenSoftwareUK/OASIS/Development/Docs/Assets/OurWorld/TreeBigIcons'
$fixtures = @(
    [ordered]@{ key='aurora-fern'; name='Aurora Fern'; description='A luminous fern used to test alphabetical sorting and once-per-player collection.'; symbol='OWAF'; rarity='Uncommon'; image="$imageRoot/rainbow-tree.png"; bearing=20; distance=95; quest='any'; karma=10; xp=0; perm=$false; share=$true; global=0; player=1; cooldown=0 },
    [ordered]@{ key='cobalt-mushroom'; name='Cobalt Mushroom'; description='A cobalt forest specimen used to test descriptions, rarity sorting and search.'; symbol='OWCM'; rarity='Rare'; image="$imageRoot/lightning-tree.png"; bearing=70; distance=110; quest='any'; karma=0; xp=20; perm=$false; share=$true; global=0; player=1; cooldown=0 },
    [ordered]@{ key='ember-orchid'; name='Ember Orchid'; description='A warm orange orchid used to prove AnyOrder objectives complete independently.'; symbol='OWEO'; rarity='Epic'; image="$imageRoot/mycelium-tree.png"; bearing=120; distance=125; quest='any'; karma=25; xp=35; perm=$false; share=$true; global=0; player=1; cooldown=0 },
    [ordered]@{ key='moonlit-reed'; name='Moonlit Reed'; description='The first ordered objective and a permanent spawn with a thirty-second cooldown.'; symbol='OWMR'; rarity='Common'; image="$imageRoot/fruit-tree.png"; bearing=190; distance=105; quest='ordered'; karma=15; xp=5; perm=$true; share=$true; global=0; player=1; cooldown=30 },
    [ordered]@{ key='prism-bloom'; name='Prism Bloom'; description='The second ordered objective; each avatar may collect it twice and cannot share a claimed placement.'; symbol='OWPB'; rarity='Legendary'; image="$imageRoot/skeleton-tree.png"; bearing=240; distance=125; quest='ordered'; karma=40; xp=30; perm=$false; share=$false; global=0; player=2; cooldown=0 },
    [ordered]@{ key='verdant-starfruit'; name='Verdant Starfruit'; description='The final ordered objective; its global limit overrides the per-player value.'; symbol='OWVS'; rarity='Mythic'; image="$imageRoot/rainbow-tree.png"; bearing=300; distance=145; quest='ordered'; karma=80; xp=70; perm=$false; share=$true; global=5; player=1; cooldown=0 }
    [ordered]@{ key='solar-lotus'; name='Solar Lotus'; description='A radiant permanent specimen with immediate unlimited respawn.'; symbol='OWSL'; rarity='Celestial'; image="$imageRoot/lightning-tree.png"; bearing=330; distance=165; quest='respawn'; karma=5; xp=15; perm=$true; share=$true; global=0; player=1; cooldown=0 },
    [ordered]@{ key='tideglass-moss'; name='Tideglass Moss'; description='A translucent permanent specimen that becomes available again after twenty seconds.'; symbol='OWTM'; rarity='Uncommon'; image="$imageRoot/mycelium-tree.png"; bearing=350; distance=185; quest='respawn'; karma=20; xp=25; perm=$true; share=$true; global=0; player=1; cooldown=20 },
    [ordered]@{ key='echo-seed'; name='Echo Seed'; description='An unlimited per-player specimen with a ten-second personal cooldown.'; symbol='OWES'; rarity='Rare'; image="$imageRoot/fruit-tree.png"; bearing=10; distance=205; quest='respawn'; karma=35; xp=50; perm=$false; share=$true; global=0; player=-1; cooldown=10 },
    [ordered]@{ key='crystal-thistle'; name='Crystal Thistle'; description='A globally scarce specimen; the global allowance of two overrides its larger player allowance.'; symbol='OWCT'; rarity='Epic'; image="$imageRoot/skeleton-tree.png"; bearing=145; distance=165; quest='limits'; karma=30; xp=10; perm=$false; share=$true; global=2; player=5; cooldown=0 },
    [ordered]@{ key='obsidian-pod'; name='Obsidian Pod'; description='A globally unlimited specimen proving that global minus one overrides a zero player allowance.'; symbol='OWOP'; rarity='Legendary'; image="$imageRoot/rainbow-tree.png"; bearing=165; distance=185; quest='limits'; karma=50; xp=45; perm=$false; share=$true; global=-1; player=0; cooldown=15 },
    [ordered]@{ key='silver-lichen'; name='Silver Lichen'; description='An exclusive placement claim that allows its claiming avatar two collections.'; symbol='OWLI'; rarity='Mythic'; image="$imageRoot/lightning-tree.png"; bearing=185; distance=205; quest='limits'; karma=100; xp=90; perm=$false; share=$false; global=0; player=2; cooldown=5 },
    [ordered]@{ key='dormant-bulb'; name='Dormant Bulb'; description='A deliberately unavailable per-player zero-limit fixture; no portal should appear.'; symbol='OWDB'; rarity='Dormant'; image="$imageRoot/mycelium-tree.png"; bearing=215; distance=225; quest='eligibility'; karma=0; xp=0; perm=$false; share=$true; global=0; player=0; cooldown=0 },
    [ordered]@{ key='exhausted-cone'; name='Exhausted Cone'; description='A deliberately unavailable exclusive zero-limit fixture used to verify suppression and filtering.'; symbol='OWXC'; rarity='Exhausted'; image="$imageRoot/fruit-tree.png"; bearing=235; distance=245; quest='eligibility'; karma=0; xp=0; perm=$false; share=$false; global=0; player=0; cooldown=60 }
)

if ($Story) {
    $book=Import-PowerShellDataFile (Join-Path $PSScriptRoot 'OurWorldStory.psd1')
    $fixtures=@($fixtures | Where-Object quest -ne 'eligibility')
    foreach($f in $fixtures) {
        if(!$book.Finds[$f.key]) { throw "Missing story clue: $($f.key)" }
        $f.description=$book.Finds[$f.key]
        $f.share=$true; $f.global=0; $f.player=1
    }
}
function Get-Coordinate([double]$bearing, [double]$distance) {
    $r = [Math]::PI / 180; $lat = $Latitude * $r; $lon = $Longitude * $r
    $heading = $bearing * $r; $angle = $distance / 6371008.8
    $newLat = [Math]::Asin([Math]::Sin($lat) * [Math]::Cos($angle) + [Math]::Cos($lat) * [Math]::Sin($angle) * [Math]::Cos($heading))
    $newLon = $lon + [Math]::Atan2([Math]::Sin($heading) * [Math]::Sin($angle) * [Math]::Cos($lat), [Math]::Cos($angle) - [Math]::Sin($lat) * [Math]::Sin($newLat))
    return @{ lat=[Math]::Round($newLat / $r, 8); long=[Math]::Round((($newLon / $r + 540) % 360) - 180, 8) }
}

$plan = @($fixtures | ForEach-Object { $point=Get-Coordinate $_.bearing $_.distance; [pscustomobject]@{
    key=$_.key; name=$_.name; description=$_.description; quest=$_.quest; rarity=$_.rarity; image=$_.image; rewardKarma=$_.karma; rewardXP=$_.xp; lat=$point.lat; long=$point.long
    permSpawn=$_.perm; allowOtherPlayersToAlsoCollect=$_.share; globalSpawnQuantity=$_.global
    playerSpawnQuantity=$_.player; respawnDurationInSeconds=$_.cooldown
} })
if ($PlanOnly) { $plan | ConvertTo-Json -Depth 10; return }

$schema = Invoke-RestMethod -Uri "$($Web5BaseUrl.TrimEnd('/'))/swagger/v1/swagger.json"
$objectiveRewardContract = @($schema.components.schemas.PSObject.Properties | Where-Object {
    $propertiesProperty = $_.Value.PSObject.Properties['properties']
    $properties = if ($null -ne $propertiesProperty) { $propertiesProperty.Value } else { $null }
    $_.Name -match 'Objective' -and $null -ne $properties -and
    $null -ne $properties.PSObject.Properties['rewardKarma'] -and $null -ne $properties.PSObject.Properties['rewardXP']
})
if ($objectiveRewardContract.Count -eq 0) { throw 'Deploy the WEB5 objective XP/Karma reward contract before running this seed. No data has been changed.' }

if ($null -eq $Credential) { $Credential = Import-Clixml -LiteralPath $CredentialPath }
function Unwrap($response, [string]$operation) {
    if ($null -eq $response.PSObject.Properties['isError']) { $response = $response.result }
    if ($null -eq $response -or $null -eq $response.PSObject.Properties['isError'] -or $response.isError) {
        throw "$operation failed: $($response.message)"
    }
    return $response.result
}
$loginJson = @{ username=$Credential.UserName; password=$Credential.GetNetworkCredential().Password } | ConvertTo-Json
try { $avatar = Unwrap (Invoke-RestMethod -Uri "$($Web4BaseUrl.TrimEnd('/'))/api/avatar/authenticate" -Method Post -ContentType 'application/json' -Body $loginJson -TimeoutSec 60) 'Authenticate' }
finally { $loginJson = $null }
$headers = @{ Authorization="Bearer $($avatar.jwtToken)" }
function Invoke-OasisApi([string]$base, [string]$path, [string]$method='Get', $body=$null) {
    $args=@{ Uri="$($base.TrimEnd('/'))/api/$path"; Method=$method; Headers=$headers; TimeoutSec=240 }
    if ($null -ne $body) { $args.ContentType='application/json'; $args.Body=$body | ConvertTo-Json -Depth 80 }
    return Unwrap (Invoke-RestMethod @args) "$method $path"
}

$manifest = [ordered]@{ version=1; avatarId=[string]$avatar.id; fixtures=@(); quests=@() }
if (Test-Path -LiteralPath $ManifestPath) {
    $loaded = Get-Content -LiteralPath $ManifestPath -Raw | ConvertFrom-Json
    if ([string]$loaded.avatarId -ne [string]$avatar.id) { throw 'The existing fixture manifest belongs to another avatar.' }
    $manifest.fixtures = @($loaded.fixtures)
    $manifest.quests = @($loaded.quests | Group-Object key | ForEach-Object { $_.Group | Select-Object -First 1 })
}
function Save-Manifest { $folder=Split-Path -Parent $ManifestPath; New-Item -ItemType Directory -Path $folder -Force | Out-Null; $manifest | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath $ManifestPath -Encoding UTF8 }
Save-Manifest

try {
    $ownedNfts = @(Invoke-OasisApi $Web4BaseUrl "nft/load-all-nfts-for-avatar/$($avatar.id)")
    foreach ($fixture in $fixtures) {
        $saved = @($manifest.fixtures | Where-Object key -eq $fixture.key) | Select-Object -First 1
        $point = Get-Coordinate $fixture.bearing $fixture.distance
        if ($null -eq $saved) {
            $matchingNfts = @($ownedNfts | Where-Object { [string]$_.title -eq $fixture.name -and [string]$_.mintedByAvatarId -eq [string]$avatar.id })
            if ($matchingNfts.Count -gt 1) { throw "Multiple owned source NFTs named '$($fixture.name)' exist; resolve the duplicate before seeding." }
            if ($matchingNfts.Count -eq 1) {
                $nft = $matchingNfts[0]
                Write-Host "Reusing source NFT $($nft.id) for $($fixture.name)."
            } else {
                Write-Host "Minting $($fixture.name)..."
                $nft = Invoke-OasisApi $Web4BaseUrl 'nft/mint-nft' 'Post' @{
                title=$fixture.name; description=$fixture.description; symbol=$fixture.symbol; imageUrl=$fixture.image
                numberToMint=1; price=0; discount=0; offChainProvider='MongoDBOASIS'; onChainProvider='SolanaOASIS'
                nftOffChainMetaType='OASIS'; nftStandardType='SPL'; sendToAvatarAfterMintingId=$avatar.id
                storeNFTMetaDataOnChain=$false; waitTillNFTMinted=$true; waitForNFTToMintInSeconds=180; attemptToMintEveryXSeconds=1
                waitTillNFTVerified=$true; waitForNFTToVerifyInSeconds=180; attemptToVerifyEveryXSeconds=1
                waitTillNFTSent=$true; waitForNFTToSendInSeconds=180; attemptToSendEveryXSeconds=1
                metaData=@{ 'OurWorld.TestSuite'='quest-mode-spawn-matrix'; 'OurWorld.FixtureKey'=$fixture.key; 'OurWorld.Rarity'=$fixture.rarity; 'OurWorld.Category'='Nature' }
                }
                $ownedNfts += $nft
            }
            $saved=[pscustomobject]@{ key=$fixture.key; sourceNFTId=[string]$nft.id; geoNFTId=$null; name=$fixture.name; rarity=$fixture.rarity; quest=$fixture.quest }
            $manifest.fixtures += $saved; Save-Manifest
        }
        $source = Invoke-OasisApi $Web4BaseUrl "nft/load-nft-by-id/$($saved.sourceNFTId)/MongoDBOASIS/false"
        $source = Invoke-OasisApi $Web4BaseUrl 'nft/update-web4-nft' 'Post' @{
            id=$saved.sourceNFTId; title=$fixture.name; description=$fixture.description; imageUrl=$fixture.image
            currentOwnerAvatarId=$avatar.id; mintedByAvatarId=$avatar.id
            metaData=@{ 'OurWorld.TestSuite'='quest-mode-spawn-matrix'; 'OurWorld.FixtureKey'=$fixture.key; 'OurWorld.Rarity'=$fixture.rarity; 'OurWorld.Category'='Nature' }
        }
        if ([string]$source.title -ne $fixture.name -or [string]$source.imageUrl -ne $fixture.image) {
            throw "Source NFT metadata reconciliation failed for $($fixture.name)."
        }
        if ([string]::IsNullOrWhiteSpace([string]$saved.geoNFTId)) {
            if ([Guid]$source.currentOwnerAvatarId -eq [Guid]::Empty -and [string]$source.mintedByAvatarId -eq [string]$avatar.id) {
                $source = Invoke-OasisApi $Web4BaseUrl 'nft/update-web4-nft' 'Post' @{
                    id=$saved.sourceNFTId; currentOwnerAvatarId=$avatar.id; mintedByAvatarId=$avatar.id
                }
            }
            if ([string]$source.currentOwnerAvatarId -ne [string]$avatar.id) {
                throw "Source NFT $($saved.sourceNFTId) is not owned by the authenticated fixture avatar."
            }
            $geo = Invoke-OasisApi $Web4BaseUrl 'nft/place-geo-nft' 'Post' @{
                originalOASISNFTId=[string]$saved.sourceNFTId; originalOASISNFTOffChainProvider='MongoDBOASIS'; geoNFTMetaDataProvider='MongoDBOASIS'
                lat=$point.lat; long=$point.long; permSpawn=$fixture.perm; allowOtherPlayersToAlsoCollect=$fixture.share
                globalSpawnQuantity=$fixture.global; playerSpawnQuantity=$fixture.player; respawnDurationInSeconds=$fixture.cooldown
            }
            $saved.geoNFTId=[string]$geo.id; Save-Manifest
        } else {
            $geo = Invoke-OasisApi $Web4BaseUrl "nft/geo-nft/$($saved.geoNFTId)" 'Put' @{
                title=$fixture.name; description=$fixture.description; imageUrl=$fixture.image
                metaData=@{ 'OurWorld.TestSuite'='quest-mode-spawn-matrix'; 'OurWorld.FixtureKey'=$fixture.key; 'OurWorld.Rarity'=$fixture.rarity; 'OurWorld.Category'='Nature' }
                permSpawn=$fixture.perm; allowOtherPlayersToAlsoCollect=$fixture.share; globalSpawnQuantity=$fixture.global
                playerSpawnQuantity=$fixture.player; respawnDurationInSeconds=$fixture.cooldown
            }
        }
        if ([string]$geo.title -ne $fixture.name -or [string]$geo.imageUrl -ne $fixture.image) {
            throw "GeoNFT presentation metadata reconciliation failed for $($fixture.name)."
        }
        foreach ($property in 'permSpawn','allowOtherPlayersToAlsoCollect','globalSpawnQuantity','playerSpawnQuantity','respawnDurationInSeconds') {
            $expected = switch ($property) { 'permSpawn' {$fixture.perm}; 'allowOtherPlayersToAlsoCollect' {$fixture.share}; 'globalSpawnQuantity' {$fixture.global}; 'playerSpawnQuantity' {$fixture.player}; default {$fixture.cooldown} }
            if ($geo.$property -ne $expected) { throw "$($fixture.key) did not persist $property." }
        }
    }

    # Reconcile previously collected fixture rows after display metadata changes.
    # Collection identity and quantity stay intact; only the canonical presentation
    # fields are refreshed from the fixture definition.
    $inventory = @(Invoke-OasisApi $Web4BaseUrl 'avatar/inventory')
    foreach ($fixture in $fixtures) {
        $saved = @($manifest.fixtures | Where-Object key -eq $fixture.key) | Select-Object -First 1
        foreach ($item in @($inventory | Where-Object { [string]$_.geoNFTId -eq [string]$saved.geoNFTId })) {
            $item | Add-Member -NotePropertyName name -NotePropertyValue $fixture.name -Force
            $item | Add-Member -NotePropertyName description -NotePropertyValue $fixture.description -Force
            $item | Add-Member -NotePropertyName itemType -NotePropertyValue 'Nature' -Force
            $item | Add-Member -NotePropertyName rarity -NotePropertyValue $fixture.rarity -Force
            $item | Add-Member -NotePropertyName image2DURI -NotePropertyValue $fixture.image -Force
            $null = Invoke-OasisApi $Web4BaseUrl "avatar/inventory/$($item.id)" 'Put' $item
        }
    }

    $questDefinitions = @(
        @{ key='any-order'; name='Chromatic Canopy: Any Path'; karma=75; xp=100; description='ANY-ORDER BASIC COLLECTION TEST: All three incomplete portals are visible and each objective completes independently. Aurora Fern, Cobalt Mushroom, and Ember Orchid are non-permanent, shareable placements with no global cap, a limit of 1 collection per player, and no cooldown. Each collection must complete only its matching objective and fire the objective-complete animation; the third completed objective also fires the quest-complete animation.'; order=0; fixtures=@($fixtures | Where-Object quest -eq 'any') },
        @{ key='in-order'; name='Celestial Garden: Follow the Sequence'; karma=125; xp=175; description='IN-ORDER VISIBILITY AND LIMIT TEST: Only the current incomplete portal is visible. Objective 1 collects Moonlit Reed, a permanent/shareable spawn with a 30-second cooldown and limit 1 per player. Objective 2 collects Prism Bloom, a non-permanent exclusive placement allowing 2 collections to its claiming player. Objective 3 collects Verdant Starfruit, a shareable spawn whose finite global quantity of 5 takes precedence over its per-player quantity of 1. Each objective fires objective-complete; the final objective also fires quest-complete.'; order=1; fixtures=@($fixtures | Where-Object quest -eq 'ordered') },
        @{ key='respawn-any-order'; name='Renewal Cycle: Living Echoes'; karma=50; xp=225; description='ANY-ORDER RESPAWN TEST: All three incomplete portals are visible and progress independently. Objective 1 collects Solar Lotus, a permanent/shareable unlimited spawn with immediate respawn. Objective 2 collects Tideglass Moss, a permanent/shareable unlimited spawn with a 20-second cooldown. Objective 3 collects Echo Seed, a non-permanent/shareable spawn with unlimited per-player quantity (-1) and a 10-second personal cooldown. Each objective fires objective-complete; the third completed objective also fires quest-complete.'; order=0; fixtures=@($fixtures | Where-Object quest -eq 'respawn') },
        @{ key='limits-in-order'; name='Custodians of Scarcity'; karma=250; xp=150; description='IN-ORDER PRECEDENCE AND EXCLUSIVITY TEST: Only the current incomplete portal is visible. Objective 1 collects Crystal Thistle and proves finite global quantity 2 overrides per-player quantity 5. Objective 2 collects Obsidian Pod and proves unlimited global quantity (-1) overrides zero per-player quantity, with a 15-second cooldown. Objective 3 collects Silver Lichen, an exclusive/non-shareable placement allowing its claiming player 2 collections with a 5-second cooldown. Each objective fires objective-complete; the final objective also fires quest-complete.'; order=1; fixtures=@($fixtures | Where-Object quest -eq 'limits') }
    )
    if ($Story) { foreach ($d in $questDefinitions) { $d.description=$book.Hunts[$d.key] } }
    $allQuests = @(Invoke-OasisApi $Web5BaseUrl 'quests/all-for-avatar/game')
    foreach ($definition in $questDefinitions) {
        $existing = @($allQuests | Where-Object {
            $null -ne $_ -and (($_.PSObject.Properties['title'] -and [string]$_.title -eq $definition.name) -or
                ($_.PSObject.Properties['name'] -and [string]$_.name -eq $definition.name))
        })
        if ($existing.Count -gt 1) { throw "Duplicate visible fixture quest: $($definition.name)" }
        $manifestQuest = @($manifest.quests | Where-Object key -eq $definition.key) | Select-Object -First 1
        if ($existing.Count -eq 0 -and $null -ne $manifestQuest) {
            $candidate = Invoke-OasisApi $Web5BaseUrl "quests/$($manifestQuest.id)"
            if ([string]$candidate.name -eq $definition.name) { $existing = @($candidate) }
        }
        if ($existing.Count -eq 1) {
            $persisted = Invoke-OasisApi $Web5BaseUrl "quests/$($existing[0].id)"
            if ([Guid]$persisted.createdByAvatarId -notin @([Guid]::Empty,[Guid]$avatar.id)) { throw "Quest owner mismatch." }
            $requiresUpdate = $false
            if ([Guid]$persisted.createdByAvatarId -eq [Guid]::Empty) {
                $persisted.createdByAvatarId = $avatar.id
                $requiresUpdate = $true
            }
            if ([string]$persisted.description -ne [string]$definition.description) {
                $persisted.description = $definition.description
                $requiresUpdate = $true
            }
            $persisted | Add-Member -NotePropertyName rewardKarma -NotePropertyValue $definition.karma -Force
            $persisted | Add-Member -NotePropertyName rewardXP -NotePropertyValue $definition.xp -Force
            foreach ($fixture in $definition.fixtures) {
                $saved=@($manifest.fixtures | Where-Object key -eq $fixture.key) | Select-Object -First 1
                $token="geonft:$($saved.geoNFTId)"
                $objective=@($persisted.objectives | Where-Object { @($_.needToCollectItems.'Our World') -contains $token }) | Select-Object -First 1
                if ($null -eq $objective) { throw "Could not map reward data to objective $token." }
                if ($Story) { $objective.description=$fixture.description }
                $objective | Add-Member -NotePropertyName rewardKarma -NotePropertyValue $fixture.karma -Force
                $objective | Add-Member -NotePropertyName rewardXP -NotePropertyValue $fixture.xp -Force
            }
            $requiresUpdate = $true
            if ($requiresUpdate) { $persisted = Invoke-OasisApi $Web5BaseUrl "quests/$($persisted.id)" 'Put' $persisted }
            if ([string]$persisted.createdByAvatarId -ne [string]$avatar.id) { throw "Quest $($persisted.id) has the wrong creator." }
            Write-Host "Reusing quest $($definition.name) ($($persisted.id))"
            continue
        }
        $objectives=@(); $index=0
        foreach ($fixture in $definition.fixtures) {
            $saved=@($manifest.fixtures | Where-Object key -eq $fixture.key) | Select-Object -First 1
            $completeEvents=@(@{ eventType='PlayAnimation'; targetGame='Our World'; animationKey='objective-complete'; narrationText="Objective Complete: $($fixture.name)" })
            if ($index -eq $definition.fixtures.Count - 1) { $completeEvents += @{ eventType='PlayAnimation'; targetGame='Our World'; animationKey='quest-complete'; narrationText="Quest Complete: $($definition.name)" } }
            $objectives += @{ id=[Guid]::NewGuid().ToString(); order=$index; title="Collect $($fixture.name)"; description=$fixture.description; gameSource='Our World'; rewardKarma=$fixture.karma; rewardXP=$fixture.xp; needToCollectItems=@{ 'Our World'=@("geonft:$($saved.geoNFTId)") }; crossGameEventsOnComplete=$completeEvents }
            $index++
        }
        $created=Invoke-OasisApi $Web5BaseUrl 'quests' 'Post' @{ name=$definition.name; description=$definition.description; gameSource='Our World'; status=if($Story -and $definition.key -in 'in-order','limits-in-order'){0}else{1}; createdByAvatarId=$avatar.id; objectiveCompletionOrder=$definition.order; rewardKarma=$definition.karma; rewardXP=$definition.xp; objectives=$objectives; metaData=@{ 'OurWorld.TestSuite'='quest-mode-spawn-matrix'; 'OurWorld.TestSuiteKey'=$definition.key } }
        $created=Invoke-OasisApi $Web5BaseUrl "quests/$($created.id)"
        if ([string]$created.createdByAvatarId -ne [string]$avatar.id) { throw "Created quest $($created.id) did not persist its creator." }
        $manifest.quests += [pscustomobject]@{ key=$definition.key; id=[string]$created.id; name=$definition.name; objectiveCompletionOrder=$definition.order }; Save-Manifest
        Write-Host "Created $($definition.name) ($($created.id))"
    }
    $visibleQuests = @(Invoke-OasisApi $Web5BaseUrl 'quests/all-for-avatar/game')
    foreach ($definition in $questDefinitions) {
        $matches = @($visibleQuests | Where-Object { [string]$_.name -eq $definition.name })
        if ($matches.Count -ne 1) { throw "Expected one visible '$($definition.name)' quest; found $($matches.Count)." }
        $expectedOrder = if ($definition.order -eq 0) { 'AnyOrder' } else { 'InOrder' }
        if ([string]$matches[0].objectiveCompletionOrder -ne $expectedOrder) { throw "$($definition.name) did not persist $expectedOrder." }
        $verifiedQuest = Invoke-OasisApi $Web5BaseUrl "quests/$($matches[0].id)"
        if ([string]$verifiedQuest.description -ne [string]$definition.description) { throw "$($definition.name) did not persist its exact rule description." }
    }
    $fixtureCount = @($manifest.fixtures | Where-Object { $_.key -in @($fixtures.key) }).Count
    if ($fixtureCount -ne $fixtures.Count) { throw "Expected $($fixtures.Count) fixture records; found $fixtureCount." }
    Write-Host "Seeded and verified $($fixtures.Count) GeoNFT fixtures and $($questDefinitions.Count) quests across both ordering modes. Manifest: $ManifestPath" -ForegroundColor Green
} finally {
    $headers.Clear(); $avatar=$null; $Credential=$null
}
