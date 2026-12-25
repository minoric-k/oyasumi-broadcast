param(
    [switch]$InstallStartup,
    [switch]$RemoveStartup,
    [switch]$Silent,
    [switch]$SkipUpdate,
    [ValidateSet('2155','2200','Overdue')][string]$Preview,
    [ValidateSet('Bear','Cat','Chick')][string]$PreviewCharacter
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Startup')) '2155.lnk'
$profilePath = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OyasumiBroadcast'
$startupDisabled = Join-Path $profilePath 'startup-disabled'

function Set-UserStartup([bool]$Enabled) {
    $shortcut = $null
    if ($Enabled -or (Test-Path -LiteralPath $shortcutPath)) {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($shortcutPath)
        if ((Test-Path -LiteralPath $shortcutPath) -and
            ((Split-Path -Leaf $shortcut.TargetPath) -ne 'powershell.exe' -or
             $shortcut.Arguments -notmatch '-File "[^"]+\\2155\.ps1"$')) {
            throw 'The startup shortcut name is already used by another application.'
        }
    }
    if ($Enabled) {
        $shortcut.TargetPath = Join-Path $PSHOME 'powershell.exe'
        $shortcut.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + (Join-Path $root '2155.ps1') + '"'
        $shortcut.WorkingDirectory = $root
        $iconPath = Join-Path $root 'OyasumiBear.ico'
        if (Test-Path -LiteralPath $iconPath -PathType Leaf) { $shortcut.IconLocation = "$iconPath,0" }
        $shortcut.WindowStyle = 7
        $shortcut.Save()
        if (Test-Path -LiteralPath $startupDisabled) { Remove-Item -LiteralPath $startupDisabled -ErrorAction Stop }
        return
    }

    New-Item -ItemType Directory -Path $profilePath -Force | Out-Null
    $wasDisabled = Test-Path -LiteralPath $startupDisabled
    Set-Content -LiteralPath $startupDisabled -Value 'disabled' -Encoding ASCII
    try {
        if (Test-Path -LiteralPath $shortcutPath) { Remove-Item -LiteralPath $shortcutPath -ErrorAction Stop }
    } catch {
        if (!$wasDisabled) { Remove-Item -LiteralPath $startupDisabled -ErrorAction SilentlyContinue }
        throw
    }
}

try {
    if ($PreviewCharacter -and !$Preview) { throw 'PreviewCharacter requires Preview.' }
    if (($InstallStartup -and $RemoveStartup) -or ($Preview -and ($InstallStartup -or $RemoveStartup))) {
        throw 'Specify only one operation: InstallStartup, RemoveStartup, or Preview.'
    }
    if ($InstallStartup) {
        Set-UserStartup $true
        Write-Host 'Startup shortcut installed.'
        exit 0
    }
    if ($RemoveStartup) {
        Set-UserStartup $false
        Write-Host 'Startup shortcut removed. Exit the running app from its tray icon.'
        exit 0
    }
    if (!$Preview -and !$SkipUpdate) {
        try {
            . (Join-Path $root 'Updater.ps1')
            $appRoot = (Find-OyasumiPackage $root (Join-Path $script:OyasumiUpdateHome 'versions')).Directory
            if ($appRoot -isnot [string] -or !$appRoot) { $appRoot = $root }
        } catch {
            $appRoot = $root
        }
        if ($appRoot -ne $root) {
            & (Join-Path $appRoot '2155.ps1') -Silent:$Silent -SkipUpdate
            exit $LASTEXITCODE
        }
    }
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    $sources = @('Night2155.cs','ScheduleSettings.cs','ScheduleDialog.cs','ScheduleTheme.cs','BroadcastQueue.cs','MascotArt.cs','BroadcastAnimation.cs','BroadcastSceneArt.cs','FuriganaText.cs') | ForEach-Object { Join-Path $root $_ }
    Add-Type -Path $sources -ReferencedAssemblies 'System.Windows.Forms.dll','System.Drawing.dll','System.dll'
    $previewMode = 0
    if ($Preview -eq 'Overdue') { $previewMode = 3 }
    elseif ($Preview) { $previewMode = [int]$Preview }
    $appVersion = (Get-Content -LiteralPath (Join-Path $root 'VERSION') -Raw).Trim()
    $launchAtSignIn = !(Test-Path -LiteralPath $startupDisabled)
    $configureStartup = [Action[bool]] { param($enabled) Set-UserStartup $enabled }
    $characterOverride = $null
    if ($PreviewCharacter) { $characterOverride = [Night2155.MascotCharacter]$PreviewCharacter }
    [Night2155.Program]::Run((-not $Silent.IsPresent), $previewMode, $appVersion, $root, $launchAtSignIn, $configureStartup, $characterOverride)
} catch {
    $log = Join-Path $env:TEMP '2155-error.log'
    $_ | Out-String | Set-Content -LiteralPath $log -Encoding UTF8
    try { Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.MessageBox]::Show("2155 could not start. See: $log`n$($_.Exception.Message)", '2155') | Out-Null } catch { Write-Error $_ }
    exit 1
}
