[CmdletBinding()]
param([Parameter(Mandatory)][string[]]$RunRoots,[Parameter(Mandatory)][string]$Output,[switch]$IncludeQuickSL)
$ErrorActionPreference='Stop'
$hiderVersion=(Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../mod_manifest.json')|ConvertFrom-Json).version
$selected=@{};$attempts=@()
foreach($root in ($RunRoots|Sort-Object)){
 foreach($row in @(Get-Content -LiteralPath (Join-Path $root 'results.json') -Raw|ConvertFrom-Json)){
  $selected[$row.case]=$row
  $attempts+=@{case=$row.case;runnerResult=$row.result;directory=$row.directory}
 }
}
$audit=@();$total=0;$suiteIssues=@()
$requiredCases=@('baseline','same-content','unhidden-client','list-only-client','force-client','force-host','force-all-client','force-all-host','visible-version-mismatch','game-version-mismatch','wide-client',
 'normal-prefixed','force-prefixed','force-metadata','unknown-owner','unknown-owner-all')
if($IncludeQuickSL){
 foreach($pairing in 'on-on','off-off','on-off','off-on'){
  foreach($setting in 'client-all','host-force','client-single'){$requiredCases+="jml-$pairing-$setting"}
 }
}
foreach($required in $requiredCases){if(!$selected.ContainsKey($required)){$suiteIssues+="Missing required case: $required"}}
$controls=@{}
foreach($controlCase in 'baseline','same-content','unhidden-client'){
 if($selected.ContainsKey($controlCase)){$controls[$controlCase]=Get-Content -LiteralPath (Join-Path $selected[$controlCase].directory 'host.json') -Raw|ConvertFrom-Json}
}
function Check([bool]$condition,[string]$message){
 $script:total++;$script:caseChecks++
 if(!$condition){$script:issues.Add($message)}
}
function Json($value){ConvertTo-Json -InputObject $value -Compress -Depth 12}
function SetKey($value){(@($value)|Sort-Object)-join '|'}
function IdentityKey($v){Json ([ordered]@{version=$v.gameVersion;branch=$v.branch;hash=$v.hash;gameplay=(SetKey $v.gameplayAffectingMods);other=(SetKey $v.otherMods)})}
$hiderHashes=[Collections.Generic.HashSet[string]]::new()
foreach($name in ($selected.Keys|Sort-Object)){
 $row=$selected[$name];$dir=$row.directory
 $scenario=Get-Content -LiteralPath (Join-Path $dir 'scenario.json') -Raw|ConvertFrom-Json
 # Always audit the final files after the processes exit, not the runner's first PASS snapshots.
 $pair=@{};foreach($role in 'host','client'){$pair[$role]=Get-Content -LiteralPath (Join-Path $dir ($role+'.json')) -Raw|ConvertFrom-Json}
 $issues=[Collections.Generic.List[string]]::new();$caseChecks=0;$hashes=@{}
 Check ($scenario.name -eq $name -and (Split-Path $dir -Leaf) -eq $name) 'case label matches the scenario and evidence directory'
 foreach($role in 'host','client'){
  $j=$pair[$role];$spec=$scenario.$role;$peer=$pair[$(if($role -eq 'host'){'client'}else{'host'})]
  Check ($j.role -eq $role -and $j.expected -eq $scenario.expected -and $j.stage -eq $scenario.stage) "$role arguments match scenario"
  Check ($scenario.port -gt 0 -and $j.lanPort -eq $scenario.port) "$role configured LAN port"
  $inject=$role -eq 'client' -and $name -in 'unknown-owner','unknown-owner-all'
  Check ($spec.unowned -eq $inject) "$role correct owner-fault switch"
  if($inject){
   Check ($j.ownerFaults -gt 0 -and $j.restoredOwners -eq $j.ownerFaults -and $j.expectedOwnerErrors -eq $j.ownerFaults) "$role each injected ownership fault produced the exact native diagnostic and was restored"
   $outputLog=Get-Content -LiteralPath (Join-Path $dir ($role+'.stdout.log')) -Raw
   Check ($outputLog -match '\[ModListHider\] Displaying connection notice: [^\r\n]*MLHExtraB / ExtraContentModel') "$role failure notice identifies the content"
   Check ($spec.force -and $spec.all -eq ($name -eq 'unknown-owner-all')) "$role force mode and correct hide-all state"
  }else{Check ($j.ownerFaults -eq 0 -and $j.expectedOwnerErrors -eq 0 -and $j.restoredOwners -eq 0) "$role no ownership faults outside negative controls"}
  Check ($null -ne $j.testMode -and !$j.testMode) "$role TestMode is off"
  $expectedData=[IO.Path]::GetFullPath((Join-Path $dir ($role+'/Roaming/SlayTheSpire2')))
  Check ([IO.Path]::GetFullPath($j.userData) -eq $expectedData) "$role independent user data directory"
  Check ($j.pid -gt 0 -and $j.pid -ne $peer.pid) "$role distinct real process"
  $expectedMods=@('MlhMultiplayerProbe-1.0.0')
  $quickCase=$name.StartsWith('jml-')
  if($quickCase){
   $parts=$name.Split('-')
   $enabled=$parts[$(if($role -eq 'host'){1}else{2})] -eq 'on'
   $wantHider=$parts[3] -eq $role
   $match=$parts[1] -eq $parts[2]
   Check ($spec.quick -eq $enabled -and $spec.hider -eq $wantHider) "$role actual scenario matches case name"
   Check ($scenario.expected -eq $(if($match){'Success'}else{'ModMismatch'}) -and $scenario.stage -eq $(if($match){'run'}else{'lobby'})) 'JML handshake and stage expectations'
   $expectedMods+=@('JmcModLib-1.10.2','QuickSL-1.9.2')
   Check ($j.loadedAssemblies -contains 'JmcModLib' -and $j.loadedAssemblies -contains 'QuickSL') "$role JML and QuickSL loaded"
   $quickConfig=Get-Content -Raw -LiteralPath (Join-Path $expectedData 'mods/config/QuickSL.json')|ConvertFrom-Json
   Check ($quickConfig.Groups.multiplayer.'multiplayer.enabled' -eq $enabled) "$role persisted multiplayer switch"
   if($wantHider){
    $settings=Get-Content -Raw -LiteralPath (Join-Path $expectedData 'ModListHider/hidden_mods.json')|ConvertFrom-Json
    Check ($settings.vanilla_mode -eq ($parts[4] -ne 'single') -and $settings.force_hide_enabled -eq ($parts[4] -eq 'force') -and ($parts[4] -ne 'single' -or $settings.hidden_mods -contains 'QuickSL')) "$role actual Hider mode"
   }
  }
  foreach($id in $spec.mods){
   $version=switch($id){'MLHSharedA'{$spec.sharedVersion};'MLHExtraB'{$spec.extraVersion};default{'1.0.0'}}
   $expectedMods+=($id+'-'+$version)
  }
  if($spec.hider){
   $expectedMods+="ModListHider-$hiderVersion"
   $null=$hiderHashes.Add((Get-FileHash -LiteralPath (Join-Path $dir ($role+'/game/mods/ModListHider/ModListHider.dll'))).Hash)
  }
  $actualMods=@($j.loadedMods|ForEach-Object{$_.id+'-'+$_.version})
  Check ((SetKey $expectedMods) -eq (SetKey $actualMods)) "$role exact loaded mod IDs and versions"
  Check (($j.loadedAssemblies -contains 'ModListHider') -eq [bool]$spec.hider) "$role production assembly presence matches installation"
  Check ($j.loadedAssemblies -contains 'MlhMultiplayerProbe') "$role observer assembly loaded"
  Check ($null -ne $j.initialNativeCacheHash -and $j.nativeCacheHash -eq $j.initialNativeCacheHash) "$role native cache hash unchanged"
  foreach($field in 'category','entry','epoch','property'){
   Check ($j.initialBitwidths.$field -gt 0 -and $j.bitwidths.$field -eq $j.initialBitwidths.$field) "$role native $field bit width unchanged"
  }
  $content=SetKey $spec.mods
  $controlName=if(!$quickCase){switch($content){''{'baseline'};'MLHExtraB|MLHSharedA'{'same-content'};'MLHSharedA'{'unhidden-client'};default{$null}}}else{$null}
  if($controlName){Check ($controls.ContainsKey($controlName)) "$role required no-Hider control is present"}
  if($controlName -and $controls.ContainsKey($controlName)){
   $control=$controls[$controlName]
   Check ($j.nativeCacheHash -eq $control.nativeCacheHash -and (Json $j.bitwidths) -eq (Json $control.bitwidths)) "$role native hash and widths match the no-Hider $controlName control"
  }
  $gameplay=@();$other=@()
  foreach($mod in $j.loadedMods){
   $id=$mod.id
   $entry=$id+'-'+$mod.version
   if($quickCase -and $enabled -and $id -eq 'QuickSL'){
    $gameplay+=@($entry,'JML-ONF1:QuickSL:quick-sl.multiplayer:3')
    continue
   }
   if($spec.hider -and ($spec.all -or $spec.hidden -contains $id)){continue}
   if($id -in $spec.mods){$gameplay+=,$entry}else{$other+=,$entry}
  }
  Check ((SetKey $j.localVersion.gameplayAffectingMods) -eq (SetKey $gameplay)) "$role advertised gameplay list matches policy"
  Check ((SetKey $j.localVersion.otherMods) -eq (SetKey $other)) "$role advertised other list matches policy"
  $wire=@($j.handshakes|Where-Object{$null -ne $_.remoteVersion})
  Check ($wire.Count -gt 0) "$role observed actual remote handshake identity"
  foreach($message in $wire){Check ((IdentityKey $message.remoteVersion) -eq (IdentityKey $peer.localVersion)) "$role received the peer's exact advertised identity"}
  if($inject){
   Check ($j.localVersion.hash -eq $j.nativeCacheHash -and $j.nativeCacheHash -ne $peer.nativeCacheHash) "$role unowned model keeps the original rejecting hash"
  }elseif($quickCase){
   Check ($j.localVersion.hash -eq $peer.localVersion.hash -and $j.localVersion.hash -eq $j.nativeCacheHash) "$role JML mismatch isolated from content hash"
  }elseif($spec.hider -and $spec.force){
   Check ($j.nativeCacheHash -ne $peer.nativeCacheHash) "$role contains real additional content"
   Check ($j.localVersion.hash -eq $peer.localVersion.hash -and $j.localVersion.hash -ne $j.nativeCacheHash) "$role projects identity hash without replacing native cache"
  }else{Check ($j.localVersion.hash -eq $j.nativeCacheHash) "$role non-force identity keeps native hash"}
  Check ($row.result -eq 'PASS' -and $j.result -eq 'PASS' -and $j.localComplete) "$role final completed PASS"
  foreach($error in $j.runtimeErrors){Check ($j.expectedRejectionLogs -contains $error) "$role no unexplained native runtime error: $error"}
  if($scenario.expected -eq 'Success'){
   Check ($j.handshakeStatuses -contains 'Success') "$role wire handshake succeeded"
   Check (@($j.handshakeStatuses|Where-Object{$_ -in 'ModMismatch','VersionMismatch','InvalidHandshake'}).Count -eq 0) "$role no handshake rejection"
   Check (@($j.netErrors).Count -eq 0) "$role no network errors before teardown"
  }else{
   Check (($j.handshakeStatuses -contains $scenario.expected) -or (@($j.netErrors.reason) -contains $scenario.expected)) "$role native rejection matches expected"
   Check ($j.handshakeStatuses -notcontains 'Success') "$role rejection never accepted handshake"
   Check ($null -eq $j.runSnapshot) "$role rejection did not enter a run"
  }
  $hashes[$role]=@{native=$j.nativeCacheHash;advertised=$j.localVersion.hash;categoryBits=$j.bitwidths.category;probeSha256=(Get-FileHash -LiteralPath (Join-Path $dir ($role+'/game/mods/MlhMultiplayerProbe/MlhMultiplayerProbe.dll'))).Hash}
 }
 if($scenario.expected -eq 'Success'){
  Check ($pair.host.localVersion.hash -eq $pair.client.localVersion.hash) 'both peers advertise matching hashes'
  Check ((SetKey $pair.host.localVersion.gameplayAffectingMods) -eq (SetKey $pair.client.localVersion.gameplayAffectingMods)) 'both peers advertise matching gameplay lists'
  if($scenario.stage -eq 'run'){
   foreach($role in 'host','client'){
    $snapshot=$pair[$role].runSnapshot
    Check ($snapshot.seed -eq 'MLH20261114' -and $snapshot.nRunVisible -and $snapshot.room -eq 'MegaCrit.Sts2.Core.Rooms.MapRoom') "$role real seeded run and visible room"
    Check ((SetKey @($snapshot.players|ForEach-Object{[string]$_.id+'-'+$_.character})) -eq (SetKey @('1-IRONCLAD','1000-SILENT'))) "$role exact two native characters"
   }
   Check ((Json $pair.host.runSnapshot) -eq (Json $pair.client.runSnapshot)) 'both peers agree on seed, players, HP, room and room stack depth'
  }
 }
 if($name -in 'normal-prefixed','force-prefixed','force-metadata'){
  $raw=if($name -eq 'force-metadata'){'1.0.0-beta+7'}else{'v1.0.0'}
  Check ($scenario.client.extraVersion -ceq $raw -and $scenario.client.force -eq ($name -ne 'normal-prefixed')) 'version fixture and requested mode match case'
  Check (($pair.client.loadedMods | Where-Object id -eq 'MLHExtraB').version -ceq $raw) 'actual raw version loaded'
  Check ($scenario.expected -eq $(if($name -eq 'normal-prefixed'){'VersionMismatch'}else{'Success'})) 'special version has the correct handshake expectation'
 }
 if($name -in 'normal-prefixed','force-prefixed','force-metadata','unknown-owner','unknown-owner-all'){
  $visible=if($name -eq 'unknown-owner-all'){''}else{'MLHSharedA-1.0.0'}
  Check ((SetKey $pair.client.localVersion.gameplayAffectingMods) -ceq $visible -and (SetKey $pair.host.localVersion.gameplayAffectingMods) -ceq $visible) 'B absent on both ends, shared mod retained unless all hidden'
  if($name -in 'normal-prefixed','unknown-owner','unknown-owner-all'){
   Check ($pair.client.localVersion.gameVersion -eq $pair.host.localVersion.gameVersion -and $pair.client.localVersion.hash -ne $pair.host.localVersion.hash -and $pair.client.handshakeStatuses -contains 'VersionMismatch' -and $pair.host.handshakeStatuses -contains 'VersionMismatch') 'both reject due to native content hash, not the game version or the lists'
  }
 }
 switch($name){
  'unhidden-client'{Check ($pair.host.localVersion.gameVersion -eq $pair.client.localVersion.gameVersion -and (SetKey $pair.host.localVersion.gameplayAffectingMods) -ne (SetKey $pair.client.localVersion.gameplayAffectingMods)) 'unhidden extra content causes the mod-list mismatch'}
  'list-only-client'{Check ($pair.host.localVersion.hash -ne $pair.client.localVersion.hash -and (SetKey $pair.host.localVersion.gameplayAffectingMods) -eq (SetKey $pair.client.localVersion.gameplayAffectingMods)) 'list-only hides the list but retains the rejecting hash mismatch'}
  'visible-version-mismatch'{Check ($pair.host.localVersion.hash -eq $pair.client.localVersion.hash -and (SetKey $pair.host.localVersion.gameplayAffectingMods) -ne (SetKey $pair.client.localVersion.gameplayAffectingMods)) 'visible mod version mismatch still rejects despite matching projected hash'}
  'game-version-mismatch'{Check ($pair.host.localVersion.gameVersion -ne $pair.client.localVersion.gameVersion -and $pair.host.localVersion.hash -eq $pair.client.localVersion.hash -and (SetKey $pair.host.localVersion.gameplayAffectingMods) -eq (SetKey $pair.client.localVersion.gameplayAffectingMods)) 'game version mismatch still rejects despite matching content identity'}
 }
 if($scenario.diagnostic){
  Check ($pair.host.bitwidths.category -eq 5 -and $pair.client.bitwidths.category -eq 6) 'diagnostic actually crosses the category bit width boundary'
  foreach($field in 'entry','epoch','property'){Check ($pair.host.bitwidths.$field -eq $pair.client.bitwidths.$field) "diagnostic retains matching $field bit widths"}
 }
 $audit+=@{case=$name;checks=$caseChecks;passed=($issues.Count -eq 0);issues=@($issues);diagnostic=$scenario.diagnostic;runnerResult=$row.result;hashes=$hashes;directory=$dir}
}
if($hiderHashes.Count -ne 1){$suiteIssues+='Expected exactly one tested production DLL fingerprint.'}
$report=@{hiderSha256=@($hiderHashes);createdUtc=[DateTime]::UtcNow.ToString('o');checks=$total;passed=($suiteIssues.Count -eq 0 -and @($audit|Where-Object{!$_.passed}).Count -eq 0);suiteIssues=$suiteIssues;cases=$audit;attempts=$attempts}
[IO.Directory]::CreateDirectory((Split-Path ([IO.Path]::GetFullPath($Output)) -Parent))|Out-Null
$report|ConvertTo-Json -Depth 20|Set-Content -LiteralPath $Output -Encoding utf8
$audit|ForEach-Object{Write-Output ("{0}: audit={1}; checks={2}; runner={3}" -f $_.case,$_.passed,$_.checks,$_.runnerResult);foreach($issue in $_.issues){Write-Output ('  '+$issue)}}
$suiteIssues|ForEach-Object{Write-Output $_}
Write-Output ("AUDIT {0} checks; passed={1}; {2}" -f $total,$report.passed,$Output)
if(!$report.passed){throw 'Multiplayer evidence audit failed'}
