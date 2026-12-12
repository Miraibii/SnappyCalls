#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)] [string] $ArchivePath)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
[xml] $project = Get-Content -LiteralPath (Join-Path $root 'SnappyCalls/SnappyCalls.csproj') -Raw
$version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
$archive = [IO.Path]::GetFullPath($ArchivePath)
$sandbox = Join-Path $root ".cache/publishing-tests/$([Guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$passed = 0

function Must-Reject([scriptblock] $Work) {
    $rejected = $false
    try { & $Work | Out-Null }
    catch { $rejected = $true }
    if (-not $rejected) { throw 'Expected invalid publication input to be rejected.' }
}

& (Join-Path $PSScriptRoot 'Verify-Package.ps1') -ArchivePath $archive -ExpectedVersion $version
$passed++
Must-Reject { & (Join-Path $PSScriptRoot 'Verify-Package.ps1') -ArchivePath $archive -ExpectedVersion '999.0.0.0' }
$passed++

# A successful build alone must not permit runtime/framework DLLs or nested paths into a release ZIP.
$extra = Join-Path $sandbox 'extra.zip'
Copy-Item -LiteralPath $archive -Destination $extra
$zip = [IO.Compression.ZipFile]::Open($extra, [IO.Compression.ZipArchiveMode]::Update)
try { $entry = $zip.CreateEntry('Dalamud.dll'); $stream = $entry.Open(); try { $stream.WriteByte(1) } finally { $stream.Dispose() } }
finally { $zip.Dispose() }
Must-Reject { & (Join-Path $PSScriptRoot 'Verify-Package.ps1') -ArchivePath $extra -ExpectedVersion $version }
$passed++

$invalidDll = Join-Path $sandbox 'invalid-dll.zip'
Copy-Item -LiteralPath $archive -Destination $invalidDll
$zip = [IO.Compression.ZipFile]::Open($invalidDll, [IO.Compression.ZipArchiveMode]::Update)
try {
    $zip.GetEntry('SnappyCalls.dll').Delete()
    $stream = $zip.CreateEntry('SnappyCalls.dll').Open()
    try { $stream.WriteByte(1) } finally { $stream.Dispose() }
}
finally { $zip.Dispose() }
Must-Reject { & (Join-Path $PSScriptRoot 'Verify-Package.ps1') -ArchivePath $invalidDll -ExpectedVersion $version }
$passed++

$manifestFile = Join-Path $sandbox 'SnappyCalls.json'
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $reader = [IO.StreamReader]::new($zip.GetEntry('SnappyCalls.json').Open())
    try { $reader.ReadToEnd() | Set-Content -LiteralPath $manifestFile -Encoding utf8NoBOM }
    finally { $reader.Dispose() }
}
finally { $zip.Dispose() }
$indexFile = Join-Path $sandbox 'repo.json'
& (Join-Path $PSScriptRoot 'New-RepositoryIndex.ps1') -ManifestPath $manifestFile -RepositorySlug 'publication-test/SnappyCalls' -Tag "v$version" -OutputPath $indexFile
$raw = Get-Content -LiteralPath $indexFile -Raw
$index = @($raw | ConvertFrom-Json)
if (-not $raw.TrimStart().StartsWith('[') -or $index.Count -ne 1 -or
    $index[0].DownloadLinkInstall -ne "https://github.com/publication-test/SnappyCalls/releases/download/v$version/latest.zip" -or
    $index[0].RepoUrl -ne 'https://github.com/publication-test/SnappyCalls') { throw 'Repository index shape or URLs are incorrect.' }
$passed++
Must-Reject { & (Join-Path $PSScriptRoot 'New-RepositoryIndex.ps1') -ManifestPath $manifestFile -RepositorySlug 'bad owner/repo' -Tag "v$version" -OutputPath $indexFile }
$passed++
Must-Reject { & (Join-Path $PSScriptRoot 'New-RepositoryIndex.ps1') -ManifestPath $manifestFile -RepositorySlug 'publication-test/SnappyCalls' -Tag 'v999.0.0.0' -OutputPath $indexFile }
$passed++
# Version mismatches fail before download, restore or any external publication.
Must-Reject { & (Join-Path $PSScriptRoot 'Build.ps1') -ExpectedTag 'v999.0.0.0' }
$passed++
Write-Host "PASS: $passed publishing checks. No GitHub writes were performed."
