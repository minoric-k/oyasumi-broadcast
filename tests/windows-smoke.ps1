# Run on a disposable Windows runner with a desktop session.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$version = (Get-Content (Join-Path $repo 'VERSION') -Raw).Trim()
$archive = Join-Path $repo "bin/Oyasumi-Broadcast-$version.zip"
$testRoot = Join-Path $env:RUNNER_TEMP "Oyasumi Broadcast $([guid]::NewGuid())"
Expand-Archive -LiteralPath $archive -DestinationPath $testRoot
Add-Type -AssemblyName System.Drawing
$iconPath = Join-Path $testRoot 'OyasumiBear.ico'
$bearIcon = New-Object System.Drawing.Icon -ArgumentList $iconPath
try {
    if ($bearIcon.Width -le 0) { throw 'Invalid packaged mascot icon' }
} finally { $bearIcon.Dispose() }
$app = Join-Path $testRoot '2155.ps1'
$powershell = Join-Path $PSHOME 'powershell.exe'
$appArgs = @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $app + '"'))
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Startup')) '2155.lnk'

function Invoke-StartupOperation([string]$Operation) {
    $process = Start-Process -FilePath $powershell -ArgumentList ($appArgs + $Operation) -PassThru
    try {
        if (!$process.WaitForExit(15000)) { throw "$Operation timed out" }
        if ($process.ExitCode -ne 0) { throw "$Operation exited with $($process.ExitCode)" }
    } finally {
        if (!$process.HasExited) { $process.Kill() }
        $process.Dispose()
    }
}

if (Test-Path -LiteralPath $shortcutPath) {
    throw 'The test requires an unused startup shortcut path.'
}
try {
    Invoke-StartupOperation -Operation '-InstallStartup'
    if (!(Test-Path -LiteralPath $shortcutPath -PathType Leaf)) { throw 'Startup shortcut missing' }
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($shortcutPath)
    if ($shortcut.TargetPath -ne $powershell -or $shortcut.WorkingDirectory -ne $testRoot -or
        !$shortcut.Arguments.EndsWith(('-File "' + $app + '"')) -or
        $shortcut.IconLocation -ne "$iconPath,0") {
        throw 'Startup shortcut does not launch the packaged script'
    }
} finally {
    if (Test-Path -LiteralPath $shortcutPath) {
        Invoke-StartupOperation -Operation '-RemoveStartup'
    }
}
if (Test-Path -LiteralPath $shortcutPath) { throw 'Startup shortcut was not removed' }
Write-Host 'Startup shortcut installed and removed successfully.'

Add-Type -Path (Join-Path $PSScriptRoot 'WindowsPreview.cs')
[void][WindowsPreview]::SetProcessDPIAware()
Add-Type -AssemblyName System.Windows.Forms
function Test-PackagedPreview([string]$Character, [string]$Mode) {
    $preview = Start-Process -FilePath $powershell -WindowStyle Hidden -PassThru `
        -ArgumentList ($appArgs + @('-Preview', $Mode, '-PreviewCharacter', $Character, '-Silent'))
    try {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $windows = @()
        $screens = [Windows.Forms.Screen]::AllScreens
        while ($timer.Elapsed.TotalSeconds -lt 25 -and !$preview.HasExited) {
            $windows = @([WindowsPreview]::FindAll($preview.Id, $Mode))
            if ($windows.Count -eq $screens.Count) { break }
            Start-Sleep -Milliseconds 100
        }
        if ($windows.Count -ne $screens.Count) {
            throw "Preview $Character / $Mode did not show one window per screen"
        }
        foreach ($screen in $screens) {
            $bounds = $screen.Bounds
            if (!($windows | Where-Object { [WindowsPreview]::MatchesBounds($_, $bounds.Left, $bounds.Top, $bounds.Right, $bounds.Bottom) })) {
                throw "Preview $Character / $Mode does not cover $($screen.DeviceName)"
            }
        }

        # Measure a full warning story, which has two mascots and the fastest frames.
        if ($Character -eq 'Bear' -and $Mode -eq 'Overdue') {
            $preview.Refresh()
            $cpuStart = $preview.TotalProcessorTime
            $workingSet = $preview.WorkingSet64
            $sample = [Diagnostics.Stopwatch]::StartNew()
            while ($sample.ElapsedMilliseconds -lt 8500 -and !$preview.HasExited) {
                Start-Sleep -Milliseconds 250
                $preview.Refresh()
                $workingSet = [Math]::Max($workingSet, $preview.WorkingSet64)
            }
            if ($preview.HasExited) { throw 'The warning should hold the bedtime scene after the story' }
            $cpuPercent = ($preview.TotalProcessorTime - $cpuStart).TotalMilliseconds * 100 / $sample.ElapsedMilliseconds
            Write-Host ("WARNING PERFORMANCE: {0:N2}% of one logical core, {1:N1} MiB peak sampled working set over {2:N1}s on {3} screen(s)." -f `
                $cpuPercent, ($workingSet / 1MB), $sample.Elapsed.TotalSeconds, $screens.Count)
        }
        [WindowsPreview]::PressEscape($windows[$windows.Count - 1])
        if (!$preview.WaitForExit(5000)) { throw "Preview $Character / $Mode did not close with Escape" }
        if ($preview.ExitCode -ne 0) { throw "Preview $Character / $Mode exited with $($preview.ExitCode)" }
        Write-Host "Preview $Character / $Mode covered $($screens.Count) screen(s) and closed with Escape."
    } finally {
        if (!$preview.HasExited) { $preview.Kill() }
        $preview.Dispose()
    }
}

