# RobotStudio_ReleaseBTM: Robot Control add-in

An ABB RobotStudio 2025 add-in that keeps a **virtual** robot **locked by default**. It adds a
**Robot Control** ribbon tab with **Lock Robot** and **Release Robot** buttons, plus optional clickable
**Lock / Release buttons on the robot itself** in the 3D view. While the robot is locked, programmed motion
is blocked: the simulation's Play button is refused, and RAPID started any other way is stopped. The robot
is shown in red.

> Virtual simulation only. This is not a safety function and never connects to a physical robot.

## Documentation

| Page | What's in it |
|------|--------------|
| **[docs/SETUP.md](docs/SETUP.md)** | **Step-by-step: new computer setup, install, connecting to RobotStudio, programming the robot and the add-in** |
| [docs/USER_GUIDE.md](docs/USER_GUIDE.md) | Daily use: ribbon buttons, robot domes, colors, every Output message, FAQ |
| [CHANGELOG.md](CHANGELOG.md) | Versions and what changed |
| [docs/TESTING.md](docs/TESTING.md) | Manual test checklist with expected Output messages |
| [docs/DESIGN.md](docs/DESIGN.md) | Root-cause analysis, verified SDK APIs, architecture, limitations |
| [docs/DEVLOG.md](docs/DEVLOG.md) | Step-by-step log of all work done |

## Quick start (details in [SETUP.md](docs/SETUP.md))

```powershell
git clone https://github.com/nheida1/RobotStudio_ReleaseBTM.git
cd RobotStudio_ReleaseBTM
# close RobotStudio, then build:
& "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe" `
  .\RobotStudio_ReleaseBTM.csproj /p:Configuration=Debug
# once per PC, in an Administrator PowerShell:
.\tools\Install-Addin.ps1
```

## Progress

Legend: ✅ done · 🔄 in progress · ⬜ to do · 🙋 needs you (manual step in RobotStudio)

| # | Task | Status |
|---|------|--------|
| 1 | Inspect existing project, source, manifest and installed add-in | ✅ |
| 2 | Inspect installed RobotStudio 2025 SDK (XML docs + reflection on DLLs) | ✅ |
| 3 | Check whether RobotStudio and the virtual controller are running | ✅ |
| 4 | Root-cause analysis: startup lock, controller timeout, stop ≠ lock, color sync | ✅ |
| 5 | Back up original code (local copy + git tag `original-chatgpt-version`) | ✅ |
| 6 | Put project under git and push to a private GitHub repo | ✅ |
| 7 | Write the design / implementation plan | ✅ |
| 8 | Default-locked state machine + station lifecycle (Problem A) | ✅ |
| 9 | Simulation gate: `Simulator.Starting` cancel (Problem C) | ✅ |
| 10 | Non-blocking controller link + RAPID watchdog (Problems B, C) | ✅ |
| 11 | Confirmed color states red / orange / none (Problem D) | ✅ |
| 12 | Compile and fix errors | ✅ |
| 13 | Verify add-in manifest and DLL configuration | ✅ |
| 14 | Manual test checklist | ✅ |
| 15 | Build into `bin\Debug` and test in RobotStudio: **confirmed working by user** | ✅ |
| 16 | *(Optional, needs approval)* controller-level `diMotionPermission` + RAPID interrupt gate | ⬜ |
| 17 | Setup guide for a new computer + connecting + programming ([SETUP.md](docs/SETUP.md)) | ✅ |
| 18 | `tools/Install-Addin.ps1` (manifest validated against the SDK schema) and portable F5 paths | ✅ |
| 19 | Clickable Lock / Release buttons on the robot wrist in the 3D view (`RobotButtons.cs`) | ✅ |
| 20 | Deploy robot-button build into `bin\Debug` (0 warnings, 0 errors; `RobotButtons` verified in the DLL) | ✅ |
| 21 | Test robot buttons (T11–T15 in [TESTING.md](docs/TESTING.md)): **approved by user** | ✅ |
| 22 | Complete documentation: [USER_GUIDE.md](docs/USER_GUIDE.md), [CHANGELOG.md](CHANGELOG.md) | ✅ |
| 23 | Back up v1: git tag `v1.0.0` + GitHub Release with the built DLL | ✅ |

## Source layout

| File | Role |
|------|------|
| `Class1.cs` | Entry point `AddinMain()`: the **Robot Control** ribbon tab (original IDs and captions kept) |
| `MotionLock.cs` | Default-locked state machine, `Simulator.Starting` gate, station lifecycle, red/orange highlight |
| `ControllerLink.cs` | Long-lived, non-blocking PC SDK connection per station virtual controller + RAPID watchdog |
| `RobotButtons.cs` | Clickable Lock / Release domes on the robot (3D picking, saved in the station) |
| `AddinUtil.cs` | GUI-thread helpers and Output-window logging |
| `tools/Install-Addin.ps1` | Installs / removes the add-in manifest for RobotStudio |
