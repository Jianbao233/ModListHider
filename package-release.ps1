param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$manifest = Get-Content -LiteralPath (Join-Path $projectRoot 'mod_manifest.json') -Raw -Encoding utf8 | ConvertFrom-Json
if (-not $SkipBuild) {
    & dotnet build (Join-Path $projectRoot 'ModListHider.csproj') -c Release --nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
}
$dllPath = Join-Path $projectRoot '.godot/mono/temp/bin/Release/ModListHider.dll'
if (-not (Test-Path -LiteralPath $dllPath)) { throw 'Release DLL is missing.' }
$assemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($dllPath).Version
if ($assemblyVersion.ToString(3) -ne $manifest.version) { throw 'DLL and manifest versions differ.' }
$staging = Join-Path $projectRoot 'torelease'
$archive = Join-Path $projectRoot 'release'
[IO.Directory]::CreateDirectory($staging) | Out-Null
[IO.Directory]::CreateDirectory($archive) | Out-Null
$packageFiles = [ordered]@{
    'ModListHider.dll' = $dllPath
    'mod_manifest.json' = (Join-Path $projectRoot 'mod_manifest.json')
    'README.md' = (Join-Path $projectRoot 'README.md')
    'eye_open_small.png' = (Join-Path $projectRoot 'assets/icons/eye_open_small.png')
    'eye_closed_small.png' = (Join-Path $projectRoot 'assets/icons/eye_closed_small.png')
}
foreach ($name in $packageFiles.Keys) {
    Copy-Item -LiteralPath $packageFiles[$name] -Destination (Join-Path $staging $name) -Force
}
$zipPath = Join-Path $archive ("ModListHider-v{0}.zip" -f $manifest.version)
$temporaryZip = $zipPath + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
try {
    $stream = [IO.File]::Open($temporaryZip, [IO.FileMode]::CreateNew)
    try {
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $false)
        try {
            foreach ($name in $packageFiles.Keys) {
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $staging $name),
                    ('ModListHider/' + $name), [IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
    [IO.File]::Move($temporaryZip, $zipPath, $true)
} finally {
    if (Test-Path -LiteralPath $temporaryZip) { Remove-Item -LiteralPath $temporaryZip }
}
Get-FileHash -Algorithm SHA256 -LiteralPath $dllPath, $zipPath | Format-List Path,Hash
Write-Host 'Staging and archive ready. No game deployment or Workshop upload performed.'
