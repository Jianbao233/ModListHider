param(
    [string]$GameSdkDir = 'D:\A-Developing\tools\sts2_sdk_by_version\v0.113.0+build26625880',
    [string]$GameDataDir = 'F:\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64',
    [string]$GodotExecutable = 'D:\A-Developing\tools\Godot_v4.5.1\Godot_v4.5.1\Godot_v4.5.1-stable_mono_win64.exe',
    [switch]$LegacySmoke,
    [ValidatePattern('^[a-zA-Z0-9_.-]+$')][string]$LogName = 'integration',
    [ValidateRange(5, 120)][int]$TimeoutSeconds = 30
)
$ErrorActionPreference = 'Stop'
foreach ($required in @((Join-Path $GameSdkDir 'sts2.dll'), (Join-Path $GameDataDir 'Sentry.Godot.dll'), $GodotExecutable)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing dependency: $required" }
}
$outputDirectory = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
function Invoke-HeadlessGodot([string]$Arguments, [string]$LogPath) {
    $process = Start-Process -FilePath $GodotExecutable -ArgumentList $Arguments -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $process.Id
        throw "Godot harness timed out; log: $LogPath"
    }
    if ($process.ExitCode -ne 0) {
        if (Test-Path -LiteralPath $LogPath) { Get-Content -LiteralPath $LogPath -Tail 50 | Write-Output }
        throw "Godot harness exited $($process.ExitCode); log: $LogPath"
    }
}
$projectPath = Join-Path $PSScriptRoot 'IntegrationTests.csproj'
& dotnet build $projectPath -c Debug --nologo -v minimal "/p:GameSdkDir=$GameSdkDir" "/p:GameDataDir=$GameDataDir" "/p:LegacySmoke=$($LegacySmoke.IsPresent.ToString().ToLowerInvariant())"
if ($LASTEXITCODE -ne 0) { throw "Integration build failed: $LASTEXITCODE" }
$importLog = Join-Path $outputDirectory "$LogName-import.log"
Invoke-HeadlessGodot "--headless --editor --import --path `"$PSScriptRoot`" --quit --log-file `"$importLog`"" $importLog
$runLog = Join-Path $outputDirectory "$LogName.log"
$sceneArgument = if ($LegacySmoke) { '--scene res://LegacyRunner.tscn' } else { '' }
Invoke-HeadlessGodot "--headless --path `"$PSScriptRoot`" $sceneArgument --log-file `"$runLog`"" $runLog
$log = Get-Content -LiteralPath $runLog -Raw
$expectedSdkHash = (Get-FileHash -LiteralPath (Join-Path $GameSdkDir 'sts2.dll') -Algorithm SHA256).Hash
if (-not $log.Contains("MLH_SDK_SHA256=$expectedSdkHash")) { throw 'Harness loaded a different sts2.dll than the requested SDK.' }
if ($log -notmatch 'MLH_INTEGRATION_PASS assertions=([0-9]+)') { throw "Pass marker missing; log: $runLog" }
Write-Output "MLH_INTEGRATION_PASS assertions=$($Matches[1]) sdk=$GameSdkDir log=$runLog"
