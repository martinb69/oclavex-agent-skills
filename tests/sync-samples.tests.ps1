# Proves that scripts/sync-samples.ps1 -Check fails on a stale copy and passes on a fresh one. It builds a throwaway
# SDK repository and a throwaway skills folder, so it needs only git and PowerShell 7.
#
#   pwsh tests/sync-samples.tests.ps1      exits 1 when a case fails
$ErrorActionPreference = 'Stop'
$script = Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts/sync-samples.ps1'
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("sync-samples-test-" + [guid]::NewGuid().ToString('N'))
$failures = @()

function Invoke-Sync([string[]] $Arguments) {
    & pwsh -NoProfile -File $script @Arguments *> (Join-Path $work 'sync.log')
    return $LASTEXITCODE
}

function Assert([bool] $condition, [string] $case) {
    if ($condition) { Write-Host "ok   $case" } else { Write-Host "FAIL $case"; $script:failures += $case }
}

try {
    # An SDK repository with one sample file, pinned at its first commit.
    $sdk = Join-Path $work 'sdk'
    New-Item -ItemType Directory -Force (Join-Path $sdk 'samples') | Out-Null
    git -C $sdk init -q
    git -C $sdk config user.email 'test@example.com'
    git -C $sdk config user.name 'test'
    Set-Content (Join-Path $sdk 'samples/Licensing.cs') "class Licensing { }"
    git -C $sdk add -A
    git -C $sdk commit -q -m 'sample'
    $pinned = (git -C $sdk rev-parse HEAD).Trim()

    # A later SDK commit the pin does not take.
    Set-Content (Join-Path $sdk 'samples/Licensing.cs') "class Licensing { int later; }"
    git -C $sdk commit -q -am 'later'

    $skills = Join-Path $work 'skills'
    New-Item -ItemType Directory -Force $skills | Out-Null
    git -C $skills init -q
    @{
        sources = @(@{
            repository = 'example/sdk'
            commit     = $pinned
            files      = @{ 'samples/Licensing.cs' = 'demo/Licensing.cs' }
        })
    } | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $skills 'samples.json')
    $common = @('-Root', $skills, '-Source', "example/sdk=$sdk")
    $copy = Join-Path $skills 'skills/oclavex-app-integration/code/demo/Licensing.cs'

    Assert ((Invoke-Sync ($common + '-Check')) -ne 0) 'a missing copy fails the check'

    Assert ((Invoke-Sync $common) -eq 0) 'the sync copies the pinned file'
    Assert ((Get-Content $copy -Raw).Trim() -eq 'class Licensing { }') 'the copy is the pinned commit''s file, not a later one'
    Assert ((Invoke-Sync ($common + '-Check')) -eq 0) 'a fresh copy passes the check'

    Set-Content $copy "class Licensing { int edited; }"
    Assert ((Invoke-Sync ($common + '-Check')) -ne 0) 'a stale copy fails the check'
    Assert ("$(Get-Content (Join-Path $work 'sync.log') -Raw)" -match 'demo/Licensing\.cs') 'the failure names the stale copy'
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}

if ($failures.Count -gt 0) { exit 1 }
Write-Host 'all cases passed'
