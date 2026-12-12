#Requires -Version 7.0
[CmdletBinding()]
param(
    [string] $DalamudHome = $env:DALAMUD_HOME,
    [switch] $DownloadDalamud,
    [string] $RepositorySlug = $env:GITHUB_REPOSITORY,
    [string] $ExpectedTag,
    [string] $OutputDirectory = 'artifacts'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot

function Invoke-Dotnet([string[]] $Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed with exit code $LASTEXITCODE." }
}

Push-Location $root
try {
    [xml] $project = Get-Content -LiteralPath 'SnappyCalls/SnappyCalls.csproj' -Raw
    $version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
    if ($version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw 'Expected a four-part plugin version.' }
    $tag = "v$version"
    if ($ExpectedTag -and $ExpectedTag -cne $tag) { throw "Tag $ExpectedTag does not match project version $tag." }
    $sourceManifest = Get-Content -LiteralPath 'SnappyCalls/SnappyCalls.json' -Raw | ConvertFrom-Json -AsHashtable
    if ($sourceManifest.AssemblyVersion -ne $version -or $sourceManifest.InternalName -ne 'SnappyCalls') {
        throw 'Project version and source manifest identity/version must agree.'
    }
    if ($RepositorySlug -and $RepositorySlug -notmatch '^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_.-]+$') {
        throw 'RepositorySlug must be a GitHub owner/repository identifier.'
    }
    $repositoryUrl = if ($RepositorySlug) { "https://github.com/$RepositorySlug" } else { '' }
    $out = [IO.Path]::GetFullPath($OutputDirectory, $root)

    if ($DownloadDalamud) {
        # A new directory avoids mixing old DLLs with the downloaded reference set.
        $cache = Join-Path $root ".cache/dalamud/$([Guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $cache -Force | Out-Null
        $archive = Join-Path $cache 'latest.zip'
        Write-Host 'Downloading official Dalamud development references...'
        Invoke-WebRequest -Uri 'https://goatcorp.github.io/dalamud-distrib/latest.zip' -OutFile $archive
        $DalamudHome = Join-Path $cache 'dev'
        Expand-Archive -LiteralPath $archive -DestinationPath $DalamudHome
    }
    if (-not $DalamudHome) {
        $DalamudHome = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'XIVLauncher/addon/Hooks/dev'
    }
    $DalamudHome = [IO.Path]::GetFullPath($DalamudHome, $root)
    foreach ($required in @('Dalamud.dll', 'Dalamud.Bindings.ImGui.dll', 'FFXIVClientStructs.dll', 'Lumina.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $DalamudHome $required) -PathType Leaf)) {
            throw "Missing $required. Supply -DalamudHome or use -DownloadDalamud."
        }
    }
    $previousDalamudHome = $env:DALAMUD_HOME
    try {
        $env:DALAMUD_HOME = $DalamudHome
        Invoke-Dotnet -Arguments @('restore', 'SnappyCalls.sln', '--locked-mode', '--verbosity', 'minimal')
        $buildArgs = @('build', 'SnappyCalls.sln', '-c', 'Release', '--no-restore', '--verbosity', 'minimal')
        if ($repositoryUrl) { $buildArgs += "-p:RepoUrl=$repositoryUrl" }
        Invoke-Dotnet -Arguments $buildArgs
        Invoke-Dotnet -Arguments @('run', '--project', 'tests/SnappyCalls.Tests', '-c', 'Release', '--no-build')
    }
    finally { $env:DALAMUD_HOME = $previousDalamudHome }

    $packaged = Join-Path $root 'SnappyCalls/bin/Release/SnappyCalls/latest.zip'
    & (Join-Path $PSScriptRoot 'Verify-Package.ps1') -ArchivePath $packaged -ExpectedVersion $version
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    Copy-Item -LiteralPath $packaged -Destination (Join-Path $out 'latest.zip') -Force
    Copy-Item -LiteralPath 'SnappyCalls/bin/Release/SnappyCalls.json' -Destination (Join-Path $out 'SnappyCalls.json') -Force
    if ($RepositorySlug) {
        & (Join-Path $PSScriptRoot 'New-RepositoryIndex.ps1') -ManifestPath (Join-Path $out 'SnappyCalls.json') -RepositorySlug $RepositorySlug -Tag $tag -OutputPath (Join-Path $out 'repo.json')
    }
    elseif (Test-Path -LiteralPath (Join-Path $out 'repo.json')) {
        # Clear only this script's generated index; a local build must not retain old repository URLs.
        Remove-Item -LiteralPath (Join-Path $out 'repo.json')
    }

    $info = [ordered]@{
        Version = $version
        Tag = $tag
        DalamudApiLevel = $sourceManifest.DalamudApiLevel
        Repository = $RepositorySlug
        SourceCommit = $env:GITHUB_SHA
        DotnetSdk = (& dotnet --version).Trim()
        DalamudReferenceSha256 = (Get-FileHash -LiteralPath (Join-Path $DalamudHome 'Dalamud.dll') -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    $info | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'build-info.json') -Encoding utf8NoBOM
    $changelog = Get-Content -LiteralPath 'CHANGELOG.md' -Raw
    $match = [regex]::Match($changelog, '(?ms)^## \[' + [regex]::Escape($version) + '\][^\r\n]*\r?\n(.*?)(?=^## \[|\z)')
    $notes = if ($match.Success) { $match.Groups[1].Value.Trim() } else { "SnappyCalls $version. See CHANGELOG.md for changes." }
    $notes += "`n`nBuild and offline tests passed. Real-duty behavior and native chat delivery still need in-game validation. LC remains an explicit Echo-only practice test."
    if ($RepositorySlug) { $notes += "`n`nDalamud repository URL (after publishing a non-prerelease): $repositoryUrl/releases/latest/download/repo.json" }
    $notes | Set-Content -LiteralPath (Join-Path $out 'RELEASE_NOTES.md') -Encoding utf8NoBOM
    $files = @('latest.zip', 'SnappyCalls.json', 'build-info.json', 'RELEASE_NOTES.md')
    if ($RepositorySlug) { $files += 'repo.json' }
    $checksums = foreach ($name in $files) {
        $hash = (Get-FileHash -LiteralPath (Join-Path $out $name) -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $name"
    }
    $checksums | Set-Content -LiteralPath (Join-Path $out 'checksums.sha256') -Encoding ascii
    if ($env:GITHUB_OUTPUT) {
        "version=$version" | Out-File -LiteralPath $env:GITHUB_OUTPUT -Append -Encoding utf8
        "tag=$tag" | Out-File -LiteralPath $env:GITHUB_OUTPUT -Append -Encoding utf8
    }
    Write-Host "Verified build: $version; artifacts in $out"
}
finally { Pop-Location }
