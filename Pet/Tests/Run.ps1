param([Parameter(Mandatory)][string]$Sdk)
$ErrorActionPreference = 'Stop'
$env:DOTNET_ROOT = Split-Path -Parent (Resolve-Path -LiteralPath $Sdk)
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$null = New-Item -ItemType Directory -Path "$PSScriptRoot\obj" -Force
# Compile the same sources with the cache isolated. No live provider, registry or network writes.
$store = Get-Content -LiteralPath "$PSScriptRoot\..\Storage.cs" -Raw
$old = 'private static string Cache => Path.Combine(AppContext.BaseDirectory, "LocalCache", "Pet");'
if (!$store.Contains($old)) {throw "Check fixture cache isolation"}
$store.Replace($old,'private static string Cache => Path.Combine(AppContext.BaseDirectory, "TestCache");') |
    Set-Content -LiteralPath "$PSScriptRoot\obj\StorageFixture.cs" -Encoding utf8
& $Sdk build "$PSScriptRoot\PetChecks.csproj" -c Release -p:UseSharedCompilation=false -p:RestoreSources="$PSScriptRoot" -v:q
if ($LASTEXITCODE) {throw "Test build failed"}
& "$PSScriptRoot\bin\Release\net10.0-windows\PetChecks.exe"
if ($LASTEXITCODE) {throw "Pet checks failed"}