foreach ($character in 'Bear', 'Cat', 'Chick') {
    foreach ($mode in '2155', '2200', 'Overdue') {
        Test-PackagedPreview -Character $character -Mode $mode
    }
}

# Exercise the resident launcher and the command it uses for a background check.
# The replacement script lives only in the disposable test folder.
$checkFile = Join-Path $testRoot 'update-check-arguments.txt'
@'
param([string]$Action, [string]$CurrentVersion)
Set-Content -LiteralPath (Join-Path $PSScriptRoot 'update-check-arguments.txt') -Value "$Action $CurrentVersion"
'@ | Set-Content -LiteralPath (Join-Path $testRoot 'Updater.ps1') -Encoding ASCII

function Test-Resident([bool]$ExpectStartup) {
    if (Test-Path -LiteralPath $checkFile) { Remove-Item -LiteralPath $checkFile }
    $resident = Start-Process -FilePath $powershell -WindowStyle Hidden -PassThru `
        -ArgumentList ($appArgs + @('-Silent', '-SkipUpdate'))
    try {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $received = $null
        while ($timer.Elapsed.TotalSeconds -lt 25 -and !$resident.HasExited) {
            if (Test-Path -LiteralPath $checkFile -PathType Leaf) {
                $received = Get-Content -LiteralPath $checkFile -Raw -ErrorAction SilentlyContinue
                if ($received -and $received.Trim() -ceq "Check $version") { break }
            }
            foreach ($mode in '2155', '2200', 'Overdue') {
                $window = [WindowsPreview]::Find($resident.Id, $mode)
                if ($window -ne [IntPtr]::Zero) { [WindowsPreview]::PressEscape($window) }
            }
            Start-Sleep -Milliseconds 100
        }
        if (!$received -or $received.Trim() -cne "Check $version") {
            throw 'The resident process did not launch its background update check'
        }
        if ((Test-Path -LiteralPath $shortcutPath -PathType Leaf) -ne $ExpectStartup) {
            throw 'The resident process did not honor the expected sign-in startup choice'
        }
        if ($ExpectStartup) {
            $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcutPath)
            if ($shortcut.TargetPath -ne $powershell -or $shortcut.WorkingDirectory -ne $testRoot -or
                !$shortcut.Arguments.EndsWith(('-File "' + $app + '"'))) {
                throw 'The default startup shortcut is not usable'
            }
        }
    } finally {
        if (!$resident.HasExited) { $resident.Kill() }
        $resident.WaitForExit()
        $resident.Dispose()
    }
}

$disabled = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OyasumiBroadcast/startup-disabled'
try {
    if (!(Test-Path -LiteralPath $disabled -PathType Leaf)) { throw 'The opt-out was not saved' }
    Test-Resident $false
    Remove-Item -LiteralPath $disabled
    Test-Resident $true
    Write-Host 'Resident startup honors saved opt-out and registers at sign-in by default.'
} finally {
    if (Test-Path -LiteralPath $shortcutPath) { Invoke-StartupOperation -Operation '-RemoveStartup' }
    if (Test-Path -LiteralPath $disabled) { Remove-Item -LiteralPath $disabled }
}
