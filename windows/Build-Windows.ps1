#requires -Version 7.2
[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\publish\Windows'),
    [switch]$NoRestore,
    [switch]$RestoreOnly
)
$ErrorActionPreference = 'Stop'
if ($NoRestore -and $RestoreOnly) { throw 'Choose either -NoRestore or -RestoreOnly.' }
$root = Split-Path -Parent $PSScriptRoot
$dotnetExe = (Get-Command $DotNet -CommandType Application | Select-Object -First 1).Source
$project = Join-Path $root 'upstream\agent\PhoneBox.Agent\PhoneBox.Agent.csproj'
$dest = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath (Join-Path $dest 'Data')) { throw 'Use a clean staging folder, not your active installation.' }
$target = 'net10.0-windows10.0.19041.0'
$common = @('-r','win-x64','-p:SelfContained=true','-p:PublishSingleFile=true','-p:UseSharedCompilation=false','-p:DebugType=None')
Push-Location -LiteralPath $root
try {
    $version = & $dotnetExe --version
    if ($LASTEXITCODE -ne 0 -or $version -notmatch '^10\.') { throw '.NET SDK 10 is required.' }
    if (!$NoRestore) {
        & $dotnetExe restore $project @common --disable-build-servers
        if ($LASTEXITCODE) { throw 'NuGet restore failed.' }
    }
    if (!$RestoreOnly) {
        & $dotnetExe publish $project @common -f $target -c Release --no-restore --disable-build-servers -o $dest
        if ($LASTEXITCODE) { throw 'Agent publish failed.' }
        foreach ($name in 'LICENSE','THIRD_PARTY_NOTICES.md','README.md') {
            $file = Join-Path $root $name
            if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination $dest -Force }
        }
        Copy-Item -LiteralPath "$root\upstream\LICENSE" -Destination "$dest\LICENSE-PhoneBox.txt" -Force
        Get-FileHash -LiteralPath "$dest\AnbyHub.exe" -Algorithm SHA256
    }
} finally {
    Pop-Location
}

