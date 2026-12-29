#requires -Version 7.2
# Repackage exactly PhoneBox 0.13.4 with this repository's Android assets.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$UpstreamApk,
    [Parameter(Mandatory)][string]$ApksigJar,
    [Parameter(Mandatory)][string]$Aapt2,
    [Parameter(Mandatory)][string]$AndroidJar,
    [Parameter(Mandatory)][string]$Keystore,
    [string]$Alias = 'anbyhub',
    [string]$JdkHome = $env:JAVA_HOME,
    [string]$Python = 'python',
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\publish\Android\AnbyPhonePanel.apk')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$www = (Resolve-Path -LiteralPath "$root\upstream\android\app\src\main\assets\www").Path
$lic = (Resolve-Path -LiteralPath "$root\upstream\LICENSE").Path
$apk = (Resolve-Path -LiteralPath $UpstreamApk).Path
$signer = (Resolve-Path -LiteralPath $ApksigJar).Path
$ks = (Resolve-Path -LiteralPath $Keystore).Path
$tool = (Resolve-Path -LiteralPath $Aapt2).Path
$platform = (Resolve-Path -LiteralPath $AndroidJar).Path
$dest = [IO.Path]::GetFullPath($OutputPath)
if (!$dest.EndsWith('.apk',[StringComparison]::OrdinalIgnoreCase) -or $dest -in @($apk,$ks,$tool,$platform,$signer)) {
    throw 'Choose an .apk destination distinct from all inputs.'
}
if (!$JdkHome) {throw 'Set JAVA_HOME or pass -JdkHome with the path to a JDK 17 installation.'}
$java = (Resolve-Path -LiteralPath "$JdkHome\bin\java.exe").Path
$null = Resolve-Path -LiteralPath "$JdkHome\bin\javac.exe"
if ((Get-FileHash -LiteralPath $apk).Hash -ne 'dda08826c86625eff5213d93812aa7274a159c9dd9ee50ccf976eeb94280a888') {
    throw 'Expected original PhoneBox-0.13.4.apk.'
}
if ((Get-FileHash -LiteralPath $signer).Hash -ne 'c070ed1394629d74641aa0906f60b2ffa1ee77e6366a1f93437f59717b1aeb89') {
    throw 'Expected Google apksig-8.7.3.jar.'
}
$compiler = Join-Path $PSScriptRoot 'BuildPanel.java'
$resourceScript = Join-Path $PSScriptRoot 'icon_resources.py'
$temp = Join-Path ([IO.Path]::GetTempPath()) ("anby-" + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
$intermediate = Join-Path $temp 'unsigned.tmp'
$verified = Join-Path $temp 'verified.tmp'
$icons = Join-Path $temp 'icons.tmp'
try {
    & $Python -I $resourceScript $tool $platform $apk $icons
    if ($LASTEXITCODE) { throw 'Icon resource preparation failed.' }
    $prompt = !$env:ANBY_STORE_PASSWORD
    try {
        if ($prompt) {
            $secret = Read-Host 'Your PKCS12 key and store password' -AsSecureString
            $env:ANBY_STORE_PASSWORD = [Net.NetworkCredential]::new('', $secret).Password
        }
        & $java '-Dfile.encoding=UTF-8' -cp $signer $compiler $apk $www $lic $ks $intermediate $verified $icons $Alias
        if ($LASTEXITCODE) { throw 'APK build or verification failed.' }
    } finally {
        if ($prompt) { $env:ANBY_STORE_PASSWORD = $null }
    }
    & $Python -I $resourceScript $tool $platform $apk $icons $verified
    if ($LASTEXITCODE) { throw 'Signed APK resource verification failed.' }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    [IO.File]::Copy($verified, $dest, $true)
    if ((Get-FileHash -LiteralPath $verified).Hash -ne (Get-FileHash -LiteralPath $dest).Hash) { throw 'Output mismatch.' }
    Get-FileHash -LiteralPath $dest
} finally {
    foreach ($scratch in @($intermediate,$verified,$icons)) {
        if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch }
    }
    [IO.Directory]::Delete($temp, $false)
}

