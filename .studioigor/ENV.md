# Environment
VERIFIED: no

Unity 6000.5.6f1 is installed at C:/Program Files/Unity/Hub/Editor/6000.5.6f1/Editor/Unity.exe.
Current scene: Assets/_Game/Scenes/InterfaceVerticalSlice.unity. Current build: Builds/RAID014/UnderwaterFishing.exe.

## Commands
RUN: powershell -ExecutionPolicy Bypass -File Tools/Run-Prototype.ps1
TEST: & 'C:/Program Files/Unity/Hub/Editor/6000.5.6f1/Editor/Unity.exe' -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults Logs/RAID014/editmode.xml -logFile Logs/RAID014/tests.log
BUILD: & 'C:/Program Files/Unity/Hub/Editor/6000.5.6f1/Editor/Unity.exe' -batchmode -nographics -quit -projectPath . -executeMethod Raid.Editor.Raid014Validation.Build -logFile Logs/RAID014/build.log
CAPTURE: Two-peer FishingTrial via Raid.Editor.Raid014Validation.RunFishing; requires -raid-host -raid-fishing-validation and independent development client with -raid-ui-probe Logs/RAID014/client. GPU required.
EDITOR: Unity 6000.5.6f1 -projectPath C:/Users/evernthi/Documents/RAID -executeMethod Raid.Editor.Raid014Validation.OpenPlayable

Close interactive Unity before batch runs. Validation evidence: Logs/RAID014. Separate Steam accounts and human game-feel acceptance remain manual.