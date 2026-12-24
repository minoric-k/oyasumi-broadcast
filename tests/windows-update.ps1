param([switch]$Live)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $repo 'Updater.ps1')

$buildVersion = (Get-Content -LiteralPath (Join-Path $repo 'VERSION') -Raw).Trim()
$testRoot = Join-Path $env:RUNNER_TEMP "Oyasumi Update $([guid]::NewGuid())"
$baseline = Join-Path $testRoot 'baseline'
$updateHome = Join-Path $testRoot 'profile'
New-Item -ItemType Directory -Path $baseline, $updateHome | Out-Null
Set-Content -LiteralPath (Join-Path $baseline 'VERSION') -Value '0.3.0-dev'
$credentialFile = Join-Path $updateHome 'update-credential.txt'

if ((Resolve-OyasumiApp $baseline $updateHome) -ne $baseline) { throw 'Updates must be opt-in' }
if ((Read-OyasumiVersion '0.3.0-preview.10') -le (Read-OyasumiVersion '0.3.0-preview.2') -or
    (Read-OyasumiVersion '0.3.0') -le (Read-OyasumiVersion '0.3.0-preview.10')) {
    throw 'Incorrect prerelease ordering'
}

if ($Live) {
    if (!$env:OYASUMI_TEST_TOKEN) { throw 'Missing the read-only workflow token' }
    $token = ConvertTo-SecureString $env:OYASUMI_TEST_TOKEN -AsPlainText -Force
    try {
        ConvertFrom-SecureString $token | Set-Content -LiteralPath $credentialFile -Encoding ASCII
    } finally { $token.Dispose() }
    $app = Resolve-OyasumiApp $baseline $updateHome
    if ($app -isnot [string] -or !$app -or $app -eq $baseline) {
        throw 'The live update did not return a path to the installed version.'
    }
    if ((Get-Content -LiteralPath (Join-Path $app 'VERSION') -Raw).Trim() -cne $buildVersion) {
        throw 'Downloaded an unexpected version from GitHub Releases'
    }
    Write-Host "Private GitHub release $buildVersion downloaded and verified."
    return
}

Set-Content -LiteralPath $credentialFile -Value 'public' -Encoding ASCII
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
$script:offlineTest = $false
$script:downloadCount = 0

function Get-OyasumiReleases($Client, $Token) {
    if ($script:offlineTest) { throw 'Simulated loss of connection' }
    $script:fixtureRelease
}
function Save-OyasumiAsset($Client, $Token, $Id, $Path) {
    $script:downloadCount++
    Copy-Item -LiteralPath $script:fixtureZip -Destination $Path
    Write-Output 'This output must not reach the application launcher.'
}

$validDigest = $script:fixtureAsset.digest
$script:fixtureAsset.digest = 'sha256:' + ('0' * 64)
if ((Resolve-OyasumiApp $baseline $updateHome) -ne $baseline) { throw 'A mismatched checksum was installed' }
$script:fixtureAsset.digest = $validDigest
$app = Resolve-OyasumiApp $baseline $updateHome
if ($app -ne (Join-Path $updateHome "versions/$buildVersion")) { throw 'The validated release was not installed' }
if ((Get-Content -LiteralPath (Join-Path $app 'VERSION') -Raw).Trim() -cne $buildVersion) { throw 'Wrong installed version' }
if ((Resolve-OyasumiApp $baseline $updateHome) -ne $app -or $script:downloadCount -ne 2) {
    throw 'An installed version was downloaded again'
}

$script:offlineTest = $true
if ((Resolve-OyasumiApp $baseline $updateHome) -ne $app) { throw 'Offline startup did not keep the installed version' }
Remove-Item -LiteralPath $credentialFile
if ((Resolve-OyasumiApp $baseline $updateHome) -ne $app) { throw 'Disabling updates discarded the installed version' }
Write-Host 'Update selection, checksum, offline fallback and disable checks passed.'
