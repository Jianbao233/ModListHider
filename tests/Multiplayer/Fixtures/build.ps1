param(
    [string]$GameSdkDir = 'D:\A-Developing\tools\sts2_sdk_by_version\v0.113.0+build26625880'
)
$ErrorActionPreference = 'Stop'
foreach ($name in @('sts2.dll', 'GodotSharp.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $GameSdkDir $name) -PathType Leaf)) { throw "Missing SDK dependency: $name" }
}
$records = @()
foreach ($id in @('MLHSharedA', 'MLHExtraB', 'MLHWideB')) {
    $project = Join-Path $PSScriptRoot "src/$id/$id.csproj"
    & dotnet build $project -c Release --nologo -v minimal "/p:GameSdkDir=$GameSdkDir"
    if ($LASTEXITCODE -ne 0) { throw "Fixture build failed: $id" }
    $directory = Join-Path $PSScriptRoot "artifacts/$id"
    $dll = Join-Path $directory "$id.dll"
    $manifestPath = Join-Path $directory 'mod_manifest.json'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "src/$id/mod_manifest.json") -Destination $manifestPath -Force
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.id -ne $id -or -not $manifest.has_dll -or $manifest.has_pck -or -not $manifest.affects_gameplay) { throw "Unexpected fixture manifest: $id" }
    $types = switch ($id) {
        'MLHSharedA' { @('MLHSharedA.SharedContentModel') }
        'MLHExtraB' { @('MLHExtraB.ExtraContentModel') }
        'MLHWideB' { @(0..31 | ForEach-Object { 'MLHWideB.WideContentModel{0:d2}' -f $_ }) }
    }
    $records += [ordered]@{
        id = $id; version = $manifest.version; dll = "$id/$id.dll"; manifest = "$id/mod_manifest.json"
        model_types = @($types); concrete_model_count = @($types).Count; independent_category_count = @($types).Count
        saved_property_names = @($(if ($id -eq 'MLHExtraB') { 'ExtraCounter' } else { 'SharedCounter' }))
        dll_sha256 = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
        manifest_sha256 = (Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash
    }
}
$result = [ordered]@{
    generated_at_utc = [DateTime]::UtcNow.ToString('o')
    sdk_path = $GameSdkDir
    sdk_sha256 = (Get-FileHash -LiteralPath (Join-Path $GameSdkDir 'sts2.dll') -Algorithm SHA256).Hash
    fixtures = @($records)
}
$outputPath = Join-Path $PSScriptRoot 'artifacts/build_manifest.json'
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $outputPath -Encoding utf8NoBOM
Write-Output "MLH_FIXTURE_BUILD_PASS fixtures=3 manifest=$outputPath"
