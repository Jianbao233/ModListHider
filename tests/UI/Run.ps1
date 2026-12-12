param(
    [Parameter(Mandatory = $true)][string]$GodotExe,
    [Parameter(Mandatory = $true)][string]$SdkDirectory
)
$ErrorActionPreference = "Stop"
$testRoot = $PSScriptRoot
$env:MODLISTHIDER_UI_SDK = (Resolve-Path -LiteralPath $SdkDirectory).Path
New-Item -ItemType Directory -Force -Path (Join-Path $testRoot 'work') | Out-Null
dotnet build (Join-Path $testRoot 'UiTests.csproj') -c Debug --nologo
if ($LASTEXITCODE -ne 0) { throw 'UI test project build failed.' }
$productionDll = Join-Path $testRoot '../../.godot/mono/temp/bin/Release/ModListHider.dll'
$copiedDll = Join-Path $testRoot '.godot/mono/temp/bin/Debug/ModListHider.dll'
$productionHash = (Get-FileHash -LiteralPath $productionDll -Algorithm SHA256).Hash
$copiedHash = (Get-FileHash -LiteralPath $copiedDll -Algorithm SHA256).Hash
if ($productionHash -ne $copiedHash) { throw 'UI test copied DLL differs from production Release DLL.' }
Write-Host "Production DLL SHA256: $productionHash"
$godotArguments = @('--headless', '--path', ('"' + $testRoot + '"'), '--log-file', ('"' + (Join-Path $testRoot 'work/godot.log') + '"'))
$testProcess = Start-Process -FilePath $GodotExe -ArgumentList $godotArguments -WindowStyle Hidden -PassThru
if (!$testProcess.WaitForExit(60000)) {
    Stop-Process -Id $testProcess.Id
    throw 'UI test timeout. See tests/UI/work/godot.log.'
}
$testLog = Get-Content -Raw -LiteralPath (Join-Path $testRoot 'work/godot.log')
Write-Host $testLog
if ($testProcess.ExitCode -ne 0) { throw 'Headless UI tests failed. See tests/UI/work/godot.log.' }
if ($testLog -notmatch 'UI TESTS PASSED: \d+\.') { throw 'Headless UI completion marker missing. See tests/UI/work/godot.log.' }
