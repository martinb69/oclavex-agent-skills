# Copies the SDK samples' licensing files into the oclavex-app-integration skill, so the skill has them without
# network access: an installed Claude Code plugin, or a skill folder copied into another agent, gets only its own
# folder. samples.json names each SDK repository, the commit the copies come from, and which file goes where.
#
#   pwsh scripts/sync-samples.ps1           copies the files from each pinned commit
#   pwsh scripts/sync-samples.ps1 -Check    fails when a copy differs from its file at the pinned commit
#
# To take a newer sample, move the SDK's commit in samples.json and run the script. -Source maps a repository to
# another place to clone it from, such as a local checkout: -Source martinb69/monetizeit-dotnet=C:/Repos/sdk.
# Without it, the script clones https://github.com/<repository>.git, which needs read access to that repository.
param(
    [switch] $Check,
    [string] $Root = (Split-Path -Parent $PSScriptRoot),
    [string[]] $Source = @()
)

$ErrorActionPreference = 'Stop'
$config = Get-Content (Join-Path $Root 'samples.json') -Raw | ConvertFrom-Json
$target = Join-Path $Root 'skills/oclavex-app-integration/code'
$overrides = @{}
foreach ($pair in ($Source | ForEach-Object { $_ -split ',' } | Where-Object { $_ })) {
    $name, $location = $pair -split '=', 2
    $overrides[$name] = $location
}

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("oclavex-skill-samples-" + [guid]::NewGuid().ToString('N'))
$stale = @()
try {
    foreach ($sdk in $config.sources) {
        $from = if ($overrides.ContainsKey($sdk.repository)) { $overrides[$sdk.repository] } else { "https://github.com/$($sdk.repository).git" }
        $clone = Join-Path $work ($sdk.repository -replace '[^A-Za-z0-9.-]', '_')
        git clone --quiet --no-checkout --filter=blob:none $from $clone 2>$null
        if ($LASTEXITCODE -ne 0) { throw "Could not clone $($sdk.repository) from $from." }
        git -C $clone cat-file -e "$($sdk.commit)^{commit}" 2>$null
        if ($LASTEXITCODE -ne 0) { throw "$($sdk.repository) has no commit $($sdk.commit); fix samples.json." }

        foreach ($file in $sdk.files.PSObject.Properties) {
            $destination = Join-Path $target $file.Value
            $pinnedBlob = (git -C $clone rev-parse --verify --quiet "$($sdk.commit):$($file.Name)")
            if (-not $pinnedBlob) { throw "$($file.Name) is not in $($sdk.repository) at $($sdk.commit); fix samples.json." }

            if ($Check) {
                # hash-object applies this repository's line-ending rules, so a CRLF checkout of an LF file still matches.
                $copyBlob = if (Test-Path $destination) { (git -C $Root hash-object -- $destination).Trim() } else { $null }
                if ($copyBlob -ne $pinnedBlob.Trim()) { $stale += $file.Value }
                continue
            }

            git -C $clone checkout --quiet $sdk.commit -- $file.Name
            if ($LASTEXITCODE -ne 0) { throw "Could not read $($file.Name) at $($sdk.commit)." }
            New-Item -ItemType Directory -Force (Split-Path -Parent $destination) | Out-Null
            Copy-Item (Join-Path $clone $file.Name) $destination -Force
        }
    }
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}

if ($stale.Count -gt 0) {
    Write-Error "These copies differ from their samples at the pinned commits; run pwsh scripts/sync-samples.ps1: $($stale -join ', ')"
}
