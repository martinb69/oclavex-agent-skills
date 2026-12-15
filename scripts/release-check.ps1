# The checks a plugin release passes before its tag goes out. Run it on the commit you are about to tag v<version>:
#
#   pwsh scripts/release-check.ps1 -Version 0.1.0 [-Source <repository>=<clone from>]
#
# It fails when plugin.json names another version, the marketplace doesn't list the plugin, a place that states the
# licence says anything but Apache-2.0, or a sample copy is stale at its pinned SDK commit (scripts/sync-samples.ps1).
param(
    [Parameter(Mandatory)] [string] $Version,
    [string[]] $Source = @()
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$problems = @()

$plugin = Get-Content (Join-Path $root '.claude-plugin/plugin.json') -Raw | ConvertFrom-Json
$marketplace = Get-Content (Join-Path $root '.claude-plugin/marketplace.json') -Raw | ConvertFrom-Json

if ($plugin.version -ne $Version) { $problems += "plugin.json says version $($plugin.version); this release is $Version." }
if (-not ($marketplace.plugins | Where-Object { $_.name -eq $plugin.name -and $_.source -eq './' })) {
    $problems += "marketplace.json does not list the plugin $($plugin.name) at ./."
}
if ($plugin.license -ne 'Apache-2.0') { $problems += "plugin.json says licence $($plugin.license), not Apache-2.0." }
if ((Get-Content (Join-Path $root 'LICENSE') -Raw) -notmatch 'Apache License\s+Version 2\.0') { $problems += 'LICENSE is not the Apache License 2.0.' }
foreach ($skill in Get-ChildItem (Join-Path $root 'skills') -Filter SKILL.md -Recurse) {
    if ((Get-Content $skill.FullName -Raw) -notmatch '(?m)^license: Apache-2\.0\s*$') {
        $problems += "$($skill.Directory.Name)/SKILL.md does not say license: Apache-2.0."
    }
}

$sync = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'sync-samples.ps1'), '-Check')
if ($Source.Count -gt 0) { $sync += @('-Source', ($Source -join ',')) }
& pwsh @sync
if ($LASTEXITCODE -ne 0) { $problems += 'A sample copy is stale (see above).' }
& pwsh -NoProfile -File (Join-Path $root 'tests/sync-samples.tests.ps1')
if ($LASTEXITCODE -ne 0) { $problems += 'tests/sync-samples.tests.ps1 failed.' }

if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "FAIL $_" }
    exit 1
}
Write-Host "RELEASE CHECK GO v$Version"
