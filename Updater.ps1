param(
    [ValidateSet('Check', 'Install')][string]$Action,
    [string]$CurrentVersion,
    [string]$TargetVersion
)
$ErrorActionPreference = 'Stop'

$script:OyasumiReleaseApi = 'https://api.github.com/repos/minoric-k/oyasumi-broadcast'
$script:OyasumiUpdateHome = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OyasumiBroadcast'
$script:OyasumiPackageLimit = 16MB

function Read-OyasumiVersion([string]$Value) {
    $part = '(?:0|[1-9][0-9]{0,4})'
    if ($Value -cnotmatch "^($part)\.($part)\.($part)(?:-(dev|preview\.([1-9][0-9]{0,4})))?$") { return }
    $order = [int]::MaxValue
    if ($Matches[4] -eq 'dev') { $order = 0 }
    if ($Matches[4] -like 'preview.*') { $order = [int]$Matches[5] }
    [version]::new([int]$Matches[1], [int]$Matches[2], [int]$Matches[3], $order)
}

function New-OyasumiHttpClient {
    Add-Type -AssemblyName System.Net.Http
    if ([Net.ServicePointManager]::SecurityProtocol -ne [Net.SecurityProtocolType]::SystemDefault) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    }
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $client = New-Object System.Net.Http.HttpClient -ArgumentList $handler
    $client.Timeout = [TimeSpan]::FromSeconds(8)
    $client.MaxResponseContentBufferSize = $script:OyasumiPackageLimit
    $client
}

function Receive-OyasumiResponse($Client, [uri]$Uri, [string]$Accept) {
    $request = New-Object System.Net.Http.HttpRequestMessage -ArgumentList @([System.Net.Http.HttpMethod]::Get, $Uri)
    $request.Headers.UserAgent.ParseAdd('OyasumiBroadcast/1.0')
    $request.Headers.Accept.ParseAdd($Accept)
    try {
        $Client.SendAsync($request).GetAwaiter().GetResult()
    } finally { $request.Dispose() }
}

function Get-OyasumiReleases($Client) {
    $response = Receive-OyasumiResponse $Client "$($script:OyasumiReleaseApi)/releases?per_page=30" 'application/vnd.github+json'
    try {
        if (!$response.IsSuccessStatusCode) { throw "GitHub Releases returned HTTP $([int]$response.StatusCode)." }
        $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    } finally { $response.Dispose() }
}

function Save-OyasumiAsset($Client, [long]$Id, [string]$Path) {
    $response = Receive-OyasumiResponse $Client "$($script:OyasumiReleaseApi)/releases/assets/$Id" 'application/octet-stream'
    try {
        if ([int]$response.StatusCode -eq 302) {
            $url = $response.Headers.Location
            if (!$url -or !$url.IsAbsoluteUri -or $url.Scheme -ne 'https' -or
                $url.Host -notin @('release-assets.githubusercontent.com', 'objects.githubusercontent.com')) {
                throw 'Unexpected GitHub download location.'
            }
            $response.Dispose()
            $response = Receive-OyasumiResponse $Client $url 'application/octet-stream'
        }
        if (!$response.IsSuccessStatusCode) { throw "GitHub download returned HTTP $([int]$response.StatusCode)." }
        $stream = [IO.File]::Create($Path)
        try { [void]$response.Content.CopyToAsync($stream).GetAwaiter().GetResult() } finally { $stream.Dispose() }
    } finally { $response.Dispose() }
}

function Find-OyasumiPackage([string]$Root, [string]$Cache) {
    $baseVersion = (Get-Content -LiteralPath (Join-Path $Root 'VERSION') -Raw).Trim()
    $best = [pscustomobject]@{ Name = $baseVersion; Order = (Read-OyasumiVersion $baseVersion); Directory = $Root }
    if (!$best.Order) { throw 'Invalid installed version.' }

    if (Test-Path -LiteralPath $Cache -PathType Container) {
        foreach ($directory in Get-ChildItem -LiteralPath $Cache -Directory) {
            if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
            $order = Read-OyasumiVersion $directory.Name
            if ($order -and $order -gt $best.Order -and (Test-Path -LiteralPath (Join-Path $directory.FullName '2155.ps1') -PathType Leaf)) {
                $best = [pscustomobject]@{ Name = $directory.Name; Order = $order; Directory = $directory.FullName }
            }
        }
    }
    $best
}

