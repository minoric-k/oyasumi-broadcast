param([switch]$Configure, [switch]$Disable)
$ErrorActionPreference = 'Stop'

$script:OyasumiReleaseApi = 'https://api.github.com/repos/minoric-k/oyasumi-broadcast'
$script:OyasumiUpdateHome = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OyasumiBroadcast'
$script:OyasumiTokenFile = Join-Path $script:OyasumiUpdateHome 'update-credential.txt'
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

function Receive-OyasumiResponse($Client, [uri]$Uri, [string]$Accept, [Security.SecureString]$Token) {
    $request = New-Object System.Net.Http.HttpRequestMessage -ArgumentList @([System.Net.Http.HttpMethod]::Get, $Uri)
    $request.Headers.UserAgent.ParseAdd('OyasumiBroadcast/1.0')
    $request.Headers.Accept.ParseAdd($Accept)
    $tokenPointer = [IntPtr]::Zero
    try {
        if ($Token -and $Token.Length -gt 0 -and $Uri.Host -eq 'api.github.com') {
            $tokenPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Token)
            $request.Headers.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new(
                'Bearer', [Runtime.InteropServices.Marshal]::PtrToStringBSTR($tokenPointer))
        }
        $Client.SendAsync($request).GetAwaiter().GetResult()
    } finally {
        if ($tokenPointer -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($tokenPointer) }
        $request.Dispose()
    }
}

function Get-OyasumiReleases($Client, [Security.SecureString]$Token) {
    $response = Receive-OyasumiResponse $Client "$($script:OyasumiReleaseApi)/releases?per_page=30" 'application/vnd.github+json' $Token
    try {
        if (!$response.IsSuccessStatusCode) { throw "GitHub Releases returned HTTP $([int]$response.StatusCode)." }
        $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    } finally { $response.Dispose() }
}

function Save-OyasumiAsset($Client, [Security.SecureString]$Token, [long]$Id, [string]$Path) {
    $response = Receive-OyasumiResponse $Client "$($script:OyasumiReleaseApi)/releases/assets/$Id" 'application/octet-stream' $Token
    try {
        if ([int]$response.StatusCode -eq 302) {
            $url = $response.Headers.Location
            if (!$url -or !$url.IsAbsoluteUri -or $url.Scheme -ne 'https' -or
                $url.Host -notin @('release-assets.githubusercontent.com', 'objects.githubusercontent.com')) {
                throw 'Unexpected GitHub download location.'
            }
            $response.Dispose()
            $response = Receive-OyasumiResponse $Client $url 'application/octet-stream' $null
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

function Install-OyasumiPackage($Client, [Security.SecureString]$Token, $Asset, [string]$Version, [string]$Cache) {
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
        [void](Save-OyasumiAsset $Client $Token $Asset.id $zipPath)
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

function Resolve-OyasumiApp([string]$Root, [string]$UpdateHome = $script:OyasumiUpdateHome) {
    $tokenFile = Join-Path $UpdateHome 'update-credential.txt'
    $cache = Join-Path $UpdateHome 'versions'
    $installed = Find-OyasumiPackage $Root $cache
    if (!(Test-Path -LiteralPath $tokenFile -PathType Leaf)) { return $installed.Directory }
    $mutex = New-Object System.Threading.Mutex -ArgumentList @($false, 'Local\OyasumiBroadcast-Update')
    $locked = $false
    $client = $null
    $token = $null
    try {
        try { $locked = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked = $true }
        if (!$locked) { return $installed.Directory }
        $installed = Find-OyasumiPackage $Root $cache
        $tokenText = (Get-Content -LiteralPath $tokenFile -Raw).Trim()
        if ($tokenText -cne 'public') { $token = ConvertTo-SecureString $tokenText }
        $client = New-OyasumiHttpClient
        $best = $installed.Order
        $asset = $null
        foreach ($release in (Get-OyasumiReleases $client $token)) {
            if ($release.draft -or $release.tag_name -cnotmatch '^v(.+)$') { continue }
            $name = $Matches[1]
            $order = Read-OyasumiVersion $name
            if (!$order -or $order -le $best -or $name.EndsWith('-dev') -or
                ($name.Contains('-') -ne $release.prerelease) -or
                (!$installed.Name.Contains('-') -and $release.prerelease)) { continue }
            $matchesAsset = @($release.assets | Where-Object { $_.name -ceq "Oyasumi-Broadcast-$name.zip" -and $_.state -eq 'uploaded' })
            if ($matchesAsset.Count -ne 1) { continue }
            $best = $order
            $version = $name
            $asset = $matchesAsset[0]
        }
        if ($asset) {
            New-Item -ItemType Directory -Path $cache -Force | Out-Null
            return (Install-OyasumiPackage $client $token $asset $version $cache)
        }
    } catch {
        # Avoid logging credentials or temporary download URLs from the HTTP client.
        Add-Content -LiteralPath (Join-Path $UpdateHome 'update.log') -Value "$(Get-Date -Format s) Update check failed. Keeping $($installed.Name)." -ErrorAction SilentlyContinue
    } finally {
        if ($token) { $token.Dispose() }
        if ($client) { $client.Dispose() }
        if ($locked) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
    $installed.Directory
}

if ($Disable) {
    if (Test-Path -LiteralPath $script:OyasumiTokenFile -PathType Leaf) {
        Remove-Item -LiteralPath $script:OyasumiTokenFile -Force
    }
    Write-Host 'Automatic update checks are disabled for this Windows account.'
    return
}

if ($Configure) {
    Write-Host 'Use a GitHub fine-grained token for minoric-k/oyasumi-broadcast with Contents: Read-only.'
    Write-Host 'Paste it only into this Windows prompt. Leave blank only for a public repository.'
    $token = Read-Host 'GitHub token' -AsSecureString
    $client = New-OyasumiHttpClient
    try {
        Get-OyasumiReleases $client $token | Out-Null
        New-Item -ItemType Directory -Path $script:OyasumiUpdateHome -Force | Out-Null
        $temporary = Join-Path $script:OyasumiUpdateHome ('.credential-' + [guid]::NewGuid().ToString('N'))
        try {
            $encrypted = if ($token.Length -gt 0) { ConvertFrom-SecureString $token } else { 'public' }
            Set-Content -LiteralPath $temporary -Value $encrypted -Encoding ASCII
            if ([IO.File]::Exists($script:OyasumiTokenFile)) {
                [IO.File]::Replace($temporary, $script:OyasumiTokenFile, $null)
            } else {
                [IO.File]::Move($temporary, $script:OyasumiTokenFile)
            }
        } finally {
            if ([IO.File]::Exists($temporary)) { Remove-Item -LiteralPath $temporary -Force }
        }
        Write-Host 'Automatic updates enabled for this Windows account.'
    } catch {
        Write-Host 'Could not enable updates. Verify the connection and the token permissions, then try again.'
        exit 1
    } finally {
        $token.Dispose()
        $client.Dispose()
    }
}
