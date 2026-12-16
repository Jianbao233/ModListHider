[CmdletBinding()]
param(
 [string]$GameDir='F:/Steam/steamapps/common/Slay the Spire 2',
 [string]$WorkRoot=(Join-Path $PSScriptRoot 'work'),
 [string[]]$Cases=@('baseline','same-content','unhidden-client','list-only-client','force-client','force-host','force-all-client','force-all-host','visible-version-mismatch','game-version-mismatch','wide-client',
   'normal-prefixed','force-prefixed','force-metadata','unknown-owner','unknown-owner-all'),
 [ValidateRange(1024,65535)][int]$Port=33771,
 [string]$CacheDir,
 [string]$WorkshopRoot='F:/Steam/steamapps/workshop/content/2868840',
 [switch]$SkipBuild,
 [ValidateRange(30,300)][int]$TimeoutSeconds=140
)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$WorkRoot=[IO.Path]::GetFullPath($WorkRoot); $GameDir=[IO.Path]::GetFullPath($GameDir)
if($WorkRoot.StartsWith($GameDir,[StringComparison]::OrdinalIgnoreCase)){throw 'WorkRoot must be outside the installed game.'}
if(Get-Process -Name SlayTheSpire2 -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($WorkRoot+'\',[StringComparison]::OrdinalIgnoreCase) }){throw 'A game already uses this WorkRoot.'}
if(Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue){throw "LAN port $Port is occupied."}
$data=Join-Path $GameDir 'data_sts2_windows_x86_64'; $package=Join-Path $repo 'torelease'
$driver=Join-Path $PSScriptRoot 'Driver/.godot/mono/temp/bin/Release/MlhMultiplayerProbe.dll'
if(!$SkipBuild){
 & dotnet build (Join-Path $PSScriptRoot 'Driver/MlhMultiplayerProbe.csproj') -c Release --nologo -v minimal "/p:GameData=$data"
 if($LASTEXITCODE -ne 0){throw 'Observer build failed'}
 & (Join-Path $PSScriptRoot 'Fixtures/build.ps1') -GameSdkDir $data
}
foreach($required in @($driver,(Join-Path $package 'ModListHider.dll'))){if(!(Test-Path -LiteralPath $required)){throw "Missing $required"}}
function PutJson($path,$value){
 [IO.Directory]::CreateDirectory((Split-Path $path -Parent))|Out-Null
 [IO.File]::WriteAllText($path,($value|ConvertTo-Json -Depth 40),[Text.UTF8Encoding]::new($false))
}
function ReadResult($path){
 # The observer atomically replaces its snapshot while the runner polls it.
 # Permit delete sharing so Windows readers do not block that replacement.
 $stream=$null;$reader=$null
 try{
  $stream=[IO.FileStream]::new($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
  $reader=[IO.StreamReader]::new($stream,[Text.Encoding]::UTF8)
  return $reader.ReadToEnd()|ConvertFrom-Json
 }catch{return $null}
 finally{if($null -ne $reader){$reader.Dispose()}elseif($null -ne $stream){$stream.Dispose()}}
}
function Spec([string[]]$Mods=@(),[bool]$Hider=$false,[string[]]$Hidden=@(),[bool]$Force=$false,[bool]$All=$false){
 return @{mods=$Mods;hider=$Hider;hidden=$Hidden;force=$Force;all=$All;versionMismatch=$false;sharedVersion='1.0.0';extraVersion='1.0.0';unowned=$false}
}
function Scenario($name){
 $a='MLHSharedA';$b='MLHExtraB';$w='MLHWideB'
 $s=@{name=$name;port=$Port;expected='Success';stage='run';host=(Spec);client=(Spec);diagnostic=$false}
 switch -Wildcard ($name){
  'baseline'{}
  'jml-*'{
   if($name -notmatch '^jml-(on|off)-(on|off)-(host|client)-(all|force|single)$'){throw "Unknown JML case $name"}
   $s.host.quick=($Matches[1] -eq 'on')
   $s.client.quick=($Matches[2] -eq 'on')
   $side=$s[$Matches[3]]
   $side.hider=$true
   $side.all=($Matches[4] -ne 'single')
   $side.force=($Matches[4] -eq 'force')
   if(!$side.all){$side.hidden=@('QuickSL')}
   if($s.host.quick -ne $s.client.quick){$s.expected='ModMismatch';$s.stage='lobby'}
  }
  'same-content'{$s.host=Spec @($a,$b);$s.client=Spec @($a,$b)}
  'unhidden-client'{$s.host=Spec @($a);$s.client=Spec @($a,$b) $true;$s.expected='ModMismatch';$s.stage='lobby'}
  'list-only-client'{$s.host=Spec @($a);$s.client=Spec @($a,$b) $true @($b);$s.expected='VersionMismatch';$s.stage='lobby'}
  'normal-prefixed'{$s.host=Spec @($a);$s.client=Spec @($a,$b) $true @($b);$s.client.extraVersion='v1.0.0';$s.expected='VersionMismatch';$s.stage='lobby'}
  'force-prefixed'{$s.host=Spec @($a);$s.client=Spec @($a,$b) $true @($b) $true;$s.client.extraVersion='v1.0.0'}
  'force-metadata'{$s.host=Spec @($a);$s.client=Spec @($a,$b) $true @($b) $true;$s.client.extraVersion='1.0.0-beta+7'}
  'unknown-owner'{$s.host=Spec @($a);$s.client=Spec @($a,$b) $true @($b) $true;$s.client.unowned=$true;$s.expected='VersionMismatch';$s.stage='lobby'}
  'unknown-owner-all'{$s.client=Spec @($a,$b) $true @() $true $true;$s.client.unowned=$true;$s.expected='VersionMismatch';$s.stage='lobby'}
  'force-client'{$s.host=Spec @($a);$s.client=Spec @($a,$b) $true @($b) $true}
  'force-host'{$s.host=Spec @($a,$b) $true @($b) $true;$s.client=Spec @($a)}
  'force-all-client'{$s.client=Spec @($a,$b) $true @() $true $true}
  'force-all-host'{$s.host=Spec @($a,$b) $true @() $true $true}
  'visible-version-mismatch'{$s.host=Spec @($a);$s.client=Spec @($a,$b) $true @($b) $true;$s.client.sharedVersion='2.0.0';$s.expected='ModMismatch';$s.stage='lobby'}
  'game-version-mismatch'{$s.host=Spec @($a);$s.client=Spec @($a,$b) $true @($b) $true;$s.client.versionMismatch=$true;$s.expected='VersionMismatch';$s.stage='lobby'}
  'wide-client'{$s.host=Spec @($a);$s.client=Spec @($a,$w) $true @($w) $true;$s.diagnostic=$true}
  default{throw "Unknown case $name"}
 }
 return $s
}
$scenarios=@($Cases|ForEach-Object{Scenario $_})
# Only immutable runtime inputs are hardlinked. Never edit those hardlinks.
$cache=if($CacheDir){[IO.Path]::GetFullPath($CacheDir)}else{Join-Path $WorkRoot 'runtime-cache'}
if($CacheDir -and !(Test-Path -LiteralPath (Join-Path $cache 'verified-inputs.json'))){throw 'Shared CacheDir must be a previously verified runtime-cache on this volume.'}
$inputs=@(Get-ChildItem -LiteralPath $GameDir -File|Where-Object Extension -In '.exe','.dll','.pck')
$inputs+=@(Get-ChildItem -LiteralPath $data -File -Recurse)
$cacheRecord=Join-Path $cache 'verified-inputs.json'
if(!(Test-Path -LiteralPath $cacheRecord)){
 $fingerprints=@()
 foreach($inputFile in $inputs){
  $relative=[IO.Path]::GetRelativePath($GameDir,$inputFile.FullName);$target=Join-Path $cache $relative
  [IO.Directory]::CreateDirectory((Split-Path $target -Parent))|Out-Null
  if(!(Test-Path -LiteralPath $target)){Copy-Item -LiteralPath $inputFile.FullName -Destination $target}
  $hash=(Get-FileHash -LiteralPath $inputFile.FullName -Algorithm SHA256).Hash
  if((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $hash){throw "Cache mismatch: $relative"}
  $fingerprints+=@{relative=$relative;sha256=$hash;length=$inputFile.Length}
 }
 PutJson $cacheRecord @{source=$GameDir;files=$fingerprints}
}else{
 $prior=ReadResult $cacheRecord
 if($prior.source -ne $GameDir){throw 'Cache belongs to another game root'}
 if((Get-FileHash -LiteralPath (Join-Path $data 'sts2.dll')).Hash -ne (Get-FileHash -LiteralPath (Join-Path $cache 'data_sts2_windows_x86_64/sts2.dll')).Hash){throw 'Game build changed; use fresh WorkRoot'}
}
$runRoot=Join-Path $WorkRoot ('runs/'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
[IO.Directory]::CreateDirectory($runRoot)|Out-Null
$owned=@();$allResults=@()
function StopOwned{
 foreach($entry in $script:owned){try{if(!$entry.process.HasExited){Stop-Process -Id $entry.process.Id -Force -ErrorAction SilentlyContinue}}catch{}}
 $script:owned=@()
}
function PrepareRole($caseRoot,$role,$spec){
 $roleRoot=Join-Path $caseRoot $role;$game=Join-Path $roleRoot 'game'
 foreach($inputFile in $inputs){
  $relative=[IO.Path]::GetRelativePath($GameDir,$inputFile.FullName);$target=Join-Path $game $relative
  [IO.Directory]::CreateDirectory((Split-Path $target -Parent))|Out-Null
  New-Item -ItemType HardLink -Path $target -Target (Join-Path $cache $relative)|Out-Null
 }
 foreach($name in @('release_info.json','steam_appid.txt')){Copy-Item -LiteralPath (Join-Path $GameDir $name) -Destination (Join-Path $game $name)}
 $mods=Join-Path $game 'mods';[IO.Directory]::CreateDirectory($mods)|Out-Null
 foreach($id in $spec.mods){
  $source=Join-Path $PSScriptRoot ('Fixtures/artifacts/'+$id);$dest=Join-Path $mods $id
  [IO.Directory]::CreateDirectory($dest)|Out-Null
  Copy-Item -LiteralPath (Join-Path $source ($id+'.dll')) -Destination (Join-Path $dest ($id+'.dll'))
  $manifest=Get-Content -LiteralPath (Join-Path $source 'mod_manifest.json') -Raw|ConvertFrom-Json
  if($id -eq 'MLHSharedA'){$manifest.version=$spec.sharedVersion}
  if($id -eq 'MLHExtraB'){$manifest.version=$spec.extraVersion}
  PutJson (Join-Path $dest 'mod_manifest.json') $manifest
 }
 if($spec.hider){
  $dest=Join-Path $mods 'ModListHider';[IO.Directory]::CreateDirectory($dest)|Out-Null
  foreach($name in @('ModListHider.dll','mod_manifest.json','eye_open_small.png','eye_closed_small.png')){Copy-Item -LiteralPath (Join-Path $package $name) -Destination (Join-Path $dest $name)}
 }
 $probe=Join-Path $mods 'MlhMultiplayerProbe';[IO.Directory]::CreateDirectory($probe)|Out-Null
 Copy-Item -LiteralPath $driver -Destination (Join-Path $probe 'MlhMultiplayerProbe.dll')
 PutJson (Join-Path $probe 'mod_manifest.json') @{id='MlhMultiplayerProbe';name='Local multiplayer observation fixture';version='1.0.0';author='@Bilibili我叫煎包';has_dll=$true;has_pck=$false;affects_gameplay=$false;min_game_version='0.113.0'}
 $appData=Join-Path $roleRoot 'Roaming';$temp=Join-Path $roleRoot 'Temp';$clientId=if($role -eq 'host'){1}else{1000}
 [IO.Directory]::CreateDirectory($temp)|Out-Null
 PutJson (Join-Path $appData ('SlayTheSpire2/default/'+$clientId+'/settings.save')) @{schema_version=8;mod_settings=@{mods_enabled=$true;mod_list=@()};seen_ea_disclaimer=$true;fullscreen=$false}
 PutJson (Join-Path $appData 'SlayTheSpire2/ModListHider/hidden_mods.json') @{hidden_mods=@($spec.hidden);force_hide_enabled=$spec.force;vanilla_mode=$spec.all;debug_mode=$true}
 if($spec.ContainsKey('quick')){
  foreach($item in @{'3747526103'='JmcModLib';'3747539544'='QuickSL'}.GetEnumerator()){
   Copy-Item -LiteralPath (Join-Path $WorkshopRoot $item.Key) -Destination (Join-Path $mods $item.Value) -Recurse
  }
  PutJson (Join-Path $appData 'SlayTheSpire2/mods/config/QuickSL.json') @{Groups=@{multiplayer=@{'multiplayer.enabled'=$spec.quick}}}
 }
 return @{game=$game;appData=$appData;temp=$temp;clientId=$clientId}
}
function StartRole($role,$cfg,$spec,$scenario,$out){
 $mode=if($role -eq 'host'){'host_standard'}else{'join'}
 $argv=@('--headless','--audio-driver','Dummy','--force-steam=off','--fastmp',$mode,('--clientId='+$cfg.clientId),'--mlh-test',('--mlh-port='+$Port),('--mlh-role='+$role),('--mlh-out='+$out),('--mlh-expected='+$scenario.expected),('--mlh-stage='+$scenario.stage))
 if($spec.unowned){$argv+='--mlh-unowned'}
 if($spec.versionMismatch){$argv+='--mlh-version-mismatch'}
 $quoted=$argv|ForEach-Object{if($_ -match '\s'){'"'+$_+'"'}else{$_}}
 $p=Start-Process -FilePath (Join-Path $cfg.game 'SlayTheSpire2.exe') -WorkingDirectory $cfg.game -ArgumentList $quoted -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $out ($role+'.stdout.log')) -RedirectStandardError (Join-Path $out ($role+'.stderr.log')) -Environment @{APPDATA=$cfg.appData;TEMP=$cfg.temp;TMP=$cfg.temp}
 $script:owned+=@{role=$role;process=$p};Write-Host "START $($scenario.name) $role PID=$($p.Id)"
 return $p
}
try{
 foreach($scenario in $scenarios){
  $caseRoot=Join-Path $runRoot $scenario.name;[IO.Directory]::CreateDirectory($caseRoot)|Out-Null
  $hostCfg=PrepareRole $caseRoot 'host' $scenario.host;$clientCfg=PrepareRole $caseRoot 'client' $scenario.client
  PutJson (Join-Path $caseRoot 'scenario.json') $scenario
  try{
   $hp=StartRole 'host' $hostCfg $scenario.host $scenario $caseRoot;$deadline=[DateTime]::UtcNow.AddSeconds($TimeoutSeconds);$hj=$null
   while([DateTime]::UtcNow -lt $deadline){
    $hj=ReadResult (Join-Path $caseRoot 'host.json')
    if($hj.serviceCaptured -and (Get-NetUDPEndpoint -LocalPort $Port -OwningProcess $hp.Id -ErrorAction SilentlyContinue)){break}
    if($hp.HasExited -or $hj.result -eq 'FAIL'){throw 'Host did not reach listening state'}
    Start-Sleep -Milliseconds 250
   }
   if(!$hj.serviceCaptured){throw 'Host readiness timeout'}
   if($hp.HasExited -or !(Get-NetUDPEndpoint -LocalPort $Port -OwningProcess $hp.Id -ErrorAction SilentlyContinue)){throw "Own host is not listening on UDP $Port"}
   $cp=StartRole 'client' $clientCfg $scenario.client $scenario $caseRoot
   while([DateTime]::UtcNow -lt $deadline){
    $hj=ReadResult (Join-Path $caseRoot 'host.json');$cj=ReadResult (Join-Path $caseRoot 'client.json')
    if($hj.result -eq 'FAIL' -or $cj.result -eq 'FAIL'){throw "Driver failure: host=$($hj.reason); client=$($cj.reason)"}
    if($hj.result -eq 'PASS' -and $cj.result -eq 'PASS'){break}
    if(($hp.HasExited -and $hj.result -ne 'PASS') -or ($cp.HasExited -and $cj.result -ne 'PASS')){throw 'Test process exited without PASS'}
    Start-Sleep -Milliseconds 300
   }
   if($hj.result -ne 'PASS' -or $cj.result -ne 'PASS'){throw 'Test deadline exceeded'}
   foreach($p in @($hp,$cp)){if(!$p.WaitForExit(10000)){throw 'Test process did not exit'};if($p.ExitCode -ne 0){throw "Exit code $($p.ExitCode)"}}
   $hj=ReadResult (Join-Path $caseRoot 'host.json');$cj=ReadResult (Join-Path $caseRoot 'client.json')
   if($hj.result -ne 'PASS' -or $cj.result -ne 'PASS'){throw 'Final process snapshots did not retain PASS'}
   $row=@{case=$scenario.name;result='PASS';diagnostic=$scenario.diagnostic;host=$hj;client=$cj;directory=$caseRoot};Write-Host "PASS $($scenario.name)"
  }catch{
   $row=@{case=$scenario.name;result='FAIL';diagnostic=$scenario.diagnostic;reason=$_.Exception.Message;host=(ReadResult (Join-Path $caseRoot 'host.json'));client=(ReadResult (Join-Path $caseRoot 'client.json'));directory=$caseRoot};Write-Host "FAIL $($scenario.name): $($_.Exception.Message)"
  }finally{StopOwned}
  $allResults+=,$row;PutJson (Join-Path $runRoot 'results.json') $allResults
 }
}finally{StopOwned}
Write-Output "RESULTS $runRoot"
if(@($allResults|Where-Object{$_.result -ne 'PASS' -and !$_.diagnostic}).Count -gt 0){throw 'Required multiplayer cases failed. See results.json.'}
