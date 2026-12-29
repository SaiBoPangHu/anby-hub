#requires -Version 7.2
# Local opt-in for one USB workbench. Never creates trust or changes the USB config.
[CmdletBinding(DefaultParameterSetName = 'Bind',SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory, ParameterSetName='Bind')][ValidateLength(1,128)][string]$Serial,
    [Parameter(Mandatory, ParameterSetName='Clear')][switch]$Clear
)
$ErrorActionPreference = 'Stop'
$rootPath = (Resolve-Path -LiteralPath $Root).Path
$exe = Join-Path $rootPath 'AnbyHub.exe'
$pref = Join-Path $rootPath 'Data\Hub.json'
$config = Join-Path $rootPath 'Data\Config\config.json'
if (!(Test-Path -LiteralPath $exe -PathType Leaf) -or !(Test-Path -LiteralPath $pref -PathType Leaf)) {
    throw 'Start Anby Hub once, then exit it completely before binding.'
}
if (Get-Process -Name AnbyHub -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) {
    throw 'Exit Anby Hub via its tray menu before editing this installation.'
}
$settings = Get-Content -LiteralPath $pref -Raw | ConvertFrom-Json -AsHashtable
if (!$settings -or !$settings.Contains('Panel') -or !$settings.Contains('Pet')) { throw 'Unrecognized Hub.json.' }
if ($Clear) {
    $settings['AiUsbSerial'] = $null
} else {
    if ($Serial -match '[:\s\p{Cc}]|\._tcp$') { throw 'A physical USB serial is required.' }
    $current = Get-Content -LiteralPath $config -Raw | ConvertFrom-Json
    if ($Serial -cnotin $current.trustedUsbSerials -or $Serial -cin $current.ignoredDeviceSerials -or
        ($current.deviceSerial -and $Serial -cne $current.deviceSerial)) {
        throw 'The cable phone must already be selected or eligible and explicitly trusted in the desktop settings.'
    }
    $settings['AiUsbSerial'] = $Serial
}
if ($PSCmdlet.ShouldProcess($pref,'Set local USB workbench binding')) {
    $staging = $pref + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
    try {
        [IO.File]::WriteAllText($staging, ($settings | ConvertTo-Json -Depth 32 -Compress))
        [IO.File]::Move($staging, $pref, $true)
    } finally {
        if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging }
    }
    Write-Output 'Workbench binding updated. Restart Anby Hub to apply.'
}
