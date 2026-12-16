# verify-migrations.ps1
#
# Verifies the database migrations against a COPY of your PostgreSQL 18 database.
# Never run this against production.
#
# Usage:
#   .\scripts\verify-migrations.ps1 -ConnectionString "Host=127.0.0.1;Port=5432;Database=yuktira_erp_copy;Username=postgres;Password=..."
#
# What it does:
#   1. Points the PostgreSQL-backed migration test at the given database.
#   2. Runs the migration/rollback/checksum tests (they skip only when no DB is given).
#   3. Reminds you to reconcile row counts afterwards.
param(
    [Parameter(Mandatory = $true)]
    [string]$ConnectionString,
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$testProject = Join-Path $root 'src\YuktiraERP.Tests\YuktiraERP.Tests.csproj'

Write-Host "[verify] Using database copy (not production, one hopes)" -ForegroundColor Yellow
$env:YUKTIRA_MIGRATION_TEST_CONNECTION = $ConnectionString

dotnet test $testProject -c $Configuration --filter "FullyQualifiedName~SqlMigrationRunnerPostgresTests"
if ($LASTEXITCODE -ne 0) {
    Write-Host "[verify] Migration tests FAILED - do not promote this build." -ForegroundColor Red
    exit $LASTEXITCODE
}

Write-Host "[verify] Migration tests passed." -ForegroundColor Green
Write-Host "[verify] Next: start the app once against the copy so pending scripts 082-101 apply:" -ForegroundColor Cyan
Write-Host "         `$env:ConnectionStrings__YuktiraDb = '$ConnectionString'" -ForegroundColor Gray
Write-Host "         dotnet run --project src\YuktiraERP.Api" -ForegroundColor Gray
Write-Host "[verify] Then reconcile: SELECT count(*) FROM public.schema_migrations;" -ForegroundColor Cyan
