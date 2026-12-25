# Run in a fresh Windows PowerShell 5.1 process.
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
$version = (Get-Content VERSION -Raw).Trim()
if ($version -notmatch '^\d+\.\d+(\.\d+)?(-dev|-preview\.[1-9]\d*)?$') { throw 'Invalid VERSION' }
$files = @('2155.ps1','Night2155.cs','Start.cmd','Test-2155.cmd','Test-2200.cmd',
           'Updater.ps1','ScheduleSettings.cs','ScheduleDialog.cs','ScheduleTheme.cs','BroadcastQueue.cs','MascotArt.cs','BroadcastAnimation.cs','BroadcastSceneArt.cs','FuriganaText.cs',
           'InstallStartup.cmd','RemoveStartup.cmd','README.txt','CHANGELOG.md','VERSION')
foreach ($file in $files) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing $file" }
}
[void][scriptblock]::Create((Get-Content 2155.ps1 -Raw -Encoding UTF8))
[void][scriptblock]::Create((Get-Content Updater.ps1 -Raw -Encoding UTF8))
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$sources = @('Night2155.cs','ScheduleSettings.cs','ScheduleDialog.cs','ScheduleTheme.cs','BroadcastQueue.cs','MascotArt.cs','BroadcastAnimation.cs','BroadcastSceneArt.cs','FuriganaText.cs','tests/ScheduleTests.cs','tests/ScheduleDialogTests.cs','tests/AnimationTests.cs') | ForEach-Object { Join-Path $PWD.Path $_ }
Add-Type -Path $sources -ReferencedAssemblies 'System.Windows.Forms.dll','System.Drawing.dll','System.dll','System.Core.dll'
if (![Night2155.Program].GetMethod('Run')) { throw 'Missing entry point' }
[ScheduleTests]::Main()
[ScheduleDialogTests]::Run()
New-Item -ItemType Directory -Path bin -Force | Out-Null
$icon = Join-Path $PWD.Path 'bin/OyasumiBear.ico'
[Night2155.MascotArt]::SaveIcon($icon)
Compress-Archive -LiteralPath ($files + $icon) -DestinationPath "bin/Oyasumi-Broadcast-$version.zip" -Force
