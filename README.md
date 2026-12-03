# RobotStudio_ReleaseBTM: Robot Control add-in

An ABB RobotStudio 2025 add-in that keeps a **virtual** robot **locked by default**. It adds a
**Robot Control** ribbon tab with **Lock Robot** and **Release Robot** buttons, plus optional clickable
**Lock / Release buttons on the robot itself** in the 3D view. While the robot is locked, programmed motion
is blocked: the simulation's Play button is refused, and RAPID started any other way is stopped. The robot
is shown in red.

> Virtual simulation only. This is not a safety function and never connects to a physical robot.

## Two add-ins in this repository

| Add-in | Folder | Lock | Release | Status |
|--------|--------|------|---------|--------|
| **v1 Robot Control** | repository root | **Stops** the robot | Allows motion; nothing starts | ✅ Approved; backed up as [release v1.0.0](https://github.com/nheida1/RobotStudio_ReleaseBTM/releases/tag/v1.0.0) |
| **v2 Robot Pause/Resume** | [`RobotStudio_PauseResume/`](RobotStudio_PauseResume) | **Pauses** the robot where it is and remembers it | **Continues the rest** of the program | 🔄 Built, waiting for your test: [docs/PAUSE_RESUME.md](docs/PAUSE_RESUME.md) |

Install **one** at a time: `.\tools\Install-Addin.ps1 -Addin ReleaseBTM` or `-Addin PauseResume` (Administrator PowerShell).

## Documentation

| Page | What's in it |
|------|--------------|
| **[docs/SETUP.md](docs/SETUP.md)** | **Step-by-step: new computer setup, install, connecting to RobotStudio, programming the robot and the add-in** |
| [docs/USER_GUIDE.md](docs/USER_GUIDE.md) | Daily use: ribbon buttons, robot domes, colors, every Output message, FAQ |
| **[docs/PAUSE_RESUME.md](docs/PAUSE_RESUME.md)** | **v2 add-in: Lock pauses and remembers, Release continues; switching v1/v2; tests** |
| **[docs/VR.md](docs/VR.md)** | **Press the robot buttons in VR (Quest 3): touch + grip or laser + grip/trigger; VR tests** |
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
| 24 | v2 Pause/Resume add-in: separate project, own IDs / ApplicationId (`RobotStudio_PauseResume/`) | ✅ |
| 25 | v2: Lock pauses (`Simulator.PauseAsync`) / stops RAPID keeping the pointer, and remembers the position | ✅ |
| 26 | v2: Release continues (`Simulator.ResumeAsync` / `Rapid.Start(Regain)`); compiled with 0 warnings, 0 errors | ✅ |
| 27 | Install script `-Addin ReleaseBTM\|PauseResume` (one at a time), v2 docs | ✅ |
| 28 | Switch to v2 (Administrator: `.\tools\Install-Addin.ps1 -Addin PauseResume`) and run tests R1–R9 | 🙋 |
| 29 | **VR** research: RobotStudio's built-in VR API found (`VrEnvironment`, `VrUpdateHandler`, `VrPicker`): [docs/VR_PLAN.md](docs/VR_PLAN.md) | ✅ |
| 30 | VR buttons in both add-ins: touch + grip, laser + grip/trigger, haptics (`VrButtons.cs`); 0 warnings, 0 errors | ✅ |
| 31 | VR docs and tests V1–V7: [docs/VR.md](docs/VR.md) | ✅ |
| 32 | Deploy v1 (1.1.0) and v2 (2.1.0) with VR into their `bin\Debug` folders | ✅ |
| 33 | Test in the Quest 3 (V1–V7): **working, confirmed by user** | ✅ |
| 34 | Adjustable VR distances: ribbon **VR** group (Touch / Laser distance), saved in `%APPDATA%\RobotControlAddin\settings.ini` (`VrSettings.cs`) | ✅ |
| 35 | Deploy v1 with VR distance settings | ✅ |
| 36 | **Locked = no manual moves**: `JogGuard` snaps jogged joints (Freehand, Jog dialogs, FlexPendant, VR grab) back, incl. the virtual controller | ✅ |
| 37 | **Status ring** instead of colouring the whole arm: user-placed ring, red / green / orange, Bigger / Smaller / Thicker / Thinner / Turn / Move Up / Down, saved in the station (`StatusRing.cs`) | ✅ |
| 38 | Build and deploy v1 1.2.0 + v2 2.2.0 (0 warnings, 0 errors; `JogGuard` + `StatusRing` verified in both DLLs) | ✅ |
| 39 | Test the jog block and the ring (T10, T16–T23): **working, confirmed by user** | ✅ |
| 40 | Back up: tags + release **v1.2.0 / v2.2.0** with both DLLs | ✅ |
| 41 | Never colour the arm, only the ring; ring remembered per robot model (red from the start) | ✅ |
| 42 | Ring colours from the Windows colour palette (*Ring Colors* group, saved per user) | ✅ |
| 43 | Ring Left / Right / Forward / Back (besides Up / Down) | ✅ |
| 44 | Build: v2 2.3.0 built; v1 1.3.0 waits for RobotStudio to be closed | 🔄 |
| 45 | Test T24–T30 in [TESTING.md](docs/TESTING.md) | 🙋 |

## Source layout

| File | Role |
|------|------|
| `Class1.cs` | Entry point `AddinMain()`: the **Robot Control** ribbon tab (original IDs and captions kept) |
| `MotionLock.cs` | Default-locked state machine, `Simulator.Starting` gate, station lifecycle, red/orange highlight |
| `ControllerLink.cs` | Long-lived, non-blocking PC SDK connection per station virtual controller + RAPID watchdog |
| `RobotButtons.cs` | Clickable Lock / Release domes on the robot (3D picking, saved in the station) |
| `VrButtons.cs` | VR: press the domes with the VR controllers (RobotStudio's built-in VR API) |
| `VrSettings.cs` | Adjustable VR touch / laser distances (ribbon **VR** group, saved per user) |
| `JogGuard.cs` | While locked: puts any manually moved joint straight back (also in the virtual controller) |
| `StatusRing.cs` | The status ring on the robot (placed, sized, moved and coloured by the user; saved in the station and per robot model) |
| `SettingsFile.cs` | Per-user settings (`%APPDATA%\RobotControlAddin\settings.ini`): VR distances, ring colours, default ring per robot model |
| `AddinUtil.cs` | GUI-thread helpers and Output-window logging |
| `tools/Install-Addin.ps1` | Installs v1 or v2 (one at a time) / removes the add-in manifest |
| `RobotStudio_PauseResume/` | **v2** add-in: same structure; `MotionLock.cs` and `ControllerLink.cs` implement pause / continue |
