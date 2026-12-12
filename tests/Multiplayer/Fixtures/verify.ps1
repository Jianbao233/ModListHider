param(
    [string]$GameSdkDir = 'D:\A-Developing\tools\sts2_sdk_by_version\v0.113.0+build26625880',
    [string]$GameDataDir = 'F:\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64',
    [string]$GodotExecutable = 'D:\A-Developing\tools\Godot_v4.5.1\Godot_v4.5.1\Godot_v4.5.1-stable_mono_win64.exe'
)
$ErrorActionPreference = 'Stop'
$verificationPath = Join-Path $PSScriptRoot 'verification'
$artifacts = Join-Path $PSScriptRoot 'artifacts'
if (-not (Test-Path -LiteralPath (Join-Path $artifacts 'build_manifest.json'))) { throw 'Run build.ps1 first.' }
& dotnet build (Join-Path $verificationPath 'FixtureVerifier.csproj') -c Debug --nologo -v minimal "/p:GameSdkDir=$GameSdkDir" "/p:GameDataDir=$GameDataDir"
if ($LASTEXITCODE -ne 0) { throw 'Fixture verifier build failed.' }
$sdkHash = (Get-FileHash -LiteralPath (Join-Path $GameSdkDir 'sts2.dll') -Algorithm SHA256).Hash
$copiedSdk = Join-Path $verificationPath '.godot/mono/temp/bin/Debug/sts2.dll'
if ((Get-FileHash -LiteralPath $copiedSdk -Algorithm SHA256).Hash -ne $sdkHash) { throw 'Verifier copied a different native SDK.' }
function Invoke-FixtureVerifier([string]$Arguments, [string]$LogPath) {
    $process = Start-Process -FilePath $GodotExecutable -ArgumentList $Arguments -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(30000)) { Stop-Process -Id $process.Id; throw "Fixture verification timed out: $LogPath" }
    if ($process.ExitCode -ne 0) {
        Get-Content -LiteralPath $LogPath -Tail 50 | Write-Output
        throw "Fixture verification failed: exit=$($process.ExitCode); log=$LogPath"
    }
}
$importLog = Join-Path $artifacts 'verify-import.log'
$runLog = Join-Path $artifacts 'verify.log'
Invoke-FixtureVerifier "--headless --audio-driver Dummy --editor --import --path `"$verificationPath`" --quit --log-file `"$importLog`"" $importLog
Invoke-FixtureVerifier "--headless --audio-driver Dummy --path `"$verificationPath`" --log-file `"$runLog`"" $runLog
$log = Get-Content -LiteralPath $runLog -Raw
if ($log -notmatch 'MLH_FIXTURE_VERIFY_PASS assertions=([0-9]+)') { throw "Fixture pass marker missing: $runLog" }
Write-Output "MLH_FIXTURE_VERIFY_PASS assertions=$($Matches[1]) log=$runLog"
