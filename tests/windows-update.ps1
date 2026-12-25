param([switch]$Live)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $repo 'Updater.ps1')

$buildVersion = (Get-Content -LiteralPath (Join-Path $repo 'VERSION') -Raw).Trim()
$testRoot = Join-Path $env:RUNNER_TEMP "Oyasumi Update $([guid]::NewGuid())"
$baseline = Join-Path $testRoot 'baseline'
$updateHome = Join-Path $testRoot 'profile'
$cache = Join-Path $updateHome 'versions'
New-Item -ItemType Directory -Path $baseline, $updateHome | Out-Null
Set-Content -LiteralPath (Join-Path $baseline 'VERSION') -Value '0.3.0-preview.11'

if ((Find-OyasumiPackage $baseline $cache).Directory -ne $baseline) { throw 'Baseline did not load' }
if ((Read-OyasumiVersion '0.3.0-preview.10') -le (Read-OyasumiVersion '0.3.0-preview.9') -or
    (Read-OyasumiVersion '0.3.0') -le (Read-OyasumiVersion '0.3.0-preview.10')) {
    throw 'Incorrect prerelease ordering'
}

if ($Live) {
    $offer = & (Join-Path $repo 'Updater.ps1') -Action Check -CurrentVersion '0.3.0-preview.11'
    if ($offer -cne $buildVersion) { throw 'Wrong version offered by public GitHub Releases' }
    if ((Invoke-OyasumiUpdate '0.3.0-preview.11' $offer $updateHome) -cne $buildVersion) {
        throw 'No matching update was downloaded without credentials'
    }
    if ((Find-OyasumiPackage $baseline $cache).Name -cne $buildVersion) {
        throw 'Downloaded version was not recognized by the launcher'
    }
    Write-Host "Public GitHub release $buildVersion offered, downloaded and verified without credentials."
    return
}

$script:fixtureZip = Join-Path $repo "bin/Oyasumi-Broadcast-$buildVersion.zip"
$script:fixtureAsset = [pscustomobject]@{
    id = 1
    size = (Get-Item -LiteralPath $script:fixtureZip).Length
    digest = 'sha256:' + (Get-FileHash -LiteralPath $script:fixtureZip -Algorithm SHA256).Hash
    name = "Oyasumi-Broadcast-$buildVersion.zip"
    state = 'uploaded'
}
$script:fixtureRelease = [pscustomobject]@{
    draft = $false
    prerelease = $true
    tag_name = "v$buildVersion"
    assets = @($script:fixtureAsset)
}
$script:downloadCount = 0
function Get-OyasumiReleases($Client) { $script:fixtureRelease }
function Save-OyasumiAsset($Client, $Id, $Path) {
    $script:downloadCount++
    Copy-Item -LiteralPath $script:fixtureZip -Destination $Path
    Write-Output 'This output must not reach the application launcher.'
}

if ((Invoke-OyasumiUpdate '0.3.0-preview.11' '' $updateHome) -cne $buildVersion -or $script:downloadCount -ne 0) {
    throw 'Checking for an update should only offer it'
}
if (Invoke-OyasumiUpdate $buildVersion '' $updateHome) { throw 'The installed version was offered again' }
$validDigest = $script:fixtureAsset.digest
$script:fixtureAsset.digest = 'sha256:' + ('0' * 64)
$blocked = $false
try { [void](Invoke-OyasumiUpdate '0.3.0-preview.11' $buildVersion $updateHome) } catch { $blocked = $true }
if (!$blocked -or (Find-OyasumiPackage $baseline $cache).Directory -ne $baseline) {
    throw 'A mismatched checksum was installed'
}
$script:fixtureAsset.digest = $validDigest
if ((Invoke-OyasumiUpdate '0.3.0-preview.11' $buildVersion $updateHome) -cne $buildVersion) {
    throw 'The validated release was not installed'
}
$app = Find-OyasumiPackage $baseline $cache
if ($app.Name -cne $buildVersion -or $script:downloadCount -ne 2) { throw 'Wrong installed version' }
Write-Host 'Update offer, explicit install, checksum and offline startup checks passed.'
