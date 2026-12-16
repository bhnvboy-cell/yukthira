param(
    [Parameter(Mandatory = $true)][string]$BackupFile,
    [string]$PgHost = "127.0.0.1",
    [string]$PgUser = "postgres",
    [string]$ScratchDb = "yuktira_verify_scratch",
    [int]$RetentionDays = 30
)

$ErrorActionPreference = "Stop"
$hash = (Get-FileHash -Path $BackupFile -Algorithm SHA256).Hash
Write-Host "Backup SHA256: $hash"

psql -h $PgHost -U $PgUser -c "DROP DATABASE IF EXISTS $ScratchDb;"
psql -h $PgHost -U $PgUser -c "CREATE DATABASE $ScratchDb;"
psql -h $PgHost -U $PgUser -d $ScratchDb -f $BackupFile | Out-Null

$count = psql -h $PgHost -U $PgUser -d $ScratchDb -t -A -c 'SELECT COUNT(*) FROM "AdminUsers";'
Write-Host "Verified scratch restore ($ScratchDb): AdminUsers = $count"
psql -h $PgHost -U $PgUser -c "DROP DATABASE IF EXISTS $ScratchDb;"

$backupDir = Split-Path -Parent $BackupFile
Get-ChildItem -Path $backupDir -Filter "*.sql*" | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$RetentionDays) } | Remove-Item -Force
