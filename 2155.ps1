param(
    [switch]$InstallStartup,
    [switch]$RemoveStartup,
    [switch]$Silent,
    [switch]$SkipUpdate,
    [ValidateSet('2155','2200')][string]$Preview
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Startup')) '2155.lnk'
try {
    if (($InstallStartup -and $RemoveStartup) -or ($Preview -and ($InstallStartup -or $RemoveStartup))) {
        throw 'Specify only one operation: InstallStartup, RemoveStartup, or Preview.'
    }
    if ($InstallStartup) {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($shortcutPath)
        $shortcut.TargetPath = Join-Path $PSHOME 'powershell.exe'
        $shortcut.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + (Join-Path $root '2155.ps1') + '"'
        $shortcut.WorkingDirectory = $root
        $shortcut.WindowStyle = 7
        $shortcut.Save()
        Write-Host 'Startup shortcut installed.'
        exit 0
    }
    if ($RemoveStartup) {
        if (Test-Path -LiteralPath $shortcutPath) { Remove-Item -LiteralPath $shortcutPath }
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
    $source = Get-Content -LiteralPath (Join-Path $root 'Night2155.cs') -Raw -Encoding UTF8
    Add-Type -TypeDefinition $source -Language CSharp -ReferencedAssemblies 'System.Windows.Forms.dll','System.Drawing.dll','System.dll'
    $previewMode = 0
    if ($Preview) { $previewMode = [int]$Preview }
    $appVersion = (Get-Content -LiteralPath (Join-Path $root 'VERSION') -Raw).Trim()
    [Night2155.Program]::Run((-not $Silent.IsPresent), $previewMode, $appVersion, $root)
} catch {
    $log = Join-Path $env:TEMP '2155-error.log'
    $_ | Out-String | Set-Content -LiteralPath $log -Encoding UTF8
    try { Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.MessageBox]::Show("2155 could not start. See: $log`n$($_.Exception.Message)", '2155') | Out-Null } catch { Write-Error $_ }
    exit 1
}
