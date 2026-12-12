#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $ManifestPath,
    [Parameter(Mandatory)] [string] $RepositorySlug,
    [Parameter(Mandatory)] [string] $Tag,
    [Parameter(Mandatory)] [string] $OutputPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($RepositorySlug -notmatch '^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_.-]+$') { throw 'Invalid GitHub repository identifier.' }
$manifest = Get-Content -LiteralPath $ManifestPath -Raw | ConvertFrom-Json -AsHashtable
if ($manifest.InternalName -ne 'SnappyCalls' -or $Tag -cne "v$($manifest.AssemblyVersion)") { throw 'Release tag and plugin manifest disagree.' }
$base = "https://github.com/$RepositorySlug"
$download = "$base/releases/download/$Tag/latest.zip"
$manifest.RepoUrl = $base
$manifest.DownloadLinkInstall = $download
$manifest.DownloadLinkUpdate = $download
$manifest.DownloadLinkTesting = $download
$manifest.LastUpdate = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
$manifest.DownloadCount = 0
$json = ConvertTo-Json -InputObject @($manifest) -Depth 20
$json | Set-Content -LiteralPath $OutputPath -Encoding utf8NoBOM
Write-Host 'Generated repository index using the actual GitHub repository and release tag.'
