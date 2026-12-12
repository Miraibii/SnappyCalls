#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $ArchivePath,
    [Parameter(Mandatory)] [string] $ExpectedVersion
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$archive = [IO.Compression.ZipFile]::OpenRead([IO.Path]::GetFullPath($ArchivePath))
try {
    $expected = @('SnappyCalls.deps.json', 'SnappyCalls.dll', 'SnappyCalls.json')
    $actual = @($archive.Entries | ForEach-Object FullName | Sort-Object)
    if (@(Compare-Object ($expected | Sort-Object) $actual).Count -ne 0 -or $actual.Count -ne 3) {
        throw 'Plugin ZIP must contain only SnappyCalls.dll, SnappyCalls.deps.json and SnappyCalls.json at its root.'
    }
    foreach ($entry in $archive.Entries) {
        if ($entry.Length -le 0 -or $entry.Length -gt 32MB) { throw "Invalid package entry size: $($entry.FullName)" }
    }
    $reader = [IO.StreamReader]::new($archive.GetEntry('SnappyCalls.json').Open())
    try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable }
    finally { $reader.Dispose() }
    if ($manifest.InternalName -ne 'SnappyCalls' -or $manifest.AssemblyVersion -ne $ExpectedVersion -or $manifest.DalamudApiLevel -ne 15) {
        throw 'Packaged plugin identity, version or API level is incorrect.'
    }
    $temporary = [IO.Path]::GetTempFileName()
    try {
        $dllInput = $archive.GetEntry('SnappyCalls.dll').Open()
        $dllOutput = [IO.File]::OpenWrite($temporary)
        try { $dllInput.CopyTo($dllOutput) }
        finally { $dllOutput.Dispose(); $dllInput.Dispose() }
        $assembly = [Reflection.AssemblyName]::GetAssemblyName($temporary)
        if ($assembly.Name -ne 'SnappyCalls' -or $assembly.Version.ToString() -ne $ExpectedVersion) {
            throw 'Packaged assembly name/version disagrees with its manifest.'
        }
    }
    finally { [IO.File]::Delete($temporary) }
    Write-Host "Package verified: SnappyCalls $ExpectedVersion / API 15"
}
finally { $archive.Dispose() }
