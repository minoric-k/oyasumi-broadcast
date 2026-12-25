#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")/.."
mkdir -p bin
mcs -langversion:5 -r:System.Windows.Forms -r:System.Drawing -out:bin/ScheduleTests.exe Night2155.cs ScheduleSettings.cs ScheduleDialog.cs ScheduleTheme.cs BroadcastQueue.cs MascotArt.cs BroadcastAnimation.cs BroadcastSceneArt.cs FuriganaText.cs tests/ScheduleTests.cs tests/AnimationTests.cs
mono bin/ScheduleTests.exe
