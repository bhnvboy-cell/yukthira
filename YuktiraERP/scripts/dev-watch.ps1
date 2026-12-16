# dev-watch.ps1 - Auto build + test on file changes (local development loop).
#
# Usage:
#   .\scripts\dev-watch.ps1            # watch src/ and rebuild+retest on change
#   .\scripts\dev-watch.ps1 -Once      # run one build+test and exit (used by CI/agents)
#
# The repository CI (.github/workflows/ci.yml) already builds and tests on every
# push/PR; this script gives the same feedback locally while editing.
param(
    [switch]$Once,
    [int]$DebounceSeconds = 3
)

$root = Split-Path -Parent $PSScriptRoot
$sln = Join-Path $root 'YuktiraERP.sln'
$testProject = Join-Path $root 'src\YuktiraERP.Tests\YuktiraERP.Tests.csproj'
$srcDir = Join-Path $root 'src'

function Invoke-Verify {
    Write-Host "[watch] $(Get-Date -Format 'HH:mm:ss') build + test" -ForegroundColor Cyan
    dotnet build $sln -c Debug --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        Write-Host '[watch] build FAILED' -ForegroundColor Red
        return $false
    }
    dotnet test $testProject -c Debug --nologo
    $ok = $LASTEXITCODE -eq 0
    if ($ok) { Write-Host '[watch] all green' -ForegroundColor Green }
    else { Write-Host '[watch] tests FAILED' -ForegroundColor Red }
    return $ok
}

function Get-SourceStamp {
    Get-ChildItem $srcDir -Recurse -Include *.cs, *.cshtml, *.json -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
        Sort-Object FullName |
        ForEach-Object { "$($_.FullName):$($_.LastWriteTimeUtc.Ticks)" } |
        Out-String
}

$ok = Invoke-Verify
if ($Once) { exit $(if ($ok) { 0 } else { 1 }) }

Write-Host "[watch] watching $srcDir for changes (Ctrl+C to stop)..." -ForegroundColor Yellow
$last = Get-SourceStamp
while ($true) {
    Start-Sleep -Seconds 2
    $now = Get-SourceStamp
    if ($now -ne $last) {
        Start-Sleep -Seconds $DebounceSeconds
        $last = Get-SourceStamp
        Invoke-Verify | Out-Null
    }
}
