# Restores the Bluetooth power-management settings saved by fix-bluetooth-power.ps1.
# Must run as administrator. Restarts the Bluetooth radio afterwards (devices reconnect in a few seconds).

param([string]$LogFile = "$env:LOCALAPPDATA\SN30ProXInput\bluetooth-power-fix.log")

$ErrorActionPreference = 'Continue'
function Say($m) { $line = "{0:yyyy-MM-dd HH:mm:ss} UNDO {1}" -f (Get-Date), $m; $line | Add-Content $LogFile; Write-Host $line }

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Say "ERROR: must run as administrator"; exit 1 }

$backupFile = Join-Path (Split-Path $LogFile) 'bluetooth-power-backup.json'
if (-not (Test-Path $backupFile)) { Say "No backup found at $backupFile - nothing to undo"; exit 1 }
$b = Get-Content $backupFile -Raw | ConvertFrom-Json

$power = Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable
foreach ($p in $b.Power) {
    $m = $power | Where-Object InstanceName -eq $p.InstanceName
    if ($m) { $m | Set-CimInstance -Property @{ Enable = [bool]$p.Enable }; Say "Power-off restored to $($p.Enable): $($p.InstanceName)" }
}
foreach ($r in $b.Registry) {
    if ($null -ne $r.Value -and (Test-Path $r.Key)) { Set-ItemProperty -Path $r.Key -Name $r.Name -Value $r.Value -Type DWord; Say "Restored $($r.Name)=$($r.Value): $($r.Key)" }
}
if ($b.Composite) { pnputil /restart-device "$($b.Composite)" | Out-Null; Say "Restarted the Bluetooth radio" }
Remove-Item $backupFile
Say "Undo complete."
