param(
    [Parameter(Mandatory = $true)][string]$BaseBackupTar,
    [Parameter(Mandatory = $true)][string]$WalArchiveDir,
    [Parameter(Mandatory = $true)][string]$TargetTimestamp,
    [string]$DataDir = "/var/lib/postgresql/18/recovery"
)

$ErrorActionPreference = "Stop"
Write-Host "Restoring base backup $BaseBackupTar to $DataDir (target: $TargetTimestamp)..."
New-Item -ItemType Directory -Force -Path $DataDir | Out-Null
tar -xzf $BaseBackupTar -C $DataDir

$autoConf = @"
restore_command = 'cp $WalArchiveDir/%f %p'
recovery_target_time = '$TargetTimestamp'
recovery_target_action = 'promote'
"@
Set-Content -Path (Join-Path $DataDir "postgresql.auto.conf") -Value $autoConf
New-Item -ItemType File -Force -Path (Join-Path $DataDir "recovery.signal") | Out-Null
Write-Host "PITR recovery.signal prepared. Start PostgreSQL pointing to $DataDir."
