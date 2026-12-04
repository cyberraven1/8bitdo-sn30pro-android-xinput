# Stops Windows from power-managing the Bluetooth path to the 8BitDo controller.
#
# Why: the controller can go silent while still "connected" when Windows suspends the
# Bluetooth radio (USB selective suspend) or powers down the controller's Bluetooth HID link
# to save power. This turns those off for:
#   - the Bluetooth radio (and its USB composite device)
#   - the USB root hub the radio is attached to
#   - the 8BitDo's Bluetooth HID connection(s)
# and clears the radio's idle-suspend flag, then restarts the radio so it takes effect
# (Bluetooth devices disconnect for a few seconds and reconnect).
#
# Must run as administrator. Old values are saved to %LOCALAPPDATA%\SN30ProXInput\bluetooth-power-backup.json;
# undo-bluetooth-power-fix.ps1 restores them. Safe to re-run (e.g. after re-pairing the controller).

param([string]$LogFile = "$env:LOCALAPPDATA\SN30ProXInput\bluetooth-power-fix.log")

$ErrorActionPreference = 'Continue'
New-Item -ItemType Directory -Force (Split-Path $LogFile) | Out-Null
function Say($m) { $line = "{0:yyyy-MM-dd HH:mm:ss} {1}" -f (Get-Date), $m; $line | Add-Content $LogFile; Write-Host $line }

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Say "ERROR: must run as administrator"; exit 1 }

# ---- find the devices ----
$radio = Get-PnpDevice -PresentOnly -Class Bluetooth | Where-Object { $_.InstanceId -like 'USB\*' } | Select-Object -First 1
if (-not $radio) { Say "ERROR: no USB Bluetooth radio found"; exit 1 }
$composite = (Get-PnpDeviceProperty -InstanceId $radio.InstanceId -KeyName DEVPKEY_Device_Parent).Data
$hub = if ($composite) { (Get-PnpDeviceProperty -InstanceId $composite -KeyName DEVPKEY_Device_Parent).Data }
$pads = Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -like 'BTHENUM\{00001124*VID&00022DC8*' }

$ids = @($radio.InstanceId, $composite, $hub) + @($pads | ForEach-Object InstanceId) | Where-Object { $_ }
Say "Bluetooth radio: $($radio.FriendlyName) [$($radio.InstanceId)]"
Say "USB composite:   $composite"
Say "USB hub:         $hub"
foreach ($p in $pads) { Say "8BitDo link:     $($p.InstanceId)" }

# ---- back up current values (only the first time, so undo restores the original state) ----
$backupFile = Join-Path (Split-Path $LogFile) 'bluetooth-power-backup.json'
$power = Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable
$matched = $power | Where-Object { $inst = $_.InstanceName; $ids | Where-Object { $inst -like "$_*" } }
$regKeys = @($radio.InstanceId, $composite) | Where-Object { $_ } | ForEach-Object { "HKLM:\SYSTEM\CurrentControlSet\Enum\$_\Device Parameters" }

if (-not (Test-Path $backupFile)) {
    $backup = [ordered]@{
        Created  = (Get-Date).ToString('s')
        Radio    = $radio.InstanceId
        Composite = $composite
        Power    = @($matched | ForEach-Object { [ordered]@{ InstanceName = $_.InstanceName; Enable = $_.Enable } })
        Registry = @($regKeys | ForEach-Object {
            $v = (Get-ItemProperty $_ -Name DeviceSelectiveSuspended -ErrorAction SilentlyContinue).DeviceSelectiveSuspended
            [ordered]@{ Key = $_; Name = 'DeviceSelectiveSuspended'; Value = $v }
        })
    }
    $backup | ConvertTo-Json -Depth 5 | Set-Content $backupFile
    Say "Saved original values to $backupFile"
} else {
    Say "Backup already exists ($backupFile) - keeping the original values"
}

# ---- 1) don't let Windows turn these devices off to save power ----
foreach ($m in $matched) {
    if ($m.Enable) {
        try { $m | Set-CimInstance -Property @{ Enable = $false } -ErrorAction Stop; Say "Power-off disabled: $($m.InstanceName)" }
        catch { Say "ERROR disabling power-off for $($m.InstanceName): $($_.Exception.Message)" }
    } else { Say "Already off: $($m.InstanceName)" }
}

# ---- 2) clear the radio's idle (selective) suspend flag ----
foreach ($k in $regKeys) {
    if (Test-Path $k) {
        Set-ItemProperty -Path $k -Name DeviceSelectiveSuspended -Value 0 -Type DWord
        Say "Selective suspend off: $k"
    }
}

# ---- 3) restart the radio so it takes effect ----
if ($composite) {
    Say "Restarting the Bluetooth radio (devices reconnect in a few seconds)..."
    $out = pnputil /restart-device "$composite" 2>&1
    Say ("pnputil: " + (($out | Where-Object { $_ -match '\S' }) -join ' / '))
}

# ---- verify ----
Start-Sleep 3
$after = Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable | Where-Object { $inst = $_.InstanceName; $ids | Where-Object { $inst -like "$_*" } }
foreach ($a in $after) { Say ("Now: Enable={0} {1}" -f $a.Enable, $a.InstanceName) }
Say "Done."