function Install-OyasumiPackage($Client, $Asset, [string]$Version, [string]$Cache) {
    if ($Asset.digest -cnotmatch '^sha256:([a-fA-F0-9]{64})$' -or $Asset.size -le 0 -or
        $Asset.size -gt $script:OyasumiPackageLimit -or $Asset.id -le 0) {
        throw 'The release asset has invalid size or checksum metadata.'
    }
    $expected = $Matches[1]
    $staging = Join-Path $Cache ('.staging-' + [guid]::NewGuid().ToString('N'))
    $zipPath = Join-Path $staging 'download.zip'
    $contents = Join-Path $staging 'contents'
    New-Item -ItemType Directory -Path $staging | Out-Null
    try {
        [void](Save-OyasumiAsset $Client $Asset.id $zipPath)
        if ((Get-Item -LiteralPath $zipPath).Length -ne $Asset.size -or
            (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash -ne $expected) {
            throw 'The release ZIP checksum does not match.'
        }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
        try {
            $entries = @{}
            $total = 0L
            foreach ($entry in $zip.Entries) {
                $total += $entry.Length
                if ($entry.FullName -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$' -or
                    $entry.FullName.EndsWith('.') -or $entries.ContainsKey($entry.FullName) -or $total -gt 32MB) {
                    throw 'Unexpected paths or size in the release ZIP.'
                }
                $entries[$entry.FullName] = $true
            }
            foreach ($file in 'VERSION', '2155.ps1', 'Night2155.cs') {
                if (!$entries.ContainsKey($file)) { throw "Missing $file in the release ZIP." }
            }
        } finally { $zip.Dispose() }

        [IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $contents)
        if ((Get-Content -LiteralPath (Join-Path $contents 'VERSION') -Raw).Trim() -cne $Version) {
            throw 'The release ZIP version does not match its tag.'
        }
        [void][scriptblock]::Create((Get-Content -LiteralPath (Join-Path $contents '2155.ps1') -Raw -Encoding UTF8))
        $destination = Join-Path $Cache $Version
        [IO.Directory]::Move($contents, $destination)
        $destination
    } finally {
        Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Find-OyasumiRelease($Client, [string]$InstalledVersion, [string]$TargetVersion) {
    $best = Read-OyasumiVersion $InstalledVersion
    if (!$best) { throw 'Invalid installed version.' }

    $candidate = $null
    foreach ($release in (Get-OyasumiReleases $Client)) {
        if ($release.draft -or $release.tag_name -cnotmatch '^v(.+)$') { continue }
        $name = $Matches[1]
        $order = Read-OyasumiVersion $name
        if (!$order -or $order -le $best -or $name.EndsWith('-dev') -or
            ($name.Contains('-') -ne $release.prerelease) -or
            (!$InstalledVersion.Contains('-') -and $release.prerelease) -or
            ($TargetVersion -and $name -cne $TargetVersion)) { continue }
        $matchingAssets = @($release.assets | Where-Object { $_.name -ceq "Oyasumi-Broadcast-$name.zip" -and $_.state -eq 'uploaded' })
        if ($matchingAssets.Count -ne 1) { continue }
        $best = $order
        $candidate = [pscustomobject]@{ Version = $name; Asset = $matchingAssets[0] }
    }
    $candidate
}

function Invoke-OyasumiUpdate([string]$InstalledVersion, [string]$TargetVersion, [string]$UpdateHome = $script:OyasumiUpdateHome) {
    $client = New-OyasumiHttpClient
    try {
        $candidate = Find-OyasumiRelease $client $InstalledVersion $TargetVersion
        if (!$TargetVersion) {
            if ($candidate) { $candidate.Version }
            return
        }
        if (!$candidate) { throw 'The selected update is no longer available.' }

        $cache = Join-Path $UpdateHome 'versions'
        $mutex = New-Object System.Threading.Mutex -ArgumentList @($false, 'Local\OyasumiBroadcast-Update')
        $locked = $false
        try {
            try { $locked = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked = $true }
            if (!$locked) { throw 'Another update is already in progress.' }
            $destination = Join-Path $cache $candidate.Version
            if (!(Test-Path -LiteralPath (Join-Path $destination '2155.ps1') -PathType Leaf)) {
                New-Item -ItemType Directory -Path $cache -Force | Out-Null
                [void](Install-OyasumiPackage $client $candidate.Asset $candidate.Version $cache)
            }
            $candidate.Version
        } finally {
            if ($locked) { $mutex.ReleaseMutex() }
            $mutex.Dispose()
        }
    } finally { $client.Dispose() }
}

if ($Action) {
    try {
        if ($Action -eq 'Install' -and !(Read-OyasumiVersion $TargetVersion)) { throw 'Invalid update version.' }
        Invoke-OyasumiUpdate $CurrentVersion $TargetVersion
    } catch {
        # Keep network URLs and response headers out of development logs.
        [Console]::Error.WriteLine('Could not check or install the update.')
        exit 1
    }
}
